using Brigid.Data.Models;
using Brigid.Data.Repositories;
using Brigid.Screens;
using Brigid.ViewModel;
using Xunit;

namespace Brigid.Tests;

// BRIG-154 phase 4: the player's friends, ignored Aislings and family, their files, and the sender of a chat line.
public sealed class SocialListsTests
{
    private static readonly DateOnly Day = new(2026, 12, 8);

    private static SocialLists NewLists() => new(() => Day);

    [Fact]
    public void AFriendIsAddedOnceAndTheListStopsAt20()
    {
        var lists = NewLists();
        var changes = new List<SocialList>();
        lists.Changed += changes.Add;

        Assert.True(lists.AddFriend(" Ana "));
        Assert.False(lists.AddFriend("ana"));
        Assert.False(lists.AddFriend("  "));
        Assert.False(lists.AddFriend("Bad|Name"));
        Assert.False(lists.AddFriend("Thirteenchars"));
        Assert.True(lists.IsFriend("ANA"));
        Assert.Equal("Ana", lists.Friends[0].Name);

        for (var i = 1; i < SocialLists.MAX_FRIENDS; i++)
            Assert.True(lists.AddFriend($"Friend{i}"));

        Assert.False(lists.AddFriend("One"));
        Assert.Equal(SocialLists.MAX_FRIENDS, lists.Friends.Count);
        Assert.All(changes, change => Assert.Equal(SocialList.Friends, change));
    }

    [Fact]
    public void ANoteHasTheDayItWasWrittenAndAnEmptyNoteDeletesIt()
    {
        var lists = NewLists();
        lists.AddIgnored("Bran");

        lists.SetIgnoredNote("bran", " Spams the market ");
        Assert.Equal(new SocialEntry("Bran", "Spams the market", Day), lists.Ignored[0]);

        lists.SetIgnoredNote("Bran", "");
        Assert.Equal(new SocialEntry("Bran"), lists.Ignored[0]);
        Assert.False(lists.SetIgnoredNote("Cara", "x"));
    }

    //the classic Options tab commits names only: a name that stays keeps its note, a name that went loses it
    [Fact]
    public void TheNamesOfTheOptionsTabKeepTheNotes()
    {
        var lists = NewLists();
        lists.SetFriends(["Ana", "Bran"], [new SocialEntry("Ana", "Healer", Day)]);

        lists.SetFriendNames(["Ana", "Cara"]);

        Assert.Equal([new SocialEntry("Ana", "Healer", Day), new SocialEntry("Cara")], lists.Friends);
    }

    [Fact]
    public void TheFamilyHasTwoParentsTheSpouseAndTheFaeBondFirst()
    {
        var lists = NewLists();
        lists.SetFamily([new FamilyMember(FamilyRelation.Child, "Dara"), new FamilyMember(FamilyRelation.Parent, "Mae")]);
        lists.SetSpouse("Eoin");

        Assert.Equal(
            [
                new FamilyMember(FamilyRelation.Parent, "Mae"), new FamilyMember(FamilyRelation.Parent, ""),
                new FamilyMember(FamilyRelation.Spouse, "Eoin"), new FamilyMember(FamilyRelation.FaeBond, ""),
                new FamilyMember(FamilyRelation.Child, "Dara")
            ],
            lists.Family);
        Assert.True(lists.FamilyNames.SetEquals(["Mae", "Eoin", "Dara"]));
    }

    //the spouse, the fae bond and a parent have no remove; Family Add offers only the relations the player adds
    [Fact]
    public void OnlyAnAddedMemberIsRemoved()
    {
        var lists = NewLists();
        lists.SetFamily([new FamilyMember(FamilyRelation.Parent, "Mae")]);

        Assert.False(lists.AddRelative(FamilyRelation.Parent, "Ruairi"));
        Assert.False(lists.AddRelative(FamilyRelation.Spouse, "Ruairi"));
        Assert.True(lists.AddRelative(FamilyRelation.Cousin, "Ruairi"));
        Assert.False(lists.RemoveRelative(new FamilyMember(FamilyRelation.Parent, "Mae")));
        Assert.True(lists.RemoveRelative(new FamilyMember(FamilyRelation.Cousin, "Ruairi")));

        Assert.True(lists.SetParent(1, " Fionn "));
        Assert.False(lists.SetParent(1, "Fionn"));
        Assert.False(lists.SetParent(2, "Liam"));
        Assert.Equal(["Mae", "Fionn"], lists.ParentNames);

        //a member that the list has already is not added again
        Assert.True(lists.AddRelative(FamilyRelation.Aunt, "Orla"));
        Assert.False(lists.AddRelative(FamilyRelation.Aunt, "orla"));
    }

