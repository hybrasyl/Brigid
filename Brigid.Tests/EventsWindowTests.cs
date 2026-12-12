using System.Reflection;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Controls.World.Popups.Profile;
using Brigid.Data.Models;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using DALib.Networking.Packets.Server;
using Microsoft.Xna.Framework;
using Xunit;

namespace Brigid.Tests;

// BRIG-211: the Events window of the new HUD, the rules of an event's state, the link between the Quest Log and Events
// on Hybrasyl, and the Quests button that opens Events on retail.
[Collection("FontEngine")]
public sealed class EventsWindowTests : IDisposable
{
    private readonly List<UIElement> Owned = [];

    public EventsWindowTests() => FontEngine.Initialize(0);

    public void Dispose()
    {
        foreach (var owned in Owned)
            owned.Dispose();
    }

    private static EventMetadataEntry Entry(string title, int page = 1, string id = "", string circles = "", string classes = "", string prereq = "")
        => new()
        {
            Title = title,
            Page = page,
            Id = id,
            QualifyingCircles = circles,
            QualifyingClasses = classes,
            PreRequisiteId = prereq
        };

    private static EventState Resolve(EventMetadataEntry entry, int level = 1, string[]? completed = null, BaseClass baseClass = BaseClass.Peasant, bool master = false)
        => EventList.Resolve(entry, new HashSet<string>(completed ?? [], StringComparer.OrdinalIgnoreCase), level, baseClass, master);

    private static PlayerAttributes AtLevel(byte level)
    {
        var attributes = new PlayerAttributes();
        attributes.Update(new AttributesPacket { Primary = new PrimaryAttributes { Level = level } });

        return attributes;
    }

    [Fact]
    public void AnEventIsCompletedByALegendMarkWithItsId()
    {
        Assert.Equal(EventState.Completed, Resolve(Entry("A", id: "mk1", circles: "5"), completed: ["MK1"]));
        Assert.Equal(EventState.Available, Resolve(Entry("A", id: "mk1")));
        Assert.Equal(EventState.Available, Resolve(Entry("A"), completed: [""]));

        var events = new EventList(new PlayerAttributes());
        events.SetMetadata([Entry("A")], ["", null, "mk1"], BaseClass.Peasant, false);
        Assert.Equal(["mk1"], events.Completed);
    }

    [Theory]
    [InlineData(1, false, 1)]
    [InlineData(10, false, 1)]
    [InlineData(11, false, 2)]
    [InlineData(41, false, 3)]
    [InlineData(71, false, 4)]
    [InlineData(99, false, 5)]
    [InlineData(5, true, 6)]
    public void TheCircleComesFromTheLevelOrTheMasterFlag(int level, bool master, int circle)
        => Assert.Equal(circle, EventList.CircleOf(level, master));

    [Fact]
    public void TheCircleTheClassAndThePrerequisiteDecideAvailability()
    {
        Assert.Equal(EventState.Unavailable, Resolve(Entry("A", circles: "2"), level: 5));
        Assert.Equal(EventState.Available, Resolve(Entry("A", circles: "12"), level: 5));
        Assert.Equal(EventState.Unavailable, Resolve(Entry("A", classes: "2"), baseClass: BaseClass.Warrior));
        Assert.Equal(EventState.Available, Resolve(Entry("A", classes: "2"), baseClass: BaseClass.Rogue));
        Assert.Equal(EventState.Unavailable, Resolve(Entry("A", prereq: "mk0")));
        Assert.Equal(EventState.Available, Resolve(Entry("A", prereq: "mk0"), completed: ["mk0"]));
    }

    [Fact]
    public void TheCircleLineAndTheArtFollowTheClassicTab()
    {
        Assert.Equal(("1 level range", "master"), (EventStateArt.CircleText(1), EventStateArt.CircleText(6)));
        Assert.Equal(
            (0, 1, 2),
            (EventStateArt.LegacyFrame(EventState.Completed), EventStateArt.LegacyFrame(EventState.Available), EventStateArt.LegacyFrame(EventState.Unavailable)));
        Assert.Equal(ThemeRoles.EventIcons, new[] { EventState.Completed, EventState.Available, EventState.Unavailable }.Select(EventStateArt.IconRole));
        Assert.All(ThemeRoles.EventIcons, role => Assert.True(BuiltInArt.Has(role), role));
    }

