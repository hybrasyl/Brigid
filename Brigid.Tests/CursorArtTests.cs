#region
using Brigid.Data.AssetPacks;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using SkiaSharp;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-217: the cursor is the theme's <c>cursor.*</c> part, else Brigid's own image, and never legacy art. A theme
///     part has the size of its image at the theme's density, and its hotspot is the part's <c>hotspot</c>, else the scan
///     of the image. A part that cannot be a cursor gives Brigid's own. The cursor draws at native pixels from the exact
///     pointer position, with one scale on both axes.
/// </summary>
[Collection("FontEngine")]
public sealed class CursorArtTests : IDisposable
{
    private UiThemePack? Theme;

    public void Dispose()
    {
        AssetPackRegistry.SetUiThemeForTests(null);
        BuiltInArt.SetEnabledForTests(true);
        Theme?.Dispose();
    }

    [Theory]
    [InlineData(ThemeRoles.CursorPointer)]
    [InlineData(ThemeRoles.CursorHand)]
    public void WithNoThemeTheCursorIsBrigidsOwn(string role)
    {
        Assert.True(CursorArt.TryGetLayout(role, out var size, out _, out var fromTheme));

        Assert.False(fromTheme);
        Assert.Equal(new Vector2(CursorArt.BUILT_IN_SIZE), size);
    }

    //the hotspot of each built-in cursor is on the ink of its PNG, and within 1 logical px of the point that the scan finds
    //(the outline goes half a unit past the tip, and the round tip of the finger starts with faint pixels at its left). A
    //change to an SVG that moves a tip fails here
    [Theory]
    [InlineData(ThemeRoles.CursorPointer)]
    [InlineData(ThemeRoles.CursorHand)]
    public void TheBuiltInHotspotIsTheTipOfItsImage(string role)
    {
        CursorArt.TryGetLayout(role, out _, out var hotspot, out _);

        using var stream = typeof(BuiltInArt).Assembly.GetManifestResourceStream($"Brigid.Rendering.BuiltIn.{role}.png")!;
        using var bitmap = SKBitmap.Decode(stream);
        var density = (float)bitmap.Width / CursorArt.BUILT_IN_SIZE;

        Assert.True(bitmap.GetPixel((int)(hotspot.X * density), (int)(hotspot.Y * density)).Alpha > 0, $"no ink at the hotspot of {role}");

        var alpha = new byte[bitmap.Width * bitmap.Height];

        for (var y = 0; y < bitmap.Height; y++)
            for (var x = 0; x < bitmap.Width; x++)
                alpha[y * bitmap.Width + x] = bitmap.GetPixel(x, y).Alpha;

        var scanned = CursorArt.ScanHotspot(alpha, bitmap.Width)!.Value;

        Assert.InRange(hotspot.X - scanned.X / density, -1f, 1f);
        Assert.InRange(hotspot.Y - scanned.Y / density, -1f, 1f);
    }

    [Fact]
    public void AThemePartReplacesTheBuiltInCursor()
    {
        //a 64 by 48 image at density 4 is a 16 by 12 logical cursor, with the hotspot that the part gives
        InstallTheme("""{ "density": 4, "parts": { "cursor.pointer": { "file": "p.png", "hotspot": [8, 4] } } }""", ("p.png", Image(64, 48, 0, 0)));

        Assert.True(CursorArt.TryGetLayout(ThemeRoles.CursorPointer, out var size, out var hotspot, out var fromTheme));

        Assert.True(fromTheme);
        Assert.Equal(new Vector2(16f, 12f), size);
        Assert.Equal(new Vector2(2f, 1f), hotspot);
    }

