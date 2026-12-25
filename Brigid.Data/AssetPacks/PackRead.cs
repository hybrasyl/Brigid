namespace Brigid.Data.AssetPacks;

/// <summary>
///     The result of a read of a pack entry (BRIG-227). A caller can keep the fallback of <see cref="Missing" /> for good,
///     but only until a retry for <see cref="Unreadable" />, because the next read of that entry can succeed.
/// </summary>
public enum PackRead
{
    /// <summary>The entry read and decoded.</summary>
    Found,

    /// <summary>
    ///     The pack has no entry for the key (also a key outside the range of its type), or the entry is bad and fails at
    ///     each read: a bad deflate stream, a compression method that .NET does not read, data shorter than the size in the
    ///     archive, a size past the limit, an image that does not decode in full. A lookup over several packs gives it
    ///     when no pack gave the entry and each pack could be read.
    /// </summary>
    Missing,

    /// <summary>
    ///     The read of the entry failed (an IO or permission failure), and the next read can succeed. A lookup over several
    ///     packs gives it also when a lower pack gave the image, because the higher pack's art wins when it reads again.
    /// </summary>
    Unreadable
}

/// <summary>
///     A lookup that asks several packs in order (BRIG-15) and stops at the first that gives the entry. A pack before it
///     that could not read its entry makes the result <see cref="PackRead.Unreadable" />, also when a later pack gave the
///     entry, because the higher pack wins when it reads again. A walk takes the result of each pack in order; a lookup
///     that combines several reads (two file names, the frames of a set) takes each of them.
/// </summary>
public struct PackWalk
{
    private bool UnreadableBefore;

    /// <summary>Takes the result of the next pack. True when the pack gave the entry, so the walk stops.</summary>
    public bool Take(PackRead read)
    {
        if (read == PackRead.Found)
            return true;

        UnreadableBefore |= read == PackRead.Unreadable;

        return false;
    }

    /// <summary>
    ///     Takes the result of a read that gives an image, which can be a lookup across packs: true when it gave one, so
    ///     the walk stops. Such a read can give an image with <see cref="PackRead.Unreadable" />, which <see cref="Found" />
    ///     then gives.
    /// </summary>
    public bool TakeImage(PackRead read, object? image)
    {
        Take(read);

        return image is not null;
    }

    /// <summary>The result when a pack gave the entry.</summary>
    public readonly PackRead Found => UnreadableBefore ? PackRead.Unreadable : PackRead.Found;

    /// <summary>The result when no pack gave the entry.</summary>
    public readonly PackRead NotFound => UnreadableBefore ? PackRead.Unreadable : PackRead.Missing;

    /// <summary>
    ///     True when the art of a read again takes the place of the art that a cache keeps: a pack gave the new art
    ///     (<paramref name="fromPack" />), and either the first pack gave it (<paramref name="read" /> is
    ///     <see cref="PackRead.Found" />) or the kept art is the fallback (<paramref name="keptFromPack" /> is false). A
    ///     lower pack's art does not take the place of art from a pack, because it is that art again.
    /// </summary>
    public static bool Replaces(PackRead read, bool fromPack, bool keptFromPack)
        => fromPack && ((read == PackRead.Found) || !keptFromPack);
}
