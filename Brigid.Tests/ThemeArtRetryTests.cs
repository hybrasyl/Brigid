#region
using System.Text;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.LobbyLogin;
using Brigid.Data.AssetPacks;
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using SkiaSharp;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-227: a theme part or font whose read cannot reach the pack one time shows the flat look or the shipped face
///     only until its retry time ends; the read after that gives the art, drops the null textures of the role, and steps
///     <see cref="ThemeArt.Generation" />, so the cursor layout is made again.
/// </summary>
[Collection("FontEngine")]
public sealed class ThemeArtRetryTests : IDisposable
{
    private long Now = 1_000;
    private UiThemePack? Pack;
    private TestPacks.FlakyStream? Stream;

    public ThemeArtRetryTests() => ThemeArt.SetClockForTests(() => Now);

    public void Dispose()
    {
        AssetPackRegistry.SetUiThemeForTests(null);
        ThemeArt.SetClockForTests(null);
        Pack?.Dispose();
    }

    [Fact]
    public void APartThatCannotBeReadOneTime_IsUsable_AfterTheRetryTime()
    {
        Install("""{ "parts": { "frame.panel": { "file": "p.png" } } }""", ("p.png", TestPacks.Png(SKColors.Red, 8)));

        Fail();
        Assert.False(ThemeArt.HasPart(ThemeRoles.FramePanel));

        Stream!.Failure = null;
        Assert.False(ThemeArt.HasPart(ThemeRoles.FramePanel));

        Now += MissedKeys<string>.RETRY_MS;
        Assert.True(ThemeArt.HasPart(ThemeRoles.FramePanel));
    }

    //the selected theme's theme.json cannot be read at the start: the flat look, then its parts after the retry time,
    //and the generation steps so the layouts are made again
    [Fact]
    public void AThemeJsonThatCannotBeReadOneTime_GivesTheParts_AfterTheRetryTime()
    {
        (var archive, Stream) = TestPacks.Archive(new()
        {
            [UiThemePack.THEME_ENTRY_NAME] = Encoding.UTF8.GetBytes("""{ "parts": { "frame.panel": { "file": "p.png" } } }"""),
            ["p.png"] = TestPacks.Png(SKColors.Red, 8)
        });
        Fail();
        Pack = new UiThemePack(archive, TestPacks.Manifest("ui_theme", "flaky-theme"), () => Now);
        AssetPackRegistry.SetUiThemeForTests(Pack);

        Assert.False(ThemeArt.HasPart(ThemeRoles.FramePanel));

        Stream.Failure = null;
        Assert.False(ThemeArt.HasPart(ThemeRoles.FramePanel));

        var generation = ThemeArt.Generation;
        Now += MissedKeys<string>.RETRY_MS;
        Assert.True(ThemeArt.HasPart(ThemeRoles.FramePanel));
        Assert.NotEqual(generation, ThemeArt.Generation);
    }

    //the menu is made before theme.json reads, so its title moves to the place that the theme gives
    [Fact]
    public void AThemeJsonThatReadsLate_MovesTheMenuTitle()
    {
        FontEngine.Initialize(0);
        (var archive, Stream) = TestPacks.Archive(new()
        {
            [UiThemePack.THEME_ENTRY_NAME] = Encoding.UTF8.GetBytes("""{ "menu_title": { "place": "center", "size": [300, 200] } }""")
        });
        Fail();
        Pack = new UiThemePack(archive, TestPacks.Manifest("ui_theme", "flaky-theme"), () => Now);
        AssetPackRegistry.SetUiThemeForTests(Pack);

        using var menu = new MainMenuControl();
        var title = menu.FindChild<DisplayTitle>("title")!;
        var place = () => new Rectangle(title.X, title.Y, title.Width, title.Height);
        menu.Update(new GameTime());
        Assert.Equal(new Rectangle(100, 40, 440, 90), place());

        Recover();
        ThemeArt.HasPart(ThemeRoles.MainMenuTitle);
        menu.Update(new GameTime());
        Assert.Equal(new Rectangle(170, 140, 300, 200), place());
    }

    //an entry that does not decode is Missing: the stream reads it once, and not again after the retry time
    [Fact]
    public void AMissingPart_IsNotReadAgain()
    {
        Install("""{ "parts": { "frame.panel": { "file": "broken.png" } } }""", ("broken.png", [0x89, 0x50, 0x4E, 0x47, 1, 2, 3, 4]));
        var reads = Stream!.Reads;

        Assert.False(ThemeArt.HasPart(ThemeRoles.FramePanel));
        Assert.True(Stream.Reads > reads);

        reads = Stream.Reads;
        Now += MissedKeys<string>.RETRY_MS;

        Assert.False(ThemeArt.HasPart(ThemeRoles.FramePanel));
        Assert.Equal(reads, Stream.Reads);
    }

