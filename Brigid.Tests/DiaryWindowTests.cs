using System.Reflection;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Data.Repositories;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.ViewModel;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace Brigid.Tests;

// BRIG-155, BRIG-183: the Diary window of the new HUD. The journals at the left, with + R D; the notes of a journal at the
// right, the newest first; a note in view mode and in edit mode; the delete questions; Start Journal.
[Collection("FontEngine")]
public sealed class DiaryWindowTests : IDisposable
{
    private static readonly DateTime Morning = new(2026, 12, 9, 8, 30, 15);

    private readonly string Root = Path.Combine(Path.GetTempPath(), "brigid-diary-" + Guid.NewGuid().ToString("N"));

    //the journals of another character
    private string OtherRoot => Root + "-other";
    private readonly List<UIElement> Owned = [];
    private readonly List<(string Question, Action Delete)> Asked = [];
    private readonly JournalStore Store;

    public DiaryWindowTests()
    {
        FontEngine.Initialize(0);
        Store = new JournalStore(Root);
    }

    public void Dispose()
    {
        foreach (var owned in Owned)
            owned.Dispose();

        if (Directory.Exists(Root))
            Directory.Delete(Root, true);
        else if (File.Exists(Root))
            File.Delete(Root);

        if (Directory.Exists(OtherRoot))
            Directory.Delete(OtherRoot, true);
    }


    private (MainHudControl Hud, DiaryWindowControl Window) NewWindow(bool open = true)
    {
        var hud = new MainHudControl(DispatchProxy.Create<IWorldHud, MainHudControlTests.RecordingHud>(), attributes: new PlayerAttributes(), chat: new Chat());
        Owned.Add(hud);

        var window = new DiaryWindowControl { Now = () => Morning };
        window.DeleteAsked += (question, delete) => Asked.Add((question, delete));
        window.UseStore(Store);
        hud.Windows.BindPanel(HudWindows.Diary, window, window.Opened, window.Closed);

        if (open)
            hud.Windows.Open(HudWindows.Diary);

        return (hud, window);
    }

    private string Save(string journal, DateTime time, string text)
    {
        var note = Store.NewNoteName(journal, time);
        Assert.True(Store.SaveNote(journal, note, text));

        return note;
    }

    private string Read(string journal, string note) => File.ReadAllText(Path.Combine(Root, journal, note));

    private static void Click(UIElement element) => element.OnClick(new ClickEvent { Button = MouseButton.Left });

    private static void Click(DiaryWindowControl window, string tool)
    {
        var button = window.FindChild<TextButton>(tool)!;
        Assert.True(button.Visible && button.Enabled, $"{tool} is not shown or not enabled");
        Click(button);
    }

    private static string[] ToolNames(DiaryWindowControl window) => window.ToolsShown.Select(tool => tool.Name).ToArray();

    private static void Press(UIElement element, Keys key) => element.OnKeyDown(new KeyDownEvent { Key = key });

    //a double click on note row index of the list
    private static void OpenNote(DiaryWindowControl window, int index)
    {
        var list = window.NoteRows!;
        list.BindRowsNow();
        var row = list.Children.OfType<DiaryNoteRow>().OrderBy(row => row.Y).ElementAt(index);
        list.OnDoubleClick(new DoubleClickEvent { Button = MouseButton.Left, ScreenX = row.ScreenX + 4, ScreenY = row.ScreenY + 4 });
    }

    private static void SelectNote(DiaryWindowControl window, int index)
    {
        var list = window.NoteRows!;
        list.BindRowsNow();
        var row = list.Children.OfType<DiaryNoteRow>().OrderBy(row => row.Y).ElementAt(index);
        list.OnClick(new ClickEvent { Button = MouseButton.Left, ScreenX = row.ScreenX + 4, ScreenY = row.ScreenY + 4 });
    }

