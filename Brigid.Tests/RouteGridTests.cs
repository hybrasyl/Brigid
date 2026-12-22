using Brigid.Systems;
using Chaos.Geometry.Abstractions;
using Chaos.Pathfinding;
using DALib.Data;
using Xunit;
using GridSearch = Chaos.Pathfinding.Pathfinder;
using Point = Chaos.Geometry.Point;

namespace Brigid.Tests;

// BRIG-228 (review of #96): a wide door comes as one packet for each panel, and each packet made the route grid of the
// whole map again. The grid is now made one time, at the next route.
public sealed class RouteGridTests
{
    private readonly MapFile Map = new(4, 4);
    private readonly RouteGrid Routes;
    private int Builds;

    public RouteGridTests() => Routes = new RouteGrid(Build);

    private (GridSearch, List<IPoint>) Build(MapFile map)
    {
        Builds++;

        return (new GridSearch(new GridDetails { Width = map.Width, Height = map.Height, Walls = [], BlockingReactors = [] }), [new Point(Builds, 0)]);
    }

    [Fact]
    public void TheDoorsOfAFrameMakeTheGridOnce_AtTheNextRoute()
    {
        Routes.Load(Map);
        var first = Routes.Search;

        for (var panel = 0; panel < 4; panel++)
            Routes.DoorChanged();

        Assert.Equal(1, Builds);
        Assert.NotSame(first, Routes.Search);
        Assert.Equal(2, Routes.WaterTiles.Single().X);
        Assert.Equal(2, Builds);
    }

    [Fact]
    public void TheWaterTilesOfAChangedDoorAreNew_AlsoWhenTheyAreReadFirst()
    {
        Routes.Load(Map);
        Routes.DoorChanged();

        Assert.Equal(2, Routes.WaterTiles.Single().X);
    }

    [Fact]
    public void ANewMapHasNoRouteUntilItLoads()
    {
        Routes.Load(Map);
        Routes.Clear();
        Routes.DoorChanged();

        Assert.False(Routes.IsReady);
        Assert.Null(Routes.Search);
        Assert.Empty(Routes.WaterTiles);
        Assert.Equal(1, Builds);

        Routes.Load(Map);

        Assert.True(Routes.IsReady);
        Assert.NotNull(Routes.Search);
        Assert.Equal(2, Builds);
    }
}
