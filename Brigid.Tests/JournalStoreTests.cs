using Brigid.Data.Repositories;
using Xunit;

namespace Brigid.Tests;

// BRIG-155, BRIG-183: the journal files of a character. A journal is a folder with a safe name, a note is a Markdown file
// named by its time, and a note that cannot be read is not saved in that session.
public sealed class JournalStoreTests : IDisposable
{
    private readonly string Root = Path.Combine(Path.GetTempPath(), "brigid-journals-" + Guid.NewGuid().ToString("N"));
    private readonly JournalStore Store;

    public JournalStoreTests() => Store = new JournalStore(Root);

    public void Dispose()
    {
        if (Directory.Exists(Root))
            Directory.Delete(Root, true);
    }

    private static readonly DateTime Morning = new(2026, 12, 9, 8, 30, 15);

    private string NotePath(string journal, string note) => Path.Combine(Root, journal, note);

    private string Save(string journal, DateTime time, string text)
    {
        var note = Store.NewNoteName(journal, time);
        Assert.True(Store.SaveNote(journal, note, text));

        return note;
    }

    [Theory]
    [InlineData("Trip", "Trip")]
    [InlineData("  a/b:c*  ", "abc")]
    [InlineData("CON", "_CON")]
    [InlineData("...", "_")]
    [InlineData("Notes.", "Notes")]
    public void AJournalNameIsASafeFolderName(string name, string folder)
    {
        Assert.Equal(folder, Store.CreateJournal(name));
        Assert.True(Directory.Exists(Path.Combine(Root, folder)));
    }

    [Fact]
    public void AJournalNameIsCutAndANameInUseGetsANumber()
    {
        var name = new string('a', 40);

        Assert.Equal(new string('a', JournalStore.MAX_NAME_LENGTH), Store.CreateJournal(name));
        Assert.Equal("Trip", Store.CreateJournal("Trip"));
        Assert.Equal("trip 2", Store.CreateJournal("trip"));
        Assert.Equal("Trip 3", Store.CreateJournal("Trip"));
        Assert.Equal([new string('a', JournalStore.MAX_NAME_LENGTH), "Trip", "trip 2", "Trip 3"], Store.Journals());
    }

    [Fact]
    public void ARenameKeepsTheNotes()
    {
        Store.CreateJournal("Trip");
        var note = Save("Trip", Morning, "# Day one");

        Assert.Equal("Voyage", Store.RenameJournal("Trip", "Voyage"));

        Assert.Equal(["Voyage"], Store.Journals());
        Assert.Equal("# Day one", File.ReadAllText(NotePath("Voyage", note)));
    }

    [Fact]
    public void ARenameCanChangeOnlyTheCase()
    {
        Store.CreateJournal("trip");

        Assert.Equal("Trip", Store.RenameJournal("trip", "Trip"));
        Assert.Equal(["Trip"], Store.Journals());
    }

    [Fact]
    public void ARenameToItsOwnNameChangesNothingAndToAnotherJournalsNameGetsANumber()
    {
        Store.CreateJournal("Trip");
        Store.CreateJournal("Home");

        Assert.Equal("Trip", Store.RenameJournal("Trip", "Trip"));
        Assert.Equal("Home 2", Store.RenameJournal("Trip", "Home"));
        Assert.Equal(["Home", "Home 2"], Store.Journals());
    }

    [Fact]
    public void ADeleteRemovesTheJournalAndItsNotes()
    {
        Store.CreateJournal("Trip");
        Save("Trip", Morning, "One");

        Assert.True(Store.DeleteJournal("Trip"));

        Assert.Empty(Store.Journals());
        Assert.False(Directory.Exists(Path.Combine(Root, "Trip")));
    }

    [Fact]
    public void ANameThatIsNotABareNameIsRefused()
    {
        Store.CreateJournal("Trip");

        Assert.False(Store.DeleteJournal(".."));
        Assert.False(Store.SaveNote("Trip", "../escape.md", "x"));
        Assert.False(Store.SaveNote("../Trip", "a.md", "x"));
        Assert.Null(Store.RenameJournal("..", "Other"));
        Assert.True(Directory.Exists(Root));
        Assert.False(File.Exists(Path.Combine(Root, "escape.md")));
    }

    [Fact]
    public void TheNotesAreTheNewestFirstWithTheTitleOfTheirFirstLine()
    {
        Store.CreateJournal("Trip");
        Save("Trip", Morning, "# Day one\nThe road.");
        Save("Trip", Morning.AddDays(2), "\n\n  ## Day three  \nRain.");
        Save("Trip", Morning.AddDays(1), "");
        File.WriteAllText(NotePath("Trip", "readme.txt"), "not a note");

        var notes = Store.Notes("Trip");

        Assert.Equal(["Day three", JournalStore.UNTITLED, "Day one"], notes.Select(note => note.Title));
        Assert.Equal([Morning.AddDays(2), Morning.AddDays(1), Morning], notes.Select(note => note.Written));
        Assert.Equal("20261209-083015.md", notes[2].FileName);
    }

