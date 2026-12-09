#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.World.Popups.Boards;

/// <summary>
///     The compose view — the single pane replacing both <c>ArticleSendControl</c> (<c>_nartin</c>) and
///     <c>MailSendControl</c> (<c>_nmails</c>). A party row (the mail recipient, or the author on a board post),
///     a subject row, and a multi-line body with its own scrollbar. The legacy panels overlaid their bar on a
///     black strip baked into the art at a hardcoded (483, 65, 214); here the bar is laid out from the pane rect
///     like any other control, and the field boxes are painted by an <see cref="InputSlotPane" /> the fields live
///     in rather than by background art.
/// </summary>
internal sealed class PostComposePane : UIPanel
{
    private const int FIELD_H = 20;
    private const int FIELD_GAP = 6;
    private const int LABEL_W = 64;
    private const int RECIPIENT_MAX_LENGTH = 24;
    private const int SUBJECT_MAX_LENGTH = BoardText.SUBJECT_MAX_LENGTH;
    private const int BODY_MAX_LENGTH = 10000;
    private const int SUBJECT_Y = FIELD_H + FIELD_GAP;
    private const int BODY_TOP = SUBJECT_Y + FIELD_H + FIELD_GAP;

    //hosts every text field, so the slot chrome is painted behind each of them.
    private readonly InputSlotPane Fields;

    private readonly UILabel PartyLabel;
    private readonly UITextBox PartyBox;
    private readonly UITextBox SubjectBox;
    private readonly UITextBox BodyBox;
    private readonly ScrollBarControl BodyScrollBar;

    /// <summary>True when composing mail (the party row is an editable recipient) rather than a board post.</summary>
    public bool IsMail { get; private set; }

    /// <summary>The mail recipient. Empty for a board post, whose party row is the read-only author display.</summary>
    public string Recipient => IsMail ? PartyBox.Text : string.Empty;
    public string Subject => SubjectBox.Text;
    public string Body => BodyBox.Text;

    /// <summary>True while the body has the focus (a reply starts the typing there).</summary>
    internal bool BodyHasFocus => BodyBox.IsFocused;

    /// <param name="pane">The bounds of the pane.</param>
    /// <param name="hudWindow">
    ///     True in a window of the new HUD, which is not on the control stack: a press outside a field and Escape end the
    ///     typing, and Enter in a one-line field moves to the next field.
    /// </param>
    public PostComposePane(Rectangle pane, bool hudWindow = false)
    {
        Fields = hudWindow
            ? new InputSlotPane { EndsTypingOnEnterOrEscape = true, EndsTypingOnPressOutside = true, EnterPressed = HandleEnter }
            : new InputSlotPane();
        AddChild(Fields);

        PartyLabel = AddFieldLabel("To", 0);
        PartyBox = AddField("Party", 0, RECIPIENT_MAX_LENGTH);
        AddFieldLabel("Subject", SUBJECT_Y);
        SubjectBox = AddField("Subject", SUBJECT_Y, SUBJECT_MAX_LENGTH);

        BodyBox = new UITextBox
        {
            Name = "Body",
            X = 0,
            Y = BODY_TOP,
            IsMultiLine = true,
            IsSelectable = true,
            MaxLength = BODY_MAX_LENGTH,
            IsTabStop = true
        };
        BodyBox.SetForegroundRole(ThemeRoles.InputText);

        Fields.AddChild(BodyBox);

        BodyScrollBar = new ScrollBarControl
        {
            Name = "BodyScrollBar",
            Y = BODY_TOP
        };

        TextBoxScrollSync.Wire(BodyBox, BodyScrollBar);
        AddChild(BodyScrollBar);

        SetBounds(pane);
    }

    /// <summary>Places the pane; the fields take the width, and the body the height under the subject.</summary>
    public override void SetBounds(Rectangle bounds)
    {
        base.SetBounds(bounds);
        Fields.SetBounds(new Rectangle(0, 0, bounds.Width, bounds.Height));
        PartyBox.Width = Math.Max(0, bounds.Width - LABEL_W);
        SubjectBox.Width = PartyBox.Width;

        var bodyHeight = Math.Max(0, bounds.Height - BODY_TOP);
        BodyBox.Width = Math.Max(0, bounds.Width - ScrollBarControl.DEFAULT_WIDTH);
        BodyBox.Height = bodyHeight;
        BodyScrollBar.X = BodyBox.Width;
        BodyScrollBar.Height = bodyHeight;
    }

