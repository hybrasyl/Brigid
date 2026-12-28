using System.Reflection;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Rendering.Markdown;
using Brigid.Systems;
using Brigid.Systems.Keybinds;
using Brigid.ViewModel;
using Microsoft.Xna.Framework;
using Xunit;

namespace Brigid.Tests;

// BRIG-153: the Help window of the new HUD, an (H) panel: it opens at the place of a large panel, its maximize gives it
// the full screen and back, and its content lays out at each size. The search, its clear, a category fold and a topic.
[Collection("FontEngine")]
public sealed class HelpWindowTests : IDisposable
{
    private readonly List<UIElement> Owned = [];

    public HelpWindowTests() => FontEngine.Initialize(0);

    public void Dispose()
    {
        foreach (var owned in Owned)
            owned.Dispose();
    }

    private static HelpTopic Topic(string category, string title, string text) => new(category, title, () => text);

    private static readonly IReadOnlyList<HelpTopic> Topics =
    [
        Topic("Controls", "Keys", "# Keys\n\nThe keys."),
        Topic("Interface", "Chat", "Press Enter to type."),
        Topic("Interface", "HUD windows", "The row of buttons.")
    ];

    private MainHudControl NewHud()
    {
        var hud = new MainHudControl(DispatchProxy.Create<IWorldHud, MainHudControlTests.RecordingHud>(), attributes: new PlayerAttributes(), chat: new Chat());
        Owned.Add(hud);

        return hud;
    }

    private HelpWindowControl Bound(MainHudControl hud)
    {
        var window = new HelpWindowControl(Topics);
        hud.Windows.BindPanel(HudWindows.Help, window, window.ShowAgain, window.EndTyping);

        return window;
    }

    private static void Click(UIElement element) => element.OnClick(new ClickEvent { Button = MouseButton.Left });

    private static string Label(HelpRow row) => row.Topic?.Title ?? row.Category;

    [Fact]
    public void TheReportButtonIsUnderTheList_AtBothSizes_AndHelpStaysOpen()
    {
        var hud = NewHud();
        var window = Bound(hud);
        var requests = 0;
        window.ReportRequested += () => requests++;
        hud.Windows.Open(HudWindows.Help);

        foreach (var size in new[] { MainHudLayout.LargePanel.Size, MainHudLayout.Screen.Size })
        {
            var height = size.Y - 60;
            var layout = MainHudLayout.HelpIn(size.X - 12, height);

            Assert.Equal(new Point(116, ButtonTiers.NORMAL), layout.Report.Size);
            Assert.Equal(height, layout.Report.Bottom);
            Assert.True(layout.Topics.Bottom < layout.Report.Y);
            Assert.True(layout.Report.Right <= layout.Topics.Right);
        }

        Click(window.FindChild<TextButton>("report_button")!);

        Assert.Equal(1, requests);
        Assert.True(window.Visible);
    }

    [Fact]
    public void HelpIsAnHPanelWithAMaximizeButton()
    {
        Assert.Equal(HudPanelSize.LargeMaximizable, HudWindows.Help.Panel);
        Assert.Equal(CommandId.World_ToggleHelp, HudWindows.Help.Key);

        var panel = new HudPanel(HudWindows.Help);
        Owned.Add(panel);

        var close = panel.FindChild<TextButton>("close")!;
        var maximize = panel.FindChild<TextButton>("maximize")!;
        Assert.Equal(MainHudLayout.LargePanel.Size, panel.Bounds.Size);
        Assert.Equal(close.X - HudPanel.BUTTON_GAP - HudPanel.TITLE_BUTTON_SIZE, maximize.X);
        Assert.Null(panel.FindChild<UIElement>("swap_sides"));
        Assert.Null(new HudPanel(HudWindows.Map).FindChild<UIElement>("maximize"));
    }

    //a title button that a window adds at the right end moves with the X when the panel fills the screen
    [Fact]
    public void AnAddedTitleButtonFollowsTheRightEdge()
    {
        var panel = new HudPanel(HudWindows.Help);
        Owned.Add(panel);
        var button = panel.AddTitleButton("extra", ThemeRoles.IconPanelSwapSides, ButtonTooltip.Text("Extra"));
        var fromRight = panel.Width - button.X;

        panel.SetBounds(MainHudLayout.Screen);

        Assert.Equal(fromRight, panel.Width - button.X);
        Assert.Equal(panel.FindChild<TextButton>("maximize")!.X - HudPanel.BUTTON_GAP - HudPanel.TITLE_BUTTON_SIZE, button.X);
    }

