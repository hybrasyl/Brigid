#region
using System.Reflection;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Controls.World.Popups.Dialog;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Brigid.Screens;
using Brigid.Systems;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-198 (cluster A phase 5): the Vault window of the new HUD. It shows the items of the withdraw list with the stored
///     count, as rows or as a grid of item slots, filters them by name, withdraws an item on a double click or a drag to the
///     inventory, deposits an inventory item dropped on it, and runs the gold deposit and withdraw from its title row.
/// </summary>
[Collection("FontEngine")]
public class VaultWindowTests : IDisposable
{
    private const int WIDTH = 298;
    private const int HEIGHT = 311;

    private readonly List<IDisposable> Owned = [];

    public VaultWindowTests() => FontEngine.Initialize(0);

    public void Dispose()
    {
        foreach (var owned in Owned)
            owned.Dispose();
    }

    private static MerchantStockEntry Entry(string name, uint count, string category = "")
        => new(name, null, count, category);

    private static readonly MerchantStockEntry[] Items =
    [
        Entry("Apple", 40, "Food"),
        Entry("Bread", 3, "Food"),
        Entry("Sword", 1, "Weapons"),
        Entry("Pebble", 120)
    ];

    private VaultWindowControl NewWindow(Func<MerchantOption, bool>? canRequest = null)
    {
        var window = new VaultWindowControl(canRequest ?? (_ => true));
        window.SetBounds(new Rectangle(6, 22, WIDTH, HEIGHT));
        Owned.Add(window);

        return window;
    }

    private static IconTexture? FakeIcon(int id) => new IconTexture(null!, id, 0);

    private (VaultWindowControl Window, HudPanel Panel) WithTitleButtons(Func<MerchantOption, bool>? canRequest = null)
    {
        var window = NewWindow(canRequest);
        var panel = new HudPanel(HudWindows.Vault);
        Owned.Add(panel);
        window.AddTitleButtons(panel);

        return (window, panel);
    }

    // the layout

    [Fact]
    public void TheVaultLayoutFitsTheContentWithNoOverlap()
    {
        var layout = MainHudLayout.VaultIn(WIDTH, HEIGHT);
        var content = new Rectangle(0, 0, WIDTH, HEIGHT);
        var browser = layout.Browser;
        Rectangle[] parts = [layout.Filter, layout.Gold, browser.CategoryList, browser.CategoryBar, browser.ItemList, browser.ItemBar];

        Assert.All(parts, part => Assert.True(content.Contains(part), part.ToString()));

        for (var i = 0; i < parts.Length; i++)
            for (var j = i + 1; j < parts.Length; j++)
                Assert.False(parts[i].Intersects(parts[j]), $"{parts[i]} and {parts[j]}");

        Assert.Equal(layout.Filter.Y, layout.Gold.Y);
        Assert.Equal(MainHudLayout.VAULT_GOLD_WIDTH, layout.Gold.Width);
        Assert.True(browser.CategoryHeader.Bottom <= browser.CategoryList.Y);
        Assert.True(layout.Filter.Bottom <= browser.CategoryHeader.Y);
    }

    [Fact]
    public void TheIconViewFitsItsSlotsInTheItemsPlace()
    {
        var browser = MainHudLayout.VaultIn(WIDTH, HEIGHT).Browser;
        var count = browser.IconColumns * browser.IconRowsShown;

        Assert.Equal(5, browser.IconColumns);
        Assert.Equal(8, browser.IconRowsShown);
        Assert.All(Enumerable.Range(0, count), i => Assert.True(browser.ItemList.Contains(browser.IconSlotAt(i)), i.ToString()));
    }

    // the items

    [Fact]
    public void TheWithdrawListShowsItsItemsWithTheStoredCount()
    {
        var window = NewWindow();

        window.ShowItems(Items);

        Assert.Equal(["Food", "Weapons", "Other"], window.Items.CategoryNames);
        Assert.Equal(["Apple", "Bread"], window.Items.ShownEntries.Select(entry => entry.Name));
        Assert.Equal("Apple", window.Items.Rows[0].NameShown);
        Assert.Equal("40", window.Items.Rows[0].CountShown);
        Assert.Equal(string.Empty, window.EmptyHintShown);
    }

