using Brigid.Controls.Components;
using Brigid.Definitions;
using Xunit;

namespace Brigid.Tests;

// BRIG-193: a popup that sets DismissesOnPressOutside closes on a press outside it, in the dispatcher. A left press closes
// the top such popup and goes no further; a right press closes each one and goes on, so it still walks to the tile, as on
// retail (BRIG-141). Only that press is skipped: the other events of the frame still dispatch.
[Collection("UITextBoxFocus")]
public sealed class PressOutsideTests
{
    private sealed class Pane : UIPanel
    {
        public readonly List<MouseButton> Presses = [];

        public Pane(int x, int y, int width, int height)
        {
            (X, Y, Width, Height) = (x, y, width, height);
        }

        public override void OnMouseDown(MouseDownEvent e)
        {
            Presses.Add(e.Button);
            e.Handled = true;
        }
    }

    private static BufferedInputEvent Press(MouseButton button, int x, int y) => BufferedInputEvent.ForMouseButton(button, true, x, y, KeyModifiers.None);

    private static BufferedInputEvent Release(MouseButton button, int x, int y) => BufferedInputEvent.ForMouseButton(button, false, x, y, KeyModifiers.None);

    //the root takes the presses that reach the world; the two popups are on the stack, the menu over the details popup
    private static (InputDispatcher Dispatcher, Pane Root, Pane Details, Pane Menu) NewScreen()
    {
        var dispatcher = new InputDispatcher(registerAsInstance: false);
        var root = new Pane(0, 0, 640, 480);
        var details = new Pane(300, 100, 100, 100) { DismissesOnPressOutside = true };
        var menu = new Pane(50, 50, 80, 60) { DismissesOnPressOutside = true };
        root.AddChild(details);
        root.AddChild(menu);
        UiClips.Lay(root);
        dispatcher.PushControl(details);
        dispatcher.PushControl(menu);

        return (dispatcher, root, details, menu);
    }

    [Fact]
    public void ALeftPressOutsideClosesTheTopPopupAndGoesNoFurther()
    {
        var (dispatcher, root, details, menu) = NewScreen();
        using var _d = dispatcher;

        dispatcher.DispatchEvents(root, [Press(MouseButton.Left, 10, 400), Release(MouseButton.Left, 10, 400)], 0);

        Assert.False(menu.Visible);
        Assert.True(details.Visible);
        Assert.Empty(root.Presses);

        //the next left press outside closes the next popup
        dispatcher.DispatchEvents(root, [Press(MouseButton.Left, 10, 400)], 1000);

        Assert.False(details.Visible);
        Assert.Empty(root.Presses);
    }

    [Fact]
    public void ARightPressOutsideClosesEachPopupAndGoesOn()
    {
        var (dispatcher, root, details, menu) = NewScreen();
        using var _d = dispatcher;

        dispatcher.DispatchEvents(root, [Press(MouseButton.Right, 10, 400)], 0);

        Assert.False(menu.Visible);
        Assert.False(details.Visible);
        Assert.Equal([MouseButton.Right], root.Presses);
    }

    //a press in the frame after a closing left press still dispatches, and a key in that frame is not lost
    [Fact]
    public void OnlyTheClosingPressIsSkipped()
    {
        var (dispatcher, root, _, _) = NewScreen();
        using var _d = dispatcher;
        BufferedInputEvent[] events = [Press(MouseButton.Left, 10, 400), Release(MouseButton.Left, 10, 400), Press(MouseButton.Right, 10, 400)];

        dispatcher.DispatchEvents(root, events, 0);

        Assert.Equal([MouseButton.Right], root.Presses);
    }

    //a press in a popup closes nothing under it, and reaches the popup
    [Fact]
    public void APressInAPopupClosesNoPopupUnderIt()
    {
        var (dispatcher, root, details, menu) = NewScreen();
        using var _d = dispatcher;

        dispatcher.DispatchEvents(root, [Press(MouseButton.Left, 60, 60)], 0);

        Assert.True(menu.Visible);
        Assert.True(details.Visible);
        Assert.Equal([MouseButton.Left], menu.Presses);
    }

    //a popup with no flag stays, and a hidden popup is not closed again
    [Fact]
    public void APopupWithNoFlagStays()
    {
        var (dispatcher, root, details, menu) = NewScreen();
        using var _d = dispatcher;
        menu.DismissesOnPressOutside = false;

        dispatcher.DispatchEvents(root, [Press(MouseButton.Left, 10, 400)], 0);

        Assert.True(menu.Visible);
        Assert.False(details.Visible);
    }

    //a press in another stack panel (the exchange, a window) still closes the popups, as the world screen's list did
    [Fact]
    public void APressInAnotherPanelStillClosesThePopups()
    {
        var (dispatcher, root, details, menu) = NewScreen();
        using var _d = dispatcher;
        var exchange = new Pane(450, 300, 100, 100);
        root.AddChild(exchange);
        UiClips.Lay(root);
        dispatcher.PushControl(exchange);

        dispatcher.DispatchEvents(root, [Press(MouseButton.Left, 460, 310)], 0);

        Assert.False(menu.Visible);
        Assert.True(details.Visible);
        Assert.Empty(exchange.Presses);
    }
}
