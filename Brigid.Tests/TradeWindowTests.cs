#region
using Brigid.Controls.Components;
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
///     BRIG-199: the Trade window of the new HUD. Its layout fits its inside at the top of the world, with the movable
///     inventory under it; it shows an exchange in two columns of 5 by 4 slots that scroll, the names and the gold; Accept
///     and Cancel record their request and raise it once, and a cancel waits for the server; a dropped item or gold bag is
///     offered while the exchange takes offers; and the movable inventory opens for the trade and goes back after it.
/// </summary>
[Collection("FontEngine")]
public sealed class TradeWindowTests : IDisposable
{
    private readonly List<IDisposable> Owned = [];

    public TradeWindowTests() => FontEngine.Initialize(0);

    public void Dispose()
    {
        foreach (var owned in Owned)
            owned.Dispose();
    }

    private (TradeWindowControl Window, Exchange State) NewTrade()
    {
        var state = new Exchange();
        var window = new TradeWindowControl(state, () => "Angelique");
        window.SetBounds(new Rectangle(0, 0, MainHudLayout.TradeSize.X, MainHudLayout.TradeSize.Y));
        Owned.Add(window);

        return (window, state);
    }

    private static void AddItems(Exchange state, bool rightSide, int count)
    {
        for (var i = 0; i < count; i++)
            state.AddItem(rightSide, (byte)i, (ushort)(100 + i), DisplayColor.Default, $"Item {i}");
    }

    private static TextButton Button(TradeWindowControl window, string name) => (TextButton)window.Children.Single(child => child.Name == name);

    private static void Click(TextButton button) => button.OnClick(new ClickEvent { Button = MouseButton.Left });

    private static string?[] Names(TradeColumn column) => column.SlotsShown.Select(slot => slot.Item?.Name).ToArray();

    // the layout

    [Fact]
    public void TheLayoutFitsItsInsideWithNoOverlapAndKeepsTheTitleRowClear()
    {
        var size = MainHudLayout.TradeSize;
        var layout = MainHudLayout.TradeIn(size.X, size.Y);
        var inside = new Rectangle(0, 0, size.X, size.Y);
        var titleRow = new Rectangle(0, 0, size.X, HudFloatingWindow.TITLE_HEIGHT);

        Rectangle[] parts =
        [
            layout.Mine.Name, layout.Mine.Grid, layout.Mine.Bar, layout.Mine.GoldIcon, layout.Mine.Gold, layout.GoldButton, layout.Accept,
            layout.Cancel, layout.Theirs.Name, layout.Theirs.Grid, layout.Theirs.Bar, layout.Theirs.GoldIcon, layout.Theirs.Gold,
            layout.TheirMark, layout.TheirText
        ];

        foreach (var part in parts)
        {
            Assert.True(inside.Contains(part), $"{part} is outside {inside}");
            Assert.False(part.Intersects(titleRow), $"{part} is in the title row");
            Assert.True(part is { Width: > 0, Height: > 0 }, $"{part} is empty");
        }

        for (var i = 0; i < parts.Length; i++)
            for (var j = i + 1; j < parts.Length; j++)
                Assert.False(parts[i].Intersects(parts[j]), $"{parts[i]} and {parts[j]} overlap");

        //5 by 4 slots of 32 px in each grid, at the pitch of the movable inventory
        foreach (var column in (TradeColumnLayout[]) [layout.Mine, layout.Theirs])
        {
            var slots = Enumerable.Range(0, MainHudLayout.TRADE_COLUMNS * MainHudLayout.TRADE_ROWS_SHOWN).Select(column.SlotAt).ToList();

            Assert.All(slots, slot => Assert.True(column.Grid.Contains(slot), $"{slot} is outside {column.Grid}"));
            Assert.Equal(column.Grid.Location, slots[0].Location);
            Assert.Equal(column.Grid.Right, slots[4].Right);
            Assert.Equal(column.Grid.Bottom, slots[^1].Bottom);
            Assert.Equal(MainHudLayout.MOVABLE_INVENTORY_PITCH, slots[1].X - slots[0].X);
        }

        //yours at the left, Accept and Cancel under your grid, the other player's mark under theirs
        Assert.True(layout.Mine.Grid.Right < layout.Theirs.Grid.X);
        Assert.True(layout.Accept.X < layout.Cancel.X);
        Assert.True(layout.Cancel.Right <= layout.Mine.Grid.Right);
        Assert.Equal(layout.Theirs.Grid.Right, layout.TheirMark.Right);
    }

