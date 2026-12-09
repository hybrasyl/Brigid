#region
using System.Globalization;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Data.Repositories;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>
///     The Diary window of the new HUD (BRIG-155, BRIG-183): the journals of the character, from its
///     <see cref="JournalStore" />. At the left, the journals, with + (a new journal), R (rename) and D (delete); the name
///     field takes the place of the tools while the player names a journal (Enter keeps the name, Escape or a press outside
///     gives it up). At the right, the notes of the selected journal, the newest first, with the date and the title: a double
///     click opens a note in view mode, &lt; and &gt; page the list, + makes a note and D deletes the selected note. In view
///     mode, U goes back to the list, &lt; and &gt; go to the newer and the older note, E edits and D deletes. In edit mode, S
///     saves and X gives up the changes. A delete asks first (<see cref="DeleteAsked" />).
///     <para>
///         An action that leaves an edit other than X saves it: a close, a click on a journal, a new note or journal, Start
///         Journal, the end of the session. A failed save keeps the edit, with the error line, so the typed text is not
///         lost. A note that cannot be read, or that is longer than <see cref="JournalStore.MAX_NOTE_LENGTH" />, shows an
///         error line, and E is disabled. A delete question that shows while the journals change is taken back
///         (<see cref="DeleteWithdrawn" />).
///     </para>
/// </summary>
internal sealed class DiaryWindowControl : HudWindowContent
{
    private enum DiaryView
    {
        List,
        Read,
        Edit
    }

    private enum Naming
    {
        None,
        New,
        Rename
    }

    internal const string DEFAULT_JOURNAL = "Journal";
    internal const string UNREADABLE_LINE = "This note cannot be read, and it is not saved in this session.";
    internal const string NOT_SAVED_LINE = "The note was not saved.";
    internal const string TOO_LONG_LINE = "This note is longer than 32,000 characters. Edit it outside the client.";
    internal const string JOURNAL_NOT_CHANGED_LINE = "The journal was not changed.";
    internal const string NOTE_NOT_DELETED_LINE = "The note was not deleted.";
    internal const string NO_JOURNAL_LINE = "No journal. + at the left makes one.";
    internal const string NO_NOTE_LINE = "No note. + makes one.";
    internal const string UNREADABLE_TITLE = "(cannot be read)";

    private readonly UILabel Header;
    private readonly TextButton NewJournalButton;
    private readonly TextButton RenameButton;
    private readonly TextButton DeleteJournalButton;
    private readonly InputSlotPane NamePane;
    private readonly UITextBox NameBox;

    private readonly TextButton UpButton;
    private readonly TextButton PrevButton;
    private readonly TextButton NextButton;
    private readonly TextButton NewNoteButton;
    private readonly TextButton EditButton;
    private readonly TextButton DeleteButton;
    private readonly TextButton CancelButton;
    private readonly TextButton SaveButton;
    private readonly UILabel Status;

    private readonly MarkdownScrollView Viewer;
    private readonly InputSlotPane EditPane;
    private readonly UITextBox EditBox;
    private readonly ScrollBarControl EditBar;

    private VirtualizedListView<string, HudTextRow<string>>? JournalList;
    private VirtualizedListView<JournalNote, DiaryNoteRow>? NoteList;
    private DiaryLayout Layout = MainHudLayout.DiaryIn(0, 0);

    private JournalStore? Store;
    private IReadOnlyList<string> Journals = [];
    private IReadOnlyList<JournalNote> Notes = [];
    private DiaryView View = DiaryView.List;
    private Naming NamingMode;
    private bool IsOpen;

    //the note that shows or is edited, and the text that the edit started with; a new note has no file until S
    private string? Note;
    private bool NoteIsNew;
    private string EditStart = string.Empty;
    //why the note that shows cannot be edited (it cannot be read, or it is too long), or null
    private string? NoteProblem;

    //the error line of the last action that failed, until the view changes
    private string? Failure;

    //the number of the delete question that shows, or 0; a change of the journals takes the question back
    private int Question;
    private int QuestionCount;

