#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.LobbyLogin;
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     The BRIG-107 main menu: every child is addressable by a lowercase name for a later <c>ui_panels</c> pack, the
///     buttons that need a lobby connection follow it and the others do not, and the status line shows the server.
/// </summary>
[Collection("FontEngine")]
public class MainMenuControlTests
{
    public MainMenuControlTests() => FontEngine.Initialize(0);

    [Fact]
    public void EveryChildHasAUniqueName()
    {
        var menu = new MainMenuControl();

        Assert.Equal("mainmenu", menu.Name);
        UiAssert.NamedTree(menu);
    }

    [Fact]
    public void TheButtonsAreInTheirOrder()
    {
        var menu = new MainMenuControl();
        var column = menu.FindChild<UIPanel>("buttons")!;

        Assert.Equal(
            ["create", "continue", "password", "story", "exit"],
            column.Children.OrderBy(button => button.Y).Select(button => button.Name));
    }

    //BRIG-218: the utilities leave the column for a row of icons at the bottom right, each with its role and a tooltip
    [Fact]
    public void TheIconRowIsServersConfigHomepageAbout()
    {
        var menu = new MainMenuControl();
        var row = menu.FindChild<UIPanel>("icons")!;
        var icons = row.Children.OfType<IconButton>().OrderBy(button => button.X).ToList();

        Assert.Equal(["servers", "config", "homepage", "about"], icons.Select(button => button.Name));
        Assert.Equal(ThemeRoles.MenuIcons, icons.Select(button => button.Role));
        Assert.Equal(["Servers", "Config", "Homepage", "About"], icons.Select(button => button.TooltipLines!().Single().Text));
    }

    //the row is at the right end of the status line, with the status line's margins, and the status line ends before it
    [Fact]
    public void TheIconRowEndsTheStatusLine()
    {
        var menu = new MainMenuControl();
        var row = menu.FindChild<UIPanel>("icons")!;
        var status = menu.FindChild<UIPanel>("status")!;

        Assert.Equal(menu.Width - status.X, row.X + row.Width);
        Assert.Equal(status.Y + status.Height, row.Y + row.Height);
        Assert.True(status.X + status.Width < row.X);
        Assert.True(row.X >= menu.Alerts.X + AlertsPanel.PANEL_WIDTH);
        var column = menu.FindChild<UIPanel>("buttons")!;
        Assert.True(row.Y > column.Y + column.Height);
    }

    //a usual status line (version, a server name with the padlock, an update notice) fits before the row
    [Fact]
    public void AUsualStatusLineEndsBeforeTheIconRow()
    {
        var menu = new MainMenuControl();
        menu.SetConnection("qa.hybrasyl.com", true, "Hybrasyl QA Server");
        menu.Update(new GameTime());

        var server = menu.FindChild<UILabel>("server")!;
        Assert.True(menu.FindChild<UIPanel>("status")!.X + server.X + server.Width < menu.FindChild<UIPanel>("icons")!.X);
    }

    [Theory]
    [MemberData(nameof(MenuIconRoles))]
    public void EveryMenuIconHasBuiltInArt(string role) => Assert.True(BuiltInArt.Has(role), role);

    public static TheoryData<string> MenuIconRoles() => new(ThemeRoles.MenuIcons);

    //the menu hosts the tooltips: the pointer on an icon shows its name, the leave hides it, and a cover clears it
    [Fact]
    public void TheMenuShowsTheTooltipOfTheIconUnderThePointer()
    {
        var menu = new MainMenuControl();

        menu.ConfigButton.OnMouseEnter();
        Assert.Equal(["Config"], menu.TooltipLinesShown.Select(line => line.Text));

        //over the icon, clear of the status line under the row
        var frame = menu.PlaceTooltipForTests()!;
        Assert.True(frame.Y + frame.Height < menu.ConfigButton.ScreenY);

        menu.ConfigButton.OnMouseLeave();
        Assert.Empty(menu.TooltipLinesShown);

        menu.AboutButton.OnMouseEnter();
        menu.SetCovered(true);
        Assert.Empty(menu.TooltipLinesShown);
    }