    [Fact]
    public void TheWindowIsCentredAtTheTopOfTheWorldAndTheInventoryOpensUnderIt()
    {
        var size = new Point(MainHudLayout.TradeSize.X + 2 * HudFloatingWindow.PADDING, MainHudLayout.TradeSize.Y + 2 * HudFloatingWindow.PADDING);
        var place = MainHudLayout.TradePlace(size);
        var trade = new Rectangle(place, size);
        var inventorySize = new Point(
            MainHudLayout.MovableInventorySize.X + 2 * HudFloatingWindow.PADDING,
            MainHudLayout.MovableInventorySize.Y + 2 * HudFloatingWindow.PADDING);
        var inventory = new Rectangle(MainHudLayout.TradeInventoryPlace(trade, inventorySize), inventorySize);

        Assert.True(MainHudLayout.World.Contains(trade));
        Assert.Equal(MainHudLayout.World.Center.X, trade.Center.X);
        Assert.Equal(MainHudLayout.World.Y + 4, trade.Y);

        //under the window, centred on it, and on the screen; it can cover the bottom area of the HUD
        Assert.Equal(trade.Bottom + 4, inventory.Y);
        Assert.Equal(trade.Center.X, inventory.Center.X);
        Assert.True(new Rectangle(0, 0, 640, 480).Contains(inventory));
    }

    [Fact]
    public void AFixedWindowHasNoXAndNoDockButtonAndAPressOnItsTitleRowDoesNotMoveIt()
    {
        var screen = new UIPanel { Name = "screen" };
        screen.SetBounds(new Rectangle(0, 0, 640, 480));
        Owned.Add(screen);
        var window = HudFloatingWindow.Fixed("trade_window", "Trade", MainHudLayout.TradeSize);
        screen.AddChild(window);
        window.MoveTo(new Point(100, 30));
        window.Visible = true;

        Assert.DoesNotContain(window.Children, child => child.Name is "close" or "dock");
        Assert.Null(window.DockButton);

        window.OnMouseDown(new MouseDownEvent { ScreenX = window.ScreenX + 150, ScreenY = window.ScreenY + HudFloatingWindow.PADDING + 5, Button = MouseButton.Left });
        window.OnMouseMove(new MouseMoveEvent { ScreenX = window.ScreenX + 200, ScreenY = window.ScreenY + 60 });

        Assert.False(window.IsDragging);
        Assert.Equal(new Point(100, 30), new Point(window.X, window.Y));
    }

    [Fact]
    public void TheAcceptMarksShipAsBuiltInArt() => Assert.All(ThemeRoles.TradeIcons, role => Assert.True(BuiltInArt.Has(role), role));

    // the window

    [Fact]
    public void EveryChildHasAUniqueName()
    {
        var (window, _) = NewTrade();

        UiAssert.NamedTree(window);
    }

    [Fact]
    public void AStartShowsBothNamesEmptySlotsNoGoldAndTheOtherPlayerNotAccepted()
    {
        var (window, state) = NewTrade();

        state.Start(7, "Sabrael");

        Assert.Equal("Angelique", window.MyColumn.NameShown);
        Assert.Equal("Sabrael", window.TheirColumn.NameShown);
        Assert.Equal("0", window.MyColumn.GoldShown);
        Assert.Equal("0", window.TheirColumn.GoldShown);
        Assert.All(window.MyColumn.SlotsShown.Concat(window.TheirColumn.SlotsShown), slot => Assert.Null(slot.Item));
        Assert.True(window.AcceptEnabled);
        Assert.True(window.CancelEnabled);
        Assert.True(window.GoldEnabled);
        Assert.Equal("Accept", window.AcceptShown);
        Assert.Equal(ThemeRoles.IconTradeNotAccepted, window.TheirMarkRole);
        Assert.Equal("Not accepted", window.TheirStateShown);
    }

