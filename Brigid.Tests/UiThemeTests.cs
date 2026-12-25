#region
using System.IO.Compression;
using System.Text;
using Brigid.Data.AssetPacks;
using SkiaSharp;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     The <c>theme.json</c> of a <c>ui_theme</c> pack, and the pack lookups built on it. One bad entry must not disable
///     the theme: it is skipped and reported, and every other role still works.
/// </summary>
public class UiThemeTests
{
    [Fact]
    public void Parse_ReadsPartsColorsFontsAndDensity()
    {
        var theme = UiTheme.Parse(
            """
            {
              "density": 4,
              "parts": {
                "frame.panel": { "file": "frame.png", "slice": [96, 80, 96, 80], "tile": true },
                "background.mainmenu": { "file": "bg.webp", "fit": "cover" }
              },
              "colors": { "text": "#E8E4D8", "text.disabled": "#807A7A80" },
              "fonts": { "title": "title.ttf" }
            }
            """);

        Assert.NotNull(theme);
        Assert.Equal(4f, theme.Density);

        var frame = theme.Parts["frame.panel"];
        Assert.Equal("frame.png", frame.File);
        Assert.Equal(new SKRectI(96, 80, 96, 80), frame.Slice);
        Assert.Equal(UiThemeFit.Stretch, frame.Fit);
        Assert.True(frame.Tile);

        var background = theme.Parts["background.mainmenu"];
        Assert.Null(background.Slice);
        Assert.Equal(UiThemeFit.Cover, background.Fit);
        Assert.False(background.Tile);

        Assert.Equal(new SKColor(0xE8, 0xE4, 0xD8), theme.Colors["text"]);
        Assert.Equal(new SKColor(0x7A, 0x7A, 0x80, 0x80), theme.Colors["text.disabled"]);
        Assert.Equal("title.ttf", theme.Fonts["title"]);
    }

    [Theory]
    [InlineData("""{ }""", UiThemeTitlePlace.Top, null, null, 0)]
    [InlineData("""{ "menu_title": { "place": "top" } }""", UiThemeTitlePlace.Top, null, null, 0)]
    [InlineData("""{ "menu_title": { "place": "Center" } }""", UiThemeTitlePlace.Center, null, null, 0)]
    [InlineData("""{ "menu_title": { "place": "center", "size": [640, 480] } }""", UiThemeTitlePlace.Center, 640, 480, 0)]
    [InlineData("""{ "menu_title": { "place": "left", "size": [200, 100] } }""", UiThemeTitlePlace.Top, 200, 100, 1)]
    [InlineData("""{ "menu_title": { "place": "center", "size": [641, 100] } }""", UiThemeTitlePlace.Center, null, null, 1)]
    [InlineData("""{ "menu_title": { "place": "center", "size": [100, 0] } }""", UiThemeTitlePlace.Center, null, null, 1)]
    [InlineData("""{ "menu_title": { "place": "center", "size": [100.5, 100] } }""", UiThemeTitlePlace.Center, null, null, 1)]
    [InlineData("""{ "menu_title": { "place": "center", "size": [100] } }""", UiThemeTitlePlace.Center, null, null, 1)]
    [InlineData("""{ "menu_title": { "place": "center", "size": "big" } }""", UiThemeTitlePlace.Center, null, null, 1)]
    [InlineData("""{ "menu_title": "center" }""", UiThemeTitlePlace.Top, null, null, 1)]
    public void Parse_ReadsTheAreaOfTheMenuTitle(string json, UiThemeTitlePlace place, int? width, int? height, int warnings)
    {
        var warned = new List<string>();
        var theme = UiTheme.Parse(json, warned.Add);

        Assert.NotNull(theme);
        Assert.Equal(place, theme.MenuTitle.Place);
        Assert.Equal(width, theme.MenuTitle.Size?.Width);
        Assert.Equal(height, theme.MenuTitle.Size?.Height);
        Assert.Equal(warnings, warned.Count);
    }

    [Theory]
    [InlineData("""[-8, 16]""", -8, 16, 0)]
    [InlineData("""[0, 481]""", 0, 0, 1)]
    [InlineData("""[-641, 0]""", 0, 0, 1)]
    [InlineData("""[1.5, 0]""", 0, 0, 1)]
    [InlineData("""[1]""", 0, 0, 1)]
    [InlineData("""5""", 0, 0, 1)]
    public void Parse_ReadsTheOffsetOfTheMenuTitle(string offset, int x, int y, int warnings)
    {
        var warned = new List<string>();
        var theme = UiTheme.Parse($$"""{ "menu_title": { "place": "center", "offset": {{offset}} } }""", warned.Add);

        Assert.NotNull(theme);
        Assert.Equal(UiThemeTitlePlace.Center, theme.MenuTitle.Place);
        Assert.Equal(new SKPointI(x, y), theme.MenuTitle.Offset);
        Assert.Equal(warnings, warned.Count);
    }