    //the cursor layouts follow ThemeArt.Generation, which a change of theme steps (BRIG-227)
    [Fact]
    public void AChangeOfThemeGivesTheCursorOfTheNewTheme()
    {
        InstallTheme("""{ "density": 4, "parts": { "cursor.pointer": { "file": "p.png" } } }""", ("p.png", Image(64, 48, 0, 0)));
        Assert.True(CursorArt.TryGetLayout(ThemeRoles.CursorPointer, out var size, out _, out _));
        Assert.Equal(new Vector2(16f, 12f), size);

        var first = Theme;
        InstallTheme("""{ "density": 4, "parts": { "cursor.pointer": { "file": "p.png" } } }""", ("p.png", Image(32, 40, 0, 0)));
        first?.Dispose();

        Assert.True(CursorArt.TryGetLayout(ThemeRoles.CursorPointer, out size, out _, out _));
        Assert.Equal(new Vector2(8f, 10f), size);
    }

    [Fact]
    public void ARoleThatTheThemeDoesNotHaveIsBrigidsOwn()
    {
        InstallTheme("""{ "parts": { "cursor.pointer": { "file": "p.png" } } }""", ("p.png", Image(16, 16, 0, 0)));

        Assert.True(CursorArt.TryGetLayout(ThemeRoles.CursorHand, out _, out _, out var fromTheme));

        Assert.False(fromTheme);
    }

    [Theory]
    //an entry that does not decode
    [InlineData(1, 1, false)]
    //an image with no visible pixel: with it, the player would have no cursor at all
    [InlineData(16, 16, true)]
    //an image larger than 64 logical px at density 1
    [InlineData(65, 16, false)]
    public void APartThatCannotBeACursorIsBrigidsOwn(int width, int height, bool transparent)
    {
        var bytes = (width, height) == (1, 1) ? new byte[] { 1, 2, 3 } : transparent ? Image(width, height) : Image(width, height, 0, 0);
        InstallTheme("""{ "parts": { "cursor.pointer": { "file": "p.png" } } }""", ("p.png", bytes));

        Assert.True(CursorArt.TryGetLayout(ThemeRoles.CursorPointer, out var size, out _, out var fromTheme));

        Assert.False(fromTheme);
        Assert.Equal(new Vector2(CursorArt.BUILT_IN_SIZE), size);
    }

    //a thin line fell between the pixels that nearest filtering sampled at a smaller size: the review's crosshair had no
    //visible pixel at 1x and 2x, and the system cursor stayed hidden. A draw that shrinks the art now filters
    [Fact]
    public void AThinLineOfANearestThemeCursorShowsAtEverySize()
    {
        using var bitmap = new SKBitmap(64, 64);
        bitmap.Erase(SKColors.Transparent);

        for (var i = 0; i < 64; i++)
        {
            bitmap.SetPixel(i, 31, SKColors.White);
            bitmap.SetPixel(31, i, SKColors.White);
        }

        InstallTheme("""{ "density": 4, "filter": "nearest", "parts": { "cursor.pointer": { "file": "p.png" } } }""", ("p.png", Encode(bitmap)));

        foreach (var scale in new[] { 1f, 1.5f, 2f, 3f })
        {
            var size = (int)(16 * scale);
            using var composite = ThemeArt.CompositeActivePart(ThemeRoles.CursorPointer, size, size, scale, scale);

            Assert.True(composite is not null && ThemeArt.HasVisiblePixel(composite), $"no visible pixel at {scale}x");
        }
    }

    //a part with no visible pixel at the size that it draws at gives Brigid's own art there: an alpha of 1 shrinks to 0. The
    //rule is for a role that has Brigid's own art (a cursor, an icon): the same art for a frame is drawn
    [Fact]
    public void APartWithNoVisiblePixelGivesBrigidsOwnArt()
    {
        using var bitmap = new SKBitmap(64, 64);
        bitmap.Erase(SKColors.Transparent);
        bitmap.SetPixel(10, 10, new SKColor(255, 255, 255, 1));
        InstallTheme(
            """{ "density": 4, "parts": { "cursor.pointer": { "file": "p.png" }, "cursor.hand": { "file": "p.png" }, "icon.status.awake": { "file": "p.png" }, "frame.panel": { "file": "p.png" } } }""",
            ("p.png", Encode(bitmap)));

        Assert.Null(ThemeArt.CompositeActivePart(ThemeRoles.CursorPointer, 16, 16, 1f, 1f));
        Assert.Null(ThemeArt.CompositeActivePart(ThemeRoles.CursorHand, 16, 16, 1f, 1f));
        Assert.Null(ThemeArt.CompositeActivePart(ThemeRoles.StatusAwake, 16, 16, 1f, 1f));

        using var panel = ThemeArt.CompositeActivePart(ThemeRoles.FramePanel, 16, 16, 1f, 1f);
        Assert.NotNull(panel);
    }