    //the classic row, the popup and the new window show one art: the role art, which clears the legacy frame
    [Fact]
    public void TheStateArtShowsTheRoleAndClearsTheLegacyFrame()
    {
        var icon = new RoleIcon();
        var legacy = new UIImage();
        Owned.Add(icon);
        Owned.Add(legacy);

        EventStateArt.Show(EventState.Unavailable, icon, legacy);

        Assert.Equal(ThemeRoles.IconEventUnavailable, icon.Role);
        Assert.Null(legacy.Texture);
    }

    private EventsWindowControl NewWindow(EventList events, bool listsEntries = true)
    {
        var window = new EventsWindowControl(events, listsEntries);
        window.SetBounds(new Rectangle(0, 0, 298, 311));
        Owned.Add(window);

        return window;
    }

    [Fact]
    public void TheWindowShowsTheSEventListAndFollowsIt()
    {
        var events = new EventList(AtLevel(1));
        var window = NewWindow(events);

        Assert.True(window.EmptyShown);

        events.SetMetadata([Entry("Find the cat", page: 1, id: "mk1"), Entry("Slay a dragon", page: 2, circles: "2")], ["mk1"], BaseClass.Peasant, false);
        window.BindRowsNow();

        Assert.False(window.EmptyShown);
        var rows = window.Rows.Where(row => row.Visible).OrderBy(row => row.Y).ToList();
        Assert.Equal(["- Circle 1", "Find the cat", "- Circle 2", "Slay a dragon"], rows.Select(row => row.TitleShown));
        Assert.Equal(
            ("Find the cat", "1 level range", ThemeRoles.IconEventCompleted, ThemeRoles.Text),
            (rows[1].TitleShown, rows[1].DetailShown, rows[1].IconShown, rows[1].TitleRole));
        Assert.Equal(("2 level range", ThemeRoles.IconEventUnavailable, ThemeRoles.TextDisabled), (rows[3].DetailShown, rows[3].IconShown, rows[3].TitleRole));
        Assert.Equal((null, "", ThemeRoles.TextTitle), (rows[0].IconShown, rows[0].DetailShown, rows[0].TitleRole));
        UiAssert.NamedTree(window);

        events.Clear();
        Assert.True(window.EmptyShown);
    }

    //Hybrasyl shows its world and seasonal events, never the SEvent list (Sabrael, 2026-12-09)
    [Fact]
    public void AHybrasylWindowNeverShowsTheSEventList()
    {
        var events = new EventList(new PlayerAttributes());
        events.SetMetadata([Entry("Find the cat")], [], BaseClass.Peasant, false);
        var window = NewWindow(events, listsEntries: false);

        Assert.True(window.EmptyShown);
        Assert.Empty(window.RowsShown);
    }

    //a level-up that changes the circle changes the states; a level-up in the same circle changes nothing
    [Fact]
    public void ALevelUpIntoANewCircleRefreshesTheRows()
    {
        var attributes = AtLevel(9);
        var events = new EventList(attributes);
        var window = NewWindow(events);
        events.SetMetadata([Entry("Slay a dragon", circles: "2")], [], BaseClass.Peasant, false);
        var changes = 0;
        events.Changed += () => changes++;

        attributes.Update(new AttributesPacket { Primary = new PrimaryAttributes { Level = 10 } });
        Assert.Equal((0, EventState.Unavailable), (changes, window.EventsShown.Single().State));

        attributes.Update(new AttributesPacket { Primary = new PrimaryAttributes { Level = 11 } });
        Assert.Equal((1, EventState.Available), (changes, window.EventsShown.Single().State));
    }

    [Fact]
    public void AClickOnARowRaisesItsRow()
    {
        var events = new EventList(new PlayerAttributes());
        events.SetMetadata([Entry("Find the cat")], [], BaseClass.Peasant, false);
        var window = NewWindow(events);
        window.BindRowsNow();
        (string Title, EventState State)? clicked = null;
        window.RowClicked += (entry, state) => clicked = (entry.Title, state);

        window.Rows.Single(row => row.TitleShown == "Find the cat").OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.Equal(("Find the cat", EventState.Available), clicked);
    }

