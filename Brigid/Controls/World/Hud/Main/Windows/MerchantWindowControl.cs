#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Popups.Dialog;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Brigid.Systems;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>
///     The content of the Merchant window of the new HUD (BRIG-198, D48), a compact panel beside the Inventory panel. Two
///     tabs, Buy and Sell. A tab click asks for its list (<see cref="TabRequested" />), and the tab changes when the list
///     comes (<see cref="ShowBuy" />, <see cref="ShowSell" />); a tab whose list the NPC does not offer is greyed out.
///     Buy: the stock in a <see cref="StockBrowser" />, with the price of each item; a double click on a row buys it
///     (<see cref="BuyRequested" />), and the pointer on a row raises <see cref="HoverChanged" /> for the item tooltip. Sell:
///     the grid of the items that the player sold to the merchant, empty until the server sends the buyback list (HS-1537),
///     with a line that says so. An item of the inventory dropped on the Sell tab sells it (<see cref="SellRequested" />); a
///     drop on the Buy tab does nothing, so an item moved by mistake is not offered for sale.
/// </summary>
internal sealed class MerchantWindowControl : HudWindowContent
{
    private readonly Func<MerchantListKind, bool> CanShow;
    private readonly TabStrip Tabs;
    private readonly StockBrowser Browser = new("Stock", "stock", draggable: false, iconView: false);
    private readonly UILabel SoldHeader;
    private readonly UILabel SellHint;
    private readonly List<MerchantSoldSlot> SoldSlots = [];

    /// <param name="canShow">True when the NPC offers the list of a tab now (<see cref="MerchantFlow.CanShow" />).</param>
    public MerchantWindowControl(Func<MerchantListKind, bool> canShow)
    {
        Name = "merchant_window";
        CanShow = canShow;

        Tabs = new TabStrip(["Buy", "Sell"], MainHudLayout.MERCHANT_TAB_WIDTH, MainHudLayout.MERCHANT_TAB_HEIGHT) { Name = "tabs" };
        Tabs.TabClicked += index => TabRequested?.Invoke(index == 0 ? MerchantListKind.Buy : MerchantListKind.Sell);
        AddChild(Tabs);

        Browser.Picked += entry => BuyRequested?.Invoke(entry.Name);
        Browser.HoverChanged += entry => HoverChanged?.Invoke(entry);
        AddChild(Browser);

        SoldHeader = AddLabel("sold_header", "Sold to this merchant", ThemeRoles.TextTitle);
        SellHint = AddLabel("sell_hint", "Drop an item here to sell it.", ThemeRoles.TextDisabled, HorizontalAlignment.Center);

        ShowView(MerchantListKind.Buy);
    }

    /// <summary>A tab: the world screen asks the NPC for its list.</summary>
    public event Action<MerchantListKind>? TabRequested;

    /// <summary>A double click on a stock row: the world screen buys the item of that name.</summary>
    public event Action<string>? BuyRequested;

    /// <summary>An item of the inventory dropped on the window: the world screen sells the item of that slot.</summary>
    public event Action<byte>? SellRequested;

    /// <summary>The pointer is on a stock row, or on none (null): the world screen shows or hides the item tooltip.</summary>
    public event Action<MerchantStockEntry?>? HoverChanged;

    /// <summary>The tab that shows: Buy or Sell.</summary>
    public MerchantListKind ShownTab { get; private set; } = MerchantListKind.Buy;

    /// <summary>The entry under the pointer, or null.</summary>
    public MerchantStockEntry? HoveredEntry => Browser.HoveredEntry;

    internal IReadOnlyList<string> CategoryNames => Browser.CategoryNames;

    internal string SelectedCategory => Browser.SelectedCategory;

    /// <summary>The entries of the selected category, in their order.</summary>
    internal IEnumerable<MerchantStockEntry> ShownEntries => Browser.ShownEntries;

    internal IReadOnlyList<StockRow> Rows => Browser.Rows;

    internal IReadOnlyList<SelectableTab> CategoryTabs => Browser.CategoryTabs;

    internal TabStrip TabStrip => Tabs;