    //a nine-slice part took one filter from its art scale, so an edge that shrinks to fit a narrow control kept nearest
    //sampling and skipped its thin lines. Each piece now takes the filter of its own scale
    [Fact]
    public void AShrunkEdgeOfANearestSlicedPartFilters()
    {
        using var bitmap = new SKBitmap(64, 8);
        bitmap.Erase(SKColors.Transparent);

        for (var x = 4; x < 60; x += 2)
            for (var y = 0; y < 4; y++)
                bitmap.SetPixel(x, y, SKColors.White);

        InstallTheme(
            """{ "density": 1, "filter": "nearest", "parts": { "frame.panel": { "file": "f.png", "slice": [4, 4, 4, 4] } } }""",
            ("f.png", Encode(bitmap)));

        using var composite = ThemeArt.CompositeActivePart(ThemeRoles.FramePanel, 30, 8, 1f, 1f);
        var alpha = ThemeArt.ReadAlpha(composite!)!;
        var edge = Enumerable.Range(4, 22).Select(x => alpha[x]);

        Assert.Contains(edge, value => value is > 0 and < 255);
    }

    //one filter served both axes of a piece: an edge that shrinks along its length was blurred across its width too. The
    //edge now shrinks with a linear draw first, then enlarges with the nearest draw
    [Fact]
    public void AnEdgeThatShrinksAlongItsLengthStaysSharpAcrossItsWidth()
    {
        using var bitmap = new SKBitmap(64, 8);
        bitmap.Erase(SKColors.Transparent);

        for (var x = 0; x < 64; x++)
            for (var y = 0; y < 2; y++)
                bitmap.SetPixel(x, y, SKColors.White);

        InstallTheme(
            """{ "density": 1, "filter": "nearest", "parts": { "frame.panel": { "file": "f.png", "slice": [4, 4, 4, 4] } } }""",
            ("f.png", Encode(bitmap)));

        //at 2x the top edge is 8 px high, and the 56 px of its length go into 24 px
        using var composite = ThemeArt.CompositeActivePart(ThemeRoles.FramePanel, 40, 24, 2f, 2f);
        var alpha = ThemeArt.ReadAlpha(composite!)!;
        var column = Enumerable.Range(0, 8).Select(y => alpha[y * 40 + 20]).ToArray();

        Assert.Equal(new byte[] { 255, 255, 255, 255, 0, 0, 0, 0 }, column);
    }

    //a theme hides an icon with a part that has no visible pixel: the rule gives Brigid's own art only for art that is lost
    [Fact]
    public void AnEmptyIconPartHidesTheIcon()
    {
        InstallTheme("""{ "parts": { "icon.status.awake": { "file": "p.png" } } }""", ("p.png", Image(16, 16)));

        using var composite = ThemeArt.CompositeActivePart(ThemeRoles.StatusAwake, 16, 16, 1f, 1f);

        Assert.NotNull(composite);
        Assert.False(ThemeArt.HasVisiblePixel(composite!));
    }

