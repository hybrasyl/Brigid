using Brigid.Controls.Components;
using Brigid.Definitions;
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
        public int Clicks;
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
        }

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
}
