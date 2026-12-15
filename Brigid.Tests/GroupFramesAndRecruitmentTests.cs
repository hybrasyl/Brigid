using Brigid.Collections;
using Brigid.Controls.Components;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Controls.World.Popups;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Brigid.ViewModel;
using DALib.Networking.Packets.Server;
using Microsoft.Xna.Framework;
using Xunit;

namespace Brigid.Tests;

// BRIG-200: the group unit frames and Group Recruitment of the new HUD.
[Collection("FontEngine")]
public sealed class GroupFramesAndRecruitmentTests : IDisposable
{
    private readonly string PreviousPlayerName = WorldState.PlayerName;
    private readonly List<UIElement> Owned = [];

    public GroupFramesAndRecruitmentTests()
    {
        FontEngine.Initialize(0);
        WorldState.Group.ResetAll();
        WorldState.PlayerName = "Angelique";
    }

    public void Dispose()
    {
        foreach (var owned in Owned)
            owned.Dispose();

        WorldState.Group.ResetAll();
        WorldState.PlayerName = PreviousPlayerName;
    }

    //a group of the player and the mates, with the leader first
    private static void Group(string leader, params string[] others)
        => WorldState.Group.ParseAndSet($"Group members\n* {leader}\n{string.Join("\n", others.Select(name => $"  {name}"))}\nTotal {others.Length + 1}");

    private static string[] Mates(int count) => Enumerable.Range(1, count).Select(i => $"Mate{i}").ToArray();

    private GroupFramesControl NewFrames(bool folded = false)
    {
        var frames = new GroupFramesControl(WorldState.Group, new HudTooltip(), folded);
        Owned.Add(frames);

        return frames;
    }

    private GroupRecruitmentWindowControl NewRecruitment()
    {
        var window = new GroupRecruitmentWindowControl(WorldState.Group);
        window.SetBounds(new Rectangle(0, 0, 298, 311));
        Owned.Add(window);

        return window;
    }

    private static GroupRecruitInfo Info(string owner)
        => new()
        {
            RecruiterName = owner,
            GroupName = "Order",
            Note = "Come along",
            StartingLevel = 10,
            EndingLevel = 50,
            WarriorsWanted = 1,
            WizardsWanted = 2,
            RoguesWanted = 0,
            PriestsWanted = 1,
            MonksWanted = 0,
            CurrentWarriors = 1,
            CurrentWizards = 1
        };

    //--- the frames ---

    [Theory]
    [InlineData(1, 1, false)]
    [InlineData(4, 4, false)]
    [InlineData(5, 5, true)]
    [InlineData(9, 9, true)]
    [InlineData(12, 9, true)]
    public void TheFramesAreFullToFourMatesAndAGridPastThem(int mates, int frames, bool grid)
    {
        var layout = MainHudLayout.GroupFramesIn(mates, folded: false);

        Assert.Equal((frames, grid), (layout.Frames.Count, layout.Grid));
        Assert.Equal(MainHudLayout.GroupFramesAt, layout.Box.Location);
        Assert.All(layout.Frames, frame => Assert.True(frame.Bottom < layout.Fold.Y));
        Assert.True(layout.Add.Right <= layout.Box.Width);

        //the box is on the screen, in the world and above the chat box
        Assert.True(MainHudLayout.World.Contains(layout.Box));
        Assert.True(layout.Box.Bottom < MainHudLayout.ChatBox.Y);
    }

    [Fact]
    public void FoldedFramesHaveTheRowOfTheButtonsOnly()
    {
        var layout = MainHudLayout.GroupFramesIn(6, folded: true);

        Assert.Empty(layout.Frames);
        Assert.Equal(layout.Fold.Y, layout.Add.Y);
        Assert.True(layout.Box.Height < MainHudLayout.GroupFramesIn(1, folded: false).Box.Height);
    }

    //the frames show the mates, the leader first, not the player; with no mates they hide
    [Fact]
    public void TheFramesShowTheMatesAndNotThePlayer()
    {
        var frames = NewFrames();
        Assert.False(frames.Visible);

        Group("Sabrael", "Angelique", "Kedian");

        Assert.True(frames.Visible);
        Assert.Equal(["Sabrael", "Kedian"], frames.FramesShown.Select(frame => frame.NameShown));
        UiAssert.NamedTree(frames);
    }

    //the leader's frame is first, also when the server lists the leader after another member
    [Fact]
    public void TheLeadersFrameIsFirst()
    {
        var frames = NewFrames();

        WorldState.Group.ParseAndSet("Group members\n  Sabrael\n* Kedian\n  Angelique\nTotal 3");

        Assert.Equal(["Kedian", "Sabrael"], frames.FramesShown.Select(frame => frame.NameShown));
    }

