#region
using Brigid.Collections;
using Brigid.Data.Models;
using Brigid.Data.Repositories;
using Brigid.Definitions;
using Brigid.Networking;
using Brigid.Screens;
using Brigid.Systems;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-187: a cast reads the spell book, not a slot control of a HUD. A use of a spell casts at once, chants on the
///     player or waits for a target, from the spell type and the cast lines of the book.
/// </summary>
public class SpellCastTests
{
    private static SpellBook.SpellSlotData Spell(SpellType type, byte lines, string[]? chants = null)
        => new(1, "beag ioc (Lev:25/50)", type, null, lines, chants);

    [Fact]
    public void ANoTargetSpellWithNoLinesCastsAtOnce()
        => Assert.Equal(SpellUse.CastNow, SpellCast.Of(3, Spell(SpellType.NoTarget, 0))!.Use);

    [Fact]
    public void ANoTargetSpellWithLinesChantsOnThePlayer()
        => Assert.Equal(SpellUse.ChantOnSelf, SpellCast.Of(3, Spell(SpellType.NoTarget, 2))!.Use);

    [Theory]
    [InlineData(SpellType.Targeted, 0)]
    [InlineData(SpellType.Targeted, 3)]
    [InlineData(SpellType.Prompt, 0)]
    [InlineData(SpellType.None, 1)]
    public void EveryOtherSpellWaitsForATarget(SpellType type, byte lines)
        => Assert.Equal(SpellUse.Target, SpellCast.Of(3, Spell(type, lines))!.Use);

    [Fact]
    public void AnEmptySlotIsNoSpell()
        => Assert.Null(SpellCast.Of(3, default));

    [Fact]
    public void ASpellTakesTheFactsOfItsBookSlot()
    {
        var spell = SpellCast.Of(7, Spell(SpellType.Targeted, 2, ["first", "second"]))!;

        Assert.Equal(7, spell.Slot);
        Assert.Equal("beag ioc", spell.AbilityName);
        Assert.Equal(SpellType.Targeted, spell.SpellType);
        Assert.Equal(2, spell.CastLines);
        Assert.Equal("first", spell.ChantAt(0));
        Assert.Equal("second", spell.ChantAt(1));
        Assert.Equal(string.Empty, spell.ChantAt(2));
    }

    [Fact]
    public void ALinePastTheKeptLinesHasNoChant()
    {
        var spell = SpellCast.Of(1, Spell(SpellType.Targeted, 12))!;

        Assert.Equal(string.Empty, spell.ChantAt(11));
        Assert.Equal(string.Empty, spell.ChantAt(-1));
    }

    [Fact]
    public void TheChantLinesAreACopyWithNoNullLine()
    {
        string[] source = ["a", null!, "c"];
        var lines = SpellBook.ChantLinesOf(source);
        source[0] = "changed";

        Assert.Equal(["a", "", "c", "", "", "", "", "", "", ""], lines);
    }

    [Fact]
    public void AChantOfASpellWithNoLinesCastsAndStartsNoChant()
    {
        using var connection = new ConnectionManager();
        var casting = new CastingSystem();
        casting.BeginTargeting(SpellCast.Of(1, Spell(SpellType.Targeted, 0))!);

        Assert.False(casting.SelectTarget(5, 1, 1, connection));
        Assert.False(casting.IsActive);
    }

    [Fact]
    public void ASpellWithLinesChantsEachLineAndThenCasts()
    {
        using var connection = new ConnectionManager();
        var casting = new CastingSystem();
        var spell = SpellCast.Of(1, Spell(SpellType.Targeted, 2, ["one", "two"]))!;
        casting.BeginTargeting(spell);

        Assert.True(casting.SelectTarget(5, 1, 1, connection));
        Assert.Same(spell, casting.ChantingSpell);
        Assert.False(casting.IsTargeting);

        casting.Update(1000, connection);
        Assert.True(casting.IsChanting);

        casting.Update(1000, connection);
        Assert.False(casting.IsChanting);
    }

    [Fact]
    public void ASpellWithMoreLinesThanTheKeptChantsChantsToItsEnd()
    {
        using var connection = new ConnectionManager();
        var casting = new CastingSystem();
        casting.BeginTargeting(SpellCast.Of(1, Spell(SpellType.Targeted, 12))!);
        casting.SelectTarget(5, 1, 1, connection);

        for (var i = 0; i < 11; i++)
            casting.Update(1000, connection);

        Assert.True(casting.IsChanting);

        casting.Update(1000, connection);
        Assert.False(casting.IsChanting);
    }