    [Fact]
    public void ANoteNameInUseGetsANumber()
    {
        Store.CreateJournal("Trip");
        Save("Trip", Morning, "One");
        Save("Trip", Morning, "Two");

        Assert.Equal("20261209-083015-3.md", Store.NewNoteName("Trip", Morning));
        Assert.Equal(["Two", "One"], Store.Notes("Trip").Select(note => note.Title));
    }

    [Theory]
    [InlineData("# Hello\nBody", "Hello")]
    [InlineData("\r\n   \r\n## Two ##  \r\nBody", "Two ##")]
    [InlineData("Plain line", "Plain line")]
    [InlineData("###\n#\n", JournalStore.UNTITLED)]
    [InlineData("", JournalStore.UNTITLED)]
    public void TheTitleIsTheFirstLineWithText(string text, string title) => Assert.Equal(title, JournalStore.TitleOf(text));

    [Fact]
    public void ASaveIsCutToTheLimitAndLeavesNoTempFile()
    {
        Store.CreateJournal("Trip");
        var note = Save("Trip", Morning, new string('x', JournalStore.MAX_NOTE_LENGTH + 10));

        Assert.Equal(JournalStore.MAX_NOTE_LENGTH, File.ReadAllText(NotePath("Trip", note)).Length);
        Assert.Equal([note], Directory.EnumerateFiles(Path.Combine(Root, "Trip")).Select(Path.GetFileName));
    }

    [Fact]
    public void ASaveMakesTheJournalFolderWhenItIsAbsent()
    {
        Assert.True(Store.SaveNote("Trip", "20261209-083015.md", "One"));
        Assert.Equal(["Trip"], Store.Journals());
    }

    [Fact]
    public void ANoteThatCannotBeReadIsNotSavedInTheSession()
    {
        Store.CreateJournal("Trip");
        var note = Save("Trip", Morning, "# Kept");
        Store.OpenText = _ => throw new IOException("locked");

        Assert.Null(Store.ReadNote("Trip", note));
        Assert.Null(Store.Notes("Trip").Single().Title);
        Assert.False(Store.CanSave("Trip", note));
        Assert.False(Store.SaveNote("Trip", note, "Lost"));

        //the read works again, but the session still keeps its hands off the note
        Store.OpenText = File.OpenText;
        Assert.Equal("# Kept", Store.ReadNote("Trip", note));
        Assert.False(Store.SaveNote("Trip", note, "Lost"));
        Assert.Equal("# Kept", File.ReadAllText(NotePath("Trip", note)));

        //another note saves as before
        Assert.True(Store.SaveNote("Trip", Store.NewNoteName("Trip", Morning.AddHours(1)), "Two"));
    }

    [Fact]
    public void ATitleThatCannotBeReadDoesNotStopTheSave()
    {
        Store.CreateJournal("Trip");
        var note = Save("Trip", Morning, "# Kept");
        Store.OpenText = _ => throw new IOException("locked");

        Assert.Null(Store.Notes("Trip").Single().Title);

        Store.OpenText = File.OpenText;
        Assert.True(Store.CanSave("Trip", note));
    }

    [Fact]
    public void TheLastChangedJournalIsTheOneWhoseFolderChangedLast()
    {
        Assert.Null(Store.LastChanged());

        Store.CreateJournal("Home");
        Store.CreateJournal("Trip");
        Directory.SetLastWriteTimeUtc(Path.Combine(Root, "Home"), Morning.AddDays(1));
        Directory.SetLastWriteTimeUtc(Path.Combine(Root, "Trip"), Morning);

        Assert.Equal("Home", Store.LastChanged());
    }

    [Fact]
    public void ADeletedNoteLeavesTheList()
    {
        Store.CreateJournal("Trip");
        var note = Save("Trip", Morning, "One");

        Assert.True(Store.DeleteNote("Trip", note));
        Assert.Empty(Store.Notes("Trip"));
    }

    [Fact]
    public void TheJournalsFolderOfTheCharacterIsInItsFolder()
    {
        var settings = new LocalPlayerSettingsRepository();
        settings.UseFolderForTests(Root);

        Assert.Equal(Path.Combine(Root, JournalStore.FOLDER), settings.JournalsPath);
    }

    //a long name is cut at MAX_NAME_LENGTH, but not between the two halves of a surrogate pair
    [Fact]
    public void ALongNameIsNotCutInsideASurrogatePair()
    {
        var name = new string('a', JournalStore.MAX_NAME_LENGTH - 1) + "\U0001F600" + "b";

        Assert.Equal(new string('a', JournalStore.MAX_NAME_LENGTH - 1), JournalStore.CutName(name));
        Assert.Equal(new string('a', JournalStore.MAX_NAME_LENGTH), JournalStore.CutName(new string('a', 40)));
        Assert.Equal("short", JournalStore.CutName("short"));
    }
}