    //Enter can open About under a still pointer; the hover changes only at the next frame, so the open clears the tooltip
    [Fact]
    public void OpeningAboutClearsTheTooltip()
    {
        var menu = new MainMenuControl();

        menu.AboutButton.OnMouseEnter();
        menu.AboutButton.PerformClick();

        Assert.Empty(menu.TooltipLinesShown);
    }

    [Fact]
    public void OnlyTheConnectionButtonsWaitForTheLobby()
    {
        var menu = new MainMenuControl();

        //the menu starts with the connection buttons off, until the server greeting
        Assert.False(menu.ContinueButton.Enabled);
        Assert.False(menu.CreateButton.Enabled);
        Assert.False(menu.PasswordButton.Enabled);
        //Homepage opens the Hybrasyl homepage when the server sent none, so it works offline (BRIG-218)
        Assert.True(menu.HomepageButton.Enabled);
        Assert.True(menu.AboutButton.Enabled);
        Assert.True(menu.StoryButton.Enabled);
        Assert.True(menu.ConfigButton.Enabled);
        Assert.True(menu.ServersButton.Enabled);
        Assert.True(menu.ExitButton.Enabled);

        menu.EnableButtons();

        Assert.True(menu.ContinueButton.Enabled);

        menu.SetButtonsEnabled(false);

        Assert.False(menu.ContinueButton.Enabled);
        Assert.True(menu.AboutButton.Enabled);
        //the Servers window is the way to another server when this one cannot be reached (D5, D8)
        Assert.True(menu.ServersButton.Enabled);
        Assert.True(menu.StoryButton.Enabled);
        Assert.True(menu.ExitButton.Enabled);
    }

    [Fact]
    public void EveryChildOfTheOpenPanelsHasAUniqueName()
    {
        var menu = new MainMenuControl();

        //the alert tabs and actions, and the Story view, are made when they are needed
        menu.Alerts.Add(MenuAlerts.NoSound(true));
        menu.Alerts.Add(MenuAlerts.LegacyImport(() => { }, () => { }));
        Click(menu.StoryButton);

        UiAssert.NamedTree(menu);
    }

    [Fact]
    public void TheAlertsShowOnlyWhileThereIsAnAlert()
    {
        var menu = new MainMenuControl();

        Assert.False(menu.Alerts.Visible);

        menu.Alerts.Add(MenuAlerts.NoSound(false));
        Assert.True(menu.Alerts.Visible);

        menu.Alerts.RunAction(0);
        Assert.False(menu.Alerts.Visible);
    }

    [Fact]
    public void APopupCoversTheButtonsAndTheAlerts()
    {
        var menu = new MainMenuControl();
        menu.Alerts.Add(MenuAlerts.NoSound(false));

        menu.SetCovered(true);

        Assert.False(menu.FindChild<UIPanel>("buttons")!.Visible);
        Assert.False(menu.FindChild<UIPanel>("icons")!.Visible);
        Assert.False(menu.Alerts.Visible);
        Assert.True(menu.FindChild<UIPanel>("status")!.Visible);

        //an alert that arrives while the menu is covered waits
        menu.Alerts.Add(MenuAlerts.LegacyImport(() => { }, () => { }));
        Assert.False(menu.Alerts.Visible);

        menu.SetCovered(false);

        Assert.True(menu.FindChild<UIPanel>("buttons")!.Visible);
        Assert.True(menu.FindChild<UIPanel>("icons")!.Visible);
        Assert.True(menu.Alerts.Visible);
    }

    [Fact]
    public void TheMenuWaitsForTheGreetingThenGivesUp()
    {
        var menu = new MainMenuControl();
        var buttons = menu.FindChild<UIPanel>("buttons")!;

        menu.CoverUntilGreeting(5000);
        menu.Update(Elapsed(4000));

        Assert.False(buttons.Visible);
        Assert.True(menu.IsWaitingForGreeting);

        menu.Update(Elapsed(1500));

        Assert.True(buttons.Visible);
        Assert.False(menu.IsWaitingForGreeting);
    }

