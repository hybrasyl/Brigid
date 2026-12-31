#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Retail;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Controls.World.Popups.Profile;
using Brigid.Data.Models;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using DALib.Networking.Packets.Server;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Xunit;
using static Brigid.Tests.TestIcons;
using SocialStatus = Chaos.DarkAges.Definitions.SocialStatus;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-156 E4: the status book of the retail layouts and the book of another player. Each part is at its place in the
///     wireframe, the book follows the state objects, and each action of the player raises its event.
/// </summary>
[Collection("FontEngine")]
public sealed class StatusBookTests : IDisposable
{
    private static readonly LegendMarkEntry Mark = new("Defeated the Great Dragon", Color.White, 3, "dragon");

    private readonly Equipment Items = new();
    private readonly SelfProfile Profile = new();
    private readonly PlayerAttributes Attributes = new();
    private readonly EventList Events;
    private readonly SkillBook Skills = new();
    private readonly SpellBook Spells = new();
    private readonly HashSet<string> Known = ["Assail"];
    private int IconReads;
    private readonly StatusBookControl Book;
    private readonly OtherProfileBook Other;

    public StatusBookTests()
    {
        FontEngine.Initialize(0);
        Events = new EventList(Attributes);

        Book = new StatusBookControl(
            new StatusBookSources(Items, Profile, Attributes, Events, Skills, Spells)
            {
                ItemIcon = (sprite, color) =>
                {
                    IconReads++;

                    return FakeIcon(sprite, color);
                },
                NationBadge = _ => null,
                MarkIcon = _ => null,
                AbilityState = entry => Known.Contains(entry.Name) ? AbilityIconState.Known : AbilityIconState.Locked,
                AbilityIcon = (_, _) => null
            });
        Other = new OtherProfileBook(FakeIcon, _ => null, _ => null);
    }

    public void Dispose()
    {
        Book.Dispose();
        Other.Dispose();
    }

    private static void Click(UIElement element)
    {
        element.OnMouseDown(new MouseDownEvent { Button = MouseButton.Left });
        element.OnClick(new ClickEvent { Button = MouseButton.Left });
    }

    private static EquipmentSlotControl SlotOf(StatusBookEquipPage page, EquipmentSlot slot) => page.SlotControls.Single(control => control.Spec.Wire == slot);

    private static InspectProfile Player(string name = "Ana", bool groupOpen = true, params InspectItem[] items)
        => new(7, name, "Priest", "", "Order of Light", "Member", "Mileth", "Healer", null, "I heal.", items, [Mark], groupOpen, 1, SocialStatus.DoNotDisturb);

    private static AbilityMetadataEntry Spell(string name, int level = 1) => new() { Name = name, IsSpell = true, Level = level };

    private static EventMetadataEntry Event(string title, int page) => new() { Title = title, Page = page };

    // ── layout ──

    [Fact]
    public void EveryChildHasAUniqueName()
    {
        UiAssert.NamedTree(Book);
        UiAssert.NamedTree(Other);
    }

    [Fact]
    public void TheWindowAndItsPartsAreAtThePlacesOfTheWireframe()
    {
        Assert.Equal(new Rectangle(3, 3, 616, 308), Book.Bounds);
        Assert.Equal(new Rectangle(596, 5, 15, 15), Book.CloseButton.Bounds with { Width = 15, Height = 15 });

        var page = Book.Equip;
        Assert.Equal(new Rectangle(6, 20, 546, 283), page.Bounds);
        Assert.Equal(new Rectangle(104, 6, 32, 32), SlotOf(page, EquipmentSlot.Helmet).Bounds);
        Assert.Equal(new Rectangle(38, 94, 32, 32), SlotOf(page, EquipmentSlot.Weapon).Bounds);
        Assert.Equal(new Rectangle(248, 189, 298, 93), page.ProfileText.Bounds);
    }

