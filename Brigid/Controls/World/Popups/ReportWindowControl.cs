#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Controls.World.Hud.Main;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Systems.Reports;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Popups;

/// <summary>
///     The Report window (BRIG-229): a bug report or feedback for the Hybrasyl team. A bug report also has the report block,
///     which the player can read and change, with the end of the debug log when its box is checked. A close keeps the text
///     until the report is sent or the session ends. While a send waits, the fields are read-only.
/// </summary>
internal sealed class ReportWindowControl : TooltipModal
{
    public const int WIDTH = 360;
    public const int HEIGHT = 340;

    private const int LABEL_H = 14;
    private const int FIELD_H = 18;
    private const int KIND_H = 16;
    private const int KIND_LABEL_W = 40;
    private const int KIND_W = 140;
    private const int GAP = 3;
    private const int LABEL_GAP = 1;
    private const int BLOCK_H = 60;

    /// <summary>The note takes two lines: the longest one does not fit one line in any face.</summary>
    internal const int NOTE_LINES = 2;

    internal const string SENDING = "Sending the report...";
    internal const string NO_ANSWER = "Not sent: no answer from the report server. Try Send again, or use Copy.";
    internal const string TOO_MANY = "Not sent: there are too many reports now. Try again later.";
    internal const string REFUSED = "Not sent: the server did not take this report. You can still use Copy.";
    internal const string NO_LOG = "There is no debug log on this computer.";
    internal const string LOG_NOT_READ = "The debug log cannot be read, so the report does not have it.";
    internal const string LOG_NOT_FOUND = "The log was changed, so the box cannot find it. Take it out by hand.";
    internal const string FOLDER_NOT_OPENED = "The log folder did not open.";
    internal const string NOT_COPIED = "The report did not go to the clipboard.";
    internal const string COPIED = "The report is on the clipboard.";
    internal const string NOT_SENT = "Your report was not sent. The Report window still has it.";

    private readonly ReportDesk Desk;
    private readonly Func<ReportFacts> Facts;
    private readonly Func<ScrubFacts> Names;

    private readonly UILabel KindLabel;
    private readonly DropDown KindPicker;
    private readonly InputSlotPane Fields;
    private readonly UILabel TitleLabel;
    private readonly UILabel TextLabel;
    private readonly UILabel BlockLabel;
    private readonly UILabel ContactLabel;
    private readonly UITextBox TitleBox;
    private readonly ScrollingTextField TextField;
    private readonly ScrollingTextField BlockField;
    private readonly UITextBox ContactBox;
    private readonly LabeledCheckBox LogCheck;
    private readonly UILabel Note;
    private readonly TextButton SendButton;
    private readonly TextButton CopyButton;
    private readonly TextButton LogFolderButton;

    //the tops of the rows that bound the description, in the window
    private int TextY;
    private int BlockLabelY;
    private int ContactLabelY;

    //the block as the client made it: a block that is not this one has a change of the player
    private string MadeBlock = string.Empty;

    //the log as the client put it in the block, and the log that the box took out: a check puts that one back, so a line
    //that the player took out of it does not come back
    private string MadeLog = string.Empty;
    private string? TakenLog;

    //what the note line says in place of the thanks: an error, or the copy that worked
    private (string Text, bool IsError)? Status;

    //the texts of the last check for Send, which runs at each update
    private (string Title, string Text) Checked = (string.Empty, string.Empty);
    private bool IsComplete;

    /// <summary>A stored report closed the window: the thanks, with its reference.</summary>
    public event Action<string>? Stored;

    /// <summary>A send of a closed window failed: the message, whose click opens the window again.</summary>
    public event Action<string>? FailedWhileClosed;

