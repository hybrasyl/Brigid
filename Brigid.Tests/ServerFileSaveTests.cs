using Brigid.Data;
using Brigid.Data.Models;
using Brigid.Data.Repositories;
using Xunit;

namespace Brigid.Tests;

// Hotbar.cfg was written in place at each change, also at each wheel notch, so a crash or a write that failed part way
// left an empty or cut file that loaded as valid, and the bindings were lost. The new HUD files are written to a file
// beside the target, which then replaces it (GuardedFile).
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

        Assert.Equal(SaveResult.Failed, Settings.SaveHotbar(FailsAfterOneLine()));
        Assert.Equal(SaveResult.Failed, Settings.SavePersonalViewPins(FailsAfterOneLine()));

        Assert.Equal(["version 2", "page 3"], File.ReadAllLines(Settings.HotbarPath));
        Assert.Equal(["Dex"], File.ReadAllLines(Settings.PersonalViewPath));
        Assert.False(File.Exists(Settings.HotbarPath + GuardedFile.TEMP_SUFFIX));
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

        Assert.Equal(SaveResult.Saved, Settings.SaveHotbar(["new"]));

        Assert.Equal(["new"], File.ReadAllLines(Settings.HotbarPath));
        Assert.False(File.Exists(Settings.HotbarPath + GuardedFile.TEMP_SUFFIX));
    }
}
