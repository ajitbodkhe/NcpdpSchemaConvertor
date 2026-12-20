using System.Text.Json;
using System.Xml.Linq;
using Ncpdp.Converter.Mapping;

namespace Ncpdp.Converter.Tests;

public class ConverterTests
{
    private static readonly XNamespace Script = "http://www.ncpdp.org/schema/SCRIPT";
    private static readonly string[] VersionAttributes =
        ["DatatypesVersion", "TransportVersion", "TransactionVersion", "StructuresVersion", "ECLVersion"];

    private static readonly MessageConverter Converter = new(TestPaths.Root);

    private static string Sample2017 => File.ReadAllText(TestPaths.Sample("2017071", "newrx-sample.xml"));

    [Fact]
    public void Forward_sample_converts_with_D1_to_D3_applied()
    {
        var result = Converter.Convert(Sample2017, "2023011");

        Assert.Equal(Outcome.Converted, result.Outcome);
        Assert.Equal("2017071", result.SourceVersion);
        Assert.Equal("2023011", result.TargetVersion);
        Assert.Equal("NewRx", result.Transaction);
        Assert.Empty(result.Warnings);
        Assert.Empty(result.Reasons);

        var doc = XDocument.Parse(result.Xml!);
        var root = doc.Root!;

        // D1: all five version attributes rewritten; TransactionDomain untouched.
        foreach (var name in VersionAttributes)
        {
            Assert.Equal("2023011", root.Attribute(name)?.Value);
        }

        Assert.Equal("SCRIPT", root.Attribute("TransactionDomain")?.Value);

        // D2: Gender -> SexAtBirth, value kept, no GenderIdentity invented.
        var patient = root.Descendants(Script + "HumanPatient").Single();
        Assert.Equal("F", patient.Element(Script + "SexAtBirth")?.Value);
        Assert.Null(patient.Element(Script + "Gender"));
        Assert.Null(patient.Element(Script + "GenderIdentity"));

        // D3: DEASchedule -> ControlledSubstanceSchedule, child Code kept.
        var drug = root.Descendants(Script + "DrugCoded").Single();
        Assert.Equal("C48675", drug.Element(Script + "ControlledSubstanceSchedule")?.Element(Script + "Code")?.Value);
        Assert.Null(drug.Element(Script + "DEASchedule"));

        // Pass-through: content equals the 2023011 sample (same elements and values).
        var expected = XDocument.Load(TestPaths.Sample("2023011", "newrx-sample.xml"));
        Assert.True(XNode.DeepEquals(Normalize(expected.Root!), Normalize(root)), "Output differs from the 2023011 sample.");

        Assert.Empty(FixtureTests.SchemaErrors(result.Xml!, "2023011"));
    }

    [Fact]
    public void Default_target_is_the_other_supported_version()
    {
        var result = Converter.Convert(Sample2017);

        Assert.Equal(Outcome.Converted, result.Outcome);
        Assert.Equal("2023011", result.TargetVersion);
    }

    [Fact]
    public void Detect_reads_version_and_transaction()
    {
        var result = Converter.Detect(Sample2017);

        Assert.Equal("2017071", result.SourceVersion);
        Assert.Equal("NewRx", result.Transaction);
        Assert.Empty(result.Reasons);
    }

    [Fact]
    public void Missing_prescriber_npi_fails_output_check_with_position()
    {
        var input = Sample2017.Replace("<NPI>2222222222</NPI>", string.Empty);

        var result = Converter.Convert(input, "2023011");

        Assert.Equal(Outcome.CannotConvert, result.Outcome);
        Assert.Null(result.Xml);
        Assert.Empty(result.Warnings);
        var reason = Assert.Single(result.Reasons);
        Assert.Equal(ReasonCode.OutputSchemaInvalid, reason.Code);
        Assert.NotNull(reason.Line);
        Assert.NotNull(reason.Column);
        Assert.StartsWith("/Message/Body/NewRx/Prescriber/NonVeterinarian/Identification", reason.Path);
    }

    // Minimal handling of story 3 failure paths (user decision 2026-12-20): cannotConvert, matching code, xml null.

