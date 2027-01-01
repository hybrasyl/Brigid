#region
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.Components;

/// <summary>The state of a button or a tab face. A selected tab, and the button of an open window, are pressed.</summary>
public enum ButtonFaceState
{
    Normal,
    Hover,
    Pressed,
    Disabled
}

/// <summary>
///     The look of the text and the icon on a button or a tab (BRIG-251). A <c>ui_theme</c> pack can make them look cut into
///     the face: a text with a soft dark edge, and an icon with dark lines, a lighter fill and a light edge under it. Each
///     colour is optional, and with none of them, or with no theme, a text and an icon draw as they do on a panel.
/// </summary>
internal static class ButtonLook
{
    //the move of a pressed text or icon, in logical px on each axis
    private const int PRESS_OFFSET = 1;

    /// <summary>
    ///     The colour role that a text with <paramref name="role" /> draws in on a button face. Only the plain and the
    ///     disabled text have a button colour: a selected or a marked text keeps its own.
    /// </summary>
    public static string TextRole(UIElement host, ButtonFaceState state, string role)
        => role switch
        {
            ThemeRoles.TextDisabled when Has(host, ThemeRoles.ButtonTextDisabled)                                  => ThemeRoles.ButtonTextDisabled,
            ThemeRoles.Text when (state == ButtonFaceState.Pressed) && Has(host, ThemeRoles.ButtonTextPressed)        => ThemeRoles.ButtonTextPressed,
            ThemeRoles.Text when Has(host, ThemeRoles.ButtonText)                                                 => ThemeRoles.ButtonText,
            _                                                                                                     => role
        };

    /// <summary>
    ///     The colour of the edge round a text, on a button face in <paramref name="state" /> or on a panel (null), or null for
    ///     none: a disabled text is flat.
    /// </summary>
    public static Color? TextEdge(UIElement host, ButtonFaceState? state, string? role)
        => (state == ButtonFaceState.Disabled) || (role == ThemeRoles.TextDisabled)
            ? null
            : ColorOf(host, state is null ? ThemeRoles.TextEdge : ThemeRoles.ButtonTextEdge);

    /// <summary>
    ///     True when the theme gives the disabled text its own colour. That colour is for the faded face of a disabled button
    ///     and cannot be read on a raised one, so a disabled tab and a dimmed button then draw the disabled face too.
    /// </summary>
    public static bool FadesDisabled(UIElement host) => Has(host, ThemeRoles.ButtonTextDisabled);

    /// <summary>
    ///     How far a text or an icon moves right and down on a pressed face: 1 px when the theme gives the pressed text a
    ///     colour, because its pressed face is sunk; else 0.
    /// </summary>
    public static int PressOffset(UIElement host, ButtonFaceState state)
        => (state == ButtonFaceState.Pressed) && Has(host, ThemeRoles.ButtonTextPressed) ? PRESS_OFFSET : 0;

    /// <summary>
    ///     Draws an icon role on a button face. A theme's own image for the role draws as it is; Brigid's image takes the
    ///     colours of the theme (<see cref="PaintOf" />). Returns false when there is no art. <paramref name="clip" /> is the
    ///     clip of the button: an icon on a pressed face moves out of its own bounds.
    /// </summary>
    public static bool DrawIcon(SpriteBatch spriteBatch, UIElement host, string role, Rectangle bounds, Rectangle clip, ButtonFaceState state)
    {
        bounds = IconBounds(host, bounds, state);

        return IconArt.TryDraw(spriteBatch, role, bounds, Rectangle.Intersect(bounds, clip), PaintOf(host, role, state));
    }

    /// <summary>The place of an icon on a button face: moved with a pressed one (<see cref="PressOffset" />).</summary>
    internal static Rectangle IconBounds(UIElement host, Rectangle bounds, ButtonFaceState state)
    {
        var press = PressOffset(host, state);
        bounds.Offset(press, press);

        return bounds;
    }

    /// <summary>The colours of an icon role on a button face. A disabled icon has the one disabled colour.</summary>
    internal static IconPaint PaintOf(UIElement host, string role, ButtonFaceState state)
    {
        if (state == ButtonFaceState.Disabled)
            return IconPaint.Flat(
                ColorOf(host, ThemeRoles.ButtonTextDisabled)
                ?? ColorOf(host, ThemeRoles.TextDisabled)
                ?? DialogPalette.ForRole(ThemeRoles.TextDisabled));

        if (!host.IsThemed || IconArt.HasOwnColours(role))
            return new IconPaint(IconArt.ColourOf(role));

        var fill = state switch
        {
            ButtonFaceState.Hover   => ColorOf(host, ThemeRoles.ButtonIconFillHover),
            ButtonFaceState.Pressed => ColorOf(host, ThemeRoles.ButtonIconFillPressed),
            _                   => null
        };

        return new IconPaint(
            ColorOf(host, role) ?? ColorOf(host, ThemeRoles.ButtonIcon) ?? IconArt.ColourOf(role),
            fill ?? ColorOf(host, ThemeRoles.ButtonIconFill),
            ColorOf(host, ThemeRoles.ButtonIconEdge));
    }

    private static bool Has(UIElement host, string role) => host.TryGetThemeColor(role, out _);

    private static Color? ColorOf(UIElement host, string role) => host.TryGetThemeColor(role, out var color) ? color : null;
}
