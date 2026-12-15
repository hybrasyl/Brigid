using Brigid.Controls.Components;
using Brigid.Controls.Scrolling;
using Brigid.Definitions;
using Microsoft.Xna.Framework;
using Xunit;

namespace Brigid.Tests;

// BRIG-151: a double click is two clicks of the same button on the same element. A right click and then a left click
// gave a left double click before, so a right click on a slot of the Equipment window and a quick left click took the
// item off.
[Collection("UITextBoxFocus")]
public class DoubleClickTests : IDisposable
{
    private readonly List<InputDispatcher> Dispatchers = [];

    public void Dispose()
    {
        foreach (var dispatcher in Dispatchers)
            dispatcher.Dispose();
    }

    private sealed class Panel : UIPanel
    {
        public readonly List<MouseButton> DoubleClicks = [];

        public Panel()
        {
            Width = 50;
            Height = 50;
        }

        public Panel Laid()
        {
            UpdateClipRect();

            return this;
        }

        public override void OnClick(ClickEvent e) => e.Handled = true;

        public override void OnDoubleClick(DoubleClickEvent e)
        {
            DoubleClicks.Add(e.Button);
            e.Handled = true;
        }
    }

    private static void Click(InputDispatcher dispatcher, UIPanel root, MouseButton button, float ms)
    {
        dispatcher.DispatchMouseButton(root, 10, 10, ms, KeyModifiers.None, button, isPress: true);
        dispatcher.DispatchMouseButton(root, 10, 10, ms, KeyModifiers.None, button, isPress: false);
    }

    // BRIG-218: two clicks on a row of a list, and the row binds to another entry between them (a wheel turn, an arrow
    // key or a refresh). The double click picked that entry (the Servers window connected to the second server).
    [Fact]
    public void ARebindBetweenTheClicksEndsTheDoubleClick()
    {
        var (dispatcher, root) = NewRoot();

        Click(dispatcher, root, MouseButton.Left, 0);
        root.MarkRebound();
        Click(dispatcher, root, MouseButton.Left, 100);

        Assert.Empty(root.DoubleClicks);
    }

    //the click lands on a child of the row, and the row binds
    [Fact]
    public void ARebindOfTheParentEndsTheDoubleClickOnAChild()
    {
        var (dispatcher, root) = NewRoot();
        var child = new Panel();
        root.AddChild(child);
        child.Laid();

        Click(dispatcher, root, MouseButton.Left, 0);
        Assert.Empty(child.DoubleClicks);
        root.MarkRebound();
        Click(dispatcher, root, MouseButton.Left, 100);

        Assert.Empty(child.DoubleClicks);
        Assert.Empty(root.DoubleClicks);
    }

    //two clicks on a list with a scroll between them: the second click is on another entry. The rows of a selectable list
    //pass clicks through (a panel row takes each click), so the list itself is the captured element, and a rebind of a
    //row only did not end the pair
    [Fact]
    public void AScrollBetweenTwoClicksOnAListIsNoDoubleClick()
    {
        var dispatcher = new InputDispatcher(registerAsInstance: false);
        Dispatchers.Add(dispatcher);
        using var list = new VirtualizedListView<int, UIPanel>(
            new Rectangle(0, 0, 100, 30),
            10,
            (width, _) => new UIPanel { Width = width, Height = 10, IsPassThrough = true },
            (_, _) => { })
        {
            Selectable = true
        };
        list.SetItems(Enumerable.Range(0, 20).ToList());
        list.BindRowsNow();
        UiClips.Lay(list);
        var activated = new List<int>();
        list.ItemActivated += index => activated.Add(index);

        void ClickList(float ms)
        {
            dispatcher.DispatchMouseButton(list, 5, 5, ms, KeyModifiers.None, MouseButton.Left, isPress: true);
            dispatcher.DispatchMouseButton(list, 5, 5, ms, KeyModifiers.None, MouseButton.Left, isPress: false);
        }

        //no draw between the scroll and the click: a wheel turn and a click can come in one frame. The draw after that frame
        //binds the rows that the scroll marked, and must not mark the list again, or the next click does not pair
        ClickList(0);
        list.ScrollTo(1);
        ClickList(100);
        Assert.Empty(activated);

        list.BindRowsNow();
        ClickList(200);
        Assert.Equal([1], activated);
    }