    [Fact]
    public void ItemsFillTheirColumnInTheOrderTheyCameAndTheGoldShowsInFull()
    {
        var (window, state) = NewTrade();
        state.Start(7, "Sabrael");

        AddItems(state, false, 2);
        AddItems(state, true, 1);
        state.SetGold(false, 1234567);

        Assert.Equal(["Item 0", "Item 1"], Names(window.MyColumn).Take(2));
        Assert.Null(window.MyColumn.SlotsShown[2].Item);
        Assert.Equal("Item 0", window.TheirColumn.SlotsShown[0].Item?.Name);
        Assert.Null(window.TheirColumn.SlotsShown[1].Item);
        Assert.Equal("1,234,567", window.MyColumn.GoldShown);
        Assert.Equal("0", window.TheirColumn.GoldShown);
    }

    [Fact]
    public void AColumnOfMoreThan20ItemsScrollsToShowTheNewItemAndTheWheelMovesOnlyThatColumn()
    {
        var (window, state) = NewTrade();
        state.Start(7, "Sabrael");
        AddItems(state, true, 20);

        Assert.False(window.TheirColumn.CanScroll);

        //a 21st item adds a fifth row, and the column scrolls so that it shows
        state.AddItem(true, 20, 300, DisplayColor.Default, "Item 20");

        Assert.True(window.TheirColumn.CanScroll);
        Assert.Equal(1, window.TheirColumn.FirstRow);
        Assert.Equal("Item 5", window.TheirColumn.SlotsShown[0].Item?.Name);
        Assert.Equal("Item 20", window.TheirColumn.SlotsShown[15].Item?.Name);
        Assert.Null(window.TheirColumn.SlotsShown[16].Item);

        //the wheel over your column moves nothing; over theirs it moves their rows
        var mine = window.MyColumn.SlotsShown[0];
        var overMine = new MouseScrollEvent { ScreenX = mine.ScreenX + 4, ScreenY = mine.ScreenY + 4, Delta = 1 };
        window.OnMouseScroll(overMine);

        Assert.Equal(1, window.TheirColumn.FirstRow);
        Assert.False(overMine.Handled);

        var theirs = window.TheirColumn.SlotsShown[0];
        var overTheirs = new MouseScrollEvent { ScreenX = theirs.ScreenX + 4, ScreenY = theirs.ScreenY + 4, Delta = 1 };
        window.OnMouseScroll(overTheirs);

        Assert.Equal(0, window.TheirColumn.FirstRow);
        Assert.Equal("Item 0", window.TheirColumn.SlotsShown[0].Item?.Name);
        Assert.True(overTheirs.Handled);
    }

    [Fact]
    public void AcceptRaisesOnceAndShowsAccepted_GoldCloses_CancelStays()
    {
        var (window, state) = NewTrade();
        var accepts = 0;
        window.AcceptRequested += () => accepts++;
        state.Start(7, "Sabrael");

        Click(Button(window, "accept"));
        Click(Button(window, "accept"));

        Assert.Equal(1, accepts);
        Assert.True(state.IsAcceptSent);
        Assert.False(window.AcceptEnabled);
        Assert.Equal("Accepted", window.AcceptShown);
        Assert.False(window.GoldEnabled);
        Assert.True(window.CancelEnabled);
    }

    [Fact]
    public void TheOtherPlayersAcceptShowsTheCheck()
    {
        var (window, state) = NewTrade();
        state.Start(7, "Sabrael");

        state.SetAccepted(true, null);

        Assert.Equal(ThemeRoles.IconTradeAccepted, window.TheirMarkRole);
        Assert.Equal("Accepted", window.TheirStateShown);
        Assert.True(window.AcceptEnabled);
    }

    [Fact]
    public void ACancelWaitsForTheServer_TheButtonsCloseAndASecondCancelRaisesNothing()
    {
        var (window, state) = NewTrade();
        var cancels = 0;
        window.CancelRequested += () => cancels++;
        state.Start(7, "Sabrael");
        AddItems(state, false, 1);

        Click(Button(window, "cancel"));

        Assert.False(window.Cancel());
        Assert.Equal(1, cancels);
        Assert.True(state.IsCancelPending);
        Assert.False(window.AcceptEnabled);
        Assert.False(window.CancelEnabled);
        Assert.False(window.GoldEnabled);

        //the window keeps the trade until the server closes the exchange
        Assert.Equal("Item 0", window.MyColumn.SlotsShown[0].Item?.Name);

        state.Close();

        Assert.Equal(string.Empty, window.MyColumn.NameShown);
        Assert.Null(window.MyColumn.SlotsShown[0].Item);
    }

