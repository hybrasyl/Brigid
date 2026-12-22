#region
using Brigid.Data.AssetPacks;
using Brigid.Rendering;
using SkiaSharp;
using Xunit;
using static Brigid.Tests.TestPacks;
#endregion

namespace Brigid.Tests;

/// <summary>
///     The static_tiles part of the map preload (BRIG-227): a tile whose pack read is unreadable stays out of the atlas,
///     also with a later pack's image, which goes to the runtime cache with the tile, so the runtime path draws it and
///     reads it again at its retry time. And the culling margin of a tall foreground.
/// </summary>
[Collection("AssetPackRegistry")]
public sealed class MapRendererPackTilesTests : IDisposable
{
    public MapRendererPackTilesTests() => AssetPackRegistry.ResetForTest();

    public void Dispose() => AssetPackRegistry.ResetForTest();

    [Fact]
    public void AnUnreadableTile_StaysOutOfTheAtlas_AndOutOfTheLegacyTiles()
    {
        var higher = Register(
            "static_tiles",
            "higher",
            new() { ["floor00007.png"] = Png(SKColors.Red) },
            Manifest("static_tiles", "higher", 200));
        Register("static_tiles", "lower", new() { ["floor00007.png"] = Png(SKColors.Blue), ["floor00008.png"] = Png(SKColors.Blue, 3) });

        var legacy = new Dictionary<int, string> { [7] = "legacy", [8] = "legacy", [9] = "legacy" };
        var images = new Dictionary<int, SKImage>();
        var unreadable = new Dictionary<int, SKImage?>();

        higher.Failure = static () => new IOException("the disk is gone");

        var tallest = MapRenderer.TakePackTiles([7, 8, 9], legacy, static _ => false, AssetPackRegistry.ReadFloorImage, images, unreadable);

        Assert.Equal([8], images.Keys);
        Assert.Equal([9], legacy.Keys);
        Assert.Equal([7], unreadable.Keys);
        Assert.Equal(2, unreadable[7]?.Width);
        Assert.Equal(3, tallest);

        foreach (var image in images.Values.Concat(unreadable.Values))
            image?.Dispose();
    }

    [Fact]
    public void ACyclingTileWithLegacyArt_KeepsItsLegacyArt()
    {
        Register("static_tiles", "tiles", new() { ["floor00007.png"] = Png(SKColors.Red) });

        var legacy = new Dictionary<int, string> { [7] = "legacy" };
        var images = new Dictionary<int, SKImage>();

        MapRenderer.TakePackTiles([7], legacy, static _ => true, AssetPackRegistry.ReadFloorImage, images, new());

        Assert.Empty(images);
        Assert.Equal([7], legacy.Keys);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(14, 1)]
    [InlineData(15, 2)]
    [InlineData(200, 15)]
    public void TheMargin_CoversTheHeightInRowsOf14Pixels(int height, int rows) => Assert.Equal(rows, MapRenderer.MarginRowsFor(height));
}