    //a stretched part of a nearest theme that is narrower than its art: one sampler blurred the axis that enlarges. A width
    //that halves to a size that does not come back exactly in float (13 to 7) missed the fix
    [Theory]
    [InlineData(64, 24)]
    [InlineData(13, 4)]
    public void AStretchedPartThatShrinksOnOneAxisStaysSharpOnTheOther(int artWidth, int width)
    {
        using var bitmap = new SKBitmap(artWidth, 8);
        bitmap.Erase(SKColors.Transparent);

        for (var x = 0; x < artWidth; x++)
            for (var y = 0; y < 4; y++)
                bitmap.SetPixel(x, y, SKColors.White);

        InstallTheme("""{ "density": 1, "filter": "nearest", "parts": { "frame.panel": { "file": "f.png" } } }""", ("f.png", Encode(bitmap)));

        using var composite = ThemeArt.CompositeActivePart(ThemeRoles.FramePanel, width, 16, 2f, 2f);
        var alpha = ThemeArt.ReadAlpha(composite!)!;
        var column = Enumerable.Range(0, 16).Select(y => alpha[y * width + width / 2]).ToArray();

        Assert.Equal(Enumerable.Repeat((byte)255, 8).Concat(Enumerable.Repeat((byte)0, 8)).ToArray(), column);
    }

    //a tiled edge in a window that is not 4:3: the scale shrinks along the edge and enlarges across it
    [Fact]
    public void ATiledEdgeThatShrinksOnOneAxisStaysSharpOnTheOther()
    {
        using var bitmap = new SKBitmap(64, 8);
        bitmap.Erase(SKColors.Transparent);

        for (var x = 0; x < 64; x++)
            for (var y = 0; y < 2; y++)
                bitmap.SetPixel(x, y, SKColors.White);

        InstallTheme(
            """{ "density": 2, "filter": "nearest", "parts": { "frame.panel": { "file": "f.png", "slice": [4, 4, 4, 4], "tile": true } } }""",
            ("f.png", Encode(bitmap)));

        //art scale 0.75 along the edge and 2 across it: the top edge is 8 px high
        using var composite = ThemeArt.CompositeActivePart(ThemeRoles.FramePanel, 60, 24, 1.5f, 4f);
        var alpha = ThemeArt.ReadAlpha(composite!)!;

        Assert.Equal(new byte[] { 255, 255, 255, 255, 0, 0, 0, 0 }, Enumerable.Range(0, 8).Select(y => alpha[y * 60 + 30]).ToArray());
    }

    //a nearest theme keeps its pixels where the art is enlarged, and filters where it shrinks
    [Theory]
    [InlineData(UiThemeFilter.Nearest, 2f, 2f, SKFilterMode.Nearest)]
    [InlineData(UiThemeFilter.Nearest, 1f, 1f, SKFilterMode.Nearest)]
    [InlineData(UiThemeFilter.Nearest, 0.75f, 2f, SKFilterMode.Linear)]
    [InlineData(UiThemeFilter.Linear, 2f, 2f, SKFilterMode.Linear)]
    public void NearestSamplingIsOnlyForADrawThatEnlarges(UiThemeFilter filter, float scaleX, float scaleY, SKFilterMode expected)
        => Assert.Equal(expected, ThemeArt.SamplingFor(filter, scaleX, scaleY).Filter);

    [Fact]
    public void WithNoArtThereIsNoCursor()
    {
        BuiltInArt.SetEnabledForTests(false);

        Assert.False(CursorArt.TryGetLayout(ThemeRoles.CursorPointer, out _, out _, out _));
    }

    [Fact]
    public void APartWithNoHotspotTakesTheScanOfItsImage()
    {
        //the first visible pixel is at 6, 3 in art pixels, 3, 1.5 at density 2
        InstallTheme("""{ "density": 2, "parts": { "cursor.hand": { "file": "h.png" } } }""", ("h.png", Image(32, 32, 6, 3)));

        Assert.True(CursorArt.TryGetLayout(ThemeRoles.CursorHand, out _, out var hotspot, out _));

        Assert.Equal(new Vector2(3f, 1.5f), hotspot);
    }

    [Fact]
    public void AHotspotOutsideTheImageIsHeldInsideIt()
    {
        using var image = SKImage.FromEncodedData(Image(10, 10, 0, 0));
        var part = new UiThemePart("p.png", null, UiThemeFit.Stretch, false, Hotspot: new SKPointI(40, 12));

        var (_, hotspot) = CursorArt.PartLayout(ThemeRoles.CursorPointer, part, image, 1f)!.Value;

        Assert.Equal(new Vector2(9f, 9f), hotspot);
    }