    [Fact]
    public void TheFilterShowsOnlyTheMatchingItemsAndTheirCategories()
    {
        var window = NewWindow();
        window.ShowItems(Items);

        window.Filter.Text = "WOR";
        window.Update(new GameTime());

        Assert.Equal(["Weapons"], window.Items.CategoryNames);
        Assert.Equal(["Sword"], window.Items.ShownEntries.Select(entry => entry.Name));

        window.Filter.Text = "zzz";
        window.Update(new GameTime());

        Assert.Empty(window.Items.ShownEntries);
        Assert.Equal("No item matches.", window.EmptyHintShown);

        window.ClearFilter();

        Assert.Equal(3, window.Items.CategoryNames.Count);
        Assert.Equal(string.Empty, window.EmptyHintShown);
    }

    [Fact]
    public void TheFilterKeepsTheCategoryThatStillHasItems()
    {
        var window = NewWindow();
        window.ShowItems(Items);
        window.Items.SelectCategory(1);

        window.Filter.Text = "s";
        window.Update(new GameTime());

        Assert.Equal("Weapons", window.Items.SelectedCategory);
    }

    //a withdraw takes the row of a last item off at once, before the list comes again; a row with more items stays
    [Fact]
    public void AWithdrawOfTheLastItemTakesItsRowOffAtOnce()
    {
        var window = NewWindow();
        window.ShowItems([Entry("Sword", 1, "Weapons"), Entry("Apple", 40, "Food")]);

        window.TakeLast("Apple");
        window.TakeLast("Sword");

        Assert.Equal(["Apple"], window.Items.ShownEntries.Select(entry => entry.Name));
        Assert.Equal(string.Empty, window.EmptyHintShown);

        window.ShowItems([Entry("Sword", 1, "Weapons")]);
        window.TakeLast("Sword");

        Assert.Equal("The vault is empty.", window.EmptyHintShown);
    }

    [Fact]
    public void AnEmptyVaultSaysSoOnlyOnceItsListCame()
    {
        var window = NewWindow();

        window.ForgetItems();
        Assert.Equal(string.Empty, window.EmptyHintShown);

        window.ShowItems([]);
        Assert.Equal("The vault is empty.", window.EmptyHintShown);
    }

    [Fact]
    public void TheGoldLineIsEmptyUntilAServerSendsTheGold()
    {
        var window = NewWindow();

        window.ShowGold(null);
        Assert.Equal(string.Empty, window.GoldShown);

        window.ShowGold(1234567);
        Assert.Equal("1,234,567 G", window.GoldShown);
    }

    // the views

    [Fact]
    public void TheIconViewShowsTheItemsAsSlotsWithTheCount()
    {
        var window = NewWindow();
        window.ShowItems(Items);

        window.SetIconView(true);

        Assert.True(window.IconView);
        Assert.All(window.Items.Rows, row => Assert.False(row.Visible));
        Assert.Equal(["Apple", "Bread", null], window.Items.Slots.Take(3).Select(slot => slot.Entry?.Name));
        Assert.Equal("40", window.Items.Slots[0].CountShown);
        Assert.Equal(string.Empty, window.Items.Slots[2].CountShown);

        window.SetIconView(false);

        Assert.All(window.Items.Slots, slot => Assert.False(slot.Visible));
        Assert.True(window.Items.Rows[0].Visible);
    }

    [Fact]
    public void TheWheelMovesTheIconViewByOneLineOfSlots()
    {
        var window = NewWindow();
        window.ShowItems(Enumerable.Range(1, 60).Select(i => Entry($"Item {i:D2}", (uint)i, "Tools")).ToArray());
        window.SetIconView(true);

        window.OnMouseScroll(new MouseScrollEvent { Delta = -1, ScreenX = window.ScreenX + 200 });

        Assert.Equal("Item 06", window.Items.Slots[0].Entry?.Name);
    }

