#region
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-220: the list view of the Inventory window and of the movable inventory. A row for each item in the order of the
///     slots, with its name and its count; each action of the grid works on a row; the list follows the inventory and keeps
///     its scroll position; the view button changes the view and shows the other one.
/// </summary>
[Collection("FontEngine")]
public class InventoryListViewTests : IDisposable
{
    private readonly List<IDisposable> Owned = [];
    private bool Locked;

    public InventoryListViewTests() => FontEngine.Initialize(0);

    public void Dispose()
    {
        foreach (var owned in Owned)
            owned.Dispose();
    }

    private static IconTexture? FakeIcon(ushort sprite, DisplayColor color) => new IconTexture(null!, sprite, (int)color);

    private static void Put(Inventory items, byte slot, string name, uint count = 1)
        => items.SetSlot(slot, (ushort)(100 + slot), DisplayColor.Default, name, count > 1, count, 0, 0);

    private (InventoryWindowControl Window, Inventory Items) NewList(InventoryForm form = InventoryForm.Panel, int filled = 0)
    {
        var items = new Inventory();

        if (filled == 0)
        {
            Put(items, 2, "Apple", 3);
            Put(items, 5, "Sword");
            Put(items, 40, "Rock", 12);
        }

        for (byte slot = 1; slot <= filled; slot++)
            Put(items, slot, $"Item {slot}");

        var window = new InventoryWindowControl(items, new PlayerAttributes(), FakeIcon, () => Locked, form);
        window.SetBounds(form == InventoryForm.Panel
            ? new Rectangle(0, 0, 298, 311)
            : new Rectangle(Point.Zero, MainHudLayout.MovableInventorySize));
        window.SetListView(true);
        Owned.Add(window);

        return (window, items);
    }

    private static InventorySlotControl RowOf(InventoryWindowControl window, byte slot) => window.SlotControls[slot - 1];

    private static byte[] ShownSlots(InventoryWindowControl window)
        => window.SlotControls.Where(slot => slot.Visible).OrderBy(slot => slot.Y).Select(slot => slot.Slot).ToArray();

    private static void Click(ButtonBase button) => button.OnClick(new ClickEvent { Button = MouseButton.Left });

    // the layout

    [Theory]
    [InlineData(false, 17)]
    [InlineData(true, 7)]
    public void TheRowsFitTheContentBesideTheScrollBar(bool movable, int rows)
    {
        var form = movable ? InventoryForm.Window : InventoryForm.Panel;
        var size = form == InventoryForm.Panel ? new Point(298, 311) : MainHudLayout.MovableInventorySize;
        var layout = form == InventoryForm.Panel ? MainHudLayout.InventoryIn(size.X, size.Y) : MainHudLayout.MovableInventoryIn(size.X, size.Y);

        Assert.Equal(rows, layout.ListRowsShown);
        Assert.True(new Rectangle(Point.Zero, size).Contains(layout.List));
        Assert.True(new Rectangle(Point.Zero, size).Contains(layout.ScrollBar));
        Assert.True(layout.List.Contains(layout.RowAt(rows - 1)));
        Assert.True(layout.List.Right < layout.ScrollBar.X);
        Assert.True(layout.Weight.IsEmpty || (layout.Weight.Y < layout.List.Y) || (layout.Weight.Y >= layout.List.Bottom));
    }

    // the rows

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EachItemHasARowInTheOrderOfTheSlots(bool movable)
    {
        var (window, _) = NewList(movable ? InventoryForm.Window : InventoryForm.Panel);

        Assert.Equal([2, 5, 40], ShownSlots(window));
        Assert.Equal(["Apple", "Sword", "Rock"], ShownSlots(window).Select(slot => RowOf(window, slot).NameShown));
        Assert.Equal(["3", string.Empty, "12"], ShownSlots(window).Select(slot => RowOf(window, slot).CountShown));
        Assert.Equal(RowOf(window, 2).Y + MainHudLayout.MERCHANT_ROW, RowOf(window, 5).Y);
        Assert.Equal(string.Empty, window.EmptyHintShown);
    }

    [Fact]
    public void AnEmptyInventorySaysSoInTheListOnly()
    {
        var (window, items) = NewList();

        items.Clear();
        window.Update(new GameTime());

        Assert.Empty(ShownSlots(window));
        Assert.Equal("No items.", window.EmptyHintShown);

        window.SetListView(false);

        Assert.Equal(string.Empty, window.EmptyHintShown);
    }