    [Fact]
    public void ANewTargetTakesOverAChantThatRuns()
    {
        using var connection = new ConnectionManager();
        var casting = new CastingSystem();
        casting.BeginTargeting(SpellCast.Of(1, Spell(SpellType.Targeted, 3))!);
        casting.SelectTarget(5, 1, 1, connection);

        var next = SpellCast.Of(2, Spell(SpellType.Targeted, 2))!;
        casting.BeginTargeting(next);
        Assert.Equal(1, casting.ChantingSpell!.Slot);

        casting.SelectTarget(6, 2, 2, connection);
        Assert.Same(next, casting.ChantingSpell);
    }
}

/// <summary>BRIG-187: the castable popup and the chant file read the books, and an edited chant goes to the book.</summary>
[Collection("WorldState")]
public class BookChantTests : IDisposable
{
    public BookChantTests()
    {
        WorldState.SpellBook.Clear();
        WorldState.SkillBook.Clear();
        WorldState.InvalidateChantCache();
    }

    public void Dispose()
    {
        WorldState.SpellBook.Clear();
        WorldState.SkillBook.Clear();
        WorldState.InvalidateChantCache();
    }

    [Fact]
    public void AChantSaveKeepsTheEntriesOfAbilitiesThatTheBookDoesNotHold()
    {
        List<SkillChantEntry> file = [new() { Name = "Kick", Chant = "Hiya!" }, new() { Name = "Assail", Chant = "old" }];

        var merged = WorldState.WithEntry(file, new SkillChantEntry { Name = "assail", Chant = "new" }, entry => entry.Name);

        Assert.Equal(["Kick", "assail"], merged.Select(entry => entry.Name));
        Assert.Equal(["Hiya!", "new"], merged.Select(entry => entry.Chant));
    }

    //the chant files of this character are read: their entries go into the cache, and an edit is taken
    private static void Read(List<SpellChantEntry>? spells = null, List<SkillChantEntry>? skills = null)
        => Assert.Equal((true, true), WorldState.LoadChants(() => spells ?? [], () => skills ?? []));

    [Fact]
    public void AnEditOfOneKindKeepsTheCachedChantsOfTheOtherKind()
    {
        WorldState.SkillBook.SetSlot(2, 9, "Assail", "Hah!");
        WorldState.SpellBook.SetSlot(4, 12, "ard ioc", SpellType.Targeted, null, 1);
        Read(skills: [new SkillChantEntry { Name = "Kick", Chant = "Hiya!" }]);

        WorldScreen.EditChants("ard ioc", ["new"], true, false);

        Assert.Equal(["Kick"], WorldState.SkillChantFile!.Select(entry => entry.Name));
    }

    [Fact]
    public void TheCastablePopupOfASpellShowsItsBookSlot()
    {
        WorldState.SpellBook.SetSlot(4, 12, "ard ioc (Lev:3/100)", SpellType.Targeted, null, 3, ["a", "b", "c"]);

        var view = WorldScreen.CastableOf(true, 4)!.Value;

        Assert.Equal("ard ioc", view.Name);
        Assert.Equal("3/100", view.Level);
        Assert.Equal(12, view.Sprite);
        Assert.Equal(3, view.Lines);
        Assert.Equal(["a", "b", "c", "", "", "", "", "", "", ""], view.Chants);
    }

    [Fact]
    public void TheCastablePopupOfASkillHasOneLineWithItsChant()
    {
        WorldState.SkillBook.SetSlot(2, 9, "Assail", "Hah!");
        WorldState.SkillBook.SetSlot(3, 9, "Kick");

        var withChant = WorldScreen.CastableOf(false, 2)!.Value;
        var noChant = WorldScreen.CastableOf(false, 3)!.Value;

        Assert.Equal(1, withChant.Lines);
        Assert.Equal(["Hah!"], withChant.Chants);
        Assert.Equal(string.Empty, withChant.Level);
        Assert.Equal([""], noChant.Chants);
    }

    [Fact]
    public void AnEmptySlotHasNoCastablePopup()
    {
        Assert.Null(WorldScreen.CastableOf(true, 1));
        Assert.Null(WorldScreen.CastableOf(false, 1));
    }

