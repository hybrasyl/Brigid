#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Popups;
using Brigid.Controls.World.Popups.Boards;
using Brigid.Controls.World.Popups.Dialog;
using Brigid.Controls.World.Popups.Exchange;
using Brigid.Controls.World.Popups.Options;
using Brigid.Controls.World.Popups.Profile;
using Brigid.Controls.World.Popups.WorldList;
using Brigid.Data.AssetPacks;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Systems.Keybinds;
using Microsoft.Xna.Framework;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-120: with a theme whose frame art has a wide border (11 px, as the icy-steel frame has), every world modal and
///     connection prompt lays out its content inside the frame, and keeps its bottom bar below the content.
/// </summary>
[Collection("FontEngine")]
public sealed class ThemedModalLayoutTests : IDisposable
{
    //44 art px at density 4 is an 11 px border; FramePanel then insets the content 14 px
    private const int THEMED_INSET = 14;
    private const int FLAT_PADDING = 6;

    private readonly UiThemePack Theme;

    public ThemedModalLayoutTests()
    {
        FontEngine.Initialize(0);
        Theme = UiThemeTests.BuildPack(
            """{ "density": 4, "parts": { "frame.panel": { "file": "frame.png", "slice": [44, 44, 44, 44] } } }""",
            ("frame.png", UiThemeTests.Png(128, 128)));
        AssetPackRegistry.SetUiThemeForTests(Theme);
    }

    public void Dispose()
    {
        AssetPackRegistry.SetUiThemeForTests(null);
        Theme.Dispose();
    }

    //Options is left out: its setting labels read msg.tbl, which a test does not load. It lays out from ContentBounds as
    //the others do
    public static TheoryData<string> Modals => ["boards", "castable", "keybind", "serverinfo", "certificate", "insecure", "pause", "popup", "profiletext", "abilitydetails", "eventdetails", "exchange", "group", "groupbox"];

    //the windows of the new HUD have one size: the theme fits the frame (Sabrael, 2026-11-18), so a wide border does not
    //move the content
    [Fact]
    public void AHudWindowPanelKeepsItsContentUnderAWideThemedFrame()
    {
        using var panel = new HudPanel(HudWindows.Inventory);

        Assert.True(panel.IsThemed);
        Assert.Equal(new Rectangle(HudPanel.PADDING, HudPanel.PADDING + 16, 310 - 2 * HudPanel.PADDING, 339 - 2 * HudPanel.PADDING - 16), panel.ContentBounds);
    }

    //BRIG-153: the Help panel keeps the same content at the full screen
    [Fact]
    public void TheHelpPanelKeepsItsContentUnderAWideThemedFrameAtTheFullScreen()
    {
        using var panel = new HudPanel(HudWindows.Help);
        panel.SetBounds(MainHudLayout.Screen);

        Assert.True(panel.IsThemed);
        Assert.Equal(new Rectangle(HudPanel.PADDING, HudPanel.PADDING + 16, 640 - 2 * HudPanel.PADDING, 480 - 2 * HudPanel.PADDING - 16), panel.ContentBounds);
    }

    //BRIG-155: the Mail window has the size of a large panel's content under a wide theme, and its tools and panes lie in it
    [Fact]
    public void TheMailWindowKeepsItsSizeUnderAWideThemedFrame()
    {
        using var panel = new HudPanel(HudWindows.Mail);
        var window = new Brigid.Controls.World.Hud.Main.Windows.MailWindowControl(() => "Sabrael", () => false, () => "test");
        panel.SetContent(window);
        window.ShowPostList(0, "Mail", [], isMail: true, allowHighlight: false);

        //the list of the posts lies in its pane, with rows
        var list = window.Posts.FindChild<UIElement>("post_rows")!;
        Assert.True(window.Posts.VisibleRows > 0);
        Assert.True(list.Y + list.Height <= window.Posts.Height && list.Width == window.Posts.Width);

        Assert.True(panel.IsThemed);
        Assert.Equal(new Rectangle(HudPanel.PADDING, HudPanel.PADDING + 16, 624 - 2 * HudPanel.PADDING, 339 - 2 * HudPanel.PADDING - 16), panel.ContentBounds);
        Assert.Equal(panel.ContentBounds, window.Bounds);

        foreach (var child in window.Children.Where(child => child.Visible))
            Assert.True(child.X >= 0 && child.Y >= 0 && child.X + child.Width <= window.Width && child.Y + child.Height <= window.Height, $"{child.Name} lies outside the window");
    }

