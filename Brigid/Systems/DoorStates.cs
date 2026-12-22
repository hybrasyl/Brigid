#region
using Brigid.Definitions;
using DALib.Data;
#endregion

namespace Brigid.Systems;

/// <summary>
///     The doors of the map that the server gave the state of. The state goes on the tiles of the map as a door
///     foreground (<see cref="DoorTable" />), and the door menu reads it for its label. While the rows of a map stream in,
///     a state waits (<see cref="Apply" />): a row that comes after it would put the door of the map file back, and a door
///     in a row that came before it would make the map fail its checksum.
/// </summary>
internal sealed class DoorStates
{
    private readonly Dictionary<(int X, int Y), bool> Closed = [];

    /// <summary>Forgets the doors: another map.</summary>
    public void Clear() => Closed.Clear();

    /// <summary>The state that the server gave for the door at a tile; false when it gave none.</summary>
    public bool TryGetClosed(int x, int y, out bool closed) => Closed.TryGetValue((x, y), out closed);

    /// <summary>
    ///     Takes the state of a door, and puts it on its tile, but not while the rows of the map stream in
    ///     (<paramref name="rowsWait" />). A tile outside the map changes nothing. True when a foreground changed.
    /// </summary>
    public bool Set(MapFile map, int x, int y, bool closed, bool rowsWait)
    {
        if ((x < 0) || (y < 0) || (x >= map.Width) || (y >= map.Height))
            return false;

        //kept before the tile changes, so the menu shows the server's state also for a door that DoorTable does not know
        Closed[(x, y)] = closed;

        return !rowsWait && SetTile(map.Tiles[x, y], closed);
    }

    /// <summary>Puts each state that the server gave on its tile, when the rows of the map are in.</summary>
    public void Apply(MapFile map)
    {
        foreach (var ((x, y), closed) in Closed)
            SetTile(map.Tiles[x, y], closed);
    }

    /// <summary>
    ///     Gives the foregrounds of <paramref name="tile" /> the closed or the open door tile of <see cref="DoorTable" />.
    ///     True when a foreground changed.
    /// </summary>
    internal static bool SetTile(MapTile tile, bool closed)
    {
        var left = closed ? DoorTable.GetClosedTileId(tile.LeftForeground) : DoorTable.GetOpenTileId(tile.LeftForeground);
        var right = closed ? DoorTable.GetClosedTileId(tile.RightForeground) : DoorTable.GetOpenTileId(tile.RightForeground);

        if (left.HasValue)
            tile.LeftForeground = left.Value;

        if (right.HasValue)
            tile.RightForeground = right.Value;

        return left.HasValue || right.HasValue;
    }
}
