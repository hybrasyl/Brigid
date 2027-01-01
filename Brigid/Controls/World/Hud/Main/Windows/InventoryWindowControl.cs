#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>
///     The content of the Inventory window of the new HUD (BRIG-150, BRIG-186, BRIG-127 D32, D33): one row with Q and
///     the currency button, the weight icon and the weight, the full gold amount and the gold bag, and C, H and E at the
///     right; then a grid of 8 by 8 slots, slot 1 at the top left and the numbers across each row. The slots past the inventory size of today
///     (<see cref="Inventory.MAX_SLOTS" />) show dimmed. C compacts the items to the first slots, and a right click to
///     the last slots, with one swap for each move (<see cref="InventoryCompact" />). The swaps go out together, and the
///     inventory locks until the server answers them: the slots show dimmed and take no use, drag or drop, and C is
///     disabled. H and E go to the first and the last row or page; the grid
///     shows every slot of today, so they stay disabled until the inventory grows past 64. Q and the currency button ask
///     for the Quest Items and the Currency lists (<see cref="InventoryListModal" />). The window lays out from the size of its
///     content (<see cref="MainHudLayout.InventoryIn" />). A slot shows again when the
///     inventory changes it, and every slot when the inventory clears. The same content in the
///     <see cref="InventoryForm.Window" /> form is the inside of the movable inventory window (BRIG-186,
///     <see cref="MainHudLayout.MovableInventoryIn" />): the buttons in the title row, 4 of the 8 rows showing with a slim
///     scroll bar and the wheel, H and E to the first and the last rows, and the weight and the gold on a bottom line.
///     The list view (BRIG-220) shows a row for each item in place of the grid, in the order of the slots, with a scroll bar
///     in both forms. Each row is the slot control of its item, so each action of the grid works in the list.
/// </summary>
internal sealed class InventoryWindowControl : HudWindowContent
{
    /// <summary>The slots of the grid.</summary>
    public const int SLOTS = MainHudLayout.INVENTORY_COLUMNS * MainHudLayout.INVENTORY_ROWS;

    private readonly Inventory Items;
    private readonly PlayerAttributes Attributes;
    private readonly Func<ushort, DisplayColor, IconTexture?> IconSource;
    private readonly InventorySlotControl[] Slots = new InventorySlotControl[SLOTS];
    private readonly IconTile WeightIcon = new(ThemeRoles.IconHudWeight) { Name = "weight_icon" };
    private readonly UILabel WeightText;
    private readonly UILabel GoldText;
    private readonly Func<bool> IsLocked;
    private readonly ScrollModel Rows = new();
    private readonly HudScrollBar ScrollBar;
    private readonly UILabel EmptyHint;

    //the slots that have a place, in their order: each slot of the grid, or the ones with an item in the list view; the next
    //update builds it again after an item came or went
    private readonly List<InventorySlotControl> Placed = [];
    private bool PlacedIsStale;

    //the first row that showed before a shorter list moved it, and the row that it moved to
    private (int Wanted, int Now)? Shortened;

    //the items that went out of a slot, and whether one of them came into a slot since the last update: the second half of a
    //move. An item that does not come back in MOVE_WAIT_MS is gone (the time that InventorySwaps waits for a swap)
    private const double MOVE_WAIT_MS = 2000;
    private readonly List<string> Moving = [];
    private double MovingMs;
    private bool MoveEnded;

    //the row that keeps its place now (RowToHold)
    private byte? HeldSlot;

    //the slot of the last double click: its row keeps its place while the pointer is on it, so the next clicks of a player who
    //uses a stack fast are on the same item
    private byte? UsedSlot;
    private InventoryLayout? Layout;
    private bool ShownLocked;

