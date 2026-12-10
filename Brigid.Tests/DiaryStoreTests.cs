using System.Text;
using Brigid.Data.Repositories;
using Xunit;

namespace Brigid.Tests;

// BRIG-155, BRIG-183: the Diary files of a character. A journal is a chat recording in the retail format,
// <character><MMddHHmm>.txt in the character folder. A note is a Markdown file in Notes/, named by its time, with the
// title and author lines over its body; a note that cannot be read is not saved in that session.
public sealed class DiaryStoreTests : IDisposable
{
    private const string CHARACTER = "Angelique";
    private static readonly DateTime Morning = new(2026, 12, 9, 8, 30, 15);

    private readonly string Root = Path.Combine(Path.GetTempPath(), "brigid-diary-store-" + Guid.NewGuid().ToString("N"));
    private readonly DiaryStore Store;

    public DiaryStoreTests() => Store = new DiaryStore(Root, CHARACTER);

    public void Dispose()
    {
        if (Directory.Exists(Root))
            Directory.Delete(Root, true);
    }

    private string Save(DateTime time, string title, string body = "", string? author = CHARACTER)
    {
        var note = Store.NewNoteName(time);
        Assert.True(Store.SaveNote(note, new NoteText(title, author, body)));

        return note;
    }

    private string NotePath(string note) => Path.Combine(Root, DiaryStore.NOTES_FOLDER, note);

    //a journal file with the time that it last changed
    private string Journal(string name, DateTime changed, string text = "\r\nStart Recording...\r\n")
    {
        Directory.CreateDirectory(Root);
        var path = Path.Combine(Root, name);
        File.WriteAllText(path, text);
        File.SetLastWriteTime(path, changed);

        return name;
    }

    // ── notes ──

    [Fact]
    public void ANoteSavesItsTitleAndAuthorOverItsBody()
    {
        var note = Save(Morning, "Shopping", "- bread\n- milk");

        Assert.Equal("20261209-083015.md", note);
        Assert.Equal("title: Shopping\nauthor: Angelique\n\n- bread\n- milk", File.ReadAllText(NotePath(note)));
        Assert.Equal(new NoteText("Shopping", CHARACTER, "- bread\n- milk"), Store.ReadNote(note));
    }

    [Fact]
    public void ABodyThatStartsWithAnEmptyLineKeepsIt()
    {
        var note = Save(Morning, "Gap", "\n\nafter");

        Assert.Equal("\n\nafter", Store.ReadNote(note)!.Body);
    }

    [Fact]
    public void ANoteWithNoAuthorLineHasNoAuthor()
    {
        var note = Save(Morning, "Plain", "text", author: null);

        Assert.Equal("title: Plain\n\ntext", File.ReadAllText(NotePath(note)));
        Assert.Null(Store.ReadNote(note)!.Author);
    }

    //a note written outside the client, with no header: its first line with text is the title, and the whole text the body
    [Fact]
    public void ANoteWithNoHeaderTakesItsFirstLineAsTheTitle()
    {
        Directory.CreateDirectory(Path.Combine(Root, DiaryStore.NOTES_FOLDER));
        File.WriteAllText(NotePath("20261209-083015.md"), "\n# Plans\nGo north.");

        var text = Store.ReadNote("20261209-083015.md")!;

        Assert.Equal("Plans", text.Title);
        Assert.Null(text.Author);
        Assert.Equal("\n# Plans\nGo north.", text.Body);
        Assert.Equal("Plans", Assert.Single(Store.Notes()).Title);
    }

    [Theory]
    [InlineData("  Two\nlines  ", "Two lines")]
    [InlineData("   ", DiaryStore.UNTITLED)]
    [InlineData("A title that is longer than thirty-two characters", "A title that is longer than thir")]
    [InlineData("A title that is longer than     thirty-two", "A title that is longer than")]
    public void ATitleIsOneTrimmedLineOfAtMost32Characters(string title, string kept) => Assert.Equal(kept, DiaryStore.CleanTitle(title));

