using Brigid.Data;
using Brigid.Data.Models;
using Brigid.Data.Repositories;
using Xunit;

namespace Brigid.Tests;

// Hotbar.cfg was written in place at each change, also at each wheel notch, so a crash or a write that failed part way
// left an empty or cut file that loaded as valid, and the bindings were lost. The new HUD files are written to a file
// beside the target, which then replaces it (GuardedFile). A save of a file that this open did not read is refused.
public sealed class ServerFileSaveTests : IDisposable
{
    private readonly string Folder = Directory.CreateTempSubdirectory("brigid-serverfiles-").FullName;
    private readonly LocalPlayerSettingsRepository Settings = new();

    public ServerFileSaveTests() => Settings.UseFolderForTests(Folder);

    public void Dispose() => Directory.Delete(Folder, true);

    private static IEnumerable<string> FailsAfterOneLine()
    {
        yield return "version 2";

        throw new IOException("the disk is full");
    }

    [Fact]
    public void TheHotbarAndThePinsSaveThroughATemporaryFile()
    {
        File.WriteAllLines(Settings.HotbarPath, ["version 2", "page 3"]);
        File.WriteAllLines(Settings.PersonalViewPath, ["Dex"]);
        Settings.LoadHotbar();
        Settings.LoadPersonalViewPins();

        Assert.Equal(SaveResult.Failed, Settings.SaveHotbar(FailsAfterOneLine()));
        Assert.Equal(SaveResult.Failed, Settings.SavePersonalViewPins(FailsAfterOneLine()));

        Assert.Equal(["version 2", "page 3"], File.ReadAllLines(Settings.HotbarPath));
        Assert.Equal(["Dex"], File.ReadAllLines(Settings.PersonalViewPath));
        Assert.False(File.Exists(ThroughTemp.TempPathOf(Settings.HotbarPath)));
    }

    //a pin file that could not be read loaded as no pins, and the next toggle wrote over it; an Experience.cfg that could
    //not be read loaded as no starts, and the next level gain wrote over it
    [Fact]
    public void AFileThatCannotBeReadLoadsAsNullAndAnAbsentFileAsNoLines()
    {
        Assert.Empty(Assert.IsType<string[]>(Settings.LoadPersonalViewPins()));
        Assert.Empty(Assert.IsType<string[]>(Settings.LoadHotbar()));
        Assert.Equal(new SavedExperience(null, null), Settings.LoadExperience());

        //a folder in the place of the file: the read fails on every platform
        Directory.CreateDirectory(Settings.PersonalViewPath);
        Directory.CreateDirectory(Settings.HotbarPath);
        Directory.CreateDirectory(Settings.ExperiencePath);

        Assert.Null(Settings.LoadPersonalViewPins());
        Assert.Null(Settings.LoadHotbar());
        Assert.Null(Settings.LoadExperience());
        Assert.Equal(SaveResult.Unreadable, Settings.SaveHotbar(["new"]));
    }

    [Fact]
    public void AFileInAFolderThatIsAbsentLoadsAsNoLines()
    {
        Directory.Delete(Path.GetDirectoryName(Settings.HotbarPath)!, true);

        Assert.Empty(Assert.IsType<string[]>(Settings.LoadHotbar()));
    }

    [Fact]
    public void AWriteReplacesTheFile()
    {
        File.WriteAllLines(Settings.HotbarPath, ["old"]);
        Settings.LoadHotbar();

        Assert.Equal(SaveResult.Saved, Settings.SaveHotbar(["new"]));

        Assert.Equal(["new"], File.ReadAllLines(Settings.HotbarPath));
        Assert.False(File.Exists(ThroughTemp.TempPathOf(Settings.HotbarPath)));
    }

    [Fact]
    public void AWriteThatFailsPartWayKeepsTheOldFile()
    {
        var path = Path.Combine(Folder, "Hotbar.cfg");
        File.WriteAllLines(path, ["version 2", "page 3"]);

        Assert.False(ThroughTemp.WriteLines(path, FailsAfterOneLine(), "SaveHotbar"));

        Assert.Equal(["version 2", "page 3"], File.ReadAllLines(path));
        Assert.False(File.Exists(ThroughTemp.TempPathOf(path)));
    }

    //BRIG-154: only a read that finds no Family.cfg takes the legacy family, which is then saved over it; a Family.cfg that
    //cannot be read is not missing, so its family is not replaced
    [Fact]
    public void OnlyAFamilyFileThatIsNotThereIsMissing()
    {
        Assert.Empty(Settings.LoadFamily(out var missing)!);
        Assert.True(missing);

        File.WriteAllLines(Settings.FamilyPath, ["Parent|Mae"]);
        Assert.Single(Settings.LoadFamily(out missing)!);
        Assert.False(missing);

        File.Delete(Settings.FamilyPath);
        Directory.CreateDirectory(Settings.FamilyPath);
        Assert.Null(Settings.LoadFamily(out missing));
        Assert.False(missing);
    }