    [Fact]
    public void TheSlotsOfBothBooksShowEachWireSlotOnceAndDoNotOverlap()
    {
        var wire = EquipmentSlots.All.Where(spec => spec.Wire is not null).Select(spec => spec.Wire!.Value).ToHashSet();

        foreach (var page in new[] { Book.Equip, Other.Equip })
        {
            Assert.Equal(wire, page.SlotControls.Select(slot => slot.Spec.Wire!.Value).ToHashSet());
            UiAssert.NoOverlap(page.SlotControls.Select(slot => (slot.Name, slot.Bounds)));
            Assert.All(page.SlotControls, slot => Assert.True(new Rectangle(0, 0, page.Width, page.Height).Contains(slot.Bounds), slot.Name));
        }

        Assert.Equal(
            SlotOf(Book.Equip, EquipmentSlot.Boots).Y + StatusBookLayout.OTHER_SLOTS_DOWN,
            SlotOf(Other.Equip, EquipmentSlot.Boots).Y);
    }

    [Fact]
    public void ThePartsOfTheFamilyPageDoNotOverlap()
        => UiAssert.NoOverlap(
            StatusBookLayout.FamilyFields.Append(StatusBookLayout.FamilySelf)
                            .Append(StatusBookLayout.FamilySpouse)
                            .Concat(
                                new[] { 0, 1, 2, 5 }.Select(i => StatusBookLayout.CaptionOver(StatusBookLayout.FamilyFields[i])))
                            .Append(StatusBookLayout.CaptionOver(StatusBookLayout.FamilySelf))
                            .Append(StatusBookLayout.CaptionOver(StatusBookLayout.FamilySpouse)));

    [Fact]
    public void EachPageStaysInTheBookAndClearOfTheTabs()
    {
        var tabs = Book.FindChild<TabStrip>("tabs")!;

        foreach (var page in new UIElement[] { Book.Equip, Book.Legend, Book.Skills, Book.Events, Book.FamilyPage, Book.FindChild<UILabel>("album")! })
        {
            Assert.True(new Rectangle(0, 0, Book.Width, Book.Height).Contains(page.Bounds), page.Name);
            Assert.False(page.Bounds.Intersects(tabs.Bounds), page.Name);
        }
    }

    // ── the book ──

    [Fact]
    public void EachTabShowsItsPageOnly()
    {
        UIElement[] pages = [Book.Equip, Book.Legend, Book.Skills, Book.Events, Book.FindChild<UILabel>("album")!, Book.FamilyPage];
        StatusBookTab[] tabs = [StatusBookTab.Equipment, StatusBookTab.Legend, StatusBookTab.Skills, StatusBookTab.Events, StatusBookTab.Album, StatusBookTab.Family];
        var strip = Book.FindChild<TabStrip>("tabs")!;

        for (var i = 0; i < tabs.Length; i++)
        {
            Click(strip.FindChild<SelectableTab>($"tab_{i}")!);

            Assert.Equal(tabs[i], Book.ActiveTab);
            Assert.Equal([pages[i]], pages.Where(page => page.Visible));
        }
    }

