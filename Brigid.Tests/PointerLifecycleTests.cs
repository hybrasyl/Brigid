using Brigid.Controls.Components;
using Brigid.Definitions;
using Xunit;

namespace Brigid.Tests;

// BRIG-193: the dispatcher keeps the hover and the element under a drag current under a still pointer, and ends a drag
// with a leave to the element under it and an end to its source.
[Collection("UITextBoxFocus")]
public class PointerLifecycleTests
{
    private sealed class Probe : UIPanel
    {
        public readonly List<string> Calls = [];
        public bool StartsDrag;
        public bool TakesDrop;

        public Probe(string name, int x, int y, int width, int height)
        {
            Name = name;
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }

        public DragEndEvent? End;

        public override void OnMouseEnter() => Calls.Add("enter");
        public override void OnMouseLeave() => Calls.Add("leave");
        public override void OnDragLeave() => Calls.Add("dragleave");

        public override void OnDragStart(DragStartEvent e)
        {
            if (StartsDrag)
                e.Payload = this;
        }

        public override void OnDragDrop(DragDropEvent e)
        {
            if (!TakesDrop)
                return;

            Calls.Add("drop");
            e.Handled = true;
        }

        public override void OnDragEnd(DragEndEvent e)
        {
            Calls.Add("end");
            End = new DragEndEvent { Payload = e.Payload, DropTarget = e.DropTarget, Dropped = e.Dropped, Cancelled = e.Cancelled };
        }
    }

    private static (InputDispatcher Dispatcher, Probe Root, Probe A, Probe B) NewTree()
    {
        var dispatcher = new InputDispatcher(registerAsInstance: false);
        var root = new Probe("root", 0, 0, 640, 480) { IsPassThrough = true };
        var a = new Probe("a", 10, 10, 40, 20) { StartsDrag = true };
        var b = new Probe("b", 100, 10, 40, 20) { TakesDrop = true };
        root.AddChild(a);
        root.AddChild(b);
        UiClips.Lay(root);

        return (dispatcher, root, a, b);
    }

    private static void Point(InputDispatcher dispatcher, UIPanel root, int x, int y)
        => dispatcher.TrackPointer(root, x, y, KeyModifiers.None);

    private static void Button(InputDispatcher dispatcher, UIPanel root, int x, int y, bool press)
        => dispatcher.DispatchMouseButton(root, x, y, 0, KeyModifiers.None, MouseButton.Left, press);

    //a window that hides under a still pointer took its tooltip with it only by hand; now the hover follows each frame
    [Fact]
    public void AHideUnderAStillPointerSendsALeave()
    {
        var (dispatcher, root, a, _) = NewTree();
        using var _d = dispatcher;

        Point(dispatcher, root, 20, 15);
        Assert.Same(a, dispatcher.Hovered);

        a.Visible = false;
        Point(dispatcher, root, 20, 15);

        Assert.Equal(["enter", "leave"], a.Calls);
        Assert.Null(dispatcher.Hovered);
    }

    //an element that shows under a still pointer gets the enter at the next frame
    [Fact]
    public void AShowUnderAStillPointerSendsAnEnter()
    {
        var (dispatcher, root, a, _) = NewTree();
        using var _d = dispatcher;
        a.Visible = false;

        Point(dispatcher, root, 20, 15);
        a.Visible = true;
        Point(dispatcher, root, 20, 15);

        Assert.Equal(["enter"], a.Calls);
    }

    //a drag hovers nothing: the source gets its leave when the drag starts, and the hover comes back at the end
    [Fact]
    public void ADragHoversNothingUntilItEnds()
    {
        var (dispatcher, root, a, b) = NewTree();
        using var _d = dispatcher;

        Point(dispatcher, root, 20, 15);
        Button(dispatcher, root, 20, 15, true);
        Point(dispatcher, root, 110, 15);

        Assert.True(dispatcher.IsDragging);
        Assert.Equal(["enter", "leave"], a.Calls);
        Assert.DoesNotContain("enter", b.Calls);
        Assert.Null(dispatcher.Hovered);

        Button(dispatcher, root, 110, 15, false);
        Point(dispatcher, root, 110, 15);

        Assert.Same(b, dispatcher.Hovered);
    }

    //the element under a drag gets a leave when the drag moves off it; the source gets the end with the drop's result
    [Fact]
    public void ADropEndsTheDragWithALeaveAndTheResult()
    {
        var (dispatcher, root, a, b) = NewTree();
        using var _d = dispatcher;

        Button(dispatcher, root, 20, 15, true);
        Point(dispatcher, root, 110, 15);
        Point(dispatcher, root, 300, 300);

        Assert.Contains("dragleave", b.Calls);
        b.Calls.Clear();

        Point(dispatcher, root, 110, 15);
        Button(dispatcher, root, 110, 15, false);

        Assert.Equal(["drop", "dragleave"], b.Calls);
        Assert.Equal("end", a.Calls[^1]);
        Assert.True(a.End!.Dropped);
        Assert.False(a.End.Cancelled);
        Assert.Same(b, a.End.DropTarget);
        Assert.Same(a, a.End.Payload);
        Assert.False(dispatcher.IsDragging);
    }

    //a drop on nothing is not dropped; a cancel ends the drag with the cancel flag and a leave to the element under it
    [Fact]
    public void ADropOnNothingAndACancelEndTheDragUnhandled()
    {
        var (dispatcher, root, a, b) = NewTree();
        using var _d = dispatcher;

        Button(dispatcher, root, 20, 15, true);
        Point(dispatcher, root, 300, 300);
        Button(dispatcher, root, 300, 300, false);

        Assert.False(a.End!.Dropped);
        Assert.False(a.End.Cancelled);
        Assert.Null(a.End.DropTarget);

        Button(dispatcher, root, 20, 15, true);
        Point(dispatcher, root, 110, 15);
        dispatcher.CancelDrag();

        Assert.True(a.End!.Cancelled);
        Assert.Equal("dragleave", b.Calls[^1]);
    }

    //a slot whose child was under the drag still gets its leave: the parents of the element under the drag get one too
    [Fact]
    public void TheParentsOfTheElementUnderADragGetTheLeave()
    {
        var (dispatcher, root, _, b) = NewTree();
        using var _d = dispatcher;
        var child = new Probe("child", 5, 5, 10, 10);
        b.AddChild(child);
        UiClips.Lay(root);

        Button(dispatcher, root, 20, 15, true);
        Point(dispatcher, root, 108, 18);
        Point(dispatcher, root, 300, 300);

        Assert.Equal(["dragleave"], child.Calls);
        Assert.Equal(["dragleave"], b.Calls);
    }
}
