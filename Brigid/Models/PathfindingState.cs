#region
using Chaos.Geometry.Abstractions;
#endregion

namespace Brigid.Models;

/// <summary>
///     The route of the player's walk and the target of a chase (a double right-click). A chase checks its target every
///     <see cref="CHECK_INTERVAL_MS" />, as the retail pursuit timer does: the check assails a target beside the player,
///     else builds a new route to the target's tile, and a route that is not found keeps the chase. A refused step ends a
///     walk to a tile, as a retail ground route stops, and drops only the route of a chase (BRIG-214).
/// </summary>
public sealed class PathfindingState
{
    public const float CHECK_INTERVAL_MS = 100f;

    public Stack<IPoint>? Path;
    public float RetargetTimer;
    public uint? TargetEntityId;

    private readonly HashSet<(int X, int Y)> Refused = [];

    /// <summary>
    ///     The tiles of the steps of a chase that the client refused, each until a check finds that the step check takes it
    ///     again (<see cref="ForgetRefusalIfPassable" />: a door opened, a creature moved). Each search of the chase goes
    ///     around them, because the map grid can take a tile that the step check refuses, so a chase finishes a detour
    ///     while the shorter way stays closed, and does not go back to a way that was refused when the detour is refused
    ///     too.
    /// </summary>
    public IReadOnlyCollection<(int X, int Y)> RefusedSteps => Refused;

    public bool HasPath => Path is { Count: > 0 };
    public bool HasTarget => TargetEntityId.HasValue;

    public void Clear()
    {
        Path = null;
        TargetEntityId = null;
        RetargetTimer = 0;
        Refused.Clear();
    }

    /// <summary>
    ///     Starts a chase. The first check is due at once, and the route of an earlier walk goes.
    /// </summary>
    public void SetEntityTarget(uint entityId)
    {
        Path = null;
        TargetEntityId = entityId;
        RetargetTimer = CHECK_INTERVAL_MS;
        Refused.Clear();
    }

    public void Tick(float elapsedMs)
    {
        if (HasTarget)
            RetargetTimer += elapsedMs;
    }

    /// <summary>
    ///     The next action of the player at rest. A chase whose target is gone stops; a chase whose check is due starts
    ///     its next check.
    /// </summary>
    public PathRestAction TakeRestAction(bool targetExists)
    {
        if (!HasTarget)
            return HasPath ? PathRestAction.Step : PathRestAction.None;

        if (!targetExists)
        {
            Clear();

            return PathRestAction.None;
        }

        if (RetargetTimer >= CHECK_INTERVAL_MS)
        {
            RetargetTimer = 0;

            return PathRestAction.CheckTarget;
        }

        return HasPath ? PathRestAction.Step : PathRestAction.None;
    }

    /// <summary>
    ///     A step of the route that the player cannot take: the client refused the step to <paramref name="refused" />, or
    ///     the step is not beside the player (null).
    /// </summary>
    public void StepBlocked(IPoint? refused = null)
    {
        if (!HasTarget)
        {
            Clear();

            return;
        }

        Path = null;

        if (refused is not null)
            Refused.Add((refused.X, refused.Y));
    }

    /// <summary>
    ///     At a check of the chase: forgets each refused step whose tile <paramref name="isPassable" /> takes now, so the
    ///     next search can go through it again.
    /// </summary>
    public void ForgetRefusalIfPassable(Func<int, int, bool> isPassable)
    {
        if (Refused.Count > 0)
            Refused.RemoveWhere(tile => isPassable(tile.X, tile.Y));
    }
}

public enum PathRestAction
{
    None,
    Step,
    CheckTarget
}
