#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.LobbyLogin;
using Brigid.Data.AssetPacks;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Systems;
using Microsoft.Xna.Framework;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-218: the Config panel of the main menu. It sits at the left of the menu, clear of the title, the button column
///     and the status line; the Config icon opens and closes it, and the X or a press on the menu background closes it;
///     the alerts hide under it. It changes no setting itself: each control raises its event, and the screen gives the
///     result back.
/// </summary>
[Collection("FontEngine")]
public class ConfigPanelTests
{
    public ConfigPanelTests() => FontEngine.Initialize(0);

    private static void LeftClick(UIElement element) => element.OnClick(new ClickEvent { Button = MouseButton.Left });

    private static BufferedInputEvent Press(int x, int y) => BufferedInputEvent.ForMouseButton(MouseButton.Left, true, x, y, KeyModifiers.None);

    private static BufferedInputEvent Release(int x, int y) => BufferedInputEvent.ForMouseButton(MouseButton.Left, false, x, y, KeyModifiers.None);

    private static Point Middle(UIElement element) => new(element.ScreenX + element.Width / 2, element.ScreenY + element.Height / 2);

    //the menu in a dispatcher of its own, so that a press goes through the real hit test and bubble
    private static (InputDispatcher Dispatcher, MainMenuControl Menu) MenuInDispatcher()
    {
        var menu = new MainMenuControl();
        UiClips.Lay(menu);

        return (new InputDispatcher(registerAsInstance: false), menu);
    }

    //BRIG-218: with many themes, the open theme list stays inside the panel, which clips it
    [Fact]
    public void TheOpenThemeListStaysInsideThePanelWithManyThemes()
    {
        var themes = Enumerable.Range(0, 40).Select(i => new UiThemeChoices.Entry($"theme{i}", $"Theme {i}")).ToList();
        var config = new MainMenuControl().Config;
        var many = new ConfigPanelControl(new Rectangle(config.X, config.Y, config.Width, config.Height), themes);

        many.Theme.Choice.Open();

        var listBottom = many.Theme.Y + many.Theme.Choice.Height;
        Assert.True(many.Theme.Choice.FirstVisibleRow == 0 && listBottom <= many.Height, $"the list ends at {listBottom}, the panel at {many.Height}");
    }

    [Fact]
    public void EveryChildHasAUniqueName()
    {
        var menu = new MainMenuControl();

        Assert.Equal("config", menu.Config.Name);
        UiAssert.NamedTree(menu.Config);
    }

    [Fact]
    public void TheSectionsAreInTheirOrder()
    {
        var config = new MainMenuControl().Config;

        Assert.Equal(
            ["look_header", "sound_header", "window_header", "start_header"],
            config.Children.Where(child => child.Name.EndsWith("_header")).OrderBy(child => child.Y).Select(child => child.Name));
    }

    [Fact]
    public void TheContentFitsThePanel()
    {
        var config = new MainMenuControl().Config;

        Assert.True(config.ContentBottom <= config.Height, $"content ends at {config.ContentBottom}, the panel at {config.Height}");
        Assert.All(config.Children, child => Assert.True(child.X + child.Width <= config.Width, child.Name));
    }

    //the flow buttons stay usable beside the panel, and the title and the status line show
    [Fact]
    public void ThePanelIsClearOfTheTitleTheButtonsAndTheStatusLine()
    {
        var menu = new MainMenuControl();
        var config = menu.Config;

        Assert.True(config.Y >= menu.FindChild<UIElement>("title")!.Y + menu.FindChild<UIElement>("title")!.Height);
        Assert.True(config.X + config.Width < menu.FindChild<UIPanel>("buttons")!.X);
        Assert.True(config.Y + config.Height < menu.FindChild<UIPanel>("status")!.Y);
    }

    [Fact]
    public void TheConfigIconOpensAndClosesThePanel()
    {
        var menu = new MainMenuControl();

        Assert.False(menu.Config.Visible);

        LeftClick(menu.ConfigButton);
        Assert.True(menu.Config.Visible);

        LeftClick(menu.ConfigButton);
        Assert.False(menu.Config.Visible);
    }

    [Fact]
    public void TheXClosesThePanel()
    {
        var config = new MainMenuControl().Config;
        config.Open();

        LeftClick(config.CloseButton);

        Assert.False(config.Visible);
    }

    //one click on the gear opens the panel: the press does not reach the menu background as well
    [Fact]
    public void AClickOnTheGearOpensThePanel()
    {
        var (dispatcher, menu) = MenuInDispatcher();
        using var _ = dispatcher;
        var gear = Middle(menu.ConfigButton);

        dispatcher.DispatchEvents(menu, [Press(gear.X, gear.Y), Release(gear.X, gear.Y)], 0);

        Assert.True(menu.Config.Visible);
    }

    [Fact]
    public void APressInThePanelOrOnAMenuButtonKeepsItOpen_AndAPressOnTheBackgroundClosesIt()
    {
        var (dispatcher, menu) = MenuInDispatcher();
        using var _ = dispatcher;
        menu.Config.Open();

        var inPanel = new Point(menu.Config.ScreenX + menu.Config.Width / 2, menu.Config.ScreenY + menu.Config.Height - 4);
        dispatcher.DispatchEvents(menu, [Press(inPanel.X, inPanel.Y), Release(inPanel.X, inPanel.Y)], 0);
        Assert.True(menu.Config.Visible);

        var story = Middle(menu.StoryButton);
        dispatcher.DispatchEvents(menu, [Press(story.X, story.Y)], 1000);
        Assert.True(menu.Config.Visible);

        //below the button column, above the icon row
        dispatcher.DispatchEvents(menu, [Press(560, 400)], 2000);
        Assert.False(menu.Config.Visible);
    }

