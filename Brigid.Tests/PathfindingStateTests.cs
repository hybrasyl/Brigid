using Brigid.Models;
using Chaos.Geometry;
using Chaos.Geometry.Abstractions;
using Xunit;

namespace Brigid.Tests;

/// <summary>
///     BRIG-214: the walk and the chase after a refused step, and the 100 ms check of a chase, as the retail client
///     does them. A refused step ends a walk to a tile and drops only the route of a chase; a chase checks its target
///     every 100 ms, and a check that finds no route keeps the chase.
/// </summary>
public sealed class PathfindingStateTests
{
    private const uint TARGET_ID = 20;

    private static Stack<IPoint> Route(params (int X, int Y)[] points)
    {
        var route = new Stack<IPoint>();

        for (var i = points.Length - 1; i >= 0; i--)
            route.Push(new Point(points[i].X, points[i].Y));

        return route;
    }

    private static PathfindingState Chase()
    {
        var state = new PathfindingState();
        state.SetEntityTarget(TARGET_ID);

        return state;
    }

    [Fact]
    public void ABlockedStepEndsAWalkToATile()
    {
        var state = new PathfindingState { Path = Route((1, 0), (2, 0), (3, 0)) };
        state.Path.Pop();

        state.StepBlocked();

        Assert.False(state.HasPath);
        Assert.Equal(PathRestAction.None, state.TakeRestAction(targetExists: false));
    }

    [Fact]
    public void ABlockedStepKeepsTheChaseAndDropsItsRoute()
    {
        var state = Chase();
        state.TakeRestAction(targetExists: true);
        state.Path = Route((1, 0), (2, 0), (3, 0));
        state.Path.Pop();

        state.StepBlocked();

        Assert.False(state.HasPath);
        Assert.Equal(TARGET_ID, state.TargetEntityId);
    }

    [Fact]
    public void AChaseChecksAgainAfterABlockedStep()
    {
        var state = Chase();
        state.TakeRestAction(targetExists: true);
        state.Path = Route((1, 0));
        state.StepBlocked();

        Assert.Equal(PathRestAction.None, state.TakeRestAction(targetExists: true));

        state.Tick(PathfindingState.CHECK_INTERVAL_MS);

        Assert.Equal(PathRestAction.CheckTarget, state.TakeRestAction(targetExists: true));
    }

    [Fact]
    public void AChaseChecksAtOnceWhenItStarts()
    {
        var state = new PathfindingState { Path = Route((5, 5)) };

        state.SetEntityTarget(TARGET_ID);

        Assert.False(state.HasPath);
        Assert.Equal(PathRestAction.CheckTarget, state.TakeRestAction(targetExists: true));
    }

    [Fact]
    public void AChaseWalksItsRouteBetweenChecks()
    {
        var state = Chase();
        state.TakeRestAction(targetExists: true);
        state.Path = Route((1, 0), (2, 0));

        state.Tick(PathfindingState.CHECK_INTERVAL_MS - 1);

        Assert.Equal(PathRestAction.Step, state.TakeRestAction(targetExists: true));
    }

    [Fact]
    public void AChaseChecksEvery100MsAndTheCheckRestartsTheTime()
    {
        var state = Chase();
        state.TakeRestAction(targetExists: true);
        state.Path = Route((1, 0), (2, 0));

        state.Tick(PathfindingState.CHECK_INTERVAL_MS);

        Assert.Equal(PathRestAction.CheckTarget, state.TakeRestAction(targetExists: true));
        Assert.Equal(PathRestAction.Step, state.TakeRestAction(targetExists: true));
    }

    [Fact]
    public void AChaseWithNoRouteWaitsForItsNextCheck()
    {
        var state = Chase();
        state.TakeRestAction(targetExists: true);
        state.Path = null;

        Assert.Equal(PathRestAction.None, state.TakeRestAction(targetExists: true));
        Assert.Equal(TARGET_ID, state.TargetEntityId);
    }

    [Fact]
    public void AChaseStopsWhenItsTargetIsGone()
    {
        var state = Chase();
        state.Path = Route((1, 0));

        Assert.Equal(PathRestAction.None, state.TakeRestAction(targetExists: false));
        Assert.False(state.HasTarget);
        Assert.False(state.HasPath);
    }

    [Fact]
    public void AChaseRemembersItsRefusedStepWhileTheTileIsRefused()
    {
        var state = Chase();
        var refused = new Point(4, 5);

        state.StepBlocked(refused);
        state.StepBlocked();
        state.ForgetRefusalIfPassable((_, _) => false);

        Assert.Equal([(4, 5)], state.RefusedSteps);
    }

    [Fact]
    public void AChaseForgetsOnlyTheRefusedStepsWhoseTileIsPassableAgain()
    {
        var state = Chase();
        state.StepBlocked(new Point(4, 5));
        state.StepBlocked(new Point(6, 7));

        state.ForgetRefusalIfPassable((x, y) => (x, y) == (4, 5));

        Assert.Equal([(6, 7)], state.RefusedSteps);
    }

    [Fact]
    public void ANewChaseForgetsTheRefusedStep()
    {
        var state = Chase();
        state.StepBlocked(new Point(4, 5));

        state.SetEntityTarget(TARGET_ID + 1);

        Assert.Empty(state.RefusedSteps);
    }

    [Fact]
    public void AWalkToATileRemembersNoRefusedStep()
    {
        var state = new PathfindingState { Path = Route((1, 0)) };

        state.StepBlocked(new Point(1, 0));

        Assert.Empty(state.RefusedSteps);
    }

    [Fact]
    public void TheTimeRunsOnlyForAChase()
    {
        var state = new PathfindingState { Path = Route((1, 0)) };

        state.Tick(PathfindingState.CHECK_INTERVAL_MS * 10);

        Assert.Equal(0, state.RetargetTimer);
        Assert.Equal(PathRestAction.Step, state.TakeRestAction(targetExists: false));
    }
}