    public DiaryWindowControl()
    {
        Name = "diary_window";

        Header = HudText.Label("journals_header", ThemeRoles.TextTitle);
        Header.Text = "Journals";
        AddChild(Header);

        NewJournalButton = HudText.Tool(this, "new_journal", "+", "New journal", () => StartNaming(Naming.New));
        RenameButton = HudText.Tool(this, "rename_journal", "R", "Rename the journal", () => StartNaming(Naming.Rename));
        DeleteJournalButton = HudText.Tool(this, "delete_journal", "D", "Delete the journal", AskDeleteJournal);

        NameBox = HudText.Field("journal_name", JournalStore.MAX_NAME_LENGTH);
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

        UpButton = HudText.Tool(this, "up", "U", "Back to the list", () => SetView(DiaryView.List));
        PrevButton = HudText.Tool(this, "previous", "<", "Previous", () => Step(forward: false));
        NextButton = HudText.Tool(this, "next", ">", "Next", () => Step(forward: true));
        NewNoteButton = HudText.Tool(this, "new_note", "+", "New note", NewNote);
        EditButton = HudText.Tool(this, "edit", "E", "Edit", Edit);
        DeleteButton = HudText.Tool(this, "delete", "D", "Delete the note", AskDeleteNote);
        CancelButton = HudText.Tool(this, "cancel", "X", "Give up the changes", CancelEdit);
        SaveButton = HudText.Tool(this, "save", "S", "Save", Save);

        Status = HudText.Label("status", ThemeRoles.TextDisabled, HorizontalAlignment.Center);
        AddChild(Status);

        Viewer = new MarkdownScrollView { Name = "note" };
        AddChild(Viewer);

        EditBox = new UITextBox
        {
            Name = "note_text",
            IsMultiLine = true,
            IsSelectable = true,
            MaxLength = JournalStore.MAX_NOTE_LENGTH,
            IsTabStop = true
        };
        EditBox.SetForegroundRole(ThemeRoles.InputText);

        //Escape and a press outside end the typing; the multi-line box keeps its Enter
        EditPane = new InputSlotPane { Name = "edit_pane", EndsTypingOnEnterOrEscape = true, EndsTypingOnPressOutside = true };
        EditPane.AddChild(EditBox);
        AddChild(EditPane);

        EditBar = new ScrollBarControl { Name = "edit_scrollbar" };
        TextBoxScrollSync.Wire(EditBox, EditBar);
        AddChild(EditBar);

        SetView(DiaryView.List);
    }

    // ── state the host and the tests read ──

    /// <summary>The selected journal, or null.</summary>
    public string? Journal { get; private set; }

    /// <summary>The time of a new note; the tests replace it.</summary>
    internal Func<DateTime> Now { get; set; } = () => DateTime.Now;

    internal IReadOnlyList<string> JournalsShown => Journals;

    internal IReadOnlyList<JournalNote> NotesShown => Notes;

    internal string? NoteShown => Note;

    internal bool ShowsList => View == DiaryView.List;

    internal bool ShowsNote => View == DiaryView.Read;

    internal bool ShowsEdit => View == DiaryView.Edit;

    internal bool ShowsNameField => NamePane.Visible;

    internal string StatusText => Status.Visible ? Status.Text : string.Empty;

    internal UITextBox NameField => NameBox;

    internal UITextBox EditField => EditBox;

    internal MarkdownScrollView NoteView => Viewer;

    /// <summary>The tool buttons that show now: the toolbar, then the journal tools, each from the left.</summary>
    internal IEnumerable<TextButton> ToolsShown => Tools.Where(tool => tool.Visible).OrderBy(tool => tool.Y).ThenBy(tool => tool.X);

    internal IEnumerable<HudTextRow<string>> JournalRows => JournalList?.Children.OfType<HudTextRow<string>>().Where(row => row.Visible) ?? [];

    internal VirtualizedListView<JournalNote, DiaryNoteRow>? NoteRows => NoteList;

    internal void BindRowsNow()
    {
        JournalList?.BindRowsNow();
        NoteList?.BindRowsNow();
    }