    [Fact]
    public void ALongTitleIsNotCutInsideASurrogatePair()
    {
        var title = new string('a', DiaryStore.MAX_TITLE_LENGTH - 1) + "\U0001F600";

        Assert.Equal(new string('a', DiaryStore.MAX_TITLE_LENGTH - 1), DiaryStore.CleanTitle(title));
    }

    [Fact]
    public void ABodyLongerThanTheLimitIsCutAtTheSave()
    {
        var note = Save(Morning, "Long", new string('x', DiaryStore.MAX_NOTE_LENGTH + 10));

        Assert.Equal(DiaryStore.MAX_NOTE_LENGTH, Store.ReadNote(note)!.Body.Length);
    }

    [Fact]
    public void TheNotesListTheNewestFirstWithTheirTitlesAndAuthors()
    {
        Save(Morning, "First");
        Save(Morning.AddHours(1), "Third", author: "Other");
        Save(Morning, "Second");

        var notes = Store.Notes();

        Assert.Equal(["Third", "Second", "First"], notes.Select(n => n.Title));
        Assert.Equal(["Other", CHARACTER, CHARACTER], notes.Select(n => n.Author));
        Assert.Equal(["20261209-093015.md", "20261209-083015-2.md", "20261209-083015.md"], notes.Select(n => n.FileName));
        Assert.Equal(Morning.AddHours(1), notes[0].Written);
    }

    [Fact]
    public void TheNotesListOnlyMarkdownFiles()
    {
        Save(Morning, "Kept");
        File.WriteAllText(NotePath("other.txt"), "no");

        Assert.Equal("Kept", Assert.Single(Store.Notes()).Title);
    }

    [Fact]
    public void ANoteThatCannotBeReadIsNotSavedInTheSession()
    {
        var note = Save(Morning, "Kept", "old");
        Store.OpenText = _ => throw new IOException("locked");

        Assert.Null(Store.ReadNote(note));
        Assert.False(Store.CanSave(note));
        Assert.False(Store.SaveNote(note, new NoteText("Kept", CHARACTER, "new")));

        Store.OpenText = File.OpenText;
        Assert.Equal("old", Store.ReadNote(note)!.Body);
        Assert.False(Store.SaveNote(note, new NoteText("Kept", CHARACTER, "new")));
    }

    //the list reads the header of each note only for its row: a failure there does not stop a save
    [Fact]
    public void AListReadThatFailsDoesNotStopTheSave()
    {
        var note = Save(Morning, "Kept", "old");
        Store.OpenText = _ => throw new IOException("locked");

        Assert.Null(Assert.Single(Store.Notes()).Title);

        Store.OpenText = File.OpenText;
        Assert.True(Store.SaveNote(note, new NoteText("Kept", CHARACTER, "new")));
    }

    [Fact]
    public void ADeletedNoteLeavesTheList()
    {
        var note = Save(Morning, "Gone");

        Assert.True(Store.DeleteNote(note));
        Assert.Empty(Store.Notes());
    }

    [Theory]
    [InlineData("../escape.md")]
    [InlineData("a/b.md")]
    public void ANameThatIsNotABareFileNameIsRefused(string note)
    {
        Assert.False(Store.SaveNote(note, new NoteText("x", null, "x")));
        Assert.Null(Store.ReadNote(note));
        Assert.False(Store.DeleteNote(note));
    }

    // ── journals ──

    [Fact]
    public void AJournalIsNamedByTheCharacterAndTheTime()
        => Assert.Equal("Angelique12090830.txt", Store.JournalNameAt(Morning));

    [Fact]
    public void TheJournalsAreTheRecordingsOfTheCharacterTheNewestFirst()
    {
        Journal("Angelique05271339.txt", new DateTime(2026, 5, 27, 14, 0, 0));
        Journal("angelique10081439.txt", new DateTime(2026, 10, 8, 15, 0, 0));
        Journal("Angelique0527.txt", Morning);
        Journal("Other05271339.txt", Morning);
        Journal("Angeliquette05271339.txt", Morning);
        Journal("Angelique0527x339.txt", Morning);
        Journal("Angelique05271339.log", Morning);

        var journals = Store.Journals();

        Assert.Equal(["angelique10081439.txt", "Angelique05271339.txt"], journals.Select(j => j.FileName));
        Assert.Equal(new DateTime(2026, 10, 8, 14, 39, 0), journals[0].Started);
        Assert.Equal(new DateTime(2026, 5, 27, 13, 39, 0), journals[1].Started);
    }

