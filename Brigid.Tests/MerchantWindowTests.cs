#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Controls.World.Popups.Dialog;
using Brigid.Data.Models;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Brigid.Systems;
using Chaos.DarkAges.Definitions;
using DALib.Networking.Packets.Server;
using Microsoft.Xna.Framework;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-198 (cluster A phase 4): the Merchant window of the new HUD. The stock of a shop list reads the same for the
///     classic shop panel and the new window (<see cref="MerchantStock" />); the window shows the categories and the stock
///     rows of the selected category, buys on a double click, sells an inventory item dropped on it, greys out a tab whose
///     list the NPC does not offer, and shows the empty Sell grid with its line.
/// </summary>
[Collection("FontEngine")]
public class MerchantWindowTests : IDisposable
{
    private readonly List<IDisposable> Owned = [];

    public MerchantWindowTests() => FontEngine.Initialize(0);

    public void Dispose()
    {
        foreach (var owned in Owned)
            owned.Dispose();
    }

    private static MerchantStockEntry Entry(string name, uint price, string category = "")
        => new(name, null, price, category);

    private static readonly MerchantStockEntry[] Stock =
    [
        Entry("Apple", 5, "Food"),
        Entry("Bread", 12, "Food"),
        Entry("Sword", 1500, "Weapons"),
        Entry("Pebble", 1)
    ];

    private MerchantWindowControl NewWindow(Func<MerchantListKind, bool>? canShow = null)
    {
        var window = new MerchantWindowControl(canShow ?? (_ => true));
        window.SetBounds(new Rectangle(6, 22, 298, 311));
        Owned.Add(window);

        return window;
    }

    // the stock

    [Fact]
    public void TheStockReadsTheListAndTheMetafile()
    {
        var menu = new ItemListMenu
        {
            PursuitId = 0xFF11,
            Items = [new NpcMenuItem(100, 2, 50, "Apple", string.Empty), new NpcMenuItem(200, 0, 1500, "Sword", string.Empty)]
        };

        var entries = MerchantStock.Build(
            menu,
            (sprite, color) => new IconTexture(null!, sprite, (int)color),
            _ => new Dictionary<string, ItemMetadataEntry>(StringComparer.OrdinalIgnoreCase)
            {
                ["Sword"] = new() { Name = "Sword", Category = "Weapons", Level = 10, Class = 1, Weight = 4, Description = "Sharp." }
            });

        Assert.Equal(["Apple", "Sword"], entries.Select(entry => entry.Name));
        Assert.Equal([50, 1500], entries.Select(entry => entry.Count));
        Assert.Equal(100, entries[0].Icon?.OffsetX);
        Assert.Equal(2, entries[0].Icon?.OffsetY);
        Assert.Equal(string.Empty, entries[0].Category);
        Assert.Equal("Weapons", entries[1].Category);
        Assert.Equal(10, entries[1].Level);
    }

    [Fact]
    public void TheCategoriesSortByNameWithOtherLast()
        => Assert.Equal(["Food", "Weapons", MerchantStock.OTHER], MerchantStock.Categories(Stock));

    [Fact]
    public void TheTooltipNamesTheClassTheLevelTheWeightAndTheDescription()
    {
        var entry = new MerchantStockEntry("Robe", null, 10, "Armor", "Warm.", Level: 0, Class: 0, Weight: 3);

        var lines = MerchantStock.TooltipLines(entry).Select(line => line.Text).ToList();

        Assert.Equal(["Robe", "Class: all class", "Level: no limit", "Weight: 3", "Description:", "Warm."], lines);
    }

    // the window

    [Fact]
    public void ABuyListShowsTheCategoriesAndTheStockOfTheFirst()
    {
        var window = NewWindow();

        window.ShowBuy(Stock);

        Assert.Equal(MerchantListKind.Buy, window.ShownTab);
        Assert.Equal(["Food", "Weapons", MerchantStock.OTHER], window.Items.CategoryNames);
        Assert.Equal("Food", window.Items.SelectedCategory);
        Assert.Equal(["Apple", "Bread"], window.Items.ShownEntries.Select(entry => entry.Name));
        Assert.Equal("Apple", window.Items.Rows[0].NameShown);
        Assert.Equal("5", window.Items.Rows[0].CountShown);
        Assert.False(window.Items.Rows[2].Visible);
        Assert.True(window.Items.CategoryTabs[0].IsSelected);
    }

