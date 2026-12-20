using System.Collections.Concurrent;

namespace Ncpdp.Converter.Mapping;

/// <summary>
/// Cache of checked mapping sets (AD-9). Keyed by direction and transaction; an entry is only
/// served while the write time of every file in it is unchanged. Never holds a set that failed checks.
/// </summary>
public interface IMappingCache
{
    /// <summary>Returns the cached set when present and every file write time still matches; otherwise null.</summary>
    MappingSet? Get(string direction, string transaction);

    void Put(MappingSet set);

    void Remove(string direction, string transaction);

    void Clear();
}

public sealed class InMemoryMappingCache : IMappingCache
{
    private readonly ConcurrentDictionary<(string Direction, string Transaction), MappingSet> _sets = new();

    public MappingSet? Get(string direction, string transaction)
    {
        var key = (direction, transaction.ToLowerInvariant());
        if (!_sets.TryGetValue(key, out var set))
        {
            return null;
        }

        if (set.IsCurrent())
        {
            return set;
        }

        _sets.TryRemove(key, out _);
        return null;
    }

    public void Put(MappingSet set) => _sets[(set.Direction, set.Transaction.ToLowerInvariant())] = set;

    public void Remove(string direction, string transaction) =>
        _sets.TryRemove((direction, transaction.ToLowerInvariant()), out _);

    public void Clear() => _sets.Clear();
}
