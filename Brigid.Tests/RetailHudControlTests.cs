#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Retail;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Data.Repositories;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Brigid.Screens;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using DALib.Networking.Packets.Server;
using Microsoft.Xna.Framework;
using Xunit;
using SocialStatus = Chaos.DarkAges.Definitions.SocialStatus;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-156 phase 6: the parts of the retail layouts. Each tab shows its book, the inventory, the chat or the stats and
///     raises the actions of the player; each part is at its rectangle, inside the screen, on Regular, on Mini and expanded.
/// </summary>
[Collection("FontEngine")]
public sealed class RetailHudControlTests : IDisposable
{
    //the tests have no graphics device: an icon with no texture stands for each icon
    private static readonly IconTexture FakeIcon = new(null!, 0, 0);

    private readonly Chat Log = new();
    private readonly Inventory Items = new();
    private readonly SkillBook Skills = new();
    private readonly SpellBook Spells = new();
    private readonly HudTooltip Tooltip = new();
    private readonly ClockWedgeCache Wedges = new(31);
    private readonly RetailHudControl Hud;
    private readonly List<string> Actions = [];

    public RetailHudControlTests()
    {
        FontEngine.Initialize(0);
        Hud = new RetailHudControl(new RetailHudSources(Log, Items, Skills, Spells), Tooltip, Wedges, _ => FakeIcon) { Visible = true };
        foreach (var button in Hud.Unbound.ToArray())
            Hud.Bind(button, () => Actions.Add(button.ToString()));

        Hud.ServerClicked += () => Actions.Add("server");
        Hud.Area.AbilityUseRequested += (isSpell, slot) => Actions.Add($"use {(isSpell ? "spell" : "skill")} {slot}");
        Hud.Area.AbilityDetailsRequested += (isSpell, slot) => Actions.Add($"details {(isSpell ? "spell" : "skill")} {slot}");
        Hud.Area.AbilitySwapRequested += (isSpell, from, to) => Actions.Add($"swap {(isSpell ? "spell" : "skill")} {from} {to}");
        Hud.SetLayout(HudLayout.Regular);
    }

    public void Dispose()
    {
        Hud.Dispose();
        Tooltip.Dispose();
        Wedges.Dispose();
    }

    private T Part<T>(string name) where T : UIElement => Hud.FindChild<T>(name) ?? throw new InvalidOperationException(name);

    private SelectableTab Tab(string name) => Part<SelectableTab>($"tab_{name}");

    //a trade of another player makes the area normal during a drag: the release would drop the item on the world. The press
    //stands for the drag, because the slots have no icon here
    [Theory]
    [InlineData(HudLayout.Regular)]
    [InlineData(HudLayout.Mini)]
    public void AnAreaThatShrinksEndsAPressAndOneThatGrowsDoesNot(HudLayout layout)
    {
        using var dispatcher = new InputDispatcher();
        Hud.SetLayout(layout);
        UiClips.Lay(Hud);
        var slot = Hud.Area.FindChild<RetailInventoryTab>("inventory_tab")!.SlotAt(2);
        dispatcher.DispatchMouseButton(Hud, slot.ScreenX + 5, slot.ScreenY + 5, 0, KeyModifiers.None, MouseButton.Left, isPress: true);

        Hud.Tabs.ToggleExpand();
        Assert.True(dispatcher.HasCapture);

        Hud.Tabs.ShowNormalInventory();
        Assert.False(dispatcher.HasCapture);
    }

    [Theory]
    [InlineData(HudLayout.Regular)]
    [InlineData(HudLayout.Mini)]
    public void EachTabShowsItsIconAndNoText(HudLayout layout)
    {
        Hud.SetLayout(layout);

        var tabs = Hud.Children.OfType<SelectableTab>().ToArray();

        Assert.Equal(ThemeRoles.TabIcons, tabs.Select(tab => tab.IconRole));
        Assert.All(ThemeRoles.TabIcons, role => Assert.True(BuiltInArt.Has(role), role));

        Assert.All(
            tabs,
            tab =>
            {
                var icon = tab.FindChild<RoleIcon>("icon")!.Bounds;

                Assert.Equal(icon.Width, icon.Height);
                Assert.True(icon.Width >= 17);
                Assert.True(new Rectangle(1, 1, tab.Width - 2, tab.Height - 2).Contains(icon));
                Assert.All(tab.Children.OfType<UILabel>(), label => Assert.Equal(string.Empty, label.Text));
            });
    }

    private static void Click(UIElement element, MouseButton button = MouseButton.Left, KeyModifiers modifiers = KeyModifiers.None)
        => element.OnClick(new ClickEvent { Button = button, Modifiers = modifiers });

    private static void DoubleClick(UIElement element) => element.OnDoubleClick(new DoubleClickEvent { Button = MouseButton.Left });

