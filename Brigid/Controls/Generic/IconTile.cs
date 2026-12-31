#region
using Brigid.Controls.Components;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     An icon role on the face of an <see cref="IconButton" /> that is not a button: it names the value beside it, takes no
///     mouse and does not change its look (BRIG-251).
/// </summary>
public sealed class IconTile : UIPanel
{
    private const int ICON_INSET = 1;

    private readonly RoleIcon Icon;

    public IconTile(string role)
    {
        IsHitTestVisible = false;
        BackgroundColor = DialogPalette.ButtonFill(false, false);
        BorderColor = DialogPalette.FrameBorder;
        Icon = new RoleIcon { Name = "icon", Role = role, OnButton = ButtonFaceState.Normal };
        AddChild(Icon);
    }

    public override void SetBounds(Rectangle bounds)
    {
        base.SetBounds(bounds);
        Icon.PlaceIn(bounds, ICON_INSET);
    }

    protected internal override Color? DrawnBorderColor => ThemeColor(ThemeRoles.Border);

    protected override void DrawChrome(SpriteBatch spriteBatch, Rectangle bounds)
    {
        if (!TryDrawThemePart(spriteBatch, ThemeRoles.ButtonNormal, bounds))
            base.DrawChrome(spriteBatch, bounds);
    }
}
