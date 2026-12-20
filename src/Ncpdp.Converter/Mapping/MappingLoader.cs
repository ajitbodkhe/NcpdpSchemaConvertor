using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Xml;

namespace Ncpdp.Converter.Mapping;

/// <summary>Raised by the loader; carries the reason the converter returns as Can not convert.</summary>
public sealed class MappingException(Reason reason) : Exception(reason.Message)
{
    public Reason Reason { get; } = reason;
}

/// <summary>Strict JSON settings shared by the engine and the save endpoint (AD-3).</summary>
public static class MappingJson
{
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        AllowTrailingCommas = false,
    };
}

/// <summary>
/// Reads envelope.json, a transaction file and every segment it mounts, and runs the load-time
/// checks (AD-3, AD-5, REQ-08). Sets are served from <see cref="IMappingCache"/> while their files
/// are unchanged (AD-9).
/// </summary>
public sealed partial class MappingLoader
{
    public const string MappingsFolder = "mappings";
    private const string EnvelopeFileName = "envelope.json";
    internal const string SegmentsFolder = "segments";
    internal const string TransactionsFolder = "transactions";
    internal const string JsonExtension = ".json";

    /// <summary>The closed rule vocabulary of this release (AD-4).</summary>
    public const string RenameOp = "rename";

    public const string DropOp = "drop";

    private readonly string _root;
    private readonly IMappingCache _cache;
    private readonly object _envelopeLock = new();
    private (DateTime Stamp, EnvelopeFile File)? _envelope;

    public MappingLoader(string root, IMappingCache? cache = null)
    {
        _root = Path.GetFullPath(root);
        _cache = cache ?? new InMemoryMappingCache();
    }

    public string MappingsRoot => Path.Combine(_root, MappingsFolder);

    /// <summary>The cache this loader serves sets from; the save path removes entries it affects (AD-9).</summary>
    public IMappingCache Cache => _cache;

    /// <summary>Repository-relative path with forward slashes, as reasons name files.</summary>
    public string RelativePath(string path) => Relative(path);

    public string EnvelopePath => Path.Combine(MappingsRoot, EnvelopeFileName);

    public static string Direction(string sourceVersion, string targetVersion) => $"{sourceVersion}-to-{targetVersion}";

    /// <summary>Loads envelope.json, cached by its write time.</summary>
    public EnvelopeFile LoadEnvelope()
    {
        var path = EnvelopePath;
        if (!File.Exists(path))
        {
            throw Invalid(path, null, "The envelope file is missing.");
        }

        var stamp = File.GetLastWriteTimeUtc(path);
        lock (_envelopeLock)
        {
            if (_envelope is { } cached && cached.Stamp == stamp)
            {
                return cached.File;
            }
        }

        var envelope = Read<EnvelopeFile>(path);
        if (envelope.SupportedVersions.Count == 0 || envelope.VersionAttributes.Count == 0)
        {
            throw Invalid(path, null, "supportedVersions and versionAttributes must not be empty.");
        }

        if (envelope.SupportedVersions.Any(string.IsNullOrWhiteSpace))
        {
            throw Invalid(path, "supportedVersions", "Entries must not be null or blank.");
        }

        RequireNcName(path, "bodyElement", envelope.BodyElement);
        RequireNcName(path, "headerElement", envelope.HeaderElement);
        if (envelope.SwapOnReply.Count % 2 != 0)
        {
            throw Invalid(path, "swapOnReply", "Entries must come in pairs of elements to swap.");
        }

        for (var i = 0; i < envelope.SwapOnReply.Count; i++)
        {
            RequireNcName(path, $"swapOnReply[{i}]", envelope.SwapOnReply[i]);
        }

        for (var i = 0; i < envelope.VersionAttributes.Count; i++)
        {
            RequireNcName(path, $"versionAttributes[{i}]", envelope.VersionAttributes[i]);
        }

        lock (_envelopeLock)
        {
            _envelope = (stamp, envelope);
        }

        return envelope;
    }

    /// <summary>Returns the checked mapping set for a direction and transaction.</summary>
    /// <exception cref="MappingException">NoMapping or ConfigInvalid.</exception>
    public MappingSet LoadSet(string sourceVersion, string targetVersion, string transaction)
    {
        var direction = Direction(sourceVersion, targetVersion);
        var cached = _cache.Get(direction, transaction);
        if (cached is not null)
        {
            return cached;
        }

        var set = Build(direction, transaction);
        _cache.Put(set);
        return set;
    }