    [Fact]
    public void ACategoryShowsItsStock()
    {
        var window = NewWindow();
        window.ShowBuy(Stock);

        window.Items.CategoryTabs[2].OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.Equal(MerchantStock.OTHER, window.Items.SelectedCategory);
        Assert.Equal(["Pebble"], window.Items.ShownEntries.Select(entry => entry.Name));
    }

    [Fact]
    public void APriceShowsWithSeparators()
    {
        var window = NewWindow();
        window.ShowBuy(Stock);

        window.Items.SelectCategory(1);

        Assert.Equal("1,500", window.Items.Rows[0].CountShown);
    }

    [Fact]
    public void ADoubleClickOnARowBuysIt()
    {
        var window = NewWindow();
        var bought = new List<string>();
        window.BuyRequested += bought.Add;
        window.ShowBuy(Stock);

        DoubleClick(window.Items.Rows[1]);

        Assert.Equal(["Bread"], bought);
    }

    //a price is unsigned on the wire: a price above the largest int shows in full, not as 0
    [Fact]
    public void APriceAboveTheLargestIntShowsInFull()
    {
        var window = NewWindow();

        window.ShowBuy([Entry("Crown", 3_000_000_000, "Treasure")]);

        Assert.Equal("3,000,000,000", window.Items.Rows[0].CountShown);
    }

    //a double click of the left button on a row or a slot (InputDispatcher ends a double click whose row changed between
    //the clicks: DoubleClickTests)
    internal static void DoubleClick(Brigid.Controls.Components.UIElement element)
        => element.OnDoubleClick(new DoubleClickEvent { Button = MouseButton.Left });

    [Fact]
    public void AnItemOfTheInventoryDroppedOnTheWindowOrASoldSlotSellsIt()
    {
        var window = NewWindow();
        var sold = new List<byte>();
        window.SellRequested += sold.Add;

        window.ShowSell();
        var onWindow = new DragDropEvent { Payload = new ItemDragPayload(7, null) };
        window.OnDragDrop(onWindow);
        //a drop on a slot passes on to the window, as the dispatcher bubbles it
        var slot = window.Children.OfType<MerchantSoldSlot>().First();
        var onSlot = new DragDropEvent { Payload = new ItemDragPayload(9, null) };
        slot.OnDragDrop(onSlot);

        Assert.False(onSlot.Handled);

        window.OnDragDrop(onSlot);

        Assert.True(onWindow.Handled);
        Assert.Equal([7, 9], sold);
    }

    //an item moved by mistake over the Buy tab is not offered for sale
    [Fact]
    public void ADropOnTheBuyTabSellsNothing()
    {
        var window = NewWindow();
        var sold = new List<byte>();
        window.SellRequested += sold.Add;
        window.ShowBuy(Stock);

        var drop = new DragDropEvent { Payload = new ItemDragPayload(7, null) };
        window.OnDragDrop(drop);

        Assert.Empty(sold);
        Assert.False(drop.Handled);
    }

    [Fact]
    public void ADropOfAnythingElseSellsNothing()
    {
        var window = NewWindow();
        var sold = new List<byte>();
        window.SellRequested += sold.Add;

        window.OnDragDrop(new DragDropEvent { Payload = new GoldDragPayload() });

        Assert.Empty(sold);
    }

    [Fact]
    public void ASellListShowsTheSellTabWithItsLine()
    {
        var window = NewWindow();
        window.ShowBuy(Stock);

        window.ShowSell();

        Assert.Equal(MerchantListKind.Sell, window.ShownTab);
        Assert.Equal(1, window.TabStrip.SelectedIndex);
        Assert.False(window.Children.OfType<StockBrowser>().Single().Visible);
        Assert.True(window.Children.Single(child => child.Name == "sell_hint").Visible);
        Assert.All(window.Children.OfType<MerchantSoldSlot>(), slot => Assert.True(slot.Visible));
    }

    //a tab asks for its list; the tab changes only when the list comes
    [Fact]
    public void ATabAsksForItsListAndWaitsForIt()
    {
        var window = NewWindow();
        var asked = new List<MerchantListKind>();
        window.TabRequested += asked.Add;
        window.ShowBuy(Stock);

        window.TabStrip.Children.OfType<SelectableTab>().Last().OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.Equal([MerchantListKind.Sell], asked);
        Assert.Equal(MerchantListKind.Buy, window.ShownTab);
    }

    [Fact]
    public void ATabWhoseListTheNpcDoesNotOfferIsGreyedOut()
    {
        var window = NewWindow(kind => kind != MerchantListKind.Sell);
        window.ShowBuy(Stock);

        window.Update(new GameTime());

        Assert.True(window.TabStrip.IsTabEnabled(0));
        Assert.False(window.TabStrip.IsTabEnabled(1));
    }