    [Fact]
    public void ANewItemGetsARowAndAUsedOneLosesIt()
    {
        var (window, items) = NewList();

        Put(items, 3, "Bread", 2);
        items.ClearSlot(5);
        window.Update(new GameTime());

        Assert.Equal([2, 3, 40], ShownSlots(window));
        Assert.Equal("Bread", RowOf(window, 3).NameShown);
    }

    //a move takes the item out of one slot and puts it in another: at the end of a full list, an update of the list between
    //the two would move the scroll position
    [Fact]
    public void AMoveKeepsTheScrollPosition()
    {
        var (window, items) = NewList(InventoryForm.Window, 20);
        Click(window.EndButton);
        var offset = window.FirstRowShown;
        Assert.Equal(13, offset);

        items.ClearSlot(20);
        Put(items, 30, "Item 20");
        window.Update(new GameTime());

        Assert.Equal(offset, window.FirstRowShown);
        Assert.Equal(30, ShownSlots(window)[^1]);
    }

    //the two halves of a move can come in two updates
    [Fact]
    public void AMoveInTwoUpdatesKeepsTheScrollPosition()
    {
        var (window, items) = NewList(InventoryForm.Window, 20);
        Click(window.EndButton);
        var offset = window.FirstRowShown;

        items.ClearSlot(20);
        window.Update(new GameTime());
        Assert.Equal(offset - 1, window.FirstRowShown);

        Put(items, 30, "Item 20");
        window.Update(new GameTime());
        Assert.Equal(offset, window.FirstRowShown);

        //a scroll of the player between the two is the place that stays
        items.ClearSlot(30);
        window.Update(new GameTime());
        window.OnMouseScroll(new MouseScrollEvent { Delta = 1 });
        Put(items, 31, "Item 20");
        window.Update(new GameTime());
        Assert.Equal(offset - 2, window.FirstRowShown);
    }

    //another item, and the same item long after, are no second half of a move: the list does not scroll by itself
    [Theory]
    [InlineData("Item 30", 0)]
    [InlineData("Item 20", 3)]
    public void AnItemThatIsNoMoveDoesNotScrollTheList(string name, int seconds)
    {
        var (window, items) = NewList(InventoryForm.Window, 20);
        Click(window.EndButton);
        items.ClearSlot(20);
        window.Update(new GameTime());
        var offset = window.FirstRowShown;

        window.Update(new GameTime(TimeSpan.Zero, TimeSpan.FromSeconds(seconds)));
        Put(items, 30, name);
        window.Update(new GameTime());

        Assert.Equal(offset, window.FirstRowShown);
    }

    //a swap of two items is the end of a move with no new row, so the next new item is no part of it
    [Fact]
    public void ANewItemAfterASwapDoesNotScrollTheList()
    {
        var (window, items) = NewList(InventoryForm.Window, 20);
        Click(window.EndButton);
        items.ClearSlot(20);
        window.Update(new GameTime());
        var offset = window.FirstRowShown;

        Put(items, 1, "Item 2");
        Put(items, 2, "Item 1");
        window.Update(new GameTime());
        Put(items, 30, "Item 30");
        window.Update(new GameTime());

        Assert.Equal(offset, window.FirstRowShown);
    }

    //the place of the grid is not a place of the list
    [Fact]
    public void ANewViewStaysAtItsStartWhenAnItemComes()
    {
        var (window, items) = NewList(InventoryForm.Window, 3);
        window.SetListView(false);
        Click(window.EndButton);
        Assert.NotEqual(0, window.FirstRowShown);

        window.SetListView(true);

        for (byte slot = 4; slot <= 20; slot++)
            Put(items, slot, $"Item {slot}");

        window.Update(new GameTime());
        Assert.Equal(0, window.FirstRowShown);
    }

    //a click on an empty slot and a click after an item came into it are no double click, in the list and in the grid
    [Fact]
    public void ASlotThatShowsAnotherItemIsMarkedRebound()
    {
        var (window, items) = NewList();
        var slot = RowOf(window, 5);
        var version = slot.BindVersion;

        Put(items, 5, "Sword", 2);
        Assert.Equal(version, slot.BindVersion);

        //the server takes the item out and puts it back between two updates
        items.ClearSlot(5);
        Put(items, 5, "Sword");
        Assert.Equal(version, slot.BindVersion);

        items.ClearSlot(5);
        Put(items, 5, "Bread");
        Assert.True(slot.BindVersion > version);
    }

