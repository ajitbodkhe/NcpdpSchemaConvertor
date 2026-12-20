using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;

namespace Ncpdp.Converter.Tests;

/// <summary>One theory case per folder in tests/fixtures (AD-12, REQ-23).</summary>
public class FixtureTests
{
    private static readonly MessageConverter Converter = new(TestPaths.Root);

    public static TheoryData<string> Cases()
    {
        var data = new TheoryData<string>();
        foreach (var dir in Directory.EnumerateDirectories(TestPaths.Fixtures).Order(StringComparer.Ordinal))
        {
            data.Add(Path.GetFileName(dir));
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Fixture(string name)
    {
        var folder = Path.Combine(TestPaths.Fixtures, name);
        var input = File.ReadAllText(Path.Combine(folder, "input.xml"));
        var spec = JsonSerializer.Deserialize<CaseSpec>(
            File.ReadAllText(Path.Combine(folder, "case.json")),
            new JsonSerializerOptions(JsonSerializerDefaults.Web)
            {
                // A misspelled key must fail the case, not silently drop its assertion.
                UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            })!;

        var result = Converter.Convert(input, spec.TargetVersion);

        Assert.Equal(spec.TargetVersion, result.TargetVersion);
        switch (spec.Outcome)
        {
            case "converted":
                Assert.True(result.Outcome == Outcome.Converted, Describe(result));
                Assert.Empty(result.Reasons);
                Assert.NotNull(result.Xml);
                Assert.Empty(SchemaErrors(result.Xml!, spec.TargetVersion!, result.Transaction!));
                // INV-4: exactly one ElementDropped warning per dropped element, by input path.
                // A case without warningPaths expects no warnings.
                Assert.Equal(
                    (spec.WarningPaths ?? []).Order(StringComparer.Ordinal),
                    result.Warnings.Select(w => w.Path).Order(StringComparer.Ordinal));
                Assert.All(result.Warnings, w => Assert.Equal("ElementDropped", w.Code));

                switch (spec.Xml ?? "converted")
                {
                    case "converted":
                        break;
                    case "input":
                        // REQ-06: same version returns the input string unchanged.
                        Assert.Equal(input, result.Xml);
                        break;
                    default:
                        Assert.Fail($"xml '{spec.Xml}' is not allowed with outcome converted in {name}/case.json");
                        break;
                }

                break;

            case "cannotConvert":
                Assert.True(result.Outcome == Outcome.CannotConvert, Describe(result));
                Assert.Empty(result.Warnings);
                Assert.NotNull(spec.ReasonCodes);
                Assert.Equal(spec.ReasonCodes!, result.Reasons.Select(r => r.Code.ToString()));
                foreach (var reason in result.Reasons.Where(r => r.Code is ReasonCode.MalformedXml
                             or ReasonCode.InputSchemaInvalid or ReasonCode.OutputSchemaInvalid))
                {
                    Assert.NotNull(reason.Line);
                    Assert.NotNull(reason.Column);
                }

                var messages = string.Join("; ", result.Reasons.Select(r => r.Message));
                foreach (var text in spec.MessageContains ?? [])
                {
                    Assert.Contains(text, messages);
                }

                switch (spec.Xml ?? "error")
                {
                    case "error":
                        AssertErrorMessage(input, result, spec.MessageContains ?? []);
                        break;
                    case "null":
                        Assert.Null(result.Xml);
                        break;
                    default:
                        Assert.Fail($"xml '{spec.Xml}' is not allowed with outcome cannotConvert in {name}/case.json");
                        break;
                }

                break;

            default:
                Assert.Fail($"Unknown outcome '{spec.Outcome}' in {name}/case.json");
                break;
        }
    }

    private static readonly string[] VersionAttributes =
        ["DatatypesVersion", "TransportVersion", "TransactionVersion", "StructuresVersion", "ECLVersion"];

    /// <summary>
    /// AD-12, AD-14: xml holds Body/Error with ErrorCode 900, every version attribute equals the source
    /// version, To and From are swapped whole (Qualifier included), and the message passes error.xsd.
    /// </summary>
    internal static void AssertErrorMessage(string input, ConversionResult result, IEnumerable<string> descriptionContains)
    {
        Assert.False(result.Xml is null, "Expected an NCPDP Error message in xml. " + Describe(result));
        var source = XDocument.Parse(input).Root!;
        var sourceVersion = source.Attribute("DatatypesVersion")!.Value;
        Assert.Equal(sourceVersion, result.SourceVersion);

        var error = XDocument.Parse(result.Xml!).Root!;
        var ns = error.Name.Namespace;
        Assert.Equal(source.Name, error.Name);
        foreach (var attribute in VersionAttributes)
        {
            Assert.Equal(sourceVersion, error.Attribute(attribute)?.Value);
        }

        Assert.Equal(source.Attribute("TransactionDomain")?.Value, error.Attribute("TransactionDomain")?.Value);

        var inHeader = source.Element(ns + "Header")!;
        var outHeader = error.Element(ns + "Header")!;
        foreach (var (from, to) in new[] { ("To", "From"), ("From", "To") })
        {
            Assert.Equal(inHeader.Element(ns + from)!.Value, outHeader.Element(ns + to)!.Value);
            Assert.Equal(
                inHeader.Element(ns + from)!.Attribute("Qualifier")!.Value,
                outHeader.Element(ns + to)!.Attribute("Qualifier")!.Value);
        }

        var body = Assert.Single(error.Elements(ns + "Body"));
        var errorElement = Assert.Single(body.Elements());
        Assert.Equal(ns + "Error", errorElement.Name);
        Assert.Equal("900", errorElement.Element(ns + "ErrorCode")?.Value);
        Assert.Equal("3000", errorElement.Element(ns + "DescriptionCode")?.Value);
        var description = errorElement.Element(ns + "ErrorDescription")!.Value;
        Assert.Equal(string.Join("; ", result.Reasons.Select(r => r.Message)), description);
        foreach (var text in descriptionContains)
        {
            Assert.Contains(text, description);
        }

        Assert.Empty(SchemaErrors(result.Xml!, sourceVersion, "Error"));
    }

    /// <summary>Independent check of a message against schemas/{version}/{transaction lower}.xsd.</summary>
    internal static List<string> SchemaErrors(string xml, string version, string transaction = "NewRx")
    {
        var set = new XmlSchemaSet();
        set.Add(null, Path.Combine(TestPaths.Root, "schemas", version, transaction.ToLowerInvariant() + ".xsd"));
        var errors = new List<string>();
        var settings = new XmlReaderSettings { ValidationType = ValidationType.Schema, Schemas = set };
        settings.ValidationFlags |= XmlSchemaValidationFlags.ReportValidationWarnings;
        settings.ValidationEventHandler += (_, e) => errors.Add($"{e.Exception?.LineNumber}:{e.Exception?.LinePosition} {e.Message}");
        using var reader = XmlReader.Create(new StringReader(xml), settings);
        while (reader.Read())
        {
        }

        return errors;
    }

    internal static string Describe(ConversionResult result) =>
        $"{result.Outcome}: {string.Join("; ", result.Reasons.Select(r => $"{r.Code} {r.Message}"))}";

    /// <param name="Xml">converted: "converted" (default, valid against the target schema) or "input" (equals the input).
    /// cannotConvert: "error" (default, an NCPDP Error message) or "null".</param>
    /// <param name="MessageContains">Strings the reason messages (and the ErrorDescription) must contain.</param>
    private sealed record CaseSpec(
        string? TargetVersion,
        string Outcome,
        List<string>? ReasonCodes,
        List<string>? WarningPaths,
        string? Xml,
        List<string>? MessageContains);
}
