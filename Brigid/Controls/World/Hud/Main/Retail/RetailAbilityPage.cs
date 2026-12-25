#region
using Brigid.Definitions;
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
/// <param name="Columns">The cells of a row, which are also the number keys of the page.</param>
/// <param name="Left">The x of the first cell in the tab area.</param>
/// <param name="FirstKey">The number key of the first cell, from 0; each cell of the first row has the next key.</param>
internal sealed record RetailAbilityPage(string Name, HudTab Tab, bool IsSpell, int Page, int Columns, int Left, int FirstKey)
{
    /// <summary>The slots of a page of a book.</summary>
    public const int SLOTS = 36;

    /// <summary>The pages: two of each book, and a half of page 3 of each book on the Tools tab.</summary>
    public static readonly IReadOnlyList<RetailAbilityPage> All =
    [
        Whole("skills_tab", HudTab.Skills, false, 0),
        Whole("skills_alt_tab", HudTab.SkillsAlt, false, 1),
        Whole("spells_tab", HudTab.Spells, true, 0),
        Whole("spells_alt_tab", HudTab.SpellsAlt, true, 1),
        new("tool_skills", HudTab.Tools, false, 2, RetailTabLayout.TOOL_COLUMNS, RetailTabLayout.ABILITY_X, 0),
        new("tool_spells", HudTab.Tools, true, 2, RetailTabLayout.TOOL_COLUMNS, RetailTabLayout.TOOL_SPELL_X, RetailTabLayout.TOOL_COLUMNS)
    ];

    /// <summary>The slot of the book in cell <paramref name="index" />, from 1.</summary>
    public byte SlotAt(int index) => (byte)(Page * SLOTS + index + 1);

    /// <summary>The page of <paramref name="tab" /> and the slot of the book that number key <paramref name="key" /> (from 0) uses, or null.</summary>
    public static (bool IsSpell, byte Slot)? SlotOfKey(HudTab tab, int key)
    {
        foreach (var page in All)
            if ((page.Tab == tab) && (key >= page.FirstKey) && (key < page.FirstKey + page.Columns))
                return (page.IsSpell, page.SlotAt(key - page.FirstKey));

        return null;
    }

    private static RetailAbilityPage Whole(string name, HudTab tab, bool isSpell, int page)
        => new(name, tab, isSpell, page, RetailTabLayout.COLUMNS, RetailTabLayout.ABILITY_X, 0);
}