    [Fact]
    public void TheWindowOpensOnTheJournalThatChangedLastWithItsNotesTheNewestFirst()
    {
        Save("Home", Morning, "# Chores");
        Save("Trip", Morning, "# Day one");
        Save("Trip", Morning.AddDays(1), "# Day two");
        Directory.SetLastWriteTimeUtc(Path.Combine(Root, "Home"), Morning);
        Directory.SetLastWriteTimeUtc(Path.Combine(Root, "Trip"), Morning.AddDays(3));

        var (_, window) = NewWindow();
        window.BindRowsNow();

        Assert.Equal("Trip", window.Journal);
        Assert.Equal(["Home", "Trip"], window.JournalRows.OrderBy(row => row.Y).Select(row => row.TextShown));
        Assert.Equal(["Trip"], window.JournalRows.Where(row => row.IsSelected).Select(row => row.TextShown));

        var rows = window.NoteRows!.Children.OfType<DiaryNoteRow>().Where(row => row.Visible).OrderBy(row => row.Y).ToList();
        Assert.Equal(["Day two", "Day one"], rows.Select(row => row.TitleShown));
        Assert.Equal(["10 Dec 2026", "9 Dec 2026"], rows.Select(row => row.DateShown));
        Assert.True(window.ShowsList);
        Assert.Equal(["previous", "next", "new_note", "delete", "new_journal", "rename_journal", "delete_journal"], ToolNames(window));
    }

    [Fact]
    public void WithNoJournalTheListSaysHowToMakeOne()
    {
        var (_, window) = NewWindow();

        Assert.Null(window.Journal);
        Assert.Equal(DiaryWindowControl.NO_JOURNAL_LINE, window.StatusText);
        Assert.False(window.FindChild<TextButton>("rename_journal")!.Enabled);
        Assert.False(window.FindChild<TextButton>("delete_journal")!.Enabled);
    }

    [Fact]
    public void PlusNamesANewJournalAndEnterMakesIt()
    {
        var (_, window) = NewWindow();

        Click(window, "new_journal");

        Assert.True(window.ShowsNameField);
        Assert.True(window.NameField.IsFocused);
        Assert.DoesNotContain("new_journal", ToolNames(window));

        window.NameField.Text = "Trip";
        Press(window.FindChild<InputSlotPane>("name_pane")!, Keys.Enter);

        Assert.False(window.ShowsNameField);
        Assert.False(window.NameField.IsFocused);
        Assert.Equal("Trip", window.Journal);
        Assert.Equal(["Trip"], Store.Journals());
        Assert.Equal(DiaryWindowControl.NO_NOTE_LINE, window.StatusText);
    }

    [Fact]
    public void EscapeGivesUpTheName()
    {
        var (_, window) = NewWindow();

        Click(window, "new_journal");
        window.NameField.Text = "Trip";
        Press(window.FindChild<InputSlotPane>("name_pane")!, Keys.Escape);
        window.Update(new GameTime());

        Assert.False(window.ShowsNameField);
        Assert.Contains("new_journal", ToolNames(window));
        Assert.Empty(Store.Journals());
    }

    [Fact]
    public void AnEmptyNameMakesNoJournal()
    {
        var (_, window) = NewWindow();

        Click(window, "new_journal");
        window.NameField.Text = "   ";
        Press(window.FindChild<InputSlotPane>("name_pane")!, Keys.Enter);

        Assert.Empty(Store.Journals());
        Assert.False(window.ShowsNameField);
    }

    [Fact]
    public void RRenamesTheSelectedJournal()
    {
        var note = Save("Trip", Morning, "# Day one");
        var (_, window) = NewWindow();

        Click(window, "rename_journal");
        Assert.Equal("Trip", window.NameField.Text);

        window.NameField.Text = "Voyage";
        Press(window.FindChild<InputSlotPane>("name_pane")!, Keys.Enter);

        Assert.Equal("Voyage", window.Journal);
        Assert.Equal(["Voyage"], Store.Journals());
        Assert.Equal("# Day one", Read("Voyage", note));
        Assert.Equal(["Day one"], window.NotesShown.Select(n => n.Title));
    }

    [Fact]
    public void DAsksAndTheAnswerDeletesTheJournal()
    {
        Save("Trip", Morning, "# Day one");
        var (_, window) = NewWindow();

        Click(window, "delete_journal");

        var (question, delete) = Assert.Single(Asked);
        Assert.Equal("Delete the journal \"Trip\" and its notes?", question);
        Assert.Equal(["Trip"], Store.Journals());

        delete();

        Assert.Empty(Store.Journals());
        Assert.Null(window.Journal);
        Assert.Empty(window.NotesShown);
    }

