#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Controls.World.Popups.Dialog;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Brigid.Systems;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>
///     The content of the Merchant window of the new HUD (BRIG-198, D48), a compact panel beside the Inventory panel. Two
///     tabs, Buy and Sell. A tab click asks for its list (<see cref="TabRequested" />), and the tab changes when the list
///     comes (<see cref="ShowBuy" />, <see cref="ShowSell" />); a tab whose list the NPC does not offer is greyed out.
///     Buy: the category column (from the item metafile, <see cref="MerchantStock" />) and the stock rows of the selected
///     category, each with the icon, the name and the price; a double click on a row buys it (<see cref="BuyRequested" />),
///     and the pointer on a row raises <see cref="HoverChanged" /> for the item tooltip. Sell: the grid of the items that
///     the player sold to the merchant, empty until the server sends the buyback list (HS-1537), with a line that says so.
///     An item of the inventory dropped on the Sell tab sells it (<see cref="SellRequested" />); a drop on the Buy tab does
///     nothing, so an item moved by mistake is not offered for sale.
/// </summary>
internal sealed class MerchantWindowControl : HudWindowContent
{
    private readonly Func<MerchantListKind, bool> CanShow;
    private readonly TabStrip Tabs;
    private readonly UILabel CategoryHeader;
    private readonly UILabel StockHeader;
    private readonly UILabel SoldHeader;
    private readonly UILabel SellHint;
    private readonly ScrollModel CategoryScroll = new();
    private readonly ScrollModel StockScroll = new();
    private readonly HudScrollBar CategoryBar;
    private readonly HudScrollBar StockBar;
    private readonly List<SelectableTab> CategoryRows = [];
    private readonly List<MerchantStockRow> StockRows = [];
    private readonly List<MerchantSoldSlot> SoldSlots = [];
    private readonly List<MerchantStockEntry> Entries = [];
    private readonly List<string> Categories = [];
    private readonly List<int> Shown = [];
    private MerchantLayout? Layout;
    private int CategoryIndex;

