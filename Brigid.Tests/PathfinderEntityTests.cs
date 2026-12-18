using Chaos.Geometry;
using Chaos.Geometry.Abstractions;
using Chaos.Pathfinding;
using Xunit;
using Pathfinder = Brigid.Systems.Pathfinder;

namespace Brigid.Tests;

/// <summary>
///     BRIG-214: a chase searches again every 100 ms, so its search stays within
///     <see cref="Pathfinder.ENTITY_SEARCH_RADIUS" /> tiles of the player. Only a route that ends beside the target is a
///     route: the one step that the external pathfinder gives when it finds none is no route, and a real route wins over
///     it.
/// </summary>
public sealed class PathfinderEntityTests
{
    private const int SIZE = 120;

    private static Stack<IPoint>? RouteTo(int targetX, List<IPoint>? walls = null, List<IPoint>? blocked = null)
        => Pathfinder.FindPathToEntity(
            new Chaos.Pathfinding.Pathfinder(
                new GridDetails { Width = SIZE, Height = SIZE, Walls = walls ?? [], BlockingReactors = [] }),
            10,
            10,
            targetX,
            10,
            SIZE,
            SIZE,
            blocked ?? [],
            false,
            null,
            out _);

    //the target at (20, 10) inside a ring of walls two tiles out; the ring is open at (18, 10) when the gap is true,
    //and the corners beside the target close its other three sides
    private static List<IPoint> WallsAroundTarget(bool gap)
    {
        var walls = new List<IPoint>();

        for (var x = 18; x <= 22; x++)
        for (var y = 8; y <= 12; y++)
            if (((x is 18 or 22) || (y is 8 or 12)) && !(gap && (x == 18) && (y == 10)))
                walls.Add(new Point(x, y));

        walls.AddRange([new Point(19, 9), new Point(19, 11), new Point(21, 9), new Point(21, 11)]);

        return walls;
    }

    [Fact]
    public void ATargetInTheRadiusGetsItsWholeRoute()
    {
        const int DISTANCE = Pathfinder.ENTITY_SEARCH_RADIUS / 2;

        var route = RouteTo(10 + DISTANCE);

        Assert.NotNull(route);
        Assert.Equal(DISTANCE - 1, route.Count);
    }

    [Fact]
    public void ATargetPastTheRadiusHasNoRoute()
        => Assert.Null(RouteTo(10 + (Pathfinder.ENTITY_SEARCH_RADIUS * 3)));

    [Fact]
    public void ATargetThatWallsCloseInHasNoRoute()
        => Assert.Null(RouteTo(20, WallsAroundTarget(gap: false), [new Point(20, 10)]));

    [Fact]
    public void ARealRouteWinsOverTheFallbackStepOfACloserSide()
    {
        var route = RouteTo(20, WallsAroundTarget(gap: true), [new Point(20, 10)]);

        Assert.NotNull(route);
        Assert.Equal(9, route.Count);
        var end = route.Last();
        Assert.Equal((19, 10), (end.X, end.Y));
    }
}