    //the list comes again between the two clicks of a double click (the refresh after the last withdraw): the same item
    //with a new count keeps the first click, also in a scrolled list; another item under the pointer does not
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public void AListAgainBetweenTheClicksKeepsTheClickOnTheSameItem(bool otherItem, int doubleClicks)
    {
        using var dispatcher = new InputDispatcher();
        var root = new UIPanel { Width = 640, Height = 480 };
        var window = NewWindow();
        root.AddChild(window);
        var entries = Enumerable.Range(1, 40).Select(i => Entry($"Item {i:D2}", (uint)i + 1, "Tools")).ToArray();
        var withdrawn = new List<string>();
        window.WithdrawRequested += withdrawn.Add;
        window.ShowItems(entries);
        window.OnMouseScroll(new MouseScrollEvent { Delta = -1, ScreenX = window.ScreenX + 200 });
        SetClipRects(root);
        var row = window.Items.Rows[2];
        var name = row.Entry!.Name;
        var (x, y) = (row.ScreenX + 20, row.ScreenY + 5);

        dispatcher.DispatchMouseButton(root, x, y, 0, KeyModifiers.None, MouseButton.Left, isPress: true);
        dispatcher.DispatchMouseButton(root, x, y, 0, KeyModifiers.None, MouseButton.Left, isPress: false);

        var again = entries.Select(entry => entry with { Count = entry.Count - 1 }).ToList();

        if (otherItem)
            again.RemoveAt(0);

        window.ShowItems(again, keepPlace: true);
        dispatcher.DispatchMouseButton(root, x, y, 100, KeyModifiers.None, MouseButton.Left, isPress: true);
        dispatcher.DispatchMouseButton(root, x, y, 100, KeyModifiers.None, MouseButton.Left, isPress: false);

        Assert.Equal(doubleClicks, withdrawn.Count);

        if (doubleClicks > 0)
            Assert.Equal([name], withdrawn);
    }

