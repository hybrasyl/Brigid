#region
using Brigid.Controls.Generic;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Popups;

/// <summary>The tooltip lines of an item of the player (BRIG-125), which the tooltip of the HUD shows.</summary>
internal static class ItemTooltip
{
    //the blue carries meaning, so it is not a theme colour
    private static readonly Color DurabilityColor = new(100, 149, 237);

    /// <summary>The lines of an item: its name, and its durability in the literal blue when it has one.</summary>
    public static IReadOnlyList<TooltipLine> LinesOf(string itemName, int currentDurability, int maxDurability)
        => maxDurability > 0
            ? [TooltipLine.Themed(itemName, ThemeRoles.Text), TooltipLine.Literal($"{currentDurability}/{maxDurability}", DurabilityColor)]
            : [TooltipLine.Themed(itemName, ThemeRoles.Text)];
}
