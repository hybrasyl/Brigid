#region
using Chaos.Geometry.Abstractions;
using DALib.Data;
using GridSearch = Chaos.Pathfinding.Pathfinder;
#endregion

namespace Brigid.Systems;

/// <summary>
///     The route grid of the loaded map: the path search over its walls, and its water tiles. A door that opens or closes
///     makes the grid stale (<see cref="DoorChanged" />), and the next route makes it again one time: a wide door comes as
///     one packet for each panel, and the grid of the largest map takes about 9 ms to make.
/// </summary>
/// <param name="build">Makes the grid from the tiles of a map.</param>
internal sealed class RouteGrid(Func<MapFile, (GridSearch Search, List<IPoint> WaterTiles)> build)
{
    //null while a door changed since the grid was made
    private (GridSearch Search, List<IPoint> WaterTiles)? Grid;
    private MapFile? Map;

    /// <summary>True when a map is loaded, so a route can be made.</summary>
    public bool IsReady => Map is not null;

    /// <summary>The path search over the walls that the map has now, or null with no map.</summary>
    public GridSearch? Search => Current?.Search;

    /// <summary>The water tiles of the map; none with no map.</summary>
    public IReadOnlyList<IPoint> WaterTiles => Current?.WaterTiles ?? [];

    private (GridSearch Search, List<IPoint> WaterTiles)? Current => Map is null ? null : Grid ??= build(Map);

    /// <summary>Forgets the map: a route on the grid of the last map reads past the edge of a smaller one.</summary>
    public void Clear()
    {
        Map = null;
        Grid = null;
    }

    /// <summary>Makes the grid of <paramref name="map" /> now, while the loading bar shows.</summary>
    public void Load(MapFile map)
    {
        Map = map;
        Grid = build(map);
    }

    /// <summary>A door of the map changed its tile.</summary>
    public void DoorChanged() => Grid = null;
}