    /// <summary>
    /// Runs the load-time checks on one mapping set without caching it (AD-3, REQ-19). Files whose
    /// absolute path is a key of <paramref name="overrides"/> are read from that text instead of disk.
    /// </summary>
    /// <returns>The reasons the set fails; empty when it passes.</returns>
    public IReadOnlyList<Reason> Check(string direction, string transaction, IReadOnlyDictionary<string, string>? overrides = null)
    {
        try
        {
            Build(direction, transaction, overrides);
            return [];
        }
        catch (MappingException ex)
        {
            return [ex.Reason];
        }
    }

    /// <summary>
    /// Runs the checks that apply to a segment file on its own: strict JSON and every rule (AD-3, AD-4).
    /// Overlaps with other rules are found by <see cref="Check"/> on each set that mounts the segment.
    /// </summary>
    public IReadOnlyList<Reason> CheckSegment(string segmentPath, IReadOnlyDictionary<string, string>? overrides = null)
    {
        try
        {
            var path = Path.GetFullPath(segmentPath);
            var segment = Read<SegmentFile>(path, overrides);
            for (var r = 0; r < segment.Rules.Count; r++)
            {
                Resolve(segment.Rules[r], [], path, $"rules[{r}]");
            }

            return [];
        }
        catch (MappingException ex)
        {
            return [ex.Reason];
        }
    }

    /// <summary>Reads a transaction file strictly; null when it cannot be read or fails the JSON checks.</summary>
    internal TransactionFile? TryReadTransaction(string path)
    {
        try
        {
            return Read<TransactionFile>(path);
        }
        catch (MappingException)
        {
            return null;
        }
    }

    private MappingSet Build(string direction, string transaction, IReadOnlyDictionary<string, string>? overrides = null)
    {
        var directionRoot = Path.Combine(MappingsRoot, direction);
        var transactionPath = Path.Combine(directionRoot, TransactionsFolder, transaction.ToLowerInvariant() + JsonExtension);
        if (!File.Exists(transactionPath))
        {
            throw new MappingException(new Reason(
                ReasonCode.NoMapping,
                $"No mapping for transaction {transaction} in direction {direction} (expected {Relative(transactionPath)}).",
                File: Relative(transactionPath)));
        }

        var stamps = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        Stamp(stamps, EnvelopePath);
        Stamp(stamps, transactionPath);

        var transactionFile = Read<TransactionFile>(transactionPath, overrides);
        var rules = new List<ResolvedRule>();

        for (var i = 0; i < transactionFile.Mounts.Count; i++)
        {
            var mount = transactionFile.Mounts[i];
            var mountRef = $"mounts[{i}]";
            if (mount is null)
            {
                throw Invalid(transactionPath, mountRef, "A mount must not be null.");
            }

            if (!IsSafeName(mount.Segment))
            {
                throw Invalid(transactionPath, mountRef, $"Segment name '{mount.Segment}' is not a valid file name.");
            }

            if (!PathPattern().IsMatch(mount.At))
            {
                throw Invalid(transactionPath, mountRef, $"Mount path '{mount.At}' is not a child-step path.");
            }

            var segmentPath = Path.Combine(directionRoot, SegmentsFolder, mount.Segment + JsonExtension);
            if (!File.Exists(segmentPath) && overrides?.ContainsKey(segmentPath) != true)
            {
                throw Invalid(transactionPath, mountRef, $"Mounted segment file {Relative(segmentPath)} does not exist.");
            }

            Stamp(stamps, segmentPath);
            var segment = Read<SegmentFile>(segmentPath, overrides);
            var prefix = mount.At.Split('/');
            for (var r = 0; r < segment.Rules.Count; r++)
            {
                rules.Add(Resolve(segment.Rules[r], prefix, segmentPath, $"rules[{r}]"));
            }
        }

        for (var r = 0; r < transactionFile.Rules.Count; r++)
        {
            rules.Add(Resolve(transactionFile.Rules[r], [], transactionPath, $"rules[{r}]"));
        }

        // AD-5: one rule per element. Two rules on the same absolute path are a configuration error.
        var seen = new Dictionary<string, ResolvedRule>(StringComparer.Ordinal);
        foreach (var rule in rules)
        {
            if (seen.TryGetValue(rule.RelativePath, out var first))
            {
                throw new MappingException(new Reason(
                    ReasonCode.ConfigInvalid,
                    $"Two rules apply to {rule.RelativePath}: {first.File} {first.Rule} and {rule.File} {rule.Rule}.",
                    Path: rule.RelativePath,
                    File: rule.File,
                    Rule: rule.Rule));
            }

            seen.Add(rule.RelativePath, rule);
        }

        return new MappingSet(direction, transaction, rules, stamps);
    }