    //a hit test reads the clip rectangle, which a draw sets: set it on the whole tree
    private static void SetClipRects(UIElement element)
    {
        typeof(UIElement).GetMethod("UpdateClipRect", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(element, null);

        if (element is UIPanel panel)
            foreach (var child in panel.Children)
                SetClipRects(child);
    }

    [Fact]
    public void TheViewButtonChangesTheViewAndShowsTheOtherView()
    {
        var (window, _) = WithTitleButtons();
        var view = window.ViewTitleButton!;
        var kept = new List<bool>();
        window.ViewChanged += kept.Add;

        Assert.Equal(ThemeRoles.IconPanelViewIcons, view.Role);

        view.OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.True(window.IconView);
        Assert.Equal([true], kept);
        Assert.Equal(ThemeRoles.IconPanelViewList, view.Role);
    }

    // the requests

    [Fact]
    public void ADoubleClickOnARowOrASlotWithdrawsTheItem()
    {
        var window = NewWindow();
        var withdrawn = new List<string>();
        window.WithdrawRequested += withdrawn.Add;
        window.ShowItems(Items);

        MerchantWindowTests.DoubleClick(window.Items.Rows[1]);
        window.SetIconView(true);
        MerchantWindowTests.DoubleClick(window.Items.Slots[0]);

        Assert.Equal(["Bread", "Apple"], withdrawn);
    }

    [Fact]
    public void ADragOfARowOrASlotCarriesTheItemName()
    {
        var window = NewWindow();
        window.ShowItems(Items.Select((entry, i) => entry with { Icon = i == 1 ? FakeIcon(1) : null }).ToArray());

        var fromRow = new DragStartEvent { Button = MouseButton.Left };
        window.Items.Rows[0].OnDragStart(fromRow);
        window.SetIconView(true);
        var fromSlot = new DragStartEvent { Button = MouseButton.Left };
        window.Items.Slots[1].OnDragStart(fromSlot);
        var fromEmpty = new DragStartEvent { Button = MouseButton.Left };
        window.Items.Slots[2].OnDragStart(fromEmpty);

        Assert.Equal("Apple", Assert.IsType<StockDragPayload>(fromRow.Payload).Name);
        Assert.Equal("Bread", Assert.IsType<StockDragPayload>(fromSlot.Payload).Name);
        Assert.Null(fromEmpty.Payload);
    }

    [Fact]
    public void TheMerchantStockDoesNotDrag()
    {
        var merchant = new MerchantWindowControl(_ => true);
        merchant.SetBounds(new Rectangle(6, 22, WIDTH, HEIGHT));
        Owned.Add(merchant);
        merchant.ShowBuy(Items);

        var drag = new DragStartEvent { Button = MouseButton.Left };
        merchant.Items.Rows[0].OnDragStart(drag);

        Assert.Null(drag.Payload);
    }

    [Fact]
    public void AnInventoryItemDroppedOnTheWindowDeposits()
    {
        var window = NewWindow();
        var deposited = new List<byte>();
        window.DepositRequested += deposited.Add;
        window.ShowItems(Items);

        var onWindow = new DragDropEvent { Payload = new ItemDragPayload(7, null) };
        window.OnDragDrop(onWindow);
        var onRow = new DragDropEvent { Payload = new ItemDragPayload(9, null) };
        window.Items.Rows[0].OnDragDrop(onRow);
        window.OnDragDrop(new DragDropEvent { Payload = new GoldDragPayload() });

        Assert.True(onWindow.Handled);
        Assert.False(onRow.Handled);
        Assert.Equal([7], deposited);
    }

    [Fact]
    public void AVaultItemDroppedOnTheInventoryWindowIsWithdrawn()
    {
        var inventory = new InventoryWindowControl(new Inventory(), new PlayerAttributes(), static (sprite, color) => new IconTexture(null!, sprite, (int)color));
        inventory.SetBounds(new Rectangle(0, 0, WIDTH, HEIGHT));
        Owned.Add(inventory);
        var dropped = new List<string>();
        inventory.StockDropped += dropped.Add;

        var drop = new DragDropEvent { Payload = new StockDragPayload("Apple", null) };
        inventory.OnDragDrop(drop);
        var onSlot = new DragDropEvent { Payload = new StockDragPayload("Sword", null) };
        inventory.SlotControls[0].OnDragDrop(onSlot);

        Assert.True(drop.Handled);
        Assert.False(onSlot.Handled);
        Assert.Equal(["Apple"], dropped);
        Assert.Equal(WorldScreen.RootDrop.Ends, WorldScreen.RootDropOf(new StockDragPayload("Apple", null)));
    }

    [Fact]
    public void TheGoldButtonsAskForTheGoldAndGreyOutWhenTheNpcDoesNotOfferIt()
    {
        var offered = new HashSet<MerchantOption> { MerchantOption.WithdrawGold };
        var (window, _) = WithTitleButtons(offered.Contains);
        var deposit = window.DepositTitleButton!;
        var withdraw = window.WithdrawTitleButton!;
        var asked = new List<MerchantOption>();
        window.GoldRequested += asked.Add;

        window.Update(new GameTime());

        Assert.False(deposit.Enabled);
        Assert.True(withdraw.Enabled);

        withdraw.OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.Equal([MerchantOption.WithdrawGold], asked);
    }

    [Fact]
    public void TheTitleRowHasWDAndIFromTheRight()
    {
        var (window, _) = WithTitleButtons();

        Assert.True(window.WithdrawTitleButton!.X > window.DepositTitleButton!.X);
        Assert.True(window.DepositTitleButton.X > window.ViewTitleButton!.X);
    }

    [Fact]
    public void EveryPanelIconHasItsBuiltInArt()
        => Assert.All(
            [ThemeRoles.IconPanelViewIcons, ThemeRoles.IconPanelViewList, ThemeRoles.IconPanelDepositGold, ThemeRoles.IconPanelWithdrawGold],
            role => Assert.True(BuiltInArt.Has(role), role));
}

/// <summary>
///     BRIG-198: the filter of the Vault window, through the real dispatcher. Enter and Escape end the typing and keep the
///     text, and go no further (Escape would close the panels, and Enter would focus the chat); a press outside the
///     filter ends the typing.
/// </summary>
[Collection("UITextBoxFocus")]
public sealed class VaultFilterFocusTests : IDisposable
{
    private readonly InputDispatcher Dispatcher = new();
    private readonly KeyRoot Root = new() { Width = 640, Height = 480 };
    private readonly VaultWindowControl Window;