    private static object? Drag(UIElement source)
    {
        var start = new DragStartEvent { Button = MouseButton.Left };
        source.OnDragStart(start);

        return start.Payload;
    }

    private static void Drop(UIElement target, object? payload) => target.OnDragDrop(new DragDropEvent { Payload = payload, Button = MouseButton.Left, DropTarget = target });

    private static void Update(UIElement element) => element.Update(new GameTime());

    private UIElement[] ShownTabs()
        => Part<HudBarPanel>("tab_area").Children.Where(child => child.Visible).ToArray();

    public static TheoryData<HudLayout, HudTab, bool> Places()
    {
        var places = new TheoryData<HudLayout, HudTab, bool>();

        foreach (var layout in new[] { HudLayout.Regular, HudLayout.Mini })
            foreach (var tab in RetailTabState.Row.Select(row => row.Tab))
                foreach (var expanded in new[] { false, true })
                    places.Add(layout, tab, expanded);

        return places;
    }

    //a part outside the screen, or a cell outside its area, would be cut
    [Theory]
    [MemberData(nameof(Places))]
    public void EachPartIsInsideItsPanel(HudLayout layout, HudTab tab, bool expanded)
    {
        Hud.SetLayout(layout);
        Hud.Tabs.Show(tab);

        if (expanded)
            Hud.Tabs.ToggleExpand();

        AssertInside(Hud);

        static void AssertInside(UIPanel panel)
        {
            var area = new Rectangle(0, 0, panel.Width, panel.Height);

            foreach (var child in panel.Children.Where(child => child.Visible))
            {
                Assert.True(area.Contains(child.Bounds), $"{panel.Name}/{child.Name} {child.Bounds} in {area}");

                if (child is UIPanel inner and not (ButtonBase or SelectableTab or ChatLogView))
                    AssertInside(inner);
            }
        }
    }

    //the bars are the background of the boxes, and the text field of the chat is in its box
    [Theory]
    [InlineData(HudLayout.Regular)]
    [InlineData(HudLayout.Mini)]
    public void NoBoxButtonOrTabLiesOverAnother(HudLayout layout)
    {
        Hud.SetLayout(layout);

        var parts = Hud.Children.Where(child => child.Visible && child is HudBox or IconButton or SelectableTab or HudMeter or HudOrbColumn)
                       .Append(Hud.Area);

        UiAssert.NoOverlap(parts.Select(part => (part.Name, part.Bounds)));
    }

    [Theory]
    [InlineData(HudLayout.Regular)]
    [InlineData(HudLayout.Mini)]
    public void TheButtonsOfTheRightEdgeAreClearOfItsBorder(HudLayout layout)
    {
        var edge = RetailHudRects.Of(layout)!.RightEdge;
        edge.Inflate(-2, -1);

        Assert.All(
            [RetailButton.PauseMenu, RetailButton.Boards, RetailButton.Community, RetailButton.Emotes],
            button => Assert.True(edge.Contains(RetailHudRects.Of(layout)!.Buttons[button]), $"{button}"));
    }

    [Fact]
    public void TheEffectsAreInTheMiddleOfTheRightEdgeWithTheButtons()
    {
        var edge = RetailHudRects.Regular.RightEdge;
        edge.Inflate(-2, -1);
        var button = RetailHudRects.Regular.Buttons[RetailButton.PauseMenu];

        for (var i = 0; i < RetailHudRects.EFFECT_SLOTS; i++)
        {
            var slot = RetailHudRects.EffectSlotAt(i);
            var icon = MainHudLayout.EffectIconInSlot;
            Assert.Equal(icon.X, slot.Width - icon.Right);

            slot.Offset(RetailHudRects.Effects.Location);
            Assert.Equal((button.X, button.Width), (slot.X, slot.Width));
            Assert.True(edge.Contains(slot), $"{i}");
        }
    }

    //the first row of the bottom area is its border
    [Fact]
    public void TheTabsOfMiniHaveTheSameGapAboveAndBelow()
    {
        var mini = RetailHudRects.Mini;

        Assert.All(mini.Tabs, tab => Assert.Equal(tab.Y - (mini.BottomArea.Y + 1), mini.TabArea.Y - tab.Bottom));
    }

    [Fact]
    public void TheZoneOfMiniIsJustAboveTheWeightAndTheTile()
    {
        Hud.SetLayout(HudLayout.Mini);

        Rectangle Bounds(string name) => Hud.FindChild<HudBox>(name)!.Bounds;

        Assert.Equal((2, 2), (Bounds("weight").Y - Bounds("zone").Bottom, Bounds("tile").Y - Bounds("zone").Bottom));
    }