    [Fact]
    public void Parse_RolesIgnoreCase()
    {
        var theme = UiTheme.Parse("""{ "parts": { "Button.Normal": { "file": "b.png" } }, "colors": { "TEXT": "#FFFFFF" } }""");

        Assert.NotNull(theme);
        Assert.True(theme.Parts.ContainsKey("button.normal"));
        Assert.True(theme.Colors.ContainsKey("text"));
    }

    [Fact]
    public void Parse_SkipsABadEntryAndKeepsTheRest()
    {
        var warnings = new List<string>();

        var theme = UiTheme.Parse(
            """
            {
              "parts": {
                "good": { "file": "good.png" },
                "no.file": { "slice": [1, 1, 1, 1] },
                "short.slice": { "file": "a.png", "slice": [1, 2, 3] },
                "negative.slice": { "file": "a.png", "slice": [1, -2, 3, 4] },
                "huge.slice": { "file": "a.png", "slice": [1, 2, 3, 2147483647] }
              },
              "colors": { "good": "#102030", "named": "red", "short": "#12", "rgb": "#FFF", "argb": "#FFFF" },
              "fonts": { "good": "a.ttf", "empty": "" }
            }
            """,
            warnings.Add);

        Assert.NotNull(theme);
        Assert.Equal(["good"], theme.Parts.Keys);
        Assert.Equal(["good"], theme.Colors.Keys);
        Assert.Equal(["good"], theme.Fonts.Keys);
        //four parts, four colours and one font
        Assert.Equal(9, warnings.Count);
    }

    // BRIG-217: a cursor part can give its hotspot in art pixels; a hotspot that is not valid keeps the part with no hotspot
    [Fact]
    public void Parse_ReadsTheHotspotOfAPart()
    {
        var theme = UiTheme.Parse("""{ "parts": { "cursor.pointer": { "file": "p.png", "hotspot": [3, 7] } } }""");

        Assert.Equal(new SKPointI(3, 7), theme!.Parts["cursor.pointer"].Hotspot);
    }

    [Fact]
    public void Parse_APartWithNoHotspotHasNone()
    {
        var theme = UiTheme.Parse("""{ "parts": { "cursor.pointer": { "file": "p.png" } } }""");

        Assert.Null(theme!.Parts["cursor.pointer"].Hotspot);
    }

    [Theory]
    [InlineData("[3]")]
    [InlineData("[3, 7, 1]")]
    [InlineData("[-1, 0]")]
    [InlineData("[1.5, 0]")]
    [InlineData("[0, 99999]")]
    [InlineData("\"3,7\"")]
    public void Parse_KeepsAPartWithAHotspotThatIsNotValid(string hotspot)
    {
        var warnings = new List<string>();

        var theme = UiTheme.Parse($$"""{ "parts": { "cursor.pointer": { "file": "p.png", "hotspot": {{hotspot}} } } }""", warnings.Add);

        Assert.Null(theme!.Parts["cursor.pointer"].Hotspot);
        Assert.Single(warnings);
    }

    [Theory]
    [InlineData("zoom")]
    [InlineData("1")]
    public void Parse_KeepsAPartWithAnUnknownFitAndStretchesIt(string fit)
    {
        var warnings = new List<string>();

        var theme = UiTheme.Parse($$"""{ "parts": { "bg": { "file": "bg.png", "fit": "{{fit}}" } } }""", warnings.Add);

        Assert.Equal(UiThemeFit.Stretch, theme!.Parts["bg"].Fit);
        Assert.Single(warnings);
    }

    [Fact]
    public void Parse_ReadsTheThemeFilterAndAPartOverride()
    {
        var theme = UiTheme.Parse(
            """
            {
              "filter": "nearest",
              "parts": {
                "inherits": { "file": "a.png" },
                "smooth": { "file": "b.png", "filter": "linear" },
                "unknown": { "file": "c.png", "filter": "bicubic" }
              }
            }
            """);

        Assert.Equal(UiThemeFilter.Nearest, theme!.Filter);
        Assert.Null(theme.Parts["inherits"].Filter);
        Assert.Equal(UiThemeFilter.Linear, theme.Parts["smooth"].Filter);
        Assert.Null(theme.Parts["unknown"].Filter);
    }

    [Fact]
    public void Parse_UsesLinearWhenTheFilterIsNotKnown()
        => Assert.Equal(UiThemeFilter.Linear, UiTheme.Parse("""{ "filter": 2 }""")!.Filter);

