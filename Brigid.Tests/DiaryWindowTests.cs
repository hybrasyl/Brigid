using System.Reflection;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Data.Repositories;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Screens;
using Brigid.Systems;
using Brigid.ViewModel;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace Brigid.Tests;

// BRIG-155, BRIG-183: the Diary window of the new HUD. The Journals mode lists the chat recordings and shows one,
// read-only; the Notes mode lists the player's notes, with + R D, and shows one in an edit box at all times, with S and
// C. An action that leaves a changed note asks to save it first, and a failed save keeps it. A delete asks first.
[Collection("FontEngine")]
public sealed class DiaryWindowTests : IDisposable
{
    private const string CHARACTER = "Angelique";
    private static readonly DateTime Morning = new(2026, 12, 9, 8, 30, 15);

    private readonly string Root = Path.Combine(Path.GetTempPath(), "brigid-diary-" + Guid.NewGuid().ToString("N"));

    //the folder of another character
    private string OtherRoot => Root + "-other";
    private readonly List<UIElement> Owned = [];
    private readonly List<(string Title, string Question, Action Ok)> Asked = [];
    private readonly DiaryStore Store;

    public DiaryWindowTests()
    {
        FontEngine.Initialize(0);
        Store = new DiaryStore(Root, CHARACTER);
    }

