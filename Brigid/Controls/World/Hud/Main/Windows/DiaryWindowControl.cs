#region
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Data.Repositories;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>The two modes of the Diary window: the chat recordings, and the player's notes.</summary>
internal enum DiaryMode
{
    Journals,
    Notes
}

/// <summary>One row of the Diary list: the file, the text of the row, and whether the file could not be read.</summary>
internal sealed record DiaryItem(string FileName, string Text, bool Unreadable);

/// <summary>
///     The Diary window of the new HUD (BRIG-155, BRIG-183), on the <see cref="DiaryStore" /> of the character. A title
///     button at the left (<see cref="BindModeButton" />) changes between the two modes. M sends the journal or the note
///     that shows by mail (<see cref="MailRequested" />), with the text that shows.
///     <para>
///         <b>Journals</b>: the chat recordings of Alt+J, the newest first. A click shows a journal at the right, read-only,
///         under its date and time. &lt; and &gt; go to the previous and the next journal, and D deletes it. The journal of
///         the recording that runs cannot be deleted.
///     </para>
///     <para>
///         <b>Notes</b>: the player's notes by title, the newest first. + makes a note: its name field takes the place of
///         the list tools, and Enter makes the note (Escape or a press outside gives it up). R renames the note in the same
///         field; a rename saves the title only. A note shows under its date, its author and its title, in an edit box at
///         all times; S saves the changes, and C discards them. Another note, &lt; or &gt;, + and the other mode ask first
///         when the note has changes: OK saves them and goes on, and Cancel stays on the note. A close keeps the changes for
///         the next open. Another character and the end of the session save them, because nothing can ask then. A failed
///         save keeps the text with the error line, and the action does not go on. A note that cannot be read, or that is
///         longer than <see cref="DiaryStore.MAX_NOTE_LENGTH" />, shows an error line and takes no edit.
///     </para>
///     A delete and a save ask first (<see cref="Asked" />); a change of the list while the question shows takes it back
///     (<see cref="QuestionWithdrawn" />).
/// </summary>
internal sealed class DiaryWindowControl : HudWindowContent
{
    private enum Naming
    {
        None,
        New,
        Rename
    }

    internal const string UNREADABLE_JOURNAL_LINE = "This journal cannot be read.";
    internal const string UNREADABLE_NOTE_LINE = "This note cannot be read, and it is not saved in this session.";
    internal const string TOO_LONG_LINE = "This note is longer than 32,000 characters. Edit it outside the client.";
    internal const string NOT_SAVED_LINE = "The note was not saved.";
    internal const string NOT_CREATED_LINE = "The note was not made.";
    internal const string NOT_DELETED_LINE = "It was not deleted.";
    internal const string UNREADABLE_TITLE = "(cannot be read)";
    internal const string RECORDING_SUFFIX = " (recording)";
    internal const string SAVE_TITLE = "Save Changes";
    internal const string SAVE_QUESTION = "Save the changes to this note?";
    internal const string DELETE_TITLE = "Delete";
    internal const string JOURNAL_SUBJECT = "Journal ";
    internal const string JOURNAL_CUT_LINE = "Only the end of this journal shows.";

    /// <summary>The most characters of a journal that show: a longer journal shows its end, from the start of a line.</summary>
    internal const int MAX_JOURNAL_SHOWN = DiaryStore.MAX_NOTE_LENGTH;

    private readonly UILabel Header;
    private readonly TextButton NewButton;
    private readonly TextButton RenameButton;
    private readonly TextButton ListDeleteButton;
    private readonly InputSlotPane NamePane;
    private readonly UITextBox NameBox;

    private readonly TextButton PrevButton;
    private readonly TextButton NextButton;
    private readonly TextButton DeleteButton;
    private readonly TextButton SaveButton;
    private readonly TextButton DiscardButton;
    private readonly TextButton MailButton;
    private readonly UILabel Status;

    private readonly UILabel JournalInfo;
    private readonly UILabel NoteDate;
    private readonly UILabel NoteAuthor;
    private readonly UILabel NoteTitle;
    private readonly SelectableTextView JournalText;
    private readonly InputSlotPane EditPane;
    private readonly ScrollingTextField NoteEdit;

