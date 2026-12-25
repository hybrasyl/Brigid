#region
using Brigid.Data.AssetPacks;
using Brigid.Rendering;
using SkiaSharp;
using Xunit;
using static Brigid.Tests.TestPacks;
#endregion

namespace Brigid.Tests;

/// <summary>
///     The crops of the pack creature frames (BRIG-178, BRIG-227): a frame that could not be read when the box was made
///     grows the box when it reads later, and every frame then has the new crop. A creature with no box waits for its
///     own retry time, which the caller does not count as a miss of the frame.
/// </summary>
public sealed class PackCreatureCropsTests
{
    private const string NORTH = "creature_sprites/creature_00007/stand/n_001.png";
    private const string EAST = "creature_sprites/creature_00007/stand/e_001.png";

    private long Now = 1_000;

    private static byte[] PngWithDot(int x, int y)
    {
        using var bitmap = new SKBitmap(8, 8);
        bitmap.Erase(SKColors.Transparent);
        bitmap.SetPixel(x, y, SKColors.Red);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);

        return data.ToArray();
    }

    private static CreaturePack PackOf(Dictionary<string, byte[]> entries)
        => new(Archive(entries).Archive, Manifest("creature_sprites", "test"));

    //a creature whose east frame cannot be read while the stream fails
    private static (CreaturePack Pack, FlakyStream Stream) CreatureWithFlakyEast()
    {
        (var archive, var stream) = Archive(new() { [NORTH] = PngWithDot(1, 2), [EAST] = PngWithDot(5, 6) });
        stream.FailFrom = LocalHeaderOffset(stream.GetBuffer(), 1);

        return (new CreaturePack(archive, Manifest("creature_sprites", "test")), stream);
    }

    private static (int Width, int Height) Crop(PackCreatureCrops crops, CreaturePack pack, int frame, out bool grew)
    {
        Assert.Equal(PackCropResult.Cropped, crops.Crop(pack, 7, frame, out var image, out grew));

        using (image)
            return (image!.Width, image.Height);
    }

    [Fact]
    public void ALateFrameOutsideTheBox_GrowsTheBox_AndEveryFrameHasTheNewCrop()
    {
        (var pack, var stream) = CreatureWithFlakyEast();
        var crops = new PackCreatureCrops(() => Now);

        stream.Failure = static () => new IOException("the disk is gone");

        Assert.Equal((1, 1), Crop(crops, pack, 0, out var grew));
        Assert.False(grew);
        Assert.Equal(PackCropResult.FrameFailed, crops.Crop(pack, 7, 1, out _, out _));

        stream.Failure = null;

        Assert.Equal((5, 5), Crop(crops, pack, 1, out grew));
        Assert.True(grew);
        Assert.Equal((5, 5), Crop(crops, pack, 0, out grew));
        Assert.False(grew);
        Assert.True(crops.TryGetBox(pack, 7, out var box));
        Assert.Equal(5, box.Height);
    }

    [Fact]
    public void ABoxOfEveryFrame_DoesNotGrow()
    {
        (var pack, _) = CreatureWithFlakyEast();
        var crops = new PackCreatureCrops(() => Now);

        Assert.Equal((5, 5), Crop(crops, pack, 0, out var grew));
        Assert.False(grew);
        Assert.Equal((5, 5), Crop(crops, pack, 1, out grew));
        Assert.False(grew);
    }

    [Fact]
    public void ACreatureWithNoFrameRead_Waits_UntilItsRetryTime()
    {
        (var archive, var stream) = Archive(new() { [NORTH] = PngWithDot(1, 2) });
        var pack = new CreaturePack(archive, Manifest("creature_sprites", "test"));
        var crops = new PackCreatureCrops(() => Now);

        stream.Failure = static () => new IOException("the disk is gone");

        Assert.Equal(PackCropResult.CreatureWaits, crops.Crop(pack, 7, 0, out var image, out _));
        Assert.Null(image);
        Assert.False(crops.TryGetBox(pack, 7, out _));

        stream.Failure = null;

        Assert.Equal(PackCropResult.CreatureWaits, crops.Crop(pack, 7, 0, out _, out _));

        Now += MissedKeys<int>.RETRY_MS;

        Assert.Equal((1, 1), Crop(crops, pack, 0, out _));
    }

    [Fact]
    public void AFramePastThePairs_Fails()
    {
        (var pack, _) = CreatureWithFlakyEast();

        Assert.Equal(PackCropResult.FrameFailed, new PackCreatureCrops().Crop(pack, 7, 2, out var image, out _));
        Assert.Null(image);
    }

    [Fact]
    public void TheBoxHeight_IsTheHeightOfEveryCroppedFrame_WithNoFrameCropped()
    {
        (var pack, _) = CreatureWithFlakyEast();

        Assert.True(new PackCreatureCrops().TryGetBox(pack, 7, out var box));
        Assert.Equal(new SKRectI(1, 2, 6, 7), box);
    }

    [Fact]
    public void ABoxOfEveryFrame_IsAllRead()
    {
        var pack = PackOf(new() { [NORTH] = PngWithDot(1, 2), [EAST] = PngWithDot(5, 6) });

        (var box, var allRead) = PackCreatureCrops.ComputeUnionBox(pack, 7, pack.GetPairCount(7));

        Assert.True(allRead);
        Assert.Equal(new SKRectI(1, 2, 6, 7), box);
    }

    [Fact]
    public void AFrameThatCannotBeRead_IsNotAllRead()
    {
        (var pack, var stream) = CreatureWithFlakyEast();
        stream.Failure = static () => new IOException("the disk is gone");

        (var box, var allRead) = PackCreatureCrops.ComputeUnionBox(pack, 7, pack.GetPairCount(7));

        Assert.False(allRead);
        Assert.Equal(new SKRectI(1, 2, 2, 3), box);
    }

    [Fact]
    public void ABadFrame_IsAllRead_BecauseItNeverShows()
    {
        var pack = PackOf(new() { [NORTH] = PngWithDot(1, 2), [EAST] = [1, 2, 3] });

        (var box, var allRead) = PackCreatureCrops.ComputeUnionBox(pack, 7, pack.GetPairCount(7));

        Assert.True(allRead);
        Assert.Equal(new SKRectI(1, 2, 2, 3), box);
    }

    [Fact]
    public void ALateFrame_GrowsTheBoxToHoldAllOfItsPixels()
        => Assert.Equal(new SKRectI(1, 2, 6, 7), PackCreatureCrops.GrowBox(new SKRectI(1, 2, 2, 3), new SKRectI(5, 6, 6, 7)));

    [Fact]
    public void ACropInsideTheFrame_IsTheSubset()
    {
        using var image = SKImage.FromEncodedData(PngWithDot(1, 2));
        using var cropped = PackCreatureCrops.CropTo(image, new SKRectI(1, 2, 3, 5));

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
        using var cropped = PackCreatureCrops.CropTo(image, new SKRectI(1, 2, right, bottom));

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
        => Assert.Equal(new SKRectI(1, 2, 2, 3), PackCreatureCrops.GrowBox(new SKRectI(1, 2, 2, 3), SKRectI.Empty));
}
