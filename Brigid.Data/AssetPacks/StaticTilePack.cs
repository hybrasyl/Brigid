#region
using System.IO.Compression;
using SkiaSharp;
#endregion

namespace Brigid.Data.AssetPacks;

/// <summary>
///     A static-tile asset pack backed by a <c>.datf</c> ZIP archive. Exposes per-tile-ID lookup for two namespaces:
///     <see cref="ReadFloorImage" /> for background (floor) tiles and <see cref="ReadWallImage" /> for
///     foreground (wall) tiles. Filename conventions: <c>floor{tileId:D5}.png</c> and <c>wall{tileId:D5}.png</c> at the
///     archive root, where <c>tileId</c> is the value stored in <c>MapTile.Background</c> / <c>LeftForeground</c> /
///     <c>RightForeground</c> directly (no offset).
///     "Static" excludes palette-cycled and frame-animated tiles — the consuming renderer is expected to skip pack
///     lookup for those IDs (cycling overlays would visually overwrite the pack PNG; partial coverage of an animation
///     would produce mixed-frame glitches). Decoded <see cref="SKImage" /> results must be disposed by the caller —
///     typically by the renderer's image cache.
/// </summary>
public sealed class StaticTilePack : AssetPack
{
    internal StaticTilePack(ZipArchive archive, AssetPackManifest manifest)
        : base(archive, manifest) { }

    /// <summary>
    ///     Decodes the PNG for the given background (floor) tile ID. When it is not <see cref="PackRead.Found" />, the
    ///     caller falls back to the legacy tileset.
    /// </summary>
    public PackRead ReadFloorImage(int tileId, out SKImage? image) => ReadImage($"floor{tileId:D5}.png", out image);

    /// <summary>
    ///     Decodes the PNG for the given foreground (wall) tile ID. When it is not <see cref="PackRead.Found" />, the
    ///     caller falls back to the legacy <c>stc{tileId:D5}.hpf</c>.
    /// </summary>
    public PackRead ReadWallImage(int tileId, out SKImage? image) => ReadImage($"wall{tileId:D5}.png", out image);
}
