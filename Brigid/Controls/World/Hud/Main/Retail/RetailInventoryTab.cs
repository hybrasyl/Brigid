#region
using Brigid.Controls.Components;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main.Retail;

/// <summary>
///     The Inventory tab of a retail layout (BRIG-156 D-E12): the inventory slots in rows of twelve, and the gold bag in the
///     last cell that shows, in place of its slot, as on retail. The first row shows the number keys. It reads the inventory
///     at each update, so pack art that reads late shows. The actions are those of the Inventory window.
/// </summary>
internal sealed class RetailInventoryTab : UIPanel
{
    private readonly Inventory Items;
    private readonly Func<ushort, DisplayColor, IconTexture?> IconSource;
    private readonly InventorySlotControl[] Slots = new InventorySlotControl[Inventory.MAX_SLOTS];

    public RetailInventoryTab(Inventory items, Func<ushort, DisplayColor, IconTexture?>? iconSource = null)
    {
        Items = items;
        IconSource = iconSource ?? HudItemSlotControl.ItemIcon;
        Name = "inventory_tab";
        IsPassThrough = true;

        for (var i = 0; i < Slots.Length; i++)
        {
            var slot = new InventorySlotControl((byte)(i + 1), true);
            slot.UseRequested += number => UseRequested?.Invoke(number);
            slot.SwapRequested += (from, to) => SwapRequested?.Invoke(from, to);
            slot.PointerChanged += Point;

            if (i < RetailTabLayout.COLUMNS)
                slot.ShowKey(i);

            Slots[i] = slot;
            AddChild(slot);
        }

        Gold = new GoldBagControl { ShowsSlot = true };
        AddChild(Gold);
        LayOut(3);
    }

    /// <summary>A double click on an item: use it.</summary>
    public event Action<byte>? UseRequested;

    /// <summary>An item of the first slot dropped on the second slot.</summary>
    public event Action<byte, byte>? SwapRequested;

    /// <summary>An equipped item dropped on the tab: take it off. The server puts it in the first free slot.</summary>
    public event Action<EquipmentSlot>? UnequipRequested;

    /// <summary>The slot of the item under the pointer changed; null for none.</summary>
    public event Action<byte?>? HoverChanged;

    /// <summary>True while a compact waits for the server: the slots take no action.</summary>
    public Func<bool> Locked { get; set; } = static () => false;

    internal GoldBagControl Gold { get; }

    internal InventorySlotControl SlotAt(byte slot) => Slots[slot - 1];

    /// <summary>Places the cells for <paramref name="rows" /> rows.</summary>
    public void LayOut(int rows)
    {
        var last = rows * RetailTabLayout.COLUMNS - 1;

        for (var i = 0; i < Slots.Length; i++)
        {
            Slots[i].Visible = i < last;
            Slots[i].SetBounds(RetailTabLayout.Cell(i, rows));
        }

        Gold.SetBounds(RetailTabLayout.Cell(last, rows));
    }

    //a slot does not use this payload, so the drop comes here; the area gives the drops between the cells
    public override void OnDragDrop(DragDropEvent e)
    {
        if (e.Payload is not EquipmentDragPayload equipped)
            return;

        UnequipRequested?.Invoke(equipped.Slot);
        e.Handled = true;
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);
        Refresh();
    }

    internal void Refresh()
    {
        var locked = Locked();

        foreach (var slot in Slots)
        {
            ref readonly var item = ref Items.GetSlot(slot.Slot);
            var had = slot.Icon is not null;
            slot.Locked = locked;
            slot.Show(item.IsOccupied ? IconSource(item.Sprite, item.Color) : null, item.Stackable ? item.Count : 0, item.Name);

            //an item that comes or goes under a still pointer changes the tooltip
            if (slot.PointerOn && (had != slot.Icon is not null))
                Point(slot.Slot, true);
        }
    }

    private void Point(byte slot, bool entered) => HoverChanged?.Invoke(entered && Slots[slot - 1].Icon is not null ? slot : null);
}