    private List<Keys> ReachedRoot => Root.Received;

    //the root of the world screen, which closes the panels on Escape: it records each key that reaches it
    private sealed class KeyRoot : UIPanel
    {
        public List<Keys> Received { get; } = [];

        public override void OnKeyDown(KeyDownEvent e)
        {
            Received.Add(e.Key);
            e.Handled = true;
        }
    }

    public VaultFilterFocusTests()
    {
        FontEngine.Initialize(0);
        Window = new VaultWindowControl(_ => true);
        Window.SetBounds(new Rectangle(6, 22, 298, 311));
        Root.AddChild(Window);

        //a hit test reads the clip rectangle, which a draw sets: set it down the filter's chain
        var clip = typeof(UIElement).GetMethod("UpdateClipRect", BindingFlags.NonPublic | BindingFlags.Instance)!;

        foreach (UIElement element in new UIElement[] { Root, Window, Window.Filter.Parent!, Window.Filter })
            clip.Invoke(element, null);
    }

    public void Dispose()
    {
        Window.Filter.IsFocused = false;
        Dispatcher.Dispose();
        Root.Dispose();
    }

    [Theory]
    [InlineData(Keys.Enter)]
    [InlineData(Keys.Escape)]
    public void EnterOrEscapeEndsTheTypingAndGoesNoFurther(Keys key)
    {
        Window.Filter.IsFocused = true;
        Window.Filter.Text = "app";
        Assert.Same(Window.Filter, Dispatcher.ExplicitFocus);

        Dispatcher.DispatchKeyboardEvent(Root, new KeyDownEvent { Key = key });

        Assert.False(Window.Filter.IsFocused);
        Assert.Equal("app", Window.Filter.Text);
        Assert.Empty(ReachedRoot);
    }

    [Fact]
    public void WithNoFocusEscapeReachesTheRoot()
    {
        Dispatcher.DispatchKeyboardEvent(Root, new KeyDownEvent { Key = Keys.Escape });

        Assert.Equal([Keys.Escape], ReachedRoot);
    }

    [Fact]
    public void APressOutsideTheFilterEndsTheTypingSoThePressIsNotBlocked()
    {
        Window.Filter.IsFocused = true;
        var row = Window.Items.Rows[0];
        var x = row.ScreenX + 4;
        var y = row.ScreenY + 4;

        //the field blocks no mouse outside it (BRIG-155: the hover and the tooltips stay while the player types)
        Assert.False(Dispatcher.IsMouseBlocked(x, y));

        Dispatcher.EndTypingOnPressOutside(x, y);

        Assert.False(Window.Filter.IsFocused);
        Assert.False(Dispatcher.IsMouseBlocked(x, y));
    }

    [Fact]
    public void APressOnTheFilterKeepsTheTyping()
    {
        Window.Filter.IsFocused = true;

        Dispatcher.EndTypingOnPressOutside(Window.Filter.ScreenX + 2, Window.Filter.ScreenY + 2);

        Assert.True(Window.Filter.IsFocused);
    }

    [Fact]
    public void TheCloseEndsTheTyping()
    {
        Window.Filter.IsFocused = true;

        Window.EndTyping();

        Assert.False(Window.Filter.IsFocused);
    }
}
