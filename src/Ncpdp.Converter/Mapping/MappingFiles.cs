namespace Ncpdp.Converter.Mapping;

// Strict records for the files under mappings/ (AD-3). The JSON shape is camelCase;
// unknown members are rejected and required members are enforced by MappingJson.Options.

/// <summary>mappings/envelope.json: SCRIPT-wide names shared by every transaction (AD-6).</summary>
public sealed record EnvelopeFile
{
    public required IReadOnlyList<string> SupportedVersions { get; init; }
    public required IReadOnlyList<string> VersionAttributes { get; init; }
    public required string BodyElement { get; init; }
    public required string HeaderElement { get; init; }
    public required IReadOnlyList<string> SwapOnReply { get; init; }
    public required string ErrorCode { get; init; }
    public required IReadOnlyDictionary<string, string> ErrorCodes { get; init; }
}

/// <summary>One mapping rule. Paths are child-step location paths (AD-5).</summary>
public sealed record MappingRule
{
    public required string Op { get; init; }
    public required string Path { get; init; }
    public string? To { get; init; }
    public string? Note { get; init; }
}

/// <summary>mappings/{direction}/segments/{name}.json</summary>
public sealed record SegmentFile
{
    public required string Segment { get; init; }
    public required IReadOnlyList<MappingRule> Rules { get; init; }
}

/// <summary>A segment mounted by a transaction at a path relative to the transaction element.</summary>
public sealed record SegmentMount
{
    public required string Segment { get; init; }
    public required string At { get; init; }
}

/// <summary>mappings/{direction}/transactions/{transaction lower}.json</summary>
public sealed record TransactionFile
{
    public required string Transaction { get; init; }
    public required IReadOnlyList<SegmentMount> Mounts { get; init; }
    public required IReadOnlyList<MappingRule> Rules { get; init; }
}