    [Fact]
    public void AGreetingInTimeKeepsTheMenuCovered()
    {
        var menu = new MainMenuControl();
        var buttons = menu.FindChild<UIPanel>("buttons")!;

        menu.CoverUntilGreeting(5000);

        //the greeting opens: the screen covers the menu, and the timeout no longer applies
        menu.SetCovered(true);
        menu.Update(Elapsed(10000));

        Assert.False(buttons.Visible);

        menu.SetCovered(false);

        Assert.True(buttons.Visible);
    }

    [Fact]
    public void EnabledButtonsEndTheWait()
    {
        var menu = new MainMenuControl();

        menu.CoverUntilGreeting(5000);
        menu.EnableButtons();

        Assert.True(menu.FindChild<UIPanel>("buttons")!.Visible);
        Assert.False(menu.IsWaitingForGreeting);
    }

    [Fact]
    public void DisabledButtonsDoNotEndTheWait()
    {
        var menu = new MainMenuControl();

        menu.CoverUntilGreeting(5000);
        menu.SetButtonsEnabled(false);

        Assert.True(menu.IsWaitingForGreeting);
    }

    [Fact]
    public void StoryOpensTheShippedStory()
    {
        var menu = new MainMenuControl();

        Click(menu.StoryButton);

        var story = menu.FindChild<StoryView>("storyview")!;

        Assert.True(story.Visible);
        Assert.True(story.IsModal);
        Assert.Equal(0, story.PageIndex);
    }

    [Fact]
    public void TheMenuThemesEverythingInIt()
    {
        var menu = new MainMenuControl();

        Assert.True(menu.ContinueButton.IsThemed);
        Assert.True(menu.FindChild<UIElement>("title")!.IsThemed);
    }

    [Theory]
    [InlineData("qa.hybrasyl.com", false, null, "qa.hybrasyl.com")]
    [InlineData("qa.hybrasyl.com", false, "Hybrasyl QA", "Hybrasyl QA")]
    [InlineData("qa.hybrasyl.com", true, "Hybrasyl QA", Glyphs.PADLOCK + "Hybrasyl QA")]
    [InlineData("qa.hybrasyl.com", true, " ", Glyphs.PADLOCK + "qa.hybrasyl.com")]
    public void TheStatusLineShowsTheServer(string host, bool secure, string? serverName, string expected)
    {
        var menu = new MainMenuControl();

        menu.SetConnection(host, secure, serverName);

        Assert.Equal(expected, menu.FindChild<UILabel>("server")!.Text);
    }

    [Fact]
    public void TheStatusLineDoesNotOverlap()
    {
        var menu = new MainMenuControl();
        menu.SetConnection("a.long.server.name.example.com", true, null);
        menu.Update(new GameTime());

        var version = menu.FindChild<UILabel>("version")!;
        var server = menu.FindChild<UILabel>("server")!;

        Assert.True(server.X >= version.X + version.Width);
    }

    [Fact]
    public void TheStatusLineIsMeasuredAgainAfterAResize()
    {
        var engine = FontEngine.Instance;
        var menu = new MainMenuControl();
        var server = menu.FindChild<UILabel>("server")!;

        menu.SetConnection("qa.hybrasyl.com", false, "Hybrasyl Quality Assurance Server");
        menu.Update(new GameTime());

        try
        {
            //a window resize changes the layout scale, so measured widths change with it
            engine.SetLayoutScale(1.75f, 1.75f);
            menu.Update(new GameTime());

            Assert.Equal(TextRenderer.MeasureWidth(server.Text) + 2, server.Width);
        } finally
        {
            engine.SetLayoutScale(1f, 1f);
        }

        menu.Update(new GameTime());
        Assert.Equal(TextRenderer.MeasureWidth(server.Text) + 2, server.Width);
    }

    [Fact]
    public void TheAboutTextShips()
        => Assert.StartsWith("# About Hybrasyl", MainMenuControl.ReadText("about.md"));


    private static void Click(TextButton button) => button.OnClick(new ClickEvent { Button = MouseButton.Left });

    private static GameTime Elapsed(double ms) => new(TimeSpan.Zero, TimeSpan.FromMilliseconds(ms));
}
