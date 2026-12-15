#region
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Brigid.Systems;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using DALib.Networking.Packets.Server;
using Microsoft.Xna.Framework;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-198 (cluster A phase 6): the NPC list window of the new HUD. It shows the learn, forget and other item lists in
///     two columns of rows; the learn and forget lists have the Skill, Spell and Trait tabs, Trait greyed out; a known learn
///     entry is greyed out and takes no double click; a forget list follows the book; a list of the player's items takes an
///     inventory drop and drops an entry whose slot holds another item; a pick goes by name or by slot from the window's
///     own list kind, so it still goes after the server's follow-up menus end the list in the menu state.
/// </summary>
[Collection("FontEngine")]
public class NpcListWindowTests : IDisposable
{
    private const int WIDTH = 298;
    private const int HEIGHT = 311;
    private const uint NPC = 7;

    private static readonly NpcListIcons NoIcons = new(_ => null, _ => null, (_, _) => null);

    private readonly List<IDisposable> Owned = [];
    private readonly SkillBook Skills = new();
    private readonly SpellBook Spells = new();
    private readonly Inventory Items = new();

    public NpcListWindowTests() => FontEngine.Initialize(0);

    public void Dispose()
    {
        foreach (var owned in Owned)
            owned.Dispose();
    }

    private NpcListWindowControl NewWindow(Func<MerchantListKind, bool>? canShow = null)
    {
        var window = new NpcListWindowControl(canShow ?? (_ => true), Skills, Spells, Items, NoIcons);
        window.SetBounds(new Rectangle(6, 22, WIDTH, HEIGHT));
        Owned.Add(window);

        return window;
    }

    private static SkillListMenu SkillList(params string[] names)
        => new() { PursuitId = 0xFF30, Skills = names.Select(name => new NpcMenuCastable(3, 1, 1, name)).ToList() };

    private static PlayerSkillListMenu SkillBookList => new() { PursuitId = 0xFF35 };

    private List<NpcListEntry> Build(NpcMenu? menu, MenuType type) => NpcListContent.Build(menu, type, Skills, Spells, Items, NoIcons);

    private static void Learn(NpcListWindowControl window, params string[] names)
        => window.Show(MerchantListKind.LearnSkill, 0xFF30, SkillList(names), MenuType.ShowSkills);

    private static string[] Many(int count) => Enumerable.Range(1, count).Select(i => $"Skill {i:D2}").ToArray();

    // the layout

    [Fact]
    public void TheLayoutFitsSevenLinesOfTwoRowsBesideTheBar()
    {
        var layout = MainHudLayout.NpcListIn(WIDTH, HEIGHT);
        var count = layout.RowsShown * MainHudLayout.NPC_LIST_COLUMNS;

        Assert.Equal(7, layout.RowsShown);
        Assert.All(Enumerable.Range(0, count), i => Assert.True(layout.List.Contains(layout.RowAt(i)), i.ToString()));
        Assert.False(layout.RowAt(0).Intersects(layout.RowAt(1)));
        Assert.False(layout.List.Intersects(layout.Bar));
        Assert.True(layout.Tabs.Bottom <= layout.Header.Y);
        Assert.True(layout.Header.Bottom <= layout.List.Y);
    }

    // the content

    [Fact]
    public void ALearnListMarksTheAbilitiesThatTheBookHas()
    {
        Skills.SetSlot(1, 10, "Assail (Lev:3/100)");

        var entries = Build(SkillList("Assail", "Clobber"), MenuType.ShowSkills);

        Assert.Equal([("Assail", true), ("Clobber", false)], entries.Select(entry => (entry.Name, entry.Known)));
    }

    [Fact]
    public void AForgetListHasEveryAbilityOfTheBookWithItsSlot()
    {
        Spells.SetSlot(2, 5, "ard srad");
        Spells.SetSlot(9, 6, "beag ioc");

        var entries = Build(new PlayerSpellListMenu { PursuitId = 0xFF37 }, MenuType.ShowPlayerSpells);

        Assert.Equal([("ard srad", (byte)2), ("beag ioc", (byte)9)], entries.Select(entry => (entry.Name, entry.Slot)));
    }

    [Fact]
    public void AListOfThePlayersItemsHasOnlyTheSlotsThatItNames()
    {
        Items.SetSlot(1, 100, DisplayColor.Default, "Apple", false, 1, 0, 0);
        Items.SetSlot(4, 200, DisplayColor.Default, "Sword", false, 1, 0, 0);

        var entries = Build(new PlayerItemListMenu { PursuitId = 0xFF40, Slots = [4, 6] }, MenuType.ShowPlayerItems);

        Assert.Equal([((byte)4, "Sword")], entries.Select(entry => (entry.Slot, entry.Item)));
    }