    //a panel that GrowAroundContent laid out for the flat frame keeps the flat look when its frame part reads later, so the
    //border art does not draw over the content; its next update makes room for the frame (BRIG-226)
    [Fact]
    public void APanelLaidOutForTheFlatFrame_KeepsItUntilItsUpdate_WhenItsFramePartReadsLater()
    {
        Install(
            """{ "parts": { "frame.panel": { "file": "f.png", "slice": [8, 8, 8, 8] } } }""",
            ("f.png", TestPacks.Png(SKColors.Red, 24)));

        Fail();
        var flat = new GrownPanel();
        Assert.True(flat.DrawsThemeFrame);

        Stream!.Failure = null;
        Now += MissedKeys<string>.RETRY_MS;

        Assert.False(flat.DrawsThemeFrame);

        var themed = new GrownPanel();
        Assert.True(themed.DrawsThemeFrame);
        Assert.True(themed.Width > flat.Width);

        flat.Update(new GameTime());
        Assert.True(flat.DrawsThemeFrame);
        Assert.Equal(themed.Width, flat.Width);
    }

    //the frame part reads while the menu is open, with a wider border than the menu has: the rows stay under their labels.
    //the click is the first call after the retry time, because the hit test can be the read that gives the part
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void AnOpenMenu_PicksTheEntryUnderThePointer_WhenItsFramePartReadsLater(int entry)
    {
        var picked = new List<int>();
        var menu = OpenMenuWhileThePartFails(picked);
        var label = menu.Children.OfType<UILabel>().Single(child => child.Text == $"entry {entry}");

        Recover();
        menu.OnClick(new ClickEvent
        {
            Button = MouseButton.Left,
            ScreenX = label.ScreenX + label.Width / 2,
            ScreenY = label.ScreenY + label.Height / 2
        });

        Assert.Equal([entry], picked);
        Assert.False(menu.DrawsThemeFrame);
    }

    [Fact]
    public void AMenu_TakesTheFrameThatReadLate_AtItsNextOpen()
    {
        var menu = OpenMenuWhileThePartFails([]);
        var flatWidth = menu.Width;

        Recover();
        Assert.False(menu.DrawsThemeFrame);

        ShowMenu(menu, []);
        Assert.True(menu.DrawsThemeFrame);
        Assert.True(menu.Width > flatWidth);
    }

    //the world screen builds most of its modals one time: a border that reads late grows the modal at its next show, and the
    //content keeps its size
    [Fact]
    public void AThemedModal_TakesTheFrameThatReadLate_WhenItShows()
    {
        FontEngine.Initialize(0);
        Install(
            """{ "parts": { "frame.panel": { "file": "f.png", "slice": [15, 15, 15, 15] } } }""",
            ("f.png", TestPacks.Png(SKColors.Red, 48)));
        Fail();
        using var modal = new ThemedModal();
        var content = modal.ContentBounds;
        var flatWidth = modal.Width;

        Recover();
        Assert.False(modal.DrawsThemeFrame);

        modal.Show();
        Assert.True(modal.DrawsThemeFrame);
        Assert.Equal(content.Size, modal.ContentBounds.Size);
        Assert.True(modal.Width > flatWidth);
    }

    private sealed class ThemedModal() : CenteredModalPanel("Title", 200, 100, true);

    private void Recover()
    {
        Stream!.Failure = null;
        Now += MissedKeys<string>.RETRY_MS;
    }

    private PopupMenu OpenMenuWhileThePartFails(List<int> picked)
    {
        FontEngine.Initialize(0);
        InstallPopupFrame();
        Fail();
        var menu = new PopupMenu(3) { UseTheme = true };
        ShowMenu(menu, picked);

        return menu;
    }

    private static void ShowMenu(PopupMenu menu, List<int> picked)
        => menu.Show(100, 100, "Title", [("entry 0", () => picked.Add(0)), ("entry 1", () => picked.Add(1)), ("entry 2", () => picked.Add(2))]);

