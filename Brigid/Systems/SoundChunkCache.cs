#region
using Brigid.Data.AssetPacks;
#endregion

namespace Brigid.Systems;

/// <summary>
///     The result of the load of a sound: the decoded chunk (zero when the sound has no audio), whether a pack gave it, and
///     the result of the walk over the packs.
/// </summary>
internal readonly record struct SoundLoad(nint Chunk, bool FromPack, PackRead Read);

/// <summary>
///     The decoded chunks of <see cref="SoundSystem" />, the least recently used evicted past <c>capacity</c>. A load
///     while a pack could not be read (<see cref="PackRead.Unreadable" />) is done again after the retry time of
///     <see cref="MissedKeys{TKey}" />, at the next play (BRIG-227); until then a key with no chunk gives zero with no
///     load. A new chunk takes the place of the old one by the rule of <see cref="PackWalk.Replaces" />. The mixer must not
///     free a chunk that plays, so a replaced chunk waits until <c>isLive</c> is false for its key, and the eviction skips
///     a key that is live. Use it on the game thread only.
/// </summary>
internal sealed class SoundChunkCache<TKey>(
    Func<TKey, SoundLoad> load,
    Action<nint> free,
    Func<TKey, bool> isLive,
    int capacity,
    Func<long>? clock = null) where TKey : notnull
{
    private readonly Dictionary<TKey, Entry> Entries = [];
    private readonly MissedKeys<TKey> Misses = new(clock);
    private readonly List<(TKey Key, nint Chunk)> Retired = [];
    private long Stamp;

    /// <summary>The number of chunks in the cache. Internal for the tests.</summary>
    internal int Count => Entries.Count;

    /// <summary>The number of replaced chunks that wait for their key to stop. Internal for the tests.</summary>
    internal int RetiredCount => Retired.Count;

    /// <summary>True when the cache holds a chunk for <paramref name="key" />. Internal for the tests.</summary>
    internal bool Contains(TKey key) => Entries.ContainsKey(key);

    /// <summary>
    ///     True when the last load of <paramref name="key" /> could not read a pack, so a later <see cref="Get" /> loads it
    ///     again. A caller that waits for the sound (the ambient bed) keeps waiting. It does not read the clock: the retry
    ///     time can end between a <see cref="Get" /> and this call.
    /// </summary>
    public bool WillLoadAgain(TKey key) => Misses.Contains(key);

    /// <summary>
    ///     The chunk of <paramref name="key" />, loaded at the first play and loaded again when its retry time ended. Zero
    ///     when the sound has no audio.
    /// </summary>
    public nint Get(TKey key)
    {
        if (Entries.TryGetValue(key, out var entry))
        {
            if (Misses.IsDue(key))
                entry = LoadAgain(key, entry);

            Entries[key] = entry with { Stamp = Stamp++ };

            return entry.Chunk;
        }

        if (Misses.IsWaiting(key))
            return nint.Zero;

        var loaded = load(key);
        Misses.Note(key, loaded.Read);

        if (loaded.Chunk == nint.Zero)
            return nint.Zero;

        Entries[key] = new Entry(loaded.Chunk, loaded.FromPack, Stamp++);

        if (Entries.Count > capacity)
            EvictOldest(key);

        return loaded.Chunk;
    }

    /// <summary>Frees each replaced chunk whose key does not play now. Call it after the finished channels are drained.</summary>
    public void FreeRetired()
    {
        for (var i = Retired.Count - 1; i >= 0; i--)
        {
            if (isLive(Retired[i].Key))
                continue;

            free(Retired[i].Chunk);
            Retired.RemoveAt(i);
        }
    }

    /// <summary>Frees every chunk, the replaced ones too. Call it only after every channel stopped.</summary>
    public void Clear()
    {
        foreach (var entry in Entries.Values)
            free(entry.Chunk);

        foreach (var retired in Retired)
            free(retired.Chunk);

        Entries.Clear();
        Retired.Clear();
        Misses.Clear();
    }

    private Entry LoadAgain(TKey key, Entry entry)
    {
        var loaded = load(key);
        Misses.Note(key, loaded.Read);

        if (loaded.Chunk == nint.Zero)
            return entry;

        //keep the old chunk: the new one is the legacy sound, or a lower pack's chunk again
        if (!PackWalk.Replaces(loaded.Read, loaded.FromPack, entry.FromPack))
        {
            free(loaded.Chunk);

            return entry;
        }

        Retired.Add((key, entry.Chunk));

        return new Entry(loaded.Chunk, loaded.FromPack, entry.Stamp);
    }

    //the key that the play just loaded is not evicted, because the play gives its chunk to the mixer
    private void EvictOldest(TKey loadedKey)
    {
        var comparer = EqualityComparer<TKey>.Default;

        while (Entries.Count > capacity)
        {
            var found = false;
            var oldestKey = default(TKey)!;
            var oldestStamp = long.MaxValue;

            foreach ((var key, var entry) in Entries)
            {
                //Mix_FreeChunk on a chunk that plays corrupts the mixer
                if ((entry.Stamp >= oldestStamp) || comparer.Equals(key, loadedKey) || isLive(key))
                    continue;

                found = true;
                oldestKey = key;
                oldestStamp = entry.Stamp;
            }

            //every other chunk in the cache plays; evict later rather than free a chunk that plays
            if (!found)
                break;

            free(Entries[oldestKey].Chunk);
            Entries.Remove(oldestKey);
            Misses.Remove(oldestKey);
        }
    }

    private readonly record struct Entry(nint Chunk, bool FromPack, long Stamp);
}