    private VirtualizedListView<DiaryItem, HudTextRow<DiaryItem>>? List;
    private DiaryLayout Layout = MainHudLayout.DiaryIn(0, 0);
    private TextButton? ModeButton;

    private DiaryStore? Store;

    //the store of another character, which waits while a changed note is not saved (UseStore)
    private DiaryStore? PendingStore;
    private IReadOnlyList<DiaryJournal> Journals = [];
    private IReadOnlyList<DiaryNote> Notes = [];
    private IReadOnlyList<DiaryItem> Items = [];
    private Naming NamingMode;
    private bool IsOpen;

    //the file name of the journal that a recording writes, or null (SetRecording)
    private string? Recording;

    //the journal that shows, and why it does not show (it cannot be read), or null; and whether only its end shows
    private string? Journal;
    private string? JournalProblem;
    private bool JournalCut;

    //the note that shows: its title and author, and the body that the edit started with
    private string? Note;
    private string EditTitle = string.Empty;
    private string? EditAuthor;
    private DateTime EditWritten;
    private string EditStart = string.Empty;

    //why the note that shows takes no edit (it cannot be read, or it is too long), or null
    private string? NoteProblem;

    //the error line of the last action that failed, until the selection changes
    private string? Failure;

    //the number of the delete question that shows, or 0; a change of the list takes the question back
    private int Question;
    private int QuestionCount;

    public DiaryWindowControl()
    {
        Name = "diary_window";

        Header = HudText.Label("list_header", ThemeRoles.TextTitle);
        AddChild(Header);

        NewButton = HudText.Tool(this, "new_note", "+", "New note", () => LeaveThen(() => StartNaming(Naming.New)));
        RenameButton = HudText.Tool(this, "rename_note", "R", "Rename the note", () => StartNaming(Naming.Rename));
        ListDeleteButton = HudText.Tool(this, "delete_selected", "D", "Delete", AskDelete);

        NameBox = HudText.Field("note_name", DiaryStore.MAX_TITLE_LENGTH);
        NamePane = new InputSlotPane
        {
            Name = "name_pane",
            Visible = false,
            EndsTypingOnEnterOrEscape = true,
            EndsTypingOnPressOutside = true,
            EnterPressed = ConfirmName
        };
        NamePane.AddChild(NameBox);
        AddChild(NamePane);

        PrevButton = HudText.Tool(this, "previous", "<", "Previous", () => Step(-1));
        NextButton = HudText.Tool(this, "next", ">", "Next", () => Step(1));
        DeleteButton = HudText.Tool(this, "delete", "D", "Delete", AskDelete);
        SaveButton = HudText.Tool(this, "save", "S", "Save the changes", Save);
        DiscardButton = HudText.Tool(this, "discard", "C", "Discard the changes", Discard);
        MailButton = HudText.Tool(this, "send_mail", "M", "Send by mail", SendByMail);

        Status = HudText.Label("status", ThemeRoles.TextError, HorizontalAlignment.Center);
        AddChild(Status);

        JournalInfo = HudText.Label("journal_date", ThemeRoles.TextTitle);
        NoteDate = HudText.Label("note_date", ThemeRoles.TextDisabled);
        NoteAuthor = HudText.Label("note_author", ThemeRoles.TextDisabled);
        NoteTitle = HudText.Label("note_title", ThemeRoles.TextTitle);
        AddChild(JournalInfo);
        AddChild(NoteDate);
        AddChild(NoteAuthor);
        AddChild(NoteTitle);

        JournalText = new SelectableTextView(Rectangle.Empty) { Name = "journal_text" };
        AddChild(JournalText);

        NoteEdit = new ScrollingTextField("note_text", "edit_scrollbar", DiaryStore.MAX_NOTE_LENGTH);

        //the note has no other field to go to, so the box keeps Tab, as the paper does, and Tab does not open the tab map.
        //A note is plain text: a colour code shows as typed, and a cut and a paste keep it
        NoteEdit.Box.IsTabStop = false;
        NoteEdit.Box.ColorCodesEnabled = false;

        //Escape and a press outside end the typing; the multi-line box keeps its Enter
        EditPane = new InputSlotPane { Name = "edit_pane", EndsTypingOnEnterOrEscape = true, EndsTypingOnPressOutside = true };
        EditPane.AddChild(NoteEdit.Box);
        AddChild(EditPane);
        AddChild(NoteEdit.Bar);

        Refresh();
    }

