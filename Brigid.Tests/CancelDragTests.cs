using Brigid.Controls.Components;
using Brigid.Controls.World.Hud;
using Brigid.Controls.World.Hud.Main;
using Brigid.Definitions;
using Brigid.Rendering;
using Xunit;

namespace Brigid.Tests;

// A compact of the Inventory window ends a drag of an inventory item: the slot of the item can hold another item on the
// server. InputDispatcher.CancelDrag ends the drag with no drop, tells its source, and ends the capture.
[Collection("UITextBoxFocus")]
public class CancelDragTests
{
    //ContainsPoint uses the clip rect from the last Draw; a test sets it from the bounds without a Draw
    private sealed class Panel : UIPanel
    {
        public Action? Clicked;
        public int Clicks;
        public int MouseUps;
        public int DragCancels;
        public int Drops;
        public bool StartsDrag;

        public Panel(int x, int y, int width, int height)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }

        public Panel Laid()
        {
            UpdateClipRect();

            foreach (var child in Children)
                if (child is Panel panel)
                    panel.Laid();

            return this;
        }

        public override void OnClick(ClickEvent e)
        {
            Clicks++;
            e.Handled = true;
            Clicked?.Invoke();
        }

        public override void OnMouseUp(MouseUpEvent e) => MouseUps++;

        public override void OnDragStart(DragStartEvent e)
        {
            if (StartsDrag)
                e.Payload = this;
        }

        public override void OnDragDrop(DragDropEvent e)
        {
            Drops++;
            e.Handled = true;
        }

