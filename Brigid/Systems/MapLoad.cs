#region
using Brigid.Data;
using Chaos.Geometry.Abstractions;
using DALib.Data;
using GridSearch = Chaos.Pathfinding.Pathfinder;
#endregion

namespace Brigid.Systems;

/// <summary>
///     The load of one map: the rows that the server streams, the doors that it gave the state of, and the route grid.
///     It holds the order of the three. A door state waits while the rows stream in, and goes on its tile before the tiles
///     are drawn and before the route grid is made from them.
/// </summary>
/// <param name="buildRoutes">Makes the route grid from the tiles of a map.</param>
internal sealed class MapLoad(Func<MapFile, (GridSearch Search, List<IPoint> WaterTiles)> buildRoutes)
{
    /// <summary>The door states that the server gave for this map.</summary>
    public DoorStates Doors { get; } = new();

    /// <summary>The route grid; not ready while the map loads.</summary>
    public RouteGrid Routes { get; } = new(buildRoutes);

    /// <summary>The rows of the map that the server streams, or null when no map-data wait is active.</summary>
    public MapRowTracker? Rows { get; private set; }

    /// <summary>
    ///     Another map starts to load. The route grid is the old map's until <see cref="Finish" /> makes the new one, and a
    ///     route on it reads past the edge of a smaller grid, so it goes now.
    /// </summary>
    public void Begin()
    {
        Routes.Clear();
        Rows = null;
        Doors.Clear();
    }

    /// <summary>The server streams the rows of <paramref name="map" />.</summary>
    public void StreamRows(MapFile map) => Rows = new MapRowTracker(map);

    /// <summary>
    ///     Takes the state of a door of <paramref name="map" />. A door that changes its tile makes the route grid stale:
    ///     else a route never goes through a door that opened (BRIG-214).
    /// </summary>
    public void SetDoor(MapFile map, int x, int y, bool closed)
    {
        if (Doors.Set(map, x, y, closed, rowsWait: Rows is not null))
            Routes.DoorChanged();
    }

    /// <summary>
    ///     The tiles of <paramref name="map" /> are in, complete or not: ends the map-data wait, puts the door states on the
    ///     tiles, calls <paramref name="preload" />, which draws from them, then makes the route grid.
    /// </summary>
    public void Finish(MapFile map, Action<MapFile> preload)
    {
        Rows = null;
        Doors.Apply(map);
        preload(map);
        Routes.Load(map);
    }
}
