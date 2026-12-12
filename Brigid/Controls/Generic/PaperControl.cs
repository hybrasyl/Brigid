#region
using Brigid.Controls.Components;
using Brigid.Controls.Scrolling;
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     The server's papers (BRIG-203), in the look of the Paper modal (<see cref="TextPopupControl" />): <c>0x35</c> shows
///     a read-only paper, and <c>0x1B</c> an editable paper that is bound to an inventory slot. They take the place of the
///     legacy notepad. Every HUD shows them.
///     <list type="bullet">
///         <item>
///             The packet sets the size of the text area in tiles of 16 px. The modal is no smaller than the Paper modal
///             (330 by 200) and no larger than its viewport, and the text scrolls. A new viewport sizes it again.
///         </item>
///         <item>In the text of a paper, a tab is a line break.</item>
///         <item>
///             An editable paper raises <see cref="OnSave" /> with its slot and its text when it closes, and when a new paper
///             takes its place, but only when the player changed the text. The field takes at most 3500 characters. A longer
///             text from the server is not sent when it is not changed, and is cut to 3500 characters when it is. Each paper starts with a new field: no
///             undo to the text before it, and no selection.
///         </item>
///         <item>
///             <see cref="Discard" /> closes an editable paper with no save, when its world server is gone (a transfer or a
///             lost connection): the slot names an item of that server.
///         </item>
///     </list>
///     Escape closes the paper. Space and Enter also close a read-only paper; the field of an editable paper takes them.
/// </summary>
public sealed class PaperControl : CenteredModalPanel
{
    //a paper's size comes in tiles; the retail text limit of a paper
    private const int TILE = 16;
    private const int MAX_NOTE_LENGTH = 3500;

    private readonly TextView Text;
    private readonly UITextBox NoteBox;
    private readonly ScrollBarControl NoteBar;

    private bool Editable;
    private byte NoteSlot;
    private string OpenedNote = string.Empty;
    private int WidthTiles;
    private int HeightTiles;

    public PaperControl()
        : base("Paper", TextPopupControl.PANEL_W, TextPopupControl.PANEL_H, ModalFrame.TitleRow)
    {
        Name = "paper";
        IsModal = true;

        Text = new TextView();
        AddChild(Text.Scroll);

        NoteBox = new UITextBox
        {
            Name = "note",
            IsMultiLine = true,
            MaxLength = MAX_NOTE_LENGTH,
            IsSelectable = true,
            FocusedBackgroundColor = DialogPalette.InputFocus,
            Visible = false
        };
        NoteBox.SetForegroundRole(ThemeRoles.InputText);
        AddChild(NoteBox);

        NoteBar = new ScrollBarControl
        {
            Name = "note_scrollbar",
            Visible = false
        };
        AddChild(NoteBar);
        TextBoxScrollSync.Wire(NoteBox, NoteBar);

        LayoutContent();
    }

    /// <summary>True while an editable paper shows. Internal for the tests.</summary>
    internal bool IsEditable => Visible && Editable;

    /// <summary>The text of the paper. Internal for the tests.</summary>
    internal string ShownText => Editable ? NoteBox.Text : Text.Label.Text;

    /// <summary>The text field of the editable paper. Internal for the tests.</summary>
    internal UITextBox NoteField => NoteBox;

    /// <summary>
    ///     Raised when an editable paper closes or a new paper takes its place. The parameters are its inventory slot and
    ///     its text, with each line break as a tab.
    /// </summary>
    public event NotepadSavedHandler? OnSave;

    /// <summary>
    ///     Shows a read-only paper (<c>0x35</c>) whose text area is <paramref name="width" /> by <paramref name="height" />
    ///     tiles; <paramref name="centered" /> centres each line.
    /// </summary>
    public void ShowPaper(string text, int width, int height, bool centered)
    {
        Open(editable: false, width, height);
        Text.Show(FromWire(text), centered);
        ShowOrRaise();
    }

    /// <summary>
    ///     Shows an editable paper (<c>0x1B</c>) bound to the inventory <paramref name="slot" />, whose text area is
    ///     <paramref name="width" /> by <paramref name="height" /> tiles, with the cursor at the start of the text.
    /// </summary>
    public void ShowEditablePaper(byte slot, string text, int width, int height)
    {
        Open(editable: true, width, height);
        NoteSlot = slot;
        OpenedNote = FromWire(text);
        NoteBox.ResetText(OpenedNote);
        ShowOrRaise();
        NoteBox.IsFocused = true;
    }

