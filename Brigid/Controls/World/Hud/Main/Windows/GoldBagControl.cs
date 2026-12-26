#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>
///     The gold bag of the Inventory window (BRIG-150): the <see cref="ThemeRoles.IconInventoryGoldBag" /> icon. A press
///     and a move start a drag with a <see cref="GoldDragPayload" />, which drops or gives gold.
///     A click does nothing and does not reach the world under the window.
/// </summary>
internal sealed class GoldBagControl : UIPanel
{
    private const int SLOT_INSET = 4;

    private readonly RoleIcon Icon = new() { Name = "icon", Role = ThemeRoles.IconInventoryGoldBag };

    /// <summary>True for a bag in the box of an inventory slot, as on the Inventory tab of a retail layout.</summary>
    public bool ShowsSlot { get; init; }

    public GoldBagControl()
    {
        Name = "gold_bag";
        AddChild(Icon);
    }

    public override void SetBounds(Rectangle bounds)
    {
        base.SetBounds(bounds);
        var inset = ShowsSlot ? SLOT_INSET : 0;
        Icon.SetBounds(new Rectangle(inset, inset, Math.Max(0, bounds.Width - 2 * inset), Math.Max(0, bounds.Height - 2 * inset)));
    }

    protected override void DrawChrome(SpriteBatch spriteBatch, Rectangle bounds)
    {
        if (ShowsSlot)
            DrawSlotBox(spriteBatch, bounds, ThemeRoles.HudInventorySlot);
    }

    public override void OnClick(ClickEvent e) => e.Handled = true;

    public override void OnDragStart(DragStartEvent e)
    {
        if (e.Button == MouseButton.Left)
            e.Payload = new GoldDragPayload();
    }
}