    //the gap below is to the border of the bottom area, which is the last row of the screen
    [Fact]
    public void TheBottomRowOfRegularFillsTheWidthOfTheTabAreaWithEqualGaps()
    {
        Hud.SetLayout(HudLayout.Regular);
        Rectangle[] row =
        [
            .. new[] { RetailButton.Mail, RetailButton.GroupOpen, RetailButton.QuickScreenshot }.Select(button => Hud.ButtonOf(button).Bounds),
            .. new[] { "tile", "zone", "weight" }.Select(name => Hud.FindChild<HudBox>(name)!.Bounds)
        ];
        var area = RetailHudRects.Regular.TabArea;

        Assert.Equal((area.Left, area.Right), (row[0].Left, row[^1].Right));
        Assert.Single(row.Select(part => (part.Top, part.Bottom)).Distinct());
        Assert.Single(row.Skip(2).Zip(row.Skip(3), (left, right) => right.Left - left.Right).Distinct());
        Assert.Equal(row[0].Top - Hud.FindChild<HudBox>("chat_input_box")!.Bounds.Bottom, ChaosGame.VIRTUAL_HEIGHT - 1 - row[0].Bottom);
    }

    [Fact]
    public void TheHealthAndManaOfRegularAreOneCentredGroup()
    {
        Hud.SetLayout(HudLayout.Regular);
        var columns = Rectangle.Union(Hud.HealthColumn.Bounds, Hud.ManaColumn.Bounds);
        var above = Hud.FindChild<HudBox>("health")!.Bounds;
        var below = Hud.FindChild<HudBox>("mana")!.Bounds;
        var panel = RetailHudRects.Regular.BottomArea;

        Assert.Equal((columns.Center.X, columns.Center.X), (above.Center.X, below.Center.X));
        Assert.Equal(columns.Top - above.Bottom, below.Top - columns.Bottom);
        Assert.Equal(above.Top - panel.Top, panel.Bottom - below.Bottom);
    }

    [Theory]
    [InlineData(HudLayout.Regular, "name,zone,tile,weight,health,mana")]
    [InlineData(HudLayout.Mini, "name,zone,tile,weight")]
    public void EachValueShowsInABox(HudLayout layout, string names)
    {
        Hud.SetLayout(layout);

        Assert.All(
            names.Split(','),
            name =>
            {
                var box = Part<HudBox>(name);
                var text = box.FindChild<UILabel>($"{name}_text")!;

                Assert.True(box.Visible);
                Assert.True(new Rectangle(1, 1, box.Width - 2, box.Height - 2).Contains(text.Bounds), $"{name} {text.Bounds} in {box.Bounds}");
            });
    }

    [Fact]
    public void EachPartHasAName()
    {
        UiAssert.NamedTree(Hud);
        Assert.Equal(Enum.GetValues<RetailButton>().Length, Hud.Children.OfType<IconButton>().Count());
    }

    [Theory]
    [InlineData("inventory", HudTab.Inventory, HudTab.Inventory)]
    [InlineData("skills", HudTab.Skills, HudTab.SkillsAlt)]
    [InlineData("spells", HudTab.Spells, HudTab.SpellsAlt)]
    [InlineData("chat", HudTab.Chat, HudTab.MessageHistory)]
    [InlineData("stats", HudTab.Stats, HudTab.ExtendedStats)]
    [InlineData("tools", HudTab.Tools, HudTab.Tools)]
    public void AClickSelectsATabAndAShiftClickItsSecondPage(string name, HudTab first, HudTab second)
    {
        //the tools show first, so that the click on the inventory is not a second one
        Hud.Tabs.Show(first == HudTab.Tools ? HudTab.Chat : HudTab.Tools);

        Click(Tab(name));
        Assert.Equal(first, Hud.Tabs.ActiveTab);
        Assert.Equal([$"tab_{name}"], Hud.Children.OfType<SelectableTab>().Where(tab => tab.IsSelected).Select(tab => tab.Name));

        Click(Tab(name), modifiers: KeyModifiers.Shift);
        Assert.Equal(second, Hud.Tabs.ActiveTab);
        Assert.True(Tab(name).IsSelected);
    }

    [Theory]
    [InlineData(HudTab.Inventory, "inventory_tab")]
    [InlineData(HudTab.Skills, "skills_tab")]
    [InlineData(HudTab.SkillsAlt, "skills_alt_tab")]
    [InlineData(HudTab.Spells, "spells_tab")]
    [InlineData(HudTab.SpellsAlt, "spells_alt_tab")]
    [InlineData(HudTab.Stats, "stats_tab")]
    [InlineData(HudTab.ExtendedStats, "stats_tab")]
    [InlineData(HudTab.Tools, "tool_skills,tool_spells,tool_divider")]
    public void ATabShowsItsPartsOnly(HudTab tab, string parts)
    {
        Hud.Tabs.Show(tab);

        Assert.Equal(parts, string.Join(',', ShownTabs().Select(part => part.Name)));
    }