    [Theory]
    [InlineData("""{ }""")]
    [InlineData("""{ "density": 0 }""")]
    [InlineData("""{ "density": -2 }""")]
    [InlineData("""{ "density": "4" }""")]
    //a value that overflows a float, and values outside the allowed range
    [InlineData("""{ "density": 1e39 }""")]
    [InlineData("""{ "density": 1e-30 }""")]
    [InlineData("""{ "density": 0.1 }""")]
    [InlineData("""{ "density": 17 }""")]
    public void Parse_UsesTheDefaultDensityWhenItIsAbsentOrNotValid(string json)
        => Assert.Equal(UiTheme.DEFAULT_DENSITY, UiTheme.Parse(json)!.Density);

    [Theory]
    [InlineData("not json")]
    [InlineData("[1, 2]")]
    [InlineData("\"text\"")]
    public void Parse_ReturnsNullForTextThatIsNotAJsonObject(string json)
    {
        var warnings = new List<string>();

        Assert.Null(UiTheme.Parse(json, warnings.Add));
        Assert.Single(warnings);
    }

    [Fact]
    public void Parse_IgnoresASectionThatIsNotAnObject()
    {
        var warnings = new List<string>();

        var theme = UiTheme.Parse("""{ "parts": [], "colors": 3 }""", warnings.Add);

        Assert.NotNull(theme);
        Assert.Empty(theme.Parts);
        Assert.Empty(theme.Colors);
        Assert.Equal(2, warnings.Count);
    }

    [Fact]
    public void Pack_GetsAPartImageAndAFont()
    {
        using var pack = BuildPack(
            """{ "parts": { "button.normal": { "file": "button.png" } }, "fonts": { "title": "title.ttf" } }""",
            ("button.png", Png(6, 4)),
            ("title.ttf", [1, 2, 3]));

        Assert.Equal(PackRead.Found, pack.ReadPartImage("BUTTON.NORMAL", out var part, out var image));
        Assert.Equal("button.png", part!.File);
        Assert.Equal(6, image!.Width);
        Assert.Equal(4, image.Height);
        image.Dispose();

        Assert.Equal(PackRead.Found, pack.ReadFontBytes("title", out var font));
        Assert.Equal([1, 2, 3], font);
    }

    [Fact]
    public void Pack_TreatsAMissingOrBrokenEntryAsNoPart()
    {
        using var pack = BuildPack(
            """{ "parts": { "missing": { "file": "missing.png" }, "broken": { "file": "broken.png" } } }""",
            ("broken.png", [0x89, 0x50, 0x4E, 0x47]));

        Assert.Equal(PackRead.Missing, pack.ReadPartImage("missing", out var missing, out _));
        Assert.Null(missing);
        Assert.Equal(PackRead.Missing, pack.ReadPartImage("broken", out _, out _));
        Assert.Equal(PackRead.Missing, pack.ReadPartImage("not.a.role", out _, out _));
        Assert.Equal(PackRead.Missing, pack.ReadFontBytes("title", out _));
    }

    [Fact]
    public void Pack_WithNoThemeFileHasAnEmptyTheme()
    {
        using var pack = BuildPack(null);

        Assert.Same(UiTheme.Empty, pack.Theme);
        Assert.Empty(pack.Theme.Parts);
        Assert.Equal(UiTheme.DEFAULT_DENSITY, pack.Theme.Density);
    }

    internal static UiThemePack BuildPack(string? themeJson, params (string Name, byte[] Bytes)[] entries)
    {
        var stream = new MemoryStream();

        using (var writer = new ZipArchive(stream, ZipArchiveMode.Create, true))
        {
            if (themeJson is not null)
                Write(writer, UiThemePack.THEME_ENTRY_NAME, Encoding.UTF8.GetBytes(themeJson));

            foreach (var (name, bytes) in entries)
                Write(writer, name, bytes);
        }

        stream.Position = 0;

        var manifest = new AssetPackManifest { SchemaVersion = 1, PackId = "test-theme", ContentType = "ui_theme" };

        return new UiThemePack(new ZipArchive(stream, ZipArchiveMode.Read), manifest);
    }

    private static void Write(ZipArchive archive, string name, byte[] bytes)
    {
        using var entry = archive.CreateEntry(name).Open();
        entry.Write(bytes);
    }

    internal static byte[] Png(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.Teal);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);

        return data.ToArray();
    }

    //the parse takes half a surrogate pair in an escape, and the read of the string or the name throws
    [Theory]
    [InlineData("""{ "fonts": { "title": "\uD800" } }""")]
    [InlineData("""{ "parts": { "\uD800": { "file": "p.png" } } }""")]
    public void ATheme_WithHalfASurrogatePair_GivesAWarning(string json)
    {
        var warnings = new List<string>();

        Assert.Null(UiTheme.Parse(json, warnings.Add));
        Assert.Single(warnings);
    }
}