    /// <summary>
    ///     The Buy list came: the stock shows in the Buy tab, with the first category selected. With
    ///     <paramref name="keepPlace" /> (the same list again, after a buy) the category and the row that showed stay, when
    ///     the new list still has that category.
    /// </summary>
    public void ShowBuy(IReadOnlyList<MerchantStockEntry> entries, bool keepPlace = false)
    {
        Browser.Show(entries, keepPlace);
        ShowView(MerchantListKind.Buy);
    }

    /// <summary>The Sell list came: the Sell tab shows.</summary>
    public void ShowSell() => ShowView(MerchantListKind.Sell);

    /// <summary>Selects a category of the Buy tab; its stock shows from the first row.</summary>
    public void SelectCategory(int index) => Browser.SelectCategory(index);

    /// <summary>The pointer is no longer on a row: the window closed under it.</summary>
    public void ClearHover() => Browser.ClearHover();

    //an item of the inventory dropped on the Sell tab, on its background or on a sold slot, sells it
    public override void OnDragDrop(DragDropEvent e)
    {
        if ((ShownTab != MerchantListKind.Sell) || (e.Payload is not ItemDragPayload item))
            return;

        SellRequested?.Invoke(item.Slot);
        e.Handled = true;
    }

    //the wheel moves the list under the pointer: the categories or the stock
    public override void OnMouseScroll(MouseScrollEvent e)
    {
        if (!e.Handled && Browser.Wheel(e.ScreenX, e.Delta))
            e.Handled = true;

        base.OnMouseScroll(e);
    }

    public override void Update(GameTime gameTime)
    {
        //a tab whose list the NPC does not offer now is greyed out; the tab that shows stays as it is
        for (var i = 0; i < 2; i++)
        {
            var kind = i == 0 ? MerchantListKind.Buy : MerchantListKind.Sell;
            Tabs.SetTabEnabled(i, (kind == ShownTab) || CanShow(kind));
        }

        base.Update(gameTime);
    }

    protected override void LayOut(int width, int height)
    {
        var layout = MainHudLayout.MerchantIn(width, height);

        Place(Tabs, layout.BuyTab);
        Browser.Place(layout.Browser);
        SoldHeader.SetBounds(layout.SoldHeader);
        SellHint.SetBounds(layout.SellHint);

        while (SoldSlots.Count < layout.SoldRows * MainHudLayout.MERCHANT_SOLD_COLUMNS)
        {
            var slot = new MerchantSoldSlot { Name = $"sold_{SoldSlots.Count}" };
            slot.Dropped += item => SellRequested?.Invoke(item);
            SoldSlots.Add(slot);
            AddChild(slot);
        }

        for (var i = 0; i < SoldSlots.Count; i++)
            SoldSlots[i].SetBounds(layout.SoldSlotAt(i));

        ShowView(ShownTab);
    }

    //the tab that shows and the parts of its view
    private void ShowView(MerchantListKind tab)
    {
        ShownTab = tab;
        Tabs.SetSelected(tab == MerchantListKind.Buy ? 0 : 1);

        var buy = tab == MerchantListKind.Buy;
        Browser.Visible = buy;
        SoldHeader.Visible = !buy;
        SellHint.Visible = !buy;

        foreach (var slot in SoldSlots)
            slot.Visible = !buy;

        if (!buy)
            Browser.ClearHover();
    }

    private UILabel AddLabel(string name, string text, string role, HorizontalAlignment alignment = HorizontalAlignment.Left)
    {
        var label = HudText.Label(name, role, alignment);
        label.Text = text;
        AddChild(label);

        return label;
    }
}

/// <summary>
///     One slot of the Sell grid of the Merchant window: an empty slot frame until the buyback list exists (HS-1537). An
///     item of the inventory dropped on it sells that item.
/// </summary>
internal sealed class MerchantSoldSlot : HudItemSlotControl
{
    public MerchantSoldSlot() : base(usable: true) { }

    protected override string SlotRole => ThemeRoles.HudInventorySlot;

    /// <summary>An item of the inventory dropped on the slot: its inventory slot.</summary>
    public event Action<byte>? Dropped;

    protected override bool TakesDrop(object? payload) => payload is ItemDragPayload;

    protected override object DragPayloadOf(IconTexture icon) => new object();

    protected override void HandleDrop(DragDropEvent e)
    {
        if (e.Payload is not ItemDragPayload item)
            return;

        Dropped?.Invoke(item.Slot);
        e.Handled = true;
    }

    protected override void OnPointer(bool entered) { }
}
