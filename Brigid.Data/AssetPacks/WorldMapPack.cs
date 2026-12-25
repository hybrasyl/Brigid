#region
using System.IO.Compression;
using SkiaSharp;
#endregion

namespace Brigid.Data.AssetPacks;

/// <summary>
///     A world-map (overworld field) asset pack backed by a <c>.datf</c> ZIP archive. Exposes per-field lookup via
///     <see cref="ReadFieldImage" />. Filename convention: <c>{fieldName}.png</c> at the archive root, where
///     <c>fieldName</c> is the server-sent <c>ClientMap</c> string verbatim (e.g. <c>field001</c>) — a named, not
///     numeric, identifier, so no zero-padding. Case-insensitive. These replace the legacy <c>{field}.epf</c> +
///     <c>{field}.pal</c> background drawn full-screen behind the clickable world-map nodes; a present field replaces
///     the legacy art, a missing one falls back. Decoded <see cref="SKImage" /> results must be disposed by the caller
///     (typically the renderer's field-image cache).
/// </summary>
public sealed class WorldMapPack : AssetPack
{
    internal WorldMapPack(ZipArchive archive, AssetPackManifest manifest)
        : base(archive, manifest) { }

    /// <summary>
    ///     Decodes the PNG for the given <paramref name="fieldName" />. When it is not <see cref="PackRead.Found" />, the
    ///     caller falls back to the legacy EPF+PAL field image.
    /// </summary>
    public PackRead ReadFieldImage(string fieldName, out SKImage? image) => ReadImage($"{fieldName}.png", out image);
}
