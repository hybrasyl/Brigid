using Brigid.Data;
using Brigid.Data.Models;
using Brigid.Data.Repositories;
using Xunit;

namespace Brigid.Tests;

// A per-character file that another program holds with no read sharing threw from a raw read: world entry stopped, a
// relog crashed, and an empty load was then saved over the good file. Each read is guarded now: it loads as empty, and
// the save of that file is refused until a read of it succeeds (BRIG-177). The client does not support a hand edit while
// it runs, so a save does not check the file's time.
public sealed class CharacterFileSafetyTests : IDisposable
{
    private readonly string Folder = Path.Combine(Path.GetTempPath(), "brigid-charfile-" + Guid.NewGuid().ToString("N"));
    private readonly LocalPlayerSettingsRepository Settings = new();

    public CharacterFileSafetyTests() => Settings.UseFolderForTests(Folder);

    public void Dispose() => Directory.Delete(Folder, true);

    private static readonly Dictionary<CharacterFile, string> FileNames = new()
    {
        [CharacterFile.FamilyList] = "Familylist.cfg",
        [CharacterFile.Family] = "Family.cfg",
        [CharacterFile.FriendList] = "Friendlist.cfg",
        [CharacterFile.FriendNotes] = "FriendNotes.cfg",
        [CharacterFile.Ignore] = "Ignore.cfg",
        [CharacterFile.Macros] = "Macro.cfg",
        [CharacterFile.SkillChants] = "SkillBook.cfg",
        [CharacterFile.SpellChants] = "SpellBook.cfg",
        [CharacterFile.ProfileText] = "profile.txt",
        [CharacterFile.Hotbar] = "Hotbar.cfg",
        [CharacterFile.PersonalView] = "PersonalView.cfg",
        [CharacterFile.Experience] = "Experience.cfg"
    };

    //good contents for each file, in the format that its loader reads
    private static readonly Dictionary<CharacterFile, string> GoodContents = new()
    {
        [CharacterFile.FamilyList] = "Mother\nFather\n",
        [CharacterFile.Family] = "Parent|Mother\n",
        [CharacterFile.FriendList] = "Sabrael\nKedian\n",
        [CharacterFile.FriendNotes] = "Kedian|2026-12-14|met in Mileth\n",
        [CharacterFile.Ignore] = "Dai||\n",
        [CharacterFile.Macros] = "Macro1: \"hello\"\n",
        [CharacterFile.SkillChants] = "SkillbookUsed\nAssail\nSkill:Hya!\n",
        [CharacterFile.SpellChants] = "SpellbookUsed\nArmachd\nSpell0:Armachd\n",
        [CharacterFile.ProfileText] = "A priest of Glioca.",
        [CharacterFile.Hotbar] = "version 2\npage 3\n",
        [CharacterFile.PersonalView] = "Dex\n",
        [CharacterFile.Experience] = "Level: 5 1000\n"
    };

    //the hotbar, the pins and the level starts go in the folder of the server
    private string PathOf(CharacterFile file)
        => file switch
        {
            CharacterFile.Hotbar       => Settings.HotbarPath,
            CharacterFile.PersonalView => Settings.PersonalViewPath,
            CharacterFile.Experience   => Settings.ExperiencePath,
            _                          => Path.Combine(Folder, FileNames[file])
        };

    private string WriteGood(CharacterFile file)
    {
        var path = PathOf(file);
        File.WriteAllText(path, GoodContents[file]);

        return path;
    }

    //loads the file and says whether the load found any of its contents
    private bool LoadFindsContents(CharacterFile file)
        => file switch
        {
            CharacterFile.FamilyList  => Settings.LoadFamilyList()?.Mother == "Mother",
            CharacterFile.Family      => Settings.LoadFamily(out _)?.Count > 0,
            CharacterFile.FriendList  => Settings.LoadFriendList()?.Count > 0,
            CharacterFile.FriendNotes => Settings.LoadFriendNotes()?.Count > 0,
            CharacterFile.Ignore      => Settings.LoadIgnored()?.Count > 0,
            CharacterFile.Macros      => Settings.LoadMacros()?[0] == "hello",
            CharacterFile.SkillChants => Settings.LoadSkillChants()?.Count > 0,
            CharacterFile.SpellChants => Settings.LoadSpellChants()?.Count > 0,
            CharacterFile.ProfileText => Settings.LoadProfileText()?.Length > 0,
            CharacterFile.Hotbar => Settings.LoadHotbar() is { Length: > 0 },
            CharacterFile.PersonalView => Settings.LoadPersonalViewPins() is { Length: > 0 },
            CharacterFile.Experience => Settings.LoadExperience()?.Level is not null,
            _                         => throw new ArgumentOutOfRangeException(nameof(file))
        };

