using Brigid.Extensions;
using Brigid.Models;
using Brigid.Systems;
using Chaos.Geometry;
using Chaos.Geometry.Abstractions;
using Chaos.Geometry.Abstractions.Definitions;
using Chaos.Pathfinding;
using Xunit;
using Pathfinder = Brigid.Systems.Pathfinder;

namespace Brigid.Tests;

/// <summary>
///     BRIG-214: the chase loop of <see cref="PathWalker" /> on a corridor at y = 3, with the player at (3, 3), a door at
///     (4, 3) and the target at (7, 3). The door is open in the map grid, which the screen makes once for each map, and
///     the step check refuses it while it is closed, as for a door that closed after the map loaded. A detour can go
///     from (2, 3) north to (2, 1), east to (6, 1) and south to (6, 3).
/// </summary>
public sealed class PathWalkerChaseTests
{
    private const int WIDTH = 10;
    private const int HEIGHT = 6;
    private const int RUNS = 40;
    private const float WALK_MS = 456f;
    private const float IDLE_MS = 100f;

    private static readonly (int X, int Y) Door = (4, 3);
    private static readonly (int X, int Y) Target = (7, 3);
    private static readonly (int X, int Y) DetourBlock = (4, 1);

    private sealed class CorridorWorld : IPathWorld
    {
        private readonly HashSet<(int X, int Y)> Open = [];
        private readonly Chaos.Pathfinding.Pathfinder Grid;

        public CorridorWorld(bool detour)
        {
            for (var x = 0; x < WIDTH; x++)
                Open.Add((x, 3));

            if (detour)
                foreach (var tile in new[] { (2, 2), (2, 1), (3, 1), (4, 1), (5, 1), (6, 1), (6, 2) })
                    Open.Add(tile);

            var walls = new List<IPoint>();

            for (var x = 0; x < WIDTH; x++)
            for (var y = 0; y < HEIGHT; y++)
                if (!Open.Contains((x, y)))
                    walls.Add(new Point(x, y));

            Grid = new Chaos.Pathfinding.Pathfinder(new GridDetails { Width = WIDTH, Height = HEIGHT, Walls = walls, BlockingReactors = [] });
        }

        public bool DoorClosed { get; set; }
        public bool DetourClosed { get; set; }
        public bool Walked { get; set; }
        public int Refusals { get; private set; }
        public int Assails { get; private set; }
        public List<(int X, int Y)> Visited { get; } = [];

        public (int X, int Y) PlayerTile { get; private set; } = (3, 3);

        public bool CanStep { get; set; } = true;
        public bool CannotLeaveTile => false;

        public bool IsStepPassable(int x, int y)
            => Open.Contains((x, y)) && !(DoorClosed && ((x, y) == Door)) && !(DetourClosed && ((x, y) == DetourBlock)) && ((x, y) != Target);

        public Stack<IPoint>? FindRouteToTarget(int targetX, int targetY, IReadOnlyCollection<(int X, int Y)> avoid)
        {
            var blocked = new List<IPoint> { new Point(Target.X, Target.Y) };
            blocked.AddRange(avoid.Select(static tile => (IPoint)new Point(tile.X, tile.Y)));

            return Pathfinder.FindPathToEntity(
                Grid,
                PlayerTile.X,
                PlayerTile.Y,
                targetX,
                targetY,
                WIDTH,
                HEIGHT,
                blocked,
                false,
                IsStepPassable,
                out _);
        }

        public Direction? Faced { get; private set; }
        public void Face(Direction direction) => Faced = direction;

        public bool TryWalk(Direction direction)
        {
            var (dx, dy) = direction.ToTileOffset();
            var next = (PlayerTile.X + dx, PlayerTile.Y + dy);

            if (!IsStepPassable(next.Item1, next.Item2))
            {
                Refusals++;

                return false;
            }

            PlayerTile = next;
            Visited.Add(next);
            Walked = true;

            return true;
        }

