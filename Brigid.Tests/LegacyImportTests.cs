using Brigid.Data;
using Brigid.Data.Repositories;
using Brigid.Screens;
using Brigid.Systems;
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

            Assert.Null(Settings.LoadMacros());
            Assert.Equal(SaveResult.Unreadable, Settings.SaveMacros(["typed"]));
            Assert.False(File.Exists(Path.Combine(CharacterFolder, "Macro.cfg")));
        }

        Settings.OpenWithImportForTests(CharacterFolder, LegacyFolder);

        Assert.Equal("hello", Settings.LoadMacros()![0]);
    }

    //a Family.cfg whose copy failed is missing, but it is not read as missing: the Familylist.cfg read that a missing
    //Family.cfg asks for does not end the refusal of the import, so an empty family does not take the place of the
    //player's file
    [Fact]
    public void AFamilyFileWhoseCopyFailedStaysBlocked()
    {
        File.WriteAllText(Path.Combine(LegacyFolder, "Family.cfg"), "Parent|Mae\n");

        using (new FileStream(Path.Combine(LegacyFolder, "Family.cfg"), FileMode.Open, FileAccess.Read, FileShare.None))
            Settings.OpenWithImportForTests(CharacterFolder, LegacyFolder);

        Assert.Null(Settings.LoadFamily(out var missing));
        Assert.False(missing);
        Assert.Equal(string.Empty, Settings.LoadFamilyList()!.Mother);
        Assert.Equal(SaveResult.Unreadable, Settings.SaveFamily([]));

        Settings.OpenWithImportForTests(CharacterFolder, LegacyFolder);

        Assert.Equal("Mae", Assert.Single(Settings.LoadFamily(out _)!).Name);
    }

    //a read of Family.cfg that fails after the copy failed does not end the refusal of the import: when the file is then
    //missing again in the same login, the family stays blocked
    [Fact]
    public void AFailedReadKeepsTheRefusalOfTheImport()
    {
        File.WriteAllText(Path.Combine(LegacyFolder, "Family.cfg"), "Parent|Mae\n");

        using (new FileStream(Path.Combine(LegacyFolder, "Family.cfg"), FileMode.Open, FileAccess.Read, FileShare.None))
            Settings.OpenWithImportForTests(CharacterFolder, LegacyFolder);

        var family = Path.Combine(CharacterFolder, "Family.cfg");
        Directory.CreateDirectory(family);
        Assert.Null(Settings.LoadFamily(out _));
        Directory.Delete(family);

        Assert.Null(Settings.LoadFamily(out var missing));
        Assert.False(missing);
        Assert.Equal(SaveResult.Unreadable, Settings.SaveFamily([]));
    }

    //a chant file whose copy failed is missing: it has no chants, and the load says so, so that the book does not read the
    //file again at each skill or spell of the login
    [Fact]
    public void AChantFileWhoseCopyFailedLoadsAsNull()
    {
        File.WriteAllText(Path.Combine(LegacyFolder, "SkillBook.cfg"), "SkillbookUsed\nAssail\nSkill:Hya!\n");

        using (new FileStream(Path.Combine(LegacyFolder, "SkillBook.cfg"), FileMode.Open, FileAccess.Read, FileShare.None))
            Settings.OpenWithImportForTests(CharacterFolder, LegacyFolder);

        //a refused file loads as null, so the client does not cache an empty chant file
        Assert.Null(Settings.LoadSkillChants());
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

    //one folder that could not be read (a denied lost+found) ended the scan, which said that there was nothing, and the
    //lobby saved that as the player's decision, so the offer never came again
    //the denied folder lists first on every file system, so the scan must go on past it
    [Fact]
    public void AFolderThatCannotBeReadDoesNotEndTheScan()
    {
        var dataPath = Path.Combine(Folder, "data");
        Directory.CreateDirectory(Path.Combine(dataPath, "lost+found"));
        Directory.CreateDirectory(Path.Combine(dataPath, "Rowan"));
        File.WriteAllText(Path.Combine(dataPath, "Rowan", "Macro.cfg"), "Macro1: \"hello\"\n");

        Assert.True(LocalPlayerSettingsRepository.HasLegacyCharacterData(dataPath, DeniedFirst, DeniesLostAndFound));
    }

    private static string[] DeniedFirst(string dataPath)
        => [.. Directory.GetDirectories(dataPath).OrderBy(folder => Path.GetFileName(folder) != "lost+found")];

    //Directory.Exists is also false when the check fails: a data folder whose listing fails is not known, and only a
    //folder that is not there has nothing to import
    [Fact]
    public void ADataFolderThatCannotBeListedIsNotKnown()
    {
        Assert.Null(LocalPlayerSettingsRepository.HasLegacyCharacterData(Folder, _ => throw new UnauthorizedAccessException("denied")));
        Assert.False(LocalPlayerSettingsRepository.HasLegacyCharacterData(Path.Combine(Folder, "absent")));
    }

    [Fact]
    public void AScanThatCouldNotReadAFolderIsNotKnown()
    {
        var dataPath = Path.Combine(Folder, "data");
        Directory.CreateDirectory(Path.Combine(dataPath, "lost+found"));
        Directory.CreateDirectory(Path.Combine(dataPath, "music"));

        Assert.Null(LocalPlayerSettingsRepository.HasLegacyCharacterData(dataPath, listFiles: DeniesLostAndFound));
        Assert.False(LocalPlayerSettingsRepository.HasLegacyCharacterData(dataPath));
    }

    private static string[] DeniesLostAndFound(string folder)
        => Path.GetFileName(folder) == "lost+found" ? throw new UnauthorizedAccessException("denied") : Directory.GetFiles(folder);

    [Theory]
    [InlineData(true, LobbyLoginScreen.LegacyImportStep.Ask)]
    [InlineData(false, LobbyLoginScreen.LegacyImportStep.Skip)]
    [InlineData(null, LobbyLoginScreen.LegacyImportStep.Wait)]
    public void AScanThatIsNotKnownSavesNoDecision(bool? hasLegacyData, LobbyLoginScreen.LegacyImportStep step)
        => Assert.Equal(step, LobbyLoginScreen.LegacyImportStepFor(hasLegacyData));

    //BRIG-58: the legacy folders are the retail client's. A character of the same name on another server got the files
    //of the retail character, and sent its portrait and profile text to that server
    [Theory]
    [InlineData(ServerProfileKey.HybrasylKey)]
    [InlineData("2610-play.example.org")]
    public void AProfileThatIsNotRetail_ImportsNothing(string serverKey)
    {
        Settings.OpenWithImportForTests(CharacterFolder, LegacyFolder, serverKey);

        Assert.False(File.Exists(Path.Combine(CharacterFolder, "Macro.cfg")));
        Assert.False(File.Exists(Path.Combine(CharacterFolder, LocalPlayerSettingsRepository.LEGACY_IMPORT_DONE_FILE)));
    }

    [Theory]
    [InlineData(ClientSettings.MigrationUndecided, false, true, true)]
    [InlineData(ClientSettings.MigrationUndecided, false, false, false)]
    [InlineData(ClientSettings.MigrationUndecided, true, true, false)]
    [InlineData(ClientSettings.MigrationImport, false, true, false)]
    [InlineData(ClientSettings.MigrationSkip, false, true, false)]
    public void TheLobbyOffersTheImport_OnlyOnARetailLobby_UntilThePlayerDecides(int decision, bool scanNotKnown, bool retailLobby, bool scans)
        => Assert.Equal(scans, LobbyLoginScreen.ScansForLegacyImport(decision, scanNotKnown, retailLobby));

    //with a full disk, the copy left a cut file, and the next login took it as imported
    [Fact]
    public void ACopyThatStopsPartWayLeavesNoFile()
    {
        var source = Path.Combine(LegacyFolder, "Macro.cfg");
        var target = Path.Combine(Folder, "Macro.cfg");

        Assert.False(LocalPlayerSettingsRepository.Import(source, target, (_, to) =>
        {
            File.WriteAllText(to, "Macro1: \"hel");

            throw new IOException("the disk is full");
        }));

        Assert.False(File.Exists(target));
        Assert.False(File.Exists(ThroughTemp.TempPathOf(target)));

        Assert.True(LocalPlayerSettingsRepository.Import(source, target));
        Assert.Equal(File.ReadAllText(source), File.ReadAllText(target));
    }

    //a read-only legacy file: a move that failed left a read-only temporary file, which no later copy could replace, and
    //an imported read-only file refused each save
    [Fact]
    public void AReadOnlyLegacyFileImportsAsAFileThatSaves()
    {
        var source = Path.Combine(LegacyFolder, "Macro.cfg");
        var target = Path.Combine(Folder, "Macro.cfg");
        File.SetAttributes(source, FileAttributes.ReadOnly);

        try
        {
            File.WriteAllText(ThroughTemp.TempPathOf(target), "left by a move that failed");
            File.SetAttributes(ThroughTemp.TempPathOf(target), FileAttributes.ReadOnly);

            Assert.True(LocalPlayerSettingsRepository.Import(source, target));

            Assert.False(new FileInfo(target).IsReadOnly);
            Assert.Equal(File.ReadAllText(source), File.ReadAllText(target));
        } finally
        {
            File.SetAttributes(source, FileAttributes.Normal);
        }
    }

    //review of #91: a character can have the name of a folder of the game, and its music files went in the character folder
    [Fact]
    public void AFolderWithNoCharacterFileIsNotImported()
    {
        var music = Path.Combine(Folder, "music");
        Directory.CreateDirectory(music);

        foreach (var name in new[] { "1.mus", "music.dat", "music of home.txt" })
            File.WriteAllText(Path.Combine(music, name), "music");

        Assert.False(LocalPlayerSettingsRepository.HasLegacyCharacterData(Folder, _ => [music]));

        Settings.OpenWithImportForTests(CharacterFolder, music);

        Assert.Empty(Directory.GetFiles(CharacterFolder));
    }

    //a character with no settings file, only a portrait or a journal, is still a character
    [Theory]
    [InlineData("Dalta.jpg")]
    [InlineData("dalta")]
    [InlineData("Dalta12090830.txt")]
    public void AFolderWithOnlyAPortraitOrAJournalIsImported(string name)
    {
        var folder = Path.Combine(Folder, "Dalta");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, name), "content");

        //the lobby offers the import, and the import takes the file
        Assert.True(LocalPlayerSettingsRepository.HasLegacyCharacterData(Folder, _ => [folder]));

        Settings.OpenWithImportForTests(CharacterFolder, folder);

        Assert.True(File.Exists(Path.Combine(CharacterFolder, name)));
    }

    //a legacy X.tmp beside X: the copy of X wrote through X.tmp and took the file that the import had copied before it
    [Fact]
    public void ALegacyTemporaryFileIsNotImported()
    {
        File.WriteAllText(Path.Combine(LegacyFolder, "Notes.txt"), "notes");
        File.WriteAllText(Path.Combine(LegacyFolder, "Notes.txt.tmp"), "a cut copy");

        Settings.OpenWithImportForTests(CharacterFolder, LegacyFolder);

        Assert.Equal("notes", File.ReadAllText(Path.Combine(CharacterFolder, "Notes.txt")));
        Assert.False(File.Exists(Path.Combine(CharacterFolder, "Notes.txt.tmp")));
    }

    [Fact]
    public void AFileThatTheImportDidNotNeedIsNotMadeAndSavesAfterItsRead()
    {
        Settings.OpenWithImportForTests(CharacterFolder, LegacyFolder);

        Assert.False(File.Exists(Path.Combine(CharacterFolder, "Friendlist.cfg")));
        Assert.Empty(Settings.LoadFriendList()!);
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
        Assert.Equal("hello", Settings.LoadMacros()![0]);
    }
}
