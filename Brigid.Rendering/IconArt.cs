#region
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Rendering;

/// <summary>
///     Draws the new art of an icon role (<c>icon.*</c>, for example <c>icon.status.awake</c>): the part of the installed
///     <c>ui_theme</c> pack, else Brigid's own image (<see cref="BuiltInArt" />). The caller draws its legacy art when this
///     gives false.
///     <para>
///         An icon is content, not the look of a panel. So the theme part shows on every host, also on a host that does not
///         take the theme (<c>UseTheme</c>), in the same way as the ability, item and legend mark icon packs. Do not draw an
///         icon role through <c>UIElement.TryDrawThemePart</c>, which shows a part only on a themed host.
///     </para>
/// </summary>
public static class IconArt
{
    /// <summary>
    ///     True when the theme has a usable image for <paramref name="role" />, or Brigid has one. A caller that reads its
    ///     legacy art only when there is no new art uses this.
    /// </summary>
    public static bool Has(string role) => ThemeArt.HasPart(role) || BuiltInArt.Has(role);

    /// <summary>
    ///     Draws the new art for <paramref name="role" /> into a logical rectangle, clipped to <paramref name="clip" />. Call
    ///     from the native UI pass. Returns false, and draws nothing, when there is no new art. <paramref name="builtInTint" />
    ///     tints Brigid's own image in place of <paramref name="tint" />, so a host can dim its default art and show a theme's
    ///     art as the theme draws it. Brigid's own image takes the theme's colour for icons (<see cref="ColourOf" />) under
    ///     the tint.
    /// </summary>
    public static bool TryDraw(SpriteBatch spriteBatch, string role, Rectangle bounds, Rectangle clip, Color? tint = null, Color? builtInTint = null)
        => ThemeArt.TryDraw(spriteBatch, role, bounds, clip, tint: tint)
           || BuiltInArt.TryDraw(spriteBatch, role, bounds, clip, Multiply(ColourOf(role), builtInTint ?? tint));

    /// <summary>
    ///     Draws the new art for <paramref name="role" /> with <paramref name="paint" />: an icon on a button face. The theme's
    ///     own image draws in its own colours, or in the one colour of a flat paint. False when there is no new art.
    /// </summary>
    public static bool TryDraw(SpriteBatch spriteBatch, string role, Rectangle bounds, Rectangle clip, in IconPaint paint)
    {
        if (ThemeArt.TryDraw(spriteBatch, role, bounds, clip, tint: paint.TintsThemeArt ? paint.Lines : null))
            return true;

        if (!BuiltInArt.Has(role))
            return false;

        var fillRole = BuiltInArt.FillOf(role);

        if (paint.Edge is { } edge)
        {
            BuiltInArt.TryDraw(spriteBatch, role, bounds, clip, edge, EdgeDrop);

            if ((fillRole is not null) && paint.Fill is not null)
                BuiltInArt.TryDraw(spriteBatch, fillRole, bounds, clip, edge, EdgeDrop);
        }

        BuiltInArt.TryDraw(spriteBatch, role, bounds, clip, paint.Lines);

        //over the lines: the fill of a solid icon lies on its shape
        if ((fillRole is not null) && paint.Fill is { } fill)
            BuiltInArt.TryDraw(spriteBatch, fillRole, bounds, clip, fill);

        return true;
    }

    //the edge shows one native px under the shape for each two of the pass scale, as the edge of a text
    private static int EdgeDrop => Math.Max(1, (int)MathF.Round(FontEngine.Instance.NativeScale.Y / 2f));

    /// <summary>
    ///     The theme's colour for Brigid's own image of <paramref name="role" />: the colour with the name of the role, else the
    ///     <see cref="ThemeRoles.Icon" /> colour for an icon with white lines. Null keeps the colours of the image.
    /// </summary>
    public static Color? ColourOf(string role)
        => ThemeArt.TryGetColor(role, out var own) ? own
            : !HasOwnColours(role) && ThemeArt.TryGetColor(ThemeRoles.Icon, out var all) ? all : null;

    /// <summary>
    ///     True for an icon whose colours carry a meaning (gold, the latency, an accepted trade): the general icon colours do
    ///     not change it.
    /// </summary>
    public static bool HasOwnColours(string role)
        => role is ThemeRoles.IconHudGold or ThemeRoles.IconInventoryGoldBag or ThemeRoles.IconTradeAccepted or ThemeRoles.IconTradeNotAccepted
           || role.StartsWith("icon.hud.latency.", StringComparison.Ordinal);

    private static Color? Multiply(Color? color, Color? tint)
        => (color is { } a) && (tint is { } b)
            ? new Color(a.R * b.R / 255, a.G * b.G / 255, a.B * b.B / 255, a.A * b.A / 255)
            : color ?? tint;
}
