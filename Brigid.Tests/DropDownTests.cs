#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Definitions;
using Microsoft.Xna.Framework;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     The drop-down primitive (BRIG-116): a click on the box opens the list, a click on an entry selects it and closes the
///     list, the open list draws above its siblings, and the list closes when the mouse leaves.
/// </summary>
public class DropDownTests
{
    //the rows of a long list ended 3 px past the left edge of the scroll bar, and the highlighted row was drawn over it
    [Theory]
    [InlineData(4)]
    [InlineData(10)]
    public void TheRowsOfAListThatScrollsEndBeforeItsScrollBar(int inset)
    {
        var list = new Rectangle(100, 50, 120, 96);
        var track = DropDown.ScrollTrack(list, inset);

        Assert.True(list.X + DropDown.RowWidth(list, track, scrolls: true) < track.X);
        Assert.Equal(list.Width, DropDown.RowWidth(list, track, scrolls: false));
    }

    private const int ROW_H = 18;

    [Fact]
    public void TheFirstEntryIsSelected()
    {
        var dropDown = new DropDown(["Human", "Elf"], 100, ROW_H);

        Assert.Equal(0, dropDown.SelectedIndex);
        Assert.Equal("Human", dropDown.SelectedText);
        Assert.False(dropDown.IsOpen);
    }

    [Fact]
    public void AClickOnTheBoxOpensTheListBelowIt()
    {
        var parent = new UIPanel { Width = 200, Height = 200 };
        var dropDown = new DropDown(["Human", "Elf", "Dwarf"], 100, ROW_H) { ZIndex = 2 };
        parent.AddChild(dropDown);

        ClickAt(dropDown, 0);

        Assert.True(dropDown.IsOpen);
        Assert.Equal(4 * ROW_H, dropDown.Height);

        dropDown.Close();

        //the host's ZIndex stays as it was, so the order of the siblings does not change
        Assert.Equal(ROW_H, dropDown.Height);
        Assert.Equal(2, dropDown.ZIndex);
    }

    [Fact]
    public void AnInteractionResetClosesTheList()
    {
        var dropDown = new DropDown(["Human"], 100, ROW_H);
        dropDown.Open();

        dropDown.ResetInteractionState();

        Assert.False(dropDown.IsOpen);
    }

    [Fact]
    public void ADisabledControlClosesItsOpenList()
    {
        var dropDown = new DropDown(["Human"], 100, ROW_H);
        dropDown.Open();

        dropDown.Enabled = false;
        dropDown.Update(new GameTime());

        Assert.False(dropDown.IsOpen);
    }

    [Fact]
    public void ARowHeightOfZeroIsRefused()
        => Assert.Throws<ArgumentOutOfRangeException>(() => new DropDown(["Human"], 100, 0));

    [Fact]
    public void AClickOnAnEntrySelectsItAndClosesTheList()
    {
        var dropDown = new DropDown(["Human", "Elf", "Dwarf"], 100, ROW_H);
        var selected = new List<int>();
        dropDown.SelectionChanged += selected.Add;

        ClickAt(dropDown, 0);
        ClickAt(dropDown, 2);

        Assert.False(dropDown.IsOpen);
        Assert.Equal(1, dropDown.SelectedIndex);
        Assert.Equal([1], selected);
    }

    [Fact]
    public void AClickOnTheSelectedEntryOrTheBoxClosesWithNoChange()
    {
        var dropDown = new DropDown(["Human", "Elf"], 100, ROW_H);
        var changes = 0;
        dropDown.SelectionChanged += _ => changes++;

        ClickAt(dropDown, 0);
        ClickAt(dropDown, 1);
        Assert.False(dropDown.IsOpen);

        ClickAt(dropDown, 0);
        ClickAt(dropDown, 0);
        Assert.False(dropDown.IsOpen);

        Assert.Equal(0, changes);
    }

    [Fact]
    public void TheListClosesWhenTheMouseLeaves()
    {
        var dropDown = new DropDown(["Human"], 100, ROW_H);
        dropDown.Open();

        dropDown.OnMouseLeave();

        Assert.False(dropDown.IsOpen);
    }

    [Fact]
    public void SetSelectedRaisesNoEventAndIgnoresAnIndexOutOfRange()
    {
        var dropDown = new DropDown(["Human", "Elf"], 100, ROW_H);
        var changes = 0;
        dropDown.SelectionChanged += _ => changes++;

        dropDown.SetSelected(1);
        dropDown.SetSelected(5);
        dropDown.SetSelected(-1);

        Assert.Equal(1, dropDown.SelectedIndex);
        Assert.Equal(0, changes);
    }

