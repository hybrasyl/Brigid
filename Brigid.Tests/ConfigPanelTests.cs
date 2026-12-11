#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.LobbyLogin;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Systems;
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

    private static void PressOn(UIElement target, UIElement handler) => handler.OnMouseDown(new MouseDownEvent { Button = MouseButton.Left, Target = target });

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

    [Fact]
    public void APressOnTheMenuBackgroundClosesThePanel_AndAPressOnAControlDoesNot()
    {
        var menu = new MainMenuControl();
        menu.Config.Open();

        PressOn(menu.CreateButton, menu);
        Assert.True(menu.Config.Visible);

        PressOn(menu, menu);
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
        LeftClick(config.FindChild<Stepper>("window_size")!.FindChild<TextButton>("previous")!);
        LeftClick(config.FindChild<Stepper>("window_size")!.FindChild<TextButton>("next")!);
        LeftClick(config.ChangeFolderButton);
        config.Theme.Choose(config.Theme.Choice.Entries.Count - 1);

        Assert.Equal(["font", $"toasts {!toasts}", "window -1", "window 1", "folder", "theme none"], raised);
    }

    [Fact]
    public void TheSettersShowTheValues()
    {
        var config = new MainMenuControl().Config;

        config.SetFont("Iosevka");
        config.SetVolumes(3, 7, 0);
        config.SetWindowSize(2);

        Assert.Equal("Font : Iosevka", config.FontText);
        Assert.Equal((3, 7, 0), config.Volumes);
        Assert.Equal("1280×960", config.WindowSizeText);
    }

    [Fact]
    public void ADataFolderThatIsNotTheRunningOneSaysRestart()
    {
        var config = new MainMenuControl().Config;

        config.SetDataFolder(@"C:\Games\Dark Ages", @"C:\Games\Dark Ages\");
        Assert.Equal(string.Empty, config.FolderStatusText);

        config.SetDataFolder(@"D:\Other", @"C:\Games\Dark Ages");
        Assert.Equal(ConfigPanelControl.RESTART_HINT, config.FolderStatusText);
        Assert.Equal(@"D:\Other", config.FolderText);
    }

    [Fact]
    public void AFolderWithNoDataIsAnError_AndTheShownFolderStays()
    {
        var config = new MainMenuControl().Config;
        config.SetDataFolder(@"C:\Games\Dark Ages", @"C:\Games\Dark Ages");

        config.ShowDataFolderError();

        Assert.Equal(ConfigPanelControl.NOT_DATA_FOLDER, config.FolderStatusText);
        Assert.Equal(@"C:\Games\Dark Ages", config.FolderText);
    }

    //the end of a path names the folder, so a long path shows its end
    [Fact]
    public void ALongFolderShowsItsEnd()
    {
        var config = new MainMenuControl().Config;
        var folder = @"C:\" + string.Join('\\', Enumerable.Repeat("a long folder name", 12)) + @"\Dark Ages";

        config.SetDataFolder(folder, folder);

        Assert.StartsWith("…", config.FolderText);
        Assert.EndsWith(@"\Dark Ages", config.FolderText);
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

    [Theory]
    [InlineData(@"C:\Games\Dark Ages", @"C:\Games\Dark Ages\", true)]
    [InlineData(@"C:\Games\Dark Ages", @"  C:\Games\Dark Ages  ", true)]
    [InlineData(@"C:\Games\Dark Ages", @"C:\Games\Other", false)]
    [InlineData(null, @"C:\Games\Dark Ages", false)]
    [InlineData(@"C:\Games\Dark Ages", "", false)]
    public void IsSameFolderIgnoresTheEndSeparatorAndSpaces(string? a, string? b, bool expected) => Assert.Equal(expected, ClientChoices.IsSameFolder(a, b));

    [Fact]
    public void OnWindowsAndMacOsAFolderIgnoresCase()
    {
        if (OperatingSystem.IsLinux())
            return;

        Assert.True(ClientChoices.IsSameFolder(@"C:\Games\Dark Ages", @"c:\games\dark ages"));
    }

    [Fact]
    public void AWindowSizeIsItsPixels() => Assert.Equal("1920×1440", ClientChoices.WindowSizeLabel(3));
}