    [Fact]
    public void ADroppedItemIsOfferedAndTheGoldBagOrTheGoldButtonOpensTheGoldPrompt()
    {
        var (window, state) = NewTrade();
        var offered = new List<byte>();
        var gold = 0;
        window.ItemOffered += offered.Add;
        window.GoldRequested += () => gold++;
        state.Start(7, "Sabrael");

        var item = new DragDropEvent { Payload = new ItemDragPayload(5, null) };
        window.OnDragDrop(item);
        var bag = new DragDropEvent { Payload = new GoldDragPayload() };
        window.OnDragDrop(bag);
        Click(Button(window, "gold_button"));

        Assert.Equal([5], offered);
        Assert.Equal(2, gold);
        Assert.True(item.Handled);
        Assert.True(bag.Handled);

        //another payload is not the window's
        var other = new DragDropEvent { Payload = new StockDragPayload("Apple", null) };
        window.OnDragDrop(other);

        Assert.False(other.Handled);
    }

    [Fact]
    public void WhileACancelWaitsADropOffersNothingButStopsAtTheWindow()
    {
        var (window, state) = NewTrade();
        var offered = new List<byte>();
        var gold = 0;
        window.ItemOffered += offered.Add;
        window.GoldRequested += () => gold++;
        state.Start(7, "Sabrael");
        window.Cancel();

        var item = new DragDropEvent { Payload = new ItemDragPayload(5, null) };
        window.OnDragDrop(item);
        window.OnDragDrop(new DragDropEvent { Payload = new GoldDragPayload() });

        Assert.Empty(offered);
        Assert.Equal(0, gold);
        Assert.True(item.Handled);
    }

    //Hybrasyl refuses an item after an accept, and an offer would change the trade that the player accepted
    [Fact]
    public void AfterAnAcceptADropOffersNothingAndTheGoldBagOpensNoPrompt()
    {
        var (window, state) = NewTrade();
        var offered = new List<byte>();
        var gold = 0;
        window.ItemOffered += offered.Add;
        window.GoldRequested += () => gold++;
        state.Start(7, "Sabrael");
        Click(Button(window, "accept"));

        var item = new DragDropEvent { Payload = new ItemDragPayload(5, null) };
        window.OnDragDrop(item);
        window.OnDragDrop(new DragDropEvent { Payload = new GoldDragPayload() });

        Assert.Empty(offered);
        Assert.Equal(0, gold);
        Assert.True(item.Handled);
    }

    //BRIG-199: a request in the classic window raises no exchange event, so a switch to the new HUD shows the state again
    [Fact]
    public void RefreshShowsARequestThatAnotherWindowMade()
    {
        var (window, state) = NewTrade();
        state.Start(7, "Sabrael");

        state.RequestAccept();

        Assert.True(window.AcceptEnabled);

        window.Refresh();

        Assert.False(window.AcceptEnabled);
        Assert.Equal("Accepted", window.AcceptShown);
    }

    [Fact]
    public void TheItemUnderThePointerGivesItsName_FollowsTheRows_AndEndsAtTheClose()
    {
        var (window, state) = NewTrade();
        var hovers = new List<string?>();
        window.HoverChanged += hovers.Add;
        state.Start(7, "Sabrael");
        AddItems(state, true, 21);

        var slot = window.TheirColumn.SlotsShown[0];
        slot.OnMouseEnter();

        Assert.Equal("Item 5", hovers[^1]);

        //the wheel moves the rows under the pointer: the tooltip shows the item that the slot shows now
        var turn = new MouseScrollEvent { ScreenX = slot.ScreenX + 4, ScreenY = slot.ScreenY + 4, Delta = 1 };
        window.OnMouseScroll(turn);

        Assert.Equal("Item 0", hovers[^1]);

        slot.OnMouseLeave();

        Assert.Null(hovers[^1]);

        //a close ends the hover, and a later list does not bring it back with no pointer move
        slot.OnMouseEnter();
        state.Close();

        Assert.Null(hovers[^1]);

        state.Start(8, "Kedian");
        AddItems(state, true, 1);

        Assert.Null(hovers[^1]);
    }