    //new items in the frame of the second click: the rows bind at the draw, after the click, and the pair opened the new
    //entry. A refresh with the same entries keeps the pair
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void NewItemsBetweenTwoClicksOnAListEndThePair(bool newItems, bool pairs)
    {
        var dispatcher = new InputDispatcher(registerAsInstance: false);
        Dispatchers.Add(dispatcher);
        using var list = new VirtualizedListView<int, UIPanel>(
            new Rectangle(0, 0, 100, 30),
            10,
            (width, _) => new UIPanel { Width = width, Height = 10, IsPassThrough = true },
            (_, _) => { })
        {
            Selectable = true
        };
        list.SetItems(Enumerable.Range(0, 20).ToList());
        list.BindRowsNow();
        UiClips.Lay(list);
        var activated = new List<int>();
        list.ItemActivated += index => activated.Add(index);

        void ClickList(float ms)
        {
            dispatcher.DispatchMouseButton(list, 5, 5, ms, KeyModifiers.None, MouseButton.Left, isPress: true);
            dispatcher.DispatchMouseButton(list, 5, 5, ms, KeyModifiers.None, MouseButton.Left, isPress: false);
        }

        ClickList(0);
        list.SetItems(newItems ? Enumerable.Range(100, 20).ToList() : Enumerable.Range(0, 20).ToList(), resetScroll: false);
        ClickList(100);

        Assert.Equal(pairs, activated.Count == 1);
    }

    private (InputDispatcher Dispatcher, Panel Root) NewRoot()
    {
        var dispatcher = new InputDispatcher(registerAsInstance: false);
        Dispatchers.Add(dispatcher);

        return (dispatcher, new Panel().Laid());
    }

    [Fact]
    public void TwoLeftClicksAreADoubleClick()
    {
        var (dispatcher, root) = NewRoot();

        Click(dispatcher, root, MouseButton.Left, 0);
        Click(dispatcher, root, MouseButton.Left, 100);

        Assert.Equal([MouseButton.Left], root.DoubleClicks);
    }

    [Theory]
    [InlineData(MouseButton.Right, MouseButton.Left)]
    [InlineData(MouseButton.Left, MouseButton.Right)]
    public void TwoClicksOfDifferentButtonsAreNoDoubleClick(MouseButton first, MouseButton second)
    {
        var (dispatcher, root) = NewRoot();

        Click(dispatcher, root, first, 0);
        Click(dispatcher, root, second, 100);

        Assert.Empty(root.DoubleClicks);
    }

    //the second click starts a new pair with its own button
    [Fact]
    public void ARightClickThenTwoLeftClicksIsOneLeftDoubleClick()
    {
        var (dispatcher, root) = NewRoot();

        Click(dispatcher, root, MouseButton.Right, 0);
        Click(dispatcher, root, MouseButton.Left, 100);
        Click(dispatcher, root, MouseButton.Left, 200);

        Assert.Equal([MouseButton.Left], root.DoubleClicks);
    }

    //a wheel turn between the clicks can move other content under the pointer (a list row shows another entry)
    [Fact]
    public void AWheelTurnBetweenTheClicksEndsTheDoubleClick()
    {
        var (dispatcher, root) = NewRoot();

        Click(dispatcher, root, MouseButton.Left, 0);
        dispatcher.DispatchEvents(root, [BufferedInputEvent.ForMouseWheel(-1, 10, 10, KeyModifiers.None)], 50);
        Click(dispatcher, root, MouseButton.Left, 100);

        Assert.Empty(root.DoubleClicks);
    }

    //a control whose content changed under the pointer forgets the last click on it
    [Fact]
    public void AForgottenClickIsNoFirstClick()
    {
        var (dispatcher, root) = NewRoot();

        Click(dispatcher, root, MouseButton.Left, 0);
        dispatcher.ForgetClick(root);
        Click(dispatcher, root, MouseButton.Left, 100);
        Click(dispatcher, root, MouseButton.Left, 200);

        Assert.Equal([MouseButton.Left], root.DoubleClicks);
    }
}
