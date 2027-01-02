#region
using Brigid.Controls.Components;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     An icon that draws the new art of its <c>icon.*</c> role (<see cref="IconArt" />: the <c>ui_theme</c> part, else
///     Brigid's own image) in its bounds, on every host, themed or not. With no art for the role it draws nothing. It does
///     not take the mouse; its host does.
/// </summary>
public sealed class RoleIcon : UIElement
{
    public RoleIcon() => IsHitTestVisible = false;

    /// <summary>The icon role to draw, or null for none.</summary>
    public string? Role { get; set; }

    /// <summary>
    ///     The state of the button face under the icon, or null for an icon that is not on one. The icon then takes the
    ///     colours of the theme for a button (<see cref="ButtonLook" />).
    /// </summary>
    internal ButtonFaceState? OnButton { get; set; }

    /// <summary>Places the icon in a host of the size of <paramref name="host" />, <paramref name="inset" /> px from each edge.</summary>
    internal void PlaceIn(Rectangle host, int inset)
        => SetBounds(new Rectangle(inset, inset, Math.Max(0, host.Width - 2 * inset), Math.Max(0, host.Height - 2 * inset)));

    public override void Draw(SpriteBatch spriteBatch)
    {
        if (!Visible)
            return;

        base.Draw(spriteBatch);

        if ((ClipRect.Width <= 0) || (ClipRect.Height <= 0) || Role is null)
            return;

        var bounds = new Rectangle(ScreenX, ScreenY, Width, Height);

        if (OnButton is { } state)
            ButtonLook.DrawIcon(spriteBatch, this, Role, bounds, ParentClip, state);
        else
            IconArt.TryDraw(spriteBatch, Role, bounds, ClipRect);
    }
}