    /// <param name="items">The inventory.</param>
    /// <param name="attributes">The player's attributes, which hold the weight and the gold.</param>
    /// <param name="iconSource">The icon of an item sprite in a colour; null for the icons of <see cref="UiRenderer" />.</param>
    /// <param name="locked">True while a compact waits for the server; null for never.</param>
    /// <param name="form">The panel content, or the inside of the movable inventory window.</param>
    public InventoryWindowControl(
        Inventory items,
        PlayerAttributes attributes,
        Func<ushort, DisplayColor, IconTexture?>? iconSource = null,
        Func<bool>? locked = null,
        InventoryForm form = InventoryForm.Panel)
    {
        Form = form;
        Name = form == InventoryForm.Panel ? "inventory_window" : "movable_inventory";
        Items = items;
        Attributes = attributes;
        IconSource = iconSource ?? HudItemSlotControl.ItemIcon;
        IsLocked = locked ?? (() => false);

        for (var i = 0; i < Slots.Length; i++)
        {
            var slot = new InventorySlotControl((byte)(i + 1), i < Inventory.MAX_SLOTS);
            slot.UseRequested += number =>
            {
                UsedSlot = number;
                UseRequested?.Invoke(number);
            };
            slot.SwapRequested += (from, to) => SwapRequested?.Invoke(from, to);
            slot.PointerChanged += OnPointerChanged;
            Slots[i] = slot;
            AddChild(slot);
            Placed.Add(slot);
        }

        AddChild(WeightIcon);
        WeightText = HudText.Label("weight", ThemeRoles.Text, HorizontalAlignment.Center);
        WeightText.CentersCapitals = true;
        WeightText.NoDescenders = true;
        AddChild(WeightText);
        GoldText = HudText.Label("gold", ThemeRoles.Text, HorizontalAlignment.Right);
        GoldText.CentersCapitals = true;
        GoldText.NoDescenders = true;
        AddChild(GoldText);
        AddChild(GoldBag);

        CompactButton = AddButton("compact", "C");
        CompactButton.TooltipLines = ButtonTooltip.Text("Compact to the first slots (right click: to the last slots)");
        CompactButton.Clicked += () => Compact(false);
        CompactButton.RightClicked += () => Compact(true);
        HomeButton = AddButton("home", "H");
        HomeButton.TooltipLines = ButtonTooltip.Text("First row");
        HomeButton.Clicked += () => Rows.ScrollToStart();
        EndButton = AddButton("end", "E");
        EndButton.TooltipLines = ButtonTooltip.Text("Last row");
        EndButton.Clicked += () => Rows.ScrollToEnd();
        QuestItemsButton = AddButton("quest_items", "Q");
        QuestItemsButton.TooltipLines = ButtonTooltip.Text("Quest items");
        QuestItemsButton.Clicked += () => ListRequested?.Invoke(InventoryListKind.QuestItems);

        CurrencyButton = new IconButton(
            ThemeRoles.IconInventoryCurrency,
            new Rectangle(0, 0, MainHudLayout.INVENTORY_BUTTON_WIDTH, MainHudLayout.INVENTORY_BUTTON_HEIGHT))
        {
            Name = "currency",
            TooltipLines = ButtonTooltip.Text("Currencies")
        };
        CurrencyButton.Clicked += () => ListRequested?.Invoke(InventoryListKind.Currency);
        AddChild(CurrencyButton);

        ScrollBar = HudScrollBar.ForWindow(Rows, "scroll_bar");
        ScrollBar.Visible = form == InventoryForm.Window;
        AddChild(ScrollBar);

        EmptyHint = HudText.Label("empty_hint", ThemeRoles.TextDisabled, HorizontalAlignment.Center);
        EmptyHint.Text = "No items.";
        EmptyHint.Visible = false;
        AddChild(EmptyHint);

        if (form == InventoryForm.Window)
        {
            var view = new IconButton(
                ThemeRoles.IconPanelViewList,
                new Rectangle(0, 0, MainHudLayout.INVENTORY_BUTTON_WIDTH, MainHudLayout.INVENTORY_BUTTON_HEIGHT))
            {
                Name = "view",
                TooltipLines = ViewTooltip
            };
            AddChild(view);
            BindViewButton(view);
        }

        Rows.Changed += _ => PlaceSlots();
        ShowRowButtons();

        for (byte slot = 1; slot <= Inventory.MAX_SLOTS; slot++)
            ShowSlot(slot);

        ShowAttributes();

        Items.SlotChanged += OnSlotChanged;
        Items.Cleared += OnCleared;
        Attributes.Changed += ShowAttributes;
    }