    //from the tenth mate the last cell of the grid shows how many mates have no cell
    [Fact]
    public void TheLastCellCountsTheMatesThatHaveNoCell()
    {
        var frames = NewFrames();
        Group("Angelique", Mates(12));

        var shown = frames.FramesShown.ToList();
        Assert.Equal(9, shown.Count);
        Assert.Equal("+4", shown[^1].NameShown);
        Assert.Null(shown[^1].MateShown);
        Assert.Equal("Mate8", shown[^2].NameShown);
    }

    //a health bar of a mate on the screen fills its frame; a mate who left the screen has an empty bar with no value
    [Fact]
    public void AFrameShowsTheHealthOfAMateOnTheScreen()
    {
        var frames = NewFrames();
        Group("Angelique", "Sabrael");
        WorldState.Group.SetHealth("Sabrael", 75);

        var frame = frames.FramesShown.Single();
        Assert.Equal("75%", frame.HealthShown);
        Assert.Equal(0.75f, frame.HealthFill, 3);

        WorldState.Group.ClearHealth("sabrael");

        Assert.Equal(string.Empty, frame.HealthShown);
        Assert.Equal(0f, frame.HealthFill);
    }

    //a value over 100 is 100, and the same value again changes nothing
    [Fact]
    public void AHealthIsAtMostAHundredPercent()
    {
        Group("Angelique", "Sabrael");
        var changes = 0;
        WorldState.Group.HealthChanged += Count;

        try
        {
            WorldState.Group.SetHealth("Sabrael", 150);
            WorldState.Group.SetHealth("Sabrael", 150);
        } finally
        {
            WorldState.Group.HealthChanged -= Count;
        }

        Assert.Equal((byte)100, WorldState.Group.HealthOf("Sabrael"));
        Assert.Equal(1, changes);

        void Count(string? _) => changes++;
    }

    //the server tells the other members of a join or a leave only by a text, which the new HUD takes as a refresh
    [Theory]
    [InlineData("Kedian has joined your group.", true)]
    [InlineData("Kedian has left your group.", true)]
    [InlineData("Kedian has been kicked from the group", true)]
    [InlineData("You have joined Sabrael's group", true)]
    [InlineData("Grouped!", true)]
    [InlineData("Welcome to Mileth.", false)]
    [InlineData("Regroup at the inn.", false)]
    public void AServerTextAboutTheGroupIsAGroupNotice(string text, bool notice)
        => Assert.Equal(notice, GroupState.IsGroupNotice(text));

    //the server clears the group box of a player who joins a group, but the leader keeps theirs
    [Fact]
    public void TheLeaderKeepsTheGroupBoxAndAJoinerLosesIt()
    {
        WorldState.Group.MarkGroupBoxActive();
        Group("Angelique", "Sabrael");
        Assert.True(WorldState.Group.HasActiveGroupBox);

        Group("Sabrael", "Angelique");
        Assert.False(WorldState.Group.HasActiveGroupBox);
    }

    [Fact]
    public void OnlyAMemberHasAHealthAndALeaverTakesItsHealth()
    {
        Group("Angelique", "Sabrael", "Kedian");
        WorldState.Group.SetHealth("Dalta", 50);
        WorldState.Group.SetHealth("Kedian", 40);

        Assert.Null(WorldState.Group.HealthOf("Dalta"));
        Assert.Equal((byte)40, WorldState.Group.HealthOf("Kedian"));

        Group("Angelique", "Sabrael");

        Assert.Null(WorldState.Group.HealthOf("Kedian"));
    }

    //the fold button folds the frames to the row and says so; + asks for Group Recruitment
    [Fact]
    public void TheFoldButtonFoldsTheFramesAndPlusAsksForRecruitment()
    {
        var frames = NewFrames();
        Group("Angelique", "Sabrael");
        bool? saved = null;
        var recruit = 0;
        frames.FoldChanged += folded => saved = folded;
        frames.RecruitmentRequested += () => recruit++;

        Click(frames.Fold);

        Assert.True(frames.Folded);
        Assert.True(saved);
        Assert.Empty(frames.FramesShown);
        Assert.Equal(">>", frames.Fold.Text);

        Click(frames.Recruit);
        Assert.Equal(1, recruit);
    }

    [Fact]
    public void FramesThatThePlayerFoldedStayFolded()
    {
        var frames = NewFrames(folded: true);
        Group("Angelique", "Sabrael");

        Assert.True(frames.Visible);
        Assert.Empty(frames.FramesShown);
    }