    //a header for each circle, in circle order and the order of the files in each circle; a click on a header folds its
    //events and raises no row, and a second click shows them again. Each page from the first Master page is in the one
    //Master circle
    [Fact]
    public void ACircleHeaderFoldsItsEvents()
    {
        var events = new EventList(new PlayerAttributes());
        events.SetMetadata([Entry("B", page: 2), Entry("A1", page: 1), Entry("M", page: 6), Entry("A2", page: 1), Entry("M2", page: 8)], [], BaseClass.Peasant, false);
        var window = NewWindow(events);
        window.BindRowsNow();
        var clicks = 0;
        window.RowClicked += (_, _) => clicks++;

        string[] Titles() => [.. window.RowsShown.Select(row => row.IsHeader ? $"[{row.Circle}{(row.Folded ? "+" : "")}]" : row.Entry.Title)];

        Assert.Equal(["[1]", "A1", "A2", "[2]", "B", "[6]", "M", "M2"], Titles());

        window.Rows.Single(row => row.TitleShown == "- Circle 1").OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.Equal(["[1+]", "[2]", "B", "[6]", "M", "M2"], Titles());
        Assert.Equal(0, clicks);
        window.BindRowsNow();
        Assert.Contains(window.Rows, row => row.Visible && row.TitleShown == "+ Circle 1");
        Assert.Contains(window.Rows, row => row.Visible && row.TitleShown == "- Master");

        window.ToggleFold(1);
        window.ToggleFold(6);

        Assert.Equal(["[1]", "A1", "A2", "[2]", "B", "[6+]"], Titles());
    }

    [Fact]
    public void TheDetailsShowTheStateArt()
    {
        var details = new EventMetadataDetailsControl();
        Owned.Add(details);

        details.SetStateIcon(EventState.Completed);

        Assert.Equal(ThemeRoles.IconEventCompleted, details.StateIconShown);
    }

    private MainHudControl NewHud()
    {
        var hud = new MainHudControl(DispatchProxy.Create<IWorldHud, MainHudControlTests.RecordingHud>(), attributes: new PlayerAttributes(), chat: new Chat());
        Owned.Add(hud);

        return hud;
    }

    private static IconButton Button(MainHudControl hud, string id) => hud.FindChild<UIPanel>("window_buttons")!.FindChild<IconButton>(id)!;

    private static void Click(ButtonBase button) => button.OnClick(new ClickEvent { Button = MouseButton.Left });

    //retail has no quest log: the Quests button opens Events, shows selected while it is open, and says Events
    [Fact]
    public void OnRetailTheQuestsButtonOpensEvents()
    {
        var hud = NewHud();
        var quests = Button(hud, "quests");
        hud.Windows.ButtonOpens(HudWindows.Quests, HudWindows.Events);

        Click(quests);

        Assert.True(hud.Windows.PanelFor(HudWindows.Events).Visible);
        Assert.False(hud.Windows.PanelFor(HudWindows.Quests).Visible);
        Assert.True(quests.IsSelected);

        quests.OnMouseEnter();
        Assert.Contains("Events", hud.FindChild<HudTooltip>("hud_tooltip")!.WrappedText);
        quests.OnMouseLeave();

        Click(quests);
        Assert.False(hud.Windows.PanelFor(HudWindows.Events).Visible);
        Assert.False(quests.IsSelected);
    }

    //on Hybrasyl the Quest Log and Events change places through their title buttons, and the Quests button stands for both
    [Fact]
    public void OnHybrasylTheQuestLogAndEventsLinkInOnePlace()
    {
        var hud = NewHud();
        var quests = Button(hud, "quests");
        hud.Windows.LinkPanels(HudWindows.Quests, HudWindows.Events);
        var toEvents = hud.Windows.PanelFor(HudWindows.Quests).FindChild<TextButton>("events")!;
        var toQuests = hud.Windows.PanelFor(HudWindows.Events).FindChild<TextButton>("quests")!;
        Assert.Equal((MainHudLayout.TITLE_LINK_WIDTH, MainHudLayout.TITLE_LINK_WIDTH), (toEvents.Width, toQuests.Width));

        Click(quests);
        Assert.Equal((true, false), (hud.Windows.PanelFor(HudWindows.Quests).Visible, hud.Windows.PanelFor(HudWindows.Events).Visible));

        Click(toEvents);

        Assert.False(hud.Windows.PanelFor(HudWindows.Quests).Visible);
        Assert.True(hud.Windows.PanelFor(HudWindows.Events).Visible);
        Assert.True(quests.IsSelected);

        Click(toQuests);
        Assert.Equal((true, false), (hud.Windows.PanelFor(HudWindows.Quests).Visible, hud.Windows.PanelFor(HudWindows.Events).Visible));

        Click(toEvents);
        Click(quests);
        Assert.Equal((false, false), (hud.Windows.PanelFor(HudWindows.Quests).Visible, hud.Windows.PanelFor(HudWindows.Events).Visible));
        Assert.False(quests.IsSelected);
    }