    private IEnumerable<TextButton> Tools
        =>
        [
            NewJournalButton, RenameButton, DeleteJournalButton, UpButton, PrevButton, NextButton, NewNoteButton, EditButton,
            DeleteButton, CancelButton, SaveButton
        ];

    /// <summary>
    ///     A delete asks the player first: the host shows the question, and runs the action on OK. The action deletes the
    ///     journal or the note that was selected when the player asked.
    /// </summary>
    public event Action<string, Action>? DeleteAsked;

    /// <summary>The journals changed while a delete question showed: the host hides the question, whose target can be gone.</summary>
    public event Action? DeleteWithdrawn;

    // ── the store and the panel ──

    /// <summary>
    ///     The journals of the character that plays now, in <paramref name="root" />. The world screen calls it at each
    ///     display of the player; the same folder keeps its store, and with it the notes that could not be read.
    /// </summary>
    public void UseJournals(string root)
    {
        if (!string.Equals(Store?.Root, root, StringComparison.Ordinal))
            UseStore(new JournalStore(root));
    }

    /// <summary>Uses <paramref name="store" />: an open edit saves in the old store, and the window starts again.</summary>
    internal void UseStore(JournalStore store)
    {
        LeaveEdit();
        CancelNaming();
        WithdrawQuestion();

        Store = store;
        Journal = null;
        Note = null;
        SetView(DiaryView.List);

        if (IsOpen)
            Reload();
    }

    /// <summary>
    ///     Saves an open edit (the world screen at a logout, an exit or a lost connection). Returns false when the save
    ///     failed; the edit then stays, with the error line.
    /// </summary>
    public bool SaveEdit() => LeaveEdit();

    /// <summary>The panel opened: the journals show again, on the selected journal, else on the journal that changed last.</summary>
    public void Opened()
    {
        IsOpen = true;
        Reload();
    }

    /// <summary>
    ///     The panel closed: an edit is saved, and the fields give up the keys. An edit whose save failed stays, with the
    ///     error line, for the next open.
    /// </summary>
    public void Closed()
    {
        IsOpen = false;
        CancelNaming();

        if (LeaveEdit())
            SetView(DiaryView.List);
        else
            EditBox.IsFocused = false;
    }

    /// <summary>
    ///     Start Journal in focused chat: a new note in edit mode, in the journal that changed last, or in a new journal
    ///     "Journal" when there is none. The host opens the panel first.
    /// </summary>
    public void StartJournal()
    {
        if (Store is null || !LeaveEdit())
            return;

        Journal = Store.LastChanged() ?? Store.CreateJournal(DEFAULT_JOURNAL);
        Reload();
        NewNote();
    }

    private void Reload()
    {
        Journals = Store?.Journals() ?? [];

        //an edit keeps its journal, so its save goes to the folder that the player sees
        if ((View != DiaryView.Edit) && (Journal is null || !Journals.Contains(Journal, StringComparer.Ordinal)))
            Journal = Store?.LastChanged();

        JournalList?.SetItems(Journals, resetScroll: false);
        LoadNotes();
    }

    private void LoadNotes()
    {
        WithdrawQuestion();
        Notes = Store is not null && Journal is not null ? Store.Notes(Journal) : [];
        NoteList?.SetItems(Notes);
        NoteList?.SetSelectedIndex(IndexOfNote());
        JournalList?.Refresh();
        RefreshActions();
    }

    private int IndexOfNote() => Note is null ? -1 : Notes.ToList().FindIndex(note => note.FileName == Note);

    // ── journals ──

    private void SelectJournal(string journal)
    {
        if (!LeaveEdit())
            return;

        CancelNaming();
        Journal = journal;
        Note = null;
        SetView(DiaryView.List);
        LoadNotes();
    }

    private void StartNaming(Naming mode)
    {
        if ((mode == Naming.Rename) && Journal is null)
            return;

        NamingMode = mode;
        NameBox.Text = mode == Naming.Rename ? Journal! : string.Empty;
        NameBox.CursorPosition = NameBox.Text.Length;
        NameBox.ResetUndoHistory();
        NamePane.Visible = true;
        NameBox.IsFocused = true;
        RefreshActions();
    }