    /// <summary>A double click on an item: the world screen uses it.</summary>
    public event Action<byte>? UseRequested;

    /// <summary>An item of the first slot dropped on the second slot: the world screen asks the server to swap them.</summary>
    public event Action<byte, byte>? SwapRequested;

    /// <summary>C or a right click on C: the world screen sends the swaps of the compact together, and locks the inventory.</summary>
    public event Action<IReadOnlyList<(byte From, byte To)>>? CompactRequested;

    /// <summary>The pointer is on the item of a slot, or on no item (null): the world screen shows or hides the item tooltip.</summary>
    public event Action<byte?>? HoverChanged;

    /// <summary>Q or the currency button: the world screen opens the list over the window.</summary>
    public event Action<InventoryListKind>? ListRequested;

    /// <summary>An item of the Equipment window dropped on the window (BRIG-151): the world screen takes it off.</summary>
    public event Action<EquipmentSlot>? UnequipRequested;

    /// <summary>An item of the Vault window dropped on the window (BRIG-198): the world screen withdraws the item of that name.</summary>
    public event Action<string>? StockDropped;

    /// <summary>The view button changed the view: the world screen gives it to both forms and keeps it in the settings.</summary>
    public event Action<bool>? ViewChanged;

    /// <summary>The panel content, or the inside of the movable inventory window.</summary>
    public InventoryForm Form { get; }

    /// <summary>True while the items show as rows; false for the grid of slots.</summary>
    public bool ListView { get; private set; }

    /// <summary>The view button: in the window form its own, for the panel the one of <see cref="AddTitleButtons" />.</summary>
    internal IconButton? ViewButton { get; private set; }

    /// <summary>The line of an empty list view, or an empty string.</summary>
    internal string EmptyHintShown => EmptyHint.Visible ? EmptyHint.Text : string.Empty;

    /// <summary>The first row that shows; 0 while every row shows.</summary>
    internal int FirstRowShown => Rows.Offset;

    /// <summary>The slim scroll bar; the grid of the panel shows none.</summary>
    internal HudScrollBar RowScrollBar => ScrollBar;

    /// <summary>The slot under the pointer, with or without an item, or null.</summary>
    public byte? HoveredSlot { get; private set; }

    /// <summary>The slot controls of the grid, slot 1 first.</summary>
    internal IReadOnlyList<InventorySlotControl> SlotControls => Slots;

    internal string WeightShown => WeightText.Text;

    internal string GoldShown => GoldText.Text;

    internal TextButton CompactButton { get; }

    internal TextButton HomeButton { get; }

    internal TextButton EndButton { get; }

    internal TextButton QuestItemsButton { get; }

    internal IconButton CurrencyButton { get; }

    internal GoldBagControl GoldBag { get; } = new();

    /// <summary>
    ///     Moves the items to the first slots (<paramref name="toEnd" /> false) or to the last slots of the inventory, in
    ///     their order, with one swap for each move. It does not merge stacks. All the moves come from the slots that the
    ///     inventory shows now, and go out together. The server holds the new layout at once, and the inventory shows it
    ///     only when the server answers, so the inventory locks until then: a press does nothing while it is locked.
    /// </summary>
    public void Compact(bool toEnd)
    {
        if (IsLocked())
            return;

        var occupied = new bool[Inventory.MAX_SLOTS];

        for (var i = 0; i < occupied.Length; i++)
            occupied[i] = Items.GetSlot((byte)(i + 1)).IsOccupied;

        var moves = InventoryCompact.Moves(occupied, toEnd);

        if (moves.Count > 0)
            CompactRequested?.Invoke(moves);

        ShowLock();
    }

