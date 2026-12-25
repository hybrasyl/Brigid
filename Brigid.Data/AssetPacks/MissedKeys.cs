namespace Brigid.Data.AssetPacks;

/// <summary>
///     The keys whose art did not load, or loaded only a fallback, so a cache does not read them again in each frame. A
///     pack read that gives <see cref="PackRead.Unreadable" /> can succeed later (BRIG-227), so a miss is not kept for
///     good: the key is tried again after <see cref="RETRY_MS" />, and the time doubles after each miss again, to at most
///     <see cref="MAX_RETRY_MS" />. A caller that keeps a fallback adds its key, reads it again when <see cref="IsDue" />,
///     and removes it when the read gives the art or a result that does not change. <paramref name="comparer" /> compares
///     the keys. It is not thread safe: use it from one thread, or under the lock of its owner.
/// </summary>
public sealed class MissedKeys<TKey>(Func<long>? clock = null, IEqualityComparer<TKey>? comparer = null)
    where TKey : notnull
{
    /// <summary>The time after the first miss of a key.</summary>
    public const long RETRY_MS = 2000;

    /// <summary>The longest time between two tries.</summary>
    public const long MAX_RETRY_MS = 64_000;

    private readonly Func<long> Clock = clock ?? (static () => Environment.TickCount64);
    private readonly Dictionary<TKey, (long At, long Retry)> Missed = new(comparer);

    /// <summary>The number of keys that missed and are not removed.</summary>
    public int Count => Missed.Count;

    /// <summary>True when <paramref name="key" /> missed and is not removed, also when its retry time ended.</summary>
    public bool Contains(TKey key) => Missed.ContainsKey(key);

    /// <summary>True while the time since the last miss of <paramref name="key" /> is less than its retry time.</summary>
    public bool IsWaiting(TKey key) => Missed.TryGetValue(key, out var miss) && (Clock() - miss.At < miss.Retry);

    /// <summary>
    ///     True when <paramref name="key" /> missed and its retry time has ended, so the caller reads it again. A cache
    ///     asks at each hit, so an empty set gives false with no lookup.
    /// </summary>
    public bool IsDue(TKey key)
        => (Missed.Count > 0) && Missed.TryGetValue(key, out var miss) && (Clock() - miss.At >= miss.Retry);

    /// <summary>
    ///     Keeps a miss of <paramref name="key" /> at this time. A key that missed before waits twice as long; a key whose
    ///     retry time has not ended keeps its time, so a caller that adds at each skipped frame does not hold it for good.
    /// </summary>
    public void Add(TKey key)
    {
        var now = Clock();

        if (!Missed.TryGetValue(key, out var miss))
        {
            Missed[key] = (now, RETRY_MS);

            return;
        }

        if (now - miss.At < miss.Retry)
            return;

        Missed[key] = (now, Math.Min(miss.Retry * 2, MAX_RETRY_MS));
    }

    /// <summary>Forgets <paramref name="key" />: its read gave the art, or a result that does not change.</summary>
    public void Remove(TKey key) => Missed.Remove(key);

    /// <summary>
    ///     Keeps the result of a read of <paramref name="key" />: <see cref="Add" /> for <see cref="PackRead.Unreadable" />,
    ///     because that read can succeed later, and <see cref="Remove" /> for each other result.
    /// </summary>
    public void Note(TKey key, PackRead read)
    {
        if (read == PackRead.Unreadable)
            Add(key);
        else
            Remove(key);
    }

    /// <summary>Forgets every key, for example at a map change, when the cache that kept the fallbacks clears.</summary>
    public void Clear() => Missed.Clear();
}