    // the rules of the Trade window

    private sealed class TradeRig : IDisposable
    {
        public readonly Exchange State = new();
        public readonly HudWindowHost Windows = new();
        public readonly HudFloatingWindow Window = HudFloatingWindow.Fixed("trade_window", "Trade", MainHudLayout.TradeSize);
        public readonly HudFloatingWindow Inventory;
        public readonly MovableInventorySwitch InventorySwitch;
        public readonly TradeWindowControl Content;
        public readonly TradeWindowSwitch Switch;
        public readonly HashSet<byte> HeldSlots = [];
        public readonly List<int> Cancels = [];
        public bool MainHud = true;
        public bool ClassicShown;
        public int InventoryTabOpens;
        private readonly UIPanel Screen = new() { Name = "screen" };

        public TradeRig()
        {
            Screen.SetBounds(new Rectangle(0, 0, 640, 480));
            Inventory = new HudFloatingWindow("movable_inventory_window", "Inventory", MainHudLayout.MovableInventorySize, true, MainHudLayout.MovableInventoryTitleClear);
            Content = new TradeWindowControl(State, () => "Angelique");
            Content.CancelRequested += () => Cancels.Add(1);
            Window.SetContent(Content);
            Screen.AddChild(Window);
            Screen.AddChild(Inventory);
            InventorySwitch = new MovableInventorySwitch(Windows, Inventory, false, null);
            Switch = new TradeWindowSwitch(State, Window, Content, InventorySwitch, () => ClassicShown = true, () => ClassicShown = false, () => InventoryTabOpens++, () => MainHud, HeldSlots.Contains);

            //the classic window hides itself when the exchange closes
            State.Closed += _ => ClassicShown = false;
        }

        public void Dispose()
        {
            Switch.Dispose();
            Screen.Dispose();
        }
    }

    //the player drags the items from the Inventory tab of a retail layout; a tab that the player picks later stays
    [Fact]
    public void ATradeOpensTheInventoryTabOfARetailLayoutOneTime()
    {
        using var rig = new TradeRig { MainHud = false };
        rig.State.Start(7, "Kedian");
        Assert.Equal(1, rig.InventoryTabOpens);

        rig.Switch.HudChanged();
        Assert.Equal(1, rig.InventoryTabOpens);

        rig.State.Close();
        rig.State.Start(8, "Kedian");
        Assert.Equal(2, rig.InventoryTabOpens);
    }

    [Fact]
    public void ATradeOfTheNewHudOpensTheInventoryTabAtTheChangeToARetailLayout()
    {
        using var rig = new TradeRig();
        rig.State.Start(7, "Kedian");
        Assert.Equal(0, rig.InventoryTabOpens);

        rig.MainHud = false;
        rig.Switch.HudChanged();
        Assert.Equal(1, rig.InventoryTabOpens);
    }

    //a hidden HUD shows when the other player accepts and waits; when the player accepted before, the trade just ends
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public void AnAcceptOfTheOtherPlayerNeedsAnAnswer(bool acceptedBefore, int expected)
    {
        using var rig = new TradeRig();
        var needed = 0;
        rig.Switch.AnswerNeeded += () => needed++;
        rig.State.Start(7, "Sabrael");

        if (acceptedBefore)
            Assert.True(rig.State.RequestAccept());

        rig.State.SetAccepted(true, null);

        Assert.Equal(expected, needed);
    }

    private TradeRig NewRig()
    {
        var rig = new TradeRig();
        Owned.Add(rig);

        return rig;
    }

    [Fact]
    public void AStartOpensTheWindowAtTheTopOfTheWorldWithTheInventoryUnderIt_AndTheCloseClosesBoth()
    {
        var rig = NewRig();

        rig.State.Start(7, "Sabrael");

        Assert.True(rig.Window.Visible);
        Assert.Equal(MainHudLayout.TradePlace(new Point(rig.Window.Width, rig.Window.Height)), new Point(rig.Window.X, rig.Window.Y));
        Assert.True(rig.Inventory.Visible);
        Assert.Equal(rig.Window.Bounds.Bottom + 4, rig.Inventory.Y);
        Assert.False(rig.ClassicShown);

        rig.State.Close();

        Assert.False(rig.Window.Visible);
        Assert.False(rig.Inventory.Visible);
        Assert.False(rig.ClassicShown);
    }