    // ── state the host and the tests read ──

    /// <summary>The mode that shows.</summary>
    public DiaryMode Mode { get; private set; } = DiaryMode.Journals;

    /// <summary>The time of a new note; the tests replace it.</summary>
    internal Func<DateTime> Now { get; set; } = () => DateTime.Now;

    internal DiaryStore? StoreShown => Store;

    internal IReadOnlyList<DiaryItem> ItemsShown => Items;

    internal string? JournalShown => Journal;

    internal string? NoteShown => Note;

    internal string HeaderText => Header.Text;

    internal string InfoText
        => Mode == DiaryMode.Journals ? JournalInfo.Visible ? JournalInfo.Text : string.Empty
            : NoteTitle.Visible ? $"{NoteDate.Text}|{NoteAuthor.Text}|{NoteTitle.Text}" : string.Empty;

    internal bool ShowsJournalText => JournalText.Visible;

    internal string JournalTextShown => JournalText.Text;

    internal int ListRowsVisible => List?.VisibleRows ?? 0;

    internal bool ShowsNoteEdit => EditPane.Visible;

    internal bool ShowsNameField => NamePane.Visible;

    internal string StatusText => Status.Visible ? Status.Text : string.Empty;

    internal UITextBox NameField => NameBox;

    internal UITextBox EditField => NoteEdit.Box;

    /// <summary>The tool buttons that show now: the toolbar, then the list tools, each from the left.</summary>
    internal IEnumerable<TextButton> ToolsShown => Tools.Where(tool => tool.Visible).OrderBy(tool => tool.Y).ThenBy(tool => tool.X);

    internal IEnumerable<HudTextRow<DiaryItem>> Rows => List?.Children.OfType<HudTextRow<DiaryItem>>().Where(row => row.Visible) ?? [];

    internal void BindRowsNow() => List?.BindRowsNow();

    private IEnumerable<TextButton> Tools
        => [NewButton, RenameButton, ListDeleteButton, PrevButton, NextButton, MailButton, DeleteButton, DiscardButton, SaveButton];

    /// <summary>
    ///     A delete, and an action that leaves a changed note, ask the player first: the host shows the title and the
    ///     question, and runs the action on OK. A delete deletes the journal or the note that was selected when the player
    ///     asked; a save saves the note, then goes on.
    /// </summary>
    public event Action<string, string, Action>? Asked;

    /// <summary>The list changed while a question showed: the host hides the question, whose target can be gone.</summary>
    public event Action? QuestionWithdrawn;

    /// <summary>M: the host opens a new mail with the subject and the body (the title and the text of the note that shows, or the date and the text of the journal).</summary>
    public event Action<string, string>? MailRequested;

    // ── the store and the panel ──

    /// <summary>
    ///     The Diary of the character that plays now: its folder and its name. The world screen calls it at each display of
    ///     the player; the same folder and name keep their store, and with it the notes that could not be read.
    /// </summary>
    public void UseDiary(string folder, string character)
    {
        if (IsStore(Store, folder, character))
            PendingStore = null;
        else if (!IsStore(PendingStore, folder, character))
            UseStore(new DiaryStore(folder, character));
    }

    private static bool IsStore(DiaryStore? store, string folder, string character)
        => store is not null && string.Equals(store.Folder, folder, StringComparison.Ordinal) && string.Equals(store.Character, character, StringComparison.Ordinal);

    /// <summary>
    ///     Uses <paramref name="store" />: a changed note saves in the old store, and the window starts again. When the save
    ///     fails, the note stays in the old store with its error line, and the window uses the new store when the note has no
    ///     unsaved change (a save, or a delete), so the typed text is not lost.
    /// </summary>
    internal void UseStore(DiaryStore store)
    {
        if (!LeaveNote())
        {
            PendingStore = store;

            return;
        }

        PendingStore = null;
        CancelNaming();
        Store = store;
        Journals = [];
        Notes = [];
        Journal = null;
        ClearNote();
        ReloadIfOpen();
    }

