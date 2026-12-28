using System.IO.Compression;
using System.Text.Json;
using Brigid.Data;
using Brigid.Data.AssetPacks;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using SkiaSharp;
using Xunit;

namespace Brigid.Tests;

// BRIG-202: where a tile is on a town map. The legacy projection of _tcoord.txt, a projection that a town_maps pack
// declares in its manifest, the standard inner cutout for a pack image that declares none, and the fit of an image into
// the map area of the Map window.
[Collection("AssetPackRegistry")]
public sealed class TownMapProjectionTests : IDisposable
{
    public TownMapProjectionTests() => AssetPackRegistry.ResetForTest();

    public void Dispose() => AssetPackRegistry.ResetForTest();

    //the retail rule as the classic town map computed it, with integer division
    private static (int X, int Y) OldLegacy(TownMapEntry entry, int imgW, int imgH, int tileX, int tileY)
    {
        var imgX = entry.ImageX;
        var total = entry.TileWidth + entry.TileHeight;
        var pivotX = imgW * entry.TileHeight / total + imgX;
        var x = (imgX - 1 + imgW - pivotX) * tileX / entry.TileWidth + pivotX + (imgX - pivotX) * tileY / entry.TileHeight;
        var y = imgH * entry.TileWidth / total * tileX / entry.TileWidth + entry.Y + imgH * entry.TileHeight / total * tileY / entry.TileHeight;

        return (x, y);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(10, 0)]
    [InlineData(0, 10)]
    [InlineData(40, 37)]
    [InlineData(69, 77)]
    public void TheLegacyProjectionIsTheRetailRule(int tileX, int tileY)
    {
        var entry = new TownMapEntry(500, -74, 71, 70, 78);
        var projection = TownMapProjection.Legacy(entry, 420, 236)!;

        Assert.Equal(((float)OldLegacy(entry, 420, 236, tileX, tileY).X, (float)OldLegacy(entry, 420, 236, tileX, tileY).Y), projection.Project(tileX, tileY));
    }

    [Fact]
    public void ALegacyLineWithNoTilesHasNoProjection()
        => Assert.Null(TownMapProjection.Legacy(new TownMapEntry(500, 10, 10, 0, 5), 100, 100));

    [Fact]
    public void ADeclaredProjectionStepsHalfATileOnEachAxis()
    {
        var projection = TownMapProjection.Declared(300, 100, 20, 10);

        Assert.Equal((300f, 100f), projection.Project(0, 0));
        Assert.Equal((310f, 105f), projection.Project(1, 0));
        Assert.Equal((290f, 105f), projection.Project(0, 1));
    }

    //the map's diamond lies in the cutout of 460 × 260 at (54, 98); a wide map fills its width from the left edge
    [Theory]
    [InlineData(10, 10)]
    [InlineData(80, 65)]
    [InlineData(200, 20)]
    public void TheDefaultProjectionFitsTheMapIntoTheInnerCutout(int width, int height)
    {
        var projection = TownMapProjection.Default(width, height, 568, 406)!;
        var top = projection.Project(0, 0);
        var right = projection.Project(width, 0);
        var left = projection.Project(0, height);
        var bottom = projection.Project(width, height);

        Assert.InRange(left.X, 54f - 0.01f, 514f);
        Assert.InRange(right.X, 54f, 514f + 0.01f);
        Assert.InRange(top.Y, 98f, 358f);
        Assert.InRange(bottom.Y, 98f, 358f + 0.01f);

        if (width == 200)
            Assert.Equal(54f, left.X, 0.01f);
    }

    //a 10 × 10 map: the render is 588 × 358, so the height of the cutout limits it, and it is centred across the width
    [Fact]
    public void TheDefaultProjectionCentresTheRenderInTheCutout()
    {
        const float fit = 260f / 358;
        var projection = (DeclaredTownMapProjection)TownMapProjection.Default(10, 10, 568, 406)!;

        Assert.Equal(54 + (460 - 588 * fit) / 2, projection.Project(0, 10).X, 0.01f);
        Assert.Equal(98 + 64 * fit, projection.Project(0, 0).Y, 0.01f);
        Assert.Equal(56 * fit, projection.TileWidth, 0.001f);
    }

    [Fact]
    public void TheDefaultProjectionScalesWithTheImageWidth()
    {
        var one = TownMapProjection.Default(80, 65, 568, 406)!;
        var two = TownMapProjection.Default(80, 65, 1136, 812)!;
        var tall = TownMapProjection.Default(80, 65, 568, 515)!;

        Assert.Equal(one.Project(30, 20).X * 2, two.Project(30, 20).X, 0.01f);
        Assert.Equal(one.Project(30, 20).Y * 2, two.Project(30, 20).Y, 0.01f);
        Assert.Equal(one, tall);
        Assert.Null(TownMapProjection.Default(0, 65, 568, 406));
    }

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement;