    [Fact]
    public void AnEditedSpellChantChangesOnlyTheChantsOfTheBookSlot()
    {
        WorldState.SpellBook.SetSlot(4, 12, "ard ioc (Lev:3/100)", SpellType.Targeted, "prompt", 3);
        byte? changed = null;
        SlotChangedHandler onChange = slot => changed = slot;
        WorldState.SpellBook.SlotChanged += onChange;

        try
        {
            WorldState.SpellBook.SetChants(4, ["x", "y"]);
        } finally
        {
            WorldState.SpellBook.SlotChanged -= onChange;
        }

        var data = WorldState.SpellBook.GetSlot(4);
        Assert.Equal((byte?)4, changed);
        Assert.Equal(["x", "y", "", "", "", "", "", "", "", ""], data.Chants!);
        Assert.Equal("ard ioc", data.AbilityName);
        Assert.Equal(SpellType.Targeted, data.SpellType);
        Assert.Equal("prompt", data.Prompt);
        Assert.Equal(3, data.CastLines);
    }

    [Fact]
    public void AnEditOfTheCastLinesKeepsTheChantsOfTheLinesAfterThem()
    {
        WorldState.SpellBook.SetSlot(4, 12, "ard ioc", SpellType.Targeted, null, 2);
        Read(spells: [new SpellChantEntry { Name = "ard ioc", Chants = SpellBook.ChantLinesOf(["a", "b", "c"]) }]);

        WorldScreen.EditChants("ard ioc", ["x", "y"], true, false);

        Assert.Equal(["x", "y", "c", "", "", "", "", "", "", ""], WorldState.SpellBook.GetSlot(4).Chants!);
    }

    [Fact]
    public void AnEditedSkillChantStaysInTheBook()
    {
        WorldState.SkillBook.SetSlot(2, 9, "Assail", "old");
        Read();

        WorldScreen.EditChants("Assail", ["new"], false, false);

        Assert.Equal("new", WorldState.SkillBook.GetSlot(2).Chant);
    }

    [Fact]
    public void AnEditWithNoCharacterFolderChangesTheBookAndSavesNothing()
    {
        WorldState.SpellBook.SetSlot(4, 12, "ard ioc", SpellType.Targeted, null, 1, ["old"]);
        WorldState.SkillBook.SetSlot(2, 9, "Assail");
        Read();

        Assert.False(WorldScreen.EditChants("ard ioc", ["new"], true, false));
        Assert.False(WorldScreen.EditChants("Assail", [], false, false));

        Assert.Equal("new", WorldState.SpellBook.GetSlot(4).Chants![0]);
        Assert.Equal(string.Empty, WorldState.SkillBook.GetSlot(2).Chant);
    }

    [Theory]
    [InlineData("ard ioc (Lev:5/100)")]
    [InlineData("ard ioc")]
    [InlineData("ARD IOC (Lev:1/100)")]
    public void TheChantFileFindsASpellByTheNameThatTheServerSends(string serverName)
    {
        List<SpellChantEntry> entries = [new() { Name = "beag ioc" }, new() { Name = "ard ioc", Chants = ["heal", "", "", "", "", "", "", "", "", ""] }];

        Assert.Equal("heal", WorldState.SpellChantsOf(entries, serverName)![0]);
    }

    [Theory]
    [InlineData("Assail (Lev:5/100)")]
    [InlineData("Assail")]
    public void TheChantFileFindsASkillByTheNameThatTheServerSends(string serverName)
    {
        List<SkillChantEntry> entries = [new() { Name = "Kick", Chant = "no" }, new() { Name = "Assail", Chant = "Hah!" }];

        Assert.Equal("Hah!", WorldState.SkillChantOf(entries, serverName));
    }

    [Fact]
    public void AnAbilityThatTheChantFileDoesNotHaveHasNoChant()
    {
        Assert.Null(WorldState.SpellChantsOf([new SpellChantEntry { Name = "ard ioc" }], "mor ioc (Lev:1/100)"));
        Assert.Null(WorldState.SkillChantOf([new SkillChantEntry { Name = "Assail" }], null));
    }

    [Fact]
    public void TheBookKeepsTenChantLinesForEverySpell()
    {
        WorldState.SpellBook.SetSlot(1, 1, "pramh", SpellType.Targeted, null, 1);
        WorldState.SpellBook.SetSlot(2, 1, "dall", SpellType.Targeted, null, 1, ["a", null!]);

        Assert.Equal(Enumerable.Repeat("", SpellChantEntry.MAX_LINES), WorldState.SpellBook.GetSlot(1).Chants!);
        Assert.Equal(["a", "", "", "", "", "", "", "", "", ""], WorldState.SpellBook.GetSlot(2).Chants!);
    }