    [Fact]
    public void OnARetailLayoutTheClassicWindowShowsAndTheInventoryWaitsForTheNewHud()
    {
        var rig = NewRig();
        rig.MainHud = false;

        rig.State.Start(7, "Sabrael");

        Assert.True(rig.ClassicShown);
        Assert.False(rig.Inventory.Visible);

        //an accept in the classic window, then a switch to the new HUD: the Trade window shows it, and the inventory opens
        rig.State.RequestAccept();
        rig.MainHud = true;
        rig.Switch.HudChanged();

        Assert.False(rig.ClassicShown);
        Assert.True(rig.Window.Visible);
        Assert.False(rig.Content.AcceptEnabled);
        Assert.True(rig.Inventory.Visible);

        //and back: the classic window shows the trade again
        rig.MainHud = false;
        rig.Switch.HudChanged();

        Assert.True(rig.ClassicShown);
    }

    [Fact]
    public void TheInventoryOpensOneTimeInAnExchange()
    {
        var rig = NewRig();
        rig.State.Start(7, "Sabrael");

        //the player closes the inventory; switches of the HUD do not open it again
        rig.InventorySwitch.Close();
        rig.MainHud = false;
        rig.Switch.HudChanged();
        rig.MainHud = true;
        rig.Switch.HudChanged();

        Assert.False(rig.Inventory.Visible);

        //the next exchange opens it again
        rig.State.Close();
        rig.State.Start(8, "Kedian");

        Assert.True(rig.Inventory.Visible);
    }

    [Fact]
    public void EscapeCancelsAnOpenTradeOnlyOnTheNewHud_AndASecondEscapeSendsNothing()
    {
        var rig = NewRig();

        Assert.False(rig.Switch.Escape());

        rig.MainHud = false;
        rig.State.Start(7, "Sabrael");

        Assert.False(rig.Switch.Escape());
        Assert.Empty(rig.Cancels);

        rig.MainHud = true;

        Assert.True(rig.Switch.Escape());
        Assert.True(rig.Switch.Escape());
        Assert.Single(rig.Cancels);
        Assert.True(rig.State.IsCancelPending);
    }

    [Fact]
    public void ThePromptsShowOverTheWindowOfTheExchange()
    {
        var rig = NewRig();
        var classic = new Rectangle(100, 100, 300, 200);
        rig.State.Start(7, "Sabrael");

        Assert.Equal(rig.Window.ScreenBounds, rig.Switch.PromptArea(classic));

        rig.MainHud = false;

        Assert.Equal(classic, rig.Switch.PromptArea(classic));
    }

    [Fact]
    public void AnItemGoesOnlyWhileTheExchangeTakesOffersAndNoSwapHoldsItsSlot()
    {
        var rig = NewRig();

        Assert.False(rig.Switch.Offers(5));

        rig.State.Start(7, "Sabrael");
        rig.HeldSlots.Add(6);

        Assert.True(rig.Switch.Offers(5));
        Assert.False(rig.Switch.Offers(6));

        rig.State.RequestAccept();

        Assert.False(rig.Switch.Offers(5));

        rig.State.Start(8, "Kedian");
        rig.State.RequestCancel();

        Assert.False(rig.Switch.Offers(5));
    }

    // the movable inventory during a trade

    private (MovableInventorySwitch Switch, HudWindowHost Windows, HudFloatingWindow Window, List<string> Saves) NewSwitch(bool open = false, (int X, int Y)? place = null)
    {
        var screen = new UIPanel { Name = "screen" };
        screen.SetBounds(new Rectangle(0, 0, 640, 480));
        Owned.Add(screen);
        var windows = new HudWindowHost();
        var window = new HudFloatingWindow("movable_inventory_window", "Inventory", MainHudLayout.MovableInventorySize, true, MainHudLayout.MovableInventoryTitleClear);
        screen.AddChild(window);
        var inventorySwitch = new MovableInventorySwitch(windows, window, open, place);
        var saves = new List<string>();
        inventorySwitch.SettingsChanged += () => saves.Add($"{inventorySwitch.RemembersOpen} {inventorySwitch.Place}");

        return (inventorySwitch, windows, window, saves);
    }