    //a friend list or a macro file that could not be read loaded as empty, and the next save wrote over it
    [Fact]
    public void TheFriendListAndTheMacrosThatCannotBeReadLoadAsNull()
    {
        Assert.Empty(Settings.LoadFriendList()!);
        Assert.NotNull(Settings.LoadMacros());

        Directory.CreateDirectory(Settings.FriendListPath);
        Directory.CreateDirectory(Settings.MacroPath);

        Assert.Null(Settings.LoadFriendList());
        Assert.Null(Settings.LoadMacros());
    }

    //a leave of the Macros tab after a read of Macro.cfg that failed wrote ten empty lines over the file
    [Fact]
    public void TheMacrosSaveOnlyAfterAReadOfTheFileSucceeded()
    {
        File.WriteAllLines(Settings.MacroPath, ["wave"]);

        //before the load
        Assert.Equal(SaveResult.Unreadable, Settings.SaveMacros(["bow"]));
        Assert.Equal(["wave"], File.ReadAllLines(Settings.MacroPath));

        Assert.Equal("wave", Settings.LoadMacros()![0]);
        Assert.Equal(SaveResult.Saved, Settings.SaveMacros(["bow"]));
        Assert.Equal("bow", LocalPlayerSettingsRepository.ParseMacros(File.ReadAllLines(Settings.MacroPath))[0]);

        //a read that fails refuses the saves again
        var file = Settings.MacroPath + ".keep";
        File.Move(Settings.MacroPath, file);
        Directory.CreateDirectory(Settings.MacroPath);

        Assert.Null(Settings.LoadMacros());
        Directory.Delete(Settings.MacroPath);
        File.Move(file, Settings.MacroPath);

        Assert.Equal(SaveResult.Unreadable, Settings.SaveMacros(["nod"]));
        Assert.Equal("bow", LocalPlayerSettingsRepository.ParseMacros(File.ReadAllLines(Settings.MacroPath))[0]);

        //the end of a session, and a new character, start with no read
        Assert.NotNull(Settings.LoadMacros());
        Settings.CloseCharacter();
        Assert.Equal(SaveResult.Unreadable, Settings.SaveMacros(["nod"]));

        Assert.NotNull(Settings.LoadMacros());
        Settings.UseFolderForTests(Path.Combine(Folder, "other"));
        Assert.Equal(SaveResult.Unreadable, Settings.SaveMacros(["nod"]));
    }

    //the notes of the friends go to their file, only for a friend with a note, and read back
    [Fact]
    public void TheFriendNotesSaveOnlyTheFriendsWithANote()
    {
        Settings.LoadFriendNotes();
        Assert.Equal(SaveResult.Saved, Settings.SaveFriendNotes([new SocialEntry("Bran", "met in Mileth"), new SocialEntry("Cara")]));

        var notes = Settings.LoadFriendNotes()!;
        Assert.Equal("Bran", Assert.Single(notes).Name);
        Assert.Equal("met in Mileth", notes[0].Note);
    }

    //each process has its own temporary file, so the files of the processes that stopped in a save added up
    [Fact]
    public void AGoodSaveDeletesTheOldTemporaryFilesOfItsFile()
    {
        var path = Path.Combine(Folder, "Hotbar.cfg");
        var old = DateTime.UtcNow.AddMinutes(-5);
        string[] stale = ["Hotbar.cfg.4242.tmp", "Hotbar.cfg.tmp"];
        string[] kept = ["Hotbar.cfg.4243.tmp", "Hotbar.cfg.x.tmp", "Hotbar.cfg.bad", "Other.cfg.4242.tmp"];

        foreach (var name in stale.Concat(kept))
        {
            var file = Path.Combine(Folder, name);
            File.WriteAllText(file, "");
            File.SetLastWriteTimeUtc(file, name == "Hotbar.cfg.4243.tmp" ? DateTime.UtcNow : old);
        }

        Assert.True(ThroughTemp.WriteLines(path, ["new"], "SaveHotbar"));

        Assert.All(stale, name => Assert.False(File.Exists(Path.Combine(Folder, name)), name));
        Assert.All(kept, name => Assert.True(File.Exists(Path.Combine(Folder, name)), name));
    }

    [Theory]
    [InlineData("a.cfg.123.tmp", true)]
    [InlineData("a.cfg.tmp", true)]
    [InlineData("a.cfg..tmp", false)]
    [InlineData("a.cfg.1x.tmp", false)]
    [InlineData("a.cfg.bad", false)]
    [InlineData("a.cfgx.123.tmp", false)]
    public void OnlyTheTemporaryNamesOfASaveAreDeleted(string candidate, bool isTemp)
        => Assert.Equal(isTemp, ThroughTemp.IsTempOf("a.cfg", candidate));
}
