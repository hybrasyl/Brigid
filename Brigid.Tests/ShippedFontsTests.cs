#region
using Brigid.Definitions;
using Brigid.Rendering;
using FontStashSharp;
using FontStashSharp.Rasterizers.StbTrueTypeSharp;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     Smoke tests that every font file shipped in Brigid/Content/Fonts loads into FontStashSharp and produces
///     nonzero measurements for a representative sample — headless (measurement needs no GraphicsDevice), so a
///     corrupt or unparseable font (e.g. a color-table-only emoji font) fails here instead of at client startup.
/// </summary>
public class ShippedFontsTests
{
    private static string FontsDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "Brigid", "Content", "Fonts");

            if (Directory.Exists(candidate))
                return candidate;

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Brigid/Content/Fonts not found above the test bin directory");
    }

    //every face file, from the face list so a new face is checked here too, and the two files that are not faces
    public static TheoryData<string, string> ShippedFiles()
    {
        var files = new TheoryData<string, string>();

        foreach (var file in FontEngine.FaceFiles)
            files.Add(file, "The quick brown fox");

        files.Add("UncialAntiqua-Regular.ttf", "The quick brown fox");
        files.Add("NotoEmoji-Regular.ttf", "😀🎉👍🔥");

        return files;
    }

    [Theory]
    [MemberData(nameof(ShippedFiles))]
    public void ShippedFont_LoadsAndMeasuresSample(string file, string sample)
    {
        var system = new FontSystem();
        system.AddFont(File.ReadAllBytes(Path.Combine(FontsDir(), file)));

        var size = system.GetFont(15).MeasureString(sample);

        Assert.True(size.X > 0, $"{file} measured zero width for its sample");
    }

    /// <summary>
    ///     The padlock the connection line and the HUD's server box draw. No UI face covers it; it
    ///     resolves through the emoji fallback added to every FontSystem, and an uncovered codepoint
    ///     renders nothing at all rather than failing — so the absence would only ever be noticed on
    ///     screen, by someone who did not know a padlock was meant to be there.
    /// </summary>
    [Fact]
    public void EmojiFallback_CoversThePadlockGlyph()
    {
        //asked of the font's cmap rather than of MeasureString: an uncovered codepoint still measures a
        //.notdef advance (16px on this face), so a width tells you a string was measured and nothing
        //at all about whether the glyph exists.
        var loader = new StbTrueTypeSharpLoader(new StbTrueTypeSharpSettings());
        var source = loader.Load(File.ReadAllBytes(Path.Combine(FontsDir(), "NotoEmoji-Regular.ttf")));

        Assert.NotNull(source.GetGlyphId(char.ConvertToUtf32(Glyphs.PADLOCK, 0)));

        //control, so a pass means the lookup discriminates rather than answering yes to everything.
        Assert.Null(source.GetGlyphId(0xE000));
    }

    [Fact]
    public void IconFont_CoversResetGlyph()
    {
        //FontStyle.Icon exists because the UI faces lack the symbol glyphs, notably the keybind reset glyph ↺ (U+21BA).
        //Resolve the face the same way FontEngine does rather than naming a file, so moving IsIcon to a face without
        //the glyph fails here instead of silently blanking the reset button — the bug this face selection fixes.
        var iconFile = FontEngine.IconFaceFile;

        Assert.NotNull(iconFile);

        var system = new FontSystem();
        system.AddFont(File.ReadAllBytes(Path.Combine(FontsDir(), iconFile)));

        var width = system.GetFont(15).MeasureString("↺").X;

        Assert.True(width > 0, $"{iconFile} (the IsIcon face) does not cover U+21BA (the ↺ reset glyph)");
    }

    /// <summary>
    ///     The symbols that the client's own text shows. Each face, or a fallback after it, must have each one: Comic
    ///     Shanns has no ·, and only Iosevka has ↺ and ✓, so the save button of the note editor showed no text.
    /// </summary>
    [Fact]
    public void EveryFace_WithItsFallbacks_CoversTheUiSymbols()
    {
        const string SYMBOLS = "·×—•…↺✓";

        var loader = new StbTrueTypeSharpLoader(new StbTrueTypeSharpSettings());

        var fallbacks = FontEngine.FallbackFonts
                                  .Select(file => Path.Combine(FontsDir(), file))
                                  .Where(File.Exists)
                                  .Select(path => loader.Load(File.ReadAllBytes(path)))
                                  .ToList();

        var missing = new List<string>();

        foreach (var file in FontEngine.FaceFiles)
        {
            var face = loader.Load(File.ReadAllBytes(Path.Combine(FontsDir(), file)));

            foreach (var symbol in SYMBOLS)
                if ((face.GetGlyphId(symbol) is null) && fallbacks.All(fallback => fallback.GetGlyphId(symbol) is null))
                    missing.Add($"{file}: U+{(int)symbol:X4} {symbol}");
        }

        Assert.Empty(missing);
    }
}
