using Brigid.Controls.Components;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
using Xunit;

namespace Brigid.Tests;

// BRIG-196: the Inspect window (another player, read-only) and the Reputation window of the new HUD.
[Collection("FontEngine")]
public sealed class InspectAndReputationTests : IDisposable
{
    private readonly List<UIElement> Owned = [];

    public InspectAndReputationTests() => FontEngine.Initialize(0);

    public void Dispose()
    {
        foreach (var owned in Owned)
            owned.Dispose();
    }

    private static IconTexture? FakeIcon(ushort sprite, DisplayColor color) => new IconTexture(null!, sprite, (int)color);

    private static readonly LegendMarkEntry Mark = new("Defeated the Great Dragon", Color.White);

    private static InspectProfile Profile(params InspectItem[] items)
        => new(7, "Ana", "Priest", "", "Order of Light", "Member", "Mileth", "Healer", null, "I heal.", items, [Mark], true);

    //the window in its panel, as the world screen binds it, with the legend and group buttons in the title row
    private InspectWindowControl NewInspect()
    {
        var panel = new HudPanel(HudWindows.Inspect);
        var window = new InspectWindowControl(FakeIcon);
        panel.SetContent(window);
        window.AddTitleButtons(panel);
        Owned.Add(panel);

        return window;
    }

    [Fact]
    public void InspectShowsTheFactsTheEquipmentAndTheProfileText()
    {
        var window = NewInspect();

        window.Show(Profile(new InspectItem(EquipmentSlot.Weapon, 12, DisplayColor.Default), new InspectItem(EquipmentSlot.Armor, 0, DisplayColor.Default)));

        Assert.Equal(["Ana", "Priest", "", "Order of Light", "Member", "Mileth", "Healer"], Enumerable.Range(0, 7).Select(window.FieldShown));
        Assert.Equal("I heal.", window.ProfileTextShown);

        var weapon = window.SlotControls.Single(slot => slot.Spec.Wire == EquipmentSlot.Weapon);
        var armor = window.SlotControls.Single(slot => slot.Spec.Wire == EquipmentSlot.Armor);
        Assert.NotNull(weapon.Icon);
        Assert.Null(armor.Icon);
    }

    //a second profile replaces the first: a slot that the second player leaves empty clears
    [Fact]
    public void ASecondProfileReplacesTheFirst()
    {
        var window = NewInspect();
        window.Show(Profile(new InspectItem(EquipmentSlot.Weapon, 12, DisplayColor.Default)));

        window.Show(Profile(new InspectItem(EquipmentSlot.Armor, 30, DisplayColor.Default)) with { Name = "Bran" });

        Assert.Equal("Bran", window.FieldShown(0));
        Assert.Null(window.SlotControls.Single(slot => slot.Spec.Wire == EquipmentSlot.Weapon).Icon);
        Assert.NotNull(window.SlotControls.Single(slot => slot.Spec.Wire == EquipmentSlot.Armor).Icon);
    }

    //the packet gives each fact, the equipment by its wire slot, and no species; the nation and the marks come from the
    //caller
    [Fact]
    public void AProfilePacketMapsToTheInspectProfile()
    {
        var packet = new DALib.Networking.Packets.Server.ProfilePacket
        {
            Id = 7,
            Name = "Ana",
            ClassName = "Priest",
            GuildName = "Order of Light",
            GuildRank = "Member",
            Title = "Healer",
            ProfileText = "I heal.",
            GroupOpen = true,
            Equipment = [new DALib.Networking.Packets.Server.ProfileEquipmentSlot { Slot = (DALib.Enums.EquipmentSlot)(byte)EquipmentSlot.Weapon, Sprite = 12, Color = (byte)DisplayColor.Black }]
        };

        var profile = InspectProfile.From(packet, "Mileth", [Mark]);

        Assert.Equal(
            (7u, "Ana", "Priest", "", "Order of Light", "Member", "Mileth", "Healer", "I heal."),
            (profile.EntityId, profile.Name, profile.ClassName, profile.Species, profile.GuildName, profile.GuildRank, profile.NationName, profile.Title, profile.ProfileText));
        Assert.Equal([new InspectItem(EquipmentSlot.Weapon, 12, DisplayColor.Black)], profile.Equipment);
        Assert.Equal([Mark], profile.LegendMarks);
        Assert.True(profile.GroupOpen);
    }