    //the ten fields of Familylist.cfg: mother and father as parents, the sons as children, the brothers as siblings
    [Fact]
    public void TheLegacyFamilyMovesToTheNewModelAndBack()
    {
        var legacy = new FamilyList { Mother = "Mae", Father = "Fionn", Son1 = "Dara", Brother1 = "Cian", Brother2 = "Oisin" };
        var lists = NewLists();

        lists.SetFamily(SocialLists.FromLegacy(legacy));

        Assert.Equal(["Mae", "Fionn"], lists.ParentNames);
        Assert.Equal([new FamilyMember(FamilyRelation.Child, "Dara"), new FamilyMember(FamilyRelation.Sibling, "Cian"), new FamilyMember(FamilyRelation.Sibling, "Oisin")], lists.AddedFamily);

        var back = lists.ToLegacy();
        Assert.Equal(("Mae", "Fionn", "Dara", "Cian", "Oisin"), (back.Mother, back.Father, back.Son1, back.Brother1, back.Brother2));
    }

    //the classic Family tab shows ten fields: an edit there keeps the members that it does not show
    [Fact]
    public void AnEditOfTheClassicTabKeepsTheMembersItDoesNotShow()
    {
        var lists = NewLists();
        lists.SetFamily([new FamilyMember(FamilyRelation.Sibling, "Cian"), new FamilyMember(FamilyRelation.Cousin, "Ruairi")]);

        lists.ApplyLegacy(new FamilyList { Mother = "Mae", Brother1 = "Niall" });

        Assert.Equal(["Mae", ""], lists.ParentNames);
        Assert.Contains(new FamilyMember(FamilyRelation.Sibling, "Niall"), lists.AddedFamily);
        Assert.Contains(new FamilyMember(FamilyRelation.Cousin, "Ruairi"), lists.AddedFamily);
        Assert.DoesNotContain(new FamilyMember(FamilyRelation.Sibling, "Cian"), lists.AddedFamily);
    }

    [Fact]
    public void TheEntryLinesReadBackAndANoteCanHoldTheSeparator()
    {
        SocialEntry[] entries = [new("Ana", "Heals | buffs", Day), new("Bran")];

        var lines = LocalPlayerSettingsRepository.FormatEntries(entries);

        Assert.Equal(["Ana|2026-12-08|Heals | buffs", "Bran||"], lines);
        Assert.Equal(entries, LocalPlayerSettingsRepository.ParseEntries(lines.Append("").Append("|2026-01-01|no name")));
    }

    [Fact]
    public void TheFamilyLinesReadBackAndAnUnknownRelationIsSkipped()
    {
        FamilyMember[] members = [new(FamilyRelation.Parent, "Mae"), new(FamilyRelation.Aunt, "Orla")];

        var lines = LocalPlayerSettingsRepository.FormatFamily(members.Append(new FamilyMember(FamilyRelation.Parent, "")));

        Assert.Equal(["Parent|Mae", "Aunt|Orla"], lines);
        Assert.Equal(members, LocalPlayerSettingsRepository.ParseFamily(lines.Append("Stranger|Bob").Append("Cousin|")));
    }

    [Theory]
    [InlineData("Ana\" hello there", "Ana")]
    [InlineData("-> Ana: hello there", null)]
    [InlineData("\"quoted\" text", null)]
    [InlineData("a b\" text", null)]
    [InlineData("Averyveryverylongname\" text", null)]
    [InlineData("no quote", null)]
    public void TheSenderOfAWhisperIsTheNameBeforeTheQuote(string message, string? expected)
        => Assert.Equal(expected, ChatSender.OfWhisper(message));

    //Hybrasyl reads an invite of a member as a removal, so a request to group a member sends nothing
    [Fact]
    public void ARequestToGroupAMemberSendsNothingAndTellsThePlayer()
    {
        var group = new GroupState();
        group.Members.Add("Bran");
        List<string> sent = [];
        List<string> told = [];

        WorldScreen.AskToGroup(group, "bran", sent.Add, told.Add);

        Assert.Empty(sent);
        Assert.Equal(["bran is already in your group."], told);

        WorldScreen.AskToGroup(group, "Ana", sent.Add, told.Add);

        Assert.Equal(["Ana"], sent);
        Assert.Single(told);
    }

    [Fact]
    public void AnIgnoredSendersLineDoesNotShow()
    {
        var lists = NewLists();
        lists.AddIgnored("Bran");

        Assert.True(lists.IsIgnored("bran"));
        Assert.False(lists.IsIgnored("Ana"));
        Assert.False(lists.IsIgnored(null));

        //a say of the aisling on the screen, a shout from off the screen, and a whisper
        Assert.True(WorldScreen.IsIgnoredSpeaker(lists, "Bran", "Bran: hello", false));
        Assert.True(WorldScreen.IsIgnoredSpeaker(lists, null, "Bran! hello", true));
        Assert.True(WorldScreen.IsIgnoredWhisper(lists, "Bran\" hello"));
        Assert.False(WorldScreen.IsIgnoredSpeaker(lists, "Ana", "Ana: hello", false));
        Assert.False(WorldScreen.IsIgnoredWhisper(lists, "Ana\" hello"));

        //the aisling's name decides, not a name in the text
        Assert.False(WorldScreen.IsIgnoredSpeaker(lists, "Ana", "Bran: hello", false));

        Assert.True(lists.RemoveIgnored(" Bran "));
        Assert.False(WorldScreen.IsIgnoredSpeaker(lists, "Bran", "Bran: hello", false));
        Assert.False(WorldScreen.IsIgnoredWhisper(lists, "Bran\" hello"));
    }

