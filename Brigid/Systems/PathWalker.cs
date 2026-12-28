#region
using Brigid.Models;
using Chaos.Geometry.Abstractions;
using Chaos.Geometry.Abstractions.Definitions;
#endregion

namespace Brigid.Systems;

/// <summary>The world that <see cref="PathWalker" /> walks the player through. <c>WorldScreen</c> is the one implementation.</summary>
internal interface IPathWorld
{
    /// <summary>The tile of the player.</summary>
    (int X, int Y) PlayerTile { get; }

    /// <summary>False while the time of the last step has not passed (BRIG-239). A turn and an assail do not wait for it.</summary>
    bool CanStep { get; }

    /// <summary>True when the player cannot leave the tile (the swimming gate).</summary>
    bool CannotLeaveTile { get; }

    /// <summary>True when the step check takes a step to the tile.</summary>
    bool IsStepPassable(int x, int y);

    /// <summary>The route to a tile beside the target, around the tiles of <paramref name="avoid" />, or null when there is none.</summary>
    Stack<IPoint>? FindRouteToTarget(int targetX, int targetY, IReadOnlyCollection<(int X, int Y)> avoid);

    /// <summary>Turns the player to <paramref name="direction" />.</summary>
    void Face(Direction direction);

    /// <summary>Sends the step and starts the walk; false when the step check refuses it.</summary>
    bool TryWalk(Direction direction);

    /// <summary>Sends an assail.</summary>
    void Assail();
}

/// <summary>
///     What the player at rest does with the route and the chase of a <see cref="PathfindingState" />: the next step of
///     the route, and at each check of a chase an assail of a target beside the player or a new route to it (BRIG-214).
/// </summary>
internal static class PathWalker
{
    /// <summary>
    ///     The action of the player at rest. <paramref name="target" /> is the tile of the chase target, null when it is
    ///     gone or there is no chase.
    /// </summary>
    internal static void AtRest(PathfindingState state, IPathWorld world, (int X, int Y)? target)
    {
        switch (state.TakeRestAction(target.HasValue))
        {
            case PathRestAction.CheckTarget when target is { } tile:
                CheckTarget(state, world, tile);
                Step(state, world);

                break;
            case PathRestAction.Step:
                Step(state, world);

                break;
        }
    }

    //a player who cannot leave the tile gets no route, so the chase waits with no line at each check
    private static void CheckTarget(PathfindingState state, IPathWorld world, (int X, int Y) target)
    {
        var player = world.PlayerTile;

        if (Pathfinder.DirectionToward(player.X, player.Y, target.X, target.Y) is { } faceDir)
        {
            state.Path = null;
            world.Face(faceDir);
            world.Assail();

            return;
        }

        if (world.CannotLeaveTile)
        {
            state.Path = null;

            return;
        }

        state.ForgetRefusalIfPassable(world.IsStepPassable);
        state.Path = world.FindRouteToTarget(target.X, target.Y, state.RefusedSteps);
    }

    private static void Step(PathfindingState state, IPathWorld world)
    {
        if (state.Path is not { Count: > 0 } path)
            return;

        var next = path.Peek();
        var player = world.PlayerTile;

        if (Pathfinder.DirectionToward(player.X, player.Y, next.X, next.Y) is not { } stepDir)
        {
            state.StepBlocked();

            return;
        }

        //the turn goes at once, and the step waits for its time
        world.Face(stepDir);

        if (!world.CanStep)
            return;

        path.Pop();

        if (!world.TryWalk(stepDir))
            state.StepBlocked(next);
    }
}
