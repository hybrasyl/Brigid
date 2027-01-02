#region
using Brigid.Controls.Components;
using Brigid.Definitions;
using Brigid.Rendering;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>The one setup of a line of text of the primitives: centred in its height, no padding, in a theme colour role.</summary>
public static class ThemedText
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
    ///     Gives <paramref name="label" /> the look of the title of a window or a menu (BRIG-251): the title colour, and the
    ///     button font with its capitals in the middle of the row. A title that is too wide draws smaller.
    /// </summary>
    public static void AsWindowTitle(UILabel label)
    {
        label.SetForegroundRole(ThemeRoles.TextTitle);
        label.FontStyle = FontStyle.Button;
        label.CentersCapitals = true;
        label.FitMargin = 0;
    }
}