    //Enter in the name field: a new journal, or the new name of the selected journal. An empty name gives up
    private bool ConfirmName()
    {
        var name = NameBox.Text.Trim();
        var mode = NamingMode;
        CancelNaming();

        if ((name.Length == 0) || Store is null || ((mode == Naming.New) && !LeaveEdit()))
            return true;

        var journal = mode == Naming.Rename && Journal is not null ? Store.RenameJournal(Journal, name) : Store.CreateJournal(name);

        if (journal is not null)
        {
            if (mode == Naming.New)
            {
                Note = null;
                SetView(DiaryView.List);
            }

            Journal = journal;
        }

        Reload();
        ShowFailure(journal is null ? JOURNAL_NOT_CHANGED_LINE : null);

        return true;
    }

    private void CancelNaming()
    {
        NamingMode = Naming.None;
        NameBox.IsFocused = false;
        NamePane.Visible = false;
        RefreshActions();
    }

    private void AskDeleteJournal()
    {
        if (Journal is not { } journal || Store is not { } store)
            return;

        Ask(
            $"Delete the journal \"{journal}\" and its notes?",
            () =>
            {
                var deleted = store.DeleteJournal(journal);

                if (deleted && (Journal == journal))
                {
                    Journal = null;
                    Note = null;
                    SetView(DiaryView.List);
                }

                Reload();
                ShowFailure(deleted ? null : JOURNAL_NOT_CHANGED_LINE);
            });
    }

    // ── notes ──

    private void OpenNote(int index)
    {
        if (Store is null || Journal is null || (index < 0) || (index >= Notes.Count))
            return;

        Note = Notes[index].FileName;
        NoteIsNew = false;
        var text = Store.ReadNote(Journal, Note);
        NoteProblem = ProblemOf(text);
        Viewer.SetMarkdown(text ?? string.Empty);
        NoteList?.SetSelectedIndex(index);
        SetView(DiaryView.Read);
    }

    //< and >: the list pages; a note goes to the newer or the older note
    private void Step(bool forward)
    {
        if (View == DiaryView.List)
            NoteList?.PageBy(forward ? 1 : -1);
        else if (View == DiaryView.Read)
            OpenNote(IndexOfNote() + (forward ? 1 : -1));
    }

    private void NewNote()
    {
        if (Store is null || !LeaveEdit())
            return;

        Journal ??= Store.CreateJournal(DEFAULT_JOURNAL);

        if (Journal is null)
            return;

        Note = Store.NewNoteName(Journal, Now());
        NoteIsNew = true;
        NoteProblem = null;
        BeginEdit(string.Empty);
        Reload();
    }

    //E reads the note again, so the edit starts from the file
    private void Edit()
    {
        if ((View != DiaryView.Read) || NoteProblem is not null || Store is null || Journal is null || Note is null)
            return;

        var text = Store.ReadNote(Journal, Note);
        NoteProblem = ProblemOf(text);

        if (NoteProblem is null)
            BeginEdit(text!);
        else
        {
            Viewer.SetMarkdown(text ?? string.Empty);
            RefreshActions();
        }
    }

    //a note that cannot be read is not saved in this session; a save would cut the end of a note that is too long
    private static string? ProblemOf(string? text)
        => text is null ? UNREADABLE_LINE : text.Length > JournalStore.MAX_NOTE_LENGTH ? TOO_LONG_LINE : null;

    private void BeginEdit(string text)
    {
        EditStart = text;
        EditBox.Text = text;
        EditBox.CursorPosition = 0;
        EditBox.ScrollOffset = 0;
        EditBox.ResetUndoHistory();
        SetView(DiaryView.Edit);
        EditBox.IsFocused = true;
    }

    //S: the note saves and shows in view mode; a failed save keeps the edit, with the error line
    private void Save()
    {
        if (View != DiaryView.Edit || Store is null || Journal is null || Note is null)
            return;

        if (!Store.SaveNote(Journal, Note, EditBox.Text))
        {
            ShowFailure(NOT_SAVED_LINE);

            return;
        }

        NoteIsNew = false;
        Viewer.SetMarkdown(EditBox.Text);
        SetView(DiaryView.Read);
        LoadNotes();
    }

