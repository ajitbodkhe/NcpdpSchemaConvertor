namespace Ncpdp.Converter.Api;

/// <summary>
/// The folder that holds mappings/, schemas/ and samples/ (AD-13). Found by walking up from the
/// app's base directory to the first folder with mappings/; the CONVERTER_ROOT setting overrides it.
/// </summary>
public sealed record RepositoryRoot(string Path)
{
    public const string OverrideSetting = "CONVERTER_ROOT";

    public static string Find(string? overridePath, string startDirectory)
    {
        if (!string.IsNullOrWhiteSpace(overridePath))
        {
            var full = System.IO.Path.GetFullPath(overridePath);
            if (!Directory.Exists(System.IO.Path.Combine(full, "mappings")))
            {
                throw new InvalidOperationException($"{OverrideSetting}={full} has no mappings/ folder.");
            }

            return full;
        }

        for (var dir = new DirectoryInfo(startDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(System.IO.Path.Combine(dir.FullName, "mappings")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException(
            $"No folder with mappings/ found above {startDirectory}; set {OverrideSetting} to the repository root.");
    }
}
