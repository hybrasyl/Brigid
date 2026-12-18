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

    /// <summary>
    ///     The tile of the last step of a chase that the client refused, until a step goes. The next search of the chase
    ///     goes around it, because the map grid can take a tile that the step check refuses.
    /// </summary>
    public IPoint? RefusedStep { get; private set; }

    public bool HasPath => Path is { Count: > 0 };
    public bool HasTarget => TargetEntityId.HasValue;

    public void Clear()
    {
        Path = null;
        TargetEntityId = null;
        RetargetTimer = 0;
        RefusedStep = null;
    }

    /// <summary>
    ///     Starts a chase. The first check is due at once, and the route of an earlier walk goes.
    /// </summary>
    public void SetEntityTarget(uint entityId)
    {
        Path = null;
        TargetEntityId = entityId;
        RetargetTimer = CHECK_INTERVAL_MS;
        RefusedStep = null;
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
        RefusedStep = refused ?? RefusedStep;
    }

    public void StepTaken() => RefusedStep = null;
}

public enum PathRestAction
{
    None,
    Step,
    CheckTarget
}
