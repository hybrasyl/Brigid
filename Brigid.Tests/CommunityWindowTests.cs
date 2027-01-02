using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Data.Models;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
using Xunit;
using WorldListModel = Brigid.ViewModel.WorldList;

namespace Brigid.Tests;

// BRIG-154: the Community window of the new HUD, with the Social tab: the status, the world list, the filters and the rows.
[Collection("FontEngine")]
public sealed class CommunityWindowTests : IDisposable
{
    private readonly WorldListModel Source = new();
    private readonly SocialLists Social = new();
    private readonly SelfProfile Profile = new();
    private readonly HudTooltip Tooltip = new() { PointerX = () => 0, PointerY = () => 0 };
    private readonly List<UIElement> Owned = [];

    public CommunityWindowTests() => FontEngine.Initialize(0);

    public void Dispose()
    {
        foreach (var owned in Owned)
            owned.Dispose();
    }

    private CommunityWindowControl NewWindow(bool hybrasyl = false)
    {
        var window = new CommunityWindowControl(Source, Tooltip, hybrasyl, () => "Self", Social, Profile);
        window.SetBounds(new Rectangle(0, 0, 298, 311));
        Owned.Add(window);

        return window;
    }

    private static WorldListEntry Entry(
        string name,
        BaseClass baseClass = BaseClass.Priest,
        bool master = false,
        int? level = null,
        string? species = null,
        string? location = null,
        string? title = null)
        => new(name, title, baseClass, master, false, WorldListColor.White, SocialStatus.Awake, level, species, location);

    private static List<CommunityRow> Rows(CommunityWindowControl window)
    {
        window.FindChild<VirtualizedListView<WorldListEntry, CommunityRow>>("list")!.BindRowsNow();

        return window.RowControls.Where(row => row.Visible).ToList();
    }

    [Fact]
    public void TheSocialTabShowsFirst_GuildIsNotBuiltAndConquestIsDisabled()
    {
        var window = NewWindow();

        Assert.Equal(CommunityWindowControl.SOCIAL, window.ShownTab);
        Assert.True(window.FindChild<UIPanel>("social")!.Visible);

        var tabs = window.FindChild<TabStrip>("tabs")!;
        Assert.False(tabs.IsTabEnabled(CommunityWindowControl.CONQUEST));

        tabs.FindChild<SelectableTab>("tab_1")!.OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.Equal(CommunityWindowControl.GUILD, window.ShownTab);
        Assert.False(window.FindChild<UIPanel>("social")!.Visible);
        Assert.Equal("Not yet implemented.", window.FindChild<UILabel>("page_text")!.Text);
    }

    [Fact]
    public void TheTabsAreInOrder_AndFillTheWidthOfTheWindow()
    {
        var tabs = NewWindow().FindChild<TabStrip>("tabs")!;

        Assert.Equal(["Social", "Guild", "Nation", "Conquest"], tabs.Children.OfType<SelectableTab>().Select(tab => tab.Children.OfType<UILabel>().Single().Text));
        Assert.Equal(298, tabs.Width);
    }

    //BRIG-253: Friends under Social, Family under Guild and Ignore under Nation
    [Theory]
    [InlineData("friends", "tab_0")]
    [InlineData("family", "tab_1")]
    [InlineData("ignore", "tab_2")]
    public void EachButtonOfTheSocialTab_IsInTheColumnOfTheTabAboveIt(string buttonName, string tabName)
    {
        var window = NewWindow();
        var social = window.FindChild<UIPanel>("social")!;
        var button = social.FindChild<TextButton>(buttonName)!;
        var tabs = window.FindChild<TabStrip>("tabs")!;
        var tab = tabs.FindChild<SelectableTab>(tabName)!;

        Assert.Equal((tabs.X + tab.X, tab.Width), (social.X + button.X, button.Width));
    }

