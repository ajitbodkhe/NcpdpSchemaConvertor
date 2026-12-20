using System.Xml.Linq;

namespace Ncpdp.Converter.Tests;

/// <summary>
/// OKR-2 Good, REQ-25: a transaction the engine has never seen converts once its schemas and
/// mapping files are added to the configuration, with no code change. TestRx is test-only.
/// </summary>
public class SecondTransactionTests
{
    private static readonly XNamespace Script = "http://www.ncpdp.org/schema/SCRIPT";

    [Fact]
    public void Second_transaction_converts_with_files_only()
    {
        var root = TestPaths.CopyRoot();
        try
        {
            var converter = new MessageConverter(root);
            var forwardInput = Message("testrx-2017071.xml");
            var backInput = Message("testrx-2023011.xml");

            // Before the files: the engine does not know TestRx.
            var before = converter.Convert(forwardInput, "2023011");
            Assert.Equal(Outcome.CannotConvert, before.Outcome);
            var reason = Assert.Single(before.Reasons);
            Assert.Equal(ReasonCode.NoMapping, reason.Code);
            Assert.Contains("TestRx", reason.Message);

            // Every file the transaction ships with (its test messages aside) is a schema or mapping file.
            var files = TransactionFiles();
            Assert.All(files, path => Assert.True(
                path.StartsWith("schemas/", StringComparison.Ordinal) || path.StartsWith("mappings/", StringComparison.Ordinal),
                $"The second transaction needs a file outside schemas/ and mappings/: {path}"));

            // Schemas only: the input check passes, the mapping step reports the missing transaction file.
            AddFiles(root, files.Where(f => f.StartsWith("schemas/", StringComparison.Ordinal)));
            var schemasOnly = converter.Convert(forwardInput, "2023011");
            var noMapping = Assert.Single(schemasOnly.Reasons);
            Assert.Equal(ReasonCode.NoMapping, noMapping.Code);
            Assert.Contains("TestRx", noMapping.Message);
            Assert.Contains("2017071-to-2023011", noMapping.Message);

            // Then the mapping files; same converter instance, no restart.
            AddFiles(root, files.Where(f => f.StartsWith("mappings/", StringComparison.Ordinal)));

            // REQ-02: the transaction name is read from the message.
            var detect = converter.Detect(forwardInput);
            Assert.Equal("TestRx", detect.Transaction);
            Assert.Equal("2017071", detect.SourceVersion);

            // Forward: shared Patient segment rename and the transaction's own rename.
            var forward = converter.Convert(forwardInput, "2023011");
            Assert.True(forward.Outcome == Outcome.Converted, Describe(forward));
            Assert.Equal("TestRx", forward.Transaction);
            Assert.Empty(forward.Warnings);
            Assert.Empty(SchemaErrors(root, forward.Xml!, "2023011"));
            var forwardDoc = XDocument.Parse(forward.Xml!);
            Assert.Equal("F", forwardDoc.Descendants(Script + "SexAtBirth").Single().Value);
            Assert.Empty(forwardDoc.Descendants(Script + "Gender"));
            Assert.Equal("Test-only transaction.", forwardDoc.Descendants(Script + "RequestComment").Single().Value);
            Assert.Empty(forwardDoc.Descendants(Script + "RequestNote"));

            // Back: the reverse shared rename and the reverse own rename.
            var back = converter.Convert(backInput, "2017071");
            Assert.True(back.Outcome == Outcome.Converted, Describe(back));
            Assert.Equal("TestRx", back.Transaction);
            Assert.Empty(SchemaErrors(root, back.Xml!, "2017071"));
            var backDoc = XDocument.Parse(back.Xml!);
            Assert.Equal("F", backDoc.Descendants(Script + "Gender").Single().Value);
            Assert.Equal("Test-only transaction.", backDoc.Descendants(Script + "RequestNote").Single().Value);

            // NewRx is unaffected by the added files.
            var newRx = converter.Convert(File.ReadAllText(TestPaths.Sample("2017071", "newrx-sample.xml")), "2023011");
            Assert.Equal(Outcome.Converted, newRx.Outcome);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    private static string Message(string name) =>
        File.ReadAllText(Path.Combine(TestPaths.SecondTransaction, "messages", name));

    /// <summary>Paths, relative to tests/second-transaction, of every file except its test messages.</summary>
    private static List<string> TransactionFiles() =>
        Directory.EnumerateFiles(TestPaths.SecondTransaction, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(TestPaths.SecondTransaction, file).Replace('\\', '/'))
            .Where(path => !path.StartsWith("messages/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToList();

    /// <summary>Copies the given files into the same relative paths under the configuration root.</summary>
    private static void AddFiles(string root, IEnumerable<string> relativePaths)
    {
        foreach (var relative in relativePaths)
        {
            var to = Path.Combine(root, relative);
            Assert.False(File.Exists(to), $"{relative} already exists in the configuration.");
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(Path.Combine(TestPaths.SecondTransaction, relative), to);
        }
    }

    private static List<string> SchemaErrors(string root, string xml, string version)
    {
        var set = new System.Xml.Schema.XmlSchemaSet();
        set.Add(null, Path.Combine(root, "schemas", version, "testrx.xsd"));
        var errors = new List<string>();
        var settings = new System.Xml.XmlReaderSettings { ValidationType = System.Xml.ValidationType.Schema, Schemas = set };
        settings.ValidationFlags |= System.Xml.Schema.XmlSchemaValidationFlags.ReportValidationWarnings;
        settings.ValidationEventHandler += (_, e) => errors.Add(e.Message);
        using var reader = System.Xml.XmlReader.Create(new StringReader(xml), settings);
        while (reader.Read())
        {
        }

        return errors;
    }

    private static string Describe(ConversionResult result) =>
        $"{result.Outcome}: {string.Join("; ", result.Reasons.Select(r => $"{r.Code} {r.Message}"))}";
}