    //a Family.cfg with no mother kept the father in the first row, so he showed as the mother
    [Fact]
    public void AParentRowWithNoNameKeepsItsPlace()
    {
        var lines = LocalPlayerSettingsRepository.FormatFamily([new(FamilyRelation.Parent, string.Empty), new(FamilyRelation.Parent, "Dai"), new(FamilyRelation.Cousin, "Ruairi")]);
        Assert.Equal(["Parent|", "Parent|Dai", "Cousin|Ruairi"], lines);

        var lists = NewLists();
        lists.SetFamily(LocalPlayerSettingsRepository.ParseFamily(lines));
        Assert.Equal([string.Empty, "Dai"], lists.ParentNames);

        //no line for a parent row after the last named parent, and none for an empty member of another relation
        Assert.Equal(["Parent|Mae"], LocalPlayerSettingsRepository.FormatFamily([new(FamilyRelation.Parent, "Mae"), new(FamilyRelation.Parent, string.Empty), new(FamilyRelation.Cousin, string.Empty)]));
    }

    //a name with a space at the end was a second friend, which the list could not remove
    [Fact]
    public void TheFriendListTakesTrimmedNamesUpToTwenty()
    {
        var names = LocalPlayerSettingsRepository.ParseFriendList([" Bran ", "", "   ", .. Enumerable.Range(1, 25).Select(i => $"Friend{i}")]);

        Assert.Equal(20, names.Count);
        Assert.Equal("Bran", names[0]);
        Assert.DoesNotContain(names, name => name.Trim().Length == 0);
    }

    //the lines go to the file through its temp file and come back the same
    [Fact]
    public void TheFilesOfTheListsReadBack()
    {
        var folder = Directory.CreateTempSubdirectory("brigid-social");

        try
        {
            var notes = Path.Combine(folder.FullName, "Ignore.cfg");
            var family = Path.Combine(folder.FullName, "Family.cfg");
            SocialEntry[] entries = [new("Bran", "Spams | the market", Day), new("Cara")];
            FamilyMember[] members = [new(FamilyRelation.Parent, "Mae"), new(FamilyRelation.Cousin, "Ruairi")];

            Assert.True(LocalPlayerSettingsRepository.WriteLinesThroughTemp(notes, LocalPlayerSettingsRepository.FormatEntries(entries), "test"));
            Assert.True(LocalPlayerSettingsRepository.WriteLinesThroughTemp(family, LocalPlayerSettingsRepository.FormatFamily(members), "test"));

            Assert.Equal(entries, LocalPlayerSettingsRepository.ParseEntries(LocalPlayerSettingsRepository.ReadLinesOrNull(notes, "test")!));
            Assert.Equal(members, LocalPlayerSettingsRepository.ParseFamily(LocalPlayerSettingsRepository.ReadLinesOrNull(family, "test")!));

            //a missing file is empty, which is not a failed read (null): the family of a new file comes from the legacy fields
            Assert.Equal([], LocalPlayerSettingsRepository.ReadLinesOrNull(Path.Combine(folder.FullName, "None.cfg"), "test")!);
        } finally
        {
            folder.Delete(true);
        }
    }

    //the classic tab closes also with no edit: nothing changes and nothing saves; a third child with the name of a shown
    //child stays
    [Fact]
    public void AClassicTabThatWasNotEditedChangesNothing()
    {
        var lists = NewLists();
        lists.SetFamily([new FamilyMember(FamilyRelation.Child, "Dara"), new FamilyMember(FamilyRelation.Child, "Ena"), new FamilyMember(FamilyRelation.Child, "Dara")]);
        var changes = 0;
        lists.Changed += _ => changes++;

        lists.ApplyLegacy(lists.ToLegacy());
        Assert.Equal(0, changes);

        var edited = lists.ToLegacy();
        edited.Mother = "Mae";
        lists.ApplyLegacy(edited);

        Assert.Equal(1, changes);
        Assert.Equal(3, lists.AddedFamily.Count(member => member.Relation == FamilyRelation.Child));
    }

    [Theory]
    [InlineData("Ana: hello", false, "Ana")]
    [InlineData("Ana! hello all", true, "Ana")]
    [InlineData("Ana: hello", true, null)]
    [InlineData(": hello", false, null)]
    public void TheSenderOfASayOrAShoutIsTheNameBeforeItsMark(string message, bool shout, string? expected)
        => Assert.Equal(expected, ChatSender.OfPublic(message, shout));
}