    [Fact]
    public void Malformed_xml_returns_MalformedXml_with_position()
    {
        var result = Converter.Convert("<Message><Body></Message>", "2023011");

        Assert.Equal(Outcome.CannotConvert, result.Outcome);
        Assert.Null(result.Xml);
        Assert.Null(result.SourceVersion);
        var reason = Assert.Single(result.Reasons);
        Assert.Equal(ReasonCode.MalformedXml, reason.Code);
        Assert.NotNull(reason.Line);

        var detect = Converter.Detect("not xml");
        Assert.Equal(ReasonCode.MalformedXml, Assert.Single(detect.Reasons).Code);
    }

    [Fact]
    public void Unsupported_version_returns_UnsupportedVersion()
    {
        var input = Sample2017.Replace("\"2017071\"", "\"2010091\"");

        var result = Converter.Convert(input);

        Assert.Equal(Outcome.CannotConvert, result.Outcome);
        Assert.Equal(ReasonCode.UnsupportedVersion, Assert.Single(result.Reasons).Code);
        Assert.Null(result.Xml);
        Assert.Equal("2010091", result.SourceVersion);

        var detect = Converter.Detect(input);
        Assert.Equal("2010091", detect.SourceVersion);
        Assert.Equal("NewRx", detect.Transaction);
        Assert.Equal(ReasonCode.UnsupportedVersion, Assert.Single(detect.Reasons).Code);
    }

    [Fact]
    public void Unequal_version_attributes_return_InconsistentVersion()
    {
        var input = Sample2017.Replace("ECLVersion=\"2017071\"", "ECLVersion=\"2023011\"");

        var result = Converter.Convert(input, "2023011");

        Assert.Equal(Outcome.CannotConvert, result.Outcome);
        var reason = Assert.Single(result.Reasons);
        Assert.Equal(ReasonCode.InconsistentVersion, reason.Code);
        Assert.Contains("ECLVersion=2023011", reason.Message);
    }

    [Fact]
    public void Unsupported_target_returns_UnsupportedVersion()
    {
        var result = Converter.Convert(Sample2017, "2099011");

        Assert.Equal(Outcome.CannotConvert, result.Outcome);
        Assert.Equal("2099011", result.TargetVersion);
        Assert.Equal(ReasonCode.UnsupportedVersion, Assert.Single(result.Reasons).Code);
    }

