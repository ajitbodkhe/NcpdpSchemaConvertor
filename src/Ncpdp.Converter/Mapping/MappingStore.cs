using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Ncpdp.Converter.Mapping;

/// <summary>One editable mapping file, as GET /api/mappings lists it (REQ-18).</summary>
public sealed record MappingFileInfo(string Id, string Direction, string Kind, string Name);

public enum MappingStoreStatus
{
    Ok,
    NotFound,
    Invalid,

    /// <summary>The edit passed the checks but the file could not be written (not a refusal).</summary>
    WriteFailed,
}

/// <summary>A read: <see cref="Raw"/> is the file text; <see cref="Reasons"/> is set when the file fails the checks.</summary>
public sealed record MappingReadResult(MappingStoreStatus Status, string? Raw, IReadOnlyList<Reason> Reasons);

public sealed record MappingSaveResult(MappingStoreStatus Status, IReadOnlyList<Reason> Reasons);

/// <summary>
/// Lists, reads and saves the segment and transaction files under mappings/{direction}/ (REQ-18 to
/// REQ-21, AD-11). Only listed ids are read or written. A save runs the loader's checks (AD-3) on
/// every set that includes the file, with the edit in place in memory, then writes a temporary file
/// and replaces the target with it, and removes the affected sets from the cache (AD-9).
/// </summary>
public sealed class MappingStore(MappingLoader loader)
{
    public const string SegmentKind = "segment";
    public const string TransactionKind = "transaction";
    private const string DirectionSeparator = "-to-";
    private const string TempSuffix = ".tmp";

    private static readonly JsonSerializerOptions WriteOptions = new(MappingJson.Options)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly object _saveLock = new();

    public IReadOnlyList<MappingFileInfo> List() => Entries().Select(e => e.Info).ToList();

    public MappingReadResult Read(string? id)
    {
        var entry = Find(id);
        if (entry is null)
        {
            return new MappingReadResult(MappingStoreStatus.NotFound, null, []);
        }

        string raw;
        try
        {
            raw = File.ReadAllText(entry.Path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new MappingReadResult(MappingStoreStatus.Invalid, string.Empty, [CannotRead(entry, ex)]);
        }

        var reasons = Check(entry, raw);
        return new MappingReadResult(reasons.Count == 0 ? MappingStoreStatus.Ok : MappingStoreStatus.Invalid, raw, reasons);
    }

    public MappingSaveResult Save(string? id, string json)
    {
        var entry = Find(id);
        if (entry is null)
        {
            return new MappingSaveResult(MappingStoreStatus.NotFound, []);
        }

        lock (_saveLock)
        {
            var reasons = Check(entry, json);
            if (reasons.Count > 0)
            {
                return new MappingSaveResult(MappingStoreStatus.Invalid, reasons);
            }

            var text = Format(entry, json);
            var temp = entry.Path + TempSuffix;
            try
            {
                File.WriteAllText(temp, text, Utf8NoBom);
                File.Replace(temp, entry.Path, destinationBackupFileName: null);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                TryDelete(temp);
                return new MappingSaveResult(MappingStoreStatus.WriteFailed, [CannotWrite(entry, ex)]);
            }

            foreach (var transaction in AffectedTransactions(entry))
            {
                loader.Cache.Remove(entry.Info.Direction, transaction);
            }

            return new MappingSaveResult(MappingStoreStatus.Ok, []);
        }
    }

    /// <summary>
    /// The load-time checks on every set that includes the file, with <paramref name="text"/> in its
    /// place. Only reasons that concern this file are kept: a set that fails because of another file
    /// does not refuse this one (REQ-18, REQ-19).
    /// </summary>
    private List<Reason> Check(Entry entry, string text)
    {
        // Ignore case: the loader rebuilds paths from names as written, which a case-insensitive
        // file system resolves to this file.
        var overrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [entry.Path] = text };
        var file = loader.RelativePath(entry.Path);
        var reasons = new List<Reason>();
        if (entry.Info.Kind == SegmentKind)
        {
            reasons.AddRange(loader.CheckSegment(entry.Path, overrides));
            if (reasons.Count > 0)
            {
                return reasons;
            }
        }

        foreach (var transaction in AffectedTransactions(entry))
        {
            foreach (var reason in loader.Check(entry.Info.Direction, transaction, overrides))
            {
                if (Concerns(reason, file) && !reasons.Contains(reason))
                {
                    reasons.Add(reason);
                }
            }
        }

        return reasons;
    }

    /// <summary>True when the reason names this file: as its file, or as one of two overlapping rules (AD-5).</summary>
    private static bool Concerns(Reason reason, string file) =>
        string.Equals(reason.File, file, StringComparison.OrdinalIgnoreCase)
        || reason.Message.Contains(file + " ", StringComparison.OrdinalIgnoreCase);