    //the tab that shows stays enabled, also while the NPC offers no option for it now (a request waits)
    [Fact]
    public void TheTabThatShowsStaysEnabled()
    {
        var window = NewWindow(_ => false);
        window.ShowSell();

        window.Update(new GameTime());

        Assert.True(window.TabStrip.IsTabEnabled(1));
        Assert.False(window.TabStrip.IsTabEnabled(0));
    }

    [Fact]
    //the rows move under the pointer (a wheel turn, the same list again after a buy): the tooltip shows the entry that the
    //row under the pointer shows now, and a hide of the window ends it
    public void ThePointerOnARowRaisesTheHoverAndTheHoverFollowsTheRows()
    {
        var window = NewWindow();
        var many = Enumerable.Range(1, 30).Select(i => Entry($"Item {i}", (uint)i, "Food")).ToArray();
        var hovers = new List<string?>();
        window.HoverChanged += entry => hovers.Add(entry?.Name);
        window.ShowBuy(many);

        window.Items.Rows[0].OnMouseEnter();
        window.OnMouseScroll(new MouseScrollEvent { Delta = -1, ScreenX = window.ScreenX + 200 });

        Assert.Equal(["Item 1", "Item 2"], hovers);
        Assert.Equal("Item 2", window.Items.Rows[0].NameShown);

        window.ShowBuy(many, keepPlace: true);

        Assert.Equal("Item 2", hovers[^1]);

        window.Visible = false;
        window.Visible = true;
        window.ShowBuy(many);

        Assert.Null(hovers[^1]);
    }

    //the buy list again after a buy keeps the category and the row that showed; a new list starts at the first
    [Fact]
    public void TheSameBuyListAgainKeepsItsPlace()
    {
        var window = NewWindow();
        var many = Enumerable.Range(1, 30).Select(i => Entry($"Item {i}", (uint)i, "Tools")).Concat([Entry("Apple", 5, "Food")]).ToArray();
        window.ShowBuy(many);
        window.Items.SelectCategory(1);
        window.OnMouseScroll(new MouseScrollEvent { Delta = -1, ScreenX = window.ScreenX + 200 });

        window.ShowBuy(many, keepPlace: true);

        Assert.Equal("Tools", window.Items.SelectedCategory);
        Assert.Equal("Item 2", window.Items.Rows[0].NameShown);

        window.ShowBuy(many);

        Assert.Equal("Food", window.Items.SelectedCategory);
    }

    //the wheel moves the list under the pointer: over the category column it moves the categories
    [Fact]
    public void TheWheelOverTheCategoriesMovesTheCategories()
    {
        var window = NewWindow();
        var many = Enumerable.Range(1, 20).Select(i => Entry($"Item {i}", (uint)i, $"Category {i:D2}")).ToArray();
        window.ShowBuy(many);

        window.OnMouseScroll(new MouseScrollEvent { Delta = -1, ScreenX = window.ScreenX + 10 });

        Assert.False(window.Items.CategoryTabs[0].IsSelected);
        Assert.Equal("Item 1", window.Items.Rows[0].NameShown);
    }

    //the categories scroll by their own rows, which are higher than the rows of the stock
    [Theory]
    [InlineData(16)]
    [InlineData(20)]
    public void TheLastCategoryShowsAtTheEndOfTheScroll(int count)
    {
        var window = NewWindow();
        window.ShowBuy(Enumerable.Range(1, count).Select(i => Entry($"Item {i}", (uint)i, $"Category {i:D2}")).ToArray());

        for (var i = 0; i < count; i++)
            window.OnMouseScroll(new MouseScrollEvent { Delta = -1, ScreenX = window.ScreenX + 10 });

        var last = window.Items.CategoryTabs.Last(tab => tab.Visible);
        Assert.Equal($"Category {count:D2}", last.Children.OfType<UILabel>().Single().Text);
        Assert.True(last.ScreenY + last.Height <= window.ScreenY + window.Height);
    }

    //a greyed-out tab shows its label in the disabled colour, not only a refused click
    [Fact]
    public void AGreyedOutTabShowsTheDisabledColour()
    {
        var tab = new SelectableTab("Sell", 56, ButtonTier.Small);
        Owned.Add(tab);

        tab.SetEnabled(false);

        Assert.Equal(ThemeRoles.TextDisabled, tab.LabelRole);

        tab.SetEnabled(true);

        Assert.Equal(ThemeRoles.Text, tab.LabelRole);
    }

    // the routes

