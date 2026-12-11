#region
using Brigid.Rendering;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.Components;

/// <summary>
///     Shared colour palette for the from-scratch (asset-free) modernized dialog panels — the merchant/bank browser
///     (<see cref="World.Popups.Dialog.BankShopPanel" />), the Aisling list
///     (<see cref="World.Popups.WorldList.WorldListControl" />), and the <c>TextButton</c> primitive they share.
///     One home so the modernized-dialog look can't drift between panels. Panels keep locally-named constants that alias
///     these values, so a retune happens here once.
/// </summary>
internal static class DialogPalette
{
    //full-window backdrop behind the main menu when no theme supplies a background
    public static readonly Color Backdrop = new(12, 14, 22);

    //unread mail and a highlighted post (the post rows, the Mail button's border, BRIG-155): a colour that carries
    //meaning, so a theme does not change it
    public static readonly Color Unread = Color.Yellow;

    //window frame + bands
    public static readonly Color FrameFill = new(6, 8, 14, 240);
    public static readonly Color FrameBorder = new(150, 126, 78);
    public static readonly Color Divider = new(64, 56, 36);
    public static readonly Color Title = new(226, 202, 120);

    //list rows + selection; the alternate fill shades every second row of a read-only list (the Currency and Quest
    //Items lists of the new HUD)
    public static readonly Color RowHoverFill = new(38, 40, 48);
    public static readonly Color RowSelectedFill = new(74, 58, 22);
    public static readonly Color RowAlternateFill = new(24, 26, 34);
    public static readonly Color SelectedText = new(255, 208, 96);

    //vertical text tabs
    public static readonly Color TabIdleFill = new(24, 26, 34);
    public static readonly Color TabSelectedFill = new(74, 58, 22);

    //ability requirements the player does not meet: the scarlet of the legacy legend palette (LegendColor.Scarlet), as a
    //literal, so that it needs no dat file and has its value before the palette loads
    public static readonly Color RequirementUnmet = new(203, 0, 23);

    //the dark box behind a text field or a preview
    public static readonly Color SlotFill = new(0, 0, 0, 205);

    //a form's error line; light enough to read on a dark fill and on theme art
    public static readonly Color ErrorText = new(255, 128, 104);

    //TextButton states
    public static readonly Color ButtonIdleFill = new(30, 32, 42);
    public static readonly Color ButtonHoverFill = new(52, 54, 66);
    public static readonly Color ButtonPressFill = new(74, 58, 22);

    /// <summary>The flat fill of a button in a state: pressed, else hovered, else idle.</summary>
    public static Color ButtonFill(bool pressed, bool hovered) => pressed ? ButtonPressFill : hovered ? ButtonHoverFill : ButtonIdleFill;
    public static readonly Color DisabledText = new(96, 96, 96);

    //the main menu title shadow and status line
    public static readonly Color TitleShadow = new(0, 0, 0, 153);
    public static readonly Color StatusText = new(176, 180, 192);
    public static readonly Color UpdateLink = Color.Red;
    public static readonly Color UpdateLinkHover = Color.OrangeRed;

    //the recessed groove of a flat slider or scroll bar
    public static readonly Color Groove = new(18, 18, 22, 235);

    //the flat text colour: plain text and the text in a field
    public static readonly Color Text = Color.White;

    //the fill of a focused text field
    public static readonly Color InputFocus = RowHoverFill;

    //the meters of the new HUD (BRIG-148): the empty part of a meter, and the fills. The fills carry meaning (health is red,
    //mana is blue), so they are literal and not theme colour roles
    public static readonly Color MeterTrack = new(21, 28, 35);
    public static readonly Color HealthFill = new(178, 58, 51);
    public static readonly Color ManaFill = new(47, 98, 181);
    public static readonly Color ExperienceFill = new(217, 164, 65);

    //the experience meter at the level cap: the full bar on Hybrasyl, or the ability experience on retail
    public static readonly Color CapFill = ManaFill;

    /// <summary>
    ///     The flat value of a <c>ui_theme</c> colour role: the one colour that every control uses for <paramref name="role" />
    ///     when it is not themed or the theme does not set that colour (BRIG-122 D4).
    /// </summary>
    public static Color ForRole(string role) => role switch
    {
        ThemeRoles.Text         => Text,
        ThemeRoles.TextDisabled => DisabledText,
        ThemeRoles.TextSelected => SelectedText,
        ThemeRoles.TextTitle    => Title,
        ThemeRoles.TextError    => ErrorText,
        ThemeRoles.Divider      => Divider,
        ThemeRoles.Border       => FrameBorder,
        ThemeRoles.RowHover     => RowHoverFill,
        ThemeRoles.RowSelected  => RowSelectedFill,
        ThemeRoles.RowAlternate => RowAlternateFill,
        ThemeRoles.InputText    => Text,
        ThemeRoles.InputFocus   => InputFocus,
        _                       => throw new ArgumentOutOfRangeException(nameof(role), role, "not a ui_theme colour role")
    };
}