    [Fact]
    public void AnotherPlayersBookHasOnlyEquipAndLegend()
    {
        Other.SwitchTab(StatusBookTab.Family);
        Assert.Equal(StatusBookTab.Equipment, Other.ActiveTab);

        Other.SwitchTab(StatusBookTab.Legend);
        Assert.Equal(StatusBookTab.Legend, Other.ActiveTab);
        Assert.Equal(2, Other.FindChild<TabStrip>("tabs")!.Children.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void XAndEscapeCloseTheBookOnce(bool escape)
    {
        var closed = 0;
        Book.Closed += () => closed++;
        Book.Close();
        Assert.Equal(0, closed);

        Book.Show();

        if (escape)
        {
            var key = new KeyDownEvent { Key = Keys.Escape };
            Book.OnKeyDown(key);
            Assert.True(key.Handled);
        } else
            Click(Book.CloseButton);

        Assert.False(Book.Visible);
        Book.Close();
        Assert.Equal(1, closed);
    }

    // ── equip ──

    [Fact]
    public void TheEquipPageFollowsTheState()
    {
        Book.Show();
        Items.SetSlot(EquipmentSlot.Weapon, 12, DisplayColor.Default, "Dirk", 100, 40);
        Profile.SetName("Bran");
        Profile.Update("Rogue", "Thieves", "Boss", "Sly", 4, "Rucesion", [Mark]);
        Profile.SetProfileText("Hide.");
        Attributes.Update(new AttributesPacket { Primary = new PrimaryAttributes { Str = 3, Int = 4, Wis = 5, Con = 6, Dex = 7 } });
        Book.ShowStatus(SocialStatus.NeedGroup);

        var page = Book.Equip;
        Assert.NotNull(SlotOf(page, EquipmentSlot.Weapon).Icon);
        Assert.Equal(["Bran", "Rogue", "Thieves", "Boss", "Sly"], StatusBookEquipPage.Fields.Select(page.FieldShown));
        Assert.Equal("Rucesion", page.NationShown);
        Assert.Equal("Hide.", page.ProfileText.Text);
        Assert.Equal(["3", "5", "7", "4", "6"], new[] { "STR", "WIS", "DEX", "INT", "CON" }.Select(page.StatShown));
        Assert.Equal([Mark], Book.Legend.Marks);
        Assert.Equal("Bran", Book.FamilyPage.SelfShown);

        Items.ClearSlot(EquipmentSlot.Weapon);
        Assert.Null(SlotOf(page, EquipmentSlot.Weapon).Icon);

        Items.SetSlot(EquipmentSlot.Weapon, 12, DisplayColor.Default, "Dirk", 100, 40);
        Items.Clear();
        Assert.Null(SlotOf(page, EquipmentSlot.Weapon).Icon);
    }

    [Fact]
    public void ADoubleClickTakesAnItemOffAndADropPutsOneOn()
    {
        Book.Show();
        List<EquipmentSlot> off = [];
        List<byte> on = [];
        Book.UnequipRequested += off.Add;
        Book.EquipRequested += on.Add;
        Items.SetSlot(EquipmentSlot.Weapon, 12, DisplayColor.Default, "Dirk", 100, 40);

        SlotOf(Book.Equip, EquipmentSlot.Weapon).OnDoubleClick(new DoubleClickEvent { Button = MouseButton.Left });
        var drop = new DragDropEvent { Payload = new ItemDragPayload(7, null) };
        SlotOf(Book.Equip, EquipmentSlot.Helmet).OnDragDrop(drop);

        Assert.Equal([EquipmentSlot.Weapon], off);
        Assert.Equal([(byte)7], on);
        Assert.True(drop.Handled);
    }

    [Fact]
    public void ASlotShowsItsItemOrItsNameInTheTooltip()
    {
        Items.SetSlot(EquipmentSlot.Weapon, 12, DisplayColor.Default, "Dirk", 100, 40);

        SlotOf(Book.Equip, EquipmentSlot.Weapon).OnMouseEnter();
        Assert.Contains(Book.TooltipLinesShown, line => line.Text.Contains("Dirk"));
        SlotOf(Book.Equip, EquipmentSlot.Weapon).OnMouseLeave();
        Assert.Empty(Book.TooltipLinesShown);

        var helmet = SlotOf(Book.Equip, EquipmentSlot.Helmet);
        helmet.OnMouseEnter();
        Assert.Contains(Book.TooltipLinesShown, line => line.Text.Contains(helmet.Spec.Name));
    }

    [Fact]
    public void TheProfileTextOfThePlayerOnlyOpensTheEditor()
    {
        var asked = 0;
        Book.ProfileTextRequested += () => asked++;

        Click(Book.Equip.ProfileText);
        Click(Other.Equip.ProfileText);

        Assert.Equal(1, asked);
    }

    //the editor takes exactly the text that the book shows
    [Fact]
    public void TheEditorTakesTheHeightOfTheBoxThatOpensIt()
    {
        using var editor = new SelfProfileTextEditorControl();
        var box = editor.FindChild<UITextBox>("text")!;
        var small = editor.Height;

        editor.Show("Hide.", StatusBookLayout.ProfileText.Height);

        Assert.Equal((Book.Equip.ProfileText.Width, Book.Equip.ProfileText.Height), (box.Width, box.Height));
        Assert.Equal(small + StatusBookLayout.ProfileText.Height - 66, editor.Height);
        editor.Hide();

        editor.Show("Hide.");
        Assert.Equal((66, small), (box.Height, editor.Height));
        editor.Hide();
    }

    [Fact]
    public void GTogglesTheGroupAndSaysWhetherItIsOpen()
    {
        var toggles = 0;
        Book.GroupToggled += () => toggles++;

        Click(Book.GroupButton);
        Assert.Equal(1, toggles);

        Book.GroupButton.OnMouseEnter();
        Assert.Equal("Group closed", Assert.Single(Book.TooltipLinesShown).Text);
        Book.GroupButton.OnMouseLeave();

        Book.SetGroupOpen(true);
        Book.GroupButton.OnMouseEnter();
        Assert.Equal("Group open", Assert.Single(Book.TooltipLinesShown).Text);
    }

    //a pack that could not be read when the item came gives its art at the next open (BRIG-227)
    [Fact]
    public void EachOpenAsksForTheItemIconsAgain()
    {
        Items.SetSlot(EquipmentSlot.Weapon, 12, DisplayColor.Default, "Dirk", 100, 40);
        var reads = IconReads;

        Book.Show();
        Book.Close();
        Book.Show();

        Assert.Equal(reads + 2, IconReads);
    }

    // ── skills and events ──

    [Theory]
    [InlineData("spell")]
    [InlineData("skill")]
    [InlineData("level")]
    public void AnOpenSkillsPageFollowsTheBooksAndTheAttributes(string change)
    {
        Book.ShowAbilities(new AbilityMetadata([], [Spell("Ioc", 11)]));
        string Detail() => Book.Skills.Spells.Rows.Single(row => row.Visible).DetailShown;
        Assert.Equal("Level 11", Detail());

        Known.Add("Ioc");
        Assert.Equal("Level 11", Detail());

        switch (change)
        {
            case "spell":
                Spells.Clear();

                break;
            case "skill":
                Skills.Clear();

                break;
            default:
                Attributes.Update(new AttributesPacket { Primary = new PrimaryAttributes { Level = 11 } });

                break;
        }

        Assert.Equal("Learned", Detail());
    }

    [Fact]
    public void TheSkillsPageShowsTheAbilitiesOfTheClassWithTheirStates()
    {
        AbilityMetadataEntry? asked = null;
        Book.AbilityDetailsRequested += entry => asked = entry;
        var assail = new AbilityMetadataEntry { Name = "Assail", IsSpell = false };

        Book.ShowAbilities(new AbilityMetadata([assail], [Spell("Ioc", 11), Spell("Srad", 41)]));

        Assert.Equal([("Ioc", "Level 11"), ("Srad", "Level 41")], Book.Skills.Spells.Rows.Where(row => row.Visible).Select(row => (row.NameShown, row.DetailShown)));
        var row = Book.Skills.Skills.Rows.Single(row => row.Visible);
        Assert.Equal(("Assail", "Learned"), (row.NameShown, row.DetailShown));

        Click(row);
        Assert.Same(assail, asked);

        Book.ShowAbilities(null);
        Assert.Empty(Book.Skills.Spells.Entries);
        Assert.Empty(Book.Skills.Skills.Entries);
    }

    [Theory]
    [InlineData(false, 0, "Level 30")]
    [InlineData(false, 12, "Ability 12")]
    [InlineData(true, 0, "Master")]
    public void AnAbilityShowsWhatThePlayerNeedsForIt(bool master, int ability, string expected)
        => Assert.Equal(
            expected,
            StatusBookSkillsPage.DetailOf(Spell("Ioc", 30) with { RequiresMaster = master, AbilityLevel = ability }, AbilityIconState.Locked));

    [Fact]
    public void TheEventsPageShowsTwoCirclesAndStepsThroughThem()
    {
        Events.SetMetadata([Event("First", 1), Event("Second", 2), Event("Fifth", 5), Event("Late", 9)], [], BaseClass.Peasant, false);
        var page = Book.Events;
        List<string> shown = [];
        Book.EventDetailsRequested += (entry, _) => shown.Add(entry.Title);

        Assert.Equal(["First"], page.Lists[0].Entries.Select(entry => entry.Title));
        Assert.Equal(["Second"], page.Lists[1].Entries.Select(entry => entry.Title));
        Assert.False(page.Previous.Enabled);

        Click(page.Next);
        Click(page.Next);

        Assert.Equal(2, page.PageShown);
        Assert.Equal(["Fifth"], page.Lists[0].Entries.Select(entry => entry.Title));
        //every page from the first Master page is in the one Master circle
        Assert.Equal(["Late"], page.Lists[1].Entries.Select(entry => entry.Title));
        Assert.False(page.Next.Enabled);

        Click(page.Lists[1].Rows.Single(row => row.Visible));
        Assert.Equal(["Late"], shown);
    }

    // ── family ──

    [Fact]
    public void TheFamilyFieldsKeepTheirPlaces()
    {
        var family = new FamilyList
        {
            Mother = "a", Father = "b", Son1 = "c", Son2 = "d", Brother1 = "e",
            Brother2 = "f", Brother3 = "g", Brother4 = "h", Brother5 = "i", Brother6 = "j"
        };

        Book.Family = family;
        Book.ShowSpouse("Ciara");

        Assert.Equal(["a", "b", "c", "d", "e", "f", "g", "h", "i", "j"], Book.FamilyPage.Boxes.Select(box => box.Text));
        Assert.Equal(SocialLists.FromLegacy(family), SocialLists.FromLegacy(Book.Family));
        Assert.Equal("Ciara", Book.FamilyPage.SpouseShown);

        Book.ShowSpouse(null);
        Assert.Equal("", Book.FamilyPage.SpouseShown);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACloseAndAnotherTabEndTheTypingInAFamilyField(bool close)
    {
        Book.Show();
        Book.SwitchTab(StatusBookTab.Family);
        var box = Book.FamilyPage.Boxes[0];
        box.IsFocused = true;

        if (close)
            Book.Close();
        else
            Book.SwitchTab(StatusBookTab.Legend);

        Assert.False(box.IsFocused);
    }

    //the state changes at each hit in a fight, so a closed book does no work for it
    [Fact]
    public void AClosedBookReadsItsSourcesAtTheNextOpen()
    {
        Items.SetSlot(EquipmentSlot.Weapon, 12, DisplayColor.Default, "Dirk", 100, 40);
        Attributes.Update(new AttributesPacket { Primary = new PrimaryAttributes { Str = 3 } });
        Profile.SetName("Bran");
        Assert.Equal(0, IconReads);

        Book.Show();

        Assert.NotNull(SlotOf(Book.Equip, EquipmentSlot.Weapon).Icon);
        Assert.Equal(("3", "Bran"), (Book.Equip.StatShown("STR"), Book.Equip.FieldShown("Name")));
    }

    // ── another player ──

    [Fact]
    public void AnotherPlayersBookForgetsTheProfileAtItsClose()
    {
        Other.Show(Player(), null);
        Assert.NotNull(Other.Profile);

        Other.Close();

        Assert.Null(Other.Profile);
    }

    [Fact]
    public void AnotherPlayersBookShowsTheProfileAndReplacesTheLastOne()
    {
        Other.Show(Player("Ana", true, new InspectItem(EquipmentSlot.Weapon, 12, DisplayColor.Default)), null);
        Other.SwitchTab(StatusBookTab.Legend);

        Assert.Equal("Ana", Other.TitleShown);
        Assert.Equal(["Ana", "Priest", "Order of Light", "Member", "Healer"], StatusBookEquipPage.Fields.Select(Other.Equip.FieldShown));
        Assert.Equal("Mileth", Other.Equip.NationShown);
        Assert.Equal("I heal.", Other.Equip.ProfileText.Text);
        Assert.Equal([Mark], Other.MarksShown);
        Assert.NotNull(SlotOf(Other.Equip, EquipmentSlot.Weapon).Icon);

        Other.Show(Player("Bran") with { LegendMarks = [] }, null);

        Assert.True(Other.Visible);
        Assert.Equal(StatusBookTab.Equipment, Other.ActiveTab);
        Assert.Equal("Bran", Other.TitleShown);
        Assert.Null(SlotOf(Other.Equip, EquipmentSlot.Weapon).Icon);
        Assert.Empty(Other.MarksShown);
    }

    [Fact]
    public void AnotherPlayersSlotsAreReadOnlyAndShowNoTooltip()
    {
        Other.Show(Player("Ana", true, new InspectItem(EquipmentSlot.Weapon, 12, DisplayColor.Default)), null);
        var weapon = SlotOf(Other.Equip, EquipmentSlot.Weapon);
        var start = new DragStartEvent { Button = MouseButton.Left };
        var unequips = 0;
        Other.Equip.UnequipRequested += _ => unequips++;

        weapon.OnDragStart(start);
        weapon.OnDoubleClick(new DoubleClickEvent { Button = MouseButton.Left });
        weapon.OnMouseEnter();

        Assert.Null(start.Payload);
        Assert.Equal(0, unequips);
        Assert.Empty(Other.TooltipLinesShown);
    }

    [Fact]
    public void GAsksToJoinAnOpenGroupOnly()
    {
        List<string> asked = [];
        Other.GroupRequested += asked.Add;

        Other.Show(Player("Ana", false), null);
        Click(Other.GroupButton);
        Assert.Empty(asked);

        Other.Show(Player("Bran"), null);
        Click(Other.GroupButton);
        Assert.Equal(["Bran"], asked);
    }

    [Fact]
    public void TheProfilePacketGivesTheNationAndTheStatus()
    {
        var profile = InspectProfile.From(new ProfilePacket { Name = "Ana", NationFlag = 3, SocialStatus = (DALib.Networking.Packets.Server.SocialStatus)(byte)SocialStatus.DoNotDisturb }, "Mileth", []);

        Assert.Equal(((byte)3, SocialStatus.DoNotDisturb), (profile.NationId, profile.Status));
    }

    // ── the inventory tab ──

    [Fact]
    public void AnEquippedItemDroppedOnTheInventoryTabComesOff()
    {
        using var inventory = new RetailInventoryTab(new Inventory(), FakeIcon);
        List<EquipmentSlot> off = [];
        inventory.UnequipRequested += off.Add;

        var equipped = new DragDropEvent { Payload = new EquipmentDragPayload(EquipmentSlot.Helmet, null) };
        inventory.OnDragDrop(equipped);
        var ability = new DragDropEvent { Payload = new AbilityDragPayload(true, 3, null) };
        inventory.OnDragDrop(ability);

        Assert.Equal([EquipmentSlot.Helmet], off);
        Assert.True(equipped.Handled);
        Assert.False(ability.Handled);
    }

    //the slots leave gaps, and the tab lets the mouse through there, so the area gets the drop
    [Fact]
    public void AnEquippedItemDroppedBetweenTheCellsComesOffWhileTheInventoryShows()
    {
        using var tooltip = new HudTooltip();
        using var wedges = new ClockWedgeCache(31);
        using var hud = new RetailHudControl(new RetailHudSources(new Chat(), new Inventory(), Skills, Spells), tooltip, wedges, _ => null) { Visible = true };
        hud.SetLayout(HudLayout.Regular);
        List<EquipmentSlot> off = [];
        hud.Area.Inventory.UnequipRequested += off.Add;

        foreach (var tab in new[] { HudTab.Inventory, HudTab.Skills })
        {
            hud.Tabs.Show(tab);
            UiClips.Lay(hud);
            var cell = hud.Area.Inventory.SlotAt(1);
            var (x, y) = (cell.ScreenX + cell.Width + 1, cell.ScreenY + 4);
            var target = InputDispatcher.HitTest(hud, x, y);
            var drop = new DragDropEvent { Payload = new EquipmentDragPayload(EquipmentSlot.Helmet, null) };

            if (tab == HudTab.Inventory)
                Assert.Same(hud.Area, target);

            hud.Area.OnDragDrop(drop);
            Assert.Equal(tab == HudTab.Inventory, drop.Handled);
        }

        Assert.Equal([EquipmentSlot.Helmet], off);
    }
}
