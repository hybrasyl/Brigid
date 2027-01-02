#region
using Brigid.Collections;
using Brigid.Controls.Components;
using Brigid.Controls.World.Popups;
using Brigid.Data;
using Brigid.Data.Models;
using Brigid.Data.Repositories;
using Brigid.Definitions;
using Brigid.Networking;
using Brigid.Rendering;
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

    //puts a spell in a book slot, as the server does
    internal static void Put(SpellBook book, byte slot, SpellBook.SpellSlotData data)
        => book.SetSlot(slot, data.Sprite, data.Name, data.SpellType, data.Prompt, data.CastLines, data.Chants);

    //a spell book that holds each spell in its slot: a cast reads its lines from the book
    internal static SpellBook BookWith(params (byte Slot, SpellBook.SpellSlotData Data)[] spells)
    {
        var book = new SpellBook();

        foreach (var (slot, data) in spells)
            Put(book, slot, data);

        return book;
    }

    [Fact]
    public void ANoTargetSpellWithNoLinesCastsAtOnce()
        => Assert.Equal(SpellUse.CastNow, SpellCast.Of(3, Spell(SpellType.NoTarget, 0))!.Use);

    [Fact]
    public void ANoTargetSpellWithLinesChantsOnThePlayer()
        => Assert.Equal(SpellUse.ChantOnSelf, SpellCast.Of(3, Spell(SpellType.NoTarget, 2))!.Use);

    [Theory]
    [InlineData(SpellType.Targeted, 0)]
    [InlineData(SpellType.Targeted, 3)]
    [InlineData(SpellType.None, 1)]
    public void EveryOtherSpellWaitsForATarget(SpellType type, byte lines)
        => Assert.Equal(SpellUse.Target, SpellCast.Of(3, Spell(type, lines))!.Use);

    [Theory]
    [InlineData(SpellType.Prompt, 0)]
    [InlineData(SpellType.Prompt, 3)]
    [InlineData(SpellType.Prompt1Num, 0)]
    [InlineData(SpellType.Prompt4Nums, 1)]
    public void APromptSpellAsksThePlayer(SpellType type, byte lines)
        => Assert.Equal(SpellUse.Prompt, SpellCast.Of(3, Spell(type, lines))!.Use);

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

    //the cooldown is the one of the slot: another spell can have taken it
    [Fact]
    public void ASpellThatLeftASlotOnCooldownIsGone()
    {
        var book = BookWith((3, Spell(SpellType.Prompt, 0)));
        var casting = new CastingSystem(book);
        var spell = SpellCast.Of(3, book.GetSlot(3))!;
        Assert.Equal(CastBlock.None, casting.BlockOf(spell));

        book.SetCooldown(3, 5);
        Assert.Equal(CastBlock.Cooldown, casting.BlockOf(spell));

        Put(book, 3, Spell(SpellType.Prompt, 0) with { Name = "sgrios (Lev:1/50)" });
        book.SetCooldown(3, 5);
        Assert.Equal(CastBlock.Gone, casting.BlockOf(spell));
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
        var data = Spell(SpellType.Targeted, 0);
        var casting = new CastingSystem(BookWith((1, data)));
        casting.BeginTargeting(SpellCast.Of(1, data)!);

        Assert.False(casting.SelectTarget(5, 1, 1, connection));
        Assert.False(casting.IsActive);
    }

    [Fact]
    public void ASpellWithLinesChantsEachLineAndThenCasts()
    {
        using var connection = new ConnectionManager();
        var data = Spell(SpellType.Targeted, 2, ["one", "two"]);
        var casting = new CastingSystem(BookWith((1, data)));
        var spell = SpellCast.Of(1, data)!;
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
        var data = Spell(SpellType.Targeted, 12);
        var casting = new CastingSystem(BookWith((1, data)));
        casting.BeginTargeting(SpellCast.Of(1, data)!);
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
        var first = Spell(SpellType.Targeted, 3);
        var second = Spell(SpellType.Targeted, 2);
        var casting = new CastingSystem(BookWith((1, first), (2, second)));
        casting.BeginTargeting(SpellCast.Of(1, first)!);
        casting.SelectTarget(5, 1, 1, connection);

        var next = SpellCast.Of(2, second)!;
        casting.BeginTargeting(next);
        Assert.Equal(1, casting.ChantingSpell!.Slot);

        casting.SelectTarget(6, 2, 2, connection);
        Assert.Same(next, casting.ChantingSpell);
    }
}

