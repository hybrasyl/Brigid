namespace Brigid.Rendering;

/// <summary>
///     A cache of values that each come from a source: a tint of an icon, a texture of a prefab frame (BRIG-227). A get
///     with a key gives the cached value while its source is the same object; when the source is another object (the icon
///     was read again from its pack), it makes the value again. The old value is kept until <see cref="Clear" />, because
///     a deferred <c>SpriteBatch</c> or a bound control can still hold it, and <paramref name="replaced" /> gets it at
///     once. It is not thread safe: use it from one thread.
/// </summary>
public sealed class SourcedCache<TSource, TValue>(Action<TValue> release, Action<TValue>? replaced = null) : IDisposable
    where TSource : class where TValue : class
{
    private readonly Dictionary<string, (TValue Value, TSource Source)> Values = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<TValue> Retired = [];

    /// <summary>The number of replaced values that wait for <see cref="Clear" />. Internal for the tests.</summary>
    internal int RetiredCount => Retired.Count;

    /// <summary>Each key with its value. The replaced values are not in it.</summary>
    public IEnumerable<KeyValuePair<string, TValue>> Entries
    {
        get
        {
            foreach ((var key, (var value, _)) in Values)
                yield return new KeyValuePair<string, TValue>(key, value);
        }
    }

    public void Dispose() => Clear();

    /// <summary>
    ///     The value of <paramref name="key" /> made from <paramref name="source" />: the cached value when it came from
    ///     the same source, else a new value from <paramref name="make" /> with <paramref name="state" />.
    /// </summary>
    public TValue Get<TState>(string key, TSource source, TState state, Func<TSource, TState, TValue> make)
    {
        var found = Values.TryGetValue(key, out var entry);

        if (found && ReferenceEquals(entry.Source, source))
            return entry.Value;

        var value = make(source, state);

        if (found)
        {
            Retired.Add(entry.Value);
            replaced?.Invoke(entry.Value);
        }

        Values[key] = (value, source);

        return value;
    }

    /// <summary>Releases every value, the replaced values too, and forgets every key.</summary>
    public void Clear()
    {
        foreach ((var value, _) in Values.Values)
            release(value);

        foreach (var value in Retired)
            release(value);

        Values.Clear();
        Retired.Clear();
    }
}
