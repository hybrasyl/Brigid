#region
using Brigid.Collections;
using Brigid.Data.Models;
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
        List<SkillChantEntry> book = [new() { Name = "assail", Chant = "new" }];

        var merged = WorldState.MergeChants(file, book, entry => entry.Name);

        Assert.Equal(["Kick", "assail"], merged.Select(entry => entry.Name));
        Assert.Equal(["Hiya!", "new"], merged.Select(entry => entry.Chant));
    }

    [Fact]
    public void AChantSaveWithNoFileHasTheBookEntries()
    {
        List<SpellChantEntry> book = [new() { Name = "pramh" }];

        Assert.Equal(["pramh"], WorldState.MergeChants(null, book, entry => entry.Name).Select(entry => entry.Name));
    }

    [Fact]
    public void AnEditOfOneKindKeepsTheCachedChantsOfTheOtherKind()
    {
        WorldState.SkillBook.SetSlot(2, 9, "Assail", "Hah!");
        WorldState.SpellBook.SetSlot(4, 12, "ard ioc", SpellType.Targeted, null, 1);
        WorldState.KeepSkillChants([new SkillChantEntry { Name = "Kick", Chant = "Hiya!" }]);

        WorldScreen.EditChants(4, ["new"], true, false);

        Assert.Equal(["Kick"], WorldState.KeepSkillChants([]).Select(entry => entry.Name));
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
        WorldState.SpellBook.SetSlot(4, 12, "ard ioc", SpellType.Targeted, null, 2, ["a", "b", "c"]);

        WorldScreen.EditChants(4, ["x", "y"], true, false);

        Assert.Equal(["x", "y", "c", "", "", "", "", "", "", ""], WorldState.SpellBook.GetSlot(4).Chants!);
    }

    [Fact]
    public void AnEditedSkillChantStaysInTheBook()
    {
        WorldState.SkillBook.SetSlot(2, 9, "Assail", "old");

        WorldScreen.EditChants(2, ["new"], false, false);

        Assert.Equal("new", WorldState.SkillBook.GetSlot(2).Chant);
    }

    [Fact]
    public void AnEditWithNoCharacterFolderChangesTheBookAndSavesNothing()
    {
        WorldState.SpellBook.SetSlot(4, 12, "ard ioc", SpellType.Targeted, null, 1, ["old"]);
        WorldState.SkillBook.SetSlot(2, 9, "Assail");

        WorldScreen.EditChants(4, ["new"], true, false);
        WorldScreen.EditChants(2, [], false, false);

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
    public void TheChantFileHasAnEntryForEachSpellOfTheBook()
    {
        WorldState.SpellBook.SetSlot(1, 1, "beag ioc (Lev:1/100)", SpellType.Targeted, null, 1, ["heal"]);
        WorldState.SpellBook.SetSlot(80, 2, "mor ioc", SpellType.NoTarget, null, 2);

        var entries = WorldState.SpellBook.ChantEntries();

        Assert.Equal(["beag ioc", "mor ioc"], entries.Select(e => e.Name));
        Assert.Equal(["heal", "", "", "", "", "", "", "", "", ""], entries[0].Chants);
        Assert.All(entries[1].Chants, line => Assert.Equal(string.Empty, line));
    }

    [Fact]
    public void TheChantFileHasAnEntryForEachSkillOfTheBook()
    {
        WorldState.SkillBook.SetSlot(1, 1, "Assail (Lev:1/100)", "Hah!");
        WorldState.SkillBook.SetSlot(75, 2, "Kick");

        var entries = WorldState.SkillBook.ChantEntries();

        Assert.Equal(["Assail", "Kick"], entries.Select(e => e.Name));
        Assert.Equal(["Hah!", ""], entries.Select(e => e.Chant));
    }

    [Fact]
    public void AnEditedChantIsInTheNextChantFile()
    {
        WorldState.SpellBook.SetSlot(5, 1, "pramh", SpellType.Targeted, null, 2, ["old"]);

        WorldState.SpellBook.SetChants(5, ["new", "line two"]);

        Assert.Equal(["new", "line two"], WorldState.SpellBook.ChantEntries()[0].Chants.Take(2));
    }
}