    //the switch keeps the place: a close and an open would move the left panel to the right and open Events on the left
    [Fact]
    public void ASwitchKeepsThePlaceOfThePanel()
    {
        var hud = NewHud();
        hud.Windows.Open(HudWindows.Quests);
        hud.Windows.Open(HudWindows.Community);

        hud.Windows.Switch(HudWindows.Quests, HudWindows.Events);

        Assert.False(hud.Windows.PanelFor(HudWindows.Quests).Visible);
        Assert.Equal(MainHudLayout.CompactRight, hud.Windows.PanelFor(HudWindows.Events).Bounds);
        Assert.Equal(MainHudLayout.CompactLeft, hud.Windows.PanelFor(HudWindows.Community).Bounds);
    }

    //the Quest Log and Events are compact, so both can be open: the Quests button closes both
    [Fact]
    public void TheButtonClosesEachOpenWindowThatItReaches()
    {
        var hud = NewHud();
        var quests = Button(hud, "quests");
        hud.Windows.LinkPanels(HudWindows.Quests, HudWindows.Events);
        hud.Windows.Open(HudWindows.Quests);
        hud.Windows.Open(HudWindows.Events);

        Click(quests);

        Assert.Equal((false, false), (hud.Windows.PanelFor(HudWindows.Quests).Visible, hud.Windows.PanelFor(HudWindows.Events).Visible));
        Assert.False(quests.IsSelected);
    }

    [Fact]
    public void AButtonReachesOnlyPanelWindowsAndOnlyAWindowWithAButtonHasOne()
    {
        var hud = NewHud();

        Assert.Throws<ArgumentException>(() => hud.Windows.ButtonOpens(HudWindows.Events, HudWindows.Quests));
        Assert.Throws<ArgumentException>(() => hud.Windows.ButtonOpens(HudWindows.Quests));
        Assert.Throws<ArgumentException>(() => hud.Windows.ButtonOpens(HudWindows.Quests, HudWindows.Menu));
    }

    [Fact]
    public void OnlyAPanelWithNoButtonLinksToAWindowButton()
    {
        var hud = NewHud();

        Assert.Throws<ArgumentException>(() => hud.Windows.LinkPanels(HudWindows.Quests, HudWindows.Community));
        Assert.Throws<ArgumentException>(() => hud.Windows.LinkPanels(HudWindows.Events, HudWindows.Legend));
    }

    [Fact]
    public void AWordTitleButtonHasItsWidthAtTheRightEnd()
    {
        var panel = new HudPanel(HudWindows.Quests);
        Owned.Add(panel);
        var swap = panel.FindChild<IconButton>("swap_sides")!;

        var events = panel.AddTitleTextButton("events", "Events", ButtonTooltip.Text("Events"), width: MainHudLayout.TITLE_LINK_WIDTH);

        Assert.Equal((MainHudLayout.TITLE_LINK_WIDTH, HudPanel.TITLE_BUTTON_SIZE), (events.Width, events.Height));
        Assert.True(events.X + events.Width < swap.X);
        Assert.Equal(swap.Y, events.Y);
    }

    //the self profile can come before the metadata sync ends: the entries are set again from the new files, and the facts
    //of the self profile stay
    [Fact]
    public void NewEntriesKeepTheFactsOfTheSelfProfile()
    {
        var events = new EventList(AtLevel(99));
        events.SetMetadata([Entry("Old")], ["mk1"], BaseClass.Warrior, master: true);
        var changes = 0;
        events.Changed += () => changes++;

        events.SetEntries([Entry("Find the cat", id: "mk1"), Entry("Master", circles: "6")]);

        Assert.Equal(1, changes);
        Assert.Equal(["Find the cat", "Master"], events.Entries.Select(entry => entry.Title));
        Assert.Equal(EventState.Completed, events.StateOf(events.Entries[0]));
        Assert.Equal(EventState.Available, events.StateOf(events.Entries[1]));
    }
}
