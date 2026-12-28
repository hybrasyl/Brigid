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

    //a press in the Config panel or on an alert hides the focus, so Enter does not press Exit; a release does not
    [Fact]
    public void AMousePressAnywhereHidesTheFocus()
    {
        var menu = new MainMenuControl();
        menu.EnableButtons();
        menu.TakeKey(Key(Keys.Down));

        menu.HideFocusOnMousePress([Mouse(isPress: false)]);
        Assert.True(menu.CreateButton.HasKeyFocus);

        menu.HideFocusOnMousePress([Mouse(isPress: true)]);
        Assert.False(menu.CreateButton.HasKeyFocus);
        Assert.False(menu.TakeKey(Key(Keys.Enter)));

        static BufferedInputEvent Mouse(bool isPress)
            => new(BufferedInputKind.MouseButton, Keys.None, '\0', MouseButton.Left, isPress, 0, 0, 0, KeyModifiers.None);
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
