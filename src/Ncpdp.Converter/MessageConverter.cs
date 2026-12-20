using System.Text;
using System.Xml;
using System.Xml.Linq;
using Ncpdp.Converter.Mapping;

namespace Ncpdp.Converter;

public interface IMessageConverter
{
    /// <summary>Converts a message to <paramref name="targetVersion"/>, or to the other supported version when omitted (AD-2).</summary>
    ConversionResult Convert(string xml, string? targetVersion = null);

    /// <summary>Reads the source version and transaction of a message (REQ-02, REQ-17, REQ-26).</summary>
    DetectResult Detect(string xml);
}

/// <summary>
/// Generic, configuration-driven converter. Every SCRIPT name it needs comes from
/// <c>mappings/envelope.json</c>; every element change comes from mapping files (INV-2).
/// Pipeline order follows AD-2; the first failing step stops the conversion.
/// </summary>
public sealed class MessageConverter : IMessageConverter
{
    private readonly MappingLoader _loader;
    private readonly SchemaCache _schemas;
    private readonly ErrorMessageBuilder _errors;

    public MessageConverter(string root, IMappingCache? cache = null)
    {
        _loader = new MappingLoader(root, cache);
        _schemas = new SchemaCache(root);
        _errors = new ErrorMessageBuilder(_loader.MappingsRoot, _schemas);
    }

    public MappingLoader Loader => _loader;

    public ConversionResult Convert(string xml, string? targetVersion = null)
    {
        var requestedTarget = string.IsNullOrWhiteSpace(targetVersion) ? null : targetVersion.Trim();

        // 1. Parse (line info on, whitespace kept so untouched nodes pass through as they are).
        if (!TryParse(xml, out var document, out var parseReason))
        {
            return Fail(null, null, requestedTarget, null, parseReason);
        }

        EnvelopeFile envelope;
        try
        {
            envelope = _loader.LoadEnvelope();
        }
        catch (MappingException ex)
        {
            // envelope.json is unreadable: no Error message can be built (AD-14).
            return Fail(null, null, requestedTarget, null, ex.Reason);
        }

        // The Error message (AD-14) is built from the input root and header as they were read.
        var reply = new Reply(document.Root!, envelope);

        // 2. Version and transaction.
        var detected = Detect(document, envelope);
        if (detected.Reasons.Count > 0)
        {
            return Fail(reply, detected.SourceVersion, requestedTarget, detected.Transaction, [.. detected.Reasons]);
        }

        var source = detected.SourceVersion!;
        var transaction = detected.Transaction!;
        var target = requestedTarget ?? DefaultTarget(envelope, source);
        if (target is null)
        {
            return Fail(reply, source, string.Empty, transaction, new Reason(
                ReasonCode.UnsupportedVersion,
                $"No default target version for source {source}; give a target version."));
        }

        if (!envelope.SupportedVersions.Contains(target, StringComparer.Ordinal))
        {
            return Fail(reply, source, target, transaction, new Reason(
                ReasonCode.UnsupportedVersion,
                $"Target version {target} is not supported (supported: {string.Join(", ", envelope.SupportedVersions)})."));
        }

        // 3. Input schema check against schemas/{source}/{transaction}.xsd, all errors (REQ-05, AD-8).
        if (MissingSchema(source, transaction) is { } noSourceSchema)
        {
            return Fail(reply, source, target, transaction, noSourceSchema);
        }

        var inputErrors = _schemas.Validate(xml, source, transaction, ReasonCode.InputSchemaInvalid);
        if (inputErrors.Count > 0)
        {
            return Fail(reply, source, target, transaction, [.. inputErrors]);
        }

        // 4. Same version: the input, unchanged; it already passed its schema (REQ-06, INV-1).
        if (string.Equals(target, source, StringComparison.Ordinal))
        {
            return new ConversionResult(Outcome.Converted, source, target, transaction, xml, [], []);
        }

        // 5. Mapping load (cached while files are unchanged, AD-9).
        MappingSet set;
        try
        {
            set = _loader.LoadSet(source, target, transaction);
        }
        catch (MappingException ex)
        {
            return Fail(reply, source, target, transaction, ex.Reason);
        }

        // Step 6 changes the document; keep the input root and header for the Error message.
        reply = reply with { Input = Snapshot(document.Root!, envelope) };

        // 6. Resolve every rule on the input tree first, then apply (AD-5).
        var transactionElement = TransactionElement(document, envelope)!;
        var ns = transactionElement.Name.Namespace;
        var resolved = set.Rules
            .Select(rule => (Rule: rule, Elements: ResolveSteps(transactionElement, ns, rule.Steps)))
            .ToList();

        // Warning paths are taken from the input tree, before anything changes.
        var warnings = new List<Warning>();
        var drops = new List<XElement>();
        foreach (var (rule, elements) in resolved)
        {
            if (rule.Op != MappingLoader.DropOp)
            {
                continue;
            }

            foreach (var element in elements)
            {
                var path = AbsolutePath(element);
                var message = $"{element.Name.LocalName} dropped: no {target} equivalent ({rule.File} {rule.Rule})"
                              + (string.IsNullOrWhiteSpace(rule.Note) ? "." : $". {rule.Note}");
                warnings.Add(new Warning(ElementDroppedCode, path, message));
                drops.Add(element);
            }
        }

        foreach (var (rule, elements) in resolved)
        {
            if (rule.Op != MappingLoader.RenameOp)
            {
                continue;
            }

            foreach (var element in elements)
            {
                // rename: keep namespace, position, attributes, children and value (AD-4).
                element.Name = element.Name.Namespace + rule.To!;
            }
        }

        // drop: remove the element and its subtree (AD-4); each one was reported above (INV-4).
        foreach (var element in drops)
        {
            element.Remove();
        }

        // D1: rewrite each version attribute to the target version.
        var root = document.Root!;
        foreach (var attributeName in envelope.VersionAttributes)
        {
            var attribute = root.Attribute(attributeName);
            if (attribute is not null)
            {
                attribute.Value = target;
            }
        }

        // 7. Serialize and validate against the target schema (INV-1).
        if (MissingSchema(target, transaction) is { } noTargetSchema)
        {
            return Fail(reply, source, target, transaction, noTargetSchema);
        }

        var output = Serialize(document);
        var errors = _schemas.Validate(output, target, transaction, ReasonCode.OutputSchemaInvalid);
        if (errors.Count > 0)
        {
            return Fail(reply, source, target, transaction, [.. errors]);
        }

        return new ConversionResult(Outcome.Converted, source, target, transaction, output, warnings, []);
    }

