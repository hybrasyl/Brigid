#region
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Systems;
using Brigid.Systems.Keybinds;
#endregion

namespace Brigid.Controls.World.Hud.Main.Retail;

/// <summary>A tab of the row: it shows its icon, and the tooltip gives the name.</summary>
internal sealed record RetailTab(HudTab Tab, string Icon, string Name, CommandId Command);

/// <summary>
///     The tab of a retail layout that shows, and whether its area is expanded (BRIG-156 D-E13), with the rules of the
///     retail tab keys. Regular expands only the Inventory, and another tab ends it. Mini shows one row and expands each
///     tab, and the expanded state stays at a change of the tab.
/// </summary>
internal sealed class RetailTabState
{
    /// <summary>The tabs of the row, in the order of <see cref="RetailHudRects.Tabs" />.</summary>
    public static readonly IReadOnlyList<RetailTab> Row =
    [
        new(HudTab.Inventory, ThemeRoles.IconTabInventory, "Inventory", CommandId.World_TabInventory),
        new(HudTab.Skills, ThemeRoles.IconTabSkills, "Skills", CommandId.World_TabSkills),
        new(HudTab.Spells, ThemeRoles.IconTabSpells, "Spells", CommandId.World_TabSpells),
        new(HudTab.Chat, ThemeRoles.IconTabChat, "Chat", CommandId.World_TabChat),
        new(HudTab.Stats, ThemeRoles.IconTabStats, "Stats", CommandId.World_TabStats),
        new(HudTab.Tools, ThemeRoles.IconTabTools, "Tools", CommandId.World_TabTools)
    ];

    private bool Expanded;

    /// <summary>The retail layout that shows; New keeps the last one.</summary>
    public HudLayout Layout { get; private set; } = HudLayout.Regular;

    public HudTab ActiveTab { get; private set; } = HudTab.Inventory;

    /// <summary>True while the tab area is larger than its place in the layout.</summary>
    public bool IsExpanded => Expanded && CanExpand;

    //Regular shows three rows, which are all of each tab but the Inventory
    private bool CanExpand => (Layout == HudLayout.Mini) || (ActiveTab == HudTab.Inventory);

    /// <summary>The rows of slots that the area has room for: 1, 3 or 5. It sets the height and the layout of each tab.</summary>
    public int Rows
        => !IsExpanded ? Layout == HudLayout.Mini ? 1 : 3
            : ActiveTab == HudTab.Inventory ? 5
            : 3;

    /// <summary>The tab, the expanded state or the layout changed.</summary>
    public event Action? Changed;

    /// <summary>The player used a tab key or clicked a tab, after its change; also for the tab that shows already.</summary>
    public event Action? Activated;

    /// <summary>The Inventory key or tab again while the Inventory shows: the world screen opens the equipment.</summary>
    public event ClickedHandler? InventoryReactivated;

    /// <summary>The tab of the row that shows for <paramref name="tab" />: a second page belongs to the tab of its first page.</summary>
    public static HudTab BaseOf(HudTab tab)
        => tab switch
        {
            HudTab.SkillsAlt      => HudTab.Skills,
            HudTab.SpellsAlt      => HudTab.Spells,
            HudTab.MessageHistory => HudTab.Chat,
            HudTab.ExtendedStats  => HudTab.Stats,
            _                     => tab
        };

    /// <summary>Changes to a layout with its normal area; the tab stays.</summary>
    public void SetLayout(HudLayout layout)
    {
        Layout = layout;
        Expanded = false;
        Changed?.Invoke();
    }

    /// <summary>
    ///     A tab key or a click on a tab of <see cref="Row" />. Shift shows the second page of the tab, and expands the Inventory. With
    ///     <see cref="ClientSettings.UseShiftKeyForAltPanels" /> off, the key of Skills or Spells steps between the two pages.
    /// </summary>
    public void Activate(HudTab tab, bool shift)
    {
        switch (tab)
        {
            case HudTab.Inventory when shift:
                Show(HudTab.Inventory);
                ToggleExpand();

                break;

            case HudTab.Inventory when ActiveTab == HudTab.Inventory:
                InventoryReactivated?.Invoke();

                break;

            case HudTab.Skills:
                Show(ShowsSecondPage(HudTab.Skills, shift) ? HudTab.SkillsAlt : HudTab.Skills);

                break;

            case HudTab.Spells:
                Show(ShowsSecondPage(HudTab.Spells, shift) ? HudTab.SpellsAlt : HudTab.Spells);

                break;

            case HudTab.Chat:
                Show(shift ? HudTab.MessageHistory : HudTab.Chat);

                break;

            case HudTab.Stats:
                Show(shift ? HudTab.ExtendedStats : HudTab.Stats);

                break;

            default:
                Show(tab);

                break;
        }

        Activated?.Invoke();
    }

    public void Show(HudTab tab)
    {
        //the Inventory of Regular opens again at its normal size
        if ((Layout == HudLayout.Regular) && (tab != HudTab.Inventory))
            Expanded = false;

        ActiveTab = tab;
        Changed?.Invoke();
    }

    /// <summary>Shows the Inventory at its normal size.</summary>
    public void ShowNormalInventory()
    {
        Expanded = false;
        Show(HudTab.Inventory);
    }

    /// <summary>Expands the area, or makes it normal again; a tab that Regular does not expand does not change.</summary>
    public void ToggleExpand()
    {
        if (!CanExpand)
            return;

        Expanded = !Expanded;
        Changed?.Invoke();
    }

    /// <summary>Makes an expanded area normal. Returns false when it was normal.</summary>
    public bool Collapse()
    {
        if (!IsExpanded)
            return false;

        ToggleExpand();

        return true;
    }

    private bool ShowsSecondPage(HudTab first, bool shift) => shift || (!ClientSettings.UseShiftKeyForAltPanels && (ActiveTab == first));
}