    [Fact]
    public void AnItemInASlotThatShowedEmptyIsMarkedRebound()
    {
        var (window, items) = NewList();
        window.SetListView(false);
        var slot = RowOf(window, 5);
        items.ClearSlot(5);
        window.Update(new GameTime());
        var empty = slot.BindVersion;

        Put(items, 5, "Sword");

        Assert.True(slot.BindVersion > empty);
    }

    //a hide ends the hover of a slot, so a change of another item must not hide the row under the pointer
    [Fact]
    public void ARowThatStaysKeepsItsHover()
    {
        var (window, items) = NewList();
        RowOf(window, 5).OnMouseEnter();

        Put(items, 50, "Bread");
        window.Update(new GameTime());

        Assert.True(RowOf(window, 5).PointerOn);
        Assert.Equal((byte)5, window.HoveredSlot);
    }

    //an item above the rows that show goes: the list moves by one and the row under the pointer keeps its place, so it gets
    //no new enter
    [Fact]
    public void AScrolledRowThatKeepsItsPlaceKeepsItsHover()
    {
        var (window, items) = NewList(InventoryForm.Window, 20);
        Click(window.EndButton);
        RowOf(window, 16).OnMouseEnter();
        var y = RowOf(window, 16).Y;
        var hovers = new List<byte?>();
        window.HoverChanged += hovers.Add;

        items.ClearSlot(1);
        window.Update(new GameTime());

        Assert.Equal(y, RowOf(window, 16).Y);
        Assert.Equal((byte)16, window.HoveredSlot);
        Assert.DoesNotContain(null, hovers);
    }

    [Fact]
    public void ARowThatMovesEndsItsHover()
    {
        var (window, _) = NewList(filled: 30);
        RowOf(window, 5).OnMouseEnter();

        window.OnMouseScroll(new MouseScrollEvent { Delta = -1 });

        Assert.Null(window.HoveredSlot);
    }

    //a player who uses a stack fast must not use the item of the next row when the stack runs out
    [Fact]
    public void TheRowOfAUsedUpStackStaysWhileThePointerIsOnIt()
    {
        var (window, items) = NewList();
        var used = new List<byte>();
        window.UseRequested += used.Add;
        var row = RowOf(window, 2);
        var place = row.Y;
        row.OnMouseEnter();
        row.OnDoubleClick(new DoubleClickEvent { Button = MouseButton.Left });

        items.ClearSlot(2);
        window.Update(new GameTime());
        row.OnDoubleClick(new DoubleClickEvent { Button = MouseButton.Left });

        Assert.Equal([2, 5, 40], ShownSlots(window));
        Assert.Equal([2], used);

        row.OnMouseLeave();
        window.Update(new GameTime());

        Assert.Equal([5, 40], ShownSlots(window));
        Assert.Equal(place, RowOf(window, 5).Y);
    }

    //a hotbar key uses the item too, and the server can take it
    [Fact]
    public void TheRowUnderThePointerStaysWhateverTookItsItem()
    {
        var (window, items) = NewList();
        RowOf(window, 5).OnMouseEnter();

        items.ClearSlot(5);
        window.Update(new GameTime());
        window.Update(new GameTime());

        Assert.Equal([2, 5, 40], ShownSlots(window));

        RowOf(window, 5).OnMouseLeave();
        window.Update(new GameTime());

        Assert.Equal([2, 40], ShownSlots(window));
    }

    //an item above would push the held row down, and the row above it would come under the pointer
    [Fact]
    public void AHeldRowKeepsItsPlaceWhileItemsComeAndGo()
    {
        var (window, items) = NewList();
        var place = RowOf(window, 5).Y;
        RowOf(window, 5).OnMouseEnter();
        items.ClearSlot(5);
        window.Update(new GameTime());

        Put(items, 3, "Bread");
        Put(items, 7, "Cheese");
        items.ClearSlot(2);
        items.ClearSlot(40);
        window.Update(new GameTime());

        Assert.Equal([2, 5, 7, 40], ShownSlots(window));
        Assert.Equal(place, RowOf(window, 5).Y);
        Assert.Equal((byte)5, window.HoveredSlot);

        RowOf(window, 5).OnMouseLeave();
        window.Update(new GameTime());

        Assert.Equal([3, 7], ShownSlots(window));
    }