    private const string ElementDroppedCode = "ElementDropped";

    private static string AbsolutePath(XElement element) =>
        "/" + string.Join('/', element.AncestorsAndSelf().Reverse().Select(e => e.Name.LocalName));

    public DetectResult Detect(string xml)
    {
        if (!TryParse(xml, out var document, out var parseReason))
        {
            return new DetectResult(null, null, [parseReason]);
        }

        try
        {
            return Detect(document, _loader.LoadEnvelope());
        }
        catch (MappingException ex)
        {
            return new DetectResult(null, null, [ex.Reason]);
        }
    }

    private static DetectResult Detect(XDocument document, EnvelopeFile envelope)
    {
        var reasons = new List<Reason>();
        var root = document.Root!;

        // Transaction: local name of the single child element of the body element.
        var transactionElement = TransactionElement(document, envelope);
        var transaction = transactionElement?.Name.LocalName;

        // Version: the common value of all version attributes (AD-7).
        var values = envelope.VersionAttributes
            .Select(name => (Name: name, Value: root.Attribute(name)?.Value))
            .ToList();
        string? version = null;
        if (values.Any(v => string.IsNullOrWhiteSpace(v.Value)) || values.Select(v => v.Value).Distinct().Count() > 1)
        {
            var listing = string.Join(", ", values.Select(v => $"{v.Name}={v.Value ?? "(missing)"}"));
            reasons.Add(new Reason(
                ReasonCode.InconsistentVersion,
                $"Version attributes are missing or differ: {listing}.",
                LineOf(root), ColumnOf(root), "/" + root.Name.LocalName));
        }
        else
        {
            var value = values[0].Value!;
            version = value;
            if (!envelope.SupportedVersions.Contains(value, StringComparer.Ordinal))
            {
                reasons.Add(new Reason(
                    ReasonCode.UnsupportedVersion,
                    $"Version {value} is not supported (supported: {string.Join(", ", envelope.SupportedVersions)}).",
                    LineOf(root), ColumnOf(root), "/" + root.Name.LocalName));
            }
        }

        if (transaction is null && reasons.Count == 0)
        {
            reasons.Add(new Reason(
                ReasonCode.NoMapping,
                $"No transaction found: expected exactly one element inside {envelope.BodyElement}.",
                LineOf(root), ColumnOf(root), "/" + root.Name.LocalName));
        }

        return new DetectResult(version, transaction, reasons);
    }

