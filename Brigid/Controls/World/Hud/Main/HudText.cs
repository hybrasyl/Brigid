#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Systems.Keybinds;
using Microsoft.Xna.Framework;
using Brigid.Rendering;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>The one setup of a line of text of the new HUD: centred in its height, no padding, in a theme colour role.</summary>
internal static class HudText
{
    /// <summary>The text of a header that folds the rows under it: "+" when folded, else "-", then the name.</summary>
    public static string FoldHeader(string name, bool folded) => $"{(folded ? "+" : "-")} {name}";

    /// <summary>A label that does not take the mouse: <see cref="ThemedText.Label" />, the one setup of a primitive's text line.</summary>
    public static UILabel Label(string name, string role, HorizontalAlignment alignment = HorizontalAlignment.Left)
        => ThemedText.Label(name, role, alignment);

    /// <summary>
    ///     A tool button of a window toolbar of the new HUD (the Mail and Diary windows): <see cref="MainHudLayout.WINDOW_TOOL" />
    ///     square, with its tooltip, added to <paramref name="parent" />. The caller places it.
    /// </summary>
    public static TextButton Tool(UIPanel parent, string name, string text, string tooltip, Action clicked)
    {
        var tool = new TextButton(text, MainHudLayout.WINDOW_TOOL, ButtonTier.Small)
        {
            Name = name,
            TooltipLines = ButtonTooltip.Text(tooltip)
        };

        tool.Clicked += () => clicked();
        parent.AddChild(tool);

        return tool;
    }

    /// <summary>
    ///     Shows <paramref name="tools" /> in <paramref name="toolbar" />, from the left, or from the right end with the
    ///     first at the end, and returns their count. A null tool is left out.
    /// </summary>
    public static int PlaceTools(Rectangle toolbar, bool fromRight, params TextButton?[] tools)
    {
        var index = 0;

        foreach (var tool in tools)
        {
            if (tool is null)
                continue;

            tool.Visible = true;
            tool.SetBounds(fromRight ? MainHudLayout.ToolFromRight(toolbar, index++) : MainHudLayout.ToolAt(toolbar, index++));
        }

        return index;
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

    //a longer key name draws in the small text, so that it stays in its slot
    private const int MAX_NORMAL_SLOT_KEY = 3;

    /// <summary>Shows the key of slot <paramref name="index" /> (<see cref="KeybindCatalog.ShortKeyText" />) in <paramref name="label" />.</summary>
    public static void ShowSlotKey(UILabel label, int index)
    {
        var key = KeybindCatalog.ShortKeyText(Keybinds.SlotCommands[index]);
        label.TextSize = key.Length > MAX_NORMAL_SLOT_KEY ? TextSize.Small : TextSize.Normal;
        label.Text = key;
    }
}