/// <summary>BRIG-245: a spell that left its slot casts nothing, so it does not stop the chant of another spell.</summary>
public class GoneSpellCastTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASpellThatLeftItsSlot_KeepsTheChantThatRuns(bool prompt)
    {
        using var connection = new ConnectionManager();
        var book = new SpellBook();
        book.SetSlot(1, 1, "ard ioc", SpellType.Targeted, null, 3);
        book.SetSlot(2, 1, "sgrios", prompt ? SpellType.Prompt : SpellType.Targeted, null, 2);
        var casting = new CastingSystem(book);
        var gone = SpellCast.Of(2, book.GetSlot(2))!;
        casting.BeginTargeting(SpellCast.Of(1, book.GetSlot(1))!);
        casting.SelectTarget(5, 1, 1, connection);
        book.ClearSlot(2);

        if (prompt)
            casting.CastWithArgs(gone, [1], connection);
        else
        {
            casting.BeginTargeting(gone);
            casting.SelectTarget(5, 1, 1, connection);
        }

        Assert.Equal("ard ioc", casting.ChantingSpell?.AbilityName);
    }
}

/// <summary>BRIG-187: the castable popup and the chant file read the books, and an edited chant goes to the book.</summary>
[Collection("WorldState")]
public class BookChantTests : IDisposable
{
    private readonly string Folder = Directory.CreateTempSubdirectory("brigid-chants-").FullName;

    //the chant files of the edits, in the temp folder
    private readonly LocalPlayerSettingsRepository Settings = new();

    public BookChantTests()
    {
        Settings.UseFolderForTests(Folder, "qa.hybrasyl.com QA");
        WorldState.SpellBook.Clear();
        WorldState.SkillBook.Clear();
        WorldState.InvalidateChantCache();
    }

