#region
using Brigid.Definitions;
using Brigid.Rendering;
#endregion

namespace Brigid.Controls.World.Hud.Main.Retail;

/// <summary>
///     The slots of a book that a tab of a retail layout shows, and the number keys that use them. The grids and the
///     number keys (<see cref="Screens.WorldScreen.TabSlotUseOf" />) read this one table.
/// </summary>
/// <param name="Name">The name of the grid.</param>
/// <param name="Tab">The tab that shows the page.</param>
/// <param name="IsSpell">True for the spell book, false for the skill book.</param>
/// <param name="Page">The page of the book, from 0.</param>
/// <param name="Columns">The cells of a row.</param>
/// <param name="Left">The x of the first cell in the tab area.</param>
internal sealed record RetailAbilityPage(string Name, HudTab Tab, bool IsSpell, int Page, int Columns, int Left)
{
    /// <summary>The slots of a page of a book.</summary>
    public const int SLOTS = 36;

    /// <summary>True when the number keys use the cells of the first row; the Tools tab takes no number key.</summary>
    public bool HasKeys => Tab != HudTab.Tools;

    /// <summary>The icon in the slot that takes nothing: that of the book on the Tools tab, whose two halves look the same; else null.</summary>
    public string? BlankRole => HasKeys ? null : IsSpell ? ThemeRoles.IconTabSpells : ThemeRoles.IconTabSkills;

    //the last cell of the Tools tab for each book, which the server leaves empty as it does 36 and 72
    private const int LAST_TOOL_SLOT = 90;

    /// <summary>False for a slot of the wire that never holds an ability: 36, 72 and 90.</summary>
    public static bool HoldsAbility(byte slot) => (slot % SLOTS != 0) && (slot < LAST_TOOL_SLOT);

    /// <summary>The pages: two of each book, and a half of page 3 of each book on the Tools tab.</summary>
    public static readonly IReadOnlyList<RetailAbilityPage> All =
    [
        Whole("skills_tab", HudTab.Skills, false, 0),
        Whole("skills_alt_tab", HudTab.SkillsAlt, false, 1),
        Whole("spells_tab", HudTab.Spells, true, 0),
        Whole("spells_alt_tab", HudTab.SpellsAlt, true, 1),
        new("tool_skills", HudTab.Tools, false, 2, RetailTabLayout.TOOL_COLUMNS, RetailTabLayout.LEFT),
        new("tool_spells", HudTab.Tools, true, 2, RetailTabLayout.TOOL_COLUMNS, RetailTabLayout.TOOL_SPELL_X)
    ];

    /// <summary>The slot of the book in cell <paramref name="index" />, from 1.</summary>
    public byte SlotAt(int index) => (byte)(Page * SLOTS + index + 1);

    /// <summary>The page of <paramref name="tab" /> and the slot of the book that number key <paramref name="key" /> (from 0) uses, or null.</summary>
    public static (bool IsSpell, byte Slot)? SlotOfKey(HudTab tab, int key)
    {
        foreach (var page in All)
            if ((page.Tab == tab) && page.HasKeys && (key >= 0) && (key < page.Columns))
                return (page.IsSpell, page.SlotAt(key));

        return null;
    }

    private static RetailAbilityPage Whole(string name, HudTab tab, bool isSpell, int page)
        => new(name, tab, isSpell, page, RetailTabLayout.COLUMNS, RetailTabLayout.LEFT);
}