    /// <summary>
    ///     Saves a changed note (the world screen at a logout, an exit or a lost connection). Returns false when the save
    ///     failed; the note then stays, with the error line.
    /// </summary>
    public bool SaveEdit() => LeaveNote();

    /// <summary>The panel opened: the list shows again, on the selected journal or note, else on the newest.</summary>
    public void Opened()
    {
        IsOpen = true;
        Reload();
    }

    /// <summary>The panel closed: the fields give up the keys, and a changed note keeps its changes for the next open.</summary>
    public void Closed()
    {
        IsOpen = false;
        CancelNaming();
        NoteEdit.Box.IsFocused = false;
    }

    /// <summary>
    ///     The title button that changes the mode: it shows the other mode (Note or Journal), and a click changes to it.
    /// </summary>
    public void BindModeButton(TextButton button)
    {
        ModeButton = button;
        button.Clicked += () => SetMode(Mode == DiaryMode.Journals ? DiaryMode.Notes : DiaryMode.Journals);
        RefreshModeButton();
    }

    /// <summary>Shows <paramref name="mode" />. A changed note asks first (<see cref="LeaveThen" />).</summary>
    public void SetMode(DiaryMode mode)
    {
        if (mode == Mode)
            return;

        LeaveThen(
            () =>
            {
                CancelNaming();
                Mode = mode;
                RefreshModeButton();
                ReloadIfOpen();
            });
    }

    /// <summary>
    ///     The journal that a recording writes, or null when none records: it cannot be deleted, and the list shows it. A
    ///     new recording shows in the list at once. The text of a journal is read again only when it is the journal of
    ///     the recording that starts or stops.
    /// </summary>
    public void SetRecording(string? journal)
    {
        var readJournal = (Journal is not null) && ((Journal == Recording) || (Journal == journal));
        Recording = journal;

        if (IsOpen && (Mode == DiaryMode.Journals))
            Reload(readJournal);
        else
            Refresh();
    }

    private void ReloadIfOpen()
    {
        if (IsOpen)
            Reload();
        else
            Refresh();
    }

    private void RefreshModeButton()
    {
        if (ModeButton is null)
            return;

        var notes = Mode == DiaryMode.Journals;
        ModeButton.SetText(notes ? "Note" : "Journal");
        ModeButton.TooltipLines = ButtonTooltip.Text(notes ? "Notes" : "Journals");
    }

    //the list again from the files; a journal or a note that is gone is replaced by the newest. The text of the journal
    //is read again when readJournal is true, or when another journal shows
    private void Reload(bool readJournal = true)
    {
        WithdrawQuestion();

        if (Mode == DiaryMode.Journals)
        {
            var shown = Journal;
            Journals = Store?.Journals() ?? [];

            if (Journal is null || !Journals.Any(j => j.FileName == Journal))
                Journal = Journals.Count > 0 ? Journals[0].FileName : null;

            if (readJournal || (Journal != shown))
                ShowJournal();
        } else
        {
            Notes = Store?.Notes() ?? [];

            //a note that shows keeps its edit, also when its file is gone (it saves again at the next save). A note with no
            //change is read again, so a change made in another editor shows and is not saved over; a note whose file is
            //gone goes from the window
            if (Note is not null && !HasChange)
            {
                if (Notes.Any(n => n.FileName == Note))
                    LoadNote(Note);
                else
                    ClearNote();
            }

            if (Note is null && (Notes.Count > 0))
                LoadNote(Notes[0].FileName);
        }

        Refresh();
    }

    // ── journals ──

    private void ShowJournal()
    {
        var text = Journal is not null ? Store?.ReadJournal(Journal) : null;
        JournalProblem = Journal is not null && text is null ? UNREADABLE_JOURNAL_LINE : null;
        var shown = text is null ? string.Empty : text.ReplaceLineEndings("\n").Trim('\n');
        JournalCut = shown.Length > MAX_JOURNAL_SHOWN;
        JournalText.SetText(JournalCut ? EndOf(shown) : shown);
        Failure = null;
    }

    //the end of a long journal, from the start of a line (or from a character that is not the low half of a pair)
    private static string EndOf(string text)
    {
        var start = text.Length - MAX_JOURNAL_SHOWN;
        var line = text.IndexOf('\n', start);

        if ((line >= 0) && (line < text.Length - 1))
            start = line + 1;
        else if (char.IsLowSurrogate(text[start]))
            start++;

        return text[start..];
    }