    [Fact]
    public void AClickOnAJournalShowsItsNotes()
    {
        Save("Home", Morning, "# Chores");
        Save("Trip", Morning, "# Day one");
        var (_, window) = NewWindow();
        window.BindRowsNow();

        Click(window.JournalRows.Single(row => row.TextShown == "Home"));

        Assert.Equal("Home", window.Journal);
        Assert.Equal(["Chores"], window.NotesShown.Select(n => n.Title));
    }

    [Fact]
    public void ADoubleClickOpensANoteInViewModeAndEEditsIt()
    {
        Save("Trip", Morning, "# Day one\nThe road.");
        var (_, window) = NewWindow();

        OpenNote(window, 0);

        Assert.True(window.ShowsNote);
        Assert.Equal(["Day one", "The road."], window.NoteView.Block.Layout!.Spans.Select(span => span.Text));
        Assert.Equal(["up", "previous", "next", "edit", "delete", "new_journal", "rename_journal", "delete_journal"], ToolNames(window));

        Click(window, "edit");

        Assert.True(window.ShowsEdit);
        Assert.Equal("# Day one\nThe road.", window.EditField.Text);
        Assert.True(window.EditField.IsFocused);
        Assert.Equal(JournalStore.MAX_NOTE_LENGTH, window.EditField.MaxLength);
        Assert.Equal(["cancel", "save", "new_journal", "rename_journal", "delete_journal"], ToolNames(window));
    }

    [Fact]
    public void SSavesTheNoteAndShowsItInViewMode()
    {
        var note = Save("Trip", Morning, "# Day one");
        var (_, window) = NewWindow();
        OpenNote(window, 0);
        Click(window, "edit");

        window.EditField.Text = "# Day one, again";
        Click(window, "save");

        Assert.True(window.ShowsNote);
        Assert.False(window.EditField.IsFocused);
        Assert.Equal("# Day one, again", Read("Trip", note));
        Assert.Equal(["Day one, again"], window.NotesShown.Select(n => n.Title));
    }

    [Fact]
    public void XGivesUpTheChanges()
    {
        var note = Save("Trip", Morning, "# Day one");
        var (_, window) = NewWindow();
        OpenNote(window, 0);
        Click(window, "edit");

        window.EditField.Text = "Changed";
        Click(window, "cancel");

        Assert.True(window.ShowsNote);
        Assert.Equal("# Day one", Read("Trip", note));
    }

    [Fact]
    public void PlusMakesANewNoteInEditModeThatSHasSaved()
    {
        Store.CreateJournal("Trip");
        var (_, window) = NewWindow();

        Click(window, "new_note");

        Assert.True(window.ShowsEdit);
        Assert.Equal(string.Empty, window.EditField.Text);
        Assert.True(window.EditField.IsFocused);
        Assert.Empty(Store.Notes("Trip"));

        window.EditField.Text = "# New";
        Click(window, "save");

        Assert.Equal("# New", Read("Trip", "20261209-083015.md"));
        Assert.True(window.ShowsNote);
        Assert.Equal("20261209-083015.md", window.NoteShown);
    }

    [Fact]
    public void XOnANewNoteGoesBackToTheListWithNoFile()
    {
        Store.CreateJournal("Trip");
        var (_, window) = NewWindow();

        Click(window, "new_note");
        window.EditField.Text = "Draft";
        Click(window, "cancel");

        Assert.True(window.ShowsList);
        Assert.Empty(Store.Notes("Trip"));
    }

    [Fact]
    public void ACloseDuringAnEditSavesTheEdit()
    {
        var note = Save("Trip", Morning, "# Day one");
        var (hud, window) = NewWindow();
        OpenNote(window, 0);
        Click(window, "edit");
        window.EditField.Text = "# Kept";

        hud.Windows.Close(HudWindows.Diary);

        Assert.Equal("# Kept", Read("Trip", note));
        Assert.False(window.EditField.IsFocused);
        Assert.True(window.ShowsList);
    }

