using Brigid.Definitions;
using Brigid.Screens;
using Brigid.Systems;
using DALib.Data;
using Xunit;

namespace Brigid.Tests;

// BRIG-214: a door packet swaps the door's foreground tiles, and a swap that changes a tile after the map loaded makes
// the route grid again, so a route goes through a door that opened.
public sealed class DoorTileTests
{
    private const ushort CLOSED = 1993;
    private const ushort OPEN = 1996;

    private static MapTile TileWith(ushort left, ushort right = 0) => new() { LeftForeground = left, RightForeground = right };

    [Fact]
    public void AnOpeningDoorTakesTheOpenTile_AndChangesTheMap()
    {
        var tile = TileWith(CLOSED);

        Assert.True(DoorStates.SetTile(tile, closed: false));
        Assert.Equal(OPEN, tile.LeftForeground);
    }

    [Fact]
    public void AClosingDoorTakesTheClosedTile_OnEitherSide()
    {
        var tile = TileWith(0, OPEN);

        Assert.True(DoorStates.SetTile(tile, closed: true));
        Assert.Equal(CLOSED, tile.RightForeground);
    }

    [Fact]
    public void ADoorAlreadyInItsState_DoesNotChangeTheMap()
    {
        var tile = TileWith(OPEN);

        Assert.False(DoorStates.SetTile(tile, closed: false));
        Assert.Equal(OPEN, tile.LeftForeground);
    }

    // A retail server gives no answer to a door click that names the wrong layer, so an N/S door, whose panel is in the
    // right foreground, did not open.
    [Theory]
    [InlineData(CLOSED, 0, 0)]
    [InlineData(OPEN, 5, 0)]
    [InlineData(0, 2776, 1)]
    [InlineData(5, 2783, 1)]
    public void ADoorClickNamesTheLayerOfThePanel(int left, int right, int layer)
    {
        Assert.Equal((byte)layer, DoorTable.DoorLayerOf((ushort)left, (ushort)right));
        Assert.Equal((byte)layer, WorldScreen.ClickLayerOf(TileWith((ushort)left, (ushort)right)));
    }

    [Fact]
    public void ATileThatIsNoDoor_HasNoDoorLayer()
    {
        Assert.Null(DoorTable.DoorLayerOf(5, 6));
        Assert.Equal(1, WorldScreen.ClickLayerOf(TileWith(5, 6)));
    }

    [Fact]
    public void ATileThatIsNoDoor_DoesNotChangeTheMap()
        => Assert.False(DoorStates.SetTile(TileWith(5, 6), closed: true));

    private static MapFile MapWithDoorAt(int x, int y)
    {
        var map = new MapFile(3, 3);

        for (var ty = 0; ty < 3; ty++)
            for (var tx = 0; tx < 3; tx++)
                map.Tiles[tx, ty] = TileWith(0);

        map.Tiles[x, y] = TileWith(CLOSED);

        return map;
    }

    //review of #96: a state that came before its row went to an empty tile, and the row then put the closed door in
    [Fact]
    public void AStateThatComesWhileTheRowsStreamIn_GoesOnTheMapWhenTheRowsAreIn()
    {
        var map = MapWithDoorAt(1, 2);
        var doors = new DoorStates();

        Assert.False(doors.Set(map, 1, 2, closed: false, rowsWait: true));

        //the map keeps the tiles of the server until its checksum is read
        Assert.Equal(CLOSED, map.Tiles[1, 2].LeftForeground);
        Assert.True(doors.TryGetClosed(1, 2, out var closed));
        Assert.False(closed);

        doors.Apply(map);
        Assert.Equal(OPEN, map.Tiles[1, 2].LeftForeground);

        //again, as for a map that also took the state at the packet
        doors.Apply(map);
        Assert.Equal(OPEN, map.Tiles[1, 2].LeftForeground);
    }

    [Fact]
    public void AStateOnALoadedMap_GoesOnItsTileAtOnce()
    {
        var map = MapWithDoorAt(1, 2);

        Assert.True(new DoorStates().Set(map, 1, 2, closed: false, rowsWait: false));
        Assert.Equal(OPEN, map.Tiles[1, 2].LeftForeground);
    }

    [Fact]
    public void ADoorOutsideTheMap_IsNotKept()
    {
        var doors = new DoorStates();

        Assert.False(doors.Set(MapWithDoorAt(1, 2), 3, 0, closed: false, rowsWait: false));
        Assert.False(doors.TryGetClosed(3, 0, out _));
    }

    [Fact]
    public void AnotherMapForgetsTheDoors()
    {
        var doors = new DoorStates();
        doors.Set(MapWithDoorAt(1, 2), 1, 2, closed: false, rowsWait: true);
        doors.Clear();

        var next = MapWithDoorAt(1, 2);
        doors.Apply(next);

        Assert.Equal(CLOSED, next.Tiles[1, 2].LeftForeground);
    }
}
