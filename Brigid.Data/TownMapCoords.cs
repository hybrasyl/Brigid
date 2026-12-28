#region
using System.Text;
#endregion

namespace Brigid.Data;

/// <summary>
///     One line of <c>_tcoord.txt</c>. <see cref="X" /> is the town image's left offset in the frame, and
///     <see cref="ImageX" /> is that offset as a positive number. The file writes the sign three ways for the same
///     meaning: <c>-74,71</c>, <c>- 74,71</c> (a space after the minus) and <c>120 101</c> (no sign).
/// </summary>
public readonly record struct TownMapEntry(int MapId, int X, int Y, int TileWidth, int TileHeight)
{
    public int ImageX => Math.Abs(X);
}

/// <summary>
///     The legacy town map table, <c>_tcoord.txt</c> in <c>national.dat</c>: for each map with a town map, the offset of the
///     town image in the frame and the map's size in tiles. It is read once. The town map of the retail layouts and the Map window of
///     the new HUD (BRIG-202) use it.
/// </summary>
public static class TownMapCoords
{
    /// <summary>The size of the legacy town map frame, and of a 1x <c>town_maps</c> image.</summary>
    public const int FRAME_WIDTH = 568;

    public const int FRAME_HEIGHT = 406;

    /// <summary>The top of the icon bar (<c>_t_icon.spf</c>) in the frame; the bar is centred across it.</summary>
    public const int ICON_BAR_Y = 301;

    /// <summary>The top of the map's name (<c>_t{mapId}n.spf</c>) in the frame; the name is centred across it.</summary>
    public const int NAME_Y = 24;

    /// <summary>
    ///     The standard inner cutout of the parchment frame, where the town map baker draws the map: 460 × 260, centred
    ///     across the frame and 25 px below its centre, so that it is clear of the scroll banner.
    /// </summary>
    public static (int X, int Y, int Width, int Height) Cutout { get; } = ((FRAME_WIDTH - 460) / 2, (FRAME_HEIGHT - 260) / 2 + 25, 460, 260);

    private static List<TownMapEntry>? Entries;

    /// <summary>The line of <paramref name="mapId" />, or null when the map has no legacy town map.</summary>
    public static TownMapEntry? Find(ushort mapId)
    {
        Entries ??= Load();

        foreach (var entry in Entries)
            if (entry.MapId == mapId)
                return entry;

        return null;
    }

    private static List<TownMapEntry> Load()
    {
        List<TownMapEntry> entries = [];

        if (!DatArchives.National.TryGetValue("_tcoord.txt", out var file))
            return entries;

        var text = Encoding.GetEncoding(949).GetString(file.ToSpan());

        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (ParseLine(line) is { } entry)
                entries.Add(entry);

        return entries;
    }

    /// <summary>Parses one <c>_tcoord.txt</c> line: map id, x, y, tile width, tile height. Returns null for a line with fewer numbers.</summary>
    internal static TownMapEntry? ParseLine(string line)
    {
        var numbers = ExtractNumbers(line);

        if (numbers.Count < 5)
            return null;

        return new TownMapEntry(numbers[0], numbers[1], numbers[2], numbers[3], numbers[4]);
    }

    private static List<int> ExtractNumbers(string line)
    {
        var numbers = new List<int>();
        var i = 0;

        while (i < line.Length)
        {
            if (!char.IsDigit(line[i]) && (line[i] != '-'))
            {
                i++;

                continue;
            }

            var start = i;

            if (line[i] == '-')
            {
                if (((i + 1) < line.Length) && char.IsDigit(line[i + 1]))
                    i++;
                else
                {
                    i++;

                    continue;
                }
            }

            while ((i < line.Length) && char.IsDigit(line[i]))
                i++;

            if (int.TryParse(line.AsSpan(start, i - start), out var value))
                numbers.Add(value);
        }

        return numbers;
    }
}