    [Fact]
    public void ACatalogHasItsItemsByName()
    {
        var entries = Build(new ItemListMenu { PursuitId = 0x0042, Items = [new NpcMenuItem(100, 0, 0, "Rose", string.Empty)] }, MenuType.ShowItems);

        Assert.Equal([("Rose", (byte)0)], entries.Select(entry => (entry.Name, entry.Slot)));
    }

    // the window

    [Fact]
    public void ALearnListShowsTheTabsWithItsTabSelectedAndTraitGreyedOut()
    {
        var window = NewWindow();

        Learn(window, "Assail", "Clobber", "Wallop");
        window.Update(new GameTime());

        Assert.Equal(NpcListMode.Learn, window.Mode);
        Assert.True(window.TabStrip.Visible);
        Assert.Equal(0, window.TabStrip.SelectedIndex);
        Assert.False(window.TabStrip.IsTabEnabled(2));
        Assert.Equal("Learn", window.HeaderShown);
        Assert.Equal(["Assail", "Clobber", "Wallop"], window.RowControls.Where(row => row.Visible).Select(row => row.NameShown));
    }

    [Fact]
    public void ATabAsksForItsListAndGreysOutWhileTheNpcDoesNotOfferIt()
    {
        var offered = new HashSet<MerchantListKind>();
        var window = NewWindow(offered.Contains);
        var asked = new List<MerchantListKind>();
        window.TabRequested += asked.Add;

        window.Show(MerchantListKind.ForgetSkill, 0xFF35, SkillBookList, MenuType.ShowPlayerSkills);
        window.Update(new GameTime());
        Assert.False(window.TabStrip.IsTabEnabled(1));

        offered.Add(MerchantListKind.ForgetSpell);
        window.Update(new GameTime());
        Assert.True(window.TabStrip.IsTabEnabled(1));

        window.TabStrip.Children.OfType<SelectableTab>().ElementAt(1).OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.Equal([MerchantListKind.ForgetSpell], asked);
        Assert.Equal(0, window.TabStrip.SelectedIndex);
    }

    [Fact]
    public void AKnownLearnEntryIsGreyedOutAndTakesNoDoubleClick()
    {
        Skills.SetSlot(1, 10, "Assail");
        var window = NewWindow();
        var picked = new List<MerchantRequest>();
        window.Picked += picked.Add;
        Learn(window, "Assail", "Clobber");

        window.RowControls[0].OnDoubleClick(new DoubleClickEvent { Button = MouseButton.Left });
        window.RowControls[1].OnDoubleClick(new DoubleClickEvent { Button = MouseButton.Left });

        Assert.Equal(ThemeRoles.TextDisabled, window.RowControls[0].NameRole);
        Assert.Equal([MerchantRequest.PickName(MerchantListKind.LearnSkill, "Clobber")], picked);
    }

    [Fact]
    public void ALearnedAbilityGreysOutAndAForgottenOneLeavesTheList()
    {
        var learn = NewWindow();
        Learn(learn, "Assail");
        Skills.SetSlot(1, 10, "Assail");
        learn.Update(new GameTime());

        Assert.True(learn.ShownEntries[0].Known);

        var forget = NewWindow();
        forget.Show(MerchantListKind.ForgetSkill, 0xFF35, SkillBookList, MenuType.ShowPlayerSkills);
        Skills.ClearSlot(1);
        forget.Update(new GameTime());

        Assert.Empty(forget.ShownEntries);
        Assert.Equal("Nothing to forget.", forget.EmptyHintShown);
    }

    [Fact]
    public void AnItemListHasNoTabsAndAListOfThePlayersItemsTakesAnInventoryDrop()
    {
        Items.SetSlot(4, 200, DisplayColor.Default, "Sword", false, 1, 0, 0);
        var window = NewWindow();
        var dropped = new List<byte>();
        window.ItemDropped += dropped.Add;

        window.Show(MerchantListKind.Repair, 0xFF40, new PlayerItemListMenu { PursuitId = 0xFF40, Slots = [4] }, MenuType.ShowPlayerItems);
        var drop = new DragDropEvent { Payload = new ItemDragPayload(4, null) };
        window.OnDragDrop(drop);

        Assert.Equal(NpcListMode.Items, window.Mode);
        Assert.False(window.TabStrip.Visible);
        Assert.True(drop.Handled);
        Assert.Equal([4], dropped);

        window.Show(MerchantListKind.Other, 0x0042, new ItemListMenu { PursuitId = 0x0042, Items = [] }, MenuType.ShowItems);
        var onCatalog = new DragDropEvent { Payload = new ItemDragPayload(4, null) };
        window.OnDragDrop(onCatalog);

        Assert.False(onCatalog.Handled);
        Assert.Equal([4], dropped);
        Assert.Equal("No items.", window.EmptyHintShown);
    }

