using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Definitions;
using Microsoft.Xna.Framework;
using Xunit;

namespace Brigid.Tests;

// BRIG-155: a list changes its size in place. A new height adds or removes pooled rows, a new width makes the rows again
// at the new content width, and the items, the scroll offset and the selection stay.
public sealed class VirtualizedListViewTests : IDisposable
{
    private const int ROW = 10;

    private readonly List<UIElement> Owned = [];

    public void Dispose()
    {
        foreach (var owned in Owned)
            owned.Dispose();
    }

    private sealed class Row : UIPanel
    {
        public int Shown { get; set; } = -1;
        public bool Disposed { get; private set; }

        public override void Dispose()
        {
            Disposed = true;
            base.Dispose();
        }
    }

    private VirtualizedListView<int, Row> NewList(Rectangle bounds, int count)
    {
        var list = new VirtualizedListView<int, Row>(
            bounds,
            ROW,
            (width, index) => new Row { Name = $"row_{index}", Width = width, Height = ROW, IsHitTestVisible = false },
            (row, slot) => row.Shown = slot.Kind == VirtualRowKind.Item ? slot.Item : -1)
        {
            Selectable = true
        };

        list.SetItems(Enumerable.Range(0, count).ToList());
        Owned.Add(list);

        return list;
    }

    private static List<Row> Rows(VirtualizedListView<int, Row> list) => list.Children.OfType<Row>().ToList();

    private static int Version(VirtualizedListView<int, Row> list, int x, int y) => list.ClickedAt(x, y).BindVersion;

    //a press and a release at two points of the list, with what happens between them
    private static void Click(InputDispatcher dispatcher, UIPanel list, int pressY, int releaseY, Action? between = null)
    {
        VaultWindowTests.SetClipRects(list);
        dispatcher.DispatchMouseButton(list, 5, pressY, 0, KeyModifiers.None, MouseButton.Left, isPress: true);
        between?.Invoke();
        dispatcher.DispatchMouseButton(list, 5, releaseY, 0, KeyModifiers.None, MouseButton.Left, isPress: false);
    }

    private static List<int> Shown(VirtualizedListView<int, Row> list)
    {
        list.BindRowsNow();

        return Rows(list).Select(row => row.Shown).ToList();
    }

    [Fact]
    public void AGreaterHeightAddsRowsBelowTheRowsThatItHas()
    {
        var list = NewList(new Rectangle(0, 0, 100, 3 * ROW), 20);
        var before = Rows(list);

        list.SetBounds(new Rectangle(5, 6, 100, 5 * ROW + 4));

        var rows = Rows(list);
        Assert.Equal(5, list.VisibleRows);
        Assert.Equal(5, rows.Count);
        Assert.Equal(before, rows.Take(3));
        Assert.Equal([0, ROW, 2 * ROW, 3 * ROW, 4 * ROW], rows.Select(row => row.Y));
        Assert.Equal(new Rectangle(5, 6, 100, 5 * ROW + 4), list.Bounds);
        Assert.Equal([0, 1, 2, 3, 4], Shown(list));
    }

    [Fact]
    public void ASmallerHeightRemovesAndDisposesTheLastRows()
    {
        var list = NewList(new Rectangle(0, 0, 100, 5 * ROW), 20);
        var removed = Rows(list)[4];

        list.SetBounds(new Rectangle(0, 0, 100, 2 * ROW));

        Assert.Equal(2, list.VisibleRows);
        Assert.Equal(2, Rows(list).Count);
        Assert.DoesNotContain(removed, list.Children);
        Assert.True(removed.Disposed);
        Assert.Equal([0, 1], Shown(list));
    }

    [Fact]
    public void TheScrollAndTheSelectionStayAtANewHeight()
    {
        var list = NewList(new Rectangle(0, 0, 100, 3 * ROW), 20);
        list.ScrollTo(6);
        list.SetSelectedIndex(7);

        list.SetBounds(new Rectangle(0, 0, 100, 4 * ROW));

        Assert.Equal([6, 7, 8, 9], Shown(list));
        Assert.Equal(7, list.SelectedIndex);
        Assert.Equal(20, list.ItemCount);
    }

    //at the end of the list, a greater height shows more of the items above, as the list cannot scroll past its end
    [Fact]
    public void TheScrollIsClampedWhenTheRowsGrowAtTheEnd()
    {
        var list = NewList(new Rectangle(0, 0, 100, 3 * ROW), 10);
        list.ScrollTo(7);

        list.SetBounds(new Rectangle(0, 0, 100, 5 * ROW));

        Assert.Equal([5, 6, 7, 8, 9], Shown(list));
    }

    [Fact]
    public void ANewWidthMakesTheRowsAgainAtTheNewContentWidth()
    {
        var list = NewList(new Rectangle(0, 0, 100, 3 * ROW), 20);
        var before = Rows(list);

        list.SetBounds(new Rectangle(0, 0, 150, 3 * ROW));

        var rows = Rows(list);
        Assert.Equal(150 - ScrollBarControl.DEFAULT_WIDTH, list.ContentWidth);
        Assert.Equal(3, rows.Count);
        Assert.All(rows, row => Assert.Equal(list.ContentWidth, row.Width));
        Assert.DoesNotContain(rows, before.Contains);
    }

