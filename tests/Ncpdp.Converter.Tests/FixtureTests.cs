using System.Text.Json;
using System.Xml;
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
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        var result = Converter.Convert(input, spec.TargetVersion);

        Assert.Equal(spec.TargetVersion, result.TargetVersion);
        switch (spec.Outcome)
        {
            case "converted":
                Assert.True(result.Outcome == Outcome.Converted, Describe(result));
                Assert.Empty(result.Reasons);
                Assert.NotNull(result.Xml);
                Assert.Empty(SchemaErrors(result.Xml!, spec.TargetVersion!));
                // INV-4: exactly one ElementDropped warning per dropped element, by input path.
                // A case without warningPaths expects no warnings.
                Assert.Equal(
                    (spec.WarningPaths ?? []).Order(StringComparer.Ordinal),
                    result.Warnings.Select(w => w.Path).Order(StringComparer.Ordinal));
                Assert.All(result.Warnings, w => Assert.Equal("ElementDropped", w.Code));

                break;

            case "cannotConvert":
                Assert.Equal(Outcome.CannotConvert, result.Outcome);
                Assert.Empty(result.Warnings);
                Assert.NotEmpty(result.Reasons);
                foreach (var code in spec.ReasonCodes ?? [])
                {
                    Assert.Contains(result.Reasons, r => r.Code.ToString() == code);
                }

                // story 3 replaces this with the Error-body check (AD-12, AD-14).
                Assert.Null(result.Xml);
                break;

            default:
                Assert.Fail($"Unknown outcome '{spec.Outcome}' in {name}/case.json");
                break;
        }
    }

    /// <summary>Independent check of the output against schemas/{version}/newrx.xsd.</summary>
    internal static List<string> SchemaErrors(string xml, string version)
    {
        var set = new XmlSchemaSet();
        set.Add(null, Path.Combine(TestPaths.Root, "schemas", version, "newrx.xsd"));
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

    private static string Describe(ConversionResult result) =>
        $"{result.Outcome}: {string.Join("; ", result.Reasons.Select(r => $"{r.Code} {r.Message}"))}";

    private sealed record CaseSpec(string? TargetVersion, string Outcome, List<string>? ReasonCodes, List<string>? WarningPaths);
}
