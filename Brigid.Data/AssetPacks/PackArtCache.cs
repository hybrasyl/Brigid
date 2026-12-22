namespace Brigid.Data.AssetPacks;

/// <summary>
///     Reads the pack art of <paramref name="key" />. The value is not null when the result is
///     <see cref="PackRead.Found" />, and can be a later pack's art when it is <see cref="PackRead.Unreadable" />.
/// </summary>
public delegate PackRead PackArtReader<in TKey, TValue>(TKey key, out TValue? value) where TValue : class;

/// <summary>
///     A cache of art that a pack gives in place of a fallback (BRIG-227). The first get of a key reads the pack, and
///     takes the fallback when the pack gives no art; a key whose read was <see cref="PackRead.Unreadable" /> is kept
///     with its fallback until its retry time ends (<see cref="MissedKeys{TKey}" />), and the get after that reads the
///     pack again. A read that gives the art replaces the value, and a later pack's art replaces only a fallback: a
///     lower pack that recovers does not replace art from a pack. So a key is replaced at most two times: from the
///     fallback to a later pack's art, then to the art. The value that a read replaces is kept until <see cref="Clear" />
///     and not disposed after a delay, because a deferred <c>SpriteBatch</c> can still hold it, and a control that bound
///     it keeps it until its next bind. A null value is kept too: the fallback can be null. <paramref name="replaced" />
///     gets the key and the old value, also a null one, each time that a read replaces it, so an owner can drop what it
///     made from the old value. <paramref name="comparer" /> compares the keys (a file name ignores case). It is not
///     thread safe: use it from one thread.
/// </summary>
public sealed class PackArtCache<TKey, TValue>(
    PackArtReader<TKey, TValue> read,
    Func<TKey, TValue?> fallback,
    Action<TValue> release,
    Func<long>? clock = null,
    Action<TKey, TValue?>? replaced = null,
    IEqualityComparer<TKey>? comparer = null) : IDisposable where TKey : notnull where TValue : class
{
    private readonly Dictionary<TKey, (TValue? Value, bool FromPack)> Values = new(comparer);
    private readonly MissedKeys<TKey> Missed = new(clock, comparer);
    private readonly List<TValue> Retired = [];

    /// <summary>The number of keys whose last read was <see cref="PackRead.Unreadable" />. Internal for the tests.</summary>
    internal int WaitingCount => Missed.Count;

    /// <summary>
    ///     True when a key waits for its retry time, so a caller on a hot path can skip a <see cref="Get" /> that only reads
    ///     a key again.
    /// </summary>
    public bool HasWaiting => Missed.Count > 0;

    /// <summary>The number of replaced values that wait for <see cref="Clear" />. Internal for the tests.</summary>
    internal int RetiredCount => Retired.Count;

    public void Dispose() => Clear();

    /// <summary>Each key whose value is not null, with its value. The replaced values are not in it.</summary>
    public IEnumerable<KeyValuePair<TKey, TValue>> Entries
    {
        get
        {
            foreach ((var key, (var value, _)) in Values)
                if (value is not null)
                    yield return new KeyValuePair<TKey, TValue>(key, value);
        }
    }

    /// <summary>True when <paramref name="key" /> has a value, also a null one.</summary>
    public bool Contains(TKey key) => Values.ContainsKey(key);

    /// <summary>
    ///     Keeps <paramref name="value" /> for <paramref name="key" /> as if a get had read it with
    ///     <paramref name="result" />, for an owner that reads many keys at one time (a preload): a null value takes the
    ///     fallback. A key that has a value keeps it, and <paramref name="value" /> is released.
    /// </summary>
    public void Prime(TKey key, PackRead result, TValue? value)
    {
        if (Values.ContainsKey(key))
        {
            if (value is not null)
                release(value);

            return;
        }

        Values[key] = (value ?? fallback(key), value is not null);
        Missed.Note(key, result);
    }

    /// <summary>
    ///     The value of <paramref name="key" />: the pack art, else the fallback, which can be null. A hit asks the
    ///     missed keys only when a read was unreadable, so it stays a dictionary read.
    /// </summary>
    public TValue? Get(TKey key)
    {
        if (Values.TryGetValue(key, out var entry))
            return Missed.IsDue(key) ? ReadAgain(key, entry) : entry.Value;

        var result = read(key, out var value);
        var fromPack = value is not null;

        if (!fromPack)
            value = fallback(key);

        Values[key] = (value, fromPack);
        Missed.Note(key, result);

        return value;
    }

    /// <summary>Releases every value, the replaced values too, and forgets every key.</summary>
    public void Clear()
    {
        foreach ((var value, _) in Values.Values)
            if (value is not null)
                release(value);

        foreach (var value in Retired)
            release(value);

        Values.Clear();
        Retired.Clear();
        Missed.Clear();
    }

    private TValue? ReadAgain(TKey key, (TValue? Value, bool FromPack) entry)
    {
        var result = read(key, out var value);
        Missed.Note(key, result);

        if (value is null)
            return entry.Value;

        //a later pack's art again, while the value is that art already: the new value never showed
        if (!PackWalk.Replaces(result, fromPack: true, entry.FromPack))
        {
            release(value);

            return entry.Value;
        }

        if (entry.Value is not null)
            Retired.Add(entry.Value);

        replaced?.Invoke(key, entry.Value);

        Values[key] = (value, true);

        return value;
    }
}
