#region
using System.IO.Compression;
using SkiaSharp;
#endregion

namespace Brigid.Data.AssetPacks;

/// <summary>
///     A nation-badge asset pack backed by a <c>.datf</c> ZIP archive. Exposes per-nation lookup via
///     <see cref="ReadBadgeImage" />. Filename convention: <c>nation{nationId:D4}.png</c> at the archive root
///     (1-based, matching the legacy <c>_nui_nat.spf</c> frame-index-plus-one convention). Decoded
///     <see cref="SKImage" /> results must be disposed by the caller.
/// </summary>
public sealed class NationBadgePack : AssetPack
{
    internal NationBadgePack(ZipArchive archive, AssetPackManifest manifest)
        : base(archive, manifest) { }

    /// <summary>
    ///     Decodes the PNG for the given nation ID. When it is not <see cref="PackRead.Found" />, the caller falls back to
    ///     the legacy <c>_nui_nat.spf</c> frame.
    /// </summary>
    public PackRead ReadBadgeImage(byte nationId, out SKImage? image)
    {
        image = null;

        if (nationId == 0)
            return PackRead.Missing;

        return ReadImage($"nation{nationId:D4}.png", out image);
    }
}