    /// <summary>Adds the view button to the title row of the panel.</summary>
    public void AddTitleButtons(HudPanel panel) => BindViewButton(panel.AddTitleButton("view", ThemeRoles.IconPanelViewList, ViewTooltip));

    /// <summary>Shows the items as rows (true) or as the grid of slots (false), from the first row.</summary>
    public void SetListView(bool listView)
    {
        if (ListView == listView)
            return;

        ListView = listView;

        foreach (var slot in Slots)
            slot.ShowsAsRow = listView;

        ShowViewButton();
        HeldSlot = null;
        BuildPlaced();
        Rows.ScrollToStart();
        Shortened = null;
    }

    private Func<IReadOnlyList<TooltipLine>> ViewTooltip => ButtonTooltip.Text(() => ListView ? "Icon view" : "List view");

    private void BindViewButton(IconButton button)
    {
        ViewButton = button;
        button.Clicked += () =>
        {
            SetListView(!ListView);
            ViewChanged?.Invoke(ListView);
        };
        ShowViewButton();
    }

    //the button shows the view that a click changes to, as in the Vault window
    private void ShowViewButton()
    {
        if (ViewButton is not null)
            ViewButton.Role = ListView ? ThemeRoles.IconPanelViewIcons : ThemeRoles.IconPanelViewList;
    }

    //an item that moves goes out of one slot and into another, so the list is built one time for each update, not at each
    //change: the scroll position stays
    private void BuildPlaced()
    {
        PlacedIsStale = false;
        var shown = (ListView ? Slots.Where(slot => (slot.Slot <= Inventory.MAX_SLOTS) && HasRow(slot)) : Slots).ToArray();
        var isMove = MoveEnded || (shown.Length <= Placed.Count);
        Placed.Clear();
        Placed.AddRange(shown);
        ApplyMetricsInPlace(isMove);
        PlaceSlots();
    }

    //a move can take the item out in one update and put it back in a later one. At the end of the list the first of them
    //moves the rows, so the second moves them back, when the player did not scroll between them. Another new item does not
    private void ApplyMetricsInPlace(bool isMove)
    {
        var before = Rows.Offset;
        var wanted = isMove && Shortened is { } last && (last.Now == before) ? last.Wanted : before;
        ApplyMetrics();
        Rows.ScrollTo(wanted);
        Shortened = Rows.Offset < wanted ? (wanted, Rows.Offset) : null;
    }

    //while a row is held, no row above it comes or goes, and no row below it goes, so it keeps its place
    private bool HasRow(InventorySlotControl slot)
    {
        var occupied = Items.GetSlot(slot.Slot).IsOccupied;

        return HeldSlot is not { } held ? occupied : Placed.Contains(slot) || (occupied && (slot.Slot > held));
    }

    //the row under the pointer whose item went, by any way, or that the player used: with it gone, the next click would use
    //the item of the row below
    private byte? RowToHold()
        => ListView && HoveredSlot is { } hovered && Placed.Contains(Slots[hovered - 1]) && ((hovered == UsedSlot) || !Items.GetSlot(hovered).IsOccupied)
            ? hovered
            : null;

    private void ApplyMetrics()
    {
        if (Layout is { } layout)
            Rows.SetMetrics((Placed.Count + Columns - 1) / Columns, ListView ? layout.ListRowsShown : layout.RowsShown);
    }

    private int Columns => ListView ? 1 : MainHudLayout.INVENTORY_COLUMNS;

    /// <summary>True while the slots show the lock of a compact.</summary>
    internal bool ShowsLocked => ShownLocked;

