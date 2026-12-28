#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Brigid.Screens;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-150 phase 2: the header buttons, the gold bag and the lists of the Inventory window. C moves the items to the
///     first slots and a right click to the last slots, in their order, each move into an empty slot; H and E are disabled
///     while the grid shows every slot; Q and the coin button ask for their lists; a drag of the gold bag carries the gold
///     payload; the list modal shows its title, its rows in short form with the full amount for the tooltip, and the line
///     of an empty list.
/// </summary>
[Collection("FontEngine")]
public class InventoryWindowActionTests : IDisposable
{
    private readonly List<IDisposable> Owned = [];

    public InventoryWindowActionTests() => FontEngine.Initialize(0);

    public void Dispose()
    {
        foreach (var owned in Owned)
            owned.Dispose();
    }

    private static bool[] Occupied(string pattern) => pattern.Select(c => c == 'x').ToArray();

    //does the moves one after the other, as the server does, and checks that each one goes into an empty slot
    private static string Apply(string pattern, IReadOnlyList<(byte From, byte To)> moves)
    {
        var slots = pattern.ToCharArray();

        foreach (var (from, to) in moves)
        {
            Assert.Equal('x', slots[from - 1]);
            Assert.Equal('.', slots[to - 1]);
            (slots[from - 1], slots[to - 1]) = (slots[to - 1], slots[from - 1]);
        }

        return new string(slots);
    }

    [Fact]
    public void ACompactMovesTheItemsToTheFirstSlotsInTheirOrder()
    {
        var moves = InventoryCompact.Moves(Occupied(".x.xx"), false);

        Assert.Equal([((byte)2, (byte)1), ((byte)4, (byte)2), ((byte)5, (byte)3)], moves);
    }

    [Fact]
    public void ACompactToTheEndMovesTheItemsToTheLastSlotsInTheirOrder()
    {
        var moves = InventoryCompact.Moves(Occupied("x.x.."), true);

        Assert.Equal([((byte)3, (byte)5), ((byte)1, (byte)4)], moves);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData(".....", false)]
    [InlineData("xxx..", false)]
    [InlineData("..xxx", true)]
    [InlineData("xxxxx", true)]
    public void ACompactInventoryNeedsNoMove(string pattern, bool toEnd) => Assert.Empty(InventoryCompact.Moves(Occupied(pattern), toEnd));

    [Theory]
    [InlineData("x.x.x.x.x.x.x.x.x.x")]
    [InlineData("....xxxx....x....xx")]
    [InlineData("xx......x.x......x.")]
    public void EveryMoveGoesIntoAnEmptySlotAndPacksTheItems(string pattern)
    {
        var count = pattern.Count(c => c == 'x');

        Assert.Equal(new string('x', count) + new string('.', pattern.Length - count), Apply(pattern, InventoryCompact.Moves(Occupied(pattern), false)));
        Assert.Equal(new string('.', pattern.Length - count) + new string('x', count), Apply(pattern, InventoryCompact.Moves(Occupied(pattern), true)));
    }

    private bool Locked;

    private static IconTexture? FakeIcon(ushort sprite, DisplayColor color) => new IconTexture(null!, sprite, (int)color);

    private (InventoryWindowControl Window, Inventory Items) NewWindow()
    {
        var items = new Inventory();
        items.SetSlot(2, 100, DisplayColor.Default, "Apple", true, 3, 0, 0);
        items.SetSlot(5, 200, DisplayColor.Default, "Sword", false, 1, 1000, 900);
        var window = new InventoryWindowControl(items, new PlayerAttributes(), FakeIcon, () => Locked);
        window.SetBounds(new Rectangle(6, 22, 298, 311));
        Owned.Add(window);

        return (window, items);
    }