    [Fact]
    public void AnEditedChantOfAnEmptySlotChangesNothing()
    {
        var fired = false;
        SlotChangedHandler onChange = _ => fired = true;
        WorldState.SpellBook.SlotChanged += onChange;
        WorldState.SkillBook.SlotChanged += onChange;

        try
        {
            WorldState.SpellBook.SetChants(4, ["x"]);
            WorldState.SkillBook.SetChant(4, "x");
        } finally
        {
            WorldState.SpellBook.SlotChanged -= onChange;
            WorldState.SkillBook.SlotChanged -= onChange;
        }

        Assert.False(fired);
        Assert.False(WorldState.SpellBook.GetSlot(4).IsOccupied);
        Assert.False(WorldState.SkillBook.GetSlot(4).IsOccupied);
    }

    [Fact]
    public void AnEditOfTheFirstLinesKeepsTheLinesAfterThem()
    {
        WorldState.SpellBook.SetSlot(5, 1, "pramh", SpellType.Targeted, null, 3, ["old", "two", "three"]);

        WorldState.SpellBook.SetChants(5, ["new", "line two"]);

        Assert.Equal(["new", "line two", "three"], WorldState.SpellBook.GetSlot(5).Chants!.Take(3));
    }

    //an edit before the chant file was read wrote the other chants as blank, or the last character's chants
    [Fact]
    public void AChantEditBeforeTheReadChangesNothing()
    {
        WorldState.SpellBook.SetSlot(4, 12, "ard ioc", SpellType.Targeted, null, 1, ["old"]);
        WorldState.SkillBook.SetSlot(2, 9, "Assail", "old");

        Assert.Null(WorldScreen.EditChants("ard ioc", ["new"], true, false));
        Assert.Null(WorldScreen.EditChants("Assail", ["new"], false, false));

        Assert.Equal("old", WorldState.SpellBook.GetSlot(4).Chants![0]);
        Assert.Equal("old", WorldState.SkillBook.GetSlot(2).Chant);
        Assert.Null(WorldState.SpellChantFile);
        Assert.Null(WorldState.SkillChantFile);
    }

    //one failed read stopped both files for the session: each file is read on its own, and a failed one is read again
    [Fact]
    public void AFailedReadOfOneChantFileLoadsTheOtherAndIsReadAgain()
    {
        WorldState.SpellBook.SetSlot(4, 12, "ard ioc", SpellType.Targeted, null, 1);
        WorldState.SkillBook.SetSlot(2, 9, "Assail");

        Assert.Equal((false, true), WorldState.LoadChants(() => null, () => [new SkillChantEntry { Name = "Assail", Chant = "Hah!" }]));
        Assert.Equal("Hah!", WorldState.SkillBook.GetSlot(2).Chant);
        Assert.Null(WorldScreen.EditChants("ard ioc", ["new"], true, false));

        var skillsReadAgain = false;

        Assert.Equal(
            (true, false),
            WorldState.LoadChants(
                () => [new SpellChantEntry { Name = "ard ioc", Chants = SpellBook.ChantLinesOf(["heal"]) }],
                () =>
                {
                    skillsReadAgain = true;

                    return [];
                }));

        Assert.False(skillsReadAgain);
        Assert.Equal("heal", WorldState.SpellBook.GetSlot(4).Chants![0]);
        Assert.Equal("Hah!", WorldState.SkillBook.GetSlot(2).Chant);
    }

    //the last character's chants showed for the next character until its folder opened
    [Fact]
    public void AnAbilityHasNoChantBeforeTheReadOfItsCharacter()
    {
        Read([new SpellChantEntry { Name = "ard ioc", Chants = SpellBook.ChantLinesOf(["heal"]) }], [new SkillChantEntry { Name = "Assail", Chant = "Hah!" }]);
        Assert.Equal("Hah!", WorldState.LookupSkillChant("Assail (Lev:1/100)"));

        WorldState.InvalidateChantCache();

        Assert.Null(WorldState.LookupSkillChant("Assail (Lev:1/100)"));
        Assert.Null(WorldState.LookupSpellChants("ard ioc"));
    }

    //an edit is kept in the cache: a slot that the server fills again gets it
    [Fact]
    public void AnEditIsKeptForASlotThatTheServerFillsAgain()
    {
        WorldState.SpellBook.SetSlot(4, 12, "ard ioc", SpellType.Targeted, null, 1);
        WorldState.SkillBook.SetSlot(2, 9, "Assail");
        Read();

        WorldScreen.EditChants("ard ioc", ["new"], true, false);
        WorldScreen.EditChants("Assail", ["Hah!"], false, false);

        Assert.Equal("new", WorldState.LookupSpellChants("ard ioc (Lev:2/100)")![0]);
        Assert.Equal("Hah!", WorldState.LookupSkillChant("Assail (Lev:2/100)"));
    }

