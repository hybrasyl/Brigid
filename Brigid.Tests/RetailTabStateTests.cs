#region
using Brigid.Controls.World.Hud.Main.Retail;
using Brigid.Definitions;
using Brigid.Systems;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>BRIG-156 D-E13: the rules of the tab keys and of the expanded area on a retail layout.</summary>
[Collection("SettingsFiles")]
public sealed class RetailTabStateTests : IDisposable
{
    private readonly bool ShiftSetting = ClientSettings.UseShiftKeyForAltPanels;
    private readonly RetailTabState Tabs = new();
    private int Reactivated;

    public RetailTabStateTests()
    {
        ClientSettings.UseShiftKeyForAltPanels = true;
        Tabs.InventoryReactivated += () => Reactivated++;
    }

    public void Dispose() => ClientSettings.UseShiftKeyForAltPanels = ShiftSetting;

    [Theory]
    [InlineData(HudTab.Skills, false, HudTab.Skills)]
    [InlineData(HudTab.Skills, true, HudTab.SkillsAlt)]
    [InlineData(HudTab.Spells, false, HudTab.Spells)]
    [InlineData(HudTab.Spells, true, HudTab.SpellsAlt)]
    [InlineData(HudTab.Chat, false, HudTab.Chat)]
    [InlineData(HudTab.Chat, true, HudTab.MessageHistory)]
    [InlineData(HudTab.Stats, false, HudTab.Stats)]
    [InlineData(HudTab.Stats, true, HudTab.ExtendedStats)]
    [InlineData(HudTab.Tools, false, HudTab.Tools)]
    [InlineData(HudTab.Tools, true, HudTab.Tools)]
    public void AKeySelectsItsPageAndASecondPressKeepsIt(HudTab key, bool shift, HudTab shown)
    {
        Tabs.Activate(key, shift);
        Assert.Equal(shown, Tabs.ActiveTab);

        Tabs.Activate(key, shift);
        Assert.Equal(shown, Tabs.ActiveTab);
        Assert.Contains(RetailTabState.BaseOf(shown), RetailTabState.Row.Select(tab => tab.Tab));
    }

    [Theory]
    [InlineData(HudTab.Skills, HudTab.SkillsAlt)]
    [InlineData(HudTab.Spells, HudTab.SpellsAlt)]
    public void WithTheShiftSettingOffTheKeyStepsBetweenThePages(HudTab first, HudTab second)
    {
        ClientSettings.UseShiftKeyForAltPanels = false;

        foreach (var shown in new[] { first, second, first })
        {
            Tabs.Activate(first, shift: false);
            Assert.Equal(shown, Tabs.ActiveTab);
        }
    }

    [Fact]
    public void ASecondInventoryKeyAsksForTheEquipment()
    {
        Tabs.Activate(HudTab.Skills, shift: false);
        Tabs.Activate(HudTab.Inventory, shift: false);
        Assert.Equal((HudTab.Inventory, 0), (Tabs.ActiveTab, Reactivated));

        Tabs.Activate(HudTab.Inventory, shift: false);
        Assert.Equal((HudTab.Inventory, 1), (Tabs.ActiveTab, Reactivated));
    }

    [Fact]
    public void RegularExpandsOnlyTheInventoryAndAnotherTabEndsIt()
    {
        Assert.Equal(3, Tabs.Rows);
        Tabs.Activate(HudTab.Inventory, shift: true);
        Assert.Equal((true, 5), (Tabs.IsExpanded, Tabs.Rows));

        Tabs.Show(HudTab.Skills);
        Assert.Equal((false, 3), (Tabs.IsExpanded, Tabs.Rows));

        Tabs.ToggleExpand();
        Assert.False(Tabs.IsExpanded);

        Tabs.Show(HudTab.Inventory);
        Assert.False(Tabs.IsExpanded);
    }

    [Fact]
    public void MiniExpandsEachTabAndATabChangeKeepsIt()
    {
        Tabs.SetLayout(HudLayout.Mini);
        Tabs.Show(HudTab.Skills);
        Assert.Equal(1, Tabs.Rows);

        Tabs.ToggleExpand();
        Assert.Equal(3, Tabs.Rows);

        Tabs.Show(HudTab.Inventory);
        Assert.Equal(5, Tabs.Rows);

        Tabs.Show(HudTab.Chat);
        Assert.Equal(3, Tabs.Rows);
    }

    [Fact]
    public void ACollapseWorksOnceAndAChangeOfLayoutKeepsTheTab()
    {
        Tabs.SetLayout(HudLayout.Mini);
        Tabs.Show(HudTab.Spells);
        Tabs.ToggleExpand();

        Assert.True(Tabs.Collapse());
        Assert.False(Tabs.Collapse());

        Tabs.ToggleExpand();
        Tabs.SetLayout(HudLayout.Regular);
        Assert.Equal((HudTab.Spells, false), (Tabs.ActiveTab, Tabs.IsExpanded));
    }

    [Theory]
    [InlineData(HudLayout.Regular, HudTab.Inventory)]
    [InlineData(HudLayout.Mini, HudTab.Inventory)]
    [InlineData(HudLayout.Mini, HudTab.Spells)]
    [InlineData(HudLayout.Regular, HudTab.Chat)]
    public void ATradeShowsTheInventoryAtItsNormalSize(HudLayout layout, HudTab tab)
    {
        var tabs = new RetailTabState();
        tabs.SetLayout(layout);
        tabs.Show(tab);
        tabs.ToggleExpand();
        tabs.ShowNormalInventory();

        Assert.Equal((HudTab.Inventory, false), (tabs.ActiveTab, tabs.IsExpanded));
    }
}