    //the sequential compact waited a round trip for each move; the swaps of a compact now go out together
    [Fact]
    public void CAsksForEveryMoveToTheFirstSlotsAtOnce()
    {
        var (window, _) = NewWindow();
        var batches = new List<IReadOnlyList<(byte From, byte To)>>();
        var swaps = 0;
        window.CompactRequested += batches.Add;
        window.SwapRequested += (_, _) => swaps++;

        var click = new ClickEvent { Button = MouseButton.Left };
        window.CompactButton.OnClick(click);

        var batch = Assert.Single(batches);
        Assert.Equal([((byte)2, (byte)1), ((byte)5, (byte)2)], batch);
        Assert.Equal(0, swaps);
        Assert.True(click.Handled);
    }

    [Fact]
    public void ARightClickOnCAsksForEveryMoveToTheLastSlotsAtOnce()
    {
        var (window, _) = NewWindow();
        var batches = new List<IReadOnlyList<(byte From, byte To)>>();
        window.CompactRequested += batches.Add;

        var click = new ClickEvent { Button = MouseButton.Right };
        window.CompactButton.OnClick(click);

        var batch = Assert.Single(batches);
        Assert.Equal([((byte)5, (byte)Inventory.MAX_SLOTS), ((byte)2, (byte)(Inventory.MAX_SLOTS - 1))], batch);
        Assert.True(click.Handled);
    }

    //the server holds the new layout at once: a second batch from the slots that the player sees moved the wrong items
    [Fact]
    public void APressWhileTheInventoryIsLockedAsksForNothing()
    {
        var (window, _) = NewWindow();
        var batches = 0;
        window.CompactRequested += _ => batches++;

        Locked = true;
        window.Compact(false);
        window.Compact(true);
        Assert.Equal(0, batches);

        Locked = false;
        window.Compact(false);
        Assert.Equal(1, batches);
    }

    [Fact]
    public void ACompactWithNoMoveAsksForNothing()
    {
        var items = new Inventory();
        items.SetSlot(1, 100, DisplayColor.Default, "Apple", true, 3, 0, 0);
        var window = new InventoryWindowControl(items, new PlayerAttributes(), (_, _) => null, () => Locked);
        Owned.Add(window);
        var batches = 0;
        window.CompactRequested += _ => batches++;

        window.Compact(false);

        Assert.Equal(0, batches);
    }

    [Fact]
    public void TheSlotsAndCFollowTheLock()
    {
        var (window, _) = NewWindow();

        Locked = true;
        window.Update(new GameTime());

        Assert.True(window.ShowsLocked);
        Assert.All(window.SlotControls, slot => Assert.True(slot.Locked));
        Assert.False(window.CompactButton.Enabled);

        Locked = false;
        window.Update(new GameTime());

        Assert.False(window.ShowsLocked);
        Assert.All(window.SlotControls, slot => Assert.False(slot.Locked));
        Assert.True(window.CompactButton.Enabled);
    }

    //the connection locks the inventory when it sends the swaps, so the slots show the lock at the press
    [Fact]
    public void TheSlotsShowTheLockAtThePress()
    {
        var (window, _) = NewWindow();
        window.CompactRequested += _ => Locked = true;

        window.Compact(false);

        Assert.True(window.ShowsLocked);
        Assert.False(window.CompactButton.Enabled);
    }

    [Fact]
    public void ALockedSlotTakesNoUseNoDragAndNoDrop()
    {
        var (window, _) = NewWindow();
        var uses = 0;
        var swaps = 0;
        window.UseRequested += _ => uses++;
        window.SwapRequested += (_, _) => swaps++;
        Locked = true;
        window.Update(new GameTime());

        var apple = window.SlotControls[1];
        var use = new DoubleClickEvent { Button = MouseButton.Left };
        apple.OnDoubleClick(use);
        var drag = new DragStartEvent { Button = MouseButton.Left };
        apple.OnDragStart(drag);
        var drop = new DragDropEvent { Payload = new ItemDragPayload(5, null) };
        apple.OnDragDrop(drop);

        Assert.Equal(0, uses);
        Assert.True(use.Handled);
        Assert.Null(drag.Payload);
        Assert.Equal(0, swaps);
        Assert.True(drop.Handled);
    }