    [Fact]
    public void ACloseOfANewNoteWithNoTextMakesNoFile()
    {
        Store.CreateJournal("Trip");
        var (hud, window) = NewWindow();
        Click(window, "new_note");
        window.EditField.Text = " \n ";

        hud.Windows.Close(HudWindows.Diary);

        Assert.Empty(Store.Notes("Trip"));
    }

    [Fact]
    public void TheArrowsOfANoteGoToTheNewerAndTheOlderNote()
    {
        Save("Trip", Morning, "# One");
        Save("Trip", Morning.AddDays(1), "# Two");
        Save("Trip", Morning.AddDays(2), "# Three");
        var (_, window) = NewWindow();

        OpenNote(window, 0);
        Assert.False(window.FindChild<TextButton>("previous")!.Enabled);

        Click(window, "next");
        Assert.Equal("20261210-083015.md", window.NoteShown);

        Click(window, "next");
        Assert.Equal("20261209-083015.md", window.NoteShown);
        Assert.False(window.FindChild<TextButton>("next")!.Enabled);

        Click(window, "previous");
        Assert.Equal("20261210-083015.md", window.NoteShown);

        Click(window, "up");
        Assert.True(window.ShowsList);
    }

    [Fact]
    public void DAsksAndTheAnswerDeletesTheSelectedNote()
    {
        Save("Trip", Morning, "# One");
        var two = Save("Trip", Morning.AddDays(1), "# Two");
        var (_, window) = NewWindow();

        Assert.False(window.FindChild<TextButton>("delete")!.Enabled);
        SelectNote(window, 0);
        Click(window, "delete");

        var (question, delete) = Assert.Single(Asked);
        Assert.Equal("Delete this note?", question);

        delete();

        Assert.False(File.Exists(Path.Combine(Root, "Trip", two)));
        Assert.Equal(["One"], window.NotesShown.Select(n => n.Title));
    }

    [Fact]
    public void DOnAnOpenNoteDeletesItAndGoesBackToTheList()
    {
        Save("Trip", Morning, "# One");
        var (_, window) = NewWindow();
        OpenNote(window, 0);

        Click(window, "delete");
        Asked.Single().Delete();

        Assert.True(window.ShowsList);
        Assert.Empty(window.NotesShown);
    }

    [Fact]
    public void ANoteThatCannotBeReadShowsTheErrorLineAndCannotBeEdited()
    {
        var note = Save("Trip", Morning, "# Kept");
        Store.OpenText = _ => throw new IOException("locked");
        var (_, window) = NewWindow();
        window.BindRowsNow();

        var row = window.NoteRows!.Children.OfType<DiaryNoteRow>().First(r => r.Visible);
        Assert.Equal(DiaryWindowControl.UNREADABLE_TITLE, row.TitleShown);

        OpenNote(window, 0);

        Assert.True(window.ShowsNote);
        Assert.Equal(DiaryWindowControl.UNREADABLE_LINE, window.StatusText);
        Assert.False(window.FindChild<TextButton>("edit")!.Enabled);
        Assert.True(window.FindChild<TextButton>("delete")!.Enabled);
        Assert.Equal("# Kept", Read("Trip", note));
    }

    [Fact]
    public void AFailedSaveKeepsTheEditWithTheErrorLine()
    {
        var note = Save("Trip", Morning, "# Day one");
        var (_, window) = NewWindow();
        OpenNote(window, 0);
        Click(window, "edit");

        //the note could not be read since the edit started, so the store refuses the save
        Store.OpenText = _ => throw new IOException("locked");
        Store.ReadNote("Trip", note);
        window.EditField.Text = "Changed";
        Click(window, "save");

        Assert.True(window.ShowsEdit);
        Assert.Equal(DiaryWindowControl.NOT_SAVED_LINE, window.StatusText);
        Assert.Equal("# Day one", Read("Trip", note));
    }

    [Fact]
    public void StartJournalWithNoJournalMakesTheJournalJournalAndANewNote()
    {
        var (_, window) = NewWindow();

        window.StartJournal();

        Assert.Equal([DiaryWindowControl.DEFAULT_JOURNAL], Store.Journals());
        Assert.Equal(DiaryWindowControl.DEFAULT_JOURNAL, window.Journal);
        Assert.True(window.ShowsEdit);
        Assert.True(window.EditField.IsFocused);
    }

