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
///     it keeps it until its next bind. A null value is kept too: the fallback can be null. It is not thread safe: use it
///     from one thread.
/// </summary>
public sealed class PackArtCache<TKey, TValue>(
    PackArtReader<TKey, TValue> read,
    Func<TKey, TValue?> fallback,
    Action<TValue> release,
    Func<long>? clock = null) : IDisposable where TKey : notnull where TValue : class
{
    private readonly Dictionary<TKey, (TValue? Value, bool FromPack)> Values = [];
    private readonly MissedKeys<TKey> Missed = new(clock);
    private readonly List<TValue> Retired = [];

    /// <summary>The number of keys whose last read was <see cref="PackRead.Unreadable" />. Internal for the tests.</summary>
    internal int WaitingCount => Missed.Count;

    /// <summary>The number of replaced values that wait for <see cref="Clear" />. Internal for the tests.</summary>
    internal int RetiredCount => Retired.Count;

    public void Dispose() => Clear();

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

        if (result == PackRead.Unreadable)
            Missed.Add(key);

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

        if (result == PackRead.Unreadable)
            Missed.Add(key);
        else
            Missed.Remove(key);

        if (value is null)
            return entry.Value;

        //a later pack's art again, while the value is that art already: the new value never showed
        if ((result != PackRead.Found) && entry.FromPack)
        {
            release(value);

            return entry.Value;
        }

        if (entry.Value is not null)
            Retired.Add(entry.Value);

        Values[key] = (value, true);

        return value;
    }
}