    private ResolvedRule Resolve(MappingRule? rule, string[] prefix, string file, string ruleRef)
    {
        if (rule is null)
        {
            throw Invalid(file, ruleRef, "A rule must not be null.");
        }

        var isRename = string.Equals(rule.Op, RenameOp, StringComparison.Ordinal);
        var isDrop = string.Equals(rule.Op, DropOp, StringComparison.Ordinal);
        if (!isRename && !isDrop)
        {
            throw Invalid(file, ruleRef, $"Unsupported op '{rule.Op}'.");
        }

        if (!PathPattern().IsMatch(rule.Path))
        {
            throw Invalid(file, ruleRef, $"Path '{rule.Path}' is not a child-step path.");
        }

        if (isRename && (rule.To is null || !NamePattern().IsMatch(rule.To)))
        {
            throw Invalid(file, ruleRef, "A rename rule needs 'to' set to an element name.");
        }

        if (isDrop && rule.To is not null)
        {
            throw Invalid(file, ruleRef, "'to' is allowed on rename rules only.");
        }

        if (isRename && rule.Note is not null)
        {
            throw Invalid(file, ruleRef, "'note' is allowed on drop rules only.");
        }

        return new ResolvedRule(rule.Op, [.. prefix, .. rule.Path.Split('/')], rule.To, Relative(file), ruleRef)
        {
            Note = rule.Note,
        };
    }

    private T Read<T>(string path, IReadOnlyDictionary<string, string>? overrides = null)
    {
        try
        {
            if (overrides is not null && overrides.TryGetValue(path, out var text))
            {
                return JsonSerializer.Deserialize<T>(text, MappingJson.Options)
                       ?? throw Invalid(path, null, "The file is empty (null).");
            }

            using var stream = File.OpenRead(path);
            return JsonSerializer.Deserialize<T>(stream, MappingJson.Options)
                   ?? throw Invalid(path, null, "The file is empty (null).");
        }
        catch (JsonException ex)
        {
            throw Invalid(path, ex.Path, ex.Message, (int?)ex.LineNumber + 1, (int?)ex.BytePositionInLine + 1);
        }
        catch (IOException ex)
        {
            throw Invalid(path, null, ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw Invalid(path, null, ex.Message);
        }
    }

    private MappingException Invalid(string path, string? rule, string message, int? line = null, int? column = null)
    {
        var file = Relative(path);
        var where = rule is null ? file : $"{file} {rule}";
        return new MappingException(new Reason(
            ReasonCode.ConfigInvalid, $"Mapping file {where} is invalid: {message}", line, column, File: file, Rule: rule));
    }

    private void RequireNcName(string path, string rule, string? name)
    {
        try
        {
            XmlConvert.VerifyNCName(name ?? string.Empty);
        }
        catch (Exception ex) when (ex is XmlException or ArgumentException)
        {
            throw Invalid(path, rule, $"'{name}' is not a valid XML name.");
        }
    }

    private static void Stamp(Dictionary<string, DateTime> stamps, string path) =>
        stamps[path] = File.GetLastWriteTimeUtc(path);

    private string Relative(string path) => Path.GetRelativePath(_root, path).Replace('\\', '/');

    private static bool IsSafeName(string name) => NamePattern().IsMatch(name);

    [GeneratedRegex(@"^[A-Za-z_][\w.-]*(/[A-Za-z_][\w.-]*)*$")]
    private static partial Regex PathPattern();

    [GeneratedRegex(@"^[A-Za-z_][\w.-]*$")]
    private static partial Regex NamePattern();
}
