#region
using Brigid.Controls.Components;
using Brigid.Rendering;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>The one setup of a line of text of the new HUD: centred in its height, no padding, in a theme colour role.</summary>
internal static class HudText
{
    /// <summary>
    ///     A label that does not take the mouse, so the control under it gets the hover and the click. The caller places it
    ///     and adds it.
    /// </summary>
    public static UILabel Label(string name, string role, HorizontalAlignment alignment = HorizontalAlignment.Left)
    {
        var label = new UILabel
        {
            Name = name,
            HorizontalAlignment = alignment,
            VerticalAlignment = VerticalAlignment.Center,
            PaddingLeft = 0,
            PaddingRight = 0,
            IsHitTestVisible = false
        };

        label.SetForegroundRole(role);

        return label;
    }

    /// <summary>
    ///     A text field of a window of the new HUD: the input text role, the focus fill of the input slots, at most
    ///     <paramref name="maxLength" /> characters. The caller places it and adds it to an <see cref="InputSlotPane" />,
    ///     which draws its slot.
    /// </summary>
    public static UITextBox Field(string name, int maxLength, bool digitsOnly = false)
    {
        var box = new UITextBox
        {
            Name = name,
            MaxLength = maxLength,
            DigitsOnly = digitsOnly,
            FocusedBackgroundColor = DialogPalette.InputFocus
        };

        box.SetForegroundRole(ThemeRoles.InputText);

        return box;
    }
}