    private DiaryJournal? JournalEntry => Journals.FirstOrDefault(j => j.FileName == Journal);

    // ── notes ──

    private void LoadNote(string note)
    {
        Note = note;
        Failure = null;
        var text = Store?.ReadNote(note);
        var entry = Notes.FirstOrDefault(n => n.FileName == note);

        EditWritten = entry?.Written ?? Now();
        EditTitle = text?.Title ?? entry?.Title ?? UNREADABLE_TITLE;
        EditAuthor = text?.Author;
        NoteProblem = text is null ? UNREADABLE_NOTE_LINE : text.Body.Length > DiaryStore.MAX_NOTE_LENGTH ? TOO_LONG_LINE : null;
        EditStart = NoteProblem is null ? text!.Body : string.Empty;
        ResetBox();
        NoteEdit.Box.IsReadOnly = NoteProblem is not null;
    }

    //the box shows the text of the last save, from its top, with no undo
    private void ResetBox()
    {
        NoteEdit.Box.ResetText(EditStart);
    }

    private void ClearNote()
    {
        Note = null;
        NoteProblem = null;
        EditStart = string.Empty;
        NoteEdit.Box.IsFocused = false;
        //no note: the box takes no text, and has no undo of the last note
        ResetBox();
        NoteEdit.Box.IsReadOnly = true;
    }

    //true while a note shows that takes an edit (it was read, and it is not too long)
    [MemberNotNullWhen(true, nameof(Note))]
    private bool CanEdit => Note is not null && NoteProblem is null;

    //true while the note that shows has a change that is not saved
    private bool HasChange => CanEdit && (NoteEdit.Box.Text != EditStart);

    //saves the note that shows: its title, its author and a body. A failure shows the error line
    private bool SaveNote(string title, string body) => SaveNote(title, EditAuthor, body);

    private bool SaveNote(string title, string? author, string body)
    {
        if (Store is null || !CanEdit)
            return false;

        if (!Store.SaveNote(Note, new NoteText(title, author, body)))
        {
            ShowFailure(NOT_SAVED_LINE);

            return false;
        }

        EditTitle = DiaryStore.CleanTitle(title);
        EditAuthor = author;
        EditStart = body;
        Failure = null;

        return true;
    }

    //another character and the end of the session save a changed note, because nothing can ask then. A failed save keeps
    //the note with the error line and returns false, so the text is not lost
    private bool LeaveNote() => !HasChange || SaveNote(EditTitle, NoteEdit.Box.Text);

    //another note, < or >, + and the other mode: with no change, the action goes on; with changes, the player is asked
    //first. OK saves them and goes on (a failed save shows the error line and stops), and Cancel stays on the note
    private void LeaveThen(Action next)
    {
        if (!HasChange)
        {
            next();

            return;
        }

        Ask(
            SAVE_TITLE,
            SAVE_QUESTION,
            () =>
            {
                if (SaveNote(EditTitle, NoteEdit.Box.Text))
                    next();
            });
    }

    //S: the note saves, also with no change (the file then matches the box)
    private void Save()
    {
        if (SaveNote(EditTitle, NoteEdit.Box.Text))
            AfterSave();
    }

    //the list again from the files, for the new title and time of the save and for a note that the save made again; the
    //note that shows keeps its box. A save that made its note again changes the list, so the question is taken back
    private void AfterSave()
    {
        var listed = Notes.Any(n => n.FileName == Note);
        Notes = Store?.Notes() ?? [];

        if (!listed)
            WithdrawQuestion();

        Refresh();
    }

    //M: the journal or the note that shows, with the text that shows (also a change of a note that is not saved). The
    //journal of a recording is read again first, for the lines after it showed
    private void SendByMail()
    {
        if (Mode == DiaryMode.Journals)
        {
            //a read that fails shows its error line, not an empty text
            if (Journal is not null && (Journal == Recording))
            {
                ShowJournal();
                Refresh();
            }

            if (JournalEntry is { } journal && (JournalProblem is null))
                MailRequested?.Invoke(JOURNAL_SUBJECT + DateTimeText(journal.Started), JournalText.Text);
        } else if (CanEdit)
            MailRequested?.Invoke(EditTitle, NoteEdit.Box.Text);
    }