    //a retail sell list has the Buy and Sell tabs in place of Skill, Spell and Trait; Buy asks for the buy list
    [Fact]
    public void ASellListHasTheBuyAndSellTabs_AndBuyAsksForTheBuyList()
    {
        var offered = new HashSet<MerchantListKind>();
        var window = NewWindow(offered.Contains);
        var asked = new List<MerchantListKind>();
        window.TabRequested += asked.Add;

        window.Show(MerchantListKind.Sell, 0x0060, new PlayerItemListMenu { PursuitId = 0x0060, Slots = [4] }, MenuType.ShowPlayerItems);
        window.Update(new GameTime());

        Assert.True(window.ShopTabStrip.Visible);
        Assert.False(window.TabStrip.Visible);
        Assert.Equal(1, window.ShopTabStrip.SelectedIndex);
        Assert.False(window.ShopTabStrip.IsTabEnabled(0));
        Assert.True(window.ShopTabStrip.IsTabEnabled(1));

        offered.Add(MerchantListKind.Buy);
        window.Update(new GameTime());
        window.ShopTabStrip.Children.OfType<SelectableTab>().ElementAt(0).OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.Equal([MerchantListKind.Buy], asked);

        //a learn list takes Skill, Spell and Trait again
        Learn(window, "Pray");

        Assert.True(window.TabStrip.Visible);
        Assert.False(window.ShopTabStrip.Visible);
    }

    //a retail sell list shows here, the items that the NPC buys
    [Fact]
    public void ASellListShowsTheItemsThatTheNpcBuysUnderSell()
    {
        Items.SetSlot(3, 200, DisplayColor.Default, "Sword", false, 1, 0, 0);
        Items.SetSlot(4, 300, DisplayColor.Default, "Staff", false, 1, 0, 0);
        var window = NewWindow();

        window.Show(MerchantListKind.Sell, 0x0060, new PlayerItemListMenu { PursuitId = 0x0060, Slots = [4] }, MenuType.ShowPlayerItems);

        Assert.Equal(NpcListMode.Items, window.Mode);
        Assert.Equal("Sell", window.HeaderShown);
        Assert.True(window.TakesInventoryItems);
        Assert.Equal(["Staff"], window.ShownEntries.Select(entry => entry.Name));
    }

    [Fact]
    public void AnEntryOfThePlayersItemsLeavesTheListWhenItsSlotHoldsAnotherItem()
    {
        Items.SetSlot(4, 200, DisplayColor.Default, "Sword", false, 1, 0, 0);
        var window = NewWindow();
        window.Show(MerchantListKind.Repair, 0xFF40, new PlayerItemListMenu { PursuitId = 0xFF40, Slots = [4] }, MenuType.ShowPlayerItems);

        Items.SetSlot(4, 300, DisplayColor.Default, "Staff", false, 1, 0, 0);
        window.Update(new GameTime());

        Assert.Empty(window.ShownEntries);
    }

    [Fact]
    public void ThePickOfAListOfThePlayersItemsGoesBySlot()
    {
        Items.SetSlot(4, 200, DisplayColor.Default, "Sword", false, 1, 0, 0);
        var window = NewWindow();
        var picked = new List<MerchantRequest>();
        window.Picked += picked.Add;
        window.Show(MerchantListKind.Repair, 0xFF40, new PlayerItemListMenu { PursuitId = 0xFF40, Slots = [4] }, MenuType.ShowPlayerItems);

        window.RowControls[0].OnDoubleClick(new DoubleClickEvent { Button = MouseButton.Left });

        Assert.Equal([MerchantRequest.PickSlot(MerchantListKind.Repair, 4, "Sword")], picked);
    }

    // the scroll

    [Fact]
    public void TheWheelMovesTheListByOneLineOfTwo()
    {
        var window = NewWindow();
        Learn(window, Many(20));

        window.OnMouseScroll(new MouseScrollEvent { Delta = -1 });

        Assert.Equal("Skill 03", window.RowControls[0].NameShown);
    }

