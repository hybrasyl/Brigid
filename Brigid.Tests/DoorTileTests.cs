using Brigid.Screens;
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

        Assert.True(WorldScreen.SetDoorTile(tile, closed: false));
        Assert.Equal(OPEN, tile.LeftForeground);
    }

    [Fact]
    public void AClosingDoorTakesTheClosedTile_OnEitherSide()
    {
        var tile = TileWith(0, OPEN);

        Assert.True(WorldScreen.SetDoorTile(tile, closed: true));
        Assert.Equal(CLOSED, tile.RightForeground);
    }

    [Fact]
    public void ADoorAlreadyInItsState_DoesNotChangeTheMap()
    {
        var tile = TileWith(OPEN);

        Assert.False(WorldScreen.SetDoorTile(tile, closed: false));
        Assert.Equal(OPEN, tile.LeftForeground);
    }

    [Fact]
    public void ATileThatIsNoDoor_DoesNotChangeTheMap()
        => Assert.False(WorldScreen.SetDoorTile(TileWith(5, 6), closed: true));
}
