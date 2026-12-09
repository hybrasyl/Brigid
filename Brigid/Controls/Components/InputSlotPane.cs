#region
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.Components;

/// <summary>
///     A content pane that draws a dark, bordered "input slot" box behind each of its <see cref="UITextBox" />
///     children, so the fillable areas read as solid boxes. The legacy prefabs baked these into their background
///     art; the from-scratch modals draw them. A pane that is itself a form hosts one of these and adds its
///     fields to it, rather than inheriting — the chrome is a decorator, not a base class.
///     <para>
///         A themed pane draws the theme's <see cref="ThemeRoles.InputSlot" /> part behind each field, and
///         <see cref="ThemeRoles.InputSlotFocus" /> (else <see cref="ThemeRoles.InputSlot" />) behind the focused field. With
///         no part, it draws the flat box, with the border in the theme's <see cref="ThemeRoles.Divider" /> colour.
///     </para>
/// </summary>
public sealed class InputSlotPane : UIPanel
{
    private static readonly Color SlotFill = DialogPalette.SlotFill;

    /// <summary>
    ///     True for a pane whose field ends the typing on Enter or Escape (the filter of the Vault window, BRIG-198): the
    ///     focused field loses the focus and keeps its text, and the key goes no further. A focused field lets these keys
    ///     through to its pane only.
    /// </summary>
    public bool EndsTypingOnEnterOrEscape { get; init; }

    /// <summary>The fields of the pane give up the keys: the window that holds the pane closed.</summary>
    public void EndTyping()
    {
        foreach (var box in Children.OfType<UITextBox>())
            box.IsFocused = false;
    }

    /// <summary>
    ///     True for a pane whose focused field ends the typing on a press outside it (the windows of the new HUD): the
    ///     dispatcher does it before the press, so the press goes to what is under it (<see cref="InputDispatcher.EndTypingOnPressOutside" />).
    /// </summary>
    public bool EndsTypingOnPressOutside { get; init; }

    /// <summary>
    ///     Runs on each Enter that a focused field lets through to the pane (a multi-line field keeps its Enter), before
    ///     <see cref="EndsTypingOnEnterOrEscape" />. It returns true when it used the key: the form of the Mail window moves to
    ///     the next field.
    /// </summary>
    public Func<bool>? EnterPressed { get; init; }

    public override void OnKeyDown(KeyDownEvent e)
    {
        if ((e.Key == Keys.Enter) && EnterPressed is { } enter && enter())
        {
            e.Handled = true;

            return;
        }

        if (EndsTypingOnEnterOrEscape && (e.Key is Keys.Enter or Keys.Escape) && Children.OfType<UITextBox>().FirstOrDefault(box => box.IsFocused) is { } focused)
        {
            focused.IsFocused = false;
            e.Handled = true;

            return;
        }

        base.OnKeyDown(e);
    }

    public override void Draw(SpriteBatch spriteBatch)
    {
        if (!Visible)
            return;

        //the slots draw before base.Draw, which would refresh the clip only after them
        UpdateClipRect();

        //behind the children (drawn by base.Draw): a filled box per text field.
        foreach (var child in Children)
            if (child is UITextBox { Visible: true } box)
                DrawSlot(spriteBatch, new Rectangle(box.ScreenX, box.ScreenY, box.Width, box.Height), box.IsFocused);

        base.Draw(spriteBatch);
    }

    private void DrawSlot(SpriteBatch spriteBatch, Rectangle slot, bool focused)
    {
        if (focused
                ? TryDrawThemePart(spriteBatch, ThemeRoles.InputSlotFocus, slot, ThemeRoles.InputSlot)
                : TryDrawThemePart(spriteBatch, ThemeRoles.InputSlot, slot))
            return;

        DrawBorderedRect(spriteBatch, slot, SlotFill, ThemeColor(ThemeRoles.Divider));
    }
}