    [Theory]
    [InlineData(true, MerchantListKind.Buy, NpcMenuWindow.Merchant)]
    [InlineData(true, MerchantListKind.Sell, NpcMenuWindow.Merchant)]
    [InlineData(true, MerchantListKind.Withdraw, NpcMenuWindow.Vault)]
    [InlineData(true, MerchantListKind.Deposit, NpcMenuWindow.Vault)]
    [InlineData(true, MerchantListKind.LearnSkill, NpcMenuWindow.NpcList)]
    [InlineData(true, MerchantListKind.Repair, NpcMenuWindow.NpcList)]
    [InlineData(true, MerchantListKind.Other, NpcMenuWindow.NpcList)]
    [InlineData(true, null, NpcMenuWindow.Session)]
    [InlineData(false, MerchantListKind.Buy, NpcMenuWindow.Session)]
    [InlineData(false, MerchantListKind.Withdraw, NpcMenuWindow.Session)]
    public void AListShowsInItsWindowOnlyOnTheNewHud(bool newHud, MerchantListKind? listShown, NpcMenuWindow window)
        => Assert.Equal(window, NpcMenuRoute.WindowFor(newHud, listShown));

    [Theory]
    [InlineData(true, MerchantListKind.Sell, false, InventoryDoubleClick.Sell)]
    [InlineData(true, MerchantListKind.Buy, false, InventoryDoubleClick.Use)]
    [InlineData(false, MerchantListKind.Sell, false, InventoryDoubleClick.Use)]
    [InlineData(false, MerchantListKind.Buy, true, InventoryDoubleClick.Deposit)]
    [InlineData(false, MerchantListKind.Sell, true, InventoryDoubleClick.Deposit)]
    public void ADoubleClickOffersTheItemOnlyWhileTheSellTabOrTheVaultShows(
        bool merchantOpen,
        MerchantListKind tab,
        bool vaultOpen,
        InventoryDoubleClick result)
        => Assert.Equal(result, NpcMenuRoute.DoubleClickOf(merchantOpen, tab, vaultOpen));

    [Theory]
    [InlineData("Apple", "Apple", false, true)]
    [InlineData("Apple", "Sword", false, false)]
    [InlineData("Apple", null, false, false)]
    [InlineData("Apple", "Apple", true, false)]
    [InlineData(null, "Apple", false, true)]
    [InlineData(null, null, true, false)]
    public void APickBySlotGoesOnlyWhenItsSlotHoldsTheSameItemAndNoMoveWaits(string? picked, string? now, bool moveWaits, bool goes)
        => Assert.Equal(goes, NpcMenuRoute.PickStillFits(picked, now, moveWaits));

    // the layout and the hooks

    [Fact]
    public void TheMerchantLayoutFitsTheContentWithNoOverlap()
    {
        var layout = MainHudLayout.MerchantIn(298, 311);

        Assert.True(layout.BuyTab.Right < layout.SellTab.X);
        Assert.True(layout.Browser.CategoryList.Right <= layout.Browser.CategoryBar.X);
        Assert.True(layout.Browser.CategoryBar.Right <= layout.Browser.ItemList.X);
        Assert.True(layout.Browser.ItemList.Right <= layout.Browser.ItemBar.X);
        Assert.Equal(298, layout.Browser.ItemBar.Right);
        Assert.True(layout.Browser.CategoryHeader.Bottom <= layout.Browser.CategoryList.Y);
        Assert.Equal(311, layout.Browser.CategoryList.Bottom);
        Assert.Equal(16, layout.Browser.RowsShown);
        Assert.True(layout.SoldSlotAt(layout.SoldRows * MainHudLayout.MERCHANT_SOLD_COLUMNS - 1).Bottom <= 311);
        Assert.True(layout.SoldSlotAt(MainHudLayout.MERCHANT_SOLD_COLUMNS - 1).Right <= 298);
    }

    [Fact]
    public void TheMerchantIsACompactPanelWithNoButton()
    {
        Assert.Equal(HudPanelSize.Compact, HudWindows.Merchant.Panel);
        Assert.Contains(HudWindows.Merchant, HudWindows.Unlisted);
        Assert.DoesNotContain(HudWindows.Merchant, HudWindows.All);
    }

    [Fact]
    public void APanelShowsTheTitleThatItIsGiven()
    {
        var panel = new HudPanel(HudWindows.Merchant);
        Owned.Add(panel);

        panel.SetTitle("Ailsa the Grocer");

        Assert.Equal("Ailsa the Grocer", ((UILabel)panel.Children.Single(child => child.Name == "title")).Text);
    }
}