    public void Dispose()
    {
        WorldState.SpellBook.Clear();
        WorldState.SkillBook.Clear();
        WorldState.InvalidateChantCache();
        Directory.Delete(Folder, true);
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
    //the repository saves a file only after this open read it, so the chant files are read through it first
    private void Read(List<SpellChantEntry>? spells = null, List<SkillChantEntry>? skills = null)
    {
        Settings.LoadSpellChants();
        Settings.LoadSkillChants();
        Assert.Equal((true, true), WorldState.LoadChants(() => spells ?? [], () => skills ?? []));
    }

    [Fact]
    public void AnEditOfOneKindKeepsTheCachedChantsOfTheOtherKind()
    {
        WorldState.SkillBook.SetSlot(2, 9, "Assail", "Hah!");
        WorldState.SpellBook.SetSlot(4, 12, "ard ioc", SpellType.Targeted, null, 1);
        Read(skills: [new SkillChantEntry { Name = "Kick", Chant = "Hiya!" }]);

        WorldScreen.EditChants("ard ioc", ["new"], true, Settings);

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

        WorldScreen.EditChants("ard ioc", ["x", "y"], true, Settings);

        Assert.Equal(["x", "y", "c", "", "", "", "", "", "", ""], WorldState.SpellBook.GetSlot(4).Chants!);
    }

    [Fact]
    public void AnEditedSkillChantStaysInTheBook()
    {
        WorldState.SkillBook.SetSlot(2, 9, "Assail", "old");
        Read();

        WorldScreen.EditChants("Assail", ["new"], false, Settings);

        Assert.Equal("new", WorldState.SkillBook.GetSlot(2).Chant);
    }

    //the tests covered the writer of a chant file, not the edit that calls it
    [Fact]
    public void AnEditIsSavedToTheChantFileOfItsKind()
    {
        WorldState.SpellBook.SetSlot(4, 12, "ard ioc", SpellType.Targeted, null, 1);
        WorldState.SkillBook.SetSlot(2, 9, "Assail");
        Read(skills: [new SkillChantEntry { Name = "Kick", Chant = "Hiya!" }]);

        Assert.Equal(SaveResult.Saved, WorldScreen.EditChants("ard ioc", ["heal"], true, Settings));
        Assert.Equal(SaveResult.Saved, WorldScreen.EditChants("Assail", ["Hah!"], false, Settings));

        var spell = Assert.Single(Settings.LoadSpellChants()!);
        Assert.Equal(("ard ioc", "heal"), (spell.Name, spell.Chants[0]));
        Assert.Equal([("Kick", "Hiya!"), ("Assail", "Hah!")], Settings.LoadSkillChants()!.Select(entry => (entry.Name, entry.Chant)));
    }

    [Fact]
    public void AnEditWhoseSaveFailsKeepsItInTheCache()
    {
        WorldState.SpellBook.SetSlot(4, 12, "ard ioc", SpellType.Targeted, null, 1);
        Read();

        //a folder in the place of the file after the read: the save fails on every platform
        Directory.CreateDirectory(Settings.SpellBookPath);

        Assert.Equal(SaveResult.Failed, WorldScreen.EditChants("ard ioc", ["heal"], true, Settings));
        Assert.Equal("heal", WorldState.LookupSpellChants("ard ioc")![0]);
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

        Assert.Null(WorldScreen.EditChants("ard ioc", ["new"], true, Settings));
        Assert.Null(WorldScreen.EditChants("Assail", ["new"], false, Settings));

        Assert.Equal("old", WorldState.SpellBook.GetSlot(4).Chants![0]);
        Assert.Equal("old", WorldState.SkillBook.GetSlot(2).Chant);
        Assert.Null(WorldState.SpellChantFile);
        Assert.Null(WorldState.SkillChantFile);
        Assert.False(File.Exists(Settings.SpellBookPath));
        Assert.False(File.Exists(Settings.SkillBookPath));
    }

    //one failed read stopped both files for the session: each file is read on its own, and a failed one is read again
    [Fact]
    public void AFailedReadOfOneChantFileLoadsTheOtherAndIsReadAgain()
    {
        WorldState.SpellBook.SetSlot(4, 12, "ard ioc", SpellType.Targeted, null, 1);
        WorldState.SkillBook.SetSlot(2, 9, "Assail");

        Assert.Equal((false, true), WorldState.LoadChants(() => null, () => [new SkillChantEntry { Name = "Assail", Chant = "Hah!" }]));
        Assert.Equal("Hah!", WorldState.SkillBook.GetSlot(2).Chant);
        Assert.Null(WorldScreen.EditChants("ard ioc", ["new"], true, Settings));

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

        WorldScreen.EditChants("ard ioc", ["new"], true, Settings);
        WorldScreen.EditChants("Assail", ["Hah!"], false, Settings);

        Assert.Equal("new", WorldState.LookupSpellChants("ard ioc (Lev:2/100)")![0]);
        Assert.Equal("Hah!", WorldState.LookupSkillChant("Assail (Lev:2/100)"));
    }

    //the editor gave a slot: an edit went to another ability that took the slot, and was lost when the ability went
    [Fact]
    public void AnEditGoesToItsAbilityByName()
    {
        WorldState.SpellBook.SetSlot(4, 12, "dall", SpellType.Targeted, null, 1);
        Read(spells: [new SpellChantEntry { Name = "dall", Chants = SpellBook.ChantLinesOf(["dark"]) }]);

        WorldScreen.EditChants("ard ioc", ["heal"], true, Settings);

        Assert.Equal("dark", WorldState.SpellBook.GetSlot(4).Chants![0]);
        Assert.Equal("heal", WorldState.LookupSpellChants("ard ioc")![0]);
    }
}

/// <summary>BRIG-187: the packets of a use of a skill or a spell, read back.</summary>
public class AbilityUseTests
{
    private sealed class Recorder : IAbilityConnection
    {
        public readonly List<string> Sent = [];

        public void SendBeginChant(byte castLineCount) => Sent.Add($"begin {castLineCount}");
        public void SendChant(string message) => Sent.Add($"chant {message}");
        public void UseSkill(byte slot) => Sent.Add($"skill {slot}");
        public void UseSpell(byte slot, byte[]? argsData = null) => Sent.Add(argsData is null ? $"spell {slot}" : $"spell {slot} {Convert.ToHexString(argsData)}");
        public void UseSpellOnTarget(byte slot, uint targetId, int targetX, int targetY) => Sent.Add($"cast {slot} at {targetId}");
    }

    private static void NoPrompt(SpellCast spell) => Assert.Fail($"{spell.AbilityName} asked for a text");

    private static SpellBook.SpellSlotData Spell(byte lines, params string[] chants)
        => new(1, "ard ioc", SpellType.Targeted, null, lines, chants);

    [Fact]
    public void AChantSendsEachLineInOrderAndThenTheCast()
    {
        var connection = new Recorder();
        var data = Spell(3, "one", "two", "three");
        var casting = new CastingSystem(SpellCastTests.BookWith((3, data)));
        casting.BeginTargeting(SpellCast.Of(3, data)!);
        casting.SelectTarget(9, 1, 1, connection);

        for (var i = 0; i < 3; i++)
            casting.Update(1000, connection);

        Assert.Equal(["begin 3", "chant one", "chant two", "chant three", "chant ard ioc", "cast 3 at 9"], connection.Sent);
    }