    //saves empty data, as a client that loaded nothing would
    private SaveResult SaveEmpty(CharacterFile file)
        => file switch
        {
            CharacterFile.Family      => Settings.SaveFamily([]),
            CharacterFile.FriendList  => Settings.SaveFriendList([]),
            CharacterFile.FriendNotes => Settings.SaveFriendNotes([]),
            CharacterFile.Ignore      => Settings.SaveIgnored([]),
            CharacterFile.Macros      => Settings.SaveMacros(new string[10]),
            CharacterFile.SkillChants => Settings.SaveSkillChants([]),
            CharacterFile.SpellChants => Settings.SaveSpellChants([]),
            CharacterFile.ProfileText => Settings.SaveProfileText(string.Empty),
            CharacterFile.Hotbar => Settings.SaveHotbar([]),
            CharacterFile.PersonalView => Settings.SavePersonalViewPins([]),
            CharacterFile.Experience => Settings.SaveExperience(new SavedExperience(null, null)),
            _                         => throw new ArgumentOutOfRangeException(nameof(file))
        };

    //every file that the client saves: the legacy Familylist.cfg is only read, into Family.cfg
    public static TheoryData<CharacterFile> AllFiles => new(Enum.GetValues<CharacterFile>().Where(file => file != CharacterFile.FamilyList));