    //the grid places every slot, and the list that comes back holds nothing
    [Fact]
    public void AChangeOfTheViewEndsAHeldRow()
    {
        var (window, items) = NewList();
        RowOf(window, 5).OnMouseEnter();
        items.ClearSlot(5);
        window.Update(new GameTime());

        window.SetListView(false);
        window.SetListView(true);

        Assert.Equal([2, 40], ShownSlots(window));
    }

    [Fact]
    public void AShorterListScrollsBackToItsEnd()
    {
        var (window, items) = NewList(InventoryForm.Window, 20);
        Click(window.EndButton);

        for (byte slot = 11; slot <= 20; slot++)
            items.ClearSlot(slot);

        window.Update(new GameTime());

        Assert.Equal([4, 5, 6, 7, 8, 9, 10], ShownSlots(window));
    }

    [Fact]
    public void TheWheelHomeAndEndMoveTheRowsOfThePanel()
    {
        var (window, _) = NewList(filled: 30);
        Assert.True(window.RowScrollBar.Visible);
        Assert.False(window.HomeButton.Enabled);

        window.OnMouseScroll(new MouseScrollEvent { Delta = -1 });
        Assert.Equal(2, ShownSlots(window)[0]);

        Click(window.EndButton);
        Assert.Equal(30, ShownSlots(window)[^1]);
        Assert.False(window.EndButton.Enabled);

        Click(window.HomeButton);
        Assert.Equal(1, ShownSlots(window)[0]);
    }

    // the actions

    [Fact]
    public void ADoubleClickOnARowUsesItsItem()
    {
        var (window, _) = NewList();
        var used = new List<byte>();
        window.UseRequested += used.Add;

        RowOf(window, 40).OnDoubleClick(new DoubleClickEvent { Button = MouseButton.Left });

        Assert.Equal([40], used);
    }

    [Fact]
    public void ADragOfARowCarriesItsItemAndADropOnARowSwaps()
    {
        var (window, _) = NewList();
        var swaps = new List<(byte, byte)>();
        window.SwapRequested += (from, to) => swaps.Add((from, to));

        var drag = new DragStartEvent { Button = MouseButton.Left };
        RowOf(window, 5).OnDragStart(drag);
        RowOf(window, 40).OnDragDrop(new DragDropEvent { Payload = drag.Payload });

        Assert.Equal(5, Assert.IsType<ItemDragPayload>(drag.Payload).Slot);
        Assert.Equal([((byte)5, (byte)40)], swaps);
    }

    [Fact]
    public void ACompactLocksTheRows()
    {
        var (window, _) = NewList();
        var used = 0;
        window.UseRequested += _ => used++;
        Locked = true;
        window.Update(new GameTime());

        RowOf(window, 2).OnDoubleClick(new DoubleClickEvent { Button = MouseButton.Left });

        Assert.True(RowOf(window, 2).Locked);
        Assert.Equal(0, used);
    }

    // the view button

    [Fact]
    public void TheViewButtonOfThePanelChangesTheViewAndShowsTheOther()
    {
        var (window, _) = NewList();
        window.SetListView(false);
        var panel = new HudPanel(HudWindows.Inventory);
        Owned.Add(panel);
        window.AddTitleButtons(panel);
        var changes = new List<bool>();
        window.ViewChanged += changes.Add;
        var button = window.ViewButton!;

        Assert.Equal(ThemeRoles.IconPanelViewList, button.Role);
        Assert.Equal("List view", Assert.Single(button.TooltipLines!()).Text);

        Click(button);

        Assert.True(window.ListView);
        Assert.Equal(ThemeRoles.IconPanelViewIcons, button.Role);
        Assert.Equal("Icon view", Assert.Single(button.TooltipLines!()).Text);

        Click(button);

        Assert.Equal([true, false], changes);
    }

    [Fact]
    public void TheGridComesBackAsItWas()
    {
        var (grid, _) = NewList(InventoryForm.Window);
        grid.SetListView(false);

        var layout = MainHudLayout.MovableInventoryIn(MainHudLayout.MovableInventorySize.X, MainHudLayout.MovableInventorySize.Y);

        Assert.Equal(Enumerable.Range(1, 32).Select(i => (byte)i), grid.SlotControls.Where(slot => slot.Visible).Select(slot => slot.Slot));
        Assert.Equal(layout.SlotAt(4), new Rectangle(RowOf(grid, 5).X, RowOf(grid, 5).Y, RowOf(grid, 5).Width, RowOf(grid, 5).Height));
        Assert.Equal(string.Empty, RowOf(grid, 2).NameShown);
        Assert.Equal("3", RowOf(grid, 2).CountShown);
    }
}