    //a right click on a mate asks for the player menu; the "+N" cell has no mate
    [Fact]
    public void ARightClickOnAFrameAsksForThePlayerMenu()
    {
        var frames = NewFrames();
        Group("Angelique", Mates(10));
        string? asked = null;
        frames.MenuRequested += (name, _, _) => asked = name;

        var shown = frames.FramesShown.ToList();
        shown[^1].OnClick(new ClickEvent { Button = MouseButton.Right });
        Assert.Null(asked);

        shown[0].OnClick(new ClickEvent { Button = MouseButton.Right });
        Assert.Equal("Mate1", asked);
    }

    [Fact]
    public void OnlyTheLeaderKicksAndNotThemself()
    {
        Group("Angelique", "Sabrael");
        Assert.True(WorldState.Group.CanKick("Sabrael"));
        Assert.False(WorldState.Group.CanKick("Angelique"));
        Assert.False(WorldState.Group.CanKick("Kedian"));

        Group("Sabrael", "Angelique");
        Assert.False(WorldState.Group.CanKick("Sabrael"));
    }

    //--- Group Recruitment ---

    //a new group box has the default values, no List tab content of the server, and no Remove
    [Fact]
    public void ANewGroupBoxHasTheDefaultValues()
    {
        var window = NewRecruitment();

        Assert.Equal(GroupRecruitMode.OwnerNew, window.Mode);
        Assert.Equal(("1", "99"), (window.LowestLevel.Text, window.HighestLevel.Text));
        Assert.All(window.Wanted, box => Assert.Equal("0", box.Text));
        Assert.All(window.CurrentShown, current => Assert.Equal(string.Empty, current));
        Assert.False(window.RemoveBox.Visible);
        Assert.Equal("Ok", window.Ok.Text);
        Assert.Equal("1 / 0", window.SizeShown);
        Assert.Equal(GroupBoxRules.Classes, window.OptionBoxes.Select(option => option.Entries[0]));
        Assert.All(window.OptionBoxes, option => Assert.False(option.Enabled));
        UiAssert.NamedTree(window);
    }

    //Ok sends the form as a new group box and closes
    [Fact]
    public void OkSendsTheGroupBoxAndCloses()
    {
        var window = NewRecruitment();
        GroupBoxRequest? sent = null;
        var closed = 0;
        window.Submitted += box => sent = box;
        window.CloseRequested += () => closed++;

        window.NameField.Text = "Hunt";
        window.Wanted[0].Text = "2";
        window.Wanted[3].Text = "1";
        Click(window.Ok);

        Assert.NotNull(sent);
        Assert.Equal(("Hunt", (byte)1, (byte)99), (sent.Name, sent.LowestLevel, sent.HighestLevel));
        Assert.Equal([2, 0, 0, 1, 0], sent.Wanted.Select(count => (int)count));
        Assert.Equal(1, closed);
    }

    [Theory]
    [InlineData("0", "99", 0, true)]
    [InlineData("50", "10", 0, true)]
    [InlineData("", "99", 0, true)]
    [InlineData("1", "99", 14, false)]
    public void AFormWithAnErrorShowsItAndSendsNothing(string lowest, string highest, int wanted, bool levelError)
    {
        var window = NewRecruitment();
        var sent = 0;
        window.Submitted += _ => sent++;

        window.LowestLevel.Text = lowest;
        window.HighestLevel.Text = highest;
        window.Wanted[0].Text = Math.Min(wanted, 99).ToString();
        Click(window.Ok);

        Assert.Equal(0, sent);
        Assert.Equal(levelError ? GroupBoxRules.LEVEL_ERROR : GroupBoxRules.SizeError, window.StatusShown);
    }

    //a full group of 13 is the most that the form takes
    [Fact]
    public void AFormForAFullGroupIsSent()
    {
        var window = NewRecruitment();
        var sent = 0;
        window.Submitted += _ => sent++;

        window.Wanted[0].Text = "9";
        window.Wanted[1].Text = "4";
        Click(window.Ok);

        Assert.Equal(1, sent);
        Assert.Equal(string.Empty, window.StatusShown);
    }

    //Y opens the window at once on a new box, and the answer for the player's own box fills it only while the player changed
    //nothing
    [Fact]
    public void ANewBoxIsUnchangedUntilThePlayerTypes()
    {
        var window = NewRecruitment();
        window.ShowNew();
        Assert.True(window.ShowsUnchangedNewBox);

        window.Wanted[1].Text = "2";
        Assert.False(window.ShowsUnchangedNewBox);

        window.ShowNew();
        window.ShowOwn(Info("Angelique"));
        Assert.False(window.ShowsUnchangedNewBox);
    }