    [Fact]
    public void TheManifestDeclaresAProjectionForAMap()
    {
        Assert.Equal(
            TownMapProjection.Declared(284, 120.5f, 12, 6),
            TownMapPack.ParseProjection(Json("""{ "projection": { "origin": [284, 120.5], "tile": [12, 6] } }""")));

        Assert.Null(TownMapPack.ParseProjection(Json("""{ "projection": { "origin": [284, 120], "tile": [0, 6] } }""")));
        Assert.Null(TownMapPack.ParseProjection(Json("""{ "projection": { "origin": [284], "tile": [12, 6] } }""")));
        Assert.Null(TownMapPack.ParseProjection(Json("""{ "projection": { "origin": ["284", 120], "tile": [12, 6] } }""")));
        Assert.Null(TownMapPack.ParseProjection(Json("""{ "projection": { "tile": [12, 6] } }""")));
        Assert.Null(TownMapPack.ParseProjection(Json("""{ "loop": false }""")));
        Assert.Null(TownMapPack.ParseProjection(Json("7")));
    }

    private static byte[] Png(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.Peru);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);

        return data.ToArray();
    }

    private static void Register(string packId, string covers, params ushort[] mapIds)
    {
        var stream = new MemoryStream();

        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
            foreach (var mapId in mapIds)
            {
                using var entry = zip.CreateEntry($"town_{mapId:D5}.png").Open();
                entry.Write(Png(4, 3));
            }

        stream.Position = 0;
        var manifest = JsonSerializer.Deserialize<AssetPackManifest>(
            $$"""{ "schema_version": 1, "content_type": "town_maps", "pack_id": "{{packId}}", "covers": { "town_maps": {{covers}} } }""")!;

        Assert.True(AssetPackRegistry.RegisterForTest(new ZipArchive(stream, ZipArchiveMode.Read), manifest));
    }

    //the pack that gives the image gives the projection, so an image never takes another pack's projection
    [Fact]
    public void TheProjectionComesFromThePackThatGivesTheImage()
    {
        Register("first", """{ "505": { "projection": { "origin": [1, 2], "tile": [4, 2] } }, "600": { "projection": { "origin": [7, 7], "tile": [6, 3] } } }""", 505);
        Register("second", """{ "505": { "projection": { "origin": [9, 9], "tile": [8, 4] } }, "600": { "projection": { "origin": [5, 5], "tile": [2, 1] } } }""", 505, 600, 700);

        Assert.Equal(PackRead.Found, AssetPackRegistry.ReadTownMap(505, out var image, out var projection));
        image!.Dispose();
        Assert.Equal(TownMapProjection.Declared(1, 2, 4, 2), projection);

        Assert.Equal(PackRead.Found, AssetPackRegistry.ReadTownMap(600, out image, out projection));
        image!.Dispose();
        Assert.Equal(TownMapProjection.Declared(5, 5, 2, 1), projection);

        Assert.Equal(PackRead.Found, AssetPackRegistry.ReadTownMap(700, out image, out projection));
        image!.Dispose();
        Assert.Null(projection);

        Assert.Equal(PackRead.Missing, AssetPackRegistry.ReadTownMap(800, out image, out projection));
        Assert.Null(image);
    }

    //a map id is a u16 on the wire; an id above 32,767 was read as a negative number (BRIG-248)
    [Fact]
    public void AHighMapIdHasItsImageAndItsProjection()
    {
        Register("high", """{ "40000": { "projection": { "origin": [1, 2], "tile": [4, 2] } } }""", 40000);

        Assert.Equal(PackRead.Found, AssetPackRegistry.ReadTownMap(40000, out var image, out var projection));
        image!.Dispose();
        Assert.Equal(TownMapProjection.Declared(1, 2, 4, 2), projection);
    }

    //a pack image with no declared projection takes the standard one of the map's size
    [Fact]
    public void APackImageWithNoProjectionTakesTheDefault()
    {
        Register("plain", "{}", 700);

        using var map = TownMapImage.Load(700, 80, 65, out _)!;

        Assert.True(map.FromPack);
        Assert.Equal(TownMapProjection.Default(80, 65, 4, 3), map.Projection);
    }
}

// BRIG-202: the fit of a town map into the map area of the Map window.
public sealed class TownMapFitTests
{
    [Theory]
    [InlineData(568, 406)]
    [InlineData(1136, 812)]
    public void TheImageFitsTheMapAreaWithNoCropAndCentred(int width, int height)
    {
        var (bounds, scale) = TownMapImage.Fit(width, height, new Rectangle(0, 0, 455, 314));

        Assert.Equal(314f / 406 * 568 / width, scale, 0.0001f);
        Assert.Equal(new Rectangle(8, 0, 439, 314), bounds);
    }
}