    private static XElement? TransactionElement(XDocument document, EnvelopeFile envelope)
    {
        var root = document.Root!;
        var bodies = root.Elements(root.Name.Namespace + envelope.BodyElement).ToList();
        if (bodies.Count != 1)
        {
            return null;
        }

        var children = bodies[0].Elements().ToList();
        return children.Count == 1 ? children[0] : null;
    }

    private static List<XElement> ResolveSteps(XElement start, XNamespace ns, IReadOnlyList<string> steps)
    {
        IEnumerable<XElement> current = [start];
        foreach (var step in steps)
        {
            var name = ns + step;
            current = current.SelectMany(e => e.Elements(name));
        }

        return current.ToList();
    }

    private static string? DefaultTarget(EnvelopeFile envelope, string source)
    {
        var others = envelope.SupportedVersions.Where(v => !string.Equals(v, source, StringComparison.Ordinal)).Distinct().ToList();
        return others.Count == 1 ? others[0] : null;
    }

    private static bool TryParse(string xml, out XDocument document, out Reason reason)
    {
        try
        {
            using var text = new StringReader(xml);
            using var reader = XmlReader.Create(text, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
            });
            document = XDocument.Load(reader, LoadOptions.SetLineInfo | LoadOptions.PreserveWhitespace);
            reason = null!;
            return true;
        }
        catch (XmlException ex)
        {
            document = null!;
            reason = new Reason(ReasonCode.MalformedXml, ex.Message, ex.LineNumber, ex.LinePosition);
            return false;
        }
    }

    private static string Serialize(XDocument document)
    {
        var settings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(false),
            OmitXmlDeclaration = false,
            Indent = false,
        };
        using var writer = new Utf8StringWriter();
        using (var xmlWriter = XmlWriter.Create(writer, settings))
        {
            document.Save(xmlWriter);
        }

        return writer.ToString();
    }

    private static int? LineOf(XElement element) =>
        element is IXmlLineInfo info && info.HasLineInfo() ? info.LineNumber : null;

    private static int? ColumnOf(XElement element) =>
        element is IXmlLineInfo info && info.HasLineInfo() ? info.LinePosition : null;

    /// <summary>A transaction with no schema file for a version has no mapping (REQ-07); null when the file exists.</summary>
    private Reason? MissingSchema(string version, string transaction)
    {
        if (_schemas.HasSchema(version, transaction))
        {
            return null;
        }

        var file = _schemas.RelativeSchemaPath(version, transaction);
        return new Reason(
            ReasonCode.NoMapping,
            $"No schema for transaction {transaction} in version {version} (expected {file}).",
            File: file);
    }

    /// <summary>Root name, attributes and a copy of the header: all the Error message needs from the input.</summary>
    private static XElement Snapshot(XElement root, EnvelopeFile envelope)
    {
        var header = root.Element(root.Name.Namespace + envelope.HeaderElement);
        return new XElement(root.Name, root.Attributes(), header is null ? null : new XElement(header));
    }

    /// <summary>
    /// Can not convert. With a reply context and a supported source version, <c>xml</c> holds the NCPDP Error
    /// message (AD-14); otherwise, or when that message fails <c>error.xsd</c>, <c>xml</c> is null.
    /// </summary>
    private ConversionResult Fail(Reply? reply, string? source, string? target, string? transaction, params Reason[] reasons)
    {
        var errorXml = reply is null ? null : _errors.Build(reply.Input, reply.Envelope, source, reasons);
        return new(Outcome.CannotConvert, source, target ?? string.Empty, transaction, errorXml, [], reasons);
    }

    private sealed record Reply(XElement Input, EnvelopeFile Envelope);

    private sealed class Utf8StringWriter : StringWriter
    {
        public override Encoding Encoding => Encoding.UTF8;
    }
}
