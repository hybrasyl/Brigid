#region
using Brigid.Definitions;
using Brigid.Models;
using Chaos.Geometry.Abstractions.Definitions;
using Microsoft.Xna.Framework.Input;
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
///     new look, a turn). It also holds the step that a key queued. Game thread only.
/// </summary>
internal sealed class StepPace(TimeProvider? clock = null)
{
    /// <summary>The shortest time between two steps, for a creature form with a short walk: more than the server's 250 ms.</summary>
    internal const float MIN_STEP_MS = 300f;

    /// <summary>The part of a walk after which a key queues the next step.</summary>
    internal const float QUEUE_THRESHOLD = 0.75f;

    private readonly TimeProvider Clock = clock ?? TimeProvider.System;
    private long? LastStep;
    private float LastStepMs;

    //the key whose repeat queued the step, with its modifiers: the release of one of them takes the step back
    private Keys? HeldKey;
    private KeyModifiers HeldModifiers;

    /// <summary>The direction of the step that a key queued, or null.</summary>
    public Direction? Queued { get; private set; }

    private bool IsDue => LastStep is not { } step || (ElapsedMs(step) >= LastStepMs);

    /// <summary>True when the player is at rest and the time of the last step has passed.</summary>
    public bool CanStep(WorldEntity player) => player.IsAtRest && IsDue;

    /// <summary>Starts the walk of a step that the client sent, and its time.</summary>
    public void StartStep(WorldEntity player, Direction direction, bool isCreatureSprite = false, int? walkFrames = null)
    {
        AnimationSystem.StartWalk(player, direction, isCreatureSprite, true, walkFrames);
        LastStep = Clock.GetTimestamp();
        LastStepMs = Math.Max(MIN_STEP_MS, AnimationSystem.WalkDurationOf(player));
        player.StepStartedAt = LastStep;
    }

    /// <summary>
    ///     The walk of the last step ended with its map. The next step waits only for the time that the server needs between
    ///     two steps.
    /// </summary>
    public void MapChanged() => LastStepMs = Math.Min(LastStepMs, MIN_STEP_MS);

    /// <summary>
    ///     Queues the step of a key. A release takes back only a step that a repeat of the key queued: the player
    ///     held the key to go on, and stopped. The step of a press stays, so a tap is not lost.
    /// </summary>
    public void Queue(Direction direction, KeyDownEvent e)
    {
        Queued = direction;
        HeldKey = e.IsRepeat ? e.Key : null;
        HeldModifiers = e.IsRepeat ? e.Modifiers : KeyModifiers.None;
    }

    /// <summary>
    ///     The player released a key. The release of one Shift changes nothing while the other one is down: the modifiers of
    ///     the event are those that are still down.
    /// </summary>
    public void KeyReleased(KeyUpEvent e)
    {
        if ((HeldKey == e.Key) || ((HeldModifiers & ModifierOf(e.Key) & ~e.Modifiers) != 0))
            DropQueued();
    }

    private static KeyModifiers ModifierOf(Keys key)
        => key switch
        {
            Keys.LeftShift or Keys.RightShift     => KeyModifiers.Shift,
            Keys.LeftControl or Keys.RightControl => KeyModifiers.Ctrl,
            Keys.LeftAlt or Keys.RightAlt         => KeyModifiers.Alt,
            Keys.LeftWindows or Keys.RightWindows => KeyModifiers.Meta,
            _                                     => KeyModifiers.None
        };

    /// <summary>Drops the queued step: the player did something newer.</summary>
    public void DropQueued()
    {
        Queued = null;
        HeldKey = null;
        HeldModifiers = KeyModifiers.None;
    }

    /// <summary>
    ///     Takes the queued step when it can go now: a turn or a walk in <paramref name="direction" />, else none. A route or a
    ///     chase started after the key (a key ends both), so it drops the step.
    /// </summary>
    public StepKeyAction TakeQueued(WorldEntity player, bool hasRoute, out Direction direction)
    {
        if (hasRoute)
            DropQueued();

        direction = Queued ?? default;

        if (Queued is null)
            return StepKeyAction.None;

        var action = KeyActionFor(player, direction);

        if (action is not (StepKeyAction.Turn or StepKeyAction.Walk))
            return StepKeyAction.None;

        DropQueued();

        return action;
    }

    /// <summary>
    ///     Advances the player's animation: the walk of a step by the real time that it does not show yet, and all else by the
    ///     game time <paramref name="elapsedMs" />.
    /// </summary>
    public void Advance(WorldEntity player, float elapsedMs, bool isSmooth = false)
        => AnimationSystem.Advance(player, AdvanceTimeOf(player, elapsedMs), isSmooth);

    internal float AdvanceTimeOf(WorldEntity player, float elapsedMs)
        => (player.AnimState == EntityAnimState.Walking) && player.StepStartedAt is { } start
            ? Math.Max(0f, ElapsedMs(start) - player.AnimElapsedMs)
            : elapsedMs;

    /// <summary>
    ///     What a movement key in <paramref name="direction" />, or a queued step, does now. At rest no key is lost: a step
    ///     that is not due waits.
    /// </summary>
    public StepKeyAction KeyActionFor(WorldEntity player, Direction direction)
    {
        if (player.IsAtRest)
        {
            if (player.Direction != direction)
                return StepKeyAction.Turn;

            return IsDue ? StepKeyAction.Walk : StepKeyAction.Queue;
        }

        return (player.AnimState == EntityAnimState.Walking)
               && (player.AnimElapsedMs >= (AnimationSystem.WalkDurationOf(player) * QUEUE_THRESHOLD))
            ? StepKeyAction.Queue
            : StepKeyAction.None;
    }

    private float ElapsedMs(long since) => (float)Clock.GetElapsedTime(since).TotalMilliseconds;
}
