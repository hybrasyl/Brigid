#region
using Brigid.Controls.Components;
using Brigid.Definitions;
using Brigid.Rendering;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     The preview of the UI font (BRIG-231): a sentence with each letter, in the active face at the size of the UI text. The
///     Options modal and the lobby's Config panel show it under their font buttons. A label wraps its text again when the
///     face changes, so the preview follows the button with no call.
/// </summary>
internal static class FontPreview
{
    public const string TEXT = "Six vain, jaded Mileth squires box Loures' hazy black watch for prize gold.";

    //the lines that the sentence takes at the width of each host, in every face
    private const int LINES = 2;

    public static UILabel Label(int width)
    {
        var label = ThemedText.Label("font_preview", ThemeRoles.Text);
        label.VerticalAlignment = VerticalAlignment.Top;
        label.WordWrap = true;
        label.Width = width;
        label.Height = LINES * TextRenderer.CHAR_HEIGHT;
        label.Text = TEXT;

        return label;
    }
}
