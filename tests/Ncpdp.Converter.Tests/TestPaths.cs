namespace Ncpdp.Converter.Tests;

internal static class TestPaths
{
    /// <summary>Repository root: the first folder above the test binaries that holds mappings/.</summary>
    public static string Root { get; } = FindRoot();

    public static string Fixtures => Path.Combine(Root, "tests", "fixtures");

    /// <summary>Test-only second transaction (story 5): schemas/, mappings/ and messages/.</summary>
    public static string SecondTransaction => Path.Combine(Root, "tests", "second-transaction");

    public static string Sample(string version, string name) => Path.Combine(Root, "samples", version, name);

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "mappings")) && Directory.Exists(Path.Combine(dir.FullName, "schemas")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Repository root (folder with mappings/ and schemas/) not found.");
    }

    /// <summary>Copies mappings/ and schemas/ into a temporary root so a test can change files safely.</summary>
    public static string CopyRoot()
    {
        var target = Path.Combine(Path.GetTempPath(), "ncpdp-converter-tests", Guid.NewGuid().ToString("N"));
        foreach (var folder in new[] { "mappings", "schemas" })
        {
            var from = Path.Combine(Root, folder);
            foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
            {
                var to = Path.Combine(target, folder, Path.GetRelativePath(from, file));
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(file, to);
            }
        }

        return target;
    }
}
