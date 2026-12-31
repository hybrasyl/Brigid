#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Controls.World.Popups.Dialog;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Chaos.Extensions.Common;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>
///     The list of an NPC's items in the Merchant and Vault windows of the new HUD (BRIG-198): the category column (from the
///     item metafile, <see cref="MerchantStock" />) and the entries of the selected category, as rows of 17 px (icon, name,
///     count) or, in the icon view, as a grid of item slots with the count. Each list has a slim scroll bar, and the wheel
///     moves the list under the pointer. A double click on an entry raises <see cref="Picked" />; the pointer on an entry
///     raises <see cref="HoverChanged" />. The options of a window: <c>draggable</c> lets the player drag an entry, which
///     carries a <see cref="StockDragPayload" />, and <c>iconView</c> makes the item slots of the icon view. A filter text
///     shows only the entries whose name contains it, and only their categories. A drop on the browser passes on to its
///     window.
/// </summary>
internal sealed class StockBrowser : UIPanel
{
    private readonly bool Draggable;
    private readonly bool HasIconView;
    private readonly bool KeepsClickOnCount;
    private readonly string NamePrefix;
    private readonly UILabel CategoryHeader;
    private readonly UILabel ItemsHeader;
    private readonly ScrollModel CategoryScroll = new();
    private readonly ScrollModel ItemScroll = new();

    //true while a change places the items once, at its end (PlaceItemsOnce)
    private bool ItemsHeld;
    private readonly HudScrollBar CategoryBar;
    private readonly HudScrollBar ItemBar;
    private readonly List<SelectableTab> CategoryRows = [];
    private readonly List<StockRow> ItemRows = [];
    private readonly List<StockIconSlot> IconSlots = [];
    private readonly List<MerchantStockEntry> Entries = [];
    private readonly List<string> Categories = [];
    private readonly List<int> Shown = [];
    private StockBrowserParts? Parts;
    private Point Origin;
    private int CategoryIndex;
    private string Filter = string.Empty;

    /// <param name="itemsHeader">The heading of the entries: "Stock" for a shop, "Items" for a vault.</param>
    /// <param name="namePrefix">The start of the names of the entries' heading, bar and rows ("stock", "items").</param>
    /// <param name="draggable">True when the player can drag an entry out of the browser.</param>
    /// <param name="iconView">True when the entries can show as a grid of item slots.</param>
    /// <param name="keepsClickOnCount">
    ///     True when a new count of the item under the pointer keeps the first click of a double click: the stored count of a
    ///     vault, which a withdraw lowers. False for a shop, whose count is the price: a click on a new price is a first click.
    /// </param>
    public StockBrowser(string itemsHeader, string namePrefix, bool draggable, bool iconView, bool keepsClickOnCount)
    {
        Name = "browser";
        Draggable = draggable;
        HasIconView = iconView;
        KeepsClickOnCount = keepsClickOnCount;
        NamePrefix = namePrefix;

        CategoryHeader = AddLabel("category_header", "Category");
        ItemsHeader = AddLabel($"{namePrefix}_header", itemsHeader);

        CategoryBar = HudScrollBar.ForWindow(CategoryScroll, "category_bar");
        AddChild(CategoryBar);
        ItemBar = HudScrollBar.ForWindow(ItemScroll, $"{namePrefix}_bar");
        AddChild(ItemBar);

        CategoryScroll.Changed += _ => PlaceCategories();
        ItemScroll.Changed += _ => PlaceItems();
    }

    /// <summary>A double click on an entry.</summary>
    public event Action<MerchantStockEntry>? Picked;

    /// <summary>The pointer is on an entry, or on none (null).</summary>
    public event Action<MerchantStockEntry?>? HoverChanged;

    /// <summary>The entry under the pointer, or null.</summary>
    public MerchantStockEntry? HoveredEntry { get; private set; }

    /// <summary>True while the entries show as a grid of item slots; false for the rows.</summary>
    public bool IconView { get; private set; }

    internal IReadOnlyList<string> CategoryNames => Categories;

    internal string SelectedCategory => Categories.Count > 0 ? Categories[CategoryIndex] : string.Empty;

    /// <summary>The entries of the selected category that match the filter, in their order.</summary>
    internal IEnumerable<MerchantStockEntry> ShownEntries => Shown.Select(index => Entries[index]);

    internal IReadOnlyList<StockRow> Rows => ItemRows;

    internal IReadOnlyList<StockIconSlot> Slots => IconSlots;