    //X: the changes go; a new note that was never saved goes back to the list
    private void CancelEdit()
    {
        if (View != DiaryView.Edit)
            return;

        if (NoteIsNew)
        {
            Note = null;
            NoteIsNew = false;
            SetView(DiaryView.List);
            LoadNotes();
        } else
            SetView(DiaryView.Read);
    }

    //an edit that the player leaves other than with X saves: a close, a click on a journal, a new note or journal, Start
    //Journal, another character, the end of the session. A failed save keeps the edit, with the error line, and returns
    //false, so the action that leaves does not go on and the text is not lost
    private bool LeaveEdit()
    {
        if ((View != DiaryView.Edit) || Store is null || Journal is null || Note is null)
            return true;

        var text = EditBox.Text;

        if ((text != EditStart) && !(NoteIsNew && string.IsNullOrWhiteSpace(text)) && !Store.SaveNote(Journal, Note, text))
        {
            ShowFailure(NOT_SAVED_LINE);

            return false;
        }

        NoteIsNew = false;
        SetView(DiaryView.List);

        return true;
    }

    private void AskDeleteNote()
    {
        var note = View == DiaryView.Read ? Note
            : NoteList is { SelectedIndex: >= 0 } list && (list.SelectedIndex < Notes.Count) ? Notes[list.SelectedIndex].FileName : null;

        if (note is null || Journal is not { } journal || Store is not { } store)
            return;

        Ask(
            "Delete this note?",
            () =>
            {
                var deleted = store.DeleteNote(journal, note);

                if (deleted && (Note == note))
                {
                    Note = null;

                    if (View != DiaryView.List)
                        SetView(DiaryView.List);
                }

                LoadNotes();
                ShowFailure(deleted ? null : NOTE_NOT_DELETED_LINE);
            });
    }

    //the host shows the question; the answer acts only while the question is the one that shows, so a delete never acts
    //on a journal or a note that changed after the player asked
    private void Ask(string question, Action delete)
    {
        var number = Question = ++QuestionCount;

        DeleteAsked?.Invoke(
            question,
            () =>
            {
                if (Question != number)
                    return;

                Question = 0;
                delete();
            });
    }

    private void WithdrawQuestion()
    {
        if (Question == 0)
            return;

        Question = 0;
        DeleteWithdrawn?.Invoke();
    }

    private void ShowFailure(string? line)
    {
        Failure = line;
        RefreshActions();
    }

    // ── views ──

    private void SetView(DiaryView view)
    {
        if ((View == DiaryView.Edit) && (view != DiaryView.Edit))
            EditBox.IsFocused = false;

        View = view;
        Failure = null;

        if (NoteList is not null)
            NoteList.Visible = view == DiaryView.List;

        Viewer.Visible = view == DiaryView.Read;
        EditPane.Visible = view == DiaryView.Edit;
        EditBar.Visible = view == DiaryView.Edit;
        RefreshActions();
    }