    public ReportWindowControl(ReportDesk desk, Func<ReportFacts> facts, Func<ScrubFacts> names)
        : base("Report", WIDTH, HEIGHT)
    {
        Name = "report_window";
        IsModal = true;
        Desk = desk;
        Facts = facts;
        Names = names;

        Fields = new InputSlotPane { Name = "fields", EndsTypingOnEnterOrEscape = true, EndsTypingOnPressOutside = true, EnterPressed = EnterInTitle };
        AddChild(Fields);

        TitleLabel = AddLabel("title_label");
        TitleLabel.Text = "Title";
        TitleBox = AddField("report_title", Report.TITLE_MAX);
        TextLabel = AddLabel("text_label");
        TextField = AddScrollingField("text", Report.TEXT_MAX);
        BlockLabel = AddLabel("block_label");
        BlockLabel.Text = "The report holds (you can change it)";
        BlockField = AddScrollingField("block", ReportBlock.MAX_BYTES);
        ContactLabel = AddLabel("contact_label");
        ContactLabel.Text = "How can we reach you? (optional)";
        ContactBox = AddField("contact", Report.CONTACT_MAX);

        LogCheck = new LabeledCheckBox("Add the end of the debug log", WIDTH - 2 * PADDING) { Name = "add_log" };
        LogCheck.CheckedChanged += _ => PutLogInBlock();
        AddChild(LogCheck);

        Note = ThemedText.Label("note", ThemeRoles.Text);
        Note.VerticalAlignment = VerticalAlignment.Top;
        Note.WordWrap = true;
        AddChild(Note);

        SendButton = AddBottomBarButton("Send", 52, Send, "send");
        CopyButton = AddBottomBarButton("Copy", 52, Copy, "copy");
        CopyButton.TooltipLines = ButtonTooltip.Text("Copy the report, without your contact");
        LogFolderButton = AddBottomBarButton("Log Folder", 84, OpenLogFolder, "log_folder");
        LogFolderButton.TooltipLines = ButtonTooltip.Text(() => Desk.HasLogFolder ? "Open the folder of the debug log" : NO_LOG);

        KindLabel = ThemedText.Label("kind_label", ThemeRoles.Text);
        KindLabel.Text = "Kind";
        AddChild(KindLabel);

        //its open list covers the title
        KindPicker = new DropDown(["Report a Bug", "Feedback"], KIND_W, KIND_H)
        {
            Name = "kind",
            ZIndex = 1
        };
        KindPicker.SelectionChanged += _ => OnKindChanged();
        AddChild(KindPicker);

        PlaceParts();
        Refresh();
    }

    private ReportKind Kind => KindPicker.SelectedIndex == 0 ? ReportKind.Bug : ReportKind.Feedback;

    //feedback goes with no block, because the window does not show one
    private ReportDraft Draft => new(Kind, TitleBox.Text, TextField.Box.Text, Kind == ReportKind.Bug ? BlockField.Box.Text : string.Empty, ContactBox.Text);

    private bool HasDraft
        => Desk.IsSending
           || !string.IsNullOrWhiteSpace(TitleBox.Text)
           || !string.IsNullOrWhiteSpace(TextField.Box.Text)
           || !string.IsNullOrWhiteSpace(ContactBox.Text)
           || (BlockField.Box.Text != MadeBlock);

    /// <summary>The text of the note line. Internal for the tests.</summary>
    internal string NoteText => Note.Text;

    /// <summary>Opens the window: with the kept text, or with a new report block when the player wrote nothing yet.</summary>
    public void Open()
    {
        if (!Visible && !HasDraft)
            StartNew();

        Refresh();
        ShowOrRaise();
    }

    /// <summary>
    ///     Takes the answer of the send that waits. The screen calls it at each update, because a closed window gets no update.
    /// </summary>
    public void TakeResult()
    {
        if (Desk.TakeResult() is not { } result)
            return;

        if (result.Outcome == ReportOutcome.Stored)
        {
            Clear();
            Hide();
            Stored?.Invoke($"Thank you! We have your report. Its reference is {result.Reference}.");
        } else
        {
            Status = (ErrorOf(result), true);

            if (!Visible)
                FailedWhileClosed?.Invoke(NOT_SENT);
        }

        Refresh();
    }

