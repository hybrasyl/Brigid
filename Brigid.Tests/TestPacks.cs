#region
using System.Buffers.Binary;
using System.IO.Compression;
using Brigid.Data.AssetPacks;
using SkiaSharp;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     Asset packs in memory for the tests of the pack reads (BRIG-15, BRIG-227): an archive on a stream that can fail
///     while a test says so, its registration, and the PNG entries with their colour. A test that registers a pack joins
///     the <c>AssetPackRegistry</c> collection, because the registry is static.
/// </summary>
internal static class TestPacks
{
    public static AssetPackManifest Manifest(string contentType, string packId)
        => new() { SchemaVersion = 1, PackId = packId, ContentType = contentType };

    public static AssetPackManifest Manifest(string contentType, string packId, int priority)
        => new() { SchemaVersion = 1, PackId = packId, ContentType = contentType, Priority = priority };

    /// <summary>Registers an archive of <paramref name="entries" /> and gives its stream, so the test can make it fail.</summary>
    public static FlakyStream Register(string contentType, string packId, Dictionary<string, byte[]> entries, AssetPackManifest? manifest = null)
    {
        (var archive, var stream) = Archive(entries);
        Assert.True(AssetPackRegistry.RegisterForTest(archive, manifest ?? Manifest(contentType, packId)));

        return stream;
    }

    /// <summary>
    ///     An archive of <paramref name="entries" />, in the order given. <paramref name="edit" /> changes the bytes of the
    ///     archive before it is read, for an archive that a ZIP tool does not make.
    /// </summary>
    public static (ZipArchive Archive, FlakyStream Stream) Archive(Dictionary<string, byte[]> entries, Action<byte[]>? edit = null)
    {
        var stream = new FlakyStream();

        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
            foreach ((var name, var bytes) in entries)
            {
                using var entry = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
                entry.Write(bytes);
            }

        edit?.Invoke(stream.GetBuffer());
        stream.Position = 0;
        var archive = new ZipArchive(stream, ZipArchiveMode.Read);

        //the archive reads its central directory at the first use of its entries; read it now, so a failure that a test
        //sets later reaches the entry read and not the list
        Assert.Equal(entries.Count, archive.Entries.Count);

        return (archive, stream);
    }

    /// <summary>Writes a pack file with <paramref name="entries" />.</summary>
    public static void WriteFile(string path, Dictionary<string, byte[]> entries)
    {
        (var archive, var stream) = Archive(entries);

        using (archive)
            File.WriteAllBytes(path, stream.ToArray());
    }

    public static byte[] Png(SKColor color, int size = 2)
    {
        using var bitmap = new SKBitmap(size, size);
        bitmap.Erase(color);

        return Png(bitmap);
    }

    public static byte[] Png(SKBitmap bitmap)
    {
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);

        return data.ToArray();
    }

    public const uint LOCAL_HEADER = 0x04034b50;

    /// <summary>The offset of local header <paramref name="index" /> (from 0) in an archive, for <see cref="FlakyStream.FailFrom" />.</summary>
    public static long LocalHeaderOffset(byte[] buffer, int index) => SignatureOffset(buffer, LOCAL_HEADER, index);

    /// <summary>The offset of the record <paramref name="index" /> (from 0) whose signature is <paramref name="signature" />.</summary>
    public static int SignatureOffset(byte[] buffer, uint signature, int index)
    {
        var left = index;

        for (var at = 0; at <= buffer.Length - 4; at++)
            if ((BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(at)) == signature) && (left-- == 0))
                return at;

        throw new InvalidOperationException($"no header {index} with signature {signature:X8}");
    }

    /// <summary>The colour of the top left pixel of <paramref name="image" />, which it disposes.</summary>
    public static SKColor ColorOf(SKImage? image)
    {
        Assert.NotNull(image);

        using (image)
        {
            using var bitmap = SKBitmap.FromImage(image);

            return bitmap.GetPixel(0, 0);
        }
    }

    /// <summary>
    ///     A stream whose reads throw <see cref="Failure" /> while it is set, as a disk that goes away or a file whose access
    ///     changes does. With <see cref="FailFrom" /> set, only a read that starts at or after that offset fails, so one
    ///     entry of an archive fails and the entries before it read.
    /// </summary>
    internal sealed class FlakyStream : MemoryStream
    {
        public Func<Exception>? Failure { get; set; }

        public long FailFrom { get; set; }

        /// <summary>The number of reads of the stream, so a test can tell whether an entry was read again.</summary>
        public int Reads { get; private set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            ThrowIfFailing();

            return base.Read(buffer, offset, count);
        }

        public override int Read(Span<byte> buffer)
        {
            ThrowIfFailing();

            return base.Read(buffer);
        }

        public override int ReadByte()
        {
            ThrowIfFailing();

            return base.ReadByte();
        }

        private void ThrowIfFailing()
        {
            Reads++;

            if ((Failure is { } failure) && (Position >= FailFrom))
                throw failure();
        }
    }
}