    //the slots and C follow the lock of the connection
    private void ShowLock()
    {
        var locked = IsLocked();

        if (locked == ShownLocked)
            return;

        ShownLocked = locked;

        foreach (var slot in Slots)
            slot.Locked = locked;

        CompactButton.SetEnabled(!locked);
    }

    //a drop of an equipped item anywhere on the window takes it off, and a drop of a vault item withdraws it; the server
    //puts the item in the first free slot
    public override void OnDragDrop(DragDropEvent e)
    {
        switch (e.Payload)
        {
            case EquipmentDragPayload equipped:
                UnequipRequested?.Invoke(equipped.Slot);

                break;
            case StockDragPayload stock:
                StockDropped?.Invoke(stock.Name);

                break;
            default:
                return;
        }

        e.Handled = true;
    }

    public override void Dispose()
    {
        Items.SlotChanged -= OnSlotChanged;
        Items.Cleared -= OnCleared;
        Attributes.Changed -= ShowAttributes;

        base.Dispose();
    }

    protected override void LayOut(int width, int height)
    {
        var layout = Form == InventoryForm.Panel ? MainHudLayout.InventoryIn(width, height) : MainHudLayout.MovableInventoryIn(width, height);
        Layout = layout;

        ScrollBar.SetBounds(layout.ScrollBar);
        EmptyHint.SetBounds(MainHudLayout.HintIn(layout.List));
        ApplyMetrics();
        PlaceSlots();

        if ((Form == InventoryForm.Window) && ViewButton is { } view)
            Place(view, layout.View);

        WeightIcon.SetBounds(layout.Line.WeightIcon);
        WeightText.SetBounds(layout.Line.Weight);
        GoldText.SetBounds(layout.Line.Gold);
        GoldBag.SetBounds(layout.GoldBag);
        Place(CompactButton, layout.Compact);
        Place(HomeButton, layout.Home);
        Place(EndButton, layout.End);
        Place(QuestItemsButton, layout.QuestItems);
        Place(CurrencyButton, layout.Currency);
    }

    //the boxes of the weight and the gold
    protected override void DrawChrome(SpriteBatch spriteBatch, Rectangle bounds)
    {
        base.DrawChrome(spriteBatch, bounds);

        if (Layout is not { Line: var line })
            return;

        DrawBox(line.WeightBox);
        DrawBox(line.GoldBox);

        void DrawBox(Rectangle box)
        {
            box.Offset(bounds.Location);
            DrawSlotBox(spriteBatch, box, ThemeRoles.HudInventoryBox, ThemeRoles.HudBox);
        }
    }

    //the slots of the rows that show, from the first row that shows; the other slots hide. A hidden slot under the pointer
    //ends the hover
    private void PlaceSlots()
    {
        if (Layout is not { } layout)
            return;

        ScrollBar.Visible = ListView || (Form == InventoryForm.Window);
        EmptyHint.Visible = Placed.Count == 0;

        var hoveredPlace = PlaceOfHovered();
        var shown = Placed.Skip(Rows.Offset * Columns).Take(Rows.Viewport * Columns).ToArray();

        //only a slot with no place hides: a hide ends the hover and the press of a slot
        foreach (var slot in Slots.Except(shown))
            slot.Visible = false;

        for (var i = 0; i < shown.Length; i++)
        {
            shown[i].Visible = true;
            shown[i].SetBounds(ListView ? layout.RowAt(i) : layout.SlotAt(i));
        }

        //the hovered slot moved or hid, so another one is under the pointer: the hover ends until the dispatcher finds it. A
        //slot that keeps its place keeps the hover, because it gets no new enter
        if (HoveredSlot is not null && (PlaceOfHovered() != hoveredPlace))
        {
            HoveredSlot = null;
            RaiseHover();
        }

        ShowRowButtons();
    }

    private Rectangle? PlaceOfHovered()
        => HoveredSlot is { } hovered && Slots[hovered - 1] is { Visible: true } slot ? new Rectangle(slot.X, slot.Y, slot.Width, slot.Height) : null;

