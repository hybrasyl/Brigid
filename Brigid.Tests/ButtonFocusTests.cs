#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.LobbyLogin;
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework.Input;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>The keyboard focus of a group of buttons, and the keys of the main menu (BRIG-223).</summary>
[Collection("FontEngine")]
public class ButtonFocusTests
{
    public ButtonFocusTests() => FontEngine.Initialize(0);

    private static TextButton[] Three() => [new("A", 40, ButtonTier.Normal), new("B", 40, ButtonTier.Normal), new("C", 40, ButtonTier.Normal)];

    private static KeyDownEvent Key(Keys key, KeyModifiers modifiers = KeyModifiers.None, bool repeat = false)
        => new() { Key = key, Modifiers = modifiers, IsRepeat = repeat };

    [Fact]
    public void TheMoveKeysGoThroughTheButtonsAndWrap()
    {
        var buttons = Three();
        var focus = new ButtonFocus(buttons);
        Assert.Null(focus.Focused);

        Assert.Same(buttons[0], After(Keys.Down));
        Assert.Same(buttons[1], After(Keys.Right));
        Assert.Same(buttons[2], After(Keys.Tab));
        Assert.Same(buttons[0], After(Keys.Down));
        Assert.Same(buttons[2], After(Keys.Up));
        Assert.Same(buttons[1], After(Keys.Left));
        Assert.Same(buttons[0], After(Keys.Tab, KeyModifiers.Shift));
        Assert.Equal([true, false, false], buttons.Select(button => button.HasKeyFocus));

        ButtonBase? After(Keys key, KeyModifiers modifiers = KeyModifiers.None)
        {
            Assert.True(focus.TakeMoveKey(Key(key, modifiers)));

            return focus.Focused;
        }
    }

    [Fact]
    public void TheFirstKeyBackTakesTheLastButton()
    {
        var buttons = Three();
        var focus = new ButtonFocus(buttons);

        focus.TakeMoveKey(Key(Keys.Up));

        Assert.Same(buttons[2], focus.Focused);
    }

    [Fact]
    public void ADisabledOrHiddenButtonIsPassed()
    {
        var buttons = Three();
        var focus = new ButtonFocus(buttons);
        buttons[0].SetEnabled(false);
        buttons[1].Visible = false;

        focus.TakeMoveKey(Key(Keys.Down));
        Assert.Same(buttons[2], focus.Focused);

        //with no button to take, the key does nothing
        buttons[2].SetEnabled(false);
        focus.TakeMoveKey(Key(Keys.Down));
        Assert.Null(focus.Focused);
        Assert.False(focus.Press());
    }

    [Theory]
    [InlineData(KeyModifiers.Alt)]
    [InlineData(KeyModifiers.Ctrl)]
    [InlineData(KeyModifiers.Meta)]
    public void AKeyWithAModifierIsNotAMove(KeyModifiers modifiers)
        => Assert.False(new ButtonFocus(Three()).TakeMoveKey(Key(Keys.Tab, modifiers)));

    //the mouse hides the focus, and the next key goes on from the button that it clicked
    [Fact]
    public void AMouseClickHidesTheFocusAndMovesItsPlace()
    {
        var buttons = Three();
        var focus = new ButtonFocus(buttons);
        focus.TakeMoveKey(Key(Keys.Down));

        buttons[1].OnClick(new ClickEvent { Button = MouseButton.Left });
        Assert.Null(focus.Focused);
        Assert.DoesNotContain(buttons, button => button.HasKeyFocus);

        focus.TakeMoveKey(Key(Keys.Down));
        Assert.Same(buttons[2], focus.Focused);
    }

    [Fact]
    public void APressKeepsTheFocus()
    {
        var buttons = Three();
        var focus = new ButtonFocus(buttons);
        var clicks = 0;
        buttons[0].Clicked += () => clicks++;
        focus.TakeMoveKey(Key(Keys.Down));

        Assert.True(focus.Press());

        Assert.Equal(1, clicks);
        Assert.Same(buttons[0], focus.Focused);
    }

    [Fact]
    public void TheMenuGoesThroughTheColumnAndThenTheIcons()
    {
        var menu = new MainMenuControl();
        menu.EnableButtons();

        ButtonBase[] order =
        [
            menu.CreateButton, menu.ContinueButton, menu.PasswordButton, menu.StoryButton, menu.ExitButton,
            menu.ServersButton, menu.ConfigButton, menu.HomepageButton, menu.AboutButton
        ];

        foreach (var button in order)
        {
            Assert.True(menu.TakeKey(Key(Keys.Down)));
            Assert.True(button.HasKeyFocus, button.Name);
        }
    }

    [Theory]
    [InlineData(Keys.Enter)]
    [InlineData(Keys.Space)]
    public void EnterAndSpacePressTheFocusedMenuButtonOnce(Keys key)
    {
        var menu = new MainMenuControl();
        menu.EnableButtons();
        var clicks = 0;
        menu.CreateButton.Clicked += () => clicks++;

        //with no focus the menu leaves the key to the screen, which repeats the last button
        Assert.False(menu.TakeKey(Key(key)));

        menu.TakeKey(Key(Keys.Down));
        Assert.True(menu.TakeKey(Key(key)));
        Assert.True(menu.TakeKey(Key(key, repeat: true)));

        Assert.Equal(1, clicks);
        Assert.False(menu.TakeKey(Key(key, KeyModifiers.Alt)));
    }