    [Theory]
    [InlineData(HudTab.Chat, "a word")]
    [InlineData(HudTab.MessageHistory, "a notice")]
    public void TheChatTabsShowTheirChannels(HudTab tab, string shown)
    {
        Log.Add(ChatChannel.Say, "a word", Color.White);
        Log.Add(ChatChannel.System, "a notice", Color.White);

        Hud.Tabs.Show(tab);
        Update(Hud);

        Assert.Equal([Hud.Area.ChatView], ShownTabs());
        Assert.Equal([shown], Hud.Area.ChatView.ShownText.Where(text => text.Length > 0));
    }

    [Fact]
    public void AnExpandKeepsTheScrollPositionOfTheChat()
    {
        Hud.SetLayout(HudLayout.Mini);
        Hud.Tabs.Show(HudTab.Chat);

        for (var line = 0; line < 100; line++)
            Log.Add(ChatChannel.Say, $"line {line}", Color.White);

        Update(Hud);
        Assert.True(Hud.ScrollChat(20));
        Update(Hud);
        var last = Hud.Area.ChatView.ShownText.Last();
        Assert.NotEqual("line 99", last);

        Hud.Tabs.ToggleExpand();
        Update(Hud);
        Assert.Equal(last, Hud.Area.ChatView.ShownText.Last());

        //another tab takes no wheel and keeps the place
        Hud.Tabs.Show(HudTab.Skills);
        Assert.False(Hud.ScrollChat(1));
        Assert.False(Hud.ShowsChat);
        Hud.Tabs.Show(HudTab.Chat);
        Assert.True(Hud.ShowsChat);
        Update(Hud);
        Assert.Equal(last, Hud.Area.ChatView.ShownText.Last());
    }

    //on retail each press of the chat key goes to the newest line, also after a visit to another tab
    [Theory]
    [InlineData(HudTab.Chat, false)]
    [InlineData(HudTab.Skills, false)]
    [InlineData(HudTab.MessageHistory, false)]
    [InlineData(HudTab.Chat, true)]
    public void TheChatKeyGoesToTheNewestLine(HudTab before, bool shift)
    {
        for (var line = 0; line < 100; line++)
            Log.Add(shift ? ChatChannel.System : ChatChannel.Say, $"line {line}", Color.White);

        Hud.Tabs.Activate(HudTab.Chat, shift);
        Assert.True(Hud.ScrollChat(20));
        Hud.Tabs.Show(shift ? HudTab.MessageHistory : before);
        Hud.Tabs.Activate(HudTab.Chat, shift);
        Update(Hud);

        Assert.Equal("line 99", Hud.Area.ChatView.ShownText.Last());
    }

    //the key that a cell shows is the key that uses it
    [Fact]
    public void EachNumberKeyUsesTheCellThatShowsIt()
    {
        foreach (var page in RetailAbilityPage.All)
        {
            var grid = Hud.Area.GridOf(page.Name);

            for (var i = 0; i < page.Columns; i++)
            {
                Assert.Equal(page.HasKeys, grid.SlotList[i].KeyShown.Length > 0);

                if (page.HasKeys)
                    Assert.Equal(
                        (page.IsSpell ? WorldScreen.TabSlotKind.Spell : WorldScreen.TabSlotKind.Skill, grid.SlotList[i].Slot),
                        WorldScreen.TabSlotUseOf(page.Tab, i + 1));
            }
        }
    }

    [Fact]
    public void TheEmotesButtonShowsTheSocialStatus()
    {
        var button = Hud.ButtonOf(RetailButton.Emotes);

        Hud.SetSocialStatus(SocialStatus.DoNotDisturb);

        Assert.Equal(ThemeRoles.StatusDoNotDisturb, button.Role);
        Assert.Contains(UiComponentRepository.GetSocialStatusName(SocialStatus.DoNotDisturb), button.TooltipLines!()[0].Text);
    }

    //only the server box takes a click, so only its tooltip names one
    [Theory]
    [InlineData(true, 3)]
    [InlineData(false, 2)]
    public void TheServerLinesNameAClickOnlyWherePossible(bool clickable, int lines)
        => Assert.Equal(lines, HudTopBar.ServerLinesOf("Temuair", 40, false, clickable).Count);