    //a theme change from the panel made the lobby again, and on a slow server the panel floated over the covered menu
    [Fact]
    public void ACoverHoldsThePanel()
    {
        var menu = new MainMenuControl();
        menu.Config.Open();

        menu.CoverUntilGreeting();

        Assert.False(menu.Config.Visible);
        Assert.True(menu.IsConfigOpen);
    }

    //a modal or a cover holds the panel, and the end of the hold opens it again
    [Fact]
    public void TheEndOfAHoldOpensThePanelAgain()
    {
        var menu = new MainMenuControl();
        menu.Config.Open();

        menu.HoldConfig(true);
        Assert.False(menu.Config.Visible);

        menu.HoldConfig(true);
        menu.HoldConfig(false);
        Assert.True(menu.Config.Visible);
        Assert.True(menu.IsConfigOpen);

        //a panel that the player closed stays closed after the next hold
        menu.Config.Close();
        menu.HoldConfig(true);
        menu.HoldConfig(false);
        Assert.False(menu.Config.Visible);
        Assert.False(menu.IsConfigOpen);
    }

    [Fact]
    public void TheAlertsHideWhileThePanelIsOpen()
    {
        var menu = new MainMenuControl();
        menu.Alerts.Add(MenuAlerts.Offline(() => { }));

        menu.Config.Open();
        Assert.True(menu.Alerts.Covered);

        menu.Config.Close();
        Assert.False(menu.Alerts.Covered);

        //a popup still covers them after the panel closes
        menu.SetCovered(true);
        menu.Config.Open();
        menu.Config.Close();
        Assert.True(menu.Alerts.Covered);
    }

    [Fact]
    public void EachControlRaisesItsEvent()
    {
        var config = new MainMenuControl().Config;
        var raised = new List<string>();

        config.FontRequested += () => raised.Add("font");
        config.ShowToastsChanged += show => raised.Add($"toasts {show}");
        config.WindowSizeStepped += step => raised.Add($"window {step}");
        config.ShowLauncherAtStartChanged += show => raised.Add($"launcher {show}");
        config.ThemeChosen += theme => raised.Add($"theme {theme ?? "null"}");

        LeftClick(config.FindChild<TextButton>("font")!);
        var toasts = config.ShowToasts.Checked;
        LeftClick(config.ShowToasts);
        config.SetWindowSize(2, 3);
        LeftClick(config.WindowSizeStepper.FindChild<TextButton>("previous")!);
        LeftClick(config.WindowSizeStepper.FindChild<TextButton>("next")!);
        var launcher = config.ShowLauncherAtStart.Checked;
        LeftClick(config.ShowLauncherAtStart);
        config.Theme.Choose(config.Theme.Choice.Entries.Count - 1);

        Assert.Equal(["font", $"toasts {!toasts}", "window -1", "window 1", $"launcher {!launcher}", "theme none"], raised);
    }

    [Fact]
    public void TheSettersShowTheValues()
    {
        var config = new MainMenuControl().Config;

        config.SetFont("Iosevka");
        config.SetShowToasts(false);
        config.SetVolumes(3, 7, 0);
        config.SetWindowSize(2, 3);
        config.SetShowLauncherAtStart(true);
        config.SetTheme(AssetPackRegistry.NO_UI_THEME);

        Assert.Equal(config.Theme.Choice.Entries.Count - 1, config.Theme.Choice.SelectedIndex);
        Assert.Equal("Font : Iosevka", config.FontText);
        Assert.False(config.ShowToasts.Checked);
        Assert.True(config.ShowLauncherAtStart.Checked);
        Assert.Equal((3, 7, 0), config.VolumesShown);
        Assert.Equal("1280×960", config.WindowSizeStepper.ValueText);
    }

    //a size stops at its ends, so the button that points past an end is disabled
    [Theory]
    [InlineData(1, 3, false, true)]
    [InlineData(2, 3, true, true)]
    [InlineData(3, 3, true, false)]
    [InlineData(1, 1, false, false)]
    public void TheWindowSizeStepperStopsAtItsEnds(int size, int max, bool previous, bool next)
    {
        var config = new MainMenuControl().Config;

        config.SetWindowSize(size, max);

        Assert.Equal(previous, config.WindowSizeStepper.FindChild<TextButton>("previous")!.Enabled);
        Assert.Equal(next, config.WindowSizeStepper.FindChild<TextButton>("next")!.Enabled);
    }
}

/// <summary>BRIG-218: the pure rules that the Config panel uses.</summary>
public class ConfigRulesTests
{
    [Theory]
    [InlineData(2, 1, 3, 3)]
    [InlineData(2, -1, 3, 1)]
    [InlineData(3, 1, 3, null)]
    [InlineData(1, -1, 3, null)]
    [InlineData(1, 1, 0, null)]
    public void AStepPastAnEndDoesNothing(int current, int step, int max, int? expected) => Assert.Equal(expected, ClientChoices.SteppedWindowSize(current, step, max));

    [Fact]
    public void AWindowSizeIsItsPixels() => Assert.Equal("1920×1440", ClientChoices.WindowSizeLabel(3));
}
