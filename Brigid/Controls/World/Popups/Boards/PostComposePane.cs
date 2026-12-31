#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Data.Utilities;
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
    internal const int BODY_MAX_LENGTH = 10000;
    private const int SUBJECT_Y = FIELD_H + FIELD_GAP;
    private const int BODY_TOP = SUBJECT_Y + FIELD_H + FIELD_GAP;

    //hosts every text field, so the slot chrome is painted behind each of them.
    private readonly InputSlotPane Fields;

    private readonly UILabel PartyLabel;
    private readonly UITextBox PartyBox;
    private readonly UITextBox SubjectBox;
    private readonly ScrollingTextField BodyField;

    /// <summary>True when composing mail (the party row is an editable recipient) rather than a board post.</summary>
    public bool IsMail { get; private set; }

    /// <summary>The mail recipient. Empty for a board post, whose party row is the read-only author display.</summary>
    public string Recipient => IsMail ? PartyBox.Text : string.Empty;
    public string Subject => SubjectBox.Text;
    public string Body => BodyField.Box.Text;

    /// <summary>True while the body has the focus (a reply starts the typing there).</summary>
    internal bool BodyHasFocus => BodyField.Box.IsFocused;

    /// <param name="pane">The bounds of the pane.</param>
    /// <param name="hudWindow">
    ///     True in a window of the new HUD, which is not on the control stack: a press outside a field and Escape end the
    ///     typing, and Enter in a one-line field moves to the next field.
    /// </param>
    public PostComposePane(Rectangle pane, bool hudWindow = false)
    {
        Fields = hudWindow
            ? new InputSlotPane { Name = "fields", EndsTypingOnEnterOrEscape = true, EndsTypingOnPressOutside = true, EnterPressed = HandleEnter }
            : new InputSlotPane { Name = "fields" };
        AddChild(Fields);

        PartyLabel = AddFieldLabel("party_label", "To", 0);
        PartyBox = AddField("party", 0, RECIPIENT_MAX_LENGTH);
        AddFieldLabel("subject_label", "Subject", SUBJECT_Y);
        SubjectBox = AddField("subject", SUBJECT_Y, SUBJECT_MAX_LENGTH);

        BodyField = new ScrollingTextField("Body", "BodyScrollBar", BODY_MAX_LENGTH);
        Fields.AddChild(BodyField.Box);
        AddChild(BodyField.Bar);

        SetBounds(pane);
    }

    /// <summary>Places the pane; the fields take the width, and the body the height under the subject.</summary>
    public override void SetBounds(Rectangle bounds)
    {
        base.SetBounds(bounds);
        Fields.SetBounds(new Rectangle(0, 0, bounds.Width, bounds.Height));
        PartyBox.Width = Math.Max(0, bounds.Width - LABEL_W);
        SubjectBox.Width = PartyBox.Width;

        BodyField.Place(new Rectangle(0, BODY_TOP, bounds.Width, Math.Max(0, bounds.Height - BODY_TOP)));
    }

    private UILabel AddFieldLabel(string name, string text, int y)
    {
        var label = new UILabel
        {
            Name = name,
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
            BodyField.Sync();
    }

    /// <summary>
    ///     Resets the pane for a fresh compose. The first row is the mail recipient — editable for a new mail,
    ///     locked when <paramref name="party" /> pre-fills a reply — or, for a board post, the read-only author
    ///     display the legacy compose panel showed. With <paramref name="newMail" />, the recipient stays editable also when
    ///     <paramref name="party" /> fills it (a new mail that the close kept). A <paramref name="body" /> (a Diary note or
    ///     journal sent by mail) is cut to the most characters of a body.
    /// </summary>
    public void Reset(bool isMail, string? party, string subject = "", string body = "", bool newMail = false)
    {
        IsMail = isMail;
        BodyWasCut = body.Length > BODY_MAX_LENGTH;

        //editable only for a new mail: a reply's recipient is fixed, and a board post's row is the author.
        var editable = isMail && (newMail || string.IsNullOrEmpty(party));

        PartyLabel.Text = isMail ? "To" : "By";
        //this pane is a reused singleton: each box drops the last message's selection and undo
        PartyBox.ResetText(party ?? string.Empty);
        PartyBox.IsReadOnly = !editable;
        //a fixed recipient or author is in the less prominent text colour, so that it does not read as a field
        if (editable)
            PartyBox.SetForegroundRole(ThemeRoles.InputText);
        else
            PartyBox.SetForegroundRole(ThemeRoles.TextDisabled);
        PartyBox.IsTabStop = editable;

        SubjectBox.ResetText(subject);
        BodyField.Box.ResetText(TextCut.To(body, BODY_MAX_LENGTH));

        ClearFocus();

        //a reply has its subject, so the typing starts in the body
        if (editable)
            PartyBox.IsFocused = true;
        else if (subject.Length > 0)
            BodyField.Box.IsFocused = true;
        else
            SubjectBox.IsFocused = true;
    }

    /// <summary>True when the last <see cref="Reset" /> cut its body to <see cref="BODY_MAX_LENGTH" />.</summary>
    public bool BodyWasCut { get; private set; }

    /// <summary>Whether the post can be sent — mail needs a recipient, a board post needs nothing.</summary>
    public bool CanSend => !IsMail || !string.IsNullOrWhiteSpace(PartyBox.Text);

    /// <summary>Drops focus from every field (the modal calls this when the view is left).</summary>
    public void ClearFocus()
    {
        PartyBox.IsFocused = false;
        SubjectBox.IsFocused = false;
        BodyField.Box.IsFocused = false;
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
            BodyField.Box.IsFocused = true;

            return true;
        }

        //the body is multi-line: Enter inserts a newline there, so it is not ours to consume.
        return false;
    }
}