    //the editor gave a slot: an edit went to another ability that took the slot, and was lost when the ability went
    [Fact]
    public void AnEditGoesToItsAbilityByName()
    {
        WorldState.SpellBook.SetSlot(4, 12, "dall", SpellType.Targeted, null, 1);
        Read(spells: [new SpellChantEntry { Name = "dall", Chants = SpellBook.ChantLinesOf(["dark"]) }]);

        WorldScreen.EditChants("ard ioc", ["heal"], true, false);

        Assert.Equal("dark", WorldState.SpellBook.GetSlot(4).Chants![0]);
        Assert.Equal("heal", WorldState.LookupSpellChants("ard ioc")![0]);
    }
}

/// <summary>BRIG-187: the packets of a use of a skill or a spell, read back.</summary>
[Collection("WorldState")]
public class AbilityUseTests
{
    private sealed class Recorder : IAbilityConnection
    {
        public readonly List<string> Sent = [];

        public void SendBeginChant(byte castLineCount) => Sent.Add($"begin {castLineCount}");
        public void SendChant(string message) => Sent.Add($"chant {message}");
        public void UseSkill(byte slot) => Sent.Add($"skill {slot}");
        public void UseSpell(byte slot, byte[]? argsData = null) => Sent.Add($"spell {slot}");
        public void UseSpellOnTarget(byte slot, uint targetId, int targetX, int targetY) => Sent.Add($"cast {slot} at {targetId}");
    }

    private static SpellBook.SpellSlotData Spell(byte lines, params string[] chants)
        => new(1, "ard ioc", SpellType.Targeted, null, lines, chants);

    [Fact]
    public void AChantSendsEachLineInOrderAndThenTheCast()
    {
        var connection = new Recorder();
        var casting = new CastingSystem();
        casting.BeginTargeting(SpellCast.Of(3, Spell(3, "one", "two", "three"))!);
        casting.SelectTarget(9, 1, 1, connection);

        for (var i = 0; i < 3; i++)
            casting.Update(1000, connection);

        Assert.Equal(["begin 3", "chant one", "chant two", "chant three", "chant ard ioc", "cast 3 at 9"], connection.Sent);
    }

    //a staff on or off changes the lines of a spell; the cast read the lines of the key press
    [Theory]
    [InlineData(4, 1, 1)]
    [InlineData(1, 4, 4)]
    public void ACastFollowsAChangeOfItsLines(byte atPress, byte atTarget, int ticks)
    {
        var connection = new Recorder();
        var lines = atPress;
        var casting = new CastingSystem(_ => lines);
        casting.BeginTargeting(SpellCast.Of(3, Spell(atPress))!);
        lines = atTarget;

        casting.SelectTarget(9, 1, 1, connection);

        for (var i = 1; i < ticks; i++)
            casting.Update(1000, connection);

        Assert.True(casting.IsChanting);

        casting.Update(1000, connection);

        Assert.False(casting.IsChanting);
        Assert.Equal($"begin {atTarget}", connection.Sent[0]);
        Assert.Equal("cast 3 at 9", connection.Sent[^1]);
    }

    //a chant whose slot took another spell (a swap, an item spell put off) cast the other spell at its end
    [Fact]
    public void AChantWhoseSlotNowHoldsAnotherSpellStopsWithNoCast()
    {
        var connection = new Recorder();
        byte? lines = 2;
        var casting = new CastingSystem(_ => lines);
        casting.BeginTargeting(SpellCast.Of(3, Spell(2, "one", "two"))!);
        casting.SelectTarget(9, 1, 1, connection);

        lines = null;
        casting.Update(1000, connection);
        casting.Update(1000, connection);

        Assert.False(casting.IsChanting);
        Assert.Equal(["begin 2", "chant one"], connection.Sent);
    }

    //the slot took another spell between the key press and the target
    [Fact]
    public void ASpellWhoseSlotNowHoldsAnotherSpellIsNotCastAtTheTarget()
    {
        var connection = new Recorder();
        var casting = new CastingSystem(_ => null);
        casting.BeginTargeting(SpellCast.Of(3, Spell(0))!);

        Assert.False(casting.SelectTarget(9, 1, 1, connection));
        Assert.Empty(connection.Sent);
        Assert.False(casting.IsActive);
    }