    //the maximize button gives the panel the full screen, over the HUD; the buttons, the title and the content follow
    [Fact]
    public void TheMaximizeButtonFillsTheScreenAndBack()
    {
        var hud = NewHud();
        var window = Bound(hud);
        var panel = hud.Windows.PanelFor(HudWindows.Help);
        var close = panel.FindChild<TextButton>("close")!;
        var maximize = panel.FindChild<TextButton>("maximize")!;
        var title = panel.FindChild<UILabel>("title")!;

        Click(hud.FindChild<UIPanel>("window_buttons")!.FindChild<IconButton>("help")!);
        Assert.True(panel.Visible);
        Assert.Equal(MainHudLayout.LargePanel, panel.Bounds);
        var smallTopic = window.TopicView.Bounds;

        Click(maximize);

        Assert.Equal(MainHudLayout.Screen, panel.Bounds);
        Assert.True(hud.Windows.IsMaximized(HudWindows.Help));
        Assert.Equal(panel.Width - HudPanel.PADDING - HudPanel.TITLE_BUTTON_SIZE, close.X);
        Assert.Equal(close.X - HudPanel.BUTTON_GAP - HudPanel.TITLE_BUTTON_SIZE, maximize.X);
        Assert.Equal(panel.Width, 2 * title.X + title.Width);
        Assert.Equal(panel.ContentBounds, window.Bounds);
        Assert.Equal(panel.Height - 2 * HudPanel.PADDING - HudPanel.TITLE_HEIGHT, window.Height);
        Assert.True(window.TopicView.Width > smallTopic.Width);
        Assert.True(window.TopicView.Height > smallTopic.Height);
        Assert.Equal("-", MaximizeText(maximize));

        Click(maximize);

        Assert.Equal(MainHudLayout.LargePanel, panel.Bounds);
        Assert.Equal(smallTopic, window.TopicView.Bounds);
        Assert.Equal(panel.Width - HudPanel.PADDING - HudPanel.TITLE_BUTTON_SIZE, close.X);
        Assert.Equal("+", MaximizeText(maximize));

        //a close forgets the full screen
        Click(maximize);
        hud.Windows.Close(HudWindows.Help);
        hud.Windows.Open(HudWindows.Help);
        Assert.Equal(MainHudLayout.LargePanel, panel.Bounds);
        Assert.Equal("+", MaximizeText(maximize));
    }

    private static string MaximizeText(TextButton button) => button.Children.OfType<UILabel>().Single().Text;

    //the list holds the rows that fit: the full screen holds more rows, and the rows still show the topics
    [Fact]
    public void TheListGrowsWithThePanel()
    {
        var hud = NewHud();
        var window = Bound(hud);
        hud.Windows.Open(HudWindows.Help);
        var small = window.Rows.Count();

        hud.Windows.ToggleMaximized(HudWindows.Help);
        window.BindRowsNow();

        Assert.True(window.Rows.Count() > small);
        Assert.Equal(["Controls", "Keys", "Interface", "Chat", "HUD windows"], window.Rows.Where(row => row.Visible).Select(row => Label(row.Item!)));
    }

    //the content stays in the panel's content at both sizes, so the window keeps one size under any theme
    [Fact]
    public void TheContentFitsThePanelAtBothSizes()
    {
        var hud = NewHud();
        var window = Bound(hud);
        hud.Windows.Open(HudWindows.Help);

        foreach (var _ in new[] { false, true })
        {
            var content = new Rectangle(0, 0, window.Width, window.Height);
            Assert.All(window.Children, child => Assert.True(content.Contains(child.Bounds), child.Name));
            Assert.Equal(hud.Windows.PanelFor(HudWindows.Help).ContentBounds.Size, window.Bounds.Size);
            hud.Windows.ToggleMaximized(HudWindows.Help);
        }

        UiAssert.NamedTree(window);
    }

    [Fact]
    public void TheFirstTopicShowsWhenTheWindowOpens()
    {
        var hud = NewHud();
        var window = Bound(hud);

        hud.Windows.Open(HudWindows.Help);

        Assert.Equal("Keys", window.Selected!.Title);
        Assert.True(window.TopicView.Block.ContentHeight > 0);
    }

    // The topic text is smaller than the markdown default, and the headings scale with it.
    [Fact]
    public void ATopicDrawsSmallerThanTheMarkdownDefault()
    {
        var window = Bound(NewHud());

        Assert.Equal(HelpWindowControl.TOPIC_TEXT_SIZE, window.TopicView.Block.TextSize);
        Assert.True(HelpWindowControl.TOPIC_TEXT_SIZE < MarkdownLayoutEngine.BODY_SIZE);
    }

    [Fact]
    public void AClickOnATopicShowsIt()
    {
        var hud = NewHud();
        var window = Bound(hud);
        hud.Windows.Open(HudWindows.Help);
        window.BindRowsNow();
        var keysHeight = window.TopicView.Block.ContentHeight;

        Click(window.Rows.Single(row => row.Item?.Topic?.Title == "Chat"));
        window.BindRowsNow();

        Assert.Equal("Chat", window.Selected!.Title);
        Assert.NotEqual(keysHeight, window.TopicView.Block.ContentHeight);
        Assert.True(window.Rows.Single(row => row.Item?.Topic?.Title == "Chat").IsSelected);
        Assert.False(window.Rows.Single(row => row.Item?.Topic?.Title == "Keys").IsSelected);
    }