    //C: the box goes back to the text of the last save
    private void Discard()
    {
        if (!CanEdit)
            return;

        ResetBox();
        Failure = null;
        Refresh();
    }

    // ── the list and the toolbar ──

    private void SelectItem(DiaryItem item)
    {
        if (Mode == DiaryMode.Journals)
        {
            //a click on the journal of the recording reads its new lines
            if ((item.FileName == Journal) && (Journal != Recording))
                return;

            WithdrawQuestion();
            Journal = item.FileName;
            ShowJournal();
        } else
        {
            //a click on the note that shows reads it again when it has no change: a change made in another editor shows, and
            //a note that was too long or could not be read is read again
            if (item.FileName == Note)
            {
                if (!HasChange)
                {
                    LoadNote(Note);
                    Refresh();
                }

                return;
            }

            LeaveThen(
                () =>
                {
                    CancelNaming();
                    WithdrawQuestion();
                    LoadNote(item.FileName);
                    Refresh();
                });

            return;
        }

        Refresh();
    }

    //< and >: the previous (newer) and the next (older) item of the list
    private void Step(int delta)
    {
        var index = SelectedIndex() + delta;

        if ((index >= 0) && (index < Items.Count))
        {
            SelectItem(Items[index]);
            List?.EnsureVisible(index);
        }
    }

    private int SelectedIndex()
    {
        var selected = Mode == DiaryMode.Journals ? Journal : Note;

        for (var i = 0; (selected is not null) && (i < Items.Count); i++)
            if (Items[i].FileName == selected)
                return i;

        return -1;
    }

    private void StartNaming(Naming mode)
    {
        if ((Mode != DiaryMode.Notes) || Store is null || ((mode == Naming.Rename) && !CanEdit))
            return;

        NamingMode = mode;
        NameBox.ResetText(mode == Naming.Rename ? EditTitle : string.Empty, cursorAtEnd: true);
        NamePane.Visible = true;
        NameBox.IsFocused = true;
        Refresh();
    }

    //Enter in the name field: a new note with the name, or the new title of the note that shows. An empty rename gives up
    private bool ConfirmName()
    {
        var name = NameBox.Text.Trim();
        var mode = NamingMode;
        CancelNaming();

        if (Store is null)
            return true;

        if (mode == Naming.Rename)
        {
            if ((name.Length > 0) && RenameNote(name))
                AfterSave();

            return true;
        }

        var note = Store.NewNoteName(Now());

        if (!Store.SaveNote(note, new NoteText(name, Store.Character, string.Empty)))
        {
            ShowFailure(NOT_CREATED_LINE);

            return true;
        }

        WithdrawQuestion();
        Notes = Store.Notes();
        LoadNote(note);
        Refresh();
        NoteEdit.Box.IsFocused = true;

        return true;
    }

    //a rename changes only the title: it saves the title with the author and the body of the file, so a change made in
    //another editor is kept, and the changes in the box stay changes. A box with no change shows the body of the file after it, so a later
    //save (also the save at a logout) does not write the old body back
    private bool RenameNote(string title)
    {
        if (Store is null)
            return false;

        var clean = !HasChange;
        var read = Store.ReadNote(Note!, guardSaves: false, out var missing);

        //a file that another program holds: the rename fails, and the box keeps its text, which a later save can still save
        if (read is null && !missing)
        {
            ShowFailure(NOT_SAVED_LINE);

            return false;
        }

        var body = read?.Body ?? EditStart;

        //a body that became too long in another editor is not cut by the save
        if (body.Length > DiaryStore.MAX_NOTE_LENGTH)
        {
            ShowFailure(TOO_LONG_LINE);

            return false;
        }

        if (!SaveNote(title, read is null ? EditAuthor : read.Author, body))
            return false;

        if (clean)
            ResetBox();

        return true;
    }

    private void CancelNaming()
    {
        if (NamingMode == Naming.None)
            return;

        NamingMode = Naming.None;
        NameBox.IsFocused = false;
        NamePane.Visible = false;
        Refresh();
    }

