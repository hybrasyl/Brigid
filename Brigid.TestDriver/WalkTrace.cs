#region
using Brigid.Collections;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.TestDriver;

/// <summary>
///     The walk offset of the player at each update of its last whole step (BRIG-246). The driver records at each update,
///     so a spec reads a step that it started with no race against the step's start.
/// </summary>
internal sealed class WalkTrace
{
    //a step whose walk ran for less than this at its first record started in the last update or two
    private const float STEP_START_MS = 40f;

    private readonly List<Vector2> Current = [];
    private bool IsFromStart;
    private float LastMs;
    private WorldEntity? Walker;

    /// <summary>True while a step of the player runs.</summary>
    public bool IsInStep => Current.Count > 0;

    /// <summary>The offsets of the last step that was recorded from its start to its end, in order.</summary>
    public IReadOnlyList<Vector2>? LastStep { get; private set; }

    public void Record()
    {
        var player = WorldState.GetPlayerEntity();
        var walks = player is { AnimState: EntityAnimState.Walking };

        //a step ends when its walk ends or when the next step starts (the time of the walk goes back). A new entity
        //(a map change) cuts the step, so it is not a whole step
        if (IsInStep && (!walks || (player != Walker) || (player!.AnimElapsedMs < LastMs)))
        {
            if (IsFromStart && (player == Walker))
                LastStep = Current.ToArray();

            Current.Clear();
        }

        if (!walks)
            return;

        if (!IsInStep)
            IsFromStart = player!.AnimElapsedMs < STEP_START_MS;

        Walker = player;
        LastMs = player!.AnimElapsedMs;
        Current.Add(DrawnPosition.OffsetOf(player));
    }
}