    [Fact]
    public void ATooltipWithTheSameLines_TakesTheFrame_WhenItsPartReadsLater()
    {
        FontEngine.Initialize(0);
        InstallPopupFrame();
        Fail();
        var tooltip = new TooltipFrame(100);
        tooltip.SetLines([TooltipLine.Themed("a line", ThemeRoles.Text)]);
        var flatWidth = tooltip.Width;

        Stream!.Failure = null;
        Now += MissedKeys<string>.RETRY_MS;
        tooltip.PlaceAtCursor(10, 10);

        Assert.True(tooltip.DrawsThemeFrame);
        Assert.True(tooltip.Width > flatWidth);
    }

    private void InstallPopupFrame()
        => Install(
            """{ "parts": { "frame.popup": { "file": "f.png", "slice": [15, 15, 15, 15] } } }""",
            ("f.png", TestPacks.Png(SKColors.Red, 48)));

    [Fact]
    public void ARecoveredPart_DropsItsNullTexture_AndStepsTheGeneration()
    {
        Install("""{ "parts": { "frame.panel": { "file": "p.png" } } }""", ("p.png", TestPacks.Png(SKColors.Red, 8)));

        Fail();
        Assert.Null(ThemeArt.GetPartTexture(ThemeRoles.FramePanel, 8, 8, 1f, 1f));
        Assert.Equal(1, ThemeArt.CachedTextureCount);

        Stream!.Failure = null;
        Now += MissedKeys<string>.RETRY_MS;
        var generation = ThemeArt.Generation;

        Assert.True(ThemeArt.HasPart(ThemeRoles.FramePanel));
        Assert.NotEqual(generation, ThemeArt.Generation);
        Assert.Equal(0, ThemeArt.CachedTextureCount);
    }

    //the texture lookup reads the part again before it finds the null texture of the failed read. The cursor part here
    //has no visible pixel at 16 by 16, so its texture is null again with no graphics device, and the generation shows the
    //read
    [Fact]
    public void TheTextureLookup_ReadsAPartAgain_AfterTheRetryTime()
    {
        Install("""{ "density": 4, "parts": { "cursor.pointer": { "file": "p.png" } } }""", ("p.png", FaintPixel()));

        Fail();
        Assert.Null(ThemeArt.GetPartTexture(ThemeRoles.CursorPointer, 16, 16, 1f, 1f));

        Stream!.Failure = null;
        Now += MissedKeys<string>.RETRY_MS;
        var generation = ThemeArt.Generation;

        Assert.Null(ThemeArt.GetPartTexture(ThemeRoles.CursorPointer, 16, 16, 1f, 1f));
        Assert.NotEqual(generation, ThemeArt.Generation);
    }

    [Fact]
    public void ACursorPartThatCannotBeReadOneTime_ReplacesBrigidsCursor_AfterTheRetryTime()
    {
        Install("""{ "density": 4, "parts": { "cursor.pointer": { "file": "p.png" } } }""", ("p.png", TestPacks.Png(SKColors.White, 48)));

        Fail();
        Assert.True(CursorArt.TryGetLayout(ThemeRoles.CursorPointer, out _, out _, out var fromTheme));
        Assert.False(fromTheme);

        Stream!.Failure = null;
        Now += MissedKeys<string>.RETRY_MS;

        Assert.True(CursorArt.TryGetLayout(ThemeRoles.CursorPointer, out var size, out _, out fromTheme));
        Assert.True(fromTheme);
        Assert.Equal(12f, size.X);
    }

    //the theme's font is applied when theme.json reads after the retry time, at the update after the draw that read it
    [Fact]
    public void AThemeJsonThatCannotBeReadOneTime_GivesTheFont_AfterTheRetryTime()
    {
        (var archive, Stream) = TestPacks.Archive(new()
        {
            [UiThemePack.THEME_ENTRY_NAME] = Encoding.UTF8.GetBytes("""{ "fonts": { "title": "title.ttf" } }"""),
            ["title.ttf"] = [7, 8, 9]
        });
        Fail();
        Pack = new UiThemePack(archive, TestPacks.Manifest("ui_theme", "flaky-theme"), () => Now);
        AssetPackRegistry.SetUiThemeForTests(Pack);
        var faces = new List<byte[]?>();

        bool SetFace(byte[]? bytes)
        {
            faces.Add(bytes);

            return true;
        }

        ThemeArt.EnsureThemeFonts(SetFace);
        Assert.Equal([null], faces);

        Stream.Failure = null;
        Now += MissedKeys<string>.RETRY_MS;
        ThemeArt.HasPart(ThemeRoles.FramePanel);
        ThemeArt.EnsureThemeFonts(SetFace);

        Assert.Equal([7, 8, 9], faces[^1]);
    }