    //the slots of each page are the slots that the number keys use (TabSlotUseOf)
    [Theory]
    [InlineData("skills_tab", false, 1, 36)]
    [InlineData("skills_alt_tab", false, 37, 72)]
    [InlineData("tool_skills", false, 73, 90)]
    [InlineData("spells_tab", true, 1, 36)]
    [InlineData("spells_alt_tab", true, 37, 72)]
    [InlineData("tool_spells", true, 73, 90)]
    public void AGridTakesTheActionsOfItsPageOfTheBook(string name, bool isSpell, int first, int last)
    {
        var from = (byte)(first + 1);
        var kind = isSpell ? "spell" : "skill";

        if (isSpell)
            Spells.SetSlot(from, 5, "beag ioc (Lev:1/100)");
        else
            Skills.SetSlot(from, 5, "Assail (Lev:1/100)");

        var grid = Hud.Area.GridOf(name);
        Update(grid);

        Assert.Equal((first, last), (grid.SlotList[0].Slot, grid.SlotList[^1].Slot));

        //the slots 36, 72 and 90 of the wire hold no ability; the blank slot of the Tools tab shows the icon of its book
        Assert.False(grid.SlotList[^1].Usable);
        Assert.Equal(name switch { "tool_skills" => ThemeRoles.IconTabSkills, "tool_spells" => ThemeRoles.IconTabSpells, _ => null }, grid.SlotList[^1].BlankRole);
        var slot = grid.SlotList[1];
        Assert.NotNull(slot.Icon);

        DoubleClick(slot);
        Click(slot, MouseButton.Right);
        var payload = Assert.IsType<AbilityDragPayload>(Drag(slot));
        Assert.Equal((isSpell, from), (payload.IsSpell, payload.Slot));
        Drop(grid.SlotList[0], payload);
        Drop(slot, payload);
        Drop(grid.SlotList[0], new AbilityDragPayload(!isSpell, from, null!));

        Drop(grid.SlotList[^1], payload);

        Assert.Equal([$"use {kind} {from}", $"details {kind} {from}", $"swap {kind} {from} {first}"], Actions);

        //an ability that is not ready takes no use and no drag
        if (isSpell)
            Spells.SetCooldown(from, 10);
        else
            Skills.SetCooldown(from, 10);

        Update(grid);
        DoubleClick(slot);
        Assert.Equal(3, Actions.Count);
        Assert.Null(Drag(slot));
    }

    //a slot of the first row has a key, and the short form on the slot can be unclear, so its tooltip has the full key
    [Theory]
    [InlineData("skills_tab", 1, true)]
    [InlineData("skills_tab", 12, false)]
    [InlineData("tool_skills", 1, false)]
    public void TheTooltipOfASlotHasItsFullKey(string name, int index, bool hasKey)
    {
        var grid = Hud.Area.GridOf(name);
        var slot = grid.SlotList[index];
        Skills.SetSlot(slot.Slot, 5, "Assail");
        Update(grid);

        slot.OnMouseEnter();

        Assert.Contains("Assail", Tooltip.WrappedText);
        Assert.Equal(hasKey, Tooltip.WrappedText.Contains("Key: 2"));
    }

    [Fact]
    public void OnlyTheFirstTwelveSlotsOfTheInventoryHaveAKeyLine()
    {
        using var inventory = new RetailInventoryTab(Items, (_, _) => FakeIcon);

        Assert.Equal("Key: =", inventory.SlotAt(12).KeyLine?.Text);
        Assert.Null(inventory.SlotAt(13).KeyLine);
    }

    //two clicks across a change of the item are no double click, which would use the new item
    [Fact]
    public void AnInventorySlotThatShowsAnotherItemIsMarkedRebound()
    {
        Items.SetSlot(3, 1, DisplayColor.Default, "Apple", false, 1, 0, 0);
        using var inventory = new RetailInventoryTab(Items, (_, _) => FakeIcon);
        inventory.Refresh();
        var slot = inventory.Children.OfType<InventorySlotControl>().First(slot => slot.Slot == 3);
        var version = slot.BindVersion;

        inventory.Refresh();
        Assert.Equal(version, slot.BindVersion);

        Items.SetSlot(3, 1, DisplayColor.Default, "Bread", false, 1, 0, 0);
        inventory.Refresh();
        Assert.True(slot.BindVersion > version);
    }

    [Fact]
    public void TheInventoryTakesUseDragAndDropAndShowsTheGoldInItsLastCell()
    {
        var inventory = new RetailInventoryTab(Items, (_, _) => FakeIcon);
        inventory.UseRequested += slot => Actions.Add($"use {slot}");
        inventory.SwapRequested += (from, to) => Actions.Add($"swap {from} {to}");
        inventory.HoverChanged += slot => Actions.Add($"hover {slot}");
        Items.SetSlot(2, 10, DisplayColor.Default, "Apple", true, 3, 0, 0);
        inventory.Refresh();

        DoubleClick(inventory.SlotAt(2));
        var payload = Assert.IsType<ItemDragPayload>(Drag(inventory.SlotAt(2)));
        Drop(inventory.SlotAt(5), payload);
        inventory.SlotAt(2).OnMouseEnter();
        Items.ClearSlot(2);
        inventory.Refresh();

        Assert.Equal(["use 2", "swap 2 5", "hover 2", "hover "], Actions);

        foreach (var (rows, last) in new[] { (1, 11), (3, 35), (5, 59) })
        {
            inventory.LayOut(rows);
            Assert.Equal(last, inventory.Children.OfType<InventorySlotControl>().Count(slot => slot.Visible));
            Assert.Equal(RetailTabLayout.Cell(last, rows), inventory.Gold.Bounds);
        }

        inventory.Dispose();
    }