    [Fact]
    public void TheBarMovesToTheNewRightEdgeAndHeight()
    {
        var list = NewList(new Rectangle(0, 0, 100, 3 * ROW), 20);

        list.SetBounds(new Rectangle(0, 0, 150, 6 * ROW));

        var bar = list.FindChild<ScrollBarControl>("scrollbar")!;
        Assert.Equal(150 - ScrollBarControl.DEFAULT_WIDTH, bar.X);
        Assert.Equal(6 * ROW, bar.Height);
    }

    [Fact]
    public void TheSameBoundsKeepTheRows()
    {
        var list = NewList(new Rectangle(0, 0, 100, 3 * ROW), 20);
        var before = Rows(list);

        list.SetBounds(new Rectangle(0, 0, 100, 3 * ROW));

        Assert.Equal(before, Rows(list));
    }

    //a click hits the rows that the list has at its new height
    [Fact]
    public void AClickHitsARowThatTheNewHeightAdded()
    {
        var list = NewList(new Rectangle(0, 0, 100, 2 * ROW), 20);
        list.SetBounds(new Rectangle(0, 0, 100, 4 * ROW));

        list.OnClick(new ClickEvent { Button = MouseButton.Left, ScreenX = 5, ScreenY = 3 * ROW + 2 });

        Assert.Equal(3, list.SelectedIndex);
    }

    // BRIG-218: a row that shows another entry is marked rebound, so two clicks across a scroll are no double click; a bind
    // of the same entries marks nothing
    [Fact]
    public void ARowThatShowsAnotherEntryIsMarkedRebound()
    {
        var list = NewList(new Rectangle(0, 0, 100, 3 * ROW), 20);
        list.BindRowsNow();
        var version = Version(list, 5, 5);

        list.BindRowsNow();
        Assert.Equal(version, Version(list, 5, 5));

        list.ScrollTo(1);
        list.BindRowsNow();
        Assert.True(Version(list, 5, 5) > version);
    }

    //a new item at the same index is another entry; the same items again are not, and the other rows keep their clicks
    [Fact]
    public void ANewItemAtTheSameIndexMarksItsRowOnly()
    {
        var list = NewList(new Rectangle(0, 0, 100, 3 * ROW), 3);
        list.BindRowsNow();
        var version = Version(list, 5, 5);
        var second = Version(list, 5, ROW + 5);

        list.SetItems([0, 1, 2], resetScroll: false);
        list.BindRowsNow();
        Assert.Equal(version, Version(list, 5, 5));

        list.SetItems([99, 1, 2], resetScroll: false);
        list.BindRowsNow();
        Assert.True(Version(list, 5, 5) > version);
        Assert.Equal(second, Version(list, 5, ROW + 5));
    }

    //another row changes while the button is down: the click on this row counts. A change of this row takes the click
    [Theory]
    [InlineData(2, 0)]
    [InlineData(0, -1)]
    public void OnlyAChangeOfThePressedRowTakesItsClick(int changed, int selected)
    {
        var list = NewList(new Rectangle(0, 0, 100, 3 * ROW), 3);
        list.BindRowsNow();
        int[] items = [0, 1, 2];
        items[changed] = 99;

        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        Click(dispatcher, list, 5, 5, () => list.SetItems(items, resetScroll: false));

        Assert.Equal(selected, list.SelectedIndex);
    }

    //a reset is new content: the press was on the last content, also when the row has an equal item
    [Fact]
    public void NewContentDuringAClickPicksNothing()
    {
        var list = NewList(new Rectangle(0, 0, 100, 3 * ROW), 3);
        list.BindRowsNow();
        using var dispatcher = new InputDispatcher(registerAsInstance: false);

        Click(dispatcher, list, 5, 5, () => list.SetItems([0, 1, 2]));

        Assert.Equal(-1, list.SelectedIndex);

        Click(dispatcher, list, 5, 5);
        Assert.Equal(0, list.SelectedIndex);
    }

    [Fact]
    public void AReleaseOnAnotherRowPicksNothing()
    {
        var list = NewList(new Rectangle(0, 0, 100, 3 * ROW), 3);
        list.BindRowsNow();
        using var dispatcher = new InputDispatcher(registerAsInstance: false);

        Click(dispatcher, list, ROW - 1, ROW);

        Assert.Equal(-1, list.SelectedIndex);

        Click(dispatcher, list, 5, 5);
        Assert.Equal(0, list.SelectedIndex);
    }

    //two quick clicks on two rows opened the second row
    [Fact]
    public void TwoClicksOnTwoRowsAreNoDoubleClick()
    {
        var list = NewList(new Rectangle(0, 0, 100, 3 * ROW), 3);
        list.BindRowsNow();
        var opened = new List<int>();
        list.ItemActivated += opened.Add;
        using var dispatcher = new InputDispatcher(registerAsInstance: false);

        Click(dispatcher, list, 5, 5);
        Click(dispatcher, list, ROW + 5, ROW + 5);
        Assert.Empty(opened);
        Assert.Equal(1, list.SelectedIndex);

        Click(dispatcher, list, ROW + 5, ROW + 5);
        Assert.Equal([1], opened);
    }

    //a wheel turn and a press before the next draw: the screen still shows the old entry at the press, and the row has the
    //new one at the release, so the click is on neither (Reset in Keybinds reset the wrong command)
    [Fact]
    public void ADrawBetweenThePressAndTheReleaseMarksTheRow()
    {
        var list = NewList(new Rectangle(0, 0, 100, 3 * ROW), 20);
        list.BindRowsNow();

        list.ScrollTo(1);
        var pressed = Version(list, 5, 5);
        list.BindRowsNow();

        Assert.NotEqual(pressed, Version(list, 5, 5));
    }
}