    [Fact]
    public void StartJournalUsesTheJournalThatChangedLast()
    {
        Save("Home", Morning, "# Chores");
        Save("Trip", Morning, "# Day one");
        Directory.SetLastWriteTimeUtc(Path.Combine(Root, "Home"), Morning.AddDays(3));
        Directory.SetLastWriteTimeUtc(Path.Combine(Root, "Trip"), Morning);
        var (_, window) = NewWindow();
        window.BindRowsNow();
        Click(window.JournalRows.Single(row => row.TextShown == "Trip"));

        window.StartJournal();

        Assert.Equal("Home", window.Journal);
        Assert.True(window.ShowsEdit);
    }

    //the note could not be read since the edit started, so the store refuses its save
    private void MakeSaveFail(string journal, string note)
    {
        Store.OpenText = _ => throw new IOException("locked");
        Store.ReadNote(journal, note);
        Store.OpenText = File.OpenText;
    }

    private (MainHudControl Hud, DiaryWindowControl Window, string Note) EditFirstNote(string text)
    {
        var note = Save("Trip", Morning, "# Day one");

        //a journal made before the edit changed earlier, so the window opens on "Trip"
        foreach (var journal in Store.Journals().Where(journal => journal != "Trip"))
            Directory.SetLastWriteTimeUtc(Path.Combine(Root, journal), Morning.AddDays(-1));

        var (hud, window) = NewWindow();
        OpenNote(window, 0);
        Click(window, "edit");
        window.EditField.Text = text;

        return (hud, window, note);
    }

    [Fact]
    public void AClickOnAJournalDuringAnEditSavesTheEdit()
    {
        Store.CreateJournal("Home");
        var (_, window, note) = EditFirstNote("# Saved");
        window.BindRowsNow();

        Click(window.JournalRows.Single(row => row.TextShown == "Home"));

        Assert.Equal("# Saved", Read("Trip", note));
        Assert.Equal("Home", window.Journal);
        Assert.True(window.ShowsList);
    }

    [Fact]
    public void AFailedSaveOnAJournalClickKeepsTheEdit()
    {
        Store.CreateJournal("Home");
        var (_, window, note) = EditFirstNote("# Typed");
        MakeSaveFail("Trip", note);
        window.BindRowsNow();

        Click(window.JournalRows.Single(row => row.TextShown == "Home"));

        Assert.True(window.ShowsEdit);
        Assert.Equal("Trip", window.Journal);
        Assert.Equal("# Typed", window.EditField.Text);
        Assert.Equal(DiaryWindowControl.NOT_SAVED_LINE, window.StatusText);
    }

    [Fact]
    public void AFailedSaveOnACloseKeepsTheEditForTheNextOpen()
    {
        var (hud, window, note) = EditFirstNote("# Typed");
        MakeSaveFail("Trip", note);

        hud.Windows.Close(HudWindows.Diary);

        Assert.False(window.EditField.IsFocused);

        hud.Windows.Open(HudWindows.Diary);

        Assert.True(window.ShowsEdit);
        Assert.Equal("Trip", window.Journal);
        Assert.Equal("# Typed", window.EditField.Text);
        Assert.Equal(DiaryWindowControl.NOT_SAVED_LINE, window.StatusText);
        Assert.Equal("# Day one", Read("Trip", note));
    }

    //the folder of the journal went while the edit waited: the edit keeps its journal, and S makes the folder again
    [Fact]
    public void AnEditThatWaitsKeepsItsJournal()
    {
        var (hud, window, note) = EditFirstNote("# Typed");
        MakeSaveFail("Trip", note);
        hud.Windows.Close(HudWindows.Diary);
        Directory.Delete(Path.Combine(Root, "Trip"), true);
        Store.CreateJournal("Home");

        hud.Windows.Open(HudWindows.Diary);

        Assert.True(window.ShowsEdit);
        Assert.Equal("Trip", window.Journal);
    }

