using Brigid.Data;
using Brigid.Data.Repositories;
using Xunit;

namespace Brigid.Tests;

// The legacy import copies each per-character file of the old in-game folder that the new folder does not have. A legacy
// file that another program held was not copied, and an empty file, or the first save of the defaults, took its place;
// the import then never copied it, because it copies only a file that is not there.
public sealed class LegacyImportTests : IDisposable
{
    private readonly string Folder = Path.Combine(Path.GetTempPath(), "brigid-import-" + Guid.NewGuid().ToString("N"));
    private readonly string LegacyFolder;
    private readonly LocalPlayerSettingsRepository Settings = new();

    public LegacyImportTests()
    {
        LegacyFolder = Path.Combine(Folder, "legacy");
        Directory.CreateDirectory(LegacyFolder);
        File.WriteAllText(Path.Combine(LegacyFolder, "Macro.cfg"), "Macro1: \"hello\"\n");
    }

    public void Dispose() => Directory.Delete(Folder, true);

    private string CharacterFolder => Path.Combine(Folder, "character");

    [Fact]
    public void AFreeLegacyFileIsImported()
    {
        Settings.OpenWithImportForTests(CharacterFolder, LegacyFolder);

        Assert.Equal("hello", Settings.LoadMacros()[0]);
    }

    [Fact]
    public void ALockedLegacyFileIsNotReplacedAndIsImportedAtTheNextLogin()
    {
        using (new FileStream(Path.Combine(LegacyFolder, "Macro.cfg"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Settings.OpenWithImportForTests(CharacterFolder, LegacyFolder);

            Assert.Equal(string.Empty, Settings.LoadMacros()[0]);
            Assert.Equal(SaveResult.Unreadable, Settings.SaveMacros(["typed"]));
            Assert.False(File.Exists(Path.Combine(CharacterFolder, "Macro.cfg")));
        }

        Settings.OpenWithImportForTests(CharacterFolder, LegacyFolder);

        Assert.Equal("hello", Settings.LoadMacros()[0]);
    }

    //a chant file whose copy failed is missing: it has no chants, and the load says so, so that the book does not read the
    //file again at each skill or spell of the login
    [Fact]
    public void AChantFileWhoseCopyFailedLoadsAsEmpty()
    {
        File.WriteAllText(Path.Combine(LegacyFolder, "SkillBook.cfg"), "SkillbookUsed\nAssail\nSkill:Hya!\n");

        using (new FileStream(Path.Combine(LegacyFolder, "SkillBook.cfg"), FileMode.Open, FileAccess.Read, FileShare.None))
            Settings.OpenWithImportForTests(CharacterFolder, LegacyFolder);

        Assert.True(Settings.TryLoadSkillChants(out var entries));
        Assert.Empty(entries);
        Assert.Equal(SaveResult.Unreadable, Settings.SaveSkillChants([]));
    }

    [Theory]
    [InlineData("Macro.cfg")]
    [InlineData("macro.cfg")]
    public void TheImportOfferFindsALegacyFileInAnyCase(string name)
    {
        var dataPath = Path.Combine(Folder, "data");
        Directory.CreateDirectory(Path.Combine(dataPath, "Kedian"));
        File.WriteAllText(Path.Combine(dataPath, "Kedian", name), "Macro1: \"hello\"\n");

        Assert.True(LocalPlayerSettingsRepository.HasLegacyCharacterData(dataPath));
    }

    [Fact]
    public void AFileThatTheImportDidNotNeedIsMadeEmptyAndSaves()
    {
        Settings.OpenWithImportForTests(CharacterFolder, LegacyFolder);

        Assert.True(File.Exists(Path.Combine(CharacterFolder, "Friendlist.cfg")));
        Assert.Equal(SaveResult.Saved, Settings.SaveFriendList(["Kedian"]));
    }

    //an unpacker can write the legacy folder in another case; the copy takes the name of the character file, so that a
    //file system that matches case (Linux) finds it
    [Fact]
    public void ALegacyFileInAnotherCaseTakesTheNameOfTheCharacterFile()
    {
        File.Move(Path.Combine(LegacyFolder, "Macro.cfg"), Path.Combine(LegacyFolder, "macro.cfg"));

        Settings.OpenWithImportForTests(CharacterFolder, LegacyFolder);

        Assert.Contains("Macro.cfg", Directory.GetFiles(CharacterFolder).Select(Path.GetFileName));
        Assert.Equal("hello", Settings.LoadMacros()[0]);
    }
}
