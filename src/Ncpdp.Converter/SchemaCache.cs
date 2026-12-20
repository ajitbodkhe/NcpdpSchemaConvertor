using System.Collections.Concurrent;
using System.Xml;
using System.Xml.Schema;

namespace Ncpdp.Converter;

/// <summary>
/// Finds the schema for a message by convention, <c>schemas/{version}/{transaction lower}.xsd</c>,
/// and keeps one <see cref="XmlSchemaSet"/> per file, cached by path and write time (AD-8).
/// Both versions share one target namespace, so sets are never combined.
/// </summary>
public sealed class SchemaCache
{
    public const string SchemasFolder = "schemas";
    private const string XsdExtension = ".xsd";

    private readonly string _root;
    private readonly ConcurrentDictionary<string, (DateTime Stamp, XmlSchemaSet Set)> _sets = new(StringComparer.Ordinal);

    public SchemaCache(string root) => _root = Path.GetFullPath(root);

    public string SchemaPath(string version, string transaction) =>
        Path.Combine(_root, SchemasFolder, version, transaction.ToLowerInvariant() + XsdExtension);

    /// <summary>The schema path relative to the root, with forward slashes, e.g. <c>schemas/2017071/newrx.xsd</c>.</summary>
    public string RelativeSchemaPath(string version, string transaction) => Relative(SchemaPath(version, transaction));

    /// <summary>True when <c>schemas/{version}/{transaction lower}.xsd</c> exists.</summary>
    public bool HasSchema(string version, string transaction) => File.Exists(SchemaPath(version, transaction));

    /// <summary>
    /// Validates <paramref name="xml"/> against the schema for the version and transaction.
    /// Returns one reason per schema error, each with line, column and element path.
    /// </summary>
    public IReadOnlyList<Reason> Validate(string xml, string version, string transaction, ReasonCode code)
    {
        var path = SchemaPath(version, transaction);
        XmlSchemaSet set;
        try
        {
            set = Get(path);
        }
        catch (Exception ex) when (ex is IOException or XmlException or XmlSchemaException or UnauthorizedAccessException)
        {
            // A broken schema file is configuration, not the message's fault, whatever the step.
            return [new Reason(ReasonCode.ConfigInvalid, $"Schema {Relative(path)} cannot be loaded: {ex.Message}", File: Relative(path))];
        }

        var reasons = new List<Reason>();
        var stack = new List<string>();
        var settings = new XmlReaderSettings
        {
            ValidationType = ValidationType.Schema,
            Schemas = set,
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
        };
        settings.ValidationFlags |= XmlSchemaValidationFlags.ReportValidationWarnings;

        XmlReader? reader = null;
        settings.ValidationEventHandler += (_, e) =>
        {
            var steps = new List<string>(stack);
            if (reader is { NodeType: XmlNodeType.Element })
            {
                steps.Add(reader.LocalName);
            }
            else if (reader is { NodeType: XmlNodeType.Attribute })
            {
                steps.Add("@" + reader.LocalName);
            }

            reasons.Add(new Reason(
                code,
                e.Message,
                e.Exception?.LineNumber > 0 ? e.Exception.LineNumber : null,
                e.Exception?.LinePosition > 0 ? e.Exception.LinePosition : null,
                Path: steps.Count == 0 ? null : "/" + string.Join('/', steps)));
        };

        try
        {
            using var text = new StringReader(xml);
            reader = XmlReader.Create(text, settings);
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element)
                {
                    if (!reader.IsEmptyElement)
                    {
                        stack.Add(reader.LocalName);
                    }
                }
                else if (reader.NodeType == XmlNodeType.EndElement && stack.Count > 0)
                {
                    stack.RemoveAt(stack.Count - 1);
                }
            }
        }
        catch (XmlException ex)
        {
            reasons.Add(new Reason(code, ex.Message, ex.LineNumber, ex.LinePosition));
        }
        finally
        {
            reader?.Dispose();
        }

        return reasons;
    }

    private XmlSchemaSet Get(string path)
    {
        var stamp = File.GetLastWriteTimeUtc(path);
        if (!File.Exists(path))
        {
            throw new IOException("The schema file does not exist.");
        }

        if (_sets.TryGetValue(path, out var cached) && cached.Stamp == stamp)
        {
            return cached.Set;
        }

        var set = new XmlSchemaSet { XmlResolver = null };
        using (var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
        {
            set.Add(null, reader);
        }

        set.Compile();
        _sets[path] = (stamp, set);
        return set;
    }

    private string Relative(string path) => Path.GetRelativePath(_root, path).Replace('\\', '/');
}