    //BRIG-155: the Diary window has the size of a large panel's content under a wide theme, and its parts lie in it
    [Fact]
    public void TheDiaryWindowKeepsItsSizeUnderAWideThemedFrame()
    {
        using var panel = new HudPanel(HudWindows.Diary);
        var window = new Brigid.Controls.World.Hud.Main.Windows.DiaryWindowControl();
        panel.SetContent(window);

        Assert.True(panel.IsThemed);
        Assert.Equal(new Rectangle(HudPanel.PADDING, HudPanel.PADDING + 16, 624 - 2 * HudPanel.PADDING, 339 - 2 * HudPanel.PADDING - 16), panel.ContentBounds);
        Assert.Equal(panel.ContentBounds, window.Bounds);
        Assert.True(window.ListRowsVisible > 0);

        foreach (var child in window.Children.Where(child => child.Visible))
            Assert.True(child.X >= 0 && child.Y >= 0 && child.X + child.Width <= window.Width && child.Y + child.Height <= window.Height, $"{child.Name} lies outside the window");
    }

    [Theory]
    [MemberData(nameof(Modals))]
    public void TheContentLiesInsideTheThemedFrame(string modal)
    {
        //a modal can subscribe to static state (the exchange), so each one is disposed
        using var panel = Create(modal);
        var content = panel.ContentBounds;

        Assert.Equal(THEMED_INSET, content.X);
        Assert.Equal(FlatContentSize(modal), content.Size);
        Assert.True(content.Bottom <= panel.BottomBarTop);

        foreach (var child in panel.Children)
        {
            //the title band and the bottom bar are the frame's own chrome
            if (child.Name == "title" || (child is TextButton && child.Y >= panel.BottomBarTop))
                continue;

            Assert.True(child.X >= content.X, $"{modal}: {child.Name} starts left of the content at x={child.X}");
            Assert.True(child.Y >= content.Y, $"{modal}: {child.Name} starts above the content at y={child.Y}");
            Assert.True(child.X + child.Width <= content.Right, $"{modal}: {child.Name} ends right of the content");
            Assert.True(child.Y + child.Height <= content.Bottom, $"{modal}: {child.Name} ends below the content");
        }
    }

    [Fact]
    public void TheThemedGroupWindowFitsTheSmallHudViewport()
    {
        //the small HUD's MAP rect (_nbk_s) is 308 px tall, and the window sits at its top
        using var window = new GroupTabControl();

        Assert.True(window.Height <= 308, $"the group window is {window.Height} px tall");
    }

    //BRIG-203: the modals of the title-row look have one size, as the windows of the new HUD have
    [Theory]
    [InlineData("itemamount")]
    [InlineData("goldamount")]
    [InlineData("textpopup")]
    [InlineData("paper")]
    public void ATitleRowModalKeepsItsSizeAndContentUnderAWideThemedFrame(string modal)
    {
        using var themed = Create(modal);
        Rectangle flatContent;
        Point flatSize;

        AssetPackRegistry.SetUiThemeForTests(null);

        try
        {
            using var flat = Create(modal);
            flatContent = flat.ContentBounds;
            flatSize = new Point(flat.Width, flat.Height);
        } finally
        {
            AssetPackRegistry.SetUiThemeForTests(Theme);
        }

        Assert.True(themed.IsThemed);
        Assert.Equal(flatSize, new Point(themed.Width, themed.Height));
        Assert.Equal(flatContent, themed.ContentBounds);
        Assert.Equal(FLAT_PADDING, themed.ContentBounds.X);
    }

    [Fact]
    public void TheBankShopPanelGrowsAroundItsContent()
    {
        AssetPackRegistry.SetUiThemeForTests(null);
        var flat = new BankShopPanel();
        AssetPackRegistry.SetUiThemeForTests(Theme);

        var themed = new BankShopPanel();
        var grow = THEMED_INSET - FLAT_PADDING;

        Assert.Equal(flat.Width + 2 * grow, themed.Width);
        Assert.Equal(flat.Height + 2 * grow, themed.Height);

        for (var i = 0; i < themed.Children.Count; i++)
        {
            var child = themed.Children[i];

            //every child keeps its flat place, moved in by the growth, so it clears the frame art
            Assert.Equal(flat.Children[i].X + grow, child.X);
            Assert.Equal(flat.Children[i].Y + grow, child.Y);
            //content that sat at the flat padding now sits at the themed inset; the full-width title band is the exception
            if (flat.Children[i].X >= FLAT_PADDING)
                Assert.True(child.X >= THEMED_INSET, $"{child.Name} starts under the frame at x={child.X}");
        }
    }

