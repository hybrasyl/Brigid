using Brigid.Data;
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
        Assert.False(File.Exists(ThroughTemp.TempPathOf(path)));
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
        Assert.False(File.Exists(ThroughTemp.TempPathOf(path)));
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

        Assert.True(LocalPlayerSettingsRepository.WriteLinesThroughTemp(path, ["new"], "SaveHotbar"));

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
