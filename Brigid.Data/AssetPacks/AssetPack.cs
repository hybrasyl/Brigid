#region
using System.IO.Compression;
using SkiaSharp;
#endregion

namespace Brigid.Data.AssetPacks;

/// <summary>
///     Common base for typed <c>.datf</c> asset packs. Owns the backing <see cref="ZipArchive" />, the
///     case-insensitive entry index, the manifest, and the shared PNG decode helper. Subclasses add their
///     type-specific naming convention (e.g. <c>item{id:D5}.png</c>, <c>skill{id:D4}.png</c>) and any per-type
///     metadata extracted from the manifest.
/// </summary>
public abstract class AssetPack : IAssetPack
{
    private readonly ZipArchive Archive;
    private readonly Dictionary<string, ZipArchiveEntry> EntryIndex;

    /// <summary>
    ///     The largest entry that a read takes. A pack entry is one image, sound or font; a larger size is a bad or
    ///     hostile archive, and a buffer of that size could end the client.
    /// </summary>
    public const long MAX_ENTRY_BYTES = 256L * 1024 * 1024;

    /// <summary>
    ///     The most pixels of an image that a read decodes. A small file can declare a very large image, and the buffer of
    ///     its pixels could end the client; such an image is a bad entry.
    /// </summary>
    protected virtual long MaxImagePixels => 8192L * 8192;

    /// <inheritdoc />
    public AssetPackManifest Manifest { get; }

    protected AssetPack(ZipArchive archive, AssetPackManifest manifest)
    {
        Archive = archive;
        Manifest = manifest;

        //pre-index entries by full name for case-insensitive, O(1) lookup; subclasses query via HasEntry / ReadImage
        EntryIndex = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in archive.Entries)
            EntryIndex[entry.FullName] = entry;
    }

    /// <summary>
    ///     Cheap presence check — dictionary lookup only, no decode. Used by callers that need to make a routing
    ///     decision (e.g. cache-key normalization) before paying decode cost.
    /// </summary>
    protected bool HasEntry(string entryName) => EntryIndex.ContainsKey(entryName);

    /// <summary>
    ///     The full names of every entry in the archive. Lets subclasses with an extension-agnostic naming convention
    ///     (e.g. audio packs keyed by an integer id where the file extension varies) build their own lookup index.
    /// </summary>
    protected IReadOnlyCollection<string> EntryNames => EntryIndex.Keys;

    /// <inheritdoc />
    /// <remarks>
    ///     By default the keys are the names of the <c>.png</c> entries. Other files (the manifest, a README, a
    ///     <c>Thumbs.db</c> or <c>__MACOSX/</c> entry that a ZIP tool adds) are not keys, so they give no false overlap.
    /// </remarks>
    public virtual IEnumerable<string> CoverageKeys
        => EntryIndex.Keys.Where(name => name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                                         && !name.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    ///     Reads the raw, undecoded bytes of the entry with the given name, for content that is not an image (audio that
    ///     goes to SDL_mixer, a font, <c>theme.json</c>). An IO or permission failure is <see cref="PackRead.Unreadable" />,
    ///     because the next read can succeed. A bad entry is <see cref="PackRead.Missing" />, because it fails at each
    ///     read: a bad deflate stream, a compression method that .NET does not read (both an
    ///     <see cref="InvalidDataException" />), data that is shorter than the size in the archive, or a size past
    ///     <paramref name="maxBytes" />, which is not read. The archive gives no more data than that size. The CRC of the
    ///     archive is not checked: .NET does not check it for each entry, so data that it does not match is
    ///     <see cref="PackRead.Found" />.
    ///     <paramref name="bytes" /> is not null exactly when the result is <see cref="PackRead.Found" />.
    /// </summary>
    protected PackRead ReadEntry(string entryName, out byte[]? bytes, long maxBytes = MAX_ENTRY_BYTES)
    {
        bytes = null;

        if (!EntryIndex.TryGetValue(entryName, out var entry) || (entry.Length > maxBytes))
            return PackRead.Missing;

        try
        {
            using var entryStream = entry.Open();
            var read = new byte[entry.Length];
            entryStream.ReadExactly(read);
            bytes = read;

            return PackRead.Found;
        } catch (EndOfStreamException)
        {
            return PackRead.Missing;
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return PackRead.Unreadable;
        } catch (InvalidDataException)
        {
            return PackRead.Missing;
        }
    }

    /// <summary>
    ///     Decodes the image entry with the given name, as <see cref="ReadEntry" /> reads it. The full image is
    ///     decoded here, so an entry that is empty, cut short or damaged is <see cref="PackRead.Missing" />, and its caller
    ///     never shows a part of an image. <paramref name="image" /> is not null exactly when the result is
    ///     <see cref="PackRead.Found" />. The caller owns the image.
    /// </summary>
    protected PackRead ReadImage(string entryName, out SKImage? image)
    {
        image = null;

        var read = ReadEntry(entryName, out var bytes);

        if (read != PackRead.Found)
            return read;

        image = Decode(bytes!, MaxImagePixels);

        return image is null ? PackRead.Missing : PackRead.Found;
    }

    //SKImage.FromEncodedData reads only the header and throws on an empty array, so a full decode finds a damaged image
    private static SKImage? Decode(byte[] bytes, long maxPixels)
    {
        if (bytes.Length == 0)
            return null;

        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data);

        if ((codec is null) || ((long)codec.Info.Width * codec.Info.Height > maxPixels))
            return null;

        var info = codec.Info
                        .WithColorType(SKImageInfo.PlatformColorType)
                        .WithAlphaType(codec.Info.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul);
        using var bitmap = new SKBitmap();

        if (!bitmap.TryAllocPixels(info) || (codec.GetPixels(info, bitmap.GetPixels()) != SKCodecResult.Success))
            return null;

        //the decode above is only the check. the image keeps the encoded bytes and decodes when it draws, because a
        //repository can hold many images that never show
        return SKImage.FromEncodedData(data);
    }

    public virtual void Dispose() => Archive.Dispose();
}