        public override void OnDragCancel() => DragCancels++;
    }

    private static void Press(InputDispatcher dispatcher, UIPanel root, int x, int y)
        => dispatcher.DispatchMouseButton(root, x, y, 0, KeyModifiers.None, MouseButton.Left, isPress: true);

    private static void Release(InputDispatcher dispatcher, UIPanel root, int x, int y)
        => dispatcher.DispatchMouseButton(root, x, y, 0, KeyModifiers.None, MouseButton.Left, isPress: false);

    [Fact]
    public void ACancelEndsTheDragAndTellsItsSource()
    {
        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        var root = new Panel(0, 0, 640, 480);
        var slot = new Panel(10, 10, 40, 20) { StartsDrag = true };
        root.AddChild(slot);
        root.Laid();

        Press(dispatcher, root, 20, 15);
        Assert.True(dispatcher.TryStartDrag(30, 30));

        dispatcher.CancelDrag();

        Assert.False(dispatcher.IsDragging);
        Assert.Null(dispatcher.ActiveDragPayload);
        Assert.Equal(1, slot.DragCancels);
        Assert.False(dispatcher.HasCapture);
    }

    //the capture ends, so a move before the release does not start the drag again, and the release drops and clicks nothing
    [Fact]
    public void AfterACancelTheReleaseMakesNoDropAndNoClick()
    {
        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        var root = new Panel(0, 0, 640, 480);
        var slot = new Panel(10, 10, 40, 20) { StartsDrag = true };
        var target = new Panel(100, 100, 40, 20);
        root.AddChild(slot);
        root.AddChild(target);
        root.Laid();

        Press(dispatcher, root, 20, 15);
        dispatcher.TryStartDrag(30, 30);
        dispatcher.CancelDrag();

        Assert.False(dispatcher.TryStartDrag(110, 110));
        Release(dispatcher, root, 110, 110);
        Release(dispatcher, root, 20, 15);

        Assert.Equal(0, target.Drops);
        Assert.Equal(0, slot.Clicks);
        Assert.Equal(0, target.Clicks);
    }

    //a right press and release during a left drag took the capture, and the left release then dropped nothing
    [Fact]
    public void AnotherButtonDuringADragDoesNotEndIt()
    {
        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        var root = new Panel(0, 0, 640, 480);
        var slot = new Panel(10, 10, 40, 20) { StartsDrag = true };
        var target = new Panel(100, 100, 40, 20);
        root.AddChild(slot);
        root.AddChild(target);
        root.Laid();

        Press(dispatcher, root, 20, 15);
        Assert.True(dispatcher.TryStartDrag(30, 30));

        dispatcher.DispatchMouseButton(root, 110, 110, 0, KeyModifiers.None, MouseButton.Right, isPress: true);
        dispatcher.DispatchMouseButton(root, 110, 110, 0, KeyModifiers.None, MouseButton.Right, isPress: false);

        Assert.True(dispatcher.IsDragging);
        Assert.Equal(0, target.Clicks);

        Release(dispatcher, root, 110, 110);
        Assert.Equal(1, target.Drops);
        Assert.False(dispatcher.HasCapture);
    }

    //a right press and release while the left button held a button took the capture, so the left release clicked nothing
    [Fact]
    public void AnotherButtonDuringAPressDoesNotTakeItsClick()
    {
        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        var root = new Panel(0, 0, 640, 480);
        var button = new Panel(10, 10, 40, 20);
        var other = new Panel(100, 100, 40, 20);
        root.AddChild(button);
        root.AddChild(other);
        root.Laid();

        Press(dispatcher, root, 20, 15);
        dispatcher.DispatchMouseButton(root, 110, 110, 0, KeyModifiers.None, MouseButton.Right, isPress: true);
        dispatcher.DispatchMouseButton(root, 110, 110, 0, KeyModifiers.None, MouseButton.Right, isPress: false);

        Assert.True(dispatcher.HasCapture);
        Assert.Equal(0, other.Clicks);

        Release(dispatcher, root, 20, 15);
        Assert.Equal(1, button.Clicks);
        Assert.False(dispatcher.HasCapture);
    }

    //where a modal blocks the mouse, the release of another button ended the drag too
    [Fact]
    public void AnotherButtonWhereTheMouseIsBlockedDoesNotEndADrag()
    {
        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        var root = new Panel(0, 0, 640, 480);
        var modal = new Panel(10, 10, 100, 60) { IsModal = true, UsesControlStack = true };
        var slot = new Panel(20, 20, 40, 20) { StartsDrag = true };
        modal.AddChild(slot);
        root.AddChild(modal);
        root.Laid();
        dispatcher.EnforceModals = true;
        dispatcher.PushControl(modal);

        Press(dispatcher, root, 40, 35);
        Assert.True(dispatcher.TryStartDrag(60, 60));

        dispatcher.DispatchMouseButton(root, 300, 300, 0, KeyModifiers.None, MouseButton.Right, isPress: true);
        dispatcher.DispatchMouseButton(root, 300, 300, 0, KeyModifiers.None, MouseButton.Right, isPress: false);

        Assert.True(dispatcher.IsDragging);
        Assert.Equal(0, slot.DragCancels);
    }

    //a world transfer clears the dispatcher: a drag in progress ends with no drop, and its source is told
    [Fact]
    public void AClearEndsADrag()
    {
        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        var root = new Panel(0, 0, 640, 480);
        var slot = new Panel(10, 10, 40, 20) { StartsDrag = true };
        var target = new Panel(100, 100, 40, 20);
        root.AddChild(slot);
        root.AddChild(target);
        root.Laid();

        Press(dispatcher, root, 20, 15);
        Assert.True(dispatcher.TryStartDrag(30, 30));

        dispatcher.Clear();

        Assert.False(dispatcher.IsDragging);
        Assert.False(dispatcher.HasCapture);
        Assert.Equal(1, slot.DragCancels);

        Release(dispatcher, root, 110, 110);
        Assert.Equal(0, target.Drops);
    }

    [Fact]
    public void ACancelWithNoDragChangesNothing()
    {
        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        var root = new Panel(0, 0, 640, 480);
        var button = new Panel(10, 10, 40, 20);
        root.AddChild(button);
        root.Laid();

        Press(dispatcher, root, 20, 15);
        dispatcher.CancelDrag();
        Release(dispatcher, root, 20, 15);

        Assert.Equal(0, button.DragCancels);
        Assert.Equal(1, button.Clicks);
    }

    //'/' hides the HUD during a drag: the release hit the world behind it, and dropped the item on the ground
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AHiddenSourceEndsItsPressOrDrag(bool moved)
    {
        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        var root = new Panel(0, 0, 640, 480);
        var hud = new Panel(0, 0, 200, 200);
        var slot = new Panel(10, 10, 40, 20) { StartsDrag = true };
        hud.AddChild(slot);
        root.AddChild(hud);
        root.Laid();

        Press(dispatcher, root, 20, 15);
        Assert.Equal(moved, dispatcher.TryStartDrag(moved ? 40 : 21, 15));

        hud.Visible = false;
        dispatcher.ReleaseHiddenCapture();

        Assert.False(dispatcher.HasCapture);
        Assert.Equal(moved ? 1 : 0, slot.DragCancels);
        Assert.False(dispatcher.TryStartDrag(110, 110));

        Release(dispatcher, root, 110, 110);
        Assert.Equal(0, root.Drops);
        Assert.Equal(0, root.Clicks);
    }

    //Shift+/ during a drag: Regular and Mini use the same slots, so the slot still showed and the item dropped on the world
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALayoutChangeEndsThePressOrDragOfASlotThatStillShows(bool moved)
    {
        using var dispatcher = new InputDispatcher();
        FontEngine.Initialize(0);
        using var hud = new MainHudControl();
        var root = new Panel(0, 0, 640, 480);
        var slot = new Panel(10, 10, 40, 20) { StartsDrag = true };
        root.AddChild(slot);
        root.Laid();
        hud.SetLayout(HudLayout.Regular);
        Press(dispatcher, root, 20, 15);
        Assert.Equal(moved, dispatcher.TryStartDrag(moved ? 40 : 21, 15));

        hud.SetLayout(HudLayout.Regular);
        Assert.True(dispatcher.HasCapture, "the same layout is no change");
        hud.SetLayout(HudLayout.Mini);

        Assert.False(dispatcher.HasCapture);
        Assert.False(dispatcher.TryStartDrag(110, 110));
        Release(dispatcher, root, 110, 110);
        Assert.Equal(moved ? 1 : 0, slot.DragCancels);
        Assert.Equal(0, root.Drops);
        Assert.Equal(0, root.Clicks);
    }

    //the layout button changes the layout in its click
    [Fact]
    public void AReleaseInAClickGivesNoSecondMouseUp()
    {
        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        var root = new Panel(0, 0, 640, 480);
        var button = new Panel(10, 10, 40, 20);
        button.Clicked = dispatcher.ReleaseCapture;
        root.AddChild(button);
        root.Laid();

        Press(dispatcher, root, 20, 15);
        Release(dispatcher, root, 20, 15);

        Assert.Equal(1, button.Clicks);
        Assert.Equal(1, button.MouseUps);
    }

    //a drag from a popup that still shows goes on when the HUD hides
    [Fact]
    public void ASourceThatShowsKeepsItsDrag()
    {
        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        var root = new Panel(0, 0, 640, 480);
        var slot = new Panel(10, 10, 40, 20) { StartsDrag = true };
        root.AddChild(slot);
        root.Laid();

        Press(dispatcher, root, 20, 15);
        Assert.True(dispatcher.TryStartDrag(40, 15));

        dispatcher.ReleaseHiddenCapture();

        Assert.True(dispatcher.IsDragging);
    }
}
