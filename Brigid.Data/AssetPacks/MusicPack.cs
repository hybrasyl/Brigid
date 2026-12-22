#region
using System.IO.Compression;
#endregion

namespace Brigid.Data.AssetPacks;

/// <summary>
///     A background-music asset pack backed by a <c>.datf</c> ZIP archive. Exposes per-id lookup via
///     <see cref="AudioPack.ReadBytes" />. Filename convention: <c>music_{id}.{ext}</c> at the archive root, where
///     <c>{id}</c> is the integer music id (the value the server sends in <c>SoundArgs.Sound</c> when
///     <c>IsMusic</c> is true) and <c>{ext}</c> is one of <c>ogg</c>/<c>mp3</c>/<c>wav</c>/<c>flac</c>/<c>mus</c>.
///     A present id replaces the legacy loose <c>{DataPath}/music/{id}.mus</c>; an id with no legacy counterpart is a
///     new track. Each bundled SDL2_mixer build decodes <c>mp3</c>, <c>ogg</c>, <c>wav</c> and <c>flac</c> (see
///     <c>SfxPack</c>). An entry that does not decode falls back to the legacy loose file. The client streams these
///     bytes via
///     <c>Mix_LoadMUS_RW</c>.
/// </summary>
public sealed class MusicPack : AudioPack
{
    private static readonly IReadOnlySet<string> AllowedExtensions =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "ogg", "mp3", "wav", "flac", "mus" };

    internal MusicPack(ZipArchive archive, AssetPackManifest manifest)
        : base(archive, manifest, "music", AllowedExtensions) { }
}
