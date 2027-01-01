#region
using Brigid.Controls.Components;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>
///     A slot of the Inventory window (BRIG-150): the <see cref="ThemeRoles.HudInventorySlot" /> part, the icon of the item,
///     and the count of a stack of more than one at the bottom right (<see cref="HudItemSlotControl" /> draws the rest). On
///     an item a double click raises <see cref="UseRequested" />, and a drag carries an
///     <see cref="ItemDragPayload" />; a drop of an item from another slot raises <see cref="SwapRequested" />. A slot past
///     the inventory size of today is dimmed and takes no item and no drop. A drop of another payload goes on to the window.
///     While the inventory is locked (<see cref="Locked" />) the slot shows dimmed, and a double click, a drag and a drop do
///     nothing. In the list view (<see cref="ShowsAsRow" />, BRIG-220) the slot is a row with the icon at half size, the
///     name and the count, as a <see cref="StockRow" />; each action stays the same.
/// </summary>
internal sealed class InventorySlotControl : HudItemSlotControl
{
    private readonly UILabel NameText;

    /// <param name="slot">The inventory slot, from 1.</param>
    /// <param name="usable">False for a slot past the inventory size of today.</param>
    public InventorySlotControl(byte slot, bool usable)
        : base(usable, showsCount: true)
    {
        Slot = slot;
        Name = $"slot_{slot}";
        NameText = HudText.Label("name", ThemeRoles.Text);
        NameText.Visible = false;
        AddChild(NameText);
    }

    /// <summary>The inventory slot, from 1.</summary>
    public byte Slot { get; }

    /// <summary>True while a compact waits for the server: the slot names an item that the player does not see there.</summary>
    public bool Locked { get; set; }

    /// <summary>True for a row of the list view, false for a slot of the grid. Set it before the bounds.</summary>
    public bool ShowsAsRow
    {
        get => NameText.Visible;
        set => NameText.Visible = value;
    }

    internal string NameShown => ShowsAsRow ? NameText.Text : string.Empty;

    protected override string SlotRole => ThemeRoles.HudInventorySlot;

    protected override bool Dimmed => base.Dimmed || Locked;

    /// <summary>A double click on an item: use it.</summary>
    public event Action<byte>? UseRequested;

    /// <summary>An item of the first slot dropped on the second slot.</summary>
    public event Action<byte, byte>? SwapRequested;

    /// <summary>The pointer came on the slot (true) or went off it (false).</summary>
    public event Action<byte, bool>? PointerChanged;

    //the last item that the slot had, and whether the slot was empty at an update since then
    private string LastItem = string.Empty;
    private bool ShowedEmpty;

    /// <summary>The name of the item that shows, or an empty string for an empty slot.</summary>
    public string ItemName => NameText.Text;

    /// <summary>Shows the item <paramref name="icon" />, or an empty slot for null, with the count of a stack.</summary>
    /// <param name="count">The count to show; a count of 1 or less does not show.</param>
    /// <param name="name">The name of the item, which a row shows.</param>
    public void Show(IconTexture? icon, uint count, string? name = null)
    {
        NameText.Text = name ?? string.Empty;

        //another item in the slot, or an item in a slot that showed empty: a click before it and a click after it are no
        //double click, which would use the item. The server can take an item out and put it back at once (a used stack),
        //which is no other item
        if ((ItemName.Length > 0) && ((ItemName != LastItem) || ShowedEmpty))
        {
            MarkRebound();
            LastItem = ItemName;
            ShowedEmpty = false;
        }

        SetIcon(icon);
        ShowCount(Icon is not null ? count : 0);
    }

    public override void Update(GameTime gameTime)
    {
        ShowedEmpty |= ItemName.Length == 0;
        base.Update(gameTime);
    }

    public override void OnDoubleClick(DoubleClickEvent e)
    {
        if ((e.Button != MouseButton.Left) || Icon is null)
            return;

        if (!Locked)
            UseRequested?.Invoke(Slot);

        e.Handled = true;
    }

    public override void OnDragStart(DragStartEvent e)
    {
        if (!Locked)
            base.OnDragStart(e);
    }

    protected override bool TakesDrop(object? payload) => !Locked && payload is ItemDragPayload;

    protected override object DragPayloadOf(IconTexture icon) => new ItemDragPayload(Slot, icon.Texture);

    //a drop of an item on the window ends here, so it does not go to the ground under the window
    protected override void HandleDrop(DragDropEvent e)
    {
        if (e.Payload is not ItemDragPayload item)
            return;

        if (Usable && !Locked && (item.Slot != Slot))
            SwapRequested?.Invoke(item.Slot, Slot);

        e.Handled = true;
    }

    public override void SetBounds(Rectangle bounds)
    {
        base.SetBounds(bounds);
        NameText.SetBounds(StockRow.NameIn(bounds.Width, bounds.Height));
    }

    protected override Rectangle CountIn(int width, int height) => ShowsAsRow ? StockRow.CountIn(width, height) : base.CountIn(width, height);

    protected override void DrawFace(SpriteBatch spriteBatch, Rectangle bounds)
    {
        if (!ShowsAsRow)
        {
            base.DrawFace(spriteBatch, bounds);

            return;
        }

        if (PointerOn)
            DrawRectClipped(spriteBatch, bounds, ThemeColor(ThemeRoles.RowHover));

        if (Icon is { } icon)
            StockRow.DrawIcon(spriteBatch, icon, bounds);
    }

    protected override void OnPointer(bool entered) => PointerChanged?.Invoke(Slot, entered);
}