    //D: the journal or the note that shows, after a question. The journal of the recording is not deleted
    private void AskDelete()
    {
        if (Store is not { } store)
            return;

        var journals = Mode == DiaryMode.Journals;

        if ((journals ? Journal : Note) is not { } target || (journals && (target == Recording)))
            return;

        Ask(
            DELETE_TITLE,
            journals ? "Delete this journal?" : "Delete this note?",
            () =>
            {
                var deleted = journals ? store.DeleteJournal(target) : store.DeleteNote(target);

                if (deleted && journals && (Journal == target))
                    Journal = null;
                else if (deleted && !journals && (Note == target))
                    ClearNote();

                Reload();
                ShowFailure(deleted ? null : NOT_DELETED_LINE);
            });
    }

    //the host shows the question; the answer acts only while the question is the one that shows, so an answer never acts
    //on a journal or a note that changed after the player asked
    private void Ask(string title, string question, Action ok)
    {
        var number = Question = ++QuestionCount;

        Asked?.Invoke(
            title,
            question,
            () =>
            {
                if (Question != number)
                    return;

                Question = 0;
                ok();
            });
    }

    private void WithdrawQuestion()
    {
        if (Question == 0)
            return;

        Question = 0;
        QuestionWithdrawn?.Invoke();
    }

    private void ShowFailure(string? line)
    {
        Failure = line;
        Refresh();
    }

    // ── the view ──

    //the list, the info row, the body, the tools of the mode and the status line from the state
    private void Refresh()
    {
        var journals = Mode == DiaryMode.Journals;
        Header.Text = journals ? "Journals" : "Notes";

        Items = journals
            ? Journals.Select(j => new DiaryItem(j.FileName, DateTimeText(j.Started), false)).ToList()
            : Notes.Select(n => new DiaryItem(n.FileName, n.FileName == Note ? EditTitle : n.Title ?? UNREADABLE_TITLE, n.Title is null)).ToList();
        List?.SetItems(Items, resetScroll: false);

        var journal = journals ? JournalEntry : null;
        var note = !journals && (Note is not null);

        JournalInfo.Visible = journal is not null;
        JournalInfo.Text = journal is null ? string.Empty : DateTimeText(journal.Started) + (journal.FileName == Recording ? RECORDING_SUFFIX : string.Empty);
        JournalText.Visible = journal is not null && JournalProblem is null;

        NoteDate.Visible = NoteAuthor.Visible = NoteTitle.Visible = note;
        NoteDate.Text = note ? DateText(EditWritten) : string.Empty;
        NoteAuthor.Text = note ? EditAuthor ?? string.Empty : string.Empty;
        NoteTitle.Text = note ? EditTitle : string.Empty;
        EditPane.Visible = NoteEdit.Bar.Visible = note;

        if (!note)
            NoteEdit.Box.IsFocused = false;

        RefreshTools(journals, journal);

        var line = Failure ?? (journals ? JournalProblem ?? (journal is not null && JournalCut ? JOURNAL_CUT_LINE : null) : NoteProblem);
        Status.Text = line ?? string.Empty;
        Status.Visible = line is not null;
    }

