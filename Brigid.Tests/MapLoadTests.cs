using Brigid.Data;
using Brigid.Systems;
using Chaos.Pathfinding;
using DALib.Data;
using Xunit;
using GridSearch = Chaos.Pathfinding.Pathfinder;

namespace Brigid.Tests;

// BRIG-228 (review of #98): the load of a map holds the order of its rows, its doors and its route grid, so a door state
// that comes while the rows stream in is not lost and does not change the rows.
public sealed class MapLoadTests
{
    private const ushort CLOSED = 1993;
    private const ushort OPEN = 1996;

    private readonly MapFile Map = new(1, 2);
    private readonly MapLoad Load;

    //the door tile that each route grid was made from
    private readonly List<int> GridDoors = [];

    public MapLoadTests()
    {
        Load = new MapLoad(map =>
        {
            GridDoors.Add(map.Tiles[0, 0].LeftForeground);

            return (new GridSearch(new GridDetails { Width = map.Width, Height = map.Height, Walls = [], BlockingReactors = [] }), []);
        });

        Map.Tiles[0, 0] = new MapTile();
        Map.Tiles[0, 1] = new MapTile();
        Load.Begin();
    }

    //a row of one tile with a closed door on its left foreground
    private static byte[] DoorRow => [0, 0, CLOSED >> 8, CLOSED & 0xFF, 0, 0];

    private int Door(int y) => Map.Tiles[0, y].LeftForeground;

    [Fact]
    public void ADoorStateDuringTheRows_WaitsForTheLastRow_AndIsOnTheTilesBeforeTheyAreDrawn()
    {
        Load.StreamRows(Map);
        Load.Rows!.Receive(0, DoorRow);

        //one door in a row that came, and one in a row that did not
        Load.SetDoor(Map, 0, 0, closed: false);
        Load.SetDoor(Map, 0, 1, closed: false);

        Assert.Equal(MapStreamStatus.Complete, Load.Rows.Receive(1, DoorRow).Stream);

        //the checksum reads the tiles that the server sent
        Assert.Equal((CLOSED, CLOSED), (Door(0), Door(1)));

        (int, int)? drawn = null;
        Load.Finish(Map, _ => drawn = (Door(0), Door(1)));

        Assert.Equal((OPEN, OPEN), drawn);
        Assert.Equal([OPEN], GridDoors);

        //the wait is over, so a door that closes now does not wait
        Load.SetDoor(Map, 0, 0, closed: true);
        Assert.Equal(CLOSED, Door(0));
    }

    [Fact]
    public void ADoorStateOnALoadedMap_ChangesItsTile_AndTheNextRoute()
    {
        Map.Tiles[0, 0].LeftForeground = CLOSED;
        Load.Finish(Map, static _ => { });

        Load.SetDoor(Map, 0, 0, closed: false);

        Assert.Equal(OPEN, Door(0));
        Assert.NotNull(Load.Routes.Search);
        Assert.Equal([CLOSED, OPEN], GridDoors);
    }

    [Fact]
    public void AnotherMap_StartsWithNoRowsDoorsOrRoute()
    {
        Load.Finish(Map, static _ => { });
        Load.StreamRows(Map);
        Load.SetDoor(Map, 0, 0, closed: false);

        Load.Begin();

        Assert.Null(Load.Rows);
        Assert.False(Load.Doors.TryGetClosed(0, 0, out _));
        Assert.False(Load.Routes.IsReady);
    }
}
