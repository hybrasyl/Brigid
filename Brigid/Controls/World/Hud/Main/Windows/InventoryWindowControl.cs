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
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>
///     The content of the Inventory window of the new HUD (BRIG-150, BRIG-186, BRIG-127 D32, D33): one row with Q and
///     the coin button, the weight icon and the weight, the full gold amount and the gold bag, and C, H and E at the
///     right; then a grid of 8 by 8 slots, slot 1 at the top left and the numbers across each row. The slots past the inventory size of today
///     (<see cref="Inventory.MAX_SLOTS" />) show dimmed. C compacts the items to the first slots, and a right click to
///     the last slots, with one swap for each move (<see cref="InventoryCompact" />). The swaps go out together, and the
///     inventory locks until the server answers them: the slots show dimmed and take no use, drag or drop, and C is
///     disabled. H and E go to the first and the last row or page; the grid
///     shows every slot of today, so they stay disabled until the inventory grows past 64. Q and the coin button ask
///     for the Quest Items and the Currency lists (<see cref="InventoryListModal" />). The window lays out from the size of its
///     content (<see cref="MainHudLayout.InventoryIn" />). A slot shows again when the
///     inventory changes it, and every slot when the inventory clears. The same content in the
///     <see cref="InventoryForm.Window" /> form is the inside of the movable inventory window (BRIG-186,
///     <see cref="MainHudLayout.MovableInventoryIn" />): the buttons in the title row, 4 of the 8 rows showing with a slim
///     scroll bar and the wheel, H and E to the first and the last rows, and the weight and the gold on a bottom line.
/// </summary>
internal sealed class InventoryWindowControl : HudWindowContent
{
    /// <summary>The slots of the grid.</summary>
    public const int SLOTS = MainHudLayout.INVENTORY_COLUMNS * MainHudLayout.INVENTORY_ROWS;

    private readonly Inventory Items;
    private readonly PlayerAttributes Attributes;
    private readonly Func<ushort, DisplayColor, IconTexture?> IconSource;
    private readonly InventorySlotControl[] Slots = new InventorySlotControl[SLOTS];
    private readonly RoleIcon WeightIcon = new() { Name = "weight_icon", Role = ThemeRoles.IconHudWeight };
    private readonly UILabel WeightText;
    private readonly UILabel GoldText;
    private readonly Func<bool> IsLocked;
    private readonly Func<object?> ActiveDrag;
    private readonly ScrollModel Rows = new();
    private readonly HudScrollBar? ScrollBar;
    private InventoryLayout? Layout;
    private int FirstRowPlaced;
    private bool ShownLocked;