    //a staff on or off changes the lines of a spell: the server sends the spell again. The cast read the lines of the key
    //press
    [Theory]
    [InlineData(4, 1, 1)]
    [InlineData(1, 4, 4)]
    public void ACastFollowsAChangeOfItsLines(byte atPress, byte atTarget, int ticks)
    {
        var connection = new Recorder();
        var book = SpellCastTests.BookWith((3, Spell(atPress)));
        var casting = new CastingSystem(book);
        casting.BeginTargeting(SpellCast.Of(3, Spell(atPress))!);
        SpellCastTests.Put(book, 3, Spell(atTarget));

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
        var data = Spell(2, "one", "two");
        var book = SpellCastTests.BookWith((3, data));
        var casting = new CastingSystem(book);
        casting.BeginTargeting(SpellCast.Of(3, data)!);
        casting.SelectTarget(9, 1, 1, connection);

        SpellCastTests.Put(book, 3, Spell(2) with { Name = "dall" });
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
        var book = SpellCastTests.BookWith((3, Spell(0)));
        var casting = new CastingSystem(book);
        casting.BeginTargeting(SpellCast.Of(3, Spell(0))!);
        SpellCastTests.Put(book, 3, Spell(0) with { Name = "dall" });

        Assert.False(casting.SelectTarget(9, 1, 1, connection));
        Assert.Empty(connection.Sent);
        Assert.False(casting.IsActive);
    }

    [Fact]
    public void ACastReadsTheLinesOfTheBookSlotWhileItHoldsTheSpell()
    {
        var book = new SpellBook();
        book.SetSlot(3, 1, "ard ioc (Lev:5/100)", SpellType.Targeted, null, 2);

        Assert.Equal((byte?)2, book.CastLinesOf(3, "ard ioc"));
        Assert.Null(book.CastLinesOf(3, "dall"));
        Assert.Null(book.CastLinesOf(4, "ard ioc"));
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

        AbilityUse.UseSpell(3, new CastingSystem(book), connection, 1, 0, 0, NoPrompt);
        Assert.Equal(["spell 3"], connection.Sent);

        connection.Sent.Clear();
        book.SetCooldown(3, 5);
        AbilityUse.UseSpell(3, new CastingSystem(book), connection, 1, 0, 0, NoPrompt);

        Assert.Empty(connection.Sent);
    }

    [Fact]
    public void ASpellWithLinesOnThePlayerChantsOnThePlayer()
    {
        var book = new SpellBook();
        book.SetSlot(3, 1, "mor ioc", SpellType.NoTarget, null, 1, ["heal"]);
        var connection = new Recorder();
        var casting = new CastingSystem(book);

        AbilityUse.UseSpell(3, casting, connection, 7, 2, 2, NoPrompt);
        casting.Update(1000, connection);

        Assert.Equal(["begin 1", "chant heal", "chant mor ioc", "cast 3 at 7"], connection.Sent);
    }

    //BRIG-195: retail sends "one" as the slot and the three letters, with no length
    [Fact]
    public void APromptSpellAsksAndThenSendsTheTextAfterItsSlot()
    {
        var book = new SpellBook();
        book.SetSlot(3, 1, "sgrios", SpellType.Prompt, "Which one?\0", 0);
        var connection = new Recorder();
        var casting = new CastingSystem(book);
        SpellCast? asked = null;

        AbilityUse.UseSpell(3, casting, connection, 1, 0, 0, spell => asked = spell);

        Assert.Empty(connection.Sent);
        Assert.False(casting.IsTargeting);
        Assert.Equal("Which one?", asked!.Prompt);

        Assert.False(casting.CastWithArgs(asked, SpellArgs.Of(asked.SpellType, "one")!, connection));
        Assert.Equal(["spell 3 6F6E65"], connection.Sent);
    }

    [Fact]
    public void APromptSpellOnItsCooldownDoesNotAsk()
    {
        var book = new SpellBook();
        book.SetSlot(3, 1, "sgrios", SpellType.Prompt, "Which one?", 0);
        book.SetCooldown(3, 5);

        AbilityUse.UseSpell(3, new CastingSystem(book), new Recorder(), 1, 0, 0, NoPrompt);
    }

