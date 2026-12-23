#region
using System.Globalization;
using System.IO.Compression;
#endregion

namespace Brigid.Data.AssetPacks;

/// <summary>
///     Common base for audio <c>.datf</c> packs (music, sound effects, ambient sounds). Entries live at the archive root named
///     <c>{prefix}_{id}.{ext}</c>, where <c>{id}</c> is the integer audio id the server references (the value carried
///     in <c>SoundArgs.Sound</c>) and <c>{ext}</c> is any of the pack type's allowed audio extensions. Because the
///     extension varies per entry, the lookup cannot be a direct name probe; at construction the pack scans entry
///     names once and builds an <c>id -&gt; entry-name</c> map (tolerant of zero-padding via <c>int.TryParse</c>).
///     Lookups return the raw, undecoded bytes for the client's audio layer to hand to SDL_mixer — unlike image packs,
///     there is no decode step here.
/// </summary>
public abstract class AudioPack : AssetPack
{
    private readonly Dictionary<int, string> IdToEntry = new();

    private protected AudioPack(
        ZipArchive archive,
        AssetPackManifest manifest,
        string prefix,
        IReadOnlySet<string> allowedExtensions)
        : base(archive, manifest)
    {
        var marker = prefix + "_";

        foreach (var name in EntryNames)
        {
            //entries are flat at the archive root: {prefix}_{id}.{ext}
            if (name.Contains('/'))
                continue;

            if (!name.StartsWith(marker, StringComparison.OrdinalIgnoreCase))
                continue;

            var dot = name.LastIndexOf('.');

            if (dot <= marker.Length)
                continue;

            var ext = name[(dot + 1)..];

            if (!allowedExtensions.Contains(ext))
                continue;

            var idText = name[marker.Length..dot];

            //NumberStyles.None + invariant culture: accept only plain digits (zero-padding is fine; id 0 is a legal
            //legacy sound) and reject sign/whitespace/culture-specific forms so "sfx_+1"/"sfx_ 1" can't silently
            //alias id 1 and pick a winner by zip order
            if (!int.TryParse(idText, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                continue;

            //last writer wins on the (pack-author error) case of two extensions for one id
            IdToEntry[id] = name;
        }
    }

    /// <summary>True when the pack has an entry for <paramref name="id" />, whatever its extension.</summary>
    protected bool HasAudio(int id) => IdToEntry.ContainsKey(id);

    /// <inheritdoc />
    /// <remarks>An audio pack covers ids: <c>sfx_1.wav</c> and <c>sfx_0001.mp3</c> are the same key.</remarks>
    public override IEnumerable<string> CoverageKeys => IdToEntry.Keys.Select(id => id.ToString(CultureInfo.InvariantCulture));

    /// <summary>
    ///     Reads the raw bytes of the audio entry for <paramref name="id" />, which the caller gives to SDL_mixer. An id
    ///     that this pack has no entry for is <see cref="PackRead.Missing" />.
    /// </summary>
    public virtual PackRead ReadBytes(int id, out byte[]? bytes)
    {
        bytes = null;

        if (!IdToEntry.TryGetValue(id, out var entryName))
            return PackRead.Missing;

        return ReadEntry(entryName, out bytes);
    }

    /// <summary>
    ///     Asks each pack in order for the entry of <paramref name="id" />, and gives the first entry that
    ///     <paramref name="take" /> takes (BRIG-227). An empty entry and an entry that <paramref name="take" /> refuses (one
    ///     that does not decode) are bad at each read, so they count as <see cref="PackRead.Missing" />, and the next pack is
    ///     asked. The result is the result of the walk (<see cref="PackWalk" />).
    /// </summary>
    public static PackRead ReadFirst(IEnumerable<AudioPack> packs, int id, Func<byte[], bool> take) => ReadFirst(packs, id, take, out _);

    /// <summary>
    ///     The walk of <see cref="ReadFirst(IEnumerable{AudioPack}, int, Func{byte[], bool})" />, with the pack whose entry
    ///     <paramref name="take" /> took, or null. With <paramref name="stopAtUnreadable" /> it asks no pack after one that
    ///     cannot be read.
    /// </summary>
    public static PackRead ReadFirst(
        IEnumerable<AudioPack> packs,
        int id,
        Func<byte[], bool> take,
        out AudioPack? source,
        bool stopAtUnreadable = false)
    {
        source = null;
        var walk = new PackWalk();

        foreach (var pack in packs)
        {
            var result = pack.ReadBytes(id, out var bytes);

            if ((result == PackRead.Found) && ((bytes is not { Length: > 0 }) || !take(bytes)))
                result = PackRead.Missing;

            if (walk.Take(result))
            {
                source = pack;

                return walk.Found;
            }

            if (stopAtUnreadable && (result == PackRead.Unreadable))
                break;
        }

        return walk.NotFound;
    }
}