    [Fact]
    public void TheSameListKeepsItsScrollAndAnotherListStartsAtTheTop()
    {
        var window = NewWindow();
        Learn(window, Many(20));
        window.OnMouseScroll(new MouseScrollEvent { Delta = -1 });

        Assert.True(window.IsSameList(MerchantListKind.LearnSkill, 0xFF30));
        window.Show(MerchantListKind.LearnSkill, 0xFF30, SkillList(Many(20)), MenuType.ShowSkills, keepPlace: true);
        Assert.Equal(1, window.FirstLineShown);

        Assert.False(window.IsSameList(MerchantListKind.Other, 0x0042));
        Assert.False(window.IsSameList(MerchantListKind.LearnSkill, 0x0042));
        window.Show(MerchantListKind.LearnSkill, 0xFF30, SkillList(Many(20)), MenuType.ShowSkills);
        Assert.Equal(0, window.FirstLineShown);
    }

    [Fact]
    public void ABookChangeKeepsTheScroll()
    {
        foreach (var slot in Enumerable.Range(1, 20))
            Skills.SetSlot((byte)slot, 1, $"Skill {slot:D2}");

        var window = NewWindow();
        window.Show(MerchantListKind.ForgetSkill, 0xFF35, SkillBookList, MenuType.ShowPlayerSkills);
        window.OnMouseScroll(new MouseScrollEvent { Delta = -1 });

        Skills.ClearSlot(20);
        window.Update(new GameTime());

        Assert.Equal(1, window.FirstLineShown);
    }

    [Fact]
    public void TheLeaveEndsTheHover()
    {
        var window = NewWindow();
        Learn(window, "Clobber");
        window.RowControls[0].OnMouseEnter();

        //the dispatcher sends the leave also when the window closes under the pointer
        window.RowControls[0].OnMouseLeave();

        Assert.False(window.RowControls[0].ShowsHover);
    }

    // the pick

    [Theory]
    [InlineData(MerchantListKind.LearnSkill, false)]
    [InlineData(MerchantListKind.LearnSpell, false)]
    [InlineData(MerchantListKind.Other, false)]
    public void APickGoesByNameOnALearnListOrACatalog(MerchantListKind kind, bool playerItems)
        => Assert.Equal(MerchantRequest.PickName(kind, "Rose"), NpcListContent.RequestFor(kind, playerItems, new NpcListEntry("Rose", 3, null)));

    //a pick by slot carries the ability or the item that the player picked, which the sender checks in the slot
    [Theory]
    [InlineData(MerchantListKind.ForgetSkill, false, "Rose")]
    [InlineData(MerchantListKind.ForgetSpell, false, "Rose")]
    [InlineData(MerchantListKind.Repair, true, "Rose Petal")]
    public void APickGoesBySlotOnAForgetListOrTheItemsOfThePlayer(MerchantListKind kind, bool playerItems, string item)
        => Assert.Equal(
            MerchantRequest.PickSlot(kind, 3, item),
            NpcListContent.RequestFor(kind, playerItems, new NpcListEntry("Rose", 3, null, Item: "Rose Petal")));

    //the server's follow-up menus (Yes/No, the requirements, the empty success menu) end the list in the menu state; the
    //window's own kind opens it again, and the pick waits for it
    [Fact]
    public void APickAfterTheServersFollowUpMenusOpensTheListAgainAndWaitsForIt()
    {
        var flow = new MerchantFlow(() => 0);
        flow.OnMenu(NPC, MenuType.Menu, 0, [new MerchantMenuOption("Learn Skill", 0xFF07)]);
        flow.OnMenu(NPC, MenuType.ShowSkills, 0xFF30, []);
        Assert.Equal(MerchantStep.Name(0xFF30, "Clobber"), flow.Request(MerchantRequest.PickName(MerchantListKind.LearnSkill, "Clobber")));

        flow.OnMenu(NPC, MenuType.Menu, 0xFF33, [new MerchantMenuOption("Yes", 0xFF34)]);
        flow.OnMenu(NPC, MenuType.Menu, 0, []);
        var request = NpcListContent.RequestFor(MerchantListKind.LearnSkill, false, new NpcListEntry("Wallop", 0, null));

        Assert.Equal(MerchantStep.Option(0xFF07, null), flow.Request(request));
        Assert.Equal(MerchantStep.Name(0xFF30, "Wallop"), flow.OnMenu(NPC, MenuType.ShowSkills, 0xFF30, []));
    }

    [Fact]
    public void ADoubleClickOnAnInventoryItemPicksItWhileAListOfThePlayersItemsShows()
    {
        Assert.Equal(InventoryDoubleClick.Pick, NpcMenuRoute.DoubleClickOf(false, MerchantListKind.Buy, false, listTakesItems: true));
        Assert.Equal(InventoryDoubleClick.Use, NpcMenuRoute.DoubleClickOf(false, MerchantListKind.Buy, false));
        Assert.Equal(InventoryDoubleClick.Deposit, NpcMenuRoute.DoubleClickOf(false, MerchantListKind.Buy, true, listTakesItems: true));
    }
}
