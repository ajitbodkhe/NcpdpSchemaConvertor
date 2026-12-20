namespace Ncpdp.Converter.Mapping;

/// <summary>A rule after composition: steps are relative to the transaction element.</summary>
public sealed record ResolvedRule(
    string Op,
    IReadOnlyList<string> Steps,
    string? To,
    string File,
    string Rule)
{
    public string RelativePath => string.Join('/', Steps);

    /// <summary>Optional note of a drop rule, added to its warning.</summary>
    public string? Note { get; init; }
}

/// <summary>
/// A fully loaded and checked mapping set for one direction and transaction (AD-9).
/// <see cref="FileStamps"/> holds the last-write time of every file the set was built from.
/// </summary>
public sealed record MappingSet(
    string Direction,
    string Transaction,
    IReadOnlyList<ResolvedRule> Rules,
    IReadOnlyDictionary<string, DateTime> FileStamps)
{
    /// <summary>True while every file still exists with the write time it had when loaded.</summary>
    public bool IsCurrent() =>
        FileStamps.All(kv => System.IO.File.Exists(kv.Key) && System.IO.File.GetLastWriteTimeUtc(kv.Key) == kv.Value);
}