    public void Dispose()
    {
        foreach (var owned in Owned)
            owned.Dispose();

        foreach (var root in new[] { Root, OtherRoot })
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
            else if (File.Exists(root))
                File.Delete(root);
        }
    }

    private (MainHudControl Hud, DiaryWindowControl Window) NewWindow(DiaryMode mode = DiaryMode.Journals, bool open = true)
    {
        var hud = new MainHudControl(DispatchProxy.Create<IWorldHud, MainHudControlTests.RecordingHud>(), attributes: new PlayerAttributes(), chat: new Chat());
        Owned.Add(hud);

        var window = new DiaryWindowControl { Now = () => Morning };
        window.Asked += (title, question, ok) => Asked.Add((title, question, ok));
        window.UseStore(Store);
        window.SetMode(mode);
        hud.Windows.BindPanel(HudWindows.Diary, window, window.Opened, window.Closed);

        if (open)
            hud.Windows.Open(HudWindows.Diary);

        return (hud, window);
    }

    private string Journal(DateTime started, string text)
    {
        Directory.CreateDirectory(Root);
        var name = Store.JournalNameAt(started);
        File.WriteAllText(Path.Combine(Root, name), text);
        File.SetLastWriteTime(Path.Combine(Root, name), started.AddMinutes(5));

        return name;
    }

    private string Note(DateTime time, string title, string body)
    {
        var note = Store.NewNoteName(time);
        Assert.True(Store.SaveNote(note, new NoteText(title, CHARACTER, body)));

        return note;
    }

    private string NotePath(string note) => Path.Combine(Root, DiaryStore.NOTES_FOLDER, note);

    private NoteText Read(string note) => DiaryStore.Parse(File.ReadAllText(NotePath(note)));

    //a save of the note fails: a folder has the name of its file. Returns the action that makes the saves work again
    private Action MakeSaveFail(string note)
    {
        File.Delete(NotePath(note));
        Directory.CreateDirectory(NotePath(note));

        return () => Directory.Delete(NotePath(note));
    }

    private static void Click(UIElement element) => element.OnClick(new ClickEvent { Button = MouseButton.Left });

    private static void Click(DiaryWindowControl window, string tool)
    {
        var button = window.FindChild<TextButton>(tool)!;
        Assert.True(button.Visible && button.Enabled, $"{tool} is not shown or not enabled");
        Click(button);
    }

    private static bool Enabled(DiaryWindowControl window, string tool) => window.FindChild<TextButton>(tool)!.Enabled;

    private static void ClickRow(DiaryWindowControl window, string text)
    {
        window.BindRowsNow();
        Click(window.Rows.Single(row => row.TextShown == text));
    }

    private static string[] ToolNames(DiaryWindowControl window) => window.ToolsShown.Select(tool => tool.Name).ToArray();

    private static void Press(UIElement element, Keys key) => element.OnKeyDown(new KeyDownEvent { Key = key });

    private static void Name(DiaryWindowControl window, string name)
    {
        window.NameField.Text = name;
        Press(window.FindChild<InputSlotPane>("name_pane")!, Keys.Enter);
    }

    // ── journals ──

    [Fact]
    public void TheJournalsListTheNewestFirstAndTheNewestShows()
    {
        Journal(Morning.AddDays(-1), "\r\nStart Recording...\r\n\r\nolder");
        Journal(Morning, "\r\nStart Recording...\r\n\r\nAngelique: hello\r\nBob\" hi");

        var (_, window) = NewWindow();

        Assert.Equal("Journals", window.HeaderText);
        Assert.Equal(["9 Dec 2026 08:30", "8 Dec 2026 08:30"], window.ItemsShown.Select(item => item.Text));
        Assert.Equal("Angelique12090830.txt", window.JournalShown);
        Assert.Equal("9 Dec 2026 08:30", window.InfoText);
        Assert.True(window.ShowsJournalText);
        Assert.False(window.ShowsNoteEdit);
        Assert.Equal("Start Recording...\n\nAngelique: hello\nBob\" hi", window.JournalTextShown);
        Assert.Equal(["previous", "next", "send_mail", "delete", "delete_selected"], ToolNames(window));
        Assert.Equal(string.Empty, window.StatusText);
    }

    [Fact]
    public void AClickOnAJournalShowsIt()
    {
        Journal(Morning.AddDays(-1), "older");
        Journal(Morning, "newer");
        var (_, window) = NewWindow();

        ClickRow(window, "8 Dec 2026 08:30");

        Assert.Equal("Angelique12080830.txt", window.JournalShown);
        Assert.Equal("older", window.JournalTextShown);
    }

    [Fact]
    public void TheArrowsGoToTheNewerAndTheOlderJournal()
    {
        Journal(Morning.AddDays(-1), "older");
        Journal(Morning, "newer");
        var (_, window) = NewWindow();

        Assert.False(Enabled(window, "previous"));
        Click(window, "next");

        Assert.Equal("older", window.JournalTextShown);
        Assert.False(Enabled(window, "next"));

        Click(window, "previous");

        Assert.Equal("newer", window.JournalTextShown);
    }

    [Theory]
    [InlineData("delete")]
    [InlineData("delete_selected")]
    public void DAsksAndTheAnswerDeletesTheJournal(string tool)
    {
        var older = Journal(Morning.AddDays(-1), "older");
        var newer = Journal(Morning, "newer");
        var (_, window) = NewWindow();

        Click(window, tool);

        Assert.Equal(("Delete", "Delete this journal?"), (Asked.Single().Title, Asked.Single().Question));
        Assert.True(File.Exists(Path.Combine(Root, newer)));

        Asked.Single().Ok();

        Assert.False(File.Exists(Path.Combine(Root, newer)));
        Assert.Equal(older, window.JournalShown);
    }

    [Fact]
    public void TheJournalOfTheRecordingShowsItAndCannotBeDeleted()
    {
        var journal = Journal(Morning, "lines");
        var (_, window) = NewWindow();

        window.SetRecording(journal);

        Assert.Equal("9 Dec 2026 08:30" + DiaryWindowControl.RECORDING_SUFFIX, window.InfoText);
        Assert.False(Enabled(window, "delete"));
        Assert.False(Enabled(window, "delete_selected"));

        window.SetRecording(null);

        Assert.True(Enabled(window, "delete"));
    }

    [Fact]
    public void ANewRecordingShowsInTheListAtOnce()
    {
        var (_, window) = NewWindow();
        Assert.Empty(window.ItemsShown);

        var recording = Store.StartRecording(Morning)!;
        window.SetRecording(recording.FileName);
        recording.Dispose();

        Assert.Equal(recording.FileName, window.JournalShown);
        Assert.Equal("Start Recording...", window.JournalTextShown);
    }

    //a journal can be long: a recording that starts or stops reads again only the journal of that recording
    [Fact]
    public void ARecordingReadsAgainOnlyItsOwnJournal()
    {
        var older = Journal(Morning.AddDays(-1), "older");
        var (_, window) = NewWindow();
        ClickRow(window, "8 Dec 2026 08:30");
        Assert.Equal(older, window.JournalShown);

        var reads = 0;
        var open = Store.OpenText;
        Store.OpenText = path =>
        {
            reads++;

            return open(path);
        };

        var recording = Store.StartRecording(Morning)!;
        window.SetRecording(recording.FileName);
        Assert.Equal(0, reads);
        Assert.Equal(older, window.JournalShown);

        ClickRow(window, "9 Dec 2026 08:30");
        reads = 0;
        recording.Write("Angelique: hello");
        window.SetRecording(null);
        recording.Dispose();

        Assert.Equal(1, reads);
        Assert.EndsWith("Angelique: hello", window.JournalTextShown);
    }

    [Fact]
    public void AJournalThatCannotBeReadShowsTheErrorLine()
    {
        Journal(Morning, "lines");
        Store.OpenText = _ => throw new IOException("locked");

        var (_, window) = NewWindow();

        Assert.Equal(DiaryWindowControl.UNREADABLE_JOURNAL_LINE, window.StatusText);
        Assert.False(window.ShowsJournalText);
        Assert.False(Enabled(window, "send_mail"));
    }

    //no "No journal" line: the tooltips say what each button does
    [Fact]
    public void WithNoJournalTheWindowShowsNoLine()
    {
        var (_, window) = NewWindow();

        Assert.Empty(window.ItemsShown);
        Assert.Equal(string.Empty, window.StatusText);
        Assert.Equal(string.Empty, window.InfoText);
        Assert.False(Enabled(window, "delete"));
    }

    // ── the mode ──

    [Fact]
    public void TheModeButtonChangesBetweenTheJournalsAndTheNotes()
    {
        Note(Morning, "Plans", "Go north.");
        var (_, window) = NewWindow();
        var button = new TextButton("?", 14, ButtonTier.Small);
        window.BindModeButton(button);

        Assert.Equal("Note", button.Text);
        Click(button);

        Assert.Equal(DiaryMode.Notes, window.Mode);
        Assert.Equal("Journal", button.Text);
        Assert.Equal("Notes", window.HeaderText);
        Assert.Equal(["Plans"], window.ItemsShown.Select(item => item.Text));
        Assert.Equal(["previous", "next", "send_mail", "delete", "discard", "save", "new_note", "rename_note", "delete_selected"], ToolNames(window));

        Click(button);

        Assert.Equal(DiaryMode.Journals, window.Mode);
        Assert.Equal("Note", button.Text);
    }

    [Fact]
    public void TheMailAndTheDiaryChangePlacesThroughTheirTitleButtons()
    {
        var (hud, _) = NewWindow(open: false);
        hud.Windows.LinkPanels(HudWindows.Mail, HudWindows.Diary);
        hud.Windows.Open(HudWindows.Mail);

        Click(hud.Windows.PanelFor(HudWindows.Mail).FindChild<TextButton>("diary")!);

        Assert.True(hud.Windows.PanelFor(HudWindows.Diary).Visible);
        Assert.False(hud.Windows.PanelFor(HudWindows.Mail).Visible);
        Assert.True(hud.Windows.ButtonOf(HudWindows.Mail).IsSelected);

        Click(hud.Windows.PanelFor(HudWindows.Diary).FindChild<TextButton>("mail")!);

        Assert.True(hud.Windows.PanelFor(HudWindows.Mail).Visible);
        Assert.False(hud.Windows.PanelFor(HudWindows.Diary).Visible);
    }

    //the mode button is at the left of the title row, and its longer word fits it
    [Fact]
    public void TheModeButtonHoldsItsWord()
        => Assert.True(TextRenderer.MeasureWidth("Journal") <= MainHudLayout.DIARY_MODE_WIDTH - 4);

    //a long journal shows its end, from the start of a line, with a line that says so
    [Fact]
    public void ALongJournalShowsItsEnd()
    {
        var lines = Enumerable.Range(0, 5000).Select(i => $"line {i:D4}").ToList();
        Journal(Morning, string.Join("\r\n", lines));
        var (_, window) = NewWindow();

        Assert.True(window.ShowsJournalText);
        Assert.True(window.JournalTextShown.Length <= DiaryWindowControl.MAX_JOURNAL_SHOWN);
        Assert.StartsWith("line ", window.JournalTextShown);
        Assert.EndsWith("line 4999", window.JournalTextShown);
        Assert.Equal(DiaryWindowControl.JOURNAL_CUT_LINE, window.StatusText);
    }

    // ── mail ──

    [Fact]
    public void MSendsTheJournalThatShowsByMail()
    {
        Journal(Morning, "\r\nStart Recording...\r\n\r\nAngelique: hello");
        var (_, window) = NewWindow();
        List<(string Subject, string Body)> mailed = [];
        window.MailRequested += (subject, body) => mailed.Add((subject, body));

        Click(window, "send_mail");

        Assert.Equal([("Journal 9 Dec 2026 08:30", "Start Recording...\n\nAngelique: hello")], mailed);
    }

    //the journal of the recording reads its new lines at M and at a click on it
    [Fact]
    public void TheJournalOfTheRecordingReadsItsNewLines()
    {
        var (_, window) = NewWindow();
        List<string> mailed = [];
        window.MailRequested += (_, body) => mailed.Add(body);
        using var recording = Store.StartRecording(Morning)!;
        window.SetRecording(recording.FileName);

        recording.Write("Angelique: hello");
        Click(window, "send_mail");
        Assert.EndsWith("Angelique: hello", Assert.Single(mailed));

        recording.Write("Angelique: again");
        ClickRow(window, "9 Dec 2026 08:30");
        Assert.EndsWith("Angelique: again", window.JournalTextShown);
    }

    //the note goes with the text that shows, also a change that is not saved; the note keeps the change
    [Fact]
    public void MSendsTheNoteThatShowsWithItsChange()
    {
        var note = Note(Morning, "Plans", "Go north.");
        var (_, window) = NewWindow(DiaryMode.Notes);
        List<(string Subject, string Body)> mailed = [];
        window.MailRequested += (subject, body) => mailed.Add((subject, body));
        window.EditField.Text = "Go south.";

        Click(window, "send_mail");

        Assert.Equal([("Plans", "Go south.")], mailed);
        Assert.Equal("Go south.", window.EditField.Text);
        Assert.Equal("Go north.", Read(note).Body);
    }

    [Fact]
    public void MIsNotEnabledWithNothingToSend()
    {
        var (_, window) = NewWindow();
        Assert.False(Enabled(window, "send_mail"));

        window.SetMode(DiaryMode.Notes);
        Assert.False(Enabled(window, "send_mail"));
    }

    // ── notes ──

    [Fact]
    public void TheNotesListTheNewestFirstAndTheNewestShowsInTheEdit()
    {
        Note(Morning.AddDays(-1), "Older", "old text");
        Note(Morning, "Plans", "Go north.");

        var (_, window) = NewWindow(DiaryMode.Notes);

        Assert.Equal(["Plans", "Older"], window.ItemsShown.Select(item => item.Text));
        Assert.Equal("20261209-083015.md", window.NoteShown);
        Assert.Equal("9 Dec 2026|Angelique|Plans", window.InfoText);
        Assert.True(window.ShowsNoteEdit);
        Assert.False(window.ShowsJournalText);
        Assert.Equal("Go north.", window.EditField.Text);
        Assert.False(window.EditField.IsReadOnly);
    }

    [Fact]
    public void PlusNamesANewNoteAndEnterMakesIt()
    {
        var (_, window) = NewWindow(DiaryMode.Notes);

        Click(window, "new_note");

        Assert.True(window.ShowsNameField);
        Assert.True(window.NameField.IsFocused);
        Assert.DoesNotContain("new_note", ToolNames(window));

        Name(window, "Shopping");

        Assert.False(window.ShowsNameField);
        Assert.Equal("20261209-083015.md", window.NoteShown);
        Assert.Equal(new NoteText("Shopping", CHARACTER, string.Empty), Read(window.NoteShown!));
        Assert.Equal(["Shopping"], window.ItemsShown.Select(item => item.Text));
        Assert.True(window.EditField.IsFocused);
    }

    [Fact]
    public void AnEmptyNameMakesAnUntitledNote()
    {
        var (_, window) = NewWindow(DiaryMode.Notes);

        Click(window, "new_note");
        Name(window, "   ");

        Assert.Equal(DiaryStore.UNTITLED, Read(window.NoteShown!).Title);
    }

    [Fact]
    public void EscapeGivesUpTheName()
    {
        var (_, window) = NewWindow(DiaryMode.Notes);

        Click(window, "new_note");
        Press(window.FindChild<InputSlotPane>("name_pane")!, Keys.Escape);
        window.Update(new GameTime());

        Assert.False(window.ShowsNameField);
        Assert.Empty(Store.Notes());
    }

    [Fact]
    public void PlusAsksToSaveTheChangedNoteFirst()
    {
        var note = Note(Morning.AddDays(-1), "Plans", "old");
        var (_, window) = NewWindow(DiaryMode.Notes);
        window.EditField.Text = "typed";

        Click(window, "new_note");

        Assert.False(window.ShowsNameField);
        Assert.Equal((DiaryWindowControl.SAVE_TITLE, DiaryWindowControl.SAVE_QUESTION), (Asked.Single().Title, Asked.Single().Question));

        Asked.Single().Ok();

        Assert.True(window.ShowsNameField);

        Name(window, "Next");

        Assert.Equal("typed", Read(note).Body);
        Assert.Equal(["Next", "Plans"], window.ItemsShown.Select(item => item.Text));
    }

    [Fact]
    public void RRenamesTheNoteInPlaceAndSavesTheTitleOnly()
    {
        var note = Note(Morning, "Plans", "old");
        var (_, window) = NewWindow(DiaryMode.Notes);
        window.EditField.Text = "typed";

        Click(window, "rename_note");

        Assert.Equal("Plans", window.NameField.Text);

        Name(window, "Routes");

        Assert.Equal(new NoteText("Routes", CHARACTER, "old"), Read(note));
        Assert.Equal("typed", window.EditField.Text);
        Assert.Equal(["Routes"], window.ItemsShown.Select(item => item.Text));
        Assert.Equal("9 Dec 2026|Angelique|Routes", window.InfoText);
    }

    //a rename wrote the old author back over a change from another editor
    [Fact]
    public void ARenameKeepsTheAuthorOfTheFile()
    {
        var note = Store.NewNoteName(Morning);
        Store.SaveNote(note, new NoteText("Plans", "Bob", "old"));
        var (_, window) = NewWindow(DiaryMode.Notes);
        Store.SaveNote(note, new NoteText("Plans", "Carol", "changed"));

        Click(window, "rename_note");
        Name(window, "Routes");

        Assert.Equal(new NoteText("Routes", "Carol", "changed"), Read(note));
        Assert.Equal("9 Dec 2026|Carol|Routes", window.InfoText);
    }

    [Fact]
    public void AnEmptyRenameKeepsTheTitle()
    {
        var note = Note(Morning, "Plans", "old");
        var (_, window) = NewWindow(DiaryMode.Notes);

        Click(window, "rename_note");
        Name(window, " ");

        Assert.Equal("Plans", Read(note).Title);
    }

    [Fact]
    public void SSavesTheNote()
    {
        var note = Note(Morning, "Plans", "old");
        var (_, window) = NewWindow(DiaryMode.Notes);
        window.EditField.Text = "new text";

        Click(window, "save");

        Assert.Equal(new NoteText("Plans", CHARACTER, "new text"), Read(note));
        Assert.Equal(string.Empty, window.StatusText);
    }

    //the list keeps the note that a save writes, and a note whose file was gone shows in the list again
    [Fact]
    public void ASaveOfANoteWhoseFileWasGoneShowsItInTheListAgain()
    {
        var note = Note(Morning, "Plans", "old");
        var (_, window) = NewWindow(DiaryMode.Notes);
        window.EditField.Text = "new text";
        File.Delete(NotePath(note));
        window.Closed();
        window.Opened();
        Assert.Empty(window.ItemsShown);

        Click(window, "save");

        Assert.Equal(new DiaryItem(note, "Plans", false), Assert.Single(window.ItemsShown));
    }

    //a note of another character keeps its author at a save
    [Fact]
    public void ASaveKeepsTheAuthor()
    {
        var note = Store.NewNoteName(Morning);
        Store.SaveNote(note, new NoteText("Shared", "Bob", "old"));
        var (_, window) = NewWindow(DiaryMode.Notes);
        window.EditField.Text = "new";

        Click(window, "save");

        Assert.Equal("Bob", Read(note).Author);
        Assert.Equal("9 Dec 2026|Bob|Shared", window.InfoText);
    }

    [Fact]
    public void AClickOnAnotherNoteAsksAndOkSavesTheChange()
    {
        var older = Note(Morning.AddDays(-1), "Older", "old text");
        var newer = Note(Morning, "Plans", "Go north.");
        var (_, window) = NewWindow(DiaryMode.Notes);
        window.EditField.Text = "Go south.";

        ClickRow(window, "Older");

        Assert.Equal(newer, window.NoteShown);
        Assert.Equal("Go north.", Read(newer).Body);

        Asked.Single().Ok();

        Assert.Equal("Go south.", Read(newer).Body);
        Assert.Equal(older, window.NoteShown);
        Assert.Equal("old text", window.EditField.Text);
    }

    [Fact]
    public void TheArrowsAskToSaveTheChangeAndGoToTheOlderAndTheNewerNote()
    {
        var older = Note(Morning.AddDays(-1), "Older", "old text");
        var newer = Note(Morning, "Plans", "Go north.");
        var (_, window) = NewWindow(DiaryMode.Notes);
        window.EditField.Text = "changed";

        Assert.False(Enabled(window, "previous"));
        Click(window, "next");
        Asked.Single().Ok();

        Assert.Equal("changed", Read(newer).Body);
        Assert.Equal(older, window.NoteShown);

        Click(window, "previous");

        Assert.Equal(newer, window.NoteShown);
    }

    [Theory]
    [InlineData("delete")]
    [InlineData("delete_selected")]
    public void DAsksAndTheAnswerDeletesTheNote(string tool)
    {
        var older = Note(Morning.AddDays(-1), "Older", "old text");
        var newer = Note(Morning, "Plans", "Go north.");
        var (_, window) = NewWindow(DiaryMode.Notes);
        window.EditField.Text = "a change that goes with the note";

        Click(window, tool);

        Assert.Equal("Delete this note?", Asked.Single().Question);

        Asked.Single().Ok();

        Assert.False(File.Exists(NotePath(newer)));
        Assert.Equal(older, window.NoteShown);
        Assert.Equal("old text", window.EditField.Text);
    }

    [Fact]
    public void AChangeOfTheNoteTakesBackTheDeleteQuestion()
    {
        var older = Note(Morning.AddDays(-1), "Older", "old text");
        var newer = Note(Morning, "Plans", "Go north.");
        var (_, window) = NewWindow(DiaryMode.Notes);
        var withdrawn = 0;
        window.QuestionWithdrawn += () => withdrawn++;

        Click(window, "delete");
        ClickRow(window, "Older");

        //the answer to the old question comes late: it deletes nothing
        Asked.Single().Ok();

        Assert.Equal(1, withdrawn);
        Assert.True(File.Exists(NotePath(newer)));
        Assert.True(File.Exists(NotePath(older)));
    }

    [Fact]
    public void ACloseKeepsTheChangeForTheNextOpen()
    {
        var note = Note(Morning, "Plans", "old");
        var (hud, window) = NewWindow(DiaryMode.Notes);
        window.EditField.Text = "kept";

        hud.Windows.Close(HudWindows.Diary);

        Assert.Equal("old", Read(note).Body);
        Assert.Empty(Asked);

        hud.Windows.Open(HudWindows.Diary);

        Assert.Equal("kept", window.EditField.Text);
    }

    [Fact]
    public void CancelStaysOnTheChangedNote()
    {
        Note(Morning.AddDays(-1), "Older", "old text");
        var newer = Note(Morning, "Plans", "Go north.");
        var (_, window) = NewWindow(DiaryMode.Notes);
        window.EditField.Text = "typed";

        ClickRow(window, "Older");
        window.SetMode(DiaryMode.Journals);

        //the host hides a question that is not answered; nothing goes on
        Assert.Equal(2, Asked.Count);
        Assert.Equal(newer, window.NoteShown);
        Assert.Equal(DiaryMode.Notes, window.Mode);
        Assert.Equal("typed", window.EditField.Text);
        Assert.Equal("Go north.", Read(newer).Body);
    }

    [Fact]
    public void CDiscardsTheChanges()
    {
        var note = Note(Morning, "Plans", "Go north.");
        var (_, window) = NewWindow(DiaryMode.Notes);
        window.EditField.Text = "typed";

        Click(window, "discard");

        Assert.Equal("Go north.", window.EditField.Text);
        Assert.Equal("Go north.", Read(note).Body);

        window.SetMode(DiaryMode.Journals);

        Assert.Empty(Asked);
        Assert.Equal(DiaryMode.Journals, window.Mode);
    }

    [Fact]
    public void TheOtherModeAsksToSaveTheChange()
    {
        var note = Note(Morning, "Plans", "old");
        var (_, window) = NewWindow(DiaryMode.Notes);
        window.EditField.Text = "kept";

        window.SetMode(DiaryMode.Journals);

        Assert.Equal(DiaryMode.Notes, window.Mode);

        Asked.Single().Ok();

        Assert.Equal("kept", Read(note).Body);
        Assert.Equal(DiaryMode.Journals, window.Mode);
    }

    [Fact]
    public void SaveEditSavesTheChangeAtTheEndOfTheSession()
    {
        var note = Note(Morning, "Plans", "old");
        var (_, window) = NewWindow(DiaryMode.Notes);
        window.EditField.Text = "kept at the logout";

        Assert.True(window.SaveEdit());
        Assert.Equal("kept at the logout", Read(note).Body);
    }

    [Fact]
    public void AFailedSaveKeepsTheTextWithTheErrorLine()
    {
        var older = Note(Morning.AddDays(-1), "Older", "old text");
        var note = Note(Morning, "Plans", "old");
        var (_, window) = NewWindow(DiaryMode.Notes);
        MakeSaveFail(note);
        window.EditField.Text = "typed";

        ClickRow(window, "Older");
        Asked.Single().Ok();

        Assert.Equal(note, window.NoteShown);
        Assert.Equal("typed", window.EditField.Text);
        Assert.Equal(DiaryWindowControl.NOT_SAVED_LINE, window.StatusText);

        window.SetMode(DiaryMode.Journals);
        Asked.Last().Ok();

        Assert.Equal(DiaryMode.Notes, window.Mode);
        Assert.False(window.SaveEdit());
        Assert.NotEqual(older, window.NoteShown);
    }

    [Fact]
    public void AFailedSaveKeepsTheTextAndItsErrorLineOverAClose()
    {
        var note = Note(Morning, "Plans", "old");
        var (hud, window) = NewWindow(DiaryMode.Notes);
        var undo = MakeSaveFail(note);
        window.EditField.Text = "typed";

        Click(window, "save");
        hud.Windows.Close(HudWindows.Diary);
        hud.Windows.Open(HudWindows.Diary);

        Assert.Equal("typed", window.EditField.Text);
        Assert.Equal(DiaryWindowControl.NOT_SAVED_LINE, window.StatusText);

        undo();
        Click(window, "save");

        Assert.Equal("typed", Read(note).Body);
        Assert.Equal(string.Empty, window.StatusText);
    }

    [Fact]
    public void ANoteThatCannotBeReadShowsTheErrorLineAndTakesNoEdit()
    {
        var note = Note(Morning, "Plans", "old");
        Store.OpenText = _ => throw new IOException("locked");

        var (_, window) = NewWindow(DiaryMode.Notes);

        Assert.Equal(DiaryWindowControl.UNREADABLE_NOTE_LINE, window.StatusText);
        Assert.Equal(DiaryWindowControl.UNREADABLE_TITLE, window.ItemsShown.Single().Text);
        Assert.True(window.ItemsShown.Single().Unreadable);
        Assert.True(window.EditField.IsReadOnly);
        Assert.False(Enabled(window, "save"));
        Assert.False(Enabled(window, "rename_note"));
        Assert.False(Enabled(window, "send_mail"));
        Assert.True(Enabled(window, "delete"));

        Store.OpenText = File.OpenText;
        window.SetMode(DiaryMode.Journals);
        window.SetMode(DiaryMode.Notes);

        Assert.Equal("old", Read(note).Body);
    }

    [Fact]
    public void ANoteThatIsTooLongTakesNoEdit()
    {
        Directory.CreateDirectory(Path.Combine(Root, DiaryStore.NOTES_FOLDER));
        File.WriteAllText(NotePath("20261209-083015.md"), "title: Long\n\n" + new string('x', DiaryStore.MAX_NOTE_LENGTH + 1));

        var (_, window) = NewWindow(DiaryMode.Notes);

        Assert.Equal(DiaryWindowControl.TOO_LONG_LINE, window.StatusText);
        Assert.True(window.EditField.IsReadOnly);
        Assert.False(Enabled(window, "save"));
    }

    [Fact]
    public void ANoteThatCannotBeMadeShowsTheErrorLine()
    {
        //the folder of the notes is a file, so no note can be made in it
        Directory.CreateDirectory(Root);
        File.WriteAllText(Path.Combine(Root, DiaryStore.NOTES_FOLDER), "not a folder");
        var (_, window) = NewWindow(DiaryMode.Notes);

        Click(window, "new_note");
        Name(window, "Trip");

        Assert.Null(window.NoteShown);
        Assert.Equal(DiaryWindowControl.NOT_CREATED_LINE, window.StatusText);
    }

    // ── another character ──

    [Fact]
    public void AnotherCharacterSavesTheChangeInTheOldNotesAndShowsItsOwn()
    {
        var note = Note(Morning, "Plans", "old");
        var other = new DiaryStore(OtherRoot, "Bob");
        other.SaveNote(other.NewNoteName(Morning), new NoteText("Bob's", "Bob", "his"));
        var (_, window) = NewWindow(DiaryMode.Notes);
        window.EditField.Text = "kept";

        window.UseDiary(OtherRoot, "Bob");

        Assert.Equal("kept", Read(note).Body);
        Assert.Equal(["Bob's"], window.ItemsShown.Select(item => item.Text));
        Assert.Equal("his", window.EditField.Text);
    }

    //another character while the note cannot be saved: the note stays with its error line, and the other Diary comes
    //when the note has no change that is not saved
    [Fact]
    public void AnotherCharacterWaitsForANoteThatCouldNotBeSaved()
    {
        var note = Note(Morning, "Plans", "old");
        var other = new DiaryStore(OtherRoot, "Bob");
        other.SaveNote(other.NewNoteName(Morning), new NoteText("Bob's", "Bob", "his"));
        var (_, window) = NewWindow(DiaryMode.Notes);
        var undo = MakeSaveFail(note);
        window.EditField.Text = "typed";

        window.UseDiary(OtherRoot, "Bob");
        window.Update(new GameTime());

        Assert.Equal(note, window.NoteShown);
        Assert.Equal("typed", window.EditField.Text);
        Assert.Equal(DiaryWindowControl.NOT_SAVED_LINE, window.StatusText);
        Assert.Same(Store, window.StoreShown);

        //an update does not try the save again: the player saves
        undo();
        window.Update(new GameTime());

        Assert.Same(Store, window.StoreShown);
        Assert.False(File.Exists(NotePath(note)));

        Click(window, "save");
        window.Update(new GameTime());

        Assert.Equal("typed", Read(note).Body);
        Assert.Equal(["Bob's"], window.ItemsShown.Select(item => item.Text));
    }

    [Fact]
    public void TheSameCharacterAgainEndsTheWait()
    {
        var note = Note(Morning, "Plans", "old");
        var (_, window) = NewWindow(DiaryMode.Notes);
        var undo = MakeSaveFail(note);
        window.EditField.Text = "typed";

        window.UseDiary(OtherRoot, "Bob");
        window.UseDiary(Root, CHARACTER);
        undo();
        Click(window, "save");
        window.Update(new GameTime());

        Assert.Same(Store, window.StoreShown);
    }

    // ── the layout ──

    //a new size changes the list in place, with the rows that fit the new height
    [Fact]
    public void TheListFollowsANewSize()
    {
        var (_, window) = NewWindow();
        var size = window.Bounds;
        var list = window.FindChild<UIElement>("list")!;
        var height = list.Height;

        window.SetBounds(size with { Height = size.Height + 100 });

        Assert.Same(list, window.FindChild<UIElement>("list"));
        Assert.Equal(height + 100, list.Height);
    }

    //the edit fills the body under the info row: the box in its slot pane, and the bar at the right of the pane
    [Fact]
    public void TheEditFillsTheBodyWithItsBarAtTheRight()
    {
        Note(Morning, "Plans", string.Join("\n", Enumerable.Range(1, 80)));
        var (_, window) = NewWindow(DiaryMode.Notes);
        var pane = window.FindChild<UIElement>("edit_pane")!;
        var bar = window.FindChild<ScrollBarControl>("edit_scrollbar")!;
        var title = window.FindChild<UILabel>("note_title")!;

        window.Update(new GameTime());

        Assert.Equal(title.Y + title.Height, pane.Y);
        Assert.Equal(new Rectangle(0, 0, pane.Width, pane.Height), window.EditField.Bounds);
        Assert.Equal(new Rectangle(pane.X + pane.Width, pane.Y, ScrollBarControl.DEFAULT_WIDTH, pane.Height), bar.Bounds);
        Assert.True(bar.MaxValue > 0);
    }

    [Fact]
    public void EveryChildHasAUniqueName()
    {
        var (_, window) = NewWindow();

        UiAssert.NamedTree(window);
    }

    // ── review fixes ──

    //another editor changed the note
    private void WriteOutside(string note, string title, string body) => File.WriteAllText(NotePath(note), DiaryStore.Format(new NoteText(title, CHARACTER, body)));

    //a rename wrote the old body back over a change made in another editor, and the clean box then wrote it at the logout
    [Fact]
    public void ARenameKeepsTheBodyThatAnotherEditorWrote()
    {
        var note = Note(Morning, "Plans", "old");
        var (_, window) = NewWindow(DiaryMode.Notes);
        WriteOutside(note, "Plans", "outside");

        Click(window, "rename_note");
        Name(window, "Routes");

        Assert.Equal(new NoteText("Routes", CHARACTER, "outside"), Read(note));
        Assert.Equal("outside", window.EditField.Text);

        Assert.True(window.SaveEdit());
        Assert.Equal("outside", Read(note).Body);
    }

    //a rename with a change in the box keeps the change as a change, over the body of the file
    [Fact]
    public void ARenameKeepsTheChangeInTheBox()
    {
        var note = Note(Morning, "Plans", "old");
        var (_, window) = NewWindow(DiaryMode.Notes);
        WriteOutside(note, "Plans", "outside");
        window.EditField.Text = "typed";

        Click(window, "rename_note");
        Name(window, "Routes");

        Assert.Equal(new NoteText("Routes", CHARACTER, "outside"), Read(note));
        Assert.Equal("typed", window.EditField.Text);
    }

    //a note that became too long in another editor is not cut by a rename
    [Fact]
    public void ARenameDoesNotCutANoteThatBecameTooLong()
    {
        var note = Note(Morning, "Plans", "old");
        var (_, window) = NewWindow(DiaryMode.Notes);
        var longBody = new string('x', DiaryStore.MAX_NOTE_LENGTH + 1);
        File.WriteAllText(NotePath(note), "title: Plans\n\n" + longBody);

        Click(window, "rename_note");
        Name(window, "Routes");

        Assert.Equal(longBody, Read(note).Body);
        Assert.Equal(DiaryWindowControl.TOO_LONG_LINE, window.StatusText);
    }

    //a note that shows was never read again, so a save wrote over a change made in another editor
    [Fact]
    public void ANoteWithNoChangeIsReadAgainAtAnOpenAndAClick()
    {
        var note = Note(Morning, "Plans", "old");
        var (hud, window) = NewWindow(DiaryMode.Notes);

        WriteOutside(note, "Plans", "outside");
        hud.Windows.Close(HudWindows.Diary);
        hud.Windows.Open(HudWindows.Diary);
        Assert.Equal("outside", window.EditField.Text);

        WriteOutside(note, "Plans", "again");
        ClickRow(window, "Plans");
        Assert.Equal("again", window.EditField.Text);
    }

    //a note that was too long stayed locked after it was cut in another editor, until another note was selected
    [Fact]
    public void ATooLongNoteCutInAnotherEditorTakesAnEditAtAClick()
    {
        Directory.CreateDirectory(Path.Combine(Root, DiaryStore.NOTES_FOLDER));
        const string NOTE = "20261209-083015.md";
        File.WriteAllText(NotePath(NOTE), "title: Long\n\n" + new string('x', DiaryStore.MAX_NOTE_LENGTH + 1));
        var (_, window) = NewWindow(DiaryMode.Notes);
        Assert.True(window.EditField.IsReadOnly);

        File.WriteAllText(NotePath(NOTE), "title: Long\n\nshort");
        ClickRow(window, "Long");

        Assert.False(window.EditField.IsReadOnly);
        Assert.Equal("short", window.EditField.Text);
        Assert.Equal(string.Empty, window.StatusText);
    }

    //a renamed note showed its old title in the list when another note was selected
    [Fact]
    public void ARenamedNoteKeepsItsTitleInTheList()
    {
        Note(Morning.AddDays(-1), "Older", "older");
        Note(Morning, "Plans", "old");
        var (_, window) = NewWindow(DiaryMode.Notes);

        Click(window, "rename_note");
        Name(window, "Routes");
        ClickRow(window, "Older");

        Assert.Equal(["Routes", "Older"], window.ItemsShown.Select(item => item.Text));
    }

    //the last name kept its selection, so the first key of a rename replaced a part of the title
    [Fact]
    public void ANameStartsWithNoSelection()
    {
        Note(Morning, "Shopping list", "old");
        var (_, window) = NewWindow(DiaryMode.Notes);

        Click(window, "new_note");
        window.NameField.Text = "Food";
        window.NameField.SelectAll();
        Press(window.FindChild<InputSlotPane>("name_pane")!, Keys.Escape);
        window.Update(new GameTime());

        Click(window, "rename_note");

        Assert.Equal("Shopping list", window.NameField.Text);
        Assert.False(window.NameField.HasSelection);
    }

    //Tab in a note went on to the world, and toggled the tab map
    [Fact]
    public void TabStaysInTheNote()
    {
        Note(Morning, "Plans", "old");
        var (_, window) = NewWindow(DiaryMode.Notes);
        var tab = new KeyDownEvent { Key = Keys.Tab };
        window.EditField.IsFocused = true;

        window.EditField.OnKeyDown(tab);
        window.EditField.IsFocused = false;

        Assert.True(tab.Handled);
    }

    //a note is plain text: a cut and a paste kept no colour code
    [Fact]
    public void ACutOfANoteKeepsItsColourCodes()
    {
        Note(Morning, "Plans", "a {=bblue} word");
        var (_, window) = NewWindow(DiaryMode.Notes);
        var clipboard = TestClipboard.Instance.Text;

        try
        {
            window.EditField.IsFocused = true;
            window.EditField.SelectAll();
            window.EditField.OnKeyDown(new KeyDownEvent { Key = Keys.X, Modifiers = KeyModifiers.Ctrl | KeyModifiers.Meta });

            Assert.Equal("a {=bblue} word", TestClipboard.Instance.Text);
        } finally
        {
            window.EditField.IsFocused = false;
            TestClipboard.Instance.Text = clipboard;
        }
    }

    //M on the journal of a recording that could not be read showed an empty area and no line
    [Fact]
    public void MOnARecordingThatCannotBeReadShowsTheErrorLine()
    {
        var journal = Journal(Morning, "lines");
        var (_, window) = NewWindow();
        window.SetRecording(journal);
        Store.OpenText = _ => throw new IOException("locked");

        Click(window, "send_mail");

        Assert.Equal(DiaryWindowControl.UNREADABLE_JOURNAL_LINE, window.StatusText);
        Assert.False(window.ShowsJournalText);
    }

    //a rename whose read failed (another program held the file) marked the note unreadable, so no save took the change
    [Fact]
    public void ARenameWhoseReadFailsKeepsTheNoteSaveable()
    {
        var note = Note(Morning, "Plans", "old");
        var (_, window) = NewWindow(DiaryMode.Notes);
        window.EditField.Text = "typed";
        var open = Store.OpenText;
        Store.OpenText = _ => throw new IOException("locked");

        try
        {
            Click(window, "rename_note");
            Name(window, "Routes");
        } finally
        {
            Store.OpenText = open;
        }

        Assert.Equal("Plans", Read(note).Title);
        Assert.Equal("typed", window.EditField.Text);
        Assert.True(window.SaveEdit());
        Assert.Equal(new NoteText("Plans", CHARACTER, "typed"), Read(note));
    }

    //a note whose file was gone left its text in the undo of the empty box
    [Fact]
    public void ANoteThatIsGoneLeavesNoUndo()
    {
        var note = Note(Morning, "Plans", "old");
        var (hud, window) = NewWindow(DiaryMode.Notes);
        File.Delete(NotePath(note));

        hud.Windows.Close(HudWindows.Diary);
        hud.Windows.Open(HudWindows.Diary);
        window.EditField.OnKeyDown(new KeyDownEvent { Key = Keys.Z, Modifiers = KeyModifiers.Ctrl | KeyModifiers.Meta });

        Assert.Equal(string.Empty, window.EditField.Text);
        Assert.True(window.EditField.IsReadOnly);
    }

    //the world screen's confirm: a changed note saves first, and a failed save stops the exit
    [Fact]
    public void TheExitConfirmSavesTheNoteFirst()
    {
        var note = Note(Morning, "Plans", "old");
        var (_, window) = NewWindow(DiaryMode.Notes);
        var undo = MakeSaveFail(note);
        window.EditField.Text = "typed at the exit";
        var flow = new ExitFlow();

        Assert.True(flow.Begin(false));
        Assert.False(WorldScreen.ConfirmsExit(flow, window));
        Assert.False(flow.IsConfirming);
        Assert.False(flow.IsAwaitingLogout);

        undo();
        Assert.True(flow.Begin(false));
        Assert.True(WorldScreen.ConfirmsExit(flow, window));
        Assert.True(flow.IsAwaitingLogout);
        Assert.Equal("typed at the exit", Read(note).Body);
    }
}