    [Fact]
    public void ALockedInventoryTakesNoAction()
    {
        var inventory = new RetailInventoryTab(Items, (_, _) => FakeIcon) { Locked = () => true };
        inventory.UseRequested += slot => Actions.Add($"use {slot}");
        Items.SetSlot(2, 10, DisplayColor.Default, "Apple", true, 3, 0, 0);
        inventory.Refresh();

        DoubleClick(inventory.SlotAt(2));

        Assert.Null(Drag(inventory.SlotAt(2)));
        Assert.Empty(Actions);
        inventory.Dispose();
    }

    private static PlayerAttributes Attributes(byte points = 0, bool mail = false)
    {
        var attributes = new PlayerAttributes();
        attributes.Update(
            new AttributesPacket
            {
                Primary = new PrimaryAttributes { Level = 12, MaxHp = 200, MaxMp = 100, Str = 7, UnspentPoints = points, CurrentWeight = 42, MaxWeight = 120 },
                Current = new CurrentAttributes { Hp = 50, Mp = 100 },
                Experience = new ExperienceAttributes { Gold = 1_234_567 },
                UnreadMail = mail
            });

        return attributes;
    }

    [Fact]
    public void TheAttributesShowInTheColumnsTheMetersAndTheTexts()
    {
        Hud.ShowAttributes(Attributes(mail: true));

        Assert.Equal((0.25f, 1f), (Hud.HealthColumn.Fraction, Hud.ManaColumn.Fraction));
        Assert.Equal(HudFormat.Number(50), Part<UILabel>("health_text").Text);
        Assert.Equal(HudFormat.Weight(42, 120), Part<UILabel>("weight_text").Text);
        Assert.Equal("1234567", Hud.Area.Stats.ValueOf("GOLD"));
        Assert.True(Hud.ButtonOf(RetailButton.Mail).IsMarked);
        Assert.True(Hud.ButtonOf(RetailButton.Boards).IsMarked);

        Hud.ShowAttributes(Attributes());
        Assert.False(Hud.ButtonOf(RetailButton.Mail).IsMarked);
        Assert.True(Hud.ButtonOf(RetailButton.Mail).Visible);
        Assert.False(Hud.ButtonOf(RetailButton.Boards).IsMarked);
    }

    [Fact]
    public void RegularShowsColumnsAndMiniShowsMeters()
    {
        foreach (var (layout, columns) in new[] { (HudLayout.Regular, true), (HudLayout.Mini, false) })
        {
            Hud.SetLayout(layout);

            Assert.Equal((columns, columns), (Hud.HealthColumn.Visible, Hud.ManaColumn.Visible));
            Assert.Equal((!columns, !columns), (Hud.HealthMeter.Visible, Hud.ManaMeter.Visible));
            Assert.Equal((columns, columns), (Part<HudBox>("orange_bar").Visible, Part<HudBox>("server").Visible));
        }
    }

    [Theory]
    [InlineData(0f, 0)]
    [InlineData(0.001f, 1)]
    [InlineData(0.5f, 50)]
    [InlineData(0.999f, 99)]
    [InlineData(1f, 100)]
    public void AColumnFillsFromTheBottom(float fraction, int height)
        => Assert.Equal(new Rectangle(5, 110 - height, 33, height), HudOrbColumn.FillIn(new Rectangle(5, 10, 33, 100), fraction));

    //the cells do not move at a change of tab, and the gold bag has the place of the last cell
    [Theory]
    [InlineData(HudLayout.Regular)]
    [InlineData(HudLayout.Mini)]
    public void TheCellsOfEachTabAreAtTheSamePlace(HudLayout layout)
    {
        Hud.SetLayout(layout);
        var cells = Enumerable.Range(1, Hud.Tabs.Rows * RetailTabLayout.COLUMNS - 1).Select(slot => Hud.Area.Inventory.SlotAt((byte)slot).Bounds).Append(Hud.Area.Inventory.Gold.Bounds).ToArray();

        foreach (var name in new[] { "skills_tab", "skills_alt_tab", "spells_tab", "spells_alt_tab" })
            Assert.Equal(cells, Hud.Area.GridOf(name).SlotList.Where(slot => slot.Visible).Select(slot => slot.Bounds));

        var tools = new[] { "tool_skills", "tool_spells" }.SelectMany(name => Hud.Area.GridOf(name).SlotList).Where(slot => slot.Visible).Select(slot => slot.Bounds);
        Assert.Equal(cells.OrderBy(cell => (cell.Y, cell.X)), tools.OrderBy(cell => (cell.Y, cell.X)));
    }