    //the player's own box from the server: the values, the counts in the group, and Remove; the Size is the live group,
    //which changes after the server sent the box
    [Fact]
    public void ThePlayersOwnBoxShowsTheServersValuesAndRemove()
    {
        var window = NewRecruitment();
        var removed = 0;
        window.RemoveRequested += () => removed++;
        Group("Angelique", "Kedian");

        window.ShowOwn(Info("Angelique"));

        Assert.Equal(GroupRecruitMode.OwnerEdit, window.Mode);
        Assert.Equal(("Order", "Come along", "10", "50"), (window.NameField.Text, window.NoteField.Text, window.LowestLevel.Text, window.HighestLevel.Text));
        Assert.Equal(["1", "1", "0", "0", "0"], window.CurrentShown);
        Assert.Equal("2 / 4", window.SizeShown);
        Assert.True(window.RemoveBox.Visible);

        Group("Angelique", "Kedian", "Sabrael");
        window.Update(new GameTime());
        Assert.Equal("3 / 4", window.SizeShown);

        Click(window.RemoveBox);
        Assert.Equal(1, removed);
    }

    //another player's box is read-only on the Recruit tab, and Join asks to join
    [Fact]
    public void AnotherPlayersBoxIsReadOnlyWithJoin()
    {
        var window = NewRecruitment();
        string? joined = null;
        window.JoinRequested += name => joined = name;

        window.ShowViewer("Sabrael", Info("Sabrael"));

        Assert.Equal(GroupRecruitMode.Viewer, window.Mode);
        Assert.False(window.NameField.Enabled);
        Assert.All(window.Wanted, box => Assert.False(box.Enabled));
        Assert.False(window.ListEnabled);
        Assert.False(window.RemoveBox.Visible);
        Assert.Equal("Join", window.Ok.Text);

        window.ClickTab(GroupRecruitmentWindowControl.LIST);
        Assert.Equal(GroupRecruitmentWindowControl.RECRUIT, window.ShownTab);

        Click(window.Ok);
        Assert.Equal("Sabrael", joined);

        //a new box of the player's own makes the fields editable again
        window.ShowNew();
        Assert.True(window.NameField.Enabled);
        Assert.True(window.ListEnabled);
    }

    //the List tab shows the members, the leader first, with K for the leader on the other rows
    [Fact]
    public void TheListTabShowsTheMembersWithKickForTheLeader()
    {
        var window = NewRecruitment();
        var shown = 0;
        string? kicked = null;
        window.ListShown += () => shown++;
        window.KickRequested += name => kicked = name;
        Group("Angelique", "Sabrael", "Kedian");

        window.ClickTab(GroupRecruitmentWindowControl.LIST);
        window.BindRowsNow();

        var rows = window.MemberRows.Where(row => row.Visible).ToList();
        Assert.Equal(1, shown);
        Assert.Equal(["Angelique", "Sabrael", "Kedian"], rows.Select(row => row.NameShown));
        Assert.Equal([true, false, false], rows.Select(row => row.LeaderShown));
        Assert.Equal([false, true, true], rows.Select(row => row.KickShown));
        Assert.All(window.Wanted, box => Assert.False(box.Visible));

        Click(rows[1].Kick);
        Assert.Equal("Sabrael", kicked);
    }

    [Fact]
    public void AMemberWhoDoesNotLeadHasNoKick()
    {
        var window = NewRecruitment();
        Group("Sabrael", "Angelique");

        window.ClickTab(GroupRecruitmentWindowControl.LIST);
        window.BindRowsNow();

        Assert.All(window.MemberRows.Where(row => row.Visible), row => Assert.False(row.KickShown));
    }

    [Fact]
    public void TheListTabSaysWhenThePlayerHasNoGroup()
    {
        var window = NewRecruitment();

        window.ClickTab(GroupRecruitmentWindowControl.LIST);
        window.BindRowsNow();

        Assert.True(window.EmptyShown);
    }

    [Fact]
    public void GroupRecruitmentIsAPanelWithNoButton()
    {
        Assert.Contains(HudWindows.GroupRecruitment, HudWindows.Unlisted);
        Assert.DoesNotContain(HudWindows.GroupRecruitment, HudWindows.All);
        Assert.Equal(HudPanelSize.Compact, HudWindows.GroupRecruitment.Panel);
    }

    private static void Click(Brigid.Controls.Generic.TextButton button)
    {
        button.OnMouseDown(new MouseDownEvent { Button = MouseButton.Left });
        button.OnClick(new ClickEvent { Button = MouseButton.Left });
    }
}