    private static bool PanelOpen(HudWindowHost windows) => windows.PanelFor(HudWindows.Inventory).Visible;

    //the Trade window at its place, and the place of the movable inventory under it
    private static readonly Rectangle TradeBounds = TradeWindowBounds();
    private static readonly Point TradePlace = MainHudLayout.TradeInventoryPlace(
        TradeBounds,
        new Point(MainHudLayout.MovableInventorySize.X + 2 * HudFloatingWindow.PADDING, MainHudLayout.MovableInventorySize.Y + 2 * HudFloatingWindow.PADDING));

    private static Rectangle TradeWindowBounds()
    {
        var size = new Point(MainHudLayout.TradeSize.X + 2 * HudFloatingWindow.PADDING, MainHudLayout.TradeSize.Y + 2 * HudFloatingWindow.PADDING);

        return new Rectangle(MainHudLayout.TradePlace(size), size);
    }

    [Fact]
    public void ATradeClosesThePanelAndOpensTheWindowUnderTheTrade_AndItsEndPutsThePanelBack()
    {
        var (inventorySwitch, windows, window, saves) = NewSwitch();
        windows.Open(HudWindows.Inventory);

        inventorySwitch.OpenForTrade(TradeBounds);

        Assert.False(PanelOpen(windows));
        Assert.True(window.Visible);
        Assert.Equal(TradePlace, new Point(window.X, window.Y));
        Assert.True(inventorySwitch.HoldsForTrade);

        inventorySwitch.EndTrade();

        Assert.False(window.Visible);
        Assert.True(PanelOpen(windows));
        Assert.False(inventorySwitch.HoldsForTrade);

        //the trade changes no setting
        Assert.Empty(saves);
        Assert.False(inventorySwitch.RemembersOpen);
    }

    [Fact]
    public void AnOpenWindowMovesUnderTheTradeAndGoesBackToItsPlaceAfterIt()
    {
        var (inventorySwitch, _, window, saves) = NewSwitch(true, (20, 40));
        inventorySwitch.Restore();

        inventorySwitch.OpenForTrade(TradeBounds);

        Assert.Equal(TradePlace, new Point(window.X, window.Y));

        inventorySwitch.EndTrade();

        Assert.True(window.Visible);
        Assert.Equal(new Point(20, 40), new Point(window.X, window.Y));
        Assert.Empty(saves);
    }

    [Fact]
    public void AClosedInventoryClosesAgainAfterTheTrade()
    {
        var (inventorySwitch, windows, window, _) = NewSwitch();
        var hidden = 0;
        inventorySwitch.WindowHidden += () => hidden++;

        inventorySwitch.OpenForTrade(TradeBounds);
        inventorySwitch.EndTrade();

        Assert.False(window.Visible);
        Assert.False(PanelOpen(windows));
        Assert.Equal(1, hidden);

        //a second end puts nothing back
        inventorySwitch.EndTrade();

        Assert.Equal(1, hidden);
    }

    [Fact]
    public void AChangeOfThePlayerDuringTheTradeStaysAfterIt()
    {
        //X: the window stays closed
        var (closed, closedWindows, closedWindow, _) = NewSwitch();
        closedWindows.Open(HudWindows.Inventory);
        closed.OpenForTrade(TradeBounds);
        closed.Close();
        closed.EndTrade();

        Assert.False(closedWindow.Visible);
        Assert.False(PanelOpen(closedWindows));

        //dock: the panel stays open
        var (docked, dockedWindows, dockedWindow, _) = NewSwitch();
        docked.OpenForTrade(TradeBounds);
        docked.Dock();
        docked.EndTrade();

        Assert.False(dockedWindow.Visible);
        Assert.True(PanelOpen(dockedWindows));
    }

    [Fact]
    public void ASecondTradeOfAHoldKeepsTheStateBeforeTheFirst()
    {
        var (inventorySwitch, windows, window, _) = NewSwitch();
        windows.Open(HudWindows.Inventory);

        inventorySwitch.OpenForTrade(TradeBounds);
        inventorySwitch.OpenForTrade(TradeBounds);
        inventorySwitch.EndTrade();

        Assert.False(window.Visible);
        Assert.True(PanelOpen(windows));
    }
}