    //the tab shows the nation alone, and asks for the profile, which can be old
    [Fact]
    public void TheNationTabShowsTheNationOfTheProfile_AndAsksForIt()
    {
        var window = NewWindow(hybrasyl: true);
        var asks = 0;
        window.ProfileRequested += () => asks++;
        var page = window.FindChild<NationPageControl>("nation")!;
        Assert.False(page.Visible);

        window.FindChild<TabStrip>("tabs")!.FindChild<SelectableTab>("tab_2")!.OnClick(new ClickEvent { Button = MouseButton.Left });
        Profile.Update("Priest", "", "", "", 4, "Mileth", []);

        Assert.Equal(1, asks);
        Assert.True(page.Visible);
        Assert.Equal("Mileth", page.NameShown);
        Assert.False(window.FindChild<UIPanel>("social")!.Visible);
        Assert.False(window.FindChild<UILabel>("page_text")!.Visible);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyHybrasylHasTheStandingAndHomeInnRows(bool hybrasyl)
    {
        var page = NewWindow(hybrasyl).FindChild<NationPageControl>("nation")!;

        Assert.Equal(hybrasyl, page.FindChild<HudBox>("standing") is not null);
        Assert.Equal(hybrasyl, page.FindChild<HudBox>("home_inn") is not null);
        Assert.NotNull(page.FindChild<HudBox>("emblem_box"));
    }

    //on a first login the profile comes before the file with the names of the nations
    [Fact]
    public void ANationNameThatComesAfterTheProfile_Shows()
    {
        var page = NewWindow().FindChild<NationPageControl>("nation")!;
        var changes = 0;
        Profile.Update("Priest", "", "", "", 4, "", []);
        Profile.Changed += () => changes++;
        Assert.Equal(string.Empty, page.NameShown);

        Profile.SetNationName("Mileth");
        Profile.SetNationName("Mileth");

        Assert.Equal("Mileth", page.NameShown);
        Assert.Equal(1, changes);
    }

    //a second click on the tab that shows asks for no other profile
    [Fact]
    public void AClickOnTheNationTabThatShows_AsksForNothing()
    {
        var window = NewWindow();
        var asks = 0;
        window.ProfileRequested += () => asks++;
        var tab = window.FindChild<TabStrip>("tabs")!.FindChild<SelectableTab>("tab_2")!;

        tab.OnClick(new ClickEvent { Button = MouseButton.Left });
        tab.OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.Equal(1, asks);
    }

    //the badge comes by the nation's number, again at each update, so art that could not be read shows later
    [Fact]
    public void TheEmblemAsksForTheBadgeOfTheNation()
    {
        List<byte> asked = [];
        var page = new NationPageControl(Profile, hybrasyl: true, id =>
        {
            asked.Add(id);

            return null;
        });
        Owned.Add(page);

        Profile.Update("Priest", "", "", "", 4, "Mileth", []);
        page.Update(new GameTime());
        page.Update(new GameTime());
        Assert.Equal([4, 4], asked);

        Profile.Clear();
        Assert.Equal(string.Empty, page.NameShown);
        page.Update(new GameTime());
        Assert.Equal(0, asked[^1]);
    }

    [Fact]
    public void TheListIsAskedForWhenTheWindowOpensAndWhenTheSocialTabShows()
    {
        var window = NewWindow();
        var asks = 0;
        window.ListRequested += () => asks++;

        window.ShowSocialTab();
        window.FindChild<TabStrip>("tabs")!.FindChild<SelectableTab>("tab_0")!
              .OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.Equal(2, asks);
    }

    [Theory]
    [InlineData(false, "Priest")]
    [InlineData(true, "Archon")]
    public void ARetailRowShowsTheClass(bool hybrasyl, string expected)
        => Assert.Equal(expected, WorldListRules.DetailText(Entry("Ana"), hybrasyl));

    [Fact]
    public void ARowShowsTheLevelSpeciesAndLocationThatTheServerSends()
        => Assert.Equal("71 Human Priest, Mileth", WorldListRules.DetailText(Entry("Foobar", level: 71, species: "Human", location: "Mileth"), false));

    [Fact]
    public void TheClassFilterAndMasterFilterTheList()
    {
        var window = NewWindow();
        Source.Update([Entry("Ana"), Entry("Bran", BaseClass.Warrior), Entry("Cara", BaseClass.Warrior, master: true)], 3);

        window.ClassPicker.SetSelected((int)CommunityClass.Warrior);
        window.ApplyFilter();
        Assert.Equal(["Bran", "Cara"], window.ShownEntries.Select(entry => entry.Name));

        window.ClassPicker.SetSelected((int)CommunityClass.Master);
        window.ApplyFilter();
        Assert.Equal(["Cara"], window.ShownEntries.Select(entry => entry.Name));

        window.ClearFilter();
        Assert.Equal(3, window.ShownEntries.Count);
        Assert.Equal(0, window.ClassPicker.SelectedIndex);
    }

    //retail sends no level, so the level fields are disabled; an entry with a level enables them, and the range filters
    [Fact]
    public void TheLevelRangeWorksOnlyWhenTheServerSendsLevels()
    {
        var window = NewWindow();
        Source.Update([Entry("Ana")], 1);
        Assert.False(window.LevelFieldsEnabled);

        Source.Update([Entry("Ana", level: 20), Entry("Bran", level: 45), Entry("Cara", level: 70)], 3);
        Assert.True(window.LevelFieldsEnabled);

        window.LowestLevel.Text = "40";
        window.HighestLevel.Text = "60";
        window.ApplyFilter();

        Assert.Equal(["Bran"], window.ShownEntries.Select(entry => entry.Name));
        Assert.Equal(new CommunityFilter(CommunityClass.All, 40, 60), window.Filter);
    }

    [Fact]
    public void AFamilyNameIsHotPinkAndAFriendIsLime()
    {
        var window = NewWindow();
        Source.Update([Entry("Ana"), Entry("Bran"), Entry("Cara")], 3);
        Social.SetFamily([new FamilyMember(FamilyRelation.Sibling, "ana")]);
        Social.SetFriends(["Bran"], []);

        var rows = Rows(window);

        //the colours come from the game palette, which the tests do not load, so the kind of each name is checked
        Assert.Equal(NameKind.Family, rows[0].Kind);
        Assert.Equal(NameKind.Friend, rows[1].Kind);
        Assert.Equal(NameKind.Other, rows[2].Kind);
        Assert.Equal(("Cara", "Priest"), (rows[2].NameShown, rows[2].DetailShown));
    }

    [Fact]
    public void ADoubleClickWhispersAndARightClickOpensThePlayerMenu()
    {
        var window = NewWindow();
        Source.Update([Entry("Ana")], 1);
        var row = Rows(window)[0];
        string? whisper = null;
        (string, int, int)? menu = null;
        window.WhisperRequested += name => whisper = name;
        window.PlayerMenuRequested += (name, x, y) => menu = (name, x, y);

        row.OnDoubleClick(new DoubleClickEvent { Button = MouseButton.Left });
        row.OnClick(new ClickEvent { Button = MouseButton.Right, ScreenX = 30, ScreenY = 40 });

        Assert.Equal("Ana", whisper);
        Assert.Equal(("Ana", 30, 40), menu);
    }

    //retail sends the title, which the row does not show; its tooltip does
    [Fact]
    public void TheTitleOfARowShowsInTheHudTooltip()
    {
        var window = NewWindow();
        Source.Update([Entry("Ana", title: "Priestess of Glioca"), Entry("Bran")], 2);
        var rows = Rows(window);

        rows[0].SetPointerOn(true);
        Assert.True(Tooltip.Visible);
        Assert.Equal(["Priestess of Glioca"], Tooltip.WrappedText);

        rows[0].SetPointerOn(false);
        rows[1].SetPointerOn(true);
        Assert.Empty(Tooltip.WrappedText);
    }

    //the list binds another entry to the row under a still pointer (a new list, a scroll): the tooltip follows the entry
    [Fact]
    public void TheTitleFollowsTheEntryOfTheRowUnderAStillPointer()
    {
        var window = NewWindow();
        Source.Update([Entry("Ana", title: "Priestess of Glioca")], 1);
        var row = Rows(window)[0];
        row.SetPointerOn(true);

        Source.Update([Entry("Bran", title: "Lord of Mileth")], 1);
        Rows(window);
        Tooltip.Update(new Microsoft.Xna.Framework.GameTime());

        Assert.Equal(["Lord of Mileth"], Tooltip.WrappedText);
    }

    [Fact]
    public void APickOfAStatusRaisesItAndShowStatusDoesNot()
    {
        var window = NewWindow();
        var picked = new List<SocialStatus>();
        window.StatusChanged += picked.Add;

        window.ShowStatus(SocialStatus.DoNotDisturb);
        Assert.Equal((int)SocialStatus.DoNotDisturb, window.StatusPicker.SelectedIndex);
        Assert.Empty(picked);

        Assert.Equal(ThemeRoles.StatusIcons, window.StatusPicker.IconRoles);

        //a pick in the open list: the third row is the third status
        UiClips.Lay(window);
        window.StatusPicker.Open();
        window.StatusPicker.OnClick(new ClickEvent
        {
            Button = MouseButton.Left,
            ScreenX = window.StatusPicker.ScreenX + 5,
            ScreenY = window.StatusPicker.ScreenY + 3 * MainHudLayout.COMMUNITY_STATUS_ROW + 2
        });

        Assert.Equal([(SocialStatus)2], picked);
    }

    //the player's own row opens no player menu: no whisper or group request to oneself
    [Fact]
    public void TheOwnRowOpensNoPlayerMenu()
    {
        var window = NewWindow();
        Source.Update([Entry("Self")], 1);
        var menus = 0;
        window.PlayerMenuRequested += (_, _, _) => menus++;

        Rows(window)[0].OnClick(new ClickEvent { Button = MouseButton.Right });

        Assert.Equal(0, menus);
    }

    //a disabled level field gives up the keys, and a press outside a focused field ends the typing
    [Fact]
    public void ALevelFieldEndsTheTyping()
    {
        var window = NewWindow();
        Source.Update([Entry("Ana", level: 20)], 1);
        UiClips.Lay(window);

        using var dispatcher = new InputDispatcher();
        window.LowestLevel.IsFocused = true;
        Assert.Same(window.LowestLevel, dispatcher.ExplicitFocus);
        dispatcher.EndTypingOnPressOutside(window.LowestLevel.ScreenX + 2, window.LowestLevel.ScreenY + 2);
        Assert.True(window.LowestLevel.IsFocused);

        dispatcher.EndTypingOnPressOutside(0, 300);
        Assert.False(window.LowestLevel.IsFocused);

        window.LowestLevel.IsFocused = true;
        Source.Update([Entry("Ana")], 1);
        Assert.False(window.LowestLevel.IsFocused);
    }

    [Theory]
    [InlineData(BaseClass.Priest, false, "Priest")]
    [InlineData(BaseClass.Priest, true, "Archon")]
    [InlineData(BaseClass.Monk, true, "Animist")]
    [InlineData(BaseClass.Warrior, true, "Warrior")]
    public void TheClassNamesFollowTheServer(BaseClass baseClass, bool hybrasyl, string expected)
        => Assert.Equal(expected, WorldListRules.ClassName(baseClass, hybrasyl));
}
