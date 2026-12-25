using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering.Definitions;
using Brigid.Systems;
using Chaos.Geometry;
using Chaos.Geometry.Abstractions;
using Chaos.Geometry.Abstractions.Definitions;
using Xunit;

namespace Brigid.Tests;

/// <summary>
///     BRIG-239: the player's steps keep their time on the clock. A stutter is a burst of updates at one clock time, each
///     with a full frame of game time, as the game runs them to catch up.
/// </summary>
public sealed class StepPaceTests
{
    private const int FRAME_MS = 16;
    private const int BURST = 30;
    private const float STEP_MS = 456f;

    private readonly ManualClock Clock = new();
    private readonly StepPace Pace;
    private readonly WorldEntity Player = new() { Type = ClientEntityType.Aisling, Direction = Direction.Right };
    private readonly List<long> Steps = [];

    public StepPaceTests() => Pace = new StepPace(Clock);

    private void Walk(int? creatureFrames = null)
    {
        AnimationSystem.StartWalk(Player, Direction.Right, creatureFrames.HasValue, true, creatureFrames);
        Pace.StepSent(Player);
        Steps.Add(Clock.Ms);
    }

    private void Update() => AnimationSystem.Advance(Player, Pace.AdvanceTimeOf(Player, FRAME_MS));

    //frames at the normal rate, with a stutter late in each step
    private void RunWithStutters(Action afterUpdate)
    {
        for (var frame = 1; frame <= 200; frame++)
        {
            var stutter = frame % 25 == 0;
            Clock.Ms += stutter ? BURST * FRAME_MS : FRAME_MS;

            for (var update = 0; update < (stutter ? BURST : 1); update++)
            {
                Update();
                afterUpdate();
            }
        }
    }

    private void AssertStepsKeepTheirTime()
    {
        Assert.True(Steps.Count > 5);
        Assert.All(Steps.Zip(Steps.Skip(1), static (first, second) => second - first), static gap => Assert.True(gap >= STEP_MS, $"a gap of {gap} ms"));
    }

    [Fact]
    public void ARoute_KeepsTheTimeOfAStep_AcrossStutters()
    {
        var world = new OpenWorld(this);
        var state = new PathfindingState { Path = new Stack<IPoint>(Enumerable.Range(1, 200).Reverse().Select(static x => (IPoint)new Point(x, 0))) };

        RunWithStutters(() =>
        {
            if (Player.IsAtRest)
                PathWalker.AtRest(state, world, null);
        });

        AssertStepsKeepTheirTime();
        Assert.True(state.HasPath);
    }

    [Fact]
    public void AHeldKey_KeepsTheTimeOfAStep_AcrossStutters()
    {
        var queued = false;

        RunWithStutters(() =>
        {
            if (queued && (Pace.KeyActionFor(Player, Direction.Right) == StepKeyAction.Walk))
            {
                queued = false;
                Walk();
            }

            switch (Pace.KeyActionFor(Player, Direction.Right))
            {
                case StepKeyAction.Walk:
                    Walk();

                    break;
                case StepKeyAction.Queue:
                    queued = true;

                    break;
            }
        });

        AssertStepsKeepTheirTime();
    }

    [Fact]
    public void AWalk_EndsWhenItsTimeOnTheClockHasPassed()
    {
        Walk();

        Clock.Ms = 455;
        Update();
        Assert.Equal(EntityAnimState.Walking, Player.AnimState);

        Clock.Ms = 456;
        Update();
        Assert.True(Pace.CanStep(Player));
    }

    //a new look or a turn from the server ends the walk at once
    [Fact]
    public void AWalkThatAPacketEnds_StillHoldsTheNextStep()
    {
        Walk();
        Clock.Ms = 100;
        AnimationSystem.CancelAllAnimations(Player);

        Assert.True(Player.IsAtRest);
        Assert.False(Pace.CanStep(Player));
        Assert.Equal(StepKeyAction.Queue, Pace.KeyActionFor(Player, Direction.Right));
        Assert.Equal(StepKeyAction.Turn, Pace.KeyActionFor(Player, Direction.Up));

        Clock.Ms = 456;
        Assert.True(Pace.CanStep(Player));
        Assert.Equal(StepKeyAction.Walk, Pace.KeyActionFor(Player, Direction.Right));
    }

    [Fact]
    public void AKeyDuringAWalk_QueuesOnlyLateInTheWalk()
    {
        Walk();

        Clock.Ms = 341;
        Update();
        Assert.Equal(StepKeyAction.None, Pace.KeyActionFor(Player, Direction.Right));

        Clock.Ms = 342;
        Update();
        Assert.Equal(StepKeyAction.Queue, Pace.KeyActionFor(Player, Direction.Up));
    }

    //a creature form of one walk frame has a walk of 75 ms, and the server takes no step in 250 ms
    [Fact]
    public void AShortWalk_HoldsTheNextStepForTheShortestTime()
    {
        Walk(creatureFrames: 1);

        Clock.Ms = 299;
        Update();
        Assert.True(Player.IsAtRest);
        Assert.False(Pace.CanStep(Player));
        Assert.Equal(StepKeyAction.Queue, Pace.KeyActionFor(Player, Direction.Right));

        Clock.Ms = 300;
        Assert.True(Pace.CanStep(Player));
    }

    [Fact]
    public void AWalkThatTheServerStarts_KeepsTheGameTime()
    {
        Walk();
        Clock.Ms = 5000;
        AnimationSystem.StartWalk(Player, Direction.Right, isLocalPlayer: true);

        Assert.Equal(FRAME_MS, Pace.AdvanceTimeOf(Player, FRAME_MS));
    }

    private sealed class OpenWorld(StepPaceTests test) : IPathWorld
    {
        private int X;

        public (int X, int Y) PlayerTile => (X, 0);
        public bool CanStep => test.Pace.CanStep(test.Player);
        public bool CannotLeaveTile => false;

        public bool IsStepPassable(int x, int y) => true;
        public Stack<IPoint>? FindRouteToTarget(int targetX, int targetY, IReadOnlyCollection<(int X, int Y)> avoid) => null;
        public void Face(Direction direction) { }
        public void Assail() { }

        public bool TryWalk(Direction direction)
        {
            X++;
            test.Walk();

            return true;
        }
    }
}