    private void RefreshTools(bool journals, DiaryJournal? journal)
    {
        foreach (var tool in Tools)
            tool.Visible = false;

        var index = SelectedIndex();
        var selected = journals ? journal is not null : Note is not null;
        var canDelete = journals ? journal is not null && (journal.FileName != Recording) : selected;
        var canEdit = !journals && CanEdit;
        var deleteTooltip = ButtonTooltip.Text(journals ? "Delete the journal" : "Delete the note");

        //the list tools, or the name field in their place
        if (NamingMode == Naming.None)
        {
            if (!journals)
                HudText.PlaceTools(Layout.Tools, fromRight: false, NewButton, RenameButton);

            HudText.PlaceTools(Layout.Tools, fromRight: true, ListDeleteButton);
        }

        NewButton.SetEnabled(Store is not null);
        RenameButton.SetEnabled(canEdit);
        ListDeleteButton.SetEnabled(canDelete);
        ListDeleteButton.TooltipLines = deleteTooltip;

        var left = HudText.PlaceTools(Layout.Toolbar, fromRight: false, PrevButton, NextButton);
        var right = journals
            ? HudText.PlaceTools(Layout.Toolbar, fromRight: true, DeleteButton, MailButton)
            : HudText.PlaceTools(Layout.Toolbar, fromRight: true, SaveButton, DiscardButton, DeleteButton, MailButton);

        PrevButton.SetEnabled(index > 0);
        NextButton.SetEnabled((index >= 0) && (index < Items.Count - 1));
        DeleteButton.SetEnabled(canDelete);
        DeleteButton.TooltipLines = deleteTooltip;
        MailButton.SetEnabled(journals ? journal is not null && (JournalProblem is null) : canEdit);
        SaveButton.SetEnabled(canEdit);
        DiscardButton.SetEnabled(canEdit);

        var statusX = MainHudLayout.ToolAt(Layout.Toolbar, left).X;
        var statusRight = MainHudLayout.ToolFromRight(Layout.Toolbar, right - 1).X;
        Status.SetBounds(new Rectangle(statusX, Layout.Toolbar.Y, Math.Max(0, statusRight - statusX), Layout.Toolbar.Height));
    }

    //the date and time of a journal: the day, the month, the year, the hour and the minute
    private static string DateTimeText(DateTime started) => started.ToString("d MMM yyyy HH:mm", CultureInfo.InvariantCulture);

    //the date of a note: the day, the month and the year
    private static string DateText(DateTime written) => written.ToString("d MMM yyyy", CultureInfo.InvariantCulture);

    // ── layout ──

    public override void Update(GameTime gameTime)
    {
        //Escape or a press outside ended the typing of a name: the name is given up
        if ((NamingMode != Naming.None) && !NameBox.IsFocused)
            CancelNaming();

        base.Update(gameTime);

        if (EditPane.Visible)
            NoteEdit.Sync();

        if (PendingStore is { } store && !HasChange)
            UseStore(store);
    }

    protected override void LayOut(int width, int height)
    {
        Layout = MainHudLayout.DiaryIn(width, height);

        Header.SetBounds(Layout.Header);
        NamePane.SetBounds(Layout.Tools);
        NameBox.SetBounds(new Rectangle(0, 0, Layout.Tools.Width, Layout.Tools.Height));

        JournalInfo.SetBounds(Layout.Info);
        var date = Layout.Info with { Width = Math.Min(MainHudLayout.DIARY_DATE_WIDTH, Layout.Info.Width) };
        var author = new Rectangle(date.Right, Layout.Info.Y, Math.Min(MainHudLayout.DIARY_AUTHOR_WIDTH, Math.Max(0, Layout.Info.Right - date.Right)), Layout.Info.Height);
        NoteDate.SetBounds(date);
        NoteAuthor.SetBounds(author);
        NoteTitle.SetBounds(new Rectangle(author.Right, Layout.Info.Y, Math.Max(0, Layout.Info.Right - author.Right), Layout.Info.Height));

        JournalText.SetBounds(Layout.Body);
        EditPane.SetBounds(Layout.Body with { Width = Math.Max(0, Layout.Body.Width - ScrollBarControl.DEFAULT_WIDTH) });
        NoteEdit.Place(Layout.Body, Layout.Body.Location);

        if (List is not null)
            List.SetBounds(Layout.List);
        else
        {
            List = new VirtualizedListView<DiaryItem, HudTextRow<DiaryItem>>(
                Layout.List,
                MainHudLayout.WINDOW_ROW,
                NewRow,
                (row, slot) =>
                {
                    var item = slot.Kind == VirtualRowKind.Item ? slot.Item : null;
                    var selected = item is not null && (item.FileName == (Mode == DiaryMode.Journals ? Journal : Note));
                    row.Bind(item, item?.Text ?? string.Empty, selected, role: item is { Unreadable: true } ? ThemeRoles.TextError : null);
                })
            {
                Name = "list"
            };

            AddChild(List);
            List.SetItems(Items);
        }

        Refresh();
    }

    private HudTextRow<DiaryItem> NewRow(int width, int index)
    {
        var row = new HudTextRow<DiaryItem>(width, MainHudLayout.WINDOW_ROW) { Name = $"row_{index}" };
        row.Clicked += SelectItem;

        return row;
    }
}
