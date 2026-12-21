#region
using System.IO.Compression;
using SkiaSharp;
#endregion

namespace Brigid.Data.AssetPacks;

/// <summary>
///     A legend-mark-icon asset pack backed by a <c>.datf</c> ZIP archive. Exposes per-icon lookup via
///     <see cref="ReadLegendMarkImage" />. Filename convention: <c>legend{iconId:D4}.png</c> at the archive root.
///     Unlike <see cref="IconPack" /> and <see cref="NationBadgePack" /> which are 1-based, legend mark IDs are
///     <b>0-based</b> — the byte in the server's legend packet is used directly as the frame index into legacy
///     <c>legends.epf</c>, so <c>legend0000.png</c> replaces EPF frame 0 and corresponds to server icon ID 0.
///     Decoded <see cref="SKImage" /> results must be disposed by the caller.
/// </summary>
public sealed class LegendMarkIconPack : AssetPack
{
    internal LegendMarkIconPack(ZipArchive archive, AssetPackManifest manifest)
        : base(archive, manifest) { }

    /// <summary>
    ///     Decodes the PNG for the given legend mark icon ID. When it is not <see cref="PackRead.Found" />, the caller falls
    ///     back to the legacy <c>legends.epf</c> frame.
    /// </summary>
    public PackRead ReadLegendMarkImage(byte iconId, out SKImage? image)
        => ReadImage($"legend{iconId:D4}.png", out image);
}