    //the screen repeats the last clicked button for an Enter that the menu leaves, which is another button
    [Fact]
    public void EnterOnAFocusedButtonThatIsDisabledNowDoesNothing()
    {
        var menu = new MainMenuControl();
        menu.EnableButtons();
        var clicks = 0;
        menu.CreateButton.Clicked += () => clicks++;
        menu.TakeKey(Key(Keys.Down));

        menu.SetButtonsEnabled(false);

        Assert.True(menu.TakeKey(Key(Keys.Enter)));
        Assert.Equal(0, clicks);
    }

    [Fact]
    public void ACoveredMenuTakesNoKey()
    {
        var menu = new MainMenuControl();
        menu.TakeKey(Key(Keys.Down));

        menu.SetCovered(true);

        Assert.False(menu.TakeKey(Key(Keys.Down)));
        Assert.False(menu.TakeKey(Key(Keys.Enter)));
    }

    //the pointer leaves the icon or another button: the focus still shows, and an icon has no other name
    [Fact]
    public void TheTooltipOfTheFocusedIconStaysWhenThePointerLeaves()
    {
        var menu = new MainMenuControl();
        menu.TakeKey(Key(Keys.Up));

        menu.AboutButton.OnMouseEnter();
        menu.AboutButton.OnMouseLeave();
        Assert.Equal(["About"], menu.TooltipLinesShown.Select(line => line.Text));

        menu.ServersButton.OnMouseEnter();
        Assert.Equal(["Servers"], menu.TooltipLinesShown.Select(line => line.Text));
        menu.ServersButton.OnMouseLeave();
        Assert.Equal(["About"], menu.TooltipLinesShown.Select(line => line.Text));

        //a cover takes the tooltip away, and the leave of the hidden button does not bring it back
        menu.ServersButton.OnMouseEnter();
        menu.SetCovered(true);
        menu.ServersButton.OnMouseLeave();
        Assert.Empty(menu.TooltipLinesShown);
    }

    //a player with only a keyboard could not come back after a Cancel of the login notice
    [Fact]
    public void TheKeysReachTheActionsOfTheAlert()
    {
        var menu = new MainMenuControl();
        var reconnects = 0;
        menu.Alerts.Add(MenuAlerts.Offline(() => reconnects++));

        menu.TakeKey(Key(Keys.Up));
        menu.TakeKey(Key(Keys.Enter));
        Assert.Equal(1, reconnects);
        Assert.Empty(menu.Alerts.Alerts);

        //the action went away with its alert
        Assert.False(menu.TakeKey(Key(Keys.Enter)));
        menu.TakeKey(Key(Keys.Up));
        Assert.True(menu.AboutButton.HasKeyFocus);

        //the alerts hide under the Config panel
        menu.Alerts.Add(MenuAlerts.Offline(() => reconnects++));
        menu.Config.Open();
        menu.TakeKey(Key(Keys.Down));
        Assert.True(menu.CreateButton.HasKeyFocus || menu.StoryButton.HasKeyFocus);
        Assert.Equal(1, reconnects);
    }

    //the action runs before the focus hears of the click, and its button is gone then
    [Fact]
    public void AMouseClickOnTheActionOfTheAlertRunsIt()
    {
        var menu = new MainMenuControl();
        var reconnects = 0;
        menu.Alerts.Add(MenuAlerts.Offline(() => reconnects++));

        menu.Alerts.ActionButtons[0].OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.Equal(1, reconnects);
        menu.TakeKey(Key(Keys.Up));
        Assert.True(menu.AboutButton.HasKeyFocus);
    }

    //the next arrow comes before the actions of the alert that shows
    [Fact]
    public void WithTwoAlerts_TheKeysAlsoReachTheNextArrow()
    {
        var menu = new MainMenuControl();
        menu.Alerts.Add(MenuAlerts.Offline(static () => { }));
        menu.Alerts.Add(new MenuAlert("other", "Other", "text", []));
        var selected = menu.Alerts.SelectedIndex;

        menu.TakeKey(Key(Keys.Up));
        menu.TakeKey(Key(Keys.Up));
        menu.TakeKey(Key(Keys.Enter));
        Assert.NotEqual(selected, menu.Alerts.SelectedIndex);

        menu.TakeKey(Key(Keys.Enter));
        Assert.Equal(selected, menu.Alerts.SelectedIndex);
    }

    //an icon has no text, so its tooltip names it; the press hides the tooltip
    [Fact]
    public void AFocusedIconShowsItsTooltip()
    {
        var menu = new MainMenuControl();
        menu.TakeKey(Key(Keys.Up));
        Assert.Equal(["About"], menu.TooltipLinesShown.Select(line => line.Text));

        menu.TakeKey(Key(Keys.Up));
        Assert.Equal(["Homepage"], menu.TooltipLinesShown.Select(line => line.Text));

        menu.TakeKey(Key(Keys.Up));
        menu.TakeKey(Key(Keys.Enter));
        Assert.True(menu.Config.Visible);
        Assert.Empty(menu.TooltipLinesShown);
    }
}
