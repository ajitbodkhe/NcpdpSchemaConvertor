using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Ncpdp.Converter.Mapping;

namespace Ncpdp.Converter;

/// <summary>
/// Builds the NCPDP SCRIPT Error message returned with Can not convert (AD-14, REQ-14).
/// Every element name comes from the input message, <c>mappings/envelope.json</c> and
/// <c>mappings/error-template.xml</c>; the engine holds no SCRIPT name (INV-2, AD-6).
/// </summary>
public sealed partial class ErrorMessageBuilder
{
    public const string TemplateFileName = "error-template.xml";

    private const string ErrorCodeKey = "errorCode";
    private const string DescriptionCodeKey = "descriptionCode";
    private const string ErrorDescriptionKey = "errorDescription";
    private const string DescriptionSeparator = "; ";

    private readonly string _templatePath;
    private readonly SchemaCache _schemas;

    public ErrorMessageBuilder(string mappingsRoot, SchemaCache schemas)
    {
        _templatePath = Path.Combine(mappingsRoot, TemplateFileName);
        _schemas = schemas;
    }

    /// <summary>
    /// Returns the Error message for <paramref name="reasons"/>, or null when the source version is not
    /// supported, the configuration cannot produce one, or the result fails <c>schemas/{source}/error.xsd</c>.
    /// </summary>
    /// <param name="input">The input root element, with the input header as a child. Only its name,
    /// attributes and header element are read.</param>
    public string? Build(XElement input, EnvelopeFile envelope, string? sourceVersion, IReadOnlyList<Reason> reasons)
    {
        if (reasons.Count == 0 || sourceVersion is null
            || !envelope.SupportedVersions.Contains(sourceVersion, StringComparer.Ordinal))
        {
            return null;
        }

        // DescriptionCode for the first reason; a missing entry means no Error message (the reasons still say why).
        if (envelope.ErrorCodes is null
            || !envelope.ErrorCodes.TryGetValue(reasons[0].Code.ToString(), out var descriptionCode)
            || descriptionCode is null)
        {
            return null;
        }

        var body = LoadTemplate();
        if (body is null)
        {
            return null;
        }

        // The Error transaction is the single child of the template body; its schema is found by AD-8.
        var bodyChildren = body.Elements().ToList();
        if (bodyChildren.Count != 1)
        {
            return null;
        }

        var errorTransaction = bodyChildren[0].Name.LocalName;
        if (!_schemas.HasSchema(sourceVersion, errorTransaction))
        {
            return null;
        }

        // Re-home the template into the message namespace.
        var ns = input.Name.Namespace;
        foreach (var element in body.DescendantsAndSelf())
        {
            element.Name = ns + element.Name.LocalName;
        }

        // Fill the placeholders in text nodes only, in one pass, so escaping is automatic and a reason
        // message that happens to contain a placeholder is never expanded.
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [ErrorCodeKey] = envelope.ErrorCode,
            [DescriptionCodeKey] = descriptionCode,
            [ErrorDescriptionKey] = string.Join(DescriptionSeparator, reasons.Select(r => r.Message)),
        };
        foreach (var text in body.DescendantNodes().OfType<XText>())
        {
            text.Value = Placeholder().Replace(text.Value, m => values[m.Groups[1].Value]);
        }

        // Root and attributes from the input; every version attribute set to the source version.
        var root = new XElement(input.Name, input.Attributes());
        foreach (var attributeName in envelope.VersionAttributes)
        {
            root.SetAttributeValue(attributeName, sourceVersion);
        }

        var header = input.Element(ns + envelope.HeaderElement);
        if (header is not null)
        {
            var reply = new XElement(header);
            RemoveFormattingWhitespace(reply);
            Swap(reply, ns, envelope.SwapOnReply);
            root.Add(reply);
        }

        root.Add(body);

        var xml = Serialize(new XDocument(root));
        var errors = _schemas.Validate(xml, sourceVersion, errorTransaction, reasons[0].Code);
        return errors.Count == 0 ? xml : null;
    }

    /// <summary>For each pair [A, B], A gets B's attributes and content and B gets A's; names stay.</summary>
    private static void Swap(XElement header, XNamespace ns, IReadOnlyList<string>? names)
    {
        if (names is null)
        {
            return;
        }

        for (var i = 0; i + 1 < names.Count; i += 2)
        {
            var a = header.Element(ns + names[i]);
            var b = header.Element(ns + names[i + 1]);
            if (a is null || b is null)
            {
                continue;
            }

            var aContent = Content(a);
            var bContent = Content(b);
            a.ReplaceAll(bContent);
            b.ReplaceAll(aContent);
        }
    }

    private static List<object> Content(XElement element) =>
    [
        .. element.Attributes().Select(attribute => new XAttribute(attribute)),
        .. element.Nodes().Select(Copy),
    ];

    private static XNode Copy(XNode node) => node switch
    {
        XElement e => new XElement(e),
        XCData c => new XCData(c),
        XText t => new XText(t),
        XComment c => new XComment(c),
        XProcessingInstruction p => new XProcessingInstruction(p),
        _ => throw new NotSupportedException(node.NodeType.ToString()),
    };

    /// <summary>Drops whitespace-only text between child elements so the Error message can be indented.</summary>
    private static void RemoveFormattingWhitespace(XElement element)
    {
        foreach (var e in element.DescendantsAndSelf().Where(e => e.HasElements).ToList())
        {
            foreach (var text in e.Nodes().OfType<XText>().Where(t => string.IsNullOrWhiteSpace(t.Value)).ToList())
            {
                text.Remove();
            }
        }
    }

    private XElement? LoadTemplate()
    {
        try
        {
            using var reader = XmlReader.Create(_templatePath, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                IgnoreWhitespace = true,
                IgnoreComments = true,
            });
            return XDocument.Load(reader).Root;
        }
        catch (Exception ex) when (ex is IOException or XmlException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string Serialize(XDocument document)
    {
        var settings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(false),
            OmitXmlDeclaration = false,
            Indent = true,
        };
        using var writer = new Utf8StringWriter();
        using (var xmlWriter = XmlWriter.Create(writer, settings))
        {
            document.Save(xmlWriter);
        }

        return writer.ToString();
    }

    [GeneratedRegex(@"\{(errorCode|descriptionCode|errorDescription)\}")]
    private static partial Regex Placeholder();

    private sealed class Utf8StringWriter : StringWriter
    {
        public override Encoding Encoding => Encoding.UTF8;
    }
}