    //a tab is a line break in the text of a paper
    private static string FromWire(string text) => text.Replace('\t', '\n');

    //an open editable paper is saved before a new paper takes its place, so its edits are not lost
    private void Open(bool editable, int width, int height)
    {
        if (IsEditable)
            Save();

        Editable = editable;
        WidthTiles = width;
        HeightTiles = height;

        Text.Scroll.Visible = !editable;
        NoteBox.Visible = editable;
        NoteBar.Visible = editable;

        if (!editable)
            NoteBox.IsFocused = false;

        Fit();
    }

    //the text area of the packet, with the scroll bar beside it, no smaller than the Paper modal and no larger than the
    //viewport
    private void Fit()
    {
        var viewport = ViewportBounds;
        var width = WidthTiles * TILE + 2 * PADDING + ScrollBarControl.DEFAULT_WIDTH;
        var height = ContentTop + HeightTiles * TILE + PADDING;

        Resize(
            Math.Clamp(width, TextPopupControl.PANEL_W, Math.Max(TextPopupControl.PANEL_W, viewport.Width)),
            Math.Clamp(height, TextPopupControl.PANEL_H, Math.Max(TextPopupControl.PANEL_H, viewport.Height)));
        LayoutContent();
    }

    protected override void OnViewportChanged() => Fit();

    //a note that the player did not change is not sent; a changed note is cut to the retail limit
    private void Save()
    {
        if (NoteBox.Text != OpenedNote)
            OnSave?.Invoke(NoteSlot, CutToLimit(NoteBox.Text).Replace('\n', '\t'));
    }

    //the cut does not split a surrogate pair
    private static string CutToLimit(string text)
    {
        if (text.Length <= MAX_NOTE_LENGTH)
            return text;

        var length = char.IsHighSurrogate(text[MAX_NOTE_LENGTH - 1]) ? MAX_NOTE_LENGTH - 1 : MAX_NOTE_LENGTH;

        return text[..length];
    }

    /// <summary>Closes the paper; an editable paper does not save.</summary>
    public void Discard() => Close(save: false);

    private void Close(bool save)
    {
        if (!Visible)
            return;

        if (Editable)
        {
            NoteBox.IsFocused = false;

            if (save)
                Save();
        }

        base.Hide();
    }

    public override void Hide() => Close(save: true);

    //the focus must not stay on a disposed field
    public override void Dispose()
    {
        NoteBox.IsFocused = false;

        base.Dispose();
    }

    //the text fills the content area; the field of an editable paper has its scroll bar at its right
    protected override void LayoutContent()
    {
        var content = ContentBounds;

        Text.Layout(content);
        NoteBox.SetBounds(new Rectangle(content.X, content.Y, content.Width - ScrollBarControl.DEFAULT_WIDTH, content.Height));
        NoteBar.SetBounds(new Rectangle(content.Right - ScrollBarControl.DEFAULT_WIDTH, content.Y, ScrollBarControl.DEFAULT_WIDTH, content.Height));
    }

    public override void Update(GameTime gameTime)
    {
        if (Visible)
        {
            if (Editable)
                TextBoxScrollSync.Sync(NoteBox, NoteBar);
            else
                Text.Rewrap();
        }

        base.Update(gameTime);
    }

    public override void OnKeyDown(KeyDownEvent e)
    {
        //the field of an editable paper takes Space and Enter; Alt+Enter changes the window size
        if (!Editable && (e.Key is Keys.Space || ((e.Key == Keys.Enter) && !e.Alt)))
        {
            Hide();
            e.Handled = true;

            return;
        }

        //Escape closes; the base takes every other key
        base.OnKeyDown(e);
    }

    //the wheel scrolls the text from anywhere on the paper, not only over the text
    public override void OnMouseScroll(MouseScrollEvent e)
    {
        if (Editable)
            NoteBox.OnMouseScroll(e);
        else
            Text.Scroll.OnMouseScroll(e);

        e.Handled = true;
    }
}
