#region
using Brigid.Models;
using Chaos.Geometry.Abstractions.Definitions;
#endregion

namespace Brigid.Systems;

/// <summary>What a movement key does (<see cref="StepPace.KeyActionFor" />).</summary>
internal enum StepKeyAction
{
    None,
    Turn,
    Walk,

    /// <summary>The step waits until the player can step again.</summary>
    Queue
}

/// <summary>
///     The time between the player's steps, in real time (BRIG-239). After a stutter the game runs a burst of updates, each
///     with a full frame of game time, so a walk that counts game time ends early. Hybrasyl refuses a walk packet that comes
///     250 ms or less after the last one that it took, with a refresh of the map, which ends the route. So the walk of a
///     step lasts its time on the clock, and the next step waits for that time, also when a packet ends the walk early (a
///     new look, a turn). Game thread only.
/// </summary>
internal sealed class StepPace(TimeProvider? clock = null)
{
    /// <summary>The shortest time between two steps, for a creature form with a short walk: more than the server's 250 ms.</summary>
    internal const float MIN_STEP_MS = 300f;

    /// <summary>The part of a step after which a key queues the next one.</summary>
    internal const float QUEUE_THRESHOLD = 0.75f;

    private readonly TimeProvider Clock = clock ?? TimeProvider.System;
    private long? LastStep;
    private float LastStepMs;

    private bool IsDue => LastStep is not { } step || (ElapsedMs(step) >= LastStepMs);

    /// <summary>True when the player is at rest and the time of the last step has passed.</summary>
    public bool CanStep(WorldEntity player) => player.IsAtRest && IsDue;

    /// <summary>Starts the time of a step that the client sent. Call it after the walk of the step starts.</summary>
    public void StepSent(WorldEntity player)
    {
        LastStep = Clock.GetTimestamp();
        LastStepMs = Math.Max(MIN_STEP_MS, AnimationSystem.WalkDurationOf(player));
        player.StepStartedAt = LastStep;
    }

    /// <summary>
    ///     The time to advance the player's animation by: for the walk of a step, the real time that the walk does not
    ///     show yet; else the game time <paramref name="elapsedMs" />.
    /// </summary>
    public float AdvanceTimeOf(WorldEntity player, float elapsedMs)
        => (player.AnimState == EntityAnimState.Walking) && player.StepStartedAt is { } start
            ? Math.Max(0f, ElapsedMs(start) - player.AnimElapsedMs)
            : elapsedMs;

    /// <summary>What a movement key in <paramref name="direction" /> does now.</summary>
    public StepKeyAction KeyActionFor(WorldEntity player, Direction direction)
    {
        if (player.IsAtRest)
        {
            if (player.Direction != direction)
                return StepKeyAction.Turn;

            if (LastStep is not { } step || IsDue)
                return StepKeyAction.Walk;

            return ElapsedMs(step) >= (LastStepMs * QUEUE_THRESHOLD) ? StepKeyAction.Queue : StepKeyAction.None;
        }

        return (player.AnimState == EntityAnimState.Walking)
               && (player.AnimElapsedMs >= (AnimationSystem.WalkDurationOf(player) * QUEUE_THRESHOLD))
            ? StepKeyAction.Queue
            : StepKeyAction.None;
    }

    private float ElapsedMs(long since) => (float)Clock.GetElapsedTime(since).TotalMilliseconds;
}