    internal IReadOnlyList<SelectableTab> CategoryTabs => CategoryRows;

    /// <summary>
    ///     Shows <paramref name="entries" /> with the first category selected. With <paramref name="keepPlace" /> (the same
    ///     list again) the category and the scroll of both lists stay, when the new list still has that category.
    /// </summary>
    public void Show(IReadOnlyList<MerchantStockEntry> entries, bool keepPlace = false)
    {
        Entries.Clear();
        Entries.AddRange(entries);
        Rebuild(keepPlace);
    }

    /// <summary>
    ///     Takes off the entry named <paramref name="name" /> when it holds one item or none, and keeps the category and the
    ///     scroll. False when no such entry shows.
    /// </summary>
    public bool RemoveLast(string name)
    {
        var index = Entries.FindIndex(entry => (entry.Name == name) && (entry.Count <= 1));

        if (index < 0)
            return false;

        Entries.RemoveAt(index);
        Rebuild(keepPlace: true);

        return true;
    }

    /// <summary>True when an entry named <paramref name="name" /> shows in the list, whatever the filter.</summary>
    public bool Has(string name) => Entries.Exists(entry => entry.Name == name);

    /// <summary>Shows only the entries whose name contains <paramref name="text" />, ignoring case; an empty text shows all.</summary>
    public void SetFilter(string text)
    {
        text = text.Trim();

        if (string.Equals(Filter, text, StringComparison.Ordinal))
            return;

        Filter = text;
        Rebuild(keepPlace: true);
    }

    /// <summary>
    ///     Shows the entries as a grid of item slots (true) or as rows (false), from the first line. A browser with no icon
    ///     view keeps its rows.
    /// </summary>
    public void SetIconView(bool iconView)
    {
        iconView &= HasIconView;

        if (IconView == iconView)
            return;

        PlaceItemsOnce(
            () =>
            {
                IconView = iconView;
                ApplyItemMetrics();
                ItemScroll.ScrollToStart();
            });
    }

    /// <summary>Selects a category; its entries show from the first line.</summary>
    public void SelectCategory(int index)
        => PlaceItemsOnce(
            () =>
            {
                CategoryIndex = Categories.Count == 0 ? 0 : Math.Clamp(index, 0, Categories.Count - 1);
                Shown.Clear();

                for (var i = 0; i < Entries.Count; i++)
                    if (Matches(Entries[i])
                        && ((Categories.Count == 0)
                            || MerchantStock.CategoryOf(Entries[i]).EqualsI(Categories[CategoryIndex])))
                        Shown.Add(i);

                CategoryScroll.SetMetrics(Categories.Count, Parts?.CategoriesShown ?? 0);
                ApplyItemMetrics();
                ItemScroll.ScrollToStart();
                PlaceCategories();
            });

    /// <summary>The pointer is no longer on an entry: the window closed under it.</summary>
    public void ClearHover() => SetHover(null);

    /// <summary>
    ///     Turns the wheel at <paramref name="screenX" />: the categories move when the pointer is over their column, else the
    ///     entries. False when the list under the pointer cannot move.
    /// </summary>
    public bool Wheel(int screenX, int delta)
    {
        var overCategories = Parts is { } parts && (screenX < ScreenX + Local(parts.CategoryBar).Right);
        var list = overCategories ? CategoryScroll : ItemScroll;

        return Visible && list.WheelNotch(delta);
    }

    public override void OnMouseScroll(MouseScrollEvent e)
    {
        if (Wheel(e.ScreenX, e.Delta))
            e.Handled = true;

        base.OnMouseScroll(e);
    }