    /// <param name="canShow">True when the NPC offers the list of a tab now (<see cref="MerchantFlow.CanShow" />).</param>
    public MerchantWindowControl(Func<MerchantListKind, bool> canShow)
    {
        Name = "merchant_window";
        CanShow = canShow;

        Tabs = new TabStrip(["Buy", "Sell"], MainHudLayout.MERCHANT_TAB_WIDTH, MainHudLayout.MERCHANT_TAB_HEIGHT) { Name = "tabs" };
        Tabs.TabClicked += index => TabRequested?.Invoke(index == 0 ? MerchantListKind.Buy : MerchantListKind.Sell);
        AddChild(Tabs);

        CategoryHeader = AddLabel("category_header", "Category", ThemeRoles.TextTitle);
        StockHeader = AddLabel("stock_header", "Stock", ThemeRoles.TextTitle);
        SoldHeader = AddLabel("sold_header", "Sold to this merchant", ThemeRoles.TextTitle);
        SellHint = AddLabel("sell_hint", "Drop an item here to sell it.", ThemeRoles.TextDisabled, HorizontalAlignment.Center);

        CategoryBar = new HudScrollBar(CategoryScroll, Rectangle.Empty, ThemeRoles.HudWindowScrollTrack, ThemeRoles.HudWindowScrollThumb)
        {
            Name = "category_bar"
        };
        AddChild(CategoryBar);
        StockBar = new HudScrollBar(StockScroll, Rectangle.Empty, ThemeRoles.HudWindowScrollTrack, ThemeRoles.HudWindowScrollThumb)
        {
            Name = "stock_bar"
        };
        AddChild(StockBar);

        CategoryScroll.Changed += _ => PlaceCategories();
        StockScroll.Changed += _ => PlaceStock();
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
    public MerchantStockEntry? HoveredEntry { get; private set; }

    internal IReadOnlyList<string> CategoryNames => Categories;

    internal string SelectedCategory => Categories.Count > 0 ? Categories[CategoryIndex] : string.Empty;

    /// <summary>The entries of the selected category, in their order.</summary>
    internal IEnumerable<MerchantStockEntry> ShownEntries => Shown.Select(index => Entries[index]);

    internal IReadOnlyList<MerchantStockRow> Rows => StockRows;

    internal IReadOnlyList<SelectableTab> CategoryTabs => CategoryRows;

    internal TabStrip TabStrip => Tabs;

    /// <summary>
    ///     The Buy list came: the stock shows in the Buy tab, with the first category selected. With
    ///     <paramref name="keepPlace" /> (the same list again, after a buy) the category and the row that showed stay, when
    ///     the new list still has that category.
    /// </summary>
    public void ShowBuy(IReadOnlyList<MerchantStockEntry> entries, bool keepPlace = false)
    {
        var category = keepPlace ? SelectedCategory : null;
        var categoryRow = CategoryScroll.Offset;
        var stockRow = StockScroll.Offset;

        Entries.Clear();
        Entries.AddRange(entries);
        Categories.Clear();
        Categories.AddRange(MerchantStock.Categories(Entries));

        var kept = category is null ? -1 : Categories.FindIndex(name => string.Equals(name, category, StringComparison.OrdinalIgnoreCase));

        SelectCategory(Math.Max(0, kept));

        if (kept >= 0)
        {
            CategoryScroll.ScrollTo(categoryRow);
            StockScroll.ScrollTo(stockRow);
        } else
            CategoryScroll.ScrollToStart();

        ShowView(MerchantListKind.Buy);
    }

    /// <summary>The Sell list came: the Sell tab shows.</summary>
    public void ShowSell() => ShowView(MerchantListKind.Sell);

    /// <summary>Selects a category of the Buy tab; its stock shows from the first row.</summary>
    public void SelectCategory(int index)
    {
        CategoryIndex = Categories.Count == 0 ? 0 : Math.Clamp(index, 0, Categories.Count - 1);
        Shown.Clear();

        for (var i = 0; i < Entries.Count; i++)
            if ((Categories.Count == 0) || string.Equals(MerchantStock.CategoryOf(Entries[i]), Categories[CategoryIndex], StringComparison.OrdinalIgnoreCase))
                Shown.Add(i);

        if (Layout is { } layout)
        {
            CategoryScroll.SetMetrics(Categories.Count, layout.RowsShown);
            StockScroll.SetMetrics(Shown.Count, layout.RowsShown);
        }

        StockScroll.ScrollToStart();
        PlaceCategories();
        PlaceStock();
    }

    /// <summary>The pointer is no longer on a row: the window closed under it.</summary>
    public void ClearHover() => SetHover(null);

    //an item of the inventory dropped on the Sell tab, on its background or on a sold slot, sells it
    public override void OnDragDrop(DragDropEvent e)
    {
        if ((ShownTab != MerchantListKind.Sell) || (e.Payload is not ItemDragPayload item))
            return;

        SellRequested?.Invoke(item.Slot);
        e.Handled = true;
    }

    public override void OnMouseScroll(MouseScrollEvent e)
    {
        //the wheel moves the list under the pointer: the categories or the stock
        var overCategories = Layout is { } layout && (e.ScreenX < ScreenX + layout.CategoryBar.Right);
        var list = overCategories ? CategoryScroll : StockScroll;

        if ((ShownTab == MerchantListKind.Buy) && list.CanScroll && (e.Delta != 0))
        {
            list.WheelBy(Math.Sign(e.Delta));
            e.Handled = true;
        }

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
        Layout = layout;

        Place(Tabs, layout.BuyTab);
        CategoryHeader.SetBounds(layout.CategoryHeader);
        StockHeader.SetBounds(layout.StockHeader);
        SoldHeader.SetBounds(layout.SoldHeader);
        SellHint.SetBounds(layout.SellHint);
        CategoryBar.SetBounds(layout.CategoryBar);
        StockBar.SetBounds(layout.StockBar);

        while (CategoryRows.Count < layout.RowsShown)
        {
            var index = CategoryRows.Count;
            var row = new SelectableTab(string.Empty, layout.CategoryList.Width, MainHudLayout.MERCHANT_ROW) { Name = $"category_{index}" };
            row.Clicked += () => SelectCategory(CategoryScroll.Offset + index);
            CategoryRows.Add(row);
            AddChild(row);
        }

        while (StockRows.Count < layout.RowsShown)
        {
            var row = new MerchantStockRow { Name = $"stock_{StockRows.Count}" };
            row.Bought += entry => BuyRequested?.Invoke(entry.Name);
            row.PointerChanged += OnRowPointer;
            StockRows.Add(row);
            AddChild(row);
        }

        while (SoldSlots.Count < layout.SoldRows * MainHudLayout.MERCHANT_SOLD_COLUMNS)
        {
            var slot = new MerchantSoldSlot { Name = $"sold_{SoldSlots.Count}" };
            slot.Dropped += item => SellRequested?.Invoke(item);
            SoldSlots.Add(slot);
            AddChild(slot);
        }

        for (var i = 0; i < CategoryRows.Count; i++)
            CategoryRows[i].SetBounds(new Rectangle(layout.CategoryList.X, layout.CategoryList.Y + i * MainHudLayout.MERCHANT_ROW, layout.CategoryList.Width, MainHudLayout.MERCHANT_ROW));

        for (var i = 0; i < StockRows.Count; i++)
            StockRows[i].SetBounds(new Rectangle(layout.StockList.X, layout.StockList.Y + i * MainHudLayout.MERCHANT_ROW, layout.StockList.Width, MainHudLayout.MERCHANT_ROW));

        for (var i = 0; i < SoldSlots.Count; i++)
            SoldSlots[i].SetBounds(layout.SoldSlotAt(i));

        CategoryScroll.SetMetrics(Categories.Count, layout.RowsShown);
        StockScroll.SetMetrics(Shown.Count, layout.RowsShown);
        ShowView(ShownTab);
    }

    //the tab that shows and the parts of its view
    private void ShowView(MerchantListKind tab)
    {
        ShownTab = tab;
        Tabs.SetSelected(tab == MerchantListKind.Buy ? 0 : 1);

        var buy = tab == MerchantListKind.Buy;
        CategoryHeader.Visible = buy;
        StockHeader.Visible = buy;
        CategoryBar.Visible = buy;
        StockBar.Visible = buy;
        SoldHeader.Visible = !buy;
        SellHint.Visible = !buy;

        foreach (var slot in SoldSlots)
            slot.Visible = !buy;

        if (!buy)
            SetHover(null);

        PlaceCategories();
        PlaceStock();
    }

    private void PlaceCategories()
    {
        var buy = ShownTab == MerchantListKind.Buy;

        for (var i = 0; i < CategoryRows.Count; i++)
        {
            var index = CategoryScroll.Offset + i;
            var row = CategoryRows[i];
            row.Visible = buy && (index < Categories.Count);

            if (!row.Visible)
                continue;

            row.SetText(Categories[index]);
            row.IsSelected = index == CategoryIndex;
        }
    }

    private void PlaceStock()
    {
        var buy = ShownTab == MerchantListKind.Buy;

        for (var i = 0; i < StockRows.Count; i++)
        {
            var index = StockScroll.Offset + i;
            var row = StockRows[i];
            row.Visible = buy && (index < Shown.Count);
            row.Show(row.Visible ? Entries[Shown[index]] : null);
        }

        //the rows moved under the pointer, so the entry under it is another one: the tooltip ends until the pointer moves
        SetHover(null);
    }

    private void OnRowPointer(MerchantStockRow row, bool entered)
    {
        if (entered)
            SetHover(row.Entry);
        else if (HoveredEntry == row.Entry)
            SetHover(null);
    }

    private void SetHover(MerchantStockEntry? entry)
    {
        if (HoveredEntry == entry)
            return;

        HoveredEntry = entry;
        HoverChanged?.Invoke(entry);
    }

    private UILabel AddLabel(string name, string text, string role, HorizontalAlignment alignment = HorizontalAlignment.Left)
    {
        var label = HudText.Label(name, role, alignment);
        label.Text = text;
        AddChild(label);

        return label;
    }
}

/// <summary>One stock row of the Merchant window: the item icon at half size, the name, and the price at the right.</summary>
internal sealed class MerchantStockRow : UIPanel
{
    private const int ICON = 16;
    private const int PRICE_WIDTH = 46;