    /// <param name="items">The inventory.</param>
    /// <param name="attributes">The player's attributes, which hold the weight and the gold.</param>
    /// <param name="iconSource">The icon of an item sprite in a colour; null for the icons of <see cref="UiRenderer" />.</param>
    /// <param name="locked">True while a compact waits for the server; null for never.</param>
    /// <param name="activeDrag">The payload of the drag that is active, or null; null for the dispatcher's.</param>
    /// <param name="form">The panel content, or the inside of the movable inventory window.</param>
    public InventoryWindowControl(
        Inventory items,
        PlayerAttributes attributes,
        Func<ushort, DisplayColor, IconTexture?>? iconSource = null,
        Func<bool>? locked = null,
        Func<object?>? activeDrag = null,
        InventoryForm form = InventoryForm.Panel)
    {
        ActiveDrag = activeDrag ?? (() => InputDispatcher.Instance?.ActiveDragPayload);
        Form = form;
        Name = form == InventoryForm.Panel ? "inventory_window" : "movable_inventory";
        Items = items;
        Attributes = attributes;
        IconSource = iconSource ?? HudItemSlotControl.ItemIcon;
        IsLocked = locked ?? (() => false);

        for (var i = 0; i < Slots.Length; i++)
        {
            var slot = new InventorySlotControl((byte)(i + 1), i < Inventory.MAX_SLOTS);
            slot.UseRequested += number => UseRequested?.Invoke(number);
            slot.SwapRequested += (from, to) => SwapRequested?.Invoke(from, to);
            slot.PointerChanged += OnPointerChanged;
            Slots[i] = slot;
            AddChild(slot);
        }

        AddChild(WeightIcon);
        WeightText = HudText.Label("weight", ThemeRoles.Text);
        AddChild(WeightText);
        GoldText = HudText.Label("gold", ThemeRoles.Text, HorizontalAlignment.Right);
        AddChild(GoldText);
        AddChild(GoldBag);

        CompactButton = AddButton("compact", "C");
        CompactButton.Clicked += () => Compact(false);
        CompactButton.RightClicked += () => Compact(true);
        HomeButton = AddButton("home", "H");
        HomeButton.Clicked += () => Rows.ScrollToStart();
        EndButton = AddButton("end", "E");
        EndButton.Clicked += () => Rows.ScrollToEnd();
        QuestItemsButton = AddButton("quest_items", "Q");
        QuestItemsButton.Clicked += () => ListRequested?.Invoke(InventoryListKind.QuestItems);

        CurrencyButton = new IconButton(
            ThemeRoles.IconHudGold,
            new Rectangle(0, 0, MainHudLayout.INVENTORY_BUTTON_WIDTH, MainHudLayout.INVENTORY_BUTTON_HEIGHT))
        {
            Name = "currency"
        };
        CurrencyButton.Clicked += () => ListRequested?.Invoke(InventoryListKind.Currency);
        AddChild(CurrencyButton);

        if (form == InventoryForm.Window)
        {
            ScrollBar = new HudScrollBar(Rows, Rectangle.Empty, ThemeRoles.HudWindowScrollTrack, ThemeRoles.HudWindowScrollThumb);
            AddChild(ScrollBar);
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

    /// <summary>Q or the coin button: the world screen opens the list over the window.</summary>
    public event Action<InventoryListKind>? ListRequested;

    /// <summary>An item of the Equipment window dropped on the window (BRIG-151): the world screen takes it off.</summary>
    public event Action<EquipmentSlot>? UnequipRequested;

    /// <summary>An item of the Vault window dropped on the window (BRIG-198): the world screen withdraws the item of that name.</summary>
    public event Action<string>? StockDropped;

    /// <summary>The panel content, or the inside of the movable inventory window.</summary>
    public InventoryForm Form { get; }

    /// <summary>The first row that shows; 0 while every row shows.</summary>
    internal int FirstRowShown => Rows.Offset;

    /// <summary>The slim scroll bar of the window form, or null for the panel.</summary>
    internal HudScrollBar? RowScrollBar => ScrollBar;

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

    /// <summary>The pointer is no longer on a slot: the window closed under it.</summary>
    public void ClearHover()
    {
        if (HoveredSlot is null)
            return;

        HoveredSlot = null;
        HoverChanged?.Invoke(null);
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

        ScrollBar?.SetBounds(layout.ScrollBar);
        Rows.SetMetrics(MainHudLayout.INVENTORY_ROWS, layout.RowsShown);
        PlaceSlots();

        WeightIcon.SetBounds(layout.WeightIcon);
        WeightText.SetBounds(layout.Weight);
        GoldText.SetBounds(layout.Gold);
        GoldBag.SetBounds(layout.GoldBag);
        Place(CompactButton, layout.Compact);
        Place(HomeButton, layout.Home);
        Place(EndButton, layout.End);
        Place(QuestItemsButton, layout.QuestItems);
        Place(CurrencyButton, layout.Currency);
    }

    //the slots of the rows that show, from the first row that shows; the other slots hide. A hidden slot under the pointer
    //ends the hover
    private void PlaceSlots()
    {
        if (Layout is not { } layout)
            return;

        var first = Rows.Offset * MainHudLayout.INVENTORY_COLUMNS;
        var last = first + layout.RowsShown * MainHudLayout.INVENTORY_COLUMNS;

        for (var i = 0; i < Slots.Length; i++)
        {
            var shown = (i >= first) && (i < last);
            Slots[i].Visible = shown;

            if (shown)
                Slots[i].SetBounds(layout.SlotAt(i - first));
        }

        //the rows moved under the pointer, so the slot under it is another one: the hover ends until the pointer moves,
        //as it does for a slot that hid
        if ((HoveredSlot is { } hovered) && ((Rows.Offset != FirstRowPlaced) || !Slots[hovered - 1].Visible))
        {
            HoveredSlot = null;
            RaiseHover();
        }

        FirstRowPlaced = Rows.Offset;

        ShowRowButtons();
    }

    //H and E go to the first and the last rows: each is enabled while the grid can move that way
    private void ShowRowButtons()
    {
        HomeButton.SetEnabled(Rows.Offset > 0);
        EndButton.SetEnabled(Rows.Offset < Rows.Max);
    }

    //the wheel moves the rows of the window form one row each notch; the panel shows every row
    public override void OnMouseScroll(MouseScrollEvent e)
    {
        if (Rows.CanScroll && (e.Delta != 0))
        {
            Rows.WheelBy(Math.Sign(e.Delta));
            e.Handled = true;
        }

        base.OnMouseScroll(e);
    }

    private TextButton AddButton(string name, string text)
    {
        var button = new TextButton(text, MainHudLayout.INVENTORY_BUTTON_WIDTH, MainHudLayout.INVENTORY_BUTTON_HEIGHT) { Name = name };
        AddChild(button);

        return button;
    }

    private void ShowSlot(byte slot)
    {
        var data = Items.GetSlot(slot);
        var icon = data.IsOccupied ? IconSource(data.Sprite, data.Color) : null;

        Slots[slot - 1].Show(icon, data.Stackable ? data.Count : 0);
    }

    private void OnSlotChanged(byte slot)
    {
        if (slot is 0 or > Inventory.MAX_SLOTS)
            return;

        ShowSlot(slot);

        //the tooltip follows the item under the pointer: a used or a new item changes it
        if (slot == HoveredSlot)
            RaiseHover();
    }

    private void OnCleared()
    {
        for (byte slot = 1; slot <= Inventory.MAX_SLOTS; slot++)
            ShowSlot(slot);

        if (HoveredSlot is not null)
            RaiseHover();
    }

    //a drag that starts on a slot hides the tooltip of that slot at once: the pointer is still on it
    public override void Update(GameTime gameTime)
    {
        ShowLock();

        if ((HoveredSlot is not null) && (ActiveDrag() is not null))
        {
            HoveredSlot = null;
            RaiseHover();
        }

        base.Update(gameTime);
    }

    private void OnPointerChanged(byte slot, bool entered)
    {
        //during a drag no item tooltip shows, as on the classic inventory: the drag icon is what the player looks at
        if (ActiveDrag() is not null)
        {
            if (HoveredSlot is null)
                return;

            HoveredSlot = null;
            RaiseHover();

            return;
        }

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
