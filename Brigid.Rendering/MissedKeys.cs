namespace Brigid.Rendering;

/// <summary>
///     The keys whose art did not load, so a renderer does not look a missing tile or frame up again in each frame. A pack
///     reports a read that fails as an entry that is not there, so a miss is not kept for good: the key is tried again
///     after <see cref="RETRY_MS" />, and the time doubles after each miss again, to at most <see cref="MAX_RETRY_MS" />. A
///     read that failed once loads at the next try, and art that never loads (a bad creature frame, which decodes each
///     frame of its creature) costs a load at those times only. The game loop uses it, so one thread uses it.
/// </summary>
internal sealed class MissedKeys<TKey>(Func<long>? clock = null) where TKey : notnull
{
    /// <summary>The time after the first miss of a key.</summary>
    public const long RETRY_MS = 2000;

    /// <summary>The longest time between two tries.</summary>
    public const long MAX_RETRY_MS = 64_000;

    private readonly Func<long> Clock = clock ?? (static () => Environment.TickCount64);
    private readonly Dictionary<TKey, (long At, long Retry)> Missed = [];

    /// <summary>True while the time since the last miss of <paramref name="key" /> is less than its retry time.</summary>
    public bool Contains(TKey key) => Missed.TryGetValue(key, out var miss) && (Clock() - miss.At < miss.Retry);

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

    public void Clear() => Missed.Clear();
}
