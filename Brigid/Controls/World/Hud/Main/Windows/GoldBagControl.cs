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
///     The gold bag of the Inventory window (BRIG-150): the <see cref="ThemeRoles.IconInventoryGoldBag" /> icon on a button
///     face, because the player can take hold of it, or in the box of an inventory slot. A press and a move start a drag with a
///     <see cref="GoldDragPayload" />, which drops or gives gold.
///     A click does nothing and does not reach the world under the window.
/// </summary>
internal sealed class GoldBagControl : ButtonBase
{
    private const int SLOT_INSET = 4;
    private const int BUTTON_INSET = 1;

    private readonly RoleIcon Icon = new() { Name = "icon", Role = ThemeRoles.IconInventoryGoldBag };

    /// <summary>True for a bag in the box of an inventory slot, as on the Inventory tab of a retail layout.</summary>
    public bool ShowsSlot { get; init; }

    public GoldBagControl()
    {
        Name = "gold_bag";
        BorderColor = DialogPalette.FrameBorder;
        TooltipLines = ButtonTooltip.Text("Gold (drag it to give or drop gold)");
        AddChild(Icon);
    }

    public override void SetBounds(Rectangle bounds)
    {
        base.SetBounds(bounds);
        Icon.PlaceIn(bounds, ShowsSlot ? SLOT_INSET : BUTTON_INSET);
    }

    protected override void DrawChrome(SpriteBatch spriteBatch, Rectangle bounds)
    {
        if (ShowsSlot)
            DrawSlotBox(spriteBatch, bounds, ThemeRoles.HudInventorySlot);
        else
            base.DrawChrome(spriteBatch, bounds);
    }

    protected internal override Color? DrawnBackgroundColor => DialogPalette.ButtonFill(ShowsPressed, Hovered);

    protected internal override Color? DrawnBorderColor => ThemeColor(ThemeRoles.Border);

    public override void Draw(SpriteBatch spriteBatch)
    {
        Icon.OnButton = ShowsSlot ? null : State;
        base.Draw(spriteBatch);
    }

    public override void OnClick(ClickEvent e) => e.Handled = true;

    public override void OnDragStart(DragStartEvent e)
    {
        if (e.Button == MouseButton.Left)
            e.Payload = new GoldDragPayload();
    }
}