    /// <summary>Places the browser and its parts, which are given in the content of its window.</summary>
    public void Place(StockBrowserParts parts)
    {
        Parts = parts;
        Origin = parts.CategoryHeader.Location;
        SetBounds(new Rectangle(Origin.X, Origin.Y, parts.ItemBar.Right - Origin.X, parts.ItemList.Bottom - Origin.Y));

        CategoryHeader.SetBounds(Local(parts.CategoryHeader));
        ItemsHeader.SetBounds(Local(parts.ItemsHeader));
        CategoryBar.SetBounds(Local(parts.CategoryBar));
        ItemBar.SetBounds(Local(parts.ItemBar));

        var list = Local(parts.CategoryList);

        while (CategoryRows.Count < parts.CategoriesShown)
        {
            var index = CategoryRows.Count;
            var row = new SelectableTab(string.Empty, list.Width, ButtonTier.Normal) { Name = $"category_{index}" };
            row.Clicked += () => SelectCategory(CategoryScroll.Offset + index);
            CategoryRows.Add(row);
            AddChild(row);
        }

        while (ItemRows.Count < parts.RowsShown)
        {
            var row = new StockRow(Draggable, KeepsClickOnCount) { Name = $"{NamePrefix}_{ItemRows.Count}" };
            row.Picked += entry => Picked?.Invoke(entry);
            row.PointerChanged += OnEntryPointer;
            ItemRows.Add(row);
            AddChild(row);
        }

        if (HasIconView)
            while (IconSlots.Count < parts.IconColumns * parts.IconRowsShown)
            {
                var slot = new StockIconSlot(Draggable, KeepsClickOnCount) { Name = $"icon_{IconSlots.Count}" };
                slot.Picked += entry => Picked?.Invoke(entry);
                slot.PointerChanged += OnEntryPointer;
                IconSlots.Add(slot);
                AddChild(slot);
            }

        for (var i = 0; i < CategoryRows.Count; i++)
            CategoryRows[i].SetBounds(new Rectangle(list.X, list.Y + i * MainHudLayout.MERCHANT_CATEGORY_ROW, list.Width, MainHudLayout.MERCHANT_CATEGORY_ROW));

        var items = Local(parts.ItemList);

        for (var i = 0; i < ItemRows.Count; i++)
            ItemRows[i].SetBounds(new Rectangle(items.X, items.Y + i * MainHudLayout.MERCHANT_ROW, items.Width, MainHudLayout.MERCHANT_ROW));

        for (var i = 0; i < IconSlots.Count; i++)
            IconSlots[i].SetBounds(Local(parts.IconSlotAt(i)));

        PlaceItemsOnce(
            () =>
            {
                CategoryScroll.SetMetrics(Categories.Count, parts.CategoriesShown);
                ApplyItemMetrics();
                PlaceCategories();
            });
    }

    private Rectangle Local(Rectangle rect) => rect with { X = rect.X - Origin.X, Y = rect.Y - Origin.Y };

    private bool Matches(MerchantStockEntry entry) => (Filter.Length == 0) || entry.Name.ContainsI(Filter);

    //the categories of the entries that match the filter; the category that showed stays when it still has entries
    private void Rebuild(bool keepPlace)
    {
        var category = keepPlace ? SelectedCategory : null;
        var categoryRow = CategoryScroll.Offset;
        var itemRow = ItemScroll.Offset;

        PlaceItemsOnce(
            () =>
            {
                Categories.Clear();
                Categories.AddRange(MerchantStock.Categories(Entries.Where(Matches)));

                var kept = category is null ? -1 : Categories.FindIndex(name => name.EqualsI(category));

                SelectCategory(Math.Max(0, kept));

                if (kept >= 0)
                {
                    CategoryScroll.ScrollTo(categoryRow);
                    ItemScroll.ScrollTo(itemRow);
                } else
                    CategoryScroll.ScrollToStart();
            });
    }

    //a change of the category, the metrics or the scroll can move the items more than once, and each move places them. The
    //items place once, at the end of the change: a row that showed another item for a moment would bind again
    //(UIElement.MarkRebound), and a click on the same item would then not be the second click of a pair. A change in a
    //change places with the outer one. A change that throws also places, so no row keeps an entry of the old list
    private void PlaceItemsOnce(Action change)
    {
        if (ItemsHeld)
        {
            change();

            return;
        }

        ItemsHeld = true;

        try
        {
            change();
        } finally
        {
            ItemsHeld = false;
            PlaceItems();
        }
    }

    /// <summary>
    ///     True when <paramref name="next" /> is another item than <paramref name="shown" />, so the row or the slot that shows
    ///     it binds again: another name, or, unless <paramref name="keepsClickOnCount" />, another count.
    /// </summary>
    internal static bool ShowsAnother(MerchantStockEntry? shown, MerchantStockEntry? next, bool keepsClickOnCount)
        => (next?.Name != shown?.Name) || (!keepsClickOnCount && (next?.Count != shown?.Count));

    //the rows scroll by one entry; the grid scrolls by one line of slots
    private void ApplyItemMetrics()
    {
        if (Parts is not { } parts)
            return;

        if (IconView)
            ItemScroll.SetMetrics((Shown.Count + parts.IconColumns - 1) / parts.IconColumns, parts.IconRowsShown);
        else
            ItemScroll.SetMetrics(Shown.Count, parts.RowsShown);
    }