    //BRIG-226: the theme changes in the world while the modal shows. The open modal then has the layout of a modal that was
    //built under the new theme, in both directions
    [Theory]
    [MemberData(nameof(Modals))]
    public void AnOpenModal_FitsTheFrameOfANewTheme(string modal)
    {
        using var themedFirst = Create(modal);
        Open(themedFirst);
        var themed = LayoutOf(themedFirst);

        AssetPackRegistry.SetUiThemeForTests(null);
        using var flatFirst = Create(modal);
        Open(flatFirst);
        var flat = LayoutOf(flatFirst);
        Assert.NotEqual(flat, themed);

        themedFirst.Update(new GameTime());
        Assert.Equal(flat, LayoutOf(themedFirst));

        AssetPackRegistry.SetUiThemeForTests(Theme);
        flatFirst.Update(new GameTime());
        Assert.Equal(themed, LayoutOf(flatFirst));
        Assert.True(flatFirst.DrawsThemeFrame);
    }

    //the world screen builds most modals one time, so a hidden modal takes the new frame when it shows
    [Theory]
    [MemberData(nameof(Modals))]
    public void AHiddenModal_FitsTheFrameOfANewTheme_WhenItShows(string modal)
    {
        using var themed = Create(modal);
        Open(themed);

        AssetPackRegistry.SetUiThemeForTests(null);
        using var kept = Create(modal);
        AssetPackRegistry.SetUiThemeForTests(Theme);
        kept.Update(new GameTime());
        Open(kept);

        Assert.Equal(LayoutOf(themed), LayoutOf(kept));
    }

    //a player menu can stay open behind the Options
    [Fact]
    public void AnOpenMenu_FitsTheFrameOfANewTheme()
    {
        AssetPackRegistry.SetUiThemeForTests(null);
        using var menu = new PopupMenu(1);
        menu.Show(10, 10, "Title", [("One", static () => { })]);
        var flat = menu.RowBounds(0);

        using var theme = UiThemeTests.BuildPack(
            """{ "density": 4, "parts": { "frame.popup": { "file": "frame.png", "slice": [44, 44, 44, 44] } } }""",
            ("frame.png", UiThemeTests.Png(128, 128)));
        AssetPackRegistry.SetUiThemeForTests(theme);
        menu.Update(new GameTime());

        using var themed = new PopupMenu(1);
        themed.Show(10, 10, "Title", [("One", static () => { })]);

        Assert.NotEqual(flat, menu.RowBounds(0));
        Assert.Equal((themed.RowBounds(0), themed.Width, themed.Height), (menu.RowBounds(0), menu.Width, menu.Height));
        menu.Hide();
        themed.Hide();
    }

    //the hand-laid-out world panels, and the notice, have no CenteredModalPanel under them
    [Theory]
    [InlineData("bank")]
    [InlineData("worldlist")]
    [InlineData("notice")]
    public void AnOpenPanel_FitsTheFrameOfANewTheme(string name)
    {
        using var themedFirst = CreatePanel(name);
        var themed = LayoutOf(themedFirst);

        AssetPackRegistry.SetUiThemeForTests(null);
        using var flatFirst = CreatePanel(name);
        var flat = LayoutOf(flatFirst);
        Assert.NotEqual(flat, themed);

        themedFirst.Update(new GameTime());
        Assert.Equal(flat, LayoutOf(themedFirst));

        AssetPackRegistry.SetUiThemeForTests(Theme);
        flatFirst.Update(new GameTime());
        Assert.Equal(themed, LayoutOf(flatFirst));
    }

    //a tooltip that keeps its lines fits a wider and a narrower frame
    [Fact]
    public void ATooltip_FitsTheFrameOfANewTheme()
    {
        using var popup = UiThemeTests.BuildPack(
            """{ "density": 4, "parts": { "frame.popup": { "file": "frame.png", "slice": [44, 44, 44, 44] } } }""",
            ("frame.png", UiThemeTests.Png(128, 128)));
        AssetPackRegistry.SetUiThemeForTests(null);
        var tooltip = new TooltipFrame(100);
        tooltip.SetLines([TooltipLine.Themed("a line", ThemeRoles.Text)]);
        tooltip.PlaceAtCursor(10, 10);
        var flat = tooltip.Bounds.Size;

        AssetPackRegistry.SetUiThemeForTests(popup);
        tooltip.PlaceAtCursor(10, 10);
        Assert.Equal(flat + new Point(2 * (THEMED_INSET - FLAT_PADDING)), tooltip.Bounds.Size);

        AssetPackRegistry.SetUiThemeForTests(null);
        tooltip.PlaceAtCursor(10, 10);
        Assert.Equal(flat, tooltip.Bounds.Size);
    }

