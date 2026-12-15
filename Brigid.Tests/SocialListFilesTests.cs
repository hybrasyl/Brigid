using Brigid.Data;
using Brigid.Data.Repositories;
using Brigid.Systems;
using Brigid.ViewModel;
using Xunit;

namespace Brigid.Tests;

// BRIG-154: the files of the friends, the ignored Aislings and the family. A file that could not be read at login kept
// its list empty for the session, and each change was dropped with no message. A blocked list is now read again at the
// next load, and the GuardedFile of its file refuses the save and tells the player once (GuardedFile.NotSaved). A failed
// read logs through DataDiagnostics. The collection runs alone, so the NotSaved listener of a test hears only its own
// files.
[Collection("DataDiagnostics")]
public sealed class SocialListFilesTests : IDisposable
{
    private readonly string Folder = Directory.CreateTempSubdirectory("brigid-socialfiles-").FullName;
    private readonly LocalPlayerSettingsRepository Settings = new();
    private readonly SocialLists Lists = new(() => new DateOnly(2026, 12, 14));
    private readonly SocialListFiles Files;
    //the names of the files whose save did not go through, in the order of the notices
    private readonly List<string> Notices = [];

    public SocialListFilesTests()
    {
        Settings.UseFolderForTests(Folder);
        Files = new SocialListFiles(Lists, Settings);
        Lists.Changed += Files.Save;
        GuardedFile.NotSaved += OnNotSaved;
    }

    public void Dispose()
    {
        GuardedFile.NotSaved -= OnNotSaved;
        Directory.Delete(Folder, true);
    }

    private void OnNotSaved(GuardedFile file, SaveResult result)
    {
        if (file.Path.StartsWith(Folder, StringComparison.Ordinal))
            Notices.Add(file.FileName);
    }

    private string[] FriendFile() => File.ReadAllLines(Settings.FriendListPath);

    private string[] FriendNames() => Lists.Friends.Select(friend => friend.Name).ToArray();

    [Fact]
    public void AChangeOfAListThatCouldNotBeReadIsNotSavedAndThePlayerIsToldOnce()
    {
        Directory.CreateDirectory(Settings.FriendListPath);

        Files.Load();
        Lists.AddFriend("Ana");
        Lists.AddFriend("Bran");

        Assert.Equal(["Friendlist.cfg"], Notices);
        Assert.True(Directory.Exists(Settings.FriendListPath));
        Assert.False(File.Exists(Settings.FriendNotesPath));
    }

    [Fact]
    public void ABlockedListIsReadAgainAtTheNextLoadAndThenSaves()
    {
        Directory.CreateDirectory(Settings.FriendListPath);
        Files.Load();
        Lists.AddFriend("Ana");

        Directory.Delete(Settings.FriendListPath);
        File.WriteAllLines(Settings.FriendListPath, ["Bran"]);
        Files.Load();

        //the file takes the place of the change that did not save, and the read saves nothing and tells nothing more
        Assert.Equal(["Bran"], FriendNames());
        Assert.Single(Notices);

        Lists.AddFriend("Cara");
        Assert.Equal(["Bran", "Cara"], FriendFile());
        Assert.Single(Notices);
    }

    [Fact]
    public void AReadAgainWithNoChangeBetweenTellsNothing()
    {
        Directory.CreateDirectory(Settings.FamilyPath);
        Files.Load();

        Directory.Delete(Settings.FamilyPath);
        File.WriteAllLines(Settings.FamilyPath, ["Parent|Mae"]);
        Files.Load();

        Assert.Empty(Notices);
        Assert.Equal("Mae", Lists.ParentNames[0]);
    }

    //the spouse comes from the server and is not in Family.cfg, so a change of it on a blocked family tells nothing
    [Fact]
    public void AChangeThatIsNotInTheFileTellsNothing()
    {
        Directory.CreateDirectory(Settings.FamilyPath);
        Files.Load();

        Lists.SetSpouse("Rhona");
        Assert.Empty(Notices);

        Lists.SetParent(0, "Mae");
        Assert.Single(Notices);
    }

    //the server got each ignore of the session, so a read again keeps them, and saves them with the file
    [Fact]
    public void AnIgnoreListThatIsReadAgainKeepsTheIgnoresOfTheSession()
    {
        Directory.CreateDirectory(Settings.IgnorePath);
        Files.Load();
        Lists.AddIgnored("Dai");

        Assert.Equal(["Ignore.cfg"], Notices);

        Lists.AddIgnored("Eve");

        //a name that the file has in another case is not added twice
        Directory.Delete(Settings.IgnorePath);
        File.WriteAllLines(Settings.IgnorePath, ["Bran||", "eve||"]);
        Files.Load();

        Assert.Equal(["Bran", "eve", "Dai"], Lists.Ignored.Select(entry => entry.Name));
        Assert.Equal(["Bran", "eve", "Dai"], Settings.LoadIgnored()!.Select(entry => entry.Name));
        Assert.Single(Notices);
    }

    [Fact]
    public void AReadThatFailsAgainKeepsWhatTheListShows()
    {
        Directory.CreateDirectory(Settings.IgnorePath);
        Files.Load();
        Lists.AddIgnored("Dai");

        Files.Load();

        Assert.Equal(["Dai"], Lists.Ignored.Select(entry => entry.Name));
        Assert.True(Directory.Exists(Settings.IgnorePath));
    }

    [Fact]
    public void AListThatWasReadIsNotReadAgain()
    {
        File.WriteAllLines(Settings.FriendListPath, ["Ana"]);
        Files.Load();

        File.WriteAllLines(Settings.FriendListPath, ["Bran"]);
        Files.Load();

        Assert.Equal(["Ana"], FriendNames());
    }

    [Fact]
    public void ASaveThatFailsIsToldOnceAndTheEndOfTheSessionSavesItAgain()
    {
        Files.Load();
        Directory.CreateDirectory(Settings.FriendListPath);

        Lists.AddFriend("Ana");
        Lists.AddFriend("Bran");

        Assert.Equal(["Friendlist.cfg"], Notices);

        Directory.Delete(Settings.FriendListPath);
        Files.EndSession();

        Assert.Equal(["Ana", "Bran"], FriendFile());
    }

    [Fact]
    public void AChangeBeforeTheLoadSavesNothing()
    {
        Lists.AddFriend("Ana");

        Assert.False(File.Exists(Settings.FriendListPath));
        Assert.Empty(Notices);
    }

    //a Familylist.cfg that could not be read at the first load refused the saves of the missing Family.cfg, and the next
    //load read that missing file as a failed read, so the legacy family did not load until the client started again
    [Fact]
    public void ALegacyFamilyThatWasLockedLoadsAtTheNextLoad()
    {
        File.WriteAllLines(Settings.FamilyListPath, ["Mae", "Dai"]);

        using (new FileStream(Settings.FamilyListPath, FileMode.Open, FileAccess.Read, FileShare.None))
            Files.Load();

        Assert.False(File.Exists(Settings.FamilyPath));

        Files.Load();

        Assert.Equal(["Parent|Mae", "Parent|Dai"], File.ReadAllLines(Settings.FamilyPath));
    }

    [Fact]
    public void AFamilyFromTheLegacyFileIsSavedAtOnce()
    {
        File.WriteAllLines(Settings.FamilyListPath, ["Mae", "Dai"]);

        Files.Load();

        Assert.Equal(["Parent|Mae", "Parent|Dai"], File.ReadAllLines(Settings.FamilyPath));
    }
}
