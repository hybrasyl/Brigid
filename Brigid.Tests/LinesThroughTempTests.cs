using Brigid.Data.Models;
using Brigid.Data.Repositories;
using Xunit;

namespace Brigid.Tests;

// Hotbar.cfg was written in place at each change, also at each wheel notch, so a crash or a write that failed part way
// left an empty or cut file that loaded as valid, and the bindings were lost. The new HUD files are written to a file
// beside the target, which then replaces it.
public sealed class LinesThroughTempTests : IDisposable
{
    private readonly string Folder = Directory.CreateTempSubdirectory("brigid-linestemp-").FullName;

    public void Dispose() => Directory.Delete(Folder, true);

    private static IEnumerable<string> FailsAfterOneLine()
    {
        yield return "version 2";

        throw new IOException("the disk is full");
    }

    [Fact]
    public void AWriteThatFailsPartWayKeepsTheOldFile()
    {
        var path = Path.Combine(Folder, "Hotbar.cfg");
        File.WriteAllLines(path, ["version 2", "page 3"]);

        Assert.False(LocalPlayerSettingsRepository.WriteLinesThroughTemp(path, FailsAfterOneLine(), "SaveHotbar"));

        Assert.Equal(["version 2", "page 3"], File.ReadAllLines(path));
        Assert.False(File.Exists(path + LocalPlayerSettingsRepository.TEMP_SUFFIX));
    }

    [Fact]
    public void TheHotbarAndThePinsSaveThroughATemporaryFile()
    {
        var settings = new LocalPlayerSettingsRepository();
        settings.UseFolderForTests(Folder);
        File.WriteAllLines(settings.HotbarPath, ["version 2", "page 3"]);
        File.WriteAllLines(settings.PersonalViewPath, ["Dex"]);

        Assert.False(settings.SaveHotbar(FailsAfterOneLine()));
        Assert.False(settings.SavePersonalViewPins(FailsAfterOneLine()));

        Assert.Equal(["version 2", "page 3"], File.ReadAllLines(settings.HotbarPath));
        Assert.Equal(["Dex"], File.ReadAllLines(settings.PersonalViewPath));
    }

    //a pin file that could not be read loaded as no pins, and the next toggle wrote over it; an Experience.cfg that could
    //not be read loaded as no starts, and the next level gain wrote over it
    [Fact]
    public void AFileThatCannotBeReadLoadsAsNullAndAnAbsentFileAsNoLines()
    {
        var settings = new LocalPlayerSettingsRepository();
        settings.UseFolderForTests(Folder);

        Assert.Empty(Assert.IsType<string[]>(settings.LoadPersonalViewPins()));
        Assert.Empty(Assert.IsType<string[]>(settings.LoadHotbar()));

        //a folder in the place of the file: the read fails on every platform
        Assert.Equal(new SavedExperience(null, null), settings.LoadExperience());

        Directory.CreateDirectory(settings.PersonalViewPath);
        Directory.CreateDirectory(settings.HotbarPath);
        Directory.CreateDirectory(settings.ExperiencePath);

        Assert.Null(settings.LoadPersonalViewPins());
        Assert.Null(settings.LoadHotbar());
        Assert.Null(settings.LoadExperience());
    }

    //BRIG-154: only a read that finds no Family.cfg takes the legacy family, which is then saved over it; a Family.cfg that
    //cannot be read is not missing, so its family is not replaced
    [Fact]
    public void OnlyAFamilyFileThatIsNotThereIsMissing()
    {
        var settings = new LocalPlayerSettingsRepository();
        settings.UseFolderForTests(Folder);

        Assert.Empty(settings.LoadFamily(out var missing)!);
        Assert.True(missing);

        File.WriteAllLines(settings.FamilyPath, ["Parent|Mae"]);
        Assert.Single(settings.LoadFamily(out missing)!);
        Assert.False(missing);

        File.Delete(settings.FamilyPath);
        Directory.CreateDirectory(settings.FamilyPath);
        Assert.Null(settings.LoadFamily(out missing));
        Assert.False(missing);
    }

    //a friend list or a macro file that could not be read loaded as empty, and the next save wrote over it
    [Fact]
    public void TheFriendListAndTheMacrosThatCannotBeReadLoadAsNull()
    {
        var settings = new LocalPlayerSettingsRepository();
        settings.UseFolderForTests(Folder);

        Assert.Empty(settings.LoadFriendList()!);
        Assert.NotNull(settings.LoadMacros());

        Directory.CreateDirectory(settings.FriendListPath);
        Directory.CreateDirectory(settings.MacroPath);

        Assert.Null(settings.LoadFriendList());
        Assert.Null(settings.LoadMacros());
    }

    //the notes of the friends go to their file, only for a friend with a note, and read back
    [Fact]
    public void TheFriendNotesSaveOnlyTheFriendsWithANote()
    {
        var settings = new LocalPlayerSettingsRepository();
        settings.UseFolderForTests(Folder);

        Assert.True(settings.SaveFriendNotes([new SocialEntry("Bran", "met in Mileth"), new SocialEntry("Cara")]));

        var notes = settings.LoadFriendNotes()!;
        Assert.Equal("Bran", Assert.Single(notes).Name);
        Assert.Equal("met in Mileth", notes[0].Note);
    }

    [Fact]
    public void AFileInAFolderThatIsAbsentLoadsAsNoLines()
        => Assert.Empty(Assert.IsType<string[]>(LocalPlayerSettingsRepository.ReadLinesOrNull(Path.Combine(Folder, "gone", "Hotbar.cfg"), "LoadHotbar")));

    [Fact]
    public void AWriteReplacesTheFile()
    {
        var path = Path.Combine(Folder, "Hotbar.cfg");
        File.WriteAllLines(path, ["old"]);

        Assert.True(LocalPlayerSettingsRepository.WriteLinesThroughTemp(path, ["new"], "SaveHotbar"));

        Assert.Equal(["new"], File.ReadAllLines(path));
        Assert.False(File.Exists(path + LocalPlayerSettingsRepository.TEMP_SUFFIX));
    }
}
