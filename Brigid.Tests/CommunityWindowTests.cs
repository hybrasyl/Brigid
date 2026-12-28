using Brigid.Controls.Components;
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
        var window = new CommunityWindowControl(Source, Tooltip, hybrasyl, () => "Self", Social);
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

        var tabs = window.FindChild<Brigid.Controls.Generic.TabStrip>("tabs")!;
        Assert.False(tabs.IsTabEnabled(CommunityWindowControl.CONQUEST));

        tabs.FindChild<Brigid.Controls.Generic.SelectableTab>("tab_1")!.OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.Equal(CommunityWindowControl.GUILD, window.ShownTab);
        Assert.False(window.FindChild<UIPanel>("social")!.Visible);
        Assert.Equal("Not yet implemented.", window.FindChild<UILabel>("page_text")!.Text);
    }

    [Fact]
    public void TheListIsAskedForWhenTheWindowOpensAndWhenTheSocialTabShows()
    {
        var window = NewWindow();
        var asks = 0;
        window.ListRequested += () => asks++;

        window.ShowSocialTab();
        window.FindChild<Brigid.Controls.Generic.TabStrip>("tabs")!.FindChild<Brigid.Controls.Generic.SelectableTab>("tab_0")!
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