    [Fact]
    public void AnUnlockedSlotTakesAUseADragAndADrop()
    {
        var (window, _) = NewWindow();
        var uses = 0;
        var swaps = 0;
        window.UseRequested += _ => uses++;
        window.SwapRequested += (_, _) => swaps++;

        var apple = window.SlotControls[1];
        apple.OnDoubleClick(new DoubleClickEvent { Button = MouseButton.Left });
        var drag = new DragStartEvent { Button = MouseButton.Left };
        apple.OnDragStart(drag);
        apple.OnDragDrop(new DragDropEvent { Payload = new ItemDragPayload(5, null) });

        Assert.Equal(1, uses);
        Assert.IsType<ItemDragPayload>(drag.Payload);
        Assert.Equal(1, swaps);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ADragOfAnInventoryItemHoldsAnInventorySlot(bool fromWindow)
    {
        object payload = fromWindow
            ? new ItemDragPayload(3, null)
            : new SlotDragPayload { Source = null!, SlotIndex = 3, SourcePanel = HudTab.Inventory };

        Assert.True(WorldScreen.HoldsInventoryItem(payload));
    }

    [Fact]
    public void ADragOfAnythingElseHoldsNoInventorySlot()
    {
        Assert.False(WorldScreen.HoldsInventoryItem(null));
        Assert.False(WorldScreen.HoldsInventoryItem(new GoldDragPayload()));
        Assert.False(WorldScreen.HoldsInventoryItem(new HotbarDragPayload(0, 0, null)));
        Assert.False(WorldScreen.HoldsInventoryItem(new SlotDragPayload { Source = null!, SlotIndex = 3, SourcePanel = HudTab.Skills }));
    }

    [Fact]
    public void HAndEAreDisabledWhileTheGridShowsEverySlot()
    {
        var (window, _) = NewWindow();

        Assert.True(InventoryWindowControl.SLOTS >= Inventory.MAX_SLOTS);
        Assert.False(window.HomeButton.Enabled);
        Assert.False(window.EndButton.Enabled);
        Assert.True(window.CompactButton.Enabled);
    }

    [Fact]
    public void QAndTheCoinButtonAskForTheirLists()
    {
        var (window, _) = NewWindow();
        var lists = new List<InventoryListKind>();
        window.ListRequested += lists.Add;

        window.QuestItemsButton.OnClick(new ClickEvent { Button = MouseButton.Left });
        window.CurrencyButton.OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.Equal([InventoryListKind.QuestItems, InventoryListKind.Currency], lists);
    }

    [Fact]
    public void TheButtonsAreInTheirPlaces()
    {
        var (window, _) = NewWindow();
        var layout = MainHudLayout.InventoryIn(298, 311);

        Assert.Equal(layout.Compact.Location, new Point(window.CompactButton.X, window.CompactButton.Y));
        Assert.Equal(layout.End.Location, new Point(window.EndButton.X, window.EndButton.Y));
        Assert.Equal(layout.QuestItems.Location, new Point(window.QuestItemsButton.X, window.QuestItemsButton.Y));
        Assert.Equal(layout.Currency.Location, new Point(window.CurrencyButton.X, window.CurrencyButton.Y));
        Assert.Equal(layout.GoldBag, new Rectangle(window.GoldBag.X, window.GoldBag.Y, window.GoldBag.Width, window.GoldBag.Height));
    }

    [Fact]
    public void ADragOfTheGoldBagCarriesTheGoldAndItsIcon()
    {
        var (window, _) = NewWindow();

        var drag = new DragStartEvent { Button = MouseButton.Left };
        window.GoldBag.OnDragStart(drag);

        var payload = Assert.IsType<GoldDragPayload>(drag.Payload);
        IDragIconPayload icon = payload;
        Assert.Null(icon.Icon);
        Assert.Equal(ThemeRoles.IconInventoryGoldBag, icon.IconRole);
        Assert.Equal(WorldScreen.RootDrop.Gold, WorldScreen.RootDropOf(payload));

        var right = new DragStartEvent { Button = MouseButton.Right };
        window.GoldBag.OnDragStart(right);
        Assert.Null(right.Payload);
    }

    [Fact]
    public void AClickOnTheGoldBagDoesNotReachTheWorld()
    {
        var (window, _) = NewWindow();
        var click = new ClickEvent { Button = MouseButton.Left };

        window.GoldBag.OnClick(click);

        Assert.True(click.Handled);
    }

    [Fact]
    public void GoldDroppedOnASlotIsNotASwap()
    {
        var (window, _) = NewWindow();
        var swaps = 0;
        window.SwapRequested += (_, _) => swaps++;

        var drop = new DragDropEvent { Payload = new GoldDragPayload() };
        window.SlotControls[0].OnDragDrop(drop);

        Assert.Equal(0, swaps);
        Assert.False(drop.Handled);
    }

    //a payload that gives no icon role draws its texture, or nothing
    [Fact]
    public void AnItemDragHasNoIconRole()
    {
        IDragIconPayload item = new ItemDragPayload(1, null);

        Assert.Null(item.IconRole);
    }

    [Fact]
    public void ATextButtonTakesARightClickOnlyWithAHandler()
    {
        var button = new TextButton("C", 18, ButtonTier.Small);
        Owned.Add(button);

        var unhandled = new ClickEvent { Button = MouseButton.Right };
        button.OnClick(unhandled);
        Assert.False(unhandled.Handled);

        var right = 0;
        button.RightClicked += () => right++;
        var handled = new ClickEvent { Button = MouseButton.Right };
        button.OnClick(handled);
        Assert.Equal(1, right);
        Assert.True(handled.Handled);

        button.SetEnabled(false);
        var disabled = new ClickEvent { Button = MouseButton.Right };
        button.OnClick(disabled);
        Assert.Equal(1, right);
        Assert.True(disabled.Handled);
    }

    [Theory]
    [InlineData(999_999u, "999,999")]
    [InlineData(1_234_567u, "1.2M")]
    [InlineData(12_345_678u, "12M")]
    [InlineData(1_234_567_890u, "1.2B")]
    public void AnAmountShowsInShortForm(uint amount, string expected)
    {
        Assert.Equal(expected, HudFormat.Amount(amount));
        Assert.Equal(expected, HudFormat.Gold(amount));
    }

    [Theory]
    [InlineData(999_999u, null)]
    [InlineData(1_000_000u, "1,000,000")]
    public void TheFullAmountIsForTheShortFormOnly(uint amount, string? expected)
    {
        Assert.Equal(expected, HudFormat.FullAmount(amount));
        Assert.Equal(expected is null ? null : $"{expected} gold", HudFormat.GoldTooltip(amount));
    }

    private InventoryListModal NewModal()
    {
        var modal = new InventoryListModal();
        Owned.Add(modal);

        return modal;
    }

    private static readonly Rectangle InventoryPanel = new(322, 28, 310, 339);

    [Theory]
    [InlineData(InventoryListKind.Currency, "Currencies", "No currencies yet.")]
    [InlineData(InventoryListKind.QuestItems, "Quest Items", "No quest items yet.")]
    public void AnEmptyListShowsItsTitleAndItsLine(InventoryListKind kind, string title, string empty)
    {
        var modal = NewModal();

        modal.Open(kind, [], InventoryPanel);

        Assert.True(modal.Visible);
        Assert.Equal(kind, modal.Kind);
        Assert.Equal(title, modal.FindChild<UILabel>("title")!.Text);
        Assert.Equal(empty, modal.EmptyShown);
    }

    [Fact]
    public void TheModalIsAtTheCentreOfTheInventoryPanelAndShowsTenRows()
    {
        var modal = NewModal();

        modal.Open(InventoryListKind.Currency, [], InventoryPanel);

        Assert.Equal(InventoryListModal.WIDTH, modal.Width);
        Assert.Equal(InventoryPanel.X + (InventoryPanel.Width - modal.Width) / 2, modal.X);
        Assert.Equal(InventoryPanel.Y + (InventoryPanel.Height - modal.Height) / 2, modal.Y);
        Assert.True(InventoryPanel.Contains(new Rectangle(modal.X, modal.Y, modal.Width, modal.Height)));
        //ten rows, as in the wireframe
        Assert.Equal(10, modal.Rows.Count());
    }

    //the world screen hides the item tooltip of the window under the list while a modal is the top modal
    [Fact]
    public void TheOpenListIsTheTopModal()
    {
        using var dispatcher = new InputDispatcher();
        var modal = NewModal();

        modal.Open(InventoryListKind.Currency, [], InventoryPanel);

        Assert.Same(modal, dispatcher.TopModal);

        modal.Hide();

        Assert.Null(dispatcher.TopModal);
    }

    [Fact]
    public void AListWithEntriesHasNoEmptyLine()
    {
        var modal = NewModal();
        InventoryListEntry[] entries = [new("Dream Shard", 500), new("Blood Shard", 1_234_567)];

        modal.Open(InventoryListKind.Currency, entries, InventoryPanel);

        Assert.Equal(entries, modal.Entries);
        Assert.Equal(string.Empty, modal.EmptyShown);
    }

    //the list binds its rows when it draws, so the test binds a row as the list does
    [Fact]
    public void ARowShowsTheNameAndTheAmountAndEverySecondRowHasAShade()
    {
        InventoryListEntry[] entries = [new("Dream Shard", 500), new("Blood Shard", 1_234_567), new("Wood Shard", 7)];
        var rows = entries.Select((entry, index) =>
                          {
                              var row = new InventoryListRow(200, InventoryListModal.ROW_HEIGHT);
                              Owned.Add(row);
                              row.Bind(new VirtualRow<InventoryListEntry> { Kind = VirtualRowKind.Item, Item = entry, Index = index });

                              return row;
                          })
                          .ToArray();

        Assert.All(rows, row => Assert.True(row.Visible));
        Assert.Equal(["Dream Shard", "Blood Shard", "Wood Shard"], rows.Select(row => row.NameShown));
        Assert.Equal(["500", "1.2M", "7"], rows.Select(row => row.AmountShown));
        Assert.Equal([null, "1,234,567", null], rows.Select(row => row.FullAmount));
        Assert.Equal([false, true, false], rows.Select(row => row.IsShaded));
    }

    [Fact]
    public void AnEmptyListSlotHidesTheRow()
    {
        var row = new InventoryListRow(200, InventoryListModal.ROW_HEIGHT);
        Owned.Add(row);
        row.Bind(new VirtualRow<InventoryListEntry> { Kind = VirtualRowKind.Item, Item = new("Blood Shard", 1_234_567), Index = 0 });

        row.Bind(new VirtualRow<InventoryListEntry> { Kind = VirtualRowKind.Empty });

        Assert.False(row.Visible);
        Assert.Null(row.FullAmount);
    }

    [Fact]
    public void CloseClosesTheModal()
    {
        var modal = NewModal();
        modal.Open(InventoryListKind.Currency, [], InventoryPanel);

        modal.FindChild<TextButton>("close")!.PerformClick();

        Assert.False(modal.Visible);
    }

    [Fact]
    public void EscapeClosesTheModal()
    {
        var modal = NewModal();
        modal.Open(InventoryListKind.QuestItems, [], InventoryPanel);

        var escape = new KeyDownEvent { Key = Keys.Escape };
        modal.OnKeyDown(escape);

        Assert.False(modal.Visible);
        Assert.True(escape.Handled);
    }
}
