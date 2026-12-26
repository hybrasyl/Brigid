#region
using Brigid.Extensions;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main.Retail;

/// <summary>
///     The places of the parts of a tab, in the tab area of a retail layout, for the 1, 3 or 5 rows that the area shows
///     (<see cref="RetailTabState.Rows" />). They are near the places of the retail panels, but
///     the cells of each tab are at the same place, so they do not move at a change of tab.
/// </summary>
internal static class RetailTabLayout
{
    /// <summary>The cells of a row of the Inventory, Skills or Spells tab.</summary>
    public const int COLUMNS = 12;

    /// <summary>The cells of a row of one half of the Tools tab.</summary>
    public const int TOOL_COLUMNS = 6;

    public const int LEFT = 8;
    public const int TOOL_SPELL_X = 224;

    private const int TOP = 5;
    private const int SLOT = 32;
    private const int PITCH_X = 36;
    private const int PITCH_Y = 33;

    //the one row of Mini has more space above it
    private const int ONE_ROW_DROP = 4;

    /// <summary>The height of the area. Its bottom stays at the bottom of the area of the layout.</summary>
    public static int Height(int rows)
        => rows switch
        {
            1 => 46,
            3 => 108,
            _ => 174
        };

    /// <summary>The area of the tab for <paramref name="rows" />, which grows up from <paramref name="normal" />.</summary>
    public static Rectangle AreaOf(Rectangle normal, int rows) => new(normal.X, normal.Bottom - Height(rows), normal.Width, Height(rows));

    /// <summary>The cell <paramref name="index" /> of a tab with <paramref name="columns" /> cells in a row, the first at <paramref name="left" />.</summary>
    public static Rectangle Cell(int index, int rows, int columns = COLUMNS, int left = LEFT)
        => new(left + index % columns * PITCH_X, TOP + (rows == 1 ? ONE_ROW_DROP : 0) + index / columns * PITCH_Y, SLOT, SLOT);

    /// <summary>The line between the skills and the spells of the Tools tab, in the space between their cells.</summary>
    public static Rectangle ToolDivider(int rows)
    {
        var skills = Cell(TOOL_COLUMNS - 1, rows);

        return new Rectangle((skills.Right + TOOL_SPELL_X) / 2 - 1, skills.Y, 2, (rows - 1) * PITCH_Y + SLOT);
    }

    /// <summary>The chat lines in the area.</summary>
    public static Rectangle ChatLines(int rows)
    {
        var layout = rows == 1 ? RetailHudRects.Mini : RetailHudRects.Regular;

        return layout.ChatLines.RelativeTo(layout.TabArea.Location);
    }
}