    [Fact]
    public void APromptSpellEndsTheWaitOfAnotherSpellForItsTarget()
    {
        var target = Spell(0);
        var book = SpellCastTests.BookWith((1, target));
        book.SetSlot(3, 1, "sgrios", SpellType.Prompt, "Which one?", 0);
        var casting = new CastingSystem(book);
        casting.BeginTargeting(SpellCast.Of(1, target)!);

        AbilityUse.UseSpell(3, casting, new Recorder(), 1, 0, 0, _ => { });

        Assert.False(casting.IsTargeting);
    }

    [Fact]
    public void APromptSpellWithLinesChantsAndSendsTheTextAtTheLastTick()
    {
        var book = new SpellBook();
        book.SetSlot(3, 1, "sgrios", SpellType.Prompt, "Which one?", 2, ["a", "b"]);
        var connection = new Recorder();
        var casting = new CastingSystem(book);

        Assert.True(casting.CastWithArgs(SpellCast.Of(3, book.GetSlot(3))!, [0x41], connection));
        casting.Update(1000, connection);
        Assert.Equal(["begin 2", "chant a", "chant b"], connection.Sent);

        casting.Update(1000, connection);
        Assert.Equal(["begin 2", "chant a", "chant b", "chant sgrios", "spell 3 41"], connection.Sent);
        Assert.False(casting.IsActive);
    }

    //the spell is used again during its own chant, and the cast at the end of the chant starts the cooldown
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACooldownThatStartsBeforeTheTextOrTheTargetStopsTheCast(bool prompt)
    {
        var book = SpellCastTests.BookWith((1, Spell(1)), (3, Spell(1)));
        var connection = new Recorder();
        var casting = new CastingSystem(book);

        //another spell chants, and goes on
        casting.BeginTargeting(SpellCast.Of(1, book.GetSlot(1))!);
        casting.SelectTarget(9, 1, 1, connection);
        connection.Sent.Clear();

        var spell = SpellCast.Of(3, book.GetSlot(3))!;
        casting.BeginTargeting(spell);
        book.SetCooldown(3, 5);

        Assert.False(prompt ? casting.CastWithArgs(spell, [0x41], connection) : casting.SelectTarget(9, 1, 1, connection));
        Assert.Empty(connection.Sent);
        Assert.Equal(1, casting.ChantingSpell!.Slot);
    }

    //the prompt can stay open while the server puts another spell in the slot
    [Fact]
    public void ATextForASpellThatLeftItsSlotIsNotSent()
    {
        var book = new SpellBook();
        book.SetSlot(3, 1, "sgrios", SpellType.Prompt, "Which one?", 0);
        var spell = SpellCast.Of(3, book.GetSlot(3))!;
        book.SetSlot(3, 1, "dall", SpellType.Prompt, "Who?", 0);
        var connection = new Recorder();

        Assert.False(new CastingSystem(book).CastWithArgs(spell, [0x41], connection));
        Assert.Empty(connection.Sent);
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

            Assert.Equal(SaveResult.Saved, settings.SaveSkillChants([new SkillChantEntry { Name = "Assail", Chant = "Hah!" }]));
            Assert.Equal(SaveResult.Saved, settings.SaveSpellChants([new SpellChantEntry { Name = "ard ioc", Chants = SpellBook.ChantLinesOf(["heal", "now"]) }]));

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
            Assert.Equal(SaveResult.Unreadable, settings.SaveSkillChants([]));
        } finally
        {
            Directory.Delete(folder, true);
        }
    }
}

/// <summary>
///     BRIG-187: a castable popup that opens before the chant file of its kind was read shows its lines read-only. The
///     reason went to the System tab, which the new HUD does not show by default, so the player saw only a grey Save.
/// </summary>
//Show sets the static text box focus and pushes onto the dispatcher, so the class runs in the focus collection
[Collection("UITextBoxFocus")]
public class CastablePopupNoteTests
{
    public CastablePopupNoteTests() => FontEngine.Initialize(0);

    [Theory]
    [InlineData(false, 1, true)]
    [InlineData(true, 1, false)]
    [InlineData(false, 0, false)]
    public void APopupThatCannotEditSaysWhy(bool canEdit, int lines, bool noteShows)
    {
        var popup = new CastablePopupControl();
        popup.Show(1, "ard ioc", string.Empty, null, ["heal"], lines, true, canEdit);

        var note = popup.FindChild<UILabel>("read_only_note")!;

        Assert.Equal(noteShows, note.Visible);
        Assert.Equal(CastablePopupControl.READ_ONLY_NOTE, note.Text);
        popup.Hide();
    }
}