    [Fact]
    public void SaveEditSavesAnOpenEditAtTheEndOfTheSession()
    {
        var (_, window, note) = EditFirstNote("# Kept at the logout");

        Assert.True(window.SaveEdit());

        Assert.Equal("# Kept at the logout", Read("Trip", note));
    }

    [Fact]
    public void AnotherCharacterSavesTheOpenEditInTheOldJournals()
    {
        var (_, window, note) = EditFirstNote("# Kept");
        var other = new JournalStore(OtherRoot);

        window.UseStore(other);

        Assert.Equal("# Kept", Read("Trip", note));
        Assert.True(window.ShowsList);
    }

    [Fact]
    public void AChangeOfTheJournalsTakesBackTheDeleteQuestion()
    {
        Save("Trip", Morning, "# Day one");
        var (_, window) = NewWindow();
        var withdrawn = 0;
        window.DeleteWithdrawn += () => withdrawn++;

        Click(window, "delete_journal");
        Click(window, "rename_journal");
        window.NameField.Text = "Voyage";
        Press(window.FindChild<InputSlotPane>("name_pane")!, Keys.Enter);
        Store.CreateJournal("Trip");

        //the answer to the old question comes late: it deletes nothing
        Asked.Single().Delete();

        Assert.Equal(1, withdrawn);
        Assert.Equal(["Trip", "Voyage"], Store.Journals());
    }

    [Fact]
    public void ANoteThatIsTooLongCannotBeEdited()
    {
        var note = Save("Trip", Morning, new string('x', 10));
        File.WriteAllText(Path.Combine(Root, "Trip", note), new string('x', JournalStore.MAX_NOTE_LENGTH + 1));
        var (_, window) = NewWindow();

        OpenNote(window, 0);

        Assert.Equal(DiaryWindowControl.TOO_LONG_LINE, window.StatusText);
        Assert.False(window.FindChild<TextButton>("edit")!.Enabled);
    }

    [Fact]
    public void AJournalThatCannotBeMadeShowsTheErrorLine()
    {
        //the folder of the journals is a file, so no journal can be made in it
        File.WriteAllText(Root, "not a folder");
        var (_, window) = NewWindow();

        Click(window, "new_journal");
        window.NameField.Text = "Trip";
        Press(window.FindChild<InputSlotPane>("name_pane")!, Keys.Enter);

        Assert.Null(window.Journal);
        Assert.Equal(DiaryWindowControl.JOURNAL_NOT_CHANGED_LINE, window.StatusText);
    }

    [Fact]
    public void TheStartJournalButtonOfFocusedChatAsksForTheDiary()
    {
        var (hud, _) = NewWindow(open: false);
        hud.SetChatFocused(true);
        var asked = 0;
        hud.ChatBox.JournalRequested += () => asked++;

        var button = hud.ChatBox.FocusedChatButtons[1];
        Assert.Equal("start_journal", button.Name);
        Assert.True(button.Enabled);

        button.OnMouseDown(new MouseDownEvent { Button = MouseButton.Left });
        button.OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.Equal(1, asked);
    }

    [Fact]
    public void TheMailAndTheDiaryChangePlacesThroughTheirTitleButtons()
    {
        var (hud, window) = NewWindow(open: false);
        hud.Windows.LinkPanels(HudWindows.Mail, HudWindows.Diary);
        hud.Windows.Open(HudWindows.Mail);

        Click(hud.Windows.PanelFor(HudWindows.Mail).FindChild<TextButton>("diary")!);

        Assert.True(hud.Windows.PanelFor(HudWindows.Diary).Visible);
        Assert.False(hud.Windows.PanelFor(HudWindows.Mail).Visible);
        Assert.True(hud.Windows.ButtonOf(HudWindows.Mail).IsSelected);

        Click(hud.Windows.PanelFor(HudWindows.Diary).FindChild<TextButton>("mail")!);

        Assert.True(hud.Windows.PanelFor(HudWindows.Mail).Visible);
        Assert.False(hud.Windows.PanelFor(HudWindows.Diary).Visible);
        Assert.True(window.ShowsList);
    }

