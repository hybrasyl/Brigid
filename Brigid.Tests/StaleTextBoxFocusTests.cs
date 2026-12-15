using Brigid.Controls.Components;
using Brigid.Definitions;
using Xunit;

namespace Brigid.Tests;

// While a textbox holds the dispatcher's explicit focus, clicks outside its panel are consumed. Hiding the login or
// create panel unfocused its textboxes but left the explicit focus on one of them, and ContainsPoint ignores
// visibility, so the hidden panel's area kept the lobby's other buttons from taking a click until a key was pressed.
[Collection("UITextBoxFocus")]
public class StaleTextBoxFocusTests
{
    private static (InputDispatcher Dispatcher, UIPanel Panel, UITextBox Box) FocusedLoginBox()
    {
        //not registered as InputDispatcher.Instance, so the game's static dispatcher stays as other tests expect it
        var dispatcher = new InputDispatcher(registerAsInstance: false);
        var panel = new UIPanel { X = 100, Y = 100, Width = 200, Height = 100 };
        var box = new UITextBox { X = 10, Y = 10, Width = 100, Height = 14 };
        panel.AddChild(box);
        box.IsFocused = true;

        return (dispatcher, panel, box);
    }

    [Fact]
    public void IsMouseBlocked_BlocksAClickOutsideTheFocusedPanel()
    {
        var (dispatcher, _, box) = FocusedLoginBox();
        using var _ = dispatcher;

        //ContainsPoint uses the clip rect from the last Draw; with no Draw in a test, every point is outside the panel
        Assert.Same(box, dispatcher.ExplicitFocus);
        Assert.True(dispatcher.IsMouseBlocked(10, 10));
    }

    //BRIG-155: a field of a new HUD window ends its typing on a press outside it, so it blocks no mouse outside it: the
    //tool buttons over a reply form keep their hover and their tooltips while the player types
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void IsMouseBlocked_ANewHudFieldBlocksNoMouse(bool endsTypingOnPressOutside, bool blocked)
    {
        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        var pane = new InputSlotPane { X = 100, Y = 100, Width = 200, Height = 100, EndsTypingOnPressOutside = endsTypingOnPressOutside };
        var box = new UITextBox { X = 10, Y = 10, Width = 100, Height = 14 };
        pane.AddChild(box);
        box.IsFocused = true;

        Assert.Same(box, dispatcher.ExplicitFocus);
        Assert.Equal(blocked, dispatcher.IsMouseBlocked(10, 10));
    }

    [Fact]
    public void IsFocused_LosingFocusReleasesTheExplicitFocus()
    {
        var (dispatcher, _, box) = FocusedLoginBox();
        using var _ = dispatcher;

        box.IsFocused = false;

        Assert.Null(dispatcher.ExplicitFocus);
        Assert.False(dispatcher.IsMouseBlocked(10, 10));
    }

    [Fact]
    public void ReleaseHiddenExplicitFocus_ClearsAnExplicitFocusThatIsHidden()
    {
        var (dispatcher, panel, box) = FocusedLoginBox();
        using var _ = dispatcher;

        //a popup can restore a stashed focus without the box gaining focus again
        dispatcher.SetExplicitFocus(box);
        panel.Visible = false;

        Assert.False(dispatcher.IsMouseBlocked(10, 10));

        dispatcher.ReleaseHiddenExplicitFocus();

        Assert.Null(dispatcher.ExplicitFocus);
    }

    //a box that kept IsFocused after a popup took the explicit focus: a click links it to the dispatcher again, and does
    //not raise OnFocused, because the box was focused all the time (BRIG-175)
    [Fact]
    public void OnMouseDown_AStaleFocusedBoxTakesTheExplicitFocusAgain()
    {
        var (dispatcher, _, box) = FocusedLoginBox();
        using var _ = dispatcher;
        var focusedEvents = 0;
        box.OnFocused += _ => focusedEvents++;

        dispatcher.ClearExplicitFocus();

        box.OnMouseDown(new MouseDownEvent { Button = MouseButton.Left, ScreenX = box.ScreenX + 1, ScreenY = box.ScreenY + 1 });

        Assert.Same(box, dispatcher.ExplicitFocus);
        Assert.Equal(0, focusedEvents);
    }

    [Fact]
    public void OnMouseDown_AnUnfocusedBoxRaisesOnFocusedOnce()
    {
        var (dispatcher, _, box) = FocusedLoginBox();
        using var _ = dispatcher;
        box.IsFocused = false;
        var focusedEvents = 0;
        box.OnFocused += _ => focusedEvents++;

        box.OnMouseDown(new MouseDownEvent { Button = MouseButton.Left, ScreenX = box.ScreenX + 1, ScreenY = box.ScreenY + 1 });

        Assert.True(box.IsFocused);
        Assert.Same(box, dispatcher.ExplicitFocus);
        Assert.Equal(1, focusedEvents);
    }
}
