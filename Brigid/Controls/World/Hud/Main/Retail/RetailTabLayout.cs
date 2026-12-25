#region
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main.Retail;

/// <summary>
///     The places of the parts of a tab, in the tab area of a retail layout, for the 1, 3 or 5 rows that the area shows
///     (<see cref="RetailTabState.Rows" />). They are the places of the retail panels.
/// </summary>
internal static class RetailTabLayout
{
    /// <summary>The cells of a row of the Inventory, Skills or Spells tab.</summary>
    public const int COLUMNS = 12;

    /// <summary>The cells of a row of one half of the Tools tab.</summary>
    public const int TOOL_COLUMNS = 6;

    public const int ABILITY_X = 8;
    public const int TOOL_SPELL_X = 224;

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

    public static Rectangle InventoryCell(int index, int rows) => Cell(index, COLUMNS, 7, 5, rows);

    public static Rectangle AbilityCell(int index, int columns, int left, int rows) => Cell(index, columns, left, 6, rows);

    private static Rectangle Cell(int index, int columns, int left, int top, int rows)
        => new(left + index % columns * PITCH_X, top + (rows == 1 ? ONE_ROW_DROP : 0) + index / columns * PITCH_Y, SLOT, SLOT);

    /// <summary>The chat lines in the area.</summary>
    public static Rectangle ChatLines(int rows)
    {
        var layout = rows == 1 ? RetailHudRects.Mini : RetailHudRects.Regular;
        var lines = layout.ChatLines;
        lines.Offset(-layout.TabArea.X, -layout.TabArea.Y);

        return lines;
    }
}
