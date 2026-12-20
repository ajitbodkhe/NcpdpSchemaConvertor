using System.Text.RegularExpressions;

namespace Ncpdp.Converter.Tests;

/// <summary>
/// INV-2 / AD-6 / REQ-24: no element or attribute name from any XSD in schemas/ may appear as a
/// C# string literal in src/Ncpdp.Converter. SCRIPT-wide names come from mappings/envelope.json.
/// </summary>
public class ConfigOnlyTests
{
    private static readonly Regex XsdName = new("name=\"([^\"]+)\"", RegexOptions.Compiled);

    [Fact]
    public void Engine_has_no_schema_names_as_string_literals()
    {
        var names = SchemaNames();
        Assert.NotEmpty(names);

        var violations = FindViolations(names, Path.Combine(TestPaths.Root, "src", "Ncpdp.Converter"));

        Assert.True(violations.Count == 0,
            "Schema names found as string literals in src/Ncpdp.Converter (move them to mappings/):" +
            Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void Scan_catches_a_planted_literal()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ncpdp-config-only", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "Planted.cs"), "class Planted { string a = \"rules\"; string t = \"NewRx\"; }");
        File.WriteAllText(Path.Combine(dir, "AfterQuoteChar.cs"), "class AfterQuoteChar { char q = '\"'; string t = \"NewRx\"; }");

        var violations = FindViolations(SchemaNames(), dir);

        Assert.Equal(2, violations.Count);
        Assert.Contains("RequestComment", SchemaNames());
        Assert.Contains(violations, v => v.Contains("Planted.cs:1") && v.Contains("\"NewRx\""));
        Assert.Contains(violations, v => v.Contains("AfterQuoteChar.cs:1") && v.Contains("\"NewRx\""));
    }

    // Shipped schemas plus the test-only second transaction's schemas (REQ-24, story 5).
    internal static HashSet<string> SchemaNames() =>
        new[] { Path.Combine(TestPaths.Root, "schemas"), Path.Combine(TestPaths.SecondTransaction, "schemas") }
            .SelectMany(dir => Directory.EnumerateFiles(dir, "*.xsd", SearchOption.AllDirectories))
            .SelectMany(file => XsdName.Matches(File.ReadAllText(file)).Select(m => m.Groups[1].Value))
            .ToHashSet(StringComparer.Ordinal);

    internal static List<string> FindViolations(HashSet<string> names, string sourceDir)
    {
        var violations = new List<string>();
        foreach (var file in Directory.EnumerateFiles(sourceDir, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(TestPaths.Root, file).Replace('\\', '/');
            if (relative.Contains("/obj/") || relative.Contains("/bin/"))
            {
                continue;
            }

            // Search each name wrapped in double quotes anywhere in the file text. This needs no C#
            // literal parsing, so char literals, verbatim and multi-line strings cannot hide a name.
            var text = File.ReadAllText(file);
            foreach (var name in names.Order(StringComparer.Ordinal))
            {
                var quoted = "\"" + name + "\"";
                for (var at = text.IndexOf(quoted, StringComparison.Ordinal); at >= 0;
                     at = text.IndexOf(quoted, at + 1, StringComparison.Ordinal))
                {
                    var line = 1 + text.AsSpan(0, at).Count('\n');
                    violations.Add($"{relative}:{line}: {quoted}");
                }
            }
        }

        return violations;
    }
}
