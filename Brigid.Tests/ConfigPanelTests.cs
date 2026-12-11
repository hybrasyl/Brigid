#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.LobbyLogin;
using Brigid.Data;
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

    //a folder that is a full path on every platform
    private static readonly string Games = Path.Combine(Path.GetTempPath(), "Games", "Dark Ages");
    private static readonly string Other = Path.Combine(Path.GetTempPath(), "Other");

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
            ["look_header", "sound_header", "window_header", "folder_header"],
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
        config.DataFolderRequested += () => raised.Add("folder");
        config.ThemeChosen += theme => raised.Add($"theme {theme ?? "null"}");

        LeftClick(config.FindChild<TextButton>("font")!);
        var toasts = config.ShowToasts.Checked;
        LeftClick(config.ShowToasts);
        config.SetWindowSize(2, 3);
        LeftClick(config.WindowSizeStepper.FindChild<TextButton>("previous")!);
        LeftClick(config.WindowSizeStepper.FindChild<TextButton>("next")!);
        LeftClick(config.ChangeFolderButton);
        config.Theme.Choose(config.Theme.Choice.Entries.Count - 1);

        Assert.Equal(["font", $"toasts {!toasts}", "window -1", "window 1", "folder", "theme none"], raised);
    }

    [Fact]
    public void TheSettersShowTheValues()
    {
        var config = new MainMenuControl().Config;

        config.SetFont("Iosevka");
        config.SetShowToasts(false);
        config.SetVolumes(3, 7, 0);
        config.SetWindowSize(2, 3);

        Assert.Equal("Font : Iosevka", config.FontText);
        Assert.False(config.ShowToasts.Checked);
        Assert.Equal((3, 7, 0), config.VolumesShown);
        Assert.Equal("1280×960", config.WindowSizeText);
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

    [Fact]
    public void ADataFolderThatIsNotTheRunningOneSaysRestart()
    {
        var config = new MainMenuControl().Config;

        config.SetDataFolder(Games, Games + Path.DirectorySeparatorChar);
        Assert.Equal(string.Empty, config.FolderStatusText);

        config.SetDataFolder(Other, Games);
        Assert.Equal(ConfigPanelControl.RESTART_HINT, config.FolderStatusText);
        Assert.Equal(Other, config.FolderText);
        Assert.True(config.ChangeFolderButton.Enabled);
    }

    //DA_ASSET_PATH sets the folder at each start, so a saved folder does not apply
    [Fact]
    public void AFolderFromTheEnvironmentCannotBeChanged()
    {
        var config = new MainMenuControl().Config;

        config.SetDataFolder(Other, Games, fromEnvironment: true);

        Assert.Equal(Games, config.FolderText);
        Assert.Equal(ConfigPanelControl.SET_BY_ENVIRONMENT, config.FolderStatusText);
        Assert.False(config.ChangeFolderButton.Enabled);
    }

    [Fact]
    public void AFolderWithNoDataIsAnError_AndTheShownFolderStays()
    {
        var config = new MainMenuControl().Config;
        config.SetDataFolder(Games, Games);

        config.ShowDataFolderError();

        Assert.Equal(ConfigPanelControl.NOT_DATA_FOLDER, config.FolderStatusText);
        Assert.Equal(Games, config.FolderText);
    }

    //the end of a path names the folder, so a long path shows its end
    [Fact]
    public void ALongFolderShowsItsEnd()
    {
        var config = new MainMenuControl().Config;
        var folder = Path.Combine([Path.GetTempPath(), .. Enumerable.Repeat("a long folder name", 12), "Dark Ages"]);

        config.SetDataFolder(folder, folder);

        Assert.StartsWith("…", config.FolderText);
        Assert.EndsWith(Path.DirectorySeparatorChar + "Dark Ages", config.FolderText);
    }
}

/// <summary>BRIG-218: the pure rules that the Config panel uses.</summary>
public class ConfigRulesTests
{
    //a fixed width per character, so the cut is exact
    private static int Measure(string text) => text.Length * 6;

    [Fact]
    public void TextThatFitsHasNoEllipsis() => Assert.Equal("short", TextRenderer.FitEndWithEllipsis("short", 60, Measure));

    [Fact]
    public void TheLongestEndThatFitsFollowsTheEllipsis()
    {
        var fitted = TextRenderer.FitEndWithEllipsis("abcdefghij", 36, Measure);

        Assert.Equal("…fghij", fitted);
        Assert.True(Measure(fitted) <= 36);
    }

    [Fact]
    public void AnEndDoesNotStartInHalfOfASurrogatePair()
    {
        var fitted = TextRenderer.FitEndWithEllipsis("abc\U0001F600def", 30, Measure);

        Assert.False(char.IsLowSurrogate(fitted[1]));
    }

    private static readonly string Games = Path.Combine(Path.GetTempPath(), "Games", "Dark Ages");

    [Fact]
    public void ASeparatorAtTheEndAndOuterSpacesNameTheSameFolder()
    {
        Assert.True(DataContext.IsSameDataDirectory(Games, Games + Path.DirectorySeparatorChar));
        Assert.True(DataContext.IsSameDataDirectory(Games, $"  {Games}  "));
        Assert.False(DataContext.IsSameDataDirectory(Games, Path.Combine(Path.GetTempPath(), "Other")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ABlankPathNamesNoFolder(string? path) => Assert.False(DataContext.IsSameDataDirectory(path, path));

    //Path.GetFullPath throws on a NUL, which a hand edit of the launcher config can put in a path
    [Fact]
    public void APathWithANulNamesNoFolder() => Assert.False(DataContext.IsSameDataDirectory("bad\0path", "bad\0path"));

    [Fact]
    public void OnWindowsAndMacOsAFolderIgnoresCase()
    {
        if (OperatingSystem.IsLinux())
            return;

        Assert.True(DataContext.IsSameDataDirectory(Games, Games.ToUpperInvariant()));
    }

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