    [Fact]
    public void TheScanTakesTheFirstVisiblePixelInReadingOrder()
    {
        //a hand: the finger tip at (2, 0) is the first visible pixel; the thumb at (0, 2) is further left, but lower
        byte[] alpha =
        [
            0, 0, 255, 0,
            0, 0, 0, 0,
            9, 0, 0, 0
        ];

        Assert.Equal(new SKPointI(2, 0), CursorArt.ScanHotspot(alpha, 4));
    }

    [Fact]
    public void AnImageWithNoVisiblePixelHasNoHotspot()
    {
        Assert.Null(CursorArt.ScanHotspot(new byte[16], 4));
        Assert.Null(CursorArt.ScanHotspot([], 0));
    }

    [Theory]
    //at 2x: (100.5, 50.25) * 2 - (1, 1) * 2 = (199, 98.5), and a half pixel rounds up to 99
    [InlineData(2f, 2f, 199, 99, 32, 32)]
    //at 1.5x the cursor is 24 native px, and the fractional part of the pointer moves it by native pixels
    [InlineData(1.5f, 1.5f, 149, 74, 24, 24)]
    //a maximized window that is not 4:3: the pointer goes to native pixels at each axis' scale, and the cursor keeps its
    //shape at the smaller scale, 2: (100.5 * 3 - 2, 50.25 * 2 - 2) = (299.5, 98.5)
    [InlineData(3f, 2f, 300, 99, 32, 32)]
    public void TheCursorDrawsAtNativePixelsFromTheExactPointer(float scaleX, float scaleY, int x, int y, int width, int height)
        => Assert.Equal(
            new Rectangle(x, y, width, height),
            CursorArt.NativeBounds(new Vector2(100.5f, 50.25f), new Vector2(16f), new Vector2(1f), scaleX, scaleY));

    [Fact]
    public void TheCursorMovesByEvenSteps()
    {
        //at 1.5x a hotspot of 1 puts the left edge on a half pixel (13.5, 16.5, 19.5, 22.5) at each step of 2 pointer
        //pixels; each step must move the cursor 3 native px, not 2 then 4 as a round to even does
        var edges = Enumerable.Range(0, 4)
                              .Select(step => CursorArt.NativeBounds(new Vector2(10 + 2 * step, 0), new Vector2(16f), new Vector2(1f), 1.5f, 1.5f).X)
                              .ToArray();

        Assert.Equal([14, 17, 20, 23], edges);
    }

    //a change to no theme kept the decoded art of the old theme in memory: the caches emptied only for another pack
    [Fact]
    public void AChangeToNoThemeFreesTheArtOfTheOldTheme()
    {
        InstallTheme("""{ "parts": { "cursor.pointer": { "file": "p.png" } } }""", ("p.png", Image(16, 16, 0, 0)));
        Assert.True(ThemeArt.TryGetPartSource(ThemeRoles.CursorPointer, out _, out var image, out _));

        AssetPackRegistry.SetUiThemeForTests(null);

        Assert.False(ThemeArt.HasPart(ThemeRoles.CursorPointer));
        Assert.Equal(IntPtr.Zero, image.Handle);
    }

    private static byte[] Encode(SKBitmap bitmap)
    {
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);

        return data.ToArray();
    }

    private void InstallTheme(string json, params (string Name, byte[] Bytes)[] entries)
    {
        Theme = UiThemeTests.BuildPack(json, entries);
        AssetPackRegistry.SetUiThemeForTests(Theme);
    }

    //a transparent PNG, with one visible pixel at (x, y) when they are given
    private static byte[] Image(int width, int height, int x = -1, int y = -1)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.Transparent);

        if (x >= 0)
            bitmap.SetPixel(x, y, SKColors.White);

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);

        return data.ToArray();
    }
}
