#region
using Brigid.Controls.Components;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>
///     A line of the new HUD in the theme's divider colour: in the bottom area, under the effect bar and between the hotbar
///     row and the button row, and in the Mail window, between a reply's original and the reply; on the Tools tab
///     of a retail layout, in the border colour, between the skills and the spells. It does not take the mouse.
/// </summary>
internal sealed class DividerLine : UIPanel
{
    private readonly string ColorRole;

    public DividerLine(Rectangle bounds, string colorRole = ThemeRoles.Divider)
    {
        ColorRole = colorRole;
        SetBounds(bounds);
        BackgroundColor = DialogPalette.ForRole(colorRole);
        IsHitTestVisible = false;
    }

    protected internal override Color? DrawnBackgroundColor => ThemeColor(ColorRole);
}
