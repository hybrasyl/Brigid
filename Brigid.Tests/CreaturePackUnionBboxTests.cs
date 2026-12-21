#region
using System.IO.Compression;
using Brigid.Data.AssetPacks;
using Brigid.Rendering;
using SkiaSharp;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-178: the union bbox of a pack creature says whether it read every frame, so the renderer does not keep a box
///     that does not contain a frame that could not be read.
/// </summary>
public sealed class CreaturePackUnionBboxTests
{
    private const string NORTH = "creature_sprites/creature_00007/stand/n_001.png";
    private const string EAST = "creature_sprites/creature_00007/stand/e_001.png";

    private static byte[] PngWithDot(int x, int y)
    {
        using var bitmap = new SKBitmap(8, 8);
        bitmap.Erase(SKColors.Transparent);
        bitmap.SetPixel(x, y, SKColors.Red);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);

        return data.ToArray();
    }

    private static CreaturePack Pack(Dictionary<string, byte[]> entries)
    {
        var stream = new MemoryStream();

        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
            foreach ((var name, var bytes) in entries)
            {
                using var entry = zip.CreateEntry(name).Open();
                entry.Write(bytes);
            }

        stream.Position = 0;

        return new CreaturePack(
            new ZipArchive(stream, ZipArchiveMode.Read),
            new AssetPackManifest { SchemaVersion = 1, PackId = "test", ContentType = "creature_sprites" });
    }

    [Fact]
    public void ABoxOfEveryFrame_IsAllRead()
    {
        var pack = Pack(new() { [NORTH] = PngWithDot(1, 2), [EAST] = PngWithDot(5, 6) });

        (var box, var allRead) = CreatureRenderer.ComputePackUnionBbox(pack, 7, pack.GetPairCount(7));

        Assert.True(allRead);
        Assert.Equal(new SKRectI(1, 2, 6, 7), box);
    }

    [Fact]
    public void AFrameThatCannotBeRead_IsNotAllRead()
    {
        var pack = Pack(new() { [NORTH] = PngWithDot(1, 2), [EAST] = [1, 2, 3] });

        (var box, var allRead) = CreatureRenderer.ComputePackUnionBbox(pack, 7, pack.GetPairCount(7));

        Assert.False(allRead);
        Assert.Equal(new SKRectI(1, 2, 2, 3), box);
    }

    [Fact]
    public void ALateFrame_GrowsTheBoxToHoldAllOfItsPixels()
        => Assert.Equal(new SKRectI(1, 2, 6, 7), CreatureRenderer.GrowBox(new SKRectI(1, 2, 2, 3), new SKRectI(5, 6, 6, 7)));

    [Fact]
    public void ACropInsideTheFrame_IsTheSubset()
    {
        using var image = SKImage.FromEncodedData(PngWithDot(1, 2));
        using var cropped = CreatureRenderer.CropTo(image, new SKRectI(1, 2, 3, 5));

        Assert.NotNull(cropped);
        Assert.Equal((2, 3), (cropped.Width, cropped.Height));
        Assert.Equal(SKColors.Red, PixelOf(cropped, 0, 0));
    }

    [Theory]
    [InlineData(12, 12)]
    [InlineData(12, 5)]
    [InlineData(3, 12)]
    public void ACropPastASmallerFrame_IsPaddedToTheBox(int right, int bottom)
    {
        using var image = SKImage.FromEncodedData(PngWithDot(1, 2));
        using var cropped = CreatureRenderer.CropTo(image, new SKRectI(1, 2, right, bottom));

        Assert.NotNull(cropped);
        Assert.Equal((right - 1, bottom - 2), (cropped.Width, cropped.Height));
        Assert.Equal(SKColors.Red, PixelOf(cropped, 0, 0));
        Assert.Equal(0, PixelOf(cropped, right - 2, bottom - 3).Alpha);
    }

    private static SKColor PixelOf(SKImage image, int x, int y)
    {
        using var bitmap = SKBitmap.FromImage(image);

        return bitmap.GetPixel(x, y);
    }

    [Fact]
    public void ALateFrameWithNoPixel_KeepsTheBox()
        => Assert.Equal(new SKRectI(1, 2, 2, 3), CreatureRenderer.GrowBox(new SKRectI(1, 2, 2, 3), SKRectI.Empty));
}