    //the tools of the view, from the left and from the right, and the status line between them
    private void RefreshActions()
    {
        foreach (var tool in Tools)
            tool.Visible = false;

        //the journal tools, or the name field in their place
        if (NamingMode == Naming.None)
        {
            NewJournalButton.Visible = true;
            NewJournalButton.SetBounds(MainHudLayout.MailToolAt(Layout.Tools, 0));
            RenameButton.Visible = true;
            RenameButton.SetBounds(MainHudLayout.MailToolAt(Layout.Tools, 1));
            DeleteJournalButton.Visible = true;
            DeleteJournalButton.SetBounds(MainHudLayout.MailToolFromRight(Layout.Tools, 0));
        }

        NewJournalButton.SetEnabled(Store is not null);
        RenameButton.SetEnabled(Journal is not null);
        DeleteJournalButton.SetEnabled(Journal is not null);

        int left, right;

        switch (View)
        {
            case DiaryView.List:
            {
                var selected = NoteList is { SelectedIndex: >= 0 } list && (list.SelectedIndex < Notes.Count);
                PrevButton.TooltipLines = ButtonTooltip.Text("Previous page");
                NextButton.TooltipLines = ButtonTooltip.Text("Next page");
                left = PlaceLeft(PrevButton, NextButton);
                right = PlaceRight(DeleteButton, NewNoteButton);
                NewNoteButton.SetEnabled(Store is not null);
                DeleteButton.SetEnabled(selected);

                break;
            }

            case DiaryView.Read:
            {
                var index = IndexOfNote();
                PrevButton.TooltipLines = ButtonTooltip.Text("Newer note");
                NextButton.TooltipLines = ButtonTooltip.Text("Older note");
                left = PlaceLeft(UpButton, PrevButton, NextButton);
                right = PlaceRight(DeleteButton, EditButton);
                PrevButton.SetEnabled(index > 0);
                NextButton.SetEnabled((index >= 0) && (index < Notes.Count - 1));
                EditButton.SetEnabled(NoteProblem is null);
                DeleteButton.SetEnabled(true);

                break;
            }

            default:
                left = PlaceLeft(CancelButton);
                right = PlaceRight(SaveButton);

                break;
        }

        if (View != DiaryView.Read)
        {
            PrevButton.SetEnabled(true);
            NextButton.SetEnabled(true);
        }

        var (text, role) = StatusLine();
        Status.Text = text;
        Status.SetForegroundRole(role);
        Status.Visible = text.Length > 0;

        var statusX = MainHudLayout.MailToolAt(Layout.Toolbar, left).X;
        var statusRight = right > 0 ? MainHudLayout.MailToolFromRight(Layout.Toolbar, right - 1).X : Layout.Toolbar.Right;
        Status.SetBounds(new Rectangle(statusX, Layout.Toolbar.Y, Math.Max(0, statusRight - statusX), Layout.Toolbar.Height));
    }

    private (string Text, string Role) StatusLine()
        => View switch
        {
            _ when Failure is not null => (Failure, ThemeRoles.TextError),
            DiaryView.Read when NoteProblem is not null => (NoteProblem, ThemeRoles.TextError),
            DiaryView.List when Store is not null && Journal is null => (NO_JOURNAL_LINE, ThemeRoles.TextDisabled),
            DiaryView.List when Journal is not null && (Notes.Count == 0) => (NO_NOTE_LINE, ThemeRoles.TextDisabled),
            _ => (string.Empty, ThemeRoles.TextDisabled)
        };

    private int PlaceLeft(params TextButton[] tools)
    {
        for (var i = 0; i < tools.Length; i++)
        {
            tools[i].Visible = true;
            tools[i].SetBounds(MainHudLayout.MailToolAt(Layout.Toolbar, i));
        }

        return tools.Length;
    }

    //the first tool is at the right end
    private int PlaceRight(params TextButton[] tools)
    {
        for (var i = 0; i < tools.Length; i++)
        {
            tools[i].Visible = true;
            tools[i].SetBounds(MainHudLayout.MailToolFromRight(Layout.Toolbar, i));
        }

        return tools.Length;
    }

    // ── layout ──

    public override void Update(GameTime gameTime)
    {
        //Escape or a press outside ended the typing of a name: the name is given up
        if ((NamingMode != Naming.None) && !NameBox.IsFocused)
            CancelNaming();

        base.Update(gameTime);

        if (EditPane.Visible)
            TextBoxScrollSync.Sync(EditBox, EditBar);
    }