    private readonly UILabel NameText = HudText.Label("name", ThemeRoles.Text);
    private readonly UILabel PriceText = HudText.Label("price", ThemeRoles.Text, HorizontalAlignment.Right);
    private bool Hovered;

    public MerchantStockRow()
    {
        AddChild(NameText);
        AddChild(PriceText);
    }

    /// <summary>The entry of the row, or null for an empty row.</summary>
    public MerchantStockEntry? Entry { get; private set; }

    internal string NameShown => NameText.Text;

    internal string PriceShown => PriceText.Text;

    /// <summary>A double click on the row.</summary>
    public event Action<MerchantStockEntry>? Bought;

    /// <summary>The pointer came onto the row (true) or left it.</summary>
    public event Action<MerchantStockRow, bool>? PointerChanged;

    public void Show(MerchantStockEntry? entry)
    {
        Entry = entry;
        NameText.Text = entry?.Name ?? string.Empty;
        PriceText.Text = entry is null ? string.Empty : HudFormat.Number((ulong)Math.Max(0, entry.Count));
    }

    public override void SetBounds(Rectangle bounds)
    {
        base.SetBounds(bounds);
        NameText.SetBounds(new Rectangle(ICON + 3, 0, Math.Max(0, bounds.Width - ICON - 3 - PRICE_WIDTH), bounds.Height));
        PriceText.SetBounds(new Rectangle(bounds.Width - PRICE_WIDTH, 0, PRICE_WIDTH, bounds.Height));
    }

    public override void OnDoubleClick(DoubleClickEvent e)
    {
        if (Entry is { } entry)
            Bought?.Invoke(entry);

        e.Handled = true;
    }

    public override void OnMouseEnter()
    {
        base.OnMouseEnter();
        Hovered = true;
        PointerChanged?.Invoke(this, true);
    }

    public override void OnMouseLeave()
    {
        base.OnMouseLeave();
        Hovered = false;
        PointerChanged?.Invoke(this, false);
    }

    protected internal override Color? DrawnBackgroundColor => Hovered && Entry is not null ? ThemeColor(ThemeRoles.RowHover) : null;

    public override void Draw(SpriteBatch spriteBatch)
    {
        base.Draw(spriteBatch);

        if (!Visible || Entry?.Icon is not { } icon || icon.Texture is null)
            return;

        spriteBatch.Draw(icon.Texture, new Rectangle(ScreenX + 1, ScreenY, ICON, ICON), Color.White);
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