    [Fact]
    public void AnotherCharacterShowsItsOwnJournalsOnTheJournalThatChangedLast()
    {
        Save("Trip", Morning, "# Day one");
        var (_, window) = NewWindow();
        Assert.Equal("Trip", window.Journal);

        //the other character also has a journal "Trip", but its journal "Home" changed last
        var other = new JournalStore(OtherRoot);
        other.CreateJournal("Trip");
        other.CreateJournal("Home");
        Directory.SetLastWriteTimeUtc(Path.Combine(other.Root, "Trip"), Morning);
        Directory.SetLastWriteTimeUtc(Path.Combine(other.Root, "Home"), Morning.AddDays(1));

        window.UseStore(other);

        Assert.Equal("Home", window.Journal);
        Assert.Equal(["Home", "Trip"], window.JournalsShown);
    }

    //a new size changes the journal and note lists in place, with the rows that fit the new height
    [Fact]
    public void TheListsFollowANewSize()
    {
        var (_, window) = NewWindow();
        var size = window.Bounds;
        var journals = window.FindChild<UIElement>("journals")!;
        var notes = window.FindChild<UIElement>("notes")!;
        var (journalHeight, noteHeight) = (journals.Height, notes.Height);

        window.SetBounds(size with { Height = size.Height + 100 });

        Assert.Same(journals, window.FindChild<UIElement>("journals"));
        Assert.Same(notes, window.FindChild<UIElement>("notes"));
        Assert.Equal(journalHeight + 100, journals.Height);
        Assert.Equal(noteHeight + 100, notes.Height);
    }

    //the edit fills the body: the box in its slot pane, and the bar at the right of the pane; the bar follows the lines
    [Fact]
    public void TheEditFillsTheBodyWithItsBarAtTheRight()
    {
        var (_, window, _) = EditFirstNote(string.Join("\n", Enumerable.Range(1, 80)));
        var pane = window.FindChild<UIElement>("edit_pane")!;
        var bar = window.FindChild<ScrollBarControl>("edit_scrollbar")!;

        window.Update(new GameTime());

        Assert.Equal(new Rectangle(0, 0, pane.Width, pane.Height), window.EditField.Bounds);
        Assert.Equal(new Rectangle(pane.X + pane.Width, pane.Y, ScrollBarControl.DEFAULT_WIDTH, pane.Height), bar.Bounds);
        Assert.True(bar.MaxValue > 0);
    }

    //another character while the edit cannot be saved: the edit stays in the old journals with its error line, and the
    //new journals come when the edit ends
    [Fact]
    public void AnotherCharacterWaitsForAnEditThatCouldNotBeSaved()
    {
        var (_, window, note) = EditFirstNote("# Typed");
        MakeSaveFail("Trip", note);
        Directory.CreateDirectory(Path.Combine(OtherRoot, "Other"));
        Directory.CreateDirectory(Path.Combine(OtherRoot, "Second"));

        window.UseJournals(OtherRoot);
        window.Update(new GameTime());

        Assert.True(window.ShowsEdit);
        Assert.Equal("Trip", window.Journal);
        Assert.Equal("# Typed", window.EditField.Text);
        Assert.Equal(DiaryWindowControl.NOT_SAVED_LINE, window.StatusText);

        Click(window, "cancel");
        window.Update(new GameTime());

        Assert.True(window.ShowsList);
        Assert.Equal(["Other", "Second"], window.JournalsShown);

        //the wait ended: the next update does not start the window again
        var picked = window.Journal == "Other" ? "Second" : "Other";
        window.BindRowsNow();
        Click(window.JournalRows.Single(row => row.TextShown == picked));
        window.Update(new GameTime());

        Assert.Equal(picked, window.Journal);
    }

    //the player came back to the character of the edit before it ended: the other journals do not come
    [Fact]
    public void TheSameCharacterAgainEndsTheWait()
    {
        var (_, window, note) = EditFirstNote("# Typed");
        MakeSaveFail("Trip", note);
        Directory.CreateDirectory(Path.Combine(OtherRoot, "Other"));

        window.UseJournals(OtherRoot);
        window.UseJournals(Root);
        Click(window, "cancel");
        window.Update(new GameTime());

        Assert.Contains("Trip", window.JournalsShown);
        Assert.DoesNotContain("Other", window.JournalsShown);
    }
}