    //BRIG-251: the title font and the button font of a theme are apart; a theme with one of them clears the other
    [Fact]
    public void AThemeSetsItsButtonFont_ApartFromItsTitleFont()
    {
        Install("""{ "fonts": { "button": "button.ttf" } }""", ("button.ttf", [7, 7]));
        var titles = new List<byte[]?>();
        var buttons = new List<byte[]?>();

        bool SetTitle(byte[]? bytes)
        {
            titles.Add(bytes);

            return true;
        }

        bool SetButton(byte[]? bytes)
        {
            buttons.Add(bytes);

            return true;
        }

        ThemeArt.EnsureThemeFonts(SetTitle, SetButton);

        Assert.Equal([null], titles);
        Assert.Equal([7, 7], Assert.Single(buttons));
    }

    [Fact]
    public void AFontThatCannotBeReadOneTime_ShowsTheShippedFace_ThenTheFont_AfterTheRetryTime()
    {
        Install("""{ "fonts": { "title": "title.ttf" } }""", ("title.ttf", [1, 2, 3]));
        var faces = new List<byte[]?>();

        bool SetFace(byte[]? bytes)
        {
            faces.Add(bytes);

            return true;
        }

        Fail();
        ThemeArt.EnsureThemeFonts(SetFace);
        Assert.Equal([null], faces);

        //a read again that fails again sets no new face
        Now += MissedKeys<string>.RETRY_MS;
        ThemeArt.EnsureThemeFonts(SetFace);
        Assert.Single(faces);

        Stream!.Failure = null;
        ThemeArt.EnsureThemeFonts(SetFace);
        Assert.Single(faces);

        Now += 2 * MissedKeys<string>.RETRY_MS;
        ThemeArt.EnsureThemeFonts(SetFace);
        Assert.Equal(2, faces.Count);
        Assert.Equal([1, 2, 3], faces[1]);

        //the font read, so the next call returns at once
        Now += MissedKeys<string>.MAX_RETRY_MS;
        ThemeArt.EnsureThemeFonts(SetFace);
        Assert.Equal(2, faces.Count);
    }

    //the retry time of a font grows with each miss; the font of a new theme starts again at the first retry time
    [Fact]
    public void TheFontOfANewTheme_StartsAtTheFirstRetryTime()
    {
        Install("""{ "fonts": { "title": "title.ttf" } }""", ("title.ttf", [1, 2, 3]));
        Fail();
        var faces = new List<byte[]?>();

        bool SetFace(byte[]? bytes)
        {
            faces.Add(bytes);

            return true;
        }

        for (var miss = 0; miss < 4; miss++)
        {
            ThemeArt.EnsureThemeFonts(SetFace);
            Now += MissedKeys<string>.MAX_RETRY_MS;
        }

        var first = Pack;
        Install("""{ "fonts": { "title": "title.ttf" } }""", ("title.ttf", [4, 5, 6]));
        first?.Dispose();

        Fail();
        ThemeArt.EnsureThemeFonts(SetFace);

        Stream!.Failure = null;
        Now += MissedKeys<string>.RETRY_MS;
        ThemeArt.EnsureThemeFonts(SetFace);

        Assert.Equal([4, 5, 6], faces[^1]);
    }

    //a theme pack whose entries read through a stream that a test can make fail; theme.json reads before the failure
    private void Install(string json, params (string Name, byte[] Bytes)[] entries)
    {
        var all = new Dictionary<string, byte[]> { [UiThemePack.THEME_ENTRY_NAME] = Encoding.UTF8.GetBytes(json) };

        foreach (var (name, bytes) in entries)
            all[name] = bytes;

        (var archive, Stream) = TestPacks.Archive(all);
        Pack = new UiThemePack(archive, TestPacks.Manifest("ui_theme", "flaky-theme"));
        AssetPackRegistry.SetUiThemeForTests(Pack);
    }

    private sealed class GrownPanel : FramePanel
    {
        public GrownPanel()
        {
            UseTheme = true;
            Width = 60;
            Height = 40;
            GrowAroundContent(4);
        }
    }

    private void Fail() => Stream!.Failure = static () => new IOException("the disk is gone");

    //a 64 by 64 image with one pixel of alpha 1, which shrinks to no visible pixel at 16 by 16
    private static byte[] FaintPixel()
    {
        using var bitmap = new SKBitmap(64, 64);
        bitmap.Erase(SKColors.Transparent);
        bitmap.SetPixel(10, 10, new SKColor(255, 255, 255, 1));
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);

        return data.ToArray();
    }
}