    /// <summary>A transaction file affects itself; a segment affects every transaction of its direction that mounts it.</summary>
    private IEnumerable<string> AffectedTransactions(Entry entry)
    {
        if (entry.Info.Kind == TransactionKind)
        {
            return [entry.Info.Name];
        }

        return Entries()
            .Where(e => e.Info.Kind == TransactionKind && e.Info.Direction == entry.Info.Direction)
            .Where(e => loader.TryReadTransaction(e.Path)?.Mounts.Any(m =>
                string.Equals(m?.Segment, entry.Info.Name, StringComparison.OrdinalIgnoreCase)) == true)
            .Select(e => e.Info.Name)
            .ToList();
    }

    /// <summary>
    /// Writes the checked file as JSON indented by two spaces (REQ-20). Each rule and mount stays on
    /// one line, so a git diff shows only the changed rule.
    /// </summary>
    private static string Format(Entry entry, string json)
    {
        JsonNode? node = entry.Info.Kind == SegmentKind
            ? JsonSerializer.SerializeToNode(JsonSerializer.Deserialize<SegmentFile>(json, MappingJson.Options), WriteOptions)
            : JsonSerializer.SerializeToNode(JsonSerializer.Deserialize<TransactionFile>(json, MappingJson.Options), WriteOptions);
        var builder = new StringBuilder();
        Write(builder, node, 0);
        return builder.Append('\n').ToString();
    }

    private static void Write(StringBuilder builder, JsonNode? node, int indent)
    {
        switch (node)
        {
            case JsonObject obj when obj.Count == 0:
                builder.Append("{}");
                break;
            case JsonObject obj:
                builder.Append("{\n");
                var first = true;
                foreach (var (key, value) in obj)
                {
                    if (!first)
                    {
                        builder.Append(",\n");
                    }

                    first = false;
                    builder.Append(' ', indent + 2).Append(Scalar(key)).Append(": ");
                    Write(builder, value, indent + 2);
                }

                builder.Append('\n').Append(' ', indent).Append('}');
                break;
            case JsonArray array when array.Count == 0:
                builder.Append("[]");
                break;
            case JsonArray array:
                builder.Append("[\n");
                for (var i = 0; i < array.Count; i++)
                {
                    builder.Append(' ', indent + 2);
                    if (array[i] is JsonObject item && item.All(p => p.Value is not JsonObject and not JsonArray))
                    {
                        builder.Append(item.Count == 0
                            ? "{}"
                            : "{ " + string.Join(", ", item.Select(p => $"{Scalar(p.Key)}: {Scalar(p.Value)}")) + " }");
                    }
                    else
                    {
                        Write(builder, array[i], indent + 2);
                    }

                    builder.Append(i < array.Count - 1 ? ",\n" : "\n");
                }

                builder.Append(' ', indent).Append(']');
                break;
            default:
                builder.Append(Scalar(node));
                break;
        }
    }

    private static string Scalar(string key) => JsonSerializer.Serialize(key, WriteOptions);

    private static string Scalar(JsonNode? value) => value is null ? "null" : value.ToJsonString(WriteOptions);

    private Entry? Find(string? id) =>
        string.IsNullOrEmpty(id) ? null : Entries().FirstOrDefault(e => string.Equals(e.Info.Id, id, StringComparison.Ordinal));

    /// <summary>
    /// Every mappings/{source}-to-{target}/{segments|transactions}/*.json file. Ids come only from
    /// this list, never from joining a client path (AD-11).
    /// </summary>
    private List<Entry> Entries()
    {
        var root = loader.MappingsRoot;
        if (!Directory.Exists(root))
        {
            return [];
        }

        var entries = new List<Entry>();
        foreach (var directionDir in Directory.EnumerateDirectories(root))
        {
            var direction = Path.GetFileName(directionDir);
            if (!direction.Contains(DirectionSeparator, StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var (folder, kind) in new[]
                     {
                         (MappingLoader.SegmentsFolder, SegmentKind),
                         (MappingLoader.TransactionsFolder, TransactionKind),
                     })
            {
                var dir = Path.Combine(directionDir, folder);
                if (!Directory.Exists(dir))
                {
                    continue;
                }

                foreach (var file in Directory.EnumerateFiles(dir, "*" + MappingLoader.JsonExtension))
                {
                    var name = Path.GetFileNameWithoutExtension(file);
                    entries.Add(new Entry(
                        new MappingFileInfo($"{direction}/{folder}/{name}", direction, kind, name),
                        Path.GetFullPath(file)));
                }
            }
        }

        return entries.OrderBy(e => e.Info.Id, StringComparer.Ordinal).ToList();
    }

    private Reason CannotRead(Entry entry, Exception ex)
    {
        var file = loader.RelativePath(entry.Path);
        return new Reason(ReasonCode.ConfigInvalid, $"Mapping file {file} cannot be read: {ex.Message}", File: file);
    }

    private Reason CannotWrite(Entry entry, Exception ex)
    {
        var file = loader.RelativePath(entry.Path);
        return new Reason(ReasonCode.ConfigInvalid, $"Mapping file {file} cannot be written: {ex.Message}", File: file);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The target keeps its content; a stray temporary file is harmless.
        }
    }

    private sealed record Entry(MappingFileInfo Info, string Path);
}