    [Theory]
    [InlineData(HudLayout.Regular)]
    [InlineData(HudLayout.Mini)]
    public void OnlyTheToolsTabHasTheDividerBetweenItsHalves(HudLayout layout)
    {
        Hud.SetLayout(layout);
        var divider = Part<DividerLine>("tool_divider");

        Hud.Tabs.Show(HudTab.Skills);
        Assert.False(divider.Visible);

        Hud.Tabs.Show(HudTab.Tools);
        Assert.True(divider.Visible);
        Assert.All(new[] { "tool_skills", "tool_spells" }.SelectMany(name => Hud.Area.GridOf(name).SlotList), slot => Assert.False(slot.Bounds.Intersects(divider.Bounds)));
    }

    [Theory]
    [InlineData(HudLayout.Regular, HudTab.Stats)]
    [InlineData(HudLayout.Regular, HudTab.ExtendedStats)]
    [InlineData(HudLayout.Mini, HudTab.Stats)]
    [InlineData(HudLayout.Mini, HudTab.ExtendedStats)]
    public void EachStatIsInABoxClearOfTheOthers(HudLayout layout, HudTab tab)
    {
        Hud.SetLayout(layout);
        Hud.Tabs.Show(tab);
        var shown = Hud.Area.Stats.Children.Where(child => child.Visible).ToArray();
        var boxes = shown.OfType<ReliefBox>().Select(box => box.Bounds).ToArray();
        var labels = shown.OfType<UILabel>().Select(label => label.Bounds).ToArray();

        Assert.NotEmpty(labels);

        Assert.All(
            labels,
            label => Assert.Single(boxes, box => new Rectangle(box.X + 1, box.Y + 2, box.Width - 2, box.Height - 4).Contains(label)));

        UiAssert.NoOverlap(boxes);
        UiAssert.NoOverlap(labels);
    }

    [Fact]
    public void ACaptionIsRaisedAndAValueIsInset()
    {
        var boxes = Hud.Area.Stats.Children.OfType<ReliefBox>().ToArray();

        Assert.NotEmpty(boxes);
        Assert.All(boxes, box => Assert.Equal(box.Name.StartsWith("caption_box"), box.Raised));
    }

    [Fact]
    public void TheHealthAndItsMaximumAreInBoxesOfTheirOwn()
    {
        Hud.ShowAttributes(Attributes());
        Hud.Tabs.Show(HudTab.Stats);

        Assert.Equal(("50", "200"), (Hud.Area.Stats.ValueOf("HP"), Hud.Area.Stats.ValueOf("MAXHP")));
        Assert.DoesNotContain(Hud.Area.Stats.Children.OfType<UILabel>(), label => label.Visible && (label.Text == "MAXHP"));
    }