    //another player's item does not drag, take a drop or come off on a double click
    [Fact]
    public void InspectSlotsAreReadOnly()
    {
        var window = NewInspect();
        window.Show(Profile(new InspectItem(EquipmentSlot.Weapon, 12, DisplayColor.Default)));
        var weapon = window.SlotControls.Single(slot => slot.Spec.Wire == EquipmentSlot.Weapon);
        var unequips = 0;
        weapon.UnequipRequested += _ => unequips++;

        var start = new DragStartEvent { Button = MouseButton.Left };
        weapon.OnDragStart(start);
        weapon.OnDoubleClick(new DoubleClickEvent { Button = MouseButton.Left });
        weapon.OnDragMove(new DragMoveEvent { Payload = new ItemDragPayload(1, null) });

        Assert.True(weapon.ReadOnly);
        Assert.Null(start.Payload);
        Assert.Equal(0, unequips);
        Assert.False(weapon.ShowsDropTarget);
    }

    [Fact]
    public void LOfInspectAsksForTheLegendOfThePlayer()
    {
        var window = NewInspect();
        InspectProfile? asked = null;
        window.LegendRequested += profile => asked = profile;
        window.Show(Profile());

        var legend = window.LegendButton!;
        legend.OnMouseDown(new MouseDownEvent { Button = MouseButton.Left });
        legend.OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.Same(window.Profile, asked);
    }

    //the legend and group buttons are in the title row of the panel, at the left of the swap button and X
    [Fact]
    public void TheLegendAndGroupButtonsAreInTheTitleRow()
    {
        var window = NewInspect();
        var panel = (HudPanel)window.Parent!;
        var swap = panel.FindChild<Brigid.Controls.Generic.IconButton>("swap_sides")!;
        var legend = window.LegendButton!;
        var group = window.GroupButton!;

        Assert.Same(panel, legend.Parent);
        Assert.Same(panel, group.Parent);
        Assert.Equal(swap.Y, legend.Y);
        Assert.Equal(swap.Y, group.Y);
        Assert.True(group.X < legend.X);
        Assert.True(legend.X < swap.X);
        Assert.Null(window.FindChild<Brigid.Controls.Generic.TextButton>("legend"));
    }

    //the group button shows G while the player's group is open, and a click asks to join; it shows a disabled X while the
    //group is closed, and a click sends nothing
    [Fact]
    public void TheGroupButtonShowsTheGroupStateAndAsksToJoin()
    {
        var window = NewInspect();
        var asked = new List<string>();
        window.GroupRequested += asked.Add;
        var group = window.GroupButton!;

        Assert.Equal("G", group.Text);
        group.OnMouseDown(new MouseDownEvent { Button = MouseButton.Left });
        group.OnClick(new ClickEvent { Button = MouseButton.Left });
        Assert.Empty(asked);

        window.Show(Profile());
        Assert.Equal("G", group.Text);
        Assert.True(group.Enabled);
        Assert.Equal("Ask to join the group", group.TooltipLines!()[0].Text);

        group.OnMouseDown(new MouseDownEvent { Button = MouseButton.Left });
        group.OnClick(new ClickEvent { Button = MouseButton.Left });
        Assert.Equal(["Ana"], asked);

        window.Show(Profile() with { Name = "Bran", GroupOpen = false });
        Assert.Equal("X", group.Text);
        Assert.False(group.Enabled);
        Assert.Equal("Group closed", group.TooltipLines!()[0].Text);

        group.OnMouseDown(new MouseDownEvent { Button = MouseButton.Left });
        group.OnClick(new ClickEvent { Button = MouseButton.Left });
        Assert.Equal(["Ana"], asked);

        window.Show(Profile() with { Name = "Cass" });
        Assert.True(group.Enabled);
    }