    private static string ErrorOf(ReportResult result)
        => result.Outcome switch
        {
            ReportOutcome.TooMany when result.RetryAfter is { TotalHours: <= 24 } wait
                => $"Not sent: there are too many reports now. Try again in {Math.Ceiling(wait.TotalMinutes):0} min.",
            ReportOutcome.TooMany => TOO_MANY,
            ReportOutcome.Refused => REFUSED,
            _                     => NO_ANSWER
        };

    public override void Hide()
    {
        Fields.EndTyping();
        base.Hide();
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);

        if (!Visible)
            return;

        TextField.Sync();
        BlockField.Sync();
        RefreshSend();
    }

    private void Clear()
    {
        KindPicker.SetSelected(0);
        TitleBox.ResetText();
        TextField.Box.ResetText();
        ContactBox.ResetText();
        BlockField.Box.ResetText();
        MadeBlock = string.Empty;
        MadeLog = string.Empty;
        TakenLog = null;
        Status = null;
    }

    private void StartNew()
    {
        Clear();
        MadeBlock = ReportBlock.Of(Facts(), Names());
        BlockField.Box.ResetText(MadeBlock);
        LogCheck.Checked = Desk.HasLogFolder;

        if (LogCheck.Checked)
            PutLogInBlock();
    }

    //the box changed: the log goes in the block or out of it, and the text of the player stays
    private void PutLogInBlock()
    {
        var old = BlockField.Box.Text;
        var block = old;
        Status = null;

        if (!LogCheck.Checked)
        {
            if (ReportBlock.TryTakeLog(old, MadeLog, out block, out var taken))
                TakenLog = taken;
            else
            {
                LogCheck.Checked = true;
                Status = (LOG_NOT_FOUND, true);
            }
        } else if ((TakenLog ?? Desk.ReadLog(Names())) is { } log)
        {
            block = ReportBlock.WithLog(old, log);
            MadeLog = ReportBlock.LogOf(block) ?? string.Empty;
        } else
        {
            LogCheck.Checked = false;
            Status = (Desk.HasLogFolder ? LOG_NOT_READ : NO_LOG, true);
        }

        if (block != old)
            BlockField.Box.ResetText(block);

        if (old == MadeBlock)
            MadeBlock = block;

        Refresh();
    }

    private void OnKindChanged()
    {
        Status = null;
        Refresh();
    }

    private void Send()
    {
        Fields.EndTyping();

        if (Desk.Send(Draft))
            Status = null;

        Refresh();
    }

    private void Copy()
    {
        Status = Desk.Copy(Draft) ? (COPIED, false) : (NOT_COPIED, true);
        Refresh();
    }

    private void OpenLogFolder()
    {
        Status = !Desk.HasLogFolder ? (NO_LOG, true) : Desk.OpenLogFolder() ? null : (FOLDER_NOT_OPENED, true);
        Refresh();
    }

    //Enter in the title goes on to the description. In the contact it ends the typing
    private bool EnterInTitle()
    {
        if (!TitleBox.IsFocused)
            return false;

        TitleBox.IsFocused = false;
        TextField.Box.IsFocused = true;

        return true;
    }

    private void RefreshSend()
    {
        var texts = (TitleBox.Text, TextField.Box.Text);

        if (texts != Checked)
        {
            Checked = texts;
            IsComplete = Draft.IsComplete;
        }

        var canSend = !Desk.IsSending && IsComplete;

        if (SendButton.Enabled != canSend)
            SendButton.SetEnabled(canSend);
    }

    //shows the parts of the kind and the state of the send
    private void Refresh()
    {
        var isBug = Kind == ReportKind.Bug;
        var sending = Desk.IsSending;

        TextLabel.Text = isBug ? "What happened? What did you expect?" : "What would you like to share?";
        BlockLabel.Visible = isBug;
        BlockField.Box.Visible = isBug;
        BlockField.Bar.Visible = isBug;
        LogCheck.Visible = isBug;
        LogFolderButton.SetDimmed(!Desk.HasLogFolder);

        if (isBug)
            SetBottomBarActions(SendButton, CopyButton, LogFolderButton);
        else
            SetBottomBarActions(SendButton, CopyButton);

        KindPicker.Enabled = !sending;
        LogCheck.Enabled = !sending;

        foreach (var box in (UITextBox[]) [TitleBox, TextField.Box, BlockField.Box, ContactBox])
            box.IsReadOnly = sending;

        Note.SetForegroundRole(Status is { IsError: true } && !sending ? ThemeRoles.TextError : ThemeRoles.Text);
        Note.Text = sending ? SENDING : Status?.Text ?? $"Thank you for your {(isBug ? "report" : "feedback")}! Only the Hybrasyl team reads it.";

        PlaceText(isBug);
        RefreshSend();
    }

    //the rows go down from the kind and up from the buttons
    private void PlaceParts()
    {
        var content = ContentBounds;
        KindLabel.SetBounds(new Rectangle(content.X, content.Y, KIND_LABEL_W, KIND_H));
        KindPicker.X = content.X + KIND_LABEL_W;
        KindPicker.Y = content.Y;

        var noteH = NOTE_LINES * TextRenderer.CHAR_HEIGHT;
        var noteY = content.Bottom - noteH;
        var contactY = noteY - GAP - FIELD_H;
        ContactLabelY = contactY - LABEL_GAP - LABEL_H;
        var checkY = ContactLabelY - GAP - CheckBox.DEFAULT_SIZE;
        var blockY = checkY - GAP - BLOCK_H;
        BlockLabelY = blockY - LABEL_GAP - LABEL_H;
        Note.SetBounds(new Rectangle(content.X, noteY, content.Width, noteH));
        LogCheck.SetBounds(new Rectangle(content.X, checkY, content.Width, CheckBox.DEFAULT_SIZE));

        //the pane holds each text field, so its top is the top of the title row
        var paneY = content.Y + KIND_H + GAP;
        Fields.SetBounds(new Rectangle(content.X, paneY, content.Width, contactY + FIELD_H - paneY));

        var titleY = LABEL_H + LABEL_GAP;
        var textLabelY = titleY + FIELD_H + GAP;
        TitleLabel.SetBounds(new Rectangle(0, 0, content.Width, LABEL_H));
        TitleBox.SetBounds(new Rectangle(0, titleY, content.Width, FIELD_H));
        TextLabel.SetBounds(new Rectangle(0, textLabelY, content.Width, LABEL_H));
        BlockLabel.SetBounds(new Rectangle(0, BlockLabelY - paneY, content.Width, LABEL_H));
        ContactLabel.SetBounds(new Rectangle(0, ContactLabelY - paneY, content.Width, LABEL_H));
        ContactBox.SetBounds(new Rectangle(0, contactY - paneY, content.Width, FIELD_H));
        BlockField.Place(new Rectangle(content.X, blockY, content.Width, BLOCK_H), Fields.Bounds.Location);
        TextY = paneY + textLabelY + LABEL_H + LABEL_GAP;
    }

    //the description takes the room of the block when the kind has none
    private void PlaceText(bool isBug)
    {
        var bottom = (isBug ? BlockLabelY : ContactLabelY) - GAP;
        TextField.Place(new Rectangle(Fields.X, TextY, Fields.Width, bottom - TextY), Fields.Bounds.Location);
    }

    private UILabel AddLabel(string name)
    {
        var label = ThemedText.Label(name, ThemeRoles.Text);
        Fields.AddChild(label);

        return label;
    }

    private UITextBox AddField(string name, int maxLength)
    {
        var box = HudText.Field(name, maxLength);
        box.VerticalAlignment = VerticalAlignment.Center;
        box.ColorCodesEnabled = false;
        box.IsTabStop = true;
        Fields.AddChild(box);

        return box;
    }

    private ScrollingTextField AddScrollingField(string name, int maxLength)
    {
        var field = new ScrollingTextField(name, name + "_scroll", maxLength);
        field.Box.ColorCodesEnabled = false;
        Fields.AddChild(field.Box);
        AddChild(field.Bar);

        return field;
    }
}