    //H and E go to the first and the last rows: each is enabled while the grid can move that way
    private void ShowRowButtons()
    {
        HomeButton.SetEnabled(Rows.Offset > 0);
        EndButton.SetEnabled(Rows.Offset < Rows.Max);
    }

    //the wheel moves the rows one row each notch; the grid of the panel shows every row
    public override void OnMouseScroll(MouseScrollEvent e)
    {
        if (Rows.WheelNotch(e.Delta))
            e.Handled = true;

        base.OnMouseScroll(e);
    }

    private TextButton AddButton(string name, string text)
    {
        var button = new TextButton(text, MainHudLayout.INVENTORY_BUTTON_WIDTH, ButtonTier.Small) { Name = name };
        AddChild(button);

        return button;
    }

    private void ShowSlot(byte slot)
    {
        var data = Items.GetSlot(slot);
        var icon = data.IsOccupied ? IconSource(data.Sprite, data.Color) : null;

        Slots[slot - 1].Show(icon, data.Stackable ? data.Count : 0, data.Name);
    }

    private void OnSlotChanged(byte slot)
    {
        if (slot is 0 or > Inventory.MAX_SLOTS)
            return;

        var before = Slots[slot - 1].ItemName;
        ShowSlot(slot);
        NoteMove(before, Slots[slot - 1].ItemName);
        PlacedIsStale |= ListView && (Placed.Contains(Slots[slot - 1]) != Items.GetSlot(slot).IsOccupied);

        //the tooltip follows the item under the pointer: a used or a new item changes it
        if (slot == HoveredSlot)
            RaiseHover();
    }

    private void NoteMove(string before, string now)
    {
        if (before == now)
            return;

        if (before.Length > 0)
        {
            Moving.Add(before);
            MovingMs = 0;
        }

        MoveEnded |= Moving.Remove(now);
    }

    private void OnCleared()
    {
        for (byte slot = 1; slot <= Inventory.MAX_SLOTS; slot++)
            ShowSlot(slot);

        PlacedIsStale = ListView;

        if (HoveredSlot is not null)
            RaiseHover();
    }

    public override void Update(GameTime gameTime)
    {
        ShowLock();

        if (UsedSlot != HoveredSlot)
            UsedSlot = null;

        if (RowToHold() is var held && (held != HeldSlot))
        {
            HeldSlot = held;
            PlacedIsStale = true;
        }

        MovingMs += gameTime.ElapsedGameTime.TotalMilliseconds;

        if (MovingMs > MOVE_WAIT_MS)
            Moving.Clear();

        if (PlacedIsStale)
            BuildPlaced();

        //a swap of two items ends a move with no build
        MoveEnded = false;
        base.Update(gameTime);
    }

    //the dispatcher sends no enter during a drag, and a leave to the slot under the pointer when a drag starts, so no item
    //tooltip shows during a drag
    private void OnPointerChanged(byte slot, bool entered)
    {
        if (entered)
            HoveredSlot = slot;
        else if (HoveredSlot == slot)
            HoveredSlot = null;
        else
            return;

        RaiseHover();
    }

    private void RaiseHover() => HoverChanged?.Invoke(HoveredSlot is { } slot && Slots[slot - 1].Icon is not null ? slot : null);

    private void ShowAttributes()
    {
        WeightText.Text = HudFormat.Weight(Attributes.CurrentWeight, Attributes.MaxWeight);
        GoldText.Text = HudFormat.Number(Attributes.Gold);
    }

}

/// <summary>The two forms of <see cref="InventoryWindowControl" /> (BRIG-186).</summary>
internal enum InventoryForm
{
    /// <summary>The content of the Inventory panel: the row under the title and the full grid.</summary>
    Panel,

    /// <summary>The inside of the movable inventory window: the buttons in the title row, 4 rows showing and a scroll bar.</summary>
    Window
}
