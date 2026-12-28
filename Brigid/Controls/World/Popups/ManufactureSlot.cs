#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
#endregion

namespace Brigid.Controls.World.Popups;

/// <summary>
///     An icon slot of the Manufacture window (BRIG-156 E4): the recipe, or the item that the player adds. The slot of the
///     added item takes a drop of an inventory item, and a double click takes the item off.
/// </summary>
internal sealed class ManufactureSlot : HudItemSlotControl
{
    private readonly bool TakesItem;

    /// <param name="takesItem">True for the slot of the added item.</param>
    public ManufactureSlot(string name, bool takesItem)
        : base(usable: true)
    {
        Name = name;
        TakesItem = takesItem;
    }

    /// <summary>The lines of the tooltip of the slot.</summary>
    public required Func<IReadOnlyList<TooltipLine>> TooltipLines { get; init; }

    protected override string SlotRole => ThemeRoles.HudInventorySlot;

    /// <summary>An item of this inventory slot dropped on the slot.</summary>
    public event Action<byte>? ItemDropped;

    /// <summary>A double click on the item in the slot.</summary>
    public event Action? RemoveRequested;

    /// <summary>Shows <paramref name="icon" />, or an empty slot for null.</summary>
    public void Show(IconTexture? icon) => SetIcon(icon);

    public override void OnDoubleClick(DoubleClickEvent e)
    {
        if (TakesItem && (e.Button == MouseButton.Left))
            RemoveRequested?.Invoke();

        e.Handled = true;
    }

    protected override bool TakesDrop(object? payload) => TakesItem && payload is ItemDragPayload;

    protected override void HandleDrop(DragDropEvent e)
    {
        if (!TakesDrop(e.Payload))
            return;

        ItemDropped?.Invoke(((ItemDragPayload)e.Payload!).Slot);
        e.Handled = true;
    }

    protected override void OnPointer(bool entered)
    {
        if (ITooltipHost.Above(this) is not { } host)
            return;

        if (entered)
            host.ShowTooltip(this, TooltipLines);
        else
            host.HideTooltip(this);
    }
}