    [Fact]
    public void AClickOnAHeaderFoldsAndUnfoldsItsCategory()
    {
        var hud = NewHud();
        var window = Bound(hud);
        hud.Windows.Open(HudWindows.Help);
        window.BindRowsNow();

        Click(window.Rows.Single(row => row.Item is { IsHeader: true, Category: "Interface" }));
        window.BindRowsNow();

        Assert.Equal(["Controls", "Keys", "Interface"], window.RowsShown.Select(Label));
        Assert.Equal("+ Interface", window.Rows.Single(row => row.Item is { IsHeader: true, Category: "Interface" }).TextShown);

        Click(window.Rows.Single(row => row.Item is { IsHeader: true, Category: "Interface" }));

        Assert.Equal(5, window.RowsShown.Count);
    }

    [Fact]
    public void TheSearchFiltersTheListAndItsXClearsIt()
    {
        var hud = NewHud();
        var window = Bound(hud);
        hud.Windows.Open(HudWindows.Help);

        window.Search.Text = "ENTER";
        window.Update(new GameTime());

        Assert.Equal(["Interface", "Chat"], window.RowsShown.Select(Label));
        Assert.False(window.NoMatchShown);

        window.Search.Text = "kiwi";
        window.Update(new GameTime());

        Assert.Empty(window.RowsShown);
        Assert.True(window.NoMatchShown);

        Click(window.Clear);

        Assert.Equal(string.Empty, window.Search.Text);
        Assert.Equal(5, window.RowsShown.Count);
        Assert.False(window.NoMatchShown);
    }

    //a search shows each category unfolded, so a header click during a search changes no fold
    [Fact]
    public void AHeaderClickDuringASearchChangesNoFold()
    {
        var hud = NewHud();
        var window = Bound(hud);
        hud.Windows.Open(HudWindows.Help);
        window.Search.Text = "enter";
        window.Update(new GameTime());
        window.BindRowsNow();

        Click(window.Rows.Single(row => row.Item is { IsHeader: true, Category: "Interface" }));
        window.ClearSearch();

        Assert.Equal(5, window.RowsShown.Count);
    }

    //the list keeps its rows at a new size, and shows the selected topic at each size
    [Fact]
    public void TheSelectedTopicStaysInViewWhenThePanelChangesSize()
    {
        var hud = NewHud();
        var topics = Enumerable.Range(1, 60).Select(index => Topic("Many", $"Topic {index:D2}", "Text.")).ToList();
        var window = new HelpWindowControl(topics);
        hud.Windows.BindPanel(HudWindows.Help, window, window.ShowAgain, window.EndTyping);
        hud.Windows.Open(HudWindows.Help);
        var small = window.Rows.ToList();
        window.Select(topics[^1]);

        hud.Windows.ToggleMaximized(HudWindows.Help);
        window.BindRowsNow();

        Assert.True(window.Rows.Count() > small.Count);
        Assert.Equal(small, window.Rows.Take(small.Count));
        Assert.Contains(window.Rows, row => row.Visible && row.IsSelected && (row.Item!.Topic == topics[^1]));

        hud.Windows.ToggleMaximized(HudWindows.Help);
        window.BindRowsNow();

        Assert.Equal(small, window.Rows);
        Assert.Contains(window.Rows, row => row.Visible && row.IsSelected && (row.Item!.Topic == topics[^1]));
    }

    //the window shows its topic again at each open, so the keys topic shows the keys of now
    [Fact]
    public void TheTopicIsMadeAgainAtEachOpen()
    {
        var hud = NewHud();
        var text = "short";
        var window = new HelpWindowControl([new HelpTopic("Controls", "Keys", () => text)]);
        hud.Windows.BindPanel(HudWindows.Help, window, window.ShowAgain, window.EndTyping);

        hud.Windows.Open(HudWindows.Help);
        var before = window.TopicView.Block.ContentHeight;

        text = string.Join("\n\n", Enumerable.Repeat("A longer line of text.", 20));
        hud.Windows.Close(HudWindows.Help);
        hud.Windows.Open(HudWindows.Help);

        Assert.True(window.TopicView.Block.ContentHeight > before);
    }

    //a topic's text names the keys now: after a key changed, the search kept the results of the old key
    [Fact]
    public void TheSearchFindsTheTopicsAgainAfterAKeyChange()
    {
        var key = "F9";
        var window = new HelpWindowControl([new HelpTopic("Controls", "Keys", () => $"Ignore is {key}.")]);
        Owned.Add(window);
        window.Search.Text = "F8";
        window.Update(new GameTime());
        Assert.True(window.NoMatchShown);

        key = "F8";
        window.ShowAgain();

        Assert.False(window.NoMatchShown);
    }
}