    //the file name has no year: a recording that started in December and changed last in January is of the year before
    [Fact]
    public void AJournalThatEndsInTheNextYearStartedInTheYearBefore()
    {
        Journal("Angelique12312350.txt", new DateTime(2027, 1, 1, 0, 20, 0));

        Assert.Equal(new DateTime(2026, 12, 31, 23, 50, 0), Assert.Single(Store.Journals()).Started);
    }

    [Fact]
    public void ARecordingWritesTheRetailFormat()
    {
        using (var recording = Store.StartRecording(Morning)!)
        {
            Assert.Equal("Angelique12090830.txt", recording.FileName);
            Assert.True(recording.Write("Angelique: hello"));
            Assert.True(recording.Write("Bob\" waves"));
            Assert.True(recording.Stop());
            Assert.False(recording.IsOpen);
        }

        var bytes = File.ReadAllBytes(Path.Combine(Root, "Angelique12090830.txt"));

        Assert.Equal(
            "\r\nStart Recording...\r\n\r\nAngelique: hello\r\nBob\" waves\r\nEnd Recording...\r\n",
            Encoding.UTF8.GetString(bytes));
        Assert.False(bytes.Take(3).SequenceEqual(Encoding.UTF8.Preamble.ToArray()));
    }

    //retail opens the journal to append: a second recording in the same minute goes on in the same file
    [Fact]
    public void ASecondRecordingInTheSameMinuteAppends()
    {
        Store.StartRecording(Morning)!.Stop();
        var second = Store.StartRecording(Morning)!;
        second.Write("again");
        second.Stop();

        Assert.Equal(
            "\r\nStart Recording...\r\n\r\nEnd Recording...\r\n\r\nStart Recording...\r\n\r\nagain\r\nEnd Recording...\r\n",
            File.ReadAllText(Path.Combine(Root, "Angelique12090830.txt")));
    }

    [Fact]
    public void AJournalCanBeReadWhileItRecords()
    {
        var recording = Store.StartRecording(Morning)!;
        recording.Write("line");

        Assert.Equal("\r\nStart Recording...\r\n\r\nline", Store.ReadJournal(recording.FileName));

        recording.Stop();
    }

    [Fact]
    public void ALineBreakInAChatLineIsASpace()
    {
        var recording = Store.StartRecording(Morning)!;
        recording.Write("one\ntwo");
        recording.Stop();

        Assert.Contains("\r\none two\r\n", File.ReadAllText(Path.Combine(Root, recording.FileName)));
    }

    [Fact]
    public void ARecordingThatCannotStartGivesNull()
    {
        File.WriteAllText(Root, "a file where the folder must be");

        try
        {
            Assert.Null(Store.StartRecording(Morning));
        } finally
        {
            File.Delete(Root);
        }
    }

    [Fact]
    public void AJournalThatCannotBeReadGivesNull()
    {
        var journal = Journal("Angelique12090830.txt", Morning);
        Store.OpenText = _ => throw new IOException("locked");

        Assert.Null(Store.ReadJournal(journal));
    }

    [Fact]
    public void ADeletedJournalLeavesTheList()
    {
        var journal = Journal("Angelique12090830.txt", Morning);

        Assert.True(Store.DeleteJournal(journal));
        Assert.Empty(Store.Journals());
    }

    [Fact]
    public void TheDiaryIsInTheCharacterFolder()
    {
        var settings = new LocalPlayerSettingsRepository();
        settings.UseFolderForTests(Root);

        Assert.Equal(Root, settings.CharacterFolder);
        Assert.Equal(Path.Combine(Root, DiaryStore.NOTES_FOLDER), new DiaryStore(settings.CharacterFolder, CHARACTER).NotesFolder);
    }
}
