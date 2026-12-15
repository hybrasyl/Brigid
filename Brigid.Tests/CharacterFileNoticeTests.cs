using Brigid.Data;
using Brigid.Data.Models;
using Brigid.Data.Repositories;
using Xunit;

namespace Brigid.Tests;

// A save that does not go through gives one notice for each file in a run of the client. The notice of a character file
// tells the player to log in again, but a file that failed again after that login gave no notice, and its change was
// lost with no word. The end of a session lets each character file give its notice again.
[Collection("GuardedFileNotices")]
public sealed class CharacterFileNoticeTests : IDisposable
{
    private readonly string Folder = Path.Combine(Path.GetTempPath(), "brigid-charnotice-" + Guid.NewGuid().ToString("N"));
    private readonly LocalPlayerSettingsRepository Settings = new();
    private readonly List<string> Notices = [];

    public CharacterFileNoticeTests()
    {
        Settings.UseFolderForTests(Folder);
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

    //the read fails while another program holds the file, and the save is then refused
    private void RefusedSave(string path)
    {
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Null(Settings.LoadIgnored());

        Assert.Equal(SaveResult.Unreadable, Settings.SaveIgnored([]));
    }

    [Fact]
    public void ACharacterFileGivesItsNoticeAgainInTheNextSession()
    {
        var path = Path.Combine(Folder, "Ignore.cfg");
        File.WriteAllText(path, "Dai||\n");

        RefusedSave(path);
        RefusedSave(path);
        Assert.Equal(["Ignore.cfg"], Notices);

        Settings.CloseCharacter();
        RefusedSave(path);

        Assert.Equal(["Ignore.cfg", "Ignore.cfg"], Notices);
    }
}