    protected override void LayOut(int width, int height)
    {
        Layout = MainHudLayout.DiaryIn(width, height);

        Header.SetBounds(Layout.Header);
        NamePane.SetBounds(Layout.Tools);
        NameBox.SetBounds(new Rectangle(0, 0, Layout.Tools.Width, Layout.Tools.Height));
        Viewer.SetBounds(Layout.Body);
        EditPane.SetBounds(Layout.Body with { Width = Math.Max(0, Layout.Body.Width - ScrollBarControl.DEFAULT_WIDTH) });
        EditBox.SetBounds(new Rectangle(0, 0, EditPane.Width, EditPane.Height));
        EditBar.SetBounds(new Rectangle(EditPane.X + EditPane.Width, Layout.Body.Y, ScrollBarControl.DEFAULT_WIDTH, Layout.Body.Height));

        //the lists hold the rows that fit their height, so a new height makes them again
        if (JournalList is null || (JournalList.Height != Layout.Journals.Height))
        {
            if (JournalList is not null)
                RemoveChild(JournalList.Name);

            JournalList = new VirtualizedListView<string, HudTextRow<string>>(
                Layout.Journals,
                MainHudLayout.MAIL_ROW,
                NewJournalRow,
                (row, slot) =>
                {
                    var journal = slot.Kind == VirtualRowKind.Item ? slot.Item : null;
                    row.Bind(journal, journal ?? string.Empty, journal is not null && (journal == Journal));
                })
            {
                Name = "journals"
            };

            AddChild(JournalList);
            JournalList.SetItems(Journals);
        }

        if (NoteList is null || (NoteList.Height != Layout.Body.Height))
        {
            if (NoteList is not null)
                RemoveChild(NoteList.Name);

            NoteList = new VirtualizedListView<JournalNote, DiaryNoteRow>(
                Layout.Body,
                MainHudLayout.MAIL_ROW,
                (w, i) => new DiaryNoteRow(w, MainHudLayout.MAIL_ROW) { Name = $"note_{i}" },
                (row, slot) => row.Bind(slot.Kind == VirtualRowKind.Item ? slot.Item : null, slot.Selected))
            {
                Name = "notes",
                Selectable = true,
                Visible = View == DiaryView.List
            };

            NoteList.SelectionChanged += _ => RefreshActions();
            NoteList.ItemActivated += OpenNote;
            AddChild(NoteList);
            NoteList.SetItems(Notes);
            NoteList.SetSelectedIndex(IndexOfNote());
        }

        RefreshActions();
    }

    private HudTextRow<string> NewJournalRow(int width, int index)
    {
        var row = new HudTextRow<string>(width, MainHudLayout.MAIL_ROW) { Name = $"journal_{index}" };
        row.Clicked += SelectJournal;

        return row;
    }
}

/// <summary>
///     A note row of the Diary window: the date and the title. A note that cannot be read shows its title in the error
///     colour. The row lets the mouse through to its list, which selects it and opens it on a double click.
/// </summary>
internal sealed class DiaryNoteRow : UIPanel
{
    private const int PAD = 4;

    private readonly UILabel DateLabel;
    private readonly UILabel TitleLabel;

    public DiaryNoteRow(int width, int height)
    {
        Width = width;
        Height = height;
        Visible = false;
        IsPassThrough = true;

        DateLabel = HudText.Label("date", ThemeRoles.TextDisabled);
        DateLabel.SetBounds(new Rectangle(PAD, 0, MainHudLayout.DIARY_DATE_WIDTH, height));
        AddChild(DateLabel);

        var titleX = DateLabel.X + DateLabel.Width;
        TitleLabel = HudText.Label("title", ThemeRoles.Text);
        TitleLabel.SetBounds(new Rectangle(titleX, 0, Math.Max(0, width - titleX - PAD), height));
        AddChild(TitleLabel);
    }

    public JournalNote? Note { get; private set; }

    public bool IsSelected { get; private set; }

    internal string DateShown => DateLabel.Text;

    internal string TitleShown => TitleLabel.Text;

    protected internal override Color? DrawnBackgroundColor => IsSelected ? ThemeColor(ThemeRoles.RowSelected) : null;

    /// <summary>Shows a note, or hides the row for null.</summary>
    public void Bind(JournalNote? note, bool selected)
    {
        Note = note;
        Visible = note is not null;
        IsSelected = selected;

        if (note is null)
            return;

        DateLabel.Text = DateText(note.Written);
        TitleLabel.Text = note.Title ?? DiaryWindowControl.UNREADABLE_TITLE;
        TitleLabel.SetForegroundRole(note.Title is null ? ThemeRoles.TextError : selected ? ThemeRoles.TextSelected : ThemeRoles.Text);
    }

    /// <summary>The date of a note row: the day, the month and the year.</summary>
    internal static string DateText(DateTime written) => written.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
}