    [Fact]
    public void ACastReadsTheLinesOfTheBookSlotWhileItHoldsTheSpell()
    {
        WorldState.SpellBook.Clear();
        WorldState.SpellBook.SetSlot(3, 1, "ard ioc (Lev:5/100)", SpellType.Targeted, null, 2);

        try
        {
            Assert.Equal((byte?)2, WorldState.SpellBook.CastLinesOf(3, "ard ioc"));
            Assert.Null(WorldState.SpellBook.CastLinesOf(3, "dall"));
            Assert.Null(WorldState.SpellBook.CastLinesOf(4, "ard ioc"));
        } finally
        {
            WorldState.SpellBook.Clear();
        }
    }

    [Fact]
    public void ASkillSaysItsChantAndIsUsedOffItsCooldownOnly()
    {
        var book = new SkillBook();
        book.SetSlot(2, 9, "Assail", "Hah!");
        var connection = new Recorder();

        AbilityUse.UseSkill(2, book, connection);
        Assert.Equal(["chant Hah!", "skill 2"], connection.Sent);

        connection.Sent.Clear();
        book.SetCooldown(2, 5);
        AbilityUse.UseSkill(2, book, connection);

        Assert.Empty(connection.Sent);
    }

    [Fact]
    public void ASpellIsUsedOffItsCooldownOnly()
    {
        var book = new SpellBook();
        book.SetSlot(3, 1, "mor ioc", SpellType.NoTarget, null, 0);
        var connection = new Recorder();

        AbilityUse.UseSpell(3, book, new CastingSystem(), connection, 1, 0, 0);
        Assert.Equal(["spell 3"], connection.Sent);

        connection.Sent.Clear();
        book.SetCooldown(3, 5);
        AbilityUse.UseSpell(3, book, new CastingSystem(), connection, 1, 0, 0);

        Assert.Empty(connection.Sent);
    }

    [Fact]
    public void ASpellWithLinesOnThePlayerChantsOnThePlayer()
    {
        var book = new SpellBook();
        book.SetSlot(3, 1, "mor ioc", SpellType.NoTarget, null, 1, ["heal"]);
        var connection = new Recorder();
        var casting = new CastingSystem();

        AbilityUse.UseSpell(3, book, casting, connection, 7, 2, 2);
        casting.Update(1000, connection);

        Assert.Equal(["begin 1", "chant heal", "chant mor ioc", "cast 3 at 7"], connection.Sent);
    }
}

/// <summary>BRIG-187: the chant files on disk.</summary>
public class ChantFileTests
{
    [Fact]
    public void TheChantFilesAreSavedAndReadBack()
    {
        var folder = Directory.CreateTempSubdirectory("brigid-chants-").FullName;

        try
        {
            var settings = new LocalPlayerSettingsRepository();
            settings.UseFolderForTests(folder, "qa.hybrasyl.com QA");
            Assert.Empty(settings.LoadSkillChants()!);
            Assert.Empty(settings.LoadSpellChants()!);

            Assert.True(settings.SaveSkillChants([new SkillChantEntry { Name = "Assail", Chant = "Hah!" }]));
            Assert.True(settings.SaveSpellChants([new SpellChantEntry { Name = "ard ioc", Chants = SpellBook.ChantLinesOf(["heal", "now"]) }]));

            var skill = Assert.Single(settings.LoadSkillChants()!);
            Assert.Equal(("Assail", "Hah!"), (skill.Name, skill.Chant));
            var spell = Assert.Single(settings.LoadSpellChants()!);
            Assert.Equal("ard ioc", spell.Name);
            Assert.Equal(["heal", "now"], spell.Chants.Take(2));
        } finally
        {
            Directory.Delete(folder, true);
        }
    }

    //a chant file that could not be read gave no entries, and the next save wrote the other chants as blank
    [Fact]
    public void AChantFileThatCannotBeReadIsNull()
    {
        var folder = Directory.CreateTempSubdirectory("brigid-chants-").FullName;

        try
        {
            var settings = new LocalPlayerSettingsRepository();
            settings.UseFolderForTests(folder, "qa.hybrasyl.com QA");
            //a folder in the place of the file: the read fails on every platform, and so does the save
            Directory.CreateDirectory(settings.SkillBookPath);

            Assert.Null(settings.LoadSkillChants());
            Assert.False(settings.SaveSkillChants([]));
        } finally
        {
            Directory.Delete(folder, true);
        }
    }
}