    [Fact]
    public void AnEmptyOrDisabledListDoesNotOpen()
    {
        var empty = new DropDown([], 100, ROW_H);
        empty.Open();

        Assert.False(empty.IsOpen);
        Assert.Equal(-1, empty.SelectedIndex);
        Assert.Equal(string.Empty, empty.SelectedText);

        var disabled = new DropDown(["Human"], 100, ROW_H) { Enabled = false };
        ClickAt(disabled, 0);

        Assert.False(disabled.IsOpen);
    }

    [Fact]
    public void AClickOnADisabledEntryLeavesTheListOpenWithNoChange()
    {
        var dropDown = new DropDown(["Human", "Elf", "Dwarf"], 100, ROW_H);
        var changes = 0;
        dropDown.SelectionChanged += _ => changes++;
        dropDown.SetEntryEnabled(1, false);

        ClickAt(dropDown, 0);
        ClickAt(dropDown, 2);

        Assert.True(dropDown.IsOpen);
        Assert.Equal(0, dropDown.SelectedIndex);
        Assert.Equal(0, changes);

        ClickAt(dropDown, 3);

        Assert.False(dropDown.IsOpen);
        Assert.Equal(2, dropDown.SelectedIndex);
    }

    [Fact]
    public void AnEntryCanBeEnabledAgain()
    {
        var dropDown = new DropDown(["Human", "Elf"], 100, ROW_H);
        dropDown.SetEntryEnabled(1, false);
        dropDown.SetEntryEnabled(1, true);

        ClickAt(dropDown, 0);
        ClickAt(dropDown, 2);

        Assert.Equal(1, dropDown.SelectedIndex);
    }

    [Fact]
    public void SetEntryEnabledIgnoresAnIndexOutOfRange()
    {
        var dropDown = new DropDown(["Human"], 100, ROW_H);

        dropDown.SetEntryEnabled(5, false);
        dropDown.SetEntryEnabled(-1, false);

        Assert.True(dropDown.IsEntryEnabled(0));
        Assert.False(dropDown.IsEntryEnabled(5));
        Assert.False(dropDown.IsEntryEnabled(-1));
    }

    //BRIG-218: a list with more entries than the host has room for shows the rows that fit and scrolls
    [Fact]
    public void AListLongerThanItsRowsShowsTheRowsThatFitAndScrolls()
    {
        var dropDown = new DropDown([.. Enumerable.Range(0, 20).Select(i => $"theme {i}")], 100, ROW_H) { MaxVisibleRows = 5 };

        ClickAt(dropDown, 0);

        Assert.Equal(6 * ROW_H, dropDown.Height);
        Assert.Equal(0, dropDown.FirstVisibleRow);

        dropDown.OnMouseScroll(new MouseScrollEvent { Delta = -1, ScreenY = dropDown.ScreenY + ROW_H + 1 });
        Assert.Equal(1, dropDown.FirstVisibleRow);

        //list row 2 is now entry 2 + 1
        ClickAt(dropDown, 2);

        Assert.False(dropDown.IsOpen);
        Assert.Equal(2, dropDown.SelectedIndex);
        Assert.Equal(ROW_H, dropDown.Height);
    }

    [Fact]
    public void AScrollingListOpensWithTheSelectedEntryInView()
    {
        var dropDown = new DropDown([.. Enumerable.Range(0, 20).Select(i => $"theme {i}")], 100, ROW_H) { MaxVisibleRows = 5 };
        dropDown.SetSelected(12);

        ClickAt(dropDown, 0);

        Assert.Equal(8, dropDown.FirstVisibleRow);
    }

    [Fact]
    public void TheWheelDoesNotScrollAListThatFits()
    {
        var dropDown = new DropDown(["Human", "Elf", "Dwarf"], 100, ROW_H) { MaxVisibleRows = 5 };
        ClickAt(dropDown, 0);

        var wheel = new MouseScrollEvent { Delta = -1, ScreenY = dropDown.ScreenY + ROW_H + 1 };
        dropDown.OnMouseScroll(wheel);

        Assert.False(wheel.Handled);
        Assert.Equal(4 * ROW_H, dropDown.Height);
        Assert.Equal(0, dropDown.FirstVisibleRow);
    }

    //a left click on row 0 (the box) or on list row n (row n + 1 of the open control)
    private static void ClickAt(DropDown dropDown, int row)
        => dropDown.OnClick(
            new ClickEvent
            {
                Button = MouseButton.Left,
                ScreenX = dropDown.ScreenX + 1,
                ScreenY = dropDown.ScreenY + row * ROW_H + ROW_H / 2
            });
}