    [Fact]
    public void Direction_without_mapping_returns_NoMapping()
    {
        var root = TestPaths.CopyRoot();
        try
        {
            File.Delete(Path.Combine(root, "mappings", "2023011-to-2017071", "transactions", "newrx.json"));
            var input = File.ReadAllText(TestPaths.Sample("2023011", "newrx-sample.xml"));

            var result = new MessageConverter(root).Convert(input);

            Assert.Equal(Outcome.CannotConvert, result.Outcome);
            Assert.Equal("2017071", result.TargetVersion);
            var reason = Assert.Single(result.Reasons);
            Assert.Equal(ReasonCode.NoMapping, reason.Code);
            Assert.Contains("NewRx", reason.Message);
            Assert.Contains("2023011-to-2017071", reason.Message);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void Back_conversion_renames_and_reports_the_dropped_GenderIdentity()
    {
        var input = File.ReadAllText(TestPaths.Sample("2023011", "newrx-with-gender-identity.xml"));

        var result = Converter.Convert(input, "2017071");

        Assert.Equal(Outcome.Converted, result.Outcome);
        Assert.Empty(FixtureTests.SchemaErrors(result.Xml!, "2017071"));
        var warning = Assert.Single(result.Warnings);
        Assert.Equal("ElementDropped", warning.Code);
        Assert.Equal("/Message/Body/NewRx/Patient/HumanPatient/GenderIdentity", warning.Path);
        Assert.Contains("GenderIdentity", warning.Message);

        var root = XDocument.Parse(result.Xml!).Root!;
        foreach (var name in VersionAttributes)
        {
            Assert.Equal("2017071", root.Attribute(name)?.Value);
        }

        var patient = root.Descendants(Script + "HumanPatient").Single();
        Assert.Equal("F", patient.Element(Script + "Gender")?.Value);
        Assert.Null(patient.Element(Script + "SexAtBirth"));
        Assert.Null(patient.Element(Script + "GenderIdentity"));
        var drug = root.Descendants(Script + "DrugCoded").Single();
        Assert.Equal("C48675", drug.Element(Script + "DEASchedule")?.Element(Script + "Code")?.Value);
        Assert.Null(drug.Element(Script + "ControlledSubstanceSchedule"));
    }

    [Fact]
    public void Back_conversion_of_the_2023011_sample_matches_the_2017071_sample()
    {
        var input = File.ReadAllText(TestPaths.Sample("2023011", "newrx-sample.xml"));

        var result = Converter.Convert(input, "2017071");

        Assert.Equal(Outcome.Converted, result.Outcome);
        Assert.Empty(result.Warnings);
        var expected = XDocument.Load(TestPaths.Sample("2017071", "newrx-sample.xml"));
        var actual = XDocument.Parse(result.Xml!);
        Assert.True(XNode.DeepEquals(Normalize(expected.Root!), Normalize(actual.Root!)), "Output differs from the 2017071 sample.");
    }

    [Fact]
    public void D4_drops_prescriber_elements_only()
    {
        var input = File.ReadAllText(Path.Combine(TestPaths.Fixtures, "forward-d4-prescriber-drops", "input.xml"));

        var result = Converter.Convert(input, "2023011");

        Assert.Equal(Outcome.Converted, result.Outcome);
        Assert.Equal(2, result.Warnings.Count);
        var root = XDocument.Parse(result.Xml!).Root!;
        var prescriber = root.Descendants(Script + "NonVeterinarian").Single();
        Assert.Empty(prescriber.Descendants(Script + "NCPDPID"));
        Assert.Null(prescriber.Element(Script + "BusinessName"));
        var pharmacy = root.Descendants(Script + "Pharmacy").Single();
        Assert.Equal("1234567", pharmacy.Descendants(Script + "NCPDPID").Single().Value);
        Assert.Equal("Example Community Pharmacy", pharmacy.Element(Script + "BusinessName")?.Value);
    }

    [Theory]
    [InlineData("{ \"op\": \"drop\", \"path\": \"HumanPatient/Gender\", \"to\": \"X\" }")]
    [InlineData("{ \"op\": \"rename\", \"path\": \"HumanPatient/Gender\", \"to\": \"SexAtBirth\", \"note\": \"n\" }")]
    public void Drop_and_rename_fields_are_checked(string rule)
    {
        var root = TestPaths.CopyRoot();
        try
        {
            File.WriteAllText(
                Path.Combine(root, "mappings", "2017071-to-2023011", "segments", "patient.json"),
                $"{{ \"segment\": \"Patient\", \"rules\": [ {rule} ] }}");

            var result = new MessageConverter(root).Convert(Sample2017, "2023011");

            Assert.Equal(ReasonCode.ConfigInvalid, Assert.Single(result.Reasons).Code);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Theory]
    [InlineData("segments/patient.json", "{ \"segment\": \"Patient\", \"rules\": [], \"extra\": 1 }")]
    [InlineData("segments/patient.json", "{ \"rules\": [] }")]
    [InlineData("segments/patient.json", "{ not json")]
    [InlineData("segments/patient.json", "{ \"segment\": \"Patient\", \"rules\": [ { \"op\": \"expression\", \"path\": \"HumanPatient\" } ] }")]
    [InlineData("segments/patient.json", "{ \"segment\": \"Patient\", \"rules\": [ { \"op\": \"rename\", \"path\": \"HumanPatient/Gender\" } ] }")]
    [InlineData("segments/patient.json", "{ \"segment\": \"Patient\", \"rules\": [ { \"op\": \"rename\", \"path\": \"//Gender\", \"to\": \"SexAtBirth\" } ] }")]
    [InlineData("segments/patient.json", "{ \"segment\": \"Patient\", \"rules\": [ null ] }")]
    [InlineData("transactions/newrx.json", "{ \"transaction\": \"NewRx\", \"mounts\": [ null ], \"rules\": [] }")]
    [InlineData("transactions/newrx.json", "{ \"transaction\": \"NewRx\", \"mounts\": [], \"rules\": [ null ] }")]
    [InlineData("transactions/newrx.json", "{ \"transaction\": \"NewRx\", \"mounts\": [ { \"segment\": \"missing\", \"at\": \"Patient\" } ], \"rules\": [] }")]
    [InlineData("transactions/newrx.json", "{ \"transaction\": \"NewRx\", \"mounts\": [ { \"segment\": \"patient\", \"at\": \"Patient\" } ], \"rules\": [ { \"op\": \"rename\", \"path\": \"Patient/HumanPatient/Gender\", \"to\": \"X\" } ] }")]
    public void Broken_mapping_file_returns_ConfigInvalid_naming_the_file(string file, string content)
    {
        var root = TestPaths.CopyRoot();
        try
        {
            var path = Path.Combine(root, "mappings", "2017071-to-2023011", file);
            File.WriteAllText(path, content);

            var result = new MessageConverter(root).Convert(Sample2017, "2023011");

            Assert.Equal(Outcome.CannotConvert, result.Outcome);
            Assert.Null(result.Xml);
            var reason = Assert.Single(result.Reasons);
            Assert.Equal(ReasonCode.ConfigInvalid, reason.Code);
            Assert.NotNull(reason.File);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Theory]
    [InlineData("\"bodyElement\": \"Body\"", "\"bodyElement\": \"a b\"")]
    [InlineData("\"bodyElement\": \"Body\"", "\"bodyElement\": \"x:y\"")]
    [InlineData("\"ECLVersion\"]", "\"ECLVersion\", null]")]
    public void Broken_envelope_returns_ConfigInvalid(string find, string replace)
    {
        var root = TestPaths.CopyRoot();
        try
        {
            var path = Path.Combine(root, "mappings", "envelope.json");
            var text = File.ReadAllText(path);
            Assert.Contains(find, text);
            File.WriteAllText(path, text.Replace(find, replace));
            var converter = new MessageConverter(root);

            var result = converter.Convert(Sample2017, "2023011");

            Assert.Equal(Outcome.CannotConvert, result.Outcome);
            var reason = Assert.Single(result.Reasons);
            Assert.Equal(ReasonCode.ConfigInvalid, reason.Code);
            Assert.Equal("mappings/envelope.json", reason.File);
            Assert.NotNull(reason.Rule);
            Assert.Equal(ReasonCode.ConfigInvalid, Assert.Single(converter.Detect(Sample2017).Reasons).Code);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void Changed_mapping_file_is_used_on_the_next_conversion()
    {
        var root = TestPaths.CopyRoot();
        try
        {
            var cache = new InMemoryMappingCache();
            var converter = new MessageConverter(root, cache);
            Assert.Equal(Outcome.Converted, converter.Convert(Sample2017, "2023011").Outcome);
            Assert.NotNull(cache.Get("2017071-to-2023011", "NewRx"));

            var path = Path.Combine(root, "mappings", "2017071-to-2023011", "segments", "patient.json");
            File.WriteAllText(path, "{ \"segment\": \"Patient\", \"rules\": [] }");
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));

            // Without the Gender rename the output fails the 2023011 schema (INV-1).
            var result = converter.Convert(Sample2017, "2023011");
            Assert.Equal(Outcome.CannotConvert, result.Outcome);
            Assert.All(result.Reasons, r => Assert.Equal(ReasonCode.OutputSchemaInvalid, r.Code));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void Result_serializes_with_contract_names()
    {
        var converted = JsonSerializer.Serialize(Converter.Convert(Sample2017), ConverterJson.Options);
        using (var doc = JsonDocument.Parse(converted))
        {
            Assert.Equal("converted", doc.RootElement.GetProperty("outcome").GetString());
            Assert.Equal("2017071", doc.RootElement.GetProperty("sourceVersion").GetString());
            Assert.Equal(JsonValueKind.Array, doc.RootElement.GetProperty("warnings").ValueKind);
        }

        var failed = JsonSerializer.Serialize(
            Converter.Convert(Sample2017.Replace("<NPI>2222222222</NPI>", string.Empty), "2023011"), ConverterJson.Options);
        using (var doc = JsonDocument.Parse(failed))
        {
            Assert.Equal("cannotConvert", doc.RootElement.GetProperty("outcome").GetString());
            Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("xml").ValueKind);
            var reason = doc.RootElement.GetProperty("reasons")[0];
            Assert.Equal("OutputSchemaInvalid", reason.GetProperty("code").GetString());
            Assert.Equal(JsonValueKind.Null, reason.GetProperty("file").ValueKind);
        }
    }

    private static XElement Normalize(XElement element) =>
        new(element.Name,
            element.Attributes().OrderBy(a => a.Name.ToString()),
            element.HasElements
                ? element.Elements().Select(Normalize)
                : (object)element.Value);
}