    private void PlaceCategories()
    {
        for (var i = 0; i < CategoryRows.Count; i++)
        {
            var index = CategoryScroll.Offset + i;
            var row = CategoryRows[i];
            row.Visible = index < Categories.Count;

            if (!row.Visible)
                continue;

            row.SetText(Categories[index]);
            row.IsSelected = index == CategoryIndex;
        }
    }

    private void PlaceItems()
    {
        if (ItemsHeld)
            return;

        for (var i = 0; i < ItemRows.Count; i++)
        {
            var index = ItemScroll.Offset + i;
            var row = ItemRows[i];
            row.Visible = !IconView && (index < Shown.Count);
            row.Show(row.Visible ? Entries[Shown[index]] : null);
        }

        var first = ItemScroll.Offset * (Parts?.IconColumns ?? 0);

        for (var i = 0; i < IconSlots.Count; i++)
        {
            var index = first + i;
            var slot = IconSlots[i];
            slot.Visible = IconView;
            slot.Show(IconView && (index < Shown.Count) ? Entries[Shown[index]] : null);
        }

        //the entries moved under the pointer: the tooltip shows the entry that the row or slot under it shows now
        SetHover(EntryUnderPointer());
    }

    private MerchantStockEntry? EntryUnderPointer()
    {
        foreach (var row in ItemRows)
            if (row is { Visible: true, PointerOn: true })
                return row.Entry;

        foreach (var slot in IconSlots)
            if (slot is { Visible: true, PointerOn: true })
                return slot.Entry;

        return null;
    }

    private void OnEntryPointer(MerchantStockEntry? entry, bool entered)
    {
        if (entered)
            SetHover(entry);
        else if (HoveredEntry == entry)
            SetHover(null);
    }

    private void SetHover(MerchantStockEntry? entry)
    {
        if (HoveredEntry == entry)
            return;

        HoveredEntry = entry;
        HoverChanged?.Invoke(entry);
    }

    private UILabel AddLabel(string name, string text)
    {
        var label = HudText.Label(name, ThemeRoles.TextTitle);
        label.Text = text;
        AddChild(label);

        return label;
    }
}

/// <summary>
///     One row of a <see cref="StockBrowser" />: the item icon at half size, the name, and the count at the right (the price
///     of a shop, the stored count of a vault). A double click raises <see cref="Picked" />; a draggable row carries a
///     <see cref="StockDragPayload" />.
/// </summary>
internal sealed class StockRow : UIPanel
{
    private const int ICON = 16;
    private const int COUNT_WIDTH = 46;

    private readonly bool Draggable;
    private readonly bool KeepsClickOnCount;
    private readonly UILabel NameText = HudText.Label("name", ThemeRoles.Text);
    private readonly UILabel CountText = HudText.Label("count", ThemeRoles.Text, HorizontalAlignment.Right);
    private bool Hovered;

    public StockRow(bool draggable, bool keepsClickOnCount)
    {
        Draggable = draggable;
        KeepsClickOnCount = keepsClickOnCount;
        AddChild(NameText);
        AddChild(CountText);
    }

    /// <summary>The entry of the row, or null for an empty row.</summary>
    public MerchantStockEntry? Entry { get; private set; }

    internal string NameShown => NameText.Text;

    internal string CountShown => CountText.Text;

    /// <summary>A double click on the row.</summary>
    public event Action<MerchantStockEntry>? Picked;

    /// <summary>The pointer came onto the row (true) or left it.</summary>
    public event Action<MerchantStockEntry?, bool>? PointerChanged;

    //a row that shows another item binds again, so two clicks on two items are no double click (StockBrowser.ShowsAnother)
    public void Show(MerchantStockEntry? entry)
    {
        if (StockBrowser.ShowsAnother(Entry, entry, KeepsClickOnCount))
            MarkRebound();

        Entry = entry;
        NameText.Text = entry?.Name ?? string.Empty;
        CountText.Text = entry is null ? string.Empty : HudFormat.Number(entry.Count);
    }

    public override void SetBounds(Rectangle bounds)
    {
        base.SetBounds(bounds);
        NameText.SetBounds(NameIn(bounds.Width, bounds.Height));
        CountText.SetBounds(CountIn(bounds.Width, bounds.Height));
    }

