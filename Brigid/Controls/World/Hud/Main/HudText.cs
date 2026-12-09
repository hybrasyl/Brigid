#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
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
    ///     A tool button of a window toolbar of the new HUD (the Mail and Diary windows): <see cref="MainHudLayout.MAIL_TOOL" />
    ///     square, with its tooltip, added to <paramref name="parent" />. The caller places it.
    /// </summary>
    public static TextButton Tool(UIPanel parent, string name, string text, string tooltip, Action clicked)
    {
        var tool = new TextButton(text, MainHudLayout.MAIL_TOOL, MainHudLayout.MAIL_TOOL)
        {
            Name = name,
            TooltipLines = ButtonTooltip.Text(tooltip)
        };

        tool.Clicked += () => clicked();
        parent.AddChild(tool);

        return tool;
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