        public void Assail() => Assails++;
    }

    //BRIG-239: the player is at rest before the time of the last step has passed
    [Fact]
    public void AStepThatIsNotDue_HoldsTheRouteAndNotTheAssail()
    {
        var world = new CorridorWorld(detour: false) { CanStep = false };
        var state = new PathfindingState();
        state.SetEntityTarget(1);

        PathWalker.AtRest(state, world, Target);
        Assert.Empty(world.Visited);
        Assert.True(state.HasPath);

        //the player turns to the step at once, and the wait loses no tile of the route
        Assert.Equal(Direction.Right, world.Faced);

        world.CanStep = true;
        PathWalker.AtRest(state, world, Target);
        Assert.Equal([(4, 3)], world.Visited);

        world.CanStep = false;
        state.Tick(IDLE_MS);
        PathWalker.AtRest(state, world, (5, 3));
        Assert.Equal(1, world.Assails);
    }

    //each run is the player at rest: a frame after a walk ends, or an idle frame
    private static void Chase(CorridorWorld world, Action<CorridorWorld>? afterRun = null)
    {
        var state = new PathfindingState();
        state.SetEntityTarget(1);

        for (var run = 0; run < RUNS; run++)
        {
            state.Tick(world.Walked ? WALK_MS : IDLE_MS);
            world.Walked = false;

            var assails = world.Assails;
            PathWalker.AtRest(state, world, Target);

            //one check sends one assail at most
            Assert.InRange(world.Assails - assails, 0, 1);
            afterRun?.Invoke(world);
        }
    }

    private static void AssertAssailsBesideTheTarget(CorridorWorld world)
    {
        Assert.Equal((6, 3), world.PlayerTile);
        Assert.True(world.Assails > 0);
    }

    [Fact]
    public void ThroughAnOpenDoor_TheChaseReachesTheTargetAndAssails()
    {
        var world = new CorridorWorld(detour: false);

        Chase(world);

        AssertAssailsBesideTheTarget(world);
    }

    [Fact]
    public void AtAClosedDoorWithNoOtherWay_TheChaseWaits()
    {
        var world = new CorridorWorld(detour: false) { DoorClosed = true };

        Chase(world);

        Assert.Equal((3, 3), world.PlayerTile);
        Assert.Empty(world.Visited);
        Assert.Equal(0, world.Assails);
    }

    //review of #96, medium 1: the first step of the detour forgot the refused door, so the next search went through the
    //door again, and the player walked between (2, 3) and (3, 3)
    [Fact]
    public void AtAClosedDoorWithADetour_TheChaseTakesTheDetourToTheTarget()
    {
        var world = new CorridorWorld(detour: true) { DoorClosed = true };

        Chase(world);

        AssertAssailsBesideTheTarget(world);
        Assert.Equal(1, world.Refusals);
        Assert.DoesNotContain((3, 3), world.Visited);
    }

    //the code review of the fix: with one refused tile kept, a refusal on the detour forgot the door, and the player
    //walked back and forth between the two ways
    [Fact]
    public void WhenTheDoorAndTheDetourAreBothRefused_TheChaseWaits()
    {
        var world = new CorridorWorld(detour: true) { DoorClosed = true, DetourClosed = true };

        Chase(world);

        Assert.Equal(2, world.Refusals);
        Assert.Equal((3, 1), world.PlayerTile);
        Assert.Equal(0, world.Assails);
    }

    //review of #96, medium 2: the search went around the refused door until a step went, and no step could go
    [Fact]
    public void ADoorThatOpensAgain_LetsTheChaseThrough()
    {
        var world = new CorridorWorld(detour: false) { DoorClosed = true };

        Chase(world, w => w.DoorClosed = w.Refusals == 0);

        Assert.Equal(1, world.Refusals);
        AssertAssailsBesideTheTarget(world);
    }
}