    private UILabel AddFieldLabel(string text, int y)
    {
        var label = new UILabel
        {
            X = 0,
            Y = y,
            Width = LABEL_W,
            Height = FIELD_H,
            PaddingLeft = 0,
            PaddingTop = 0,
            Text = text,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };

        label.SetForegroundRole(ThemeRoles.TextTitle);
        Fields.AddChild(label);

        return label;
    }

    private UITextBox AddField(string name, int y, int maxLength)
    {
        var box = new UITextBox
        {
            Name = name,
            X = LABEL_W,
            Y = y,
            Height = FIELD_H,
            MaxLength = maxLength,
            FocusedBackgroundColor = DialogPalette.InputFocus,
            VerticalAlignment = VerticalAlignment.Center,
            IsTabStop = true
        };

        box.SetForegroundRole(ThemeRoles.InputText);
        Fields.AddChild(box);

        return box;
    }

    /// <summary>
    ///     Keeps the scrollbar range and thumb in sync with the editable body as it changes.
    /// </summary>
    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);

        if (Visible)
            TextBoxScrollSync.Sync(BodyBox, BodyScrollBar);
    }

    /// <summary>
    ///     Resets the pane for a fresh compose. The first row is the mail recipient — editable for a new mail,
    ///     locked when <paramref name="party" /> pre-fills a reply — or, for a board post, the read-only author
    ///     display the legacy compose panel showed.
    /// </summary>
    public void Reset(bool isMail, string? party, string subject = "")
    {
        IsMail = isMail;

        //editable only for a new mail: a reply's recipient is fixed, and a board post's row is the author.
        var editable = isMail && string.IsNullOrEmpty(party);

        PartyLabel.Text = isMail ? "To" : "By";
        PartyBox.Text = party ?? string.Empty;
        PartyBox.IsReadOnly = !editable;
        //a fixed recipient or author is in the less prominent text colour, so that it does not read as a field
        if (editable)
            PartyBox.SetForegroundRole(ThemeRoles.InputText);
        else
            PartyBox.SetForegroundRole(ThemeRoles.TextDisabled);
        PartyBox.IsTabStop = editable;

        SubjectBox.Text = subject;

        BodyBox.Text = string.Empty;
        BodyBox.ScrollOffset = 0;
        BodyBox.CursorPosition = 0;

        //this pane is a reused singleton — drop undo so Ctrl+Z can't resurrect a prior message's contents
        PartyBox.ResetUndoHistory();
        SubjectBox.ResetUndoHistory();
        BodyBox.ResetUndoHistory();

        ClearFocus();

        //a reply has its subject, so the typing starts in the body
        if (editable)
            PartyBox.IsFocused = true;
        else if (subject.Length > 0)
            BodyBox.IsFocused = true;
        else
            SubjectBox.IsFocused = true;
    }

    /// <summary>Whether the post can be sent — mail needs a recipient, a board post needs nothing.</summary>
    public bool CanSend => !IsMail || !string.IsNullOrWhiteSpace(PartyBox.Text);

    /// <summary>Drops focus from every field (the modal calls this when the view is left).</summary>
    public void ClearFocus()
    {
        PartyBox.IsFocused = false;
        SubjectBox.IsFocused = false;
        BodyBox.IsFocused = false;
    }

    /// <summary>
    ///     Advances focus from the recipient/subject line to the next field on Enter, matching the legacy compose
    ///     panels. Returns true when the key was consumed. Tab traversal is left to the panel's own tab-stop walk.
    /// </summary>
    public bool HandleEnter()
    {
        if (PartyBox.IsFocused)
        {
            PartyBox.IsFocused = false;
            SubjectBox.IsFocused = true;

            return true;
        }

        if (SubjectBox.IsFocused)
        {
            SubjectBox.IsFocused = false;
            BodyBox.IsFocused = true;

            return true;
        }

        //the body is multi-line: Enter inserts a newline there, so it is not ours to consume.
        return false;
    }
}