    //the largest value of each box, in each face
    [Fact]
    public void TheTextOfEachStatFitsItsBox()
    {
        using var scope = new ActiveFaceScope();
        var tight = new List<string>();

        for (var face = 0; face < FontEngine.Instance.FontCount; face++)
        {
            FontEngine.Instance.SetActiveFont(face);

            foreach (var cell in new[] { RetailStatsTab.Main, RetailStatsTab.Extended, RetailStatsTab.MainRow, RetailStatsTab.ExtendedRow }.SelectMany(page => page))
            {
                var value = cell.Caption switch
                {
                    "STR" or "INT" or "WIS" or "CON" or "DEX" or "LEVEL" or "AB" or "DMG" or "HIT" => "255",
                    "AC"                                                                           => "-128",
                    "Magic" or "MR"                                                                => "2550%",
                    "Attack" or "Defense" or "ATK" or "DEF"                                        => "Darkness",
                    _                                                                              => "4294967295"
                };

                Check(value, cell.ValueBounds);

                if (cell.CaptionBox is not null)
                    Check(cell.Caption, cell.CaptionBounds);

                void Check(string text, Rectangle bounds)
                {
                    if (TextRenderer.MeasureWidth(text) > bounds.Width)
                        tight.Add($"face {face}: {cell.Caption} \"{text}\" {TextRenderer.MeasureWidth(text)} > {bounds.Width}");
                }
            }
        }

        Assert.True(tight.Count == 0, string.Join("\n", tight.Distinct()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheServerNameIsCentredInTheSpaceThatTheTlsIconLeaves(bool secure)
    {
        Hud.SetLayout(HudLayout.Regular);
        Hud.SetTransportSecure(secure);
        var box = Part<HudBox>("server");
        var name = Part<UILabel>("server_name");
        var end = secure ? Part<RoleIcon>("secure").X : box.Width;

        Assert.Equal(HorizontalAlignment.Center, name.HorizontalAlignment);
        Assert.InRange(name.Bounds.Center.X - end / 2, -1, 1);
    }

    [Fact]
    public void AStatArrowRaisesOnePointAndGoesWithTheLastPoint()
    {
        var raised = new List<Stat>();
        Hud.Area.Stats.RaiseRequested += raised.Add;
        Hud.ShowAttributes(Attributes(points: 1));
        var arrow = Hud.Area.Stats.ArrowOf(Stat.STR);
        Assert.True(arrow.Visible);

        arrow.PerformClick();
        arrow.PerformClick();

        Assert.Equal([Stat.STR], raised);
        Assert.False(arrow.Visible);
    }

    [Fact]
    public void TheOrangeLineShowsTheNewestMessageOfItsChannels()
    {
        Log.Add(ChatChannel.System, "first", Color.Red);
        Log.Add(ChatChannel.System, "second", Color.Lime);
        Log.Add(ChatChannel.Say, "a word", Color.White);
        var line = Part<HudBox>("orange_bar").FindChild<UILabel>("orange_text")!;

        Assert.Equal(("second", Color.Lime), (line.Text, line.ForegroundColor));

        //a message wider than the line is cut, not squeezed
        Assert.False(line.ShrinkToFit);

        Log.Clear();
        Assert.Equal(string.Empty, line.Text);
    }

    [Fact]
    public void EachButtonAsksForItsActionAndExpandGrowsTheArea()
    {
        var asked = Enum.GetValues<RetailButton>().Where(button => button != RetailButton.Expand).ToArray();

        foreach (var button in asked)
            Hud.ButtonOf(button).PerformClick();

        Part<HudBox>("server").OnClick(new ClickEvent { Button = MouseButton.Left });
        Assert.Equal([..asked.Select(button => button.ToString()), "server"], Actions);

        var area = Part<HudBarPanel>("tab_area");
        var normal = area.Bounds;
        Hud.ButtonOf(RetailButton.Expand).PerformClick();
        Assert.True(area.Height > normal.Height);
        Assert.Equal(normal.Bottom, area.Bounds.Bottom);

        Assert.True(Hud.Tabs.Collapse());
        Assert.Equal(normal, area.Bounds);
        Assert.Equal(asked.Length + 1, Actions.Count);
    }

    [Fact]
    public void AButtonShowsSelectedWhileItsWindowIsOpen()
    {
        Hud.Bind(RetailButton.Map, () => { }, () => true);
        Hud.Bind(RetailButton.GroupOpen, () => { }, () => true);
        Update(Hud);

        Assert.Equal(["button_map", "button_groupopen"], Hud.Children.OfType<IconButton>().Where(button => button.IsSelected).Select(button => button.Name));
    }

    //the area is not opaque: a part under it would shine through
    [Theory]
    [InlineData(HudLayout.Regular)]
    [InlineData(HudLayout.Mini)]
    public void AnExpandedAreaHidesWhatItCovers(HudLayout layout)
    {
        Hud.SetLayout(layout);
        Hud.ShowAttributes(Attributes(mail: true));
        Hud.Tabs.ToggleExpand();
        Hud.ShowAttributes(Attributes(mail: true));
        var area = Part<HudBarPanel>("tab_area");

        Assert.All(
            Hud.Children.Where(part => part.Visible && (part is IconButton or HudBox or RoleIcon)),
            part => Assert.False(area.Bounds.Intersects(part.Bounds), part.Name));

        Hud.Tabs.Collapse();
        Assert.All(Hud.Children.OfType<IconButton>(), button => Assert.True(button.Visible, button.Name));
    }

    //the area of Mini grows over the world, and its tabs and its chat input stay above it
    [Fact]
    public void TheTabsAndTheInputOfMiniMoveUpWithTheArea()
    {
        Hud.SetLayout(HudLayout.Mini);
        var (tab, input) = (Tab("inventory").Y, Hud.ChatInput.Y);

        Hud.Tabs.ToggleExpand();

        Assert.Equal((tab - 128, input - 128), (Tab("inventory").Y, Hud.ChatInput.Y));
        Assert.True(Tab("inventory").Bounds.Bottom <= Part<HudBarPanel>("tab_area").Y);

        Hud.SetLayout(HudLayout.Regular);
        Hud.Tabs.ToggleExpand();
        Assert.Equal(RetailHudRects.Regular.ChatInput.Center, Hud.ChatInput.Bounds.Center);
    }

    [Fact]
    public void TheEffectsShowDownTheRightEdge()
    {
        for (ushort icon = 1; icon <= RetailHudRects.EFFECT_SLOTS + 1; icon++)
            Hud.SetEffect(icon, EffectColor.White);

        var shown = Hud.EffectStrip.SlotList.Where(slot => slot.Visible).ToArray();
        Assert.Equal(RetailHudRects.EFFECT_SLOTS, shown.Length);
        Assert.All(shown.Zip(shown.Skip(1)), pair => Assert.True(pair.First.Bounds.Bottom < pair.Second.Y));
        Assert.True(RetailHudRects.Effects.Y + shown[^1].Bounds.Bottom <= RetailHudRects.Regular.Buttons[RetailButton.PauseMenu].Y);
    }
}