    //the Legend window shows another player's visible marks until it closes, then the player's own again
    [Fact]
    public void TheLegendWindowShowsAnotherPlayersMarksUntilItCloses()
    {
        var ownMark = new LegendMarkEntry("Joined the Order", Color.White);
        var hidden = new LegendMarkEntry("A secret", Color.Transparent);
        var own = new SelfProfile();
        own.Update("Priest", "", "", "", "Mileth", [ownMark, hidden]);
        var legend = new LegendWindowControl(own, _ => null);
        Owned.Add(legend);
        Assert.Equal([ownMark, hidden], legend.Marks);

        legend.ShowOther([Mark, hidden]);
        Assert.True(legend.ShowsOther);
        Assert.Equal([Mark], legend.Marks);

        legend.ShowOther([]);
        Assert.Empty(legend.Marks);
        Assert.True(legend.EmptyShown);

        legend.ShowOwn();
        Assert.False(legend.ShowsOther);
        Assert.Equal([ownMark, hidden], legend.Marks);
    }

    [Fact]
    public void AReputationRowShowsItsMarkAndAStandingOrQuestionMarks()
    {
        var plain = new ReputationEntry("Mileth", "Friendly");
        var champion = new ReputationEntry("Mileth", "Exalted", Champion: true);
        var lockedChampion = new ReputationEntry("Pravat", "Hostile", Champion: true, Locked: true);
        var hidden = new ReputationEntry("Suomi", "Neutral", Hidden: true);

        Assert.Equal(("Friendly", null), (plain.StandingShown, plain.MarkRole));
        Assert.Equal(ThemeRoles.IconReputationChampion, champion.MarkRole);
        Assert.Equal(("???", ThemeRoles.IconReputationLocked), (lockedChampion.StandingShown, lockedChampion.MarkRole));
        Assert.Equal("???", hidden.StandingShown);
    }

    //no packet sends standings yet: Factions and Cultures are empty, and Religion is not built
    [Fact]
    public void TheReputationTabsShowTheirEmptyLines()
    {
        var window = new ReputationWindowControl();
        window.SetBounds(new Rectangle(0, 0, 298, 311));
        Owned.Add(window);
        var tabs = window.FindChild<Brigid.Controls.Generic.TabStrip>("tabs")!;

        Assert.Equal(ReputationWindowControl.FACTIONS, window.ShownTab);
        Assert.Equal("No standings yet.", window.EmptyShown);

        tabs.FindChild<Brigid.Controls.Generic.SelectableTab>("tab_2")!.OnClick(new ClickEvent { Button = MouseButton.Left });
        Assert.Equal("Not yet implemented.", window.EmptyShown);

        window.SetStandings([new ReputationEntry("Mileth", "Friendly", Champion: true)], []);
        tabs.FindChild<Brigid.Controls.Generic.SelectableTab>("tab_0")!.OnClick(new ClickEvent { Button = MouseButton.Left });
        window.BindRowsNow();

        var row = window.Rows.Single(row => row.Visible);
        Assert.Equal(("Mileth", "Friendly", ThemeRoles.IconReputationChampion), (row.NameShown, row.StandingShown, row.MarkShown));
        Assert.Equal(string.Empty, window.EmptyShown);
    }

    [Fact]
    public void TheReputationMarksHaveBuiltInArt()
        => Assert.All(ThemeRoles.ReputationIcons, role => Assert.True(BuiltInArt.Has(role), role));

    //Inspect is a panel with no button; Reputation is in the row, between Community and Map
    [Fact]
    public void InspectHasNoButtonAndReputationFollowsCommunity()
    {
        Assert.Contains(HudWindows.Inspect, HudWindows.Unlisted);
        Assert.Equal(HudPanelSize.Compact, HudWindows.Inspect.Panel);
        Assert.Equal(Array.IndexOf(HudWindows.All, HudWindows.Community) + 1, Array.IndexOf(HudWindows.All, HudWindows.Reputation));
    }
}