    //the legacy Familylist.cfg takes the place of a missing Family.cfg. While it cannot be read, Family.cfg is not saved,
    //or an empty family would take its place for good; a read of the legacy file ends the refusal
    [Fact]
    public void ALockedLegacyFamilyRefusesTheSaveOfAMissingFamilyFile()
    {
        var legacy = WriteGood(CharacterFile.FamilyList);
        Assert.Empty(Settings.LoadFamily(out var missing)!);
        Assert.True(missing);

        using (new FileStream(legacy, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Null(Settings.LoadFamilyList());

        Assert.Equal(SaveResult.Unreadable, Settings.SaveFamily([]));
        Assert.False(File.Exists(Settings.FamilyPath));

        //a read of the family that finds no file keeps the refusal, and the file is still missing, so the caller reads the
        //legacy file again
        Assert.Empty(Settings.LoadFamily(out var stillMissing)!);
        Assert.True(stillMissing);
        Assert.Equal(SaveResult.Unreadable, Settings.SaveFamily([]));

        Assert.Equal("Mother", Settings.LoadFamilyList()!.Mother);
        Assert.Equal(SaveResult.Saved, Settings.SaveFamily([]));
    }

    [Theory]
    [MemberData(nameof(AllFiles))]
    public void ALockedFileLoadsAsEmptyAndItsSaveIsRefused(CharacterFile file)
    {
        var path = WriteGood(file);

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.False(LoadFindsContents(file));

        Assert.Equal(SaveResult.Unreadable, SaveEmpty(file));
        Assert.Equal(GoodContents[file], File.ReadAllText(path));
    }

    [Theory]
    [MemberData(nameof(AllFiles))]
    public void AReadThatSucceedsLaterAllowsTheSave(CharacterFile file)
    {
        var path = WriteGood(file);

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            LoadFindsContents(file);

        Assert.True(LoadFindsContents(file));
        Assert.Equal(SaveResult.Saved, SaveEmpty(file));
    }

    [Theory]
    [MemberData(nameof(AllFiles))]
    public void ANewSessionReadsAFileThatWasLockedAgain(CharacterFile file)
    {
        var path = WriteGood(file);

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            LoadFindsContents(file);

        Settings.UseFolderForTests(Folder);

        Assert.True(LoadFindsContents(file));
        Assert.Equal(SaveResult.Saved, SaveEmpty(file));
    }

    //the next character has its own files, so a file of the last character that could not be read does not block them
    [Theory]
    [MemberData(nameof(AllFiles))]
    public void ANewCharacterDoesNotTakeTheReadStateOfTheLastOne(CharacterFile file)
    {
        var path = WriteGood(file);

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            LoadFindsContents(file);

        var otherFolder = Folder + "-other";

        try
        {
            Settings.UseFolderForTests(otherFolder);

            Assert.False(LoadFindsContents(file));
            Assert.Equal(SaveResult.Saved, SaveEmpty(file));
        } finally
        {
            Directory.Delete(otherFolder, true);
        }
    }

    //a hand edit made while the client runs is written over at the next save
    [Theory]
    [MemberData(nameof(AllFiles))]
    public void AHandEditAfterTheReadDoesNotBlockTheSave(CharacterFile file)
    {
        var path = WriteGood(file);
        Assert.True(LoadFindsContents(file));

        File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddMinutes(1));

        Assert.Equal(SaveResult.Saved, SaveEmpty(file));
    }

    [Theory]
    [MemberData(nameof(AllFiles))]
    public void AMissingFileLoadsAsEmptyAndSaves(CharacterFile file)
    {
        Assert.False(LoadFindsContents(file));
        Assert.Equal(SaveResult.Saved, SaveEmpty(file));
        Assert.True(File.Exists(PathOf(file)));
    }

    //the world state does not cache a chant file that could not be read, so the next display of the player reads it again
    [Fact]
    public void AChantFileThatCannotBeReadIsAFailedLoad()
    {
        var skills = WriteGood(CharacterFile.SkillChants);
        var spells = WriteGood(CharacterFile.SpellChants);

        using (new FileStream(skills, FileMode.Open, FileAccess.Read, FileShare.None))
        using (new FileStream(spells, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Null(Settings.LoadSkillChants());
            Assert.Null(Settings.LoadSpellChants());
        }

        Assert.Equal("Hya!", Settings.LoadSkillChants()!.Single().Chant);
        Assert.Equal("Armachd", Settings.LoadSpellChants()!.Single().Chants[0]);
    }

    //the caller keeps the portrait that it has when the file cannot be read
    [Fact]
    public void ALockedPortraitIsAFailedRead()
    {
        var path = Path.Combine(Folder, "Angelique.jpg");
        File.WriteAllBytes(path, [1, 2, 3]);

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.False(Settings.TryLoadPortrait("Angelique", out _));

        Assert.True(Settings.TryLoadPortrait("Angelique", out var portrait));
        Assert.Equal([1, 2, 3], portrait);
    }

    //File.Exists is false when the check fails, and the portrait loaded as no portrait, so the caller cleared it. A folder
    //in the place of the file is a path that a check cannot see and a read cannot open
    // A world transfer opened the files again for the new server, and the open forgot every read: the chants, which the
    // screen does not read again at a transfer, then refused each save with no notice.
    [Fact]
    public void AFileWhosePathDoesNotChangeKeepsItsReadAtANewServer()
    {
        WriteGood(CharacterFile.SpellChants);
        WriteGood(CharacterFile.Hotbar);
        Assert.NotNull(Settings.LoadSpellChants());
        Assert.NotNull(Settings.LoadHotbar());

        Settings.UseFolderForTests(Folder, "other.example Other");

        Assert.Equal(SaveResult.Saved, Settings.SaveSpellChants([]));
        Assert.Equal(SaveResult.Unreadable, Settings.SaveHotbar([]));
    }

    [Fact]
    public void APortraitThatACheckCannotSeeIsAFailedRead()
    {
        Directory.CreateDirectory(Path.Combine(Folder, "Angelique.jpg"));

        Assert.False(Settings.TryLoadPortrait("Angelique", out _));
    }

    [Fact]
    public void NoPortraitIsASuccessWithNoBytes()
    {
        Assert.True(Settings.TryLoadPortrait("Angelique", out var portrait));
        Assert.Empty(portrait);
    }
}