    /// <summary>The place of the name in an item row of this size.</summary>
    internal static Rectangle NameIn(int width, int height) => new(ICON + 3, 0, Math.Max(0, width - ICON - 3 - COUNT_WIDTH), height);

    /// <summary>The place of the count in an item row of this size.</summary>
    internal static Rectangle CountIn(int width, int height) => new(width - COUNT_WIDTH, 0, COUNT_WIDTH, height);

    /// <summary>Draws the icon of an item row at half size, at the left of the row at <paramref name="bounds" />.</summary>
    internal static void DrawIcon(SpriteBatch spriteBatch, IconTexture icon, Rectangle bounds)
    {
        if (icon.Texture is { } texture)
            spriteBatch.Draw(texture, new Rectangle(bounds.X + 1, bounds.Y, ICON, ICON), Color.White);
    }

    public override void OnDoubleClick(DoubleClickEvent e)
    {
        if ((e.Button != MouseButton.Left) || Entry is not { } entry)
            return;

        Picked?.Invoke(entry);
        e.Handled = true;
    }

    public override void OnDragStart(DragStartEvent e)
    {
        if (Draggable && (e.Button == MouseButton.Left) && Entry is { } entry)
            e.Payload = new StockDragPayload(entry.Name, entry.Icon?.Texture);
    }

    public override void OnMouseEnter()
    {
        base.OnMouseEnter();
        Hovered = true;
        PointerChanged?.Invoke(Entry, true);
    }

    public override void OnMouseLeave()
    {
        base.OnMouseLeave();
        Hovered = false;
        PointerChanged?.Invoke(Entry, false);
    }

    /// <summary>True while the pointer is on the row; a hide of the row or its window ends it.</summary>
    public bool PointerOn => Hovered;

    public override void ResetInteractionState()
    {
        Hovered = false;
        base.ResetInteractionState();
    }

    protected internal override Color? DrawnBackgroundColor => Hovered && Entry is not null ? ThemeColor(ThemeRoles.RowHover) : null;

    public override void Draw(SpriteBatch spriteBatch)
    {
        base.Draw(spriteBatch);

        if (Visible && Entry?.Icon is { } icon)
            DrawIcon(spriteBatch, icon, new Rectangle(ScreenX, ScreenY, Width, Height));
    }
}

/// <summary>
///     One item slot of the icon view of a <see cref="StockBrowser" />: the icon and the count. A double click raises
///     <see cref="Picked" />, and a drag of the icon of a draggable slot carries a <see cref="StockDragPayload" />. The slot
///     takes no drop; a drop on it passes on to the window.
/// </summary>
internal sealed class StockIconSlot : HudItemSlotControl
{
    private readonly bool Draggable;
    private readonly bool KeepsClickOnCount;

    public StockIconSlot(bool draggable, bool keepsClickOnCount) : base(usable: true, showsCount: true)
    {
        Draggable = draggable;
        KeepsClickOnCount = keepsClickOnCount;
    }

    /// <summary>The entry of the slot, or null for an empty slot.</summary>
    public MerchantStockEntry? Entry { get; private set; }

    protected override string SlotRole => ThemeRoles.HudInventorySlot;

    /// <summary>A double click on an entry.</summary>
    public event Action<MerchantStockEntry>? Picked;

    /// <summary>The pointer came onto the slot (true) or left it.</summary>
    public event Action<MerchantStockEntry?, bool>? PointerChanged;

    //as a row: another item binds the slot again
    public void Show(MerchantStockEntry? entry)
    {
        if (StockBrowser.ShowsAnother(Entry, entry, KeepsClickOnCount))
            MarkRebound();

        Entry = entry;
        SetIcon(entry?.Icon);
        ShowCount(entry?.Count ?? 0);
    }

    public override void OnDoubleClick(DoubleClickEvent e)
    {
        if ((e.Button != MouseButton.Left) || Entry is not { } entry)
            return;

        Picked?.Invoke(entry);
        e.Handled = true;
    }

    public override void OnDragStart(DragStartEvent e)
    {
        if (Draggable)
            base.OnDragStart(e);
    }

    protected override bool TakesDrop(object? payload) => false;

    protected override object DragPayloadOf(IconTexture icon) => new StockDragPayload(Entry?.Name ?? string.Empty, icon.Texture);

    protected override void HandleDrop(DragDropEvent e) { }

    protected override void OnPointer(bool entered) => PointerChanged?.Invoke(Entry, entered);
}