    //the text view kept the colour that it got with its text
    [Fact]
    public void ATextViewWithARole_TakesTheColourOfANewTheme()
    {
        using var red = UiThemeTests.BuildPack("""{ "colors": { "text": "#ff0000" } }""");
        var view = new SelectableTextView(new Rectangle(0, 0, 100, 50)) { UseTheme = true };
        var label = view.FindChild<UILabel>("text")!;
        view.SetText("words", ThemeRoles.Text);

        AssetPackRegistry.SetUiThemeForTests(red);
        label.ApplyForegroundRole();
        Assert.Equal(Color.Red, label.DrawnForegroundColor);

        AssetPackRegistry.SetUiThemeForTests(null);
        label.ApplyForegroundRole();
        Assert.Equal(DialogPalette.ForRole(ThemeRoles.Text), label.DrawnForegroundColor);
    }

    private static FramePanel CreatePanel(string name)
    {
        if (name == "notice")
        {
            var notice = new MarkdownView(new Rectangle(4, 20, 632, 347));
            notice.Show("# Title");

            return notice;
        }

        FramePanel panel = name == "bank" ? new BankShopPanel() : new WorldListControl("test");
        panel.Visible = true;

        return panel;
    }

    //the first update shows or hides the scroll bars
    private static void Open(CenteredModalPanel modal)
    {
        if (modal is KeybindCaptureControl capture)
            capture.Show(CommandId.World_ToggleHelp, ChordSlot.Primary);
        else
            modal.Show();

        modal.Update(new GameTime());
    }

    //the bounds of the panel and of each element that shows in it; a hidden button of the bottom bar gets its place when
    //it shows
    private static List<string> LayoutOf(UIElement element)
    {
        var lines = new List<string> { $"{element.GetType().Name} {element.Name}: {element.Bounds}" };

        if (element is UIPanel panel)
            lines.AddRange(panel.Children.Where(child => child.Visible).SelectMany(LayoutOf));

        return lines;
    }

    [Fact]
    public void GrowAroundContentMovesTheChildrenInAndRunsOnce()
    {
        var themed = new GrowingPanel(themed: true);

        Assert.Equal(THEMED_INSET - FLAT_PADDING, themed.Offset);
        Assert.Equal(100 + 2 * themed.Offset, themed.Width);
        Assert.Equal(50 + 2 * themed.Offset, themed.Height);
        Assert.Equal(THEMED_INSET, themed.Children[0].X);
        Assert.Equal(THEMED_INSET, themed.Children[0].Y);
        Assert.Throws<InvalidOperationException>(themed.GrowAgain);

        var flat = new GrowingPanel(themed: false);

        Assert.Equal(0, flat.Offset);
        Assert.Equal(100, flat.Width);
        Assert.Equal(FLAT_PADDING, flat.Children[0].X);
    }

    //a panel that lays out one child at the flat padding, as the hand-framed world panels do
    private sealed class GrowingPanel : FramePanel
    {
        public int Offset => ContentOffset;

        public GrowingPanel(bool themed)
        {
            UseTheme = themed;
            Width = 100;
            Height = 50;
            AddChild(new UIPanel { X = FLAT_PADDING, Y = FLAT_PADDING, Width = 10, Height = 10 });
            GrowAroundContent(FLAT_PADDING);
        }

        public void GrowAgain() => GrowAroundContent(FLAT_PADDING);
    }

    //the content area of the same modal with no theme: a themed modal grows so that its content keeps this size
    private Point FlatContentSize(string modal)
    {
        AssetPackRegistry.SetUiThemeForTests(null);

        try
        {
            using var flat = Create(modal);

            return flat.ContentBounds.Size;
        } finally
        {
            AssetPackRegistry.SetUiThemeForTests(Theme);
        }
    }

    private static CenteredModalPanel Create(string modal) => modal switch
    {
        "boards"      => new BoardsModalControl(),
        "castable"    => new CastablePopupControl(),
        "keybind"     => new KeybindCaptureControl(),
        "serverinfo"  => new ServerInfoControl(),
        "certificate" => new CertificateTrustPromptControl(),
        "insecure"    => new InsecureConnectionPromptControl(),
        "pause"       => new PauseMenuControl(),
        "popup"       => new OkPopupMessageControl("Notice", showCancel: true),
        "itemamount"  => new ItemAmountControl(),
        "goldamount"  => new GoldAmountControl(),
        "textpopup"   => new TextPopupControl(),
        "paper"       => new PaperControl(),
        "profiletext" => new SelfProfileTextEditorControl(),
        "abilitydetails" => new AbilityMetadataDetailsControl(),
        "eventdetails" => new EventMetadataDetailsControl(),
        "exchange"    => new ExchangeControl(new Rectangle(0, 0, 640, 480)),
        "group"       => new GroupTabControl(),
        "groupbox"    => new GroupBoxViewerControl(),
        _             => throw new ArgumentOutOfRangeException(nameof(modal))
    };
}
