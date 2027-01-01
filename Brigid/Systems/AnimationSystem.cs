#region
using Brigid.Data.Utilities;
using Brigid.Extensions;
using Brigid.Models;
using Chaos.DarkAges.Definitions;
using Chaos.Geometry.Abstractions.Definitions;
using DALib.Definitions;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Systems;

/// <summary>
///     Static class containing all entity animation logic. WorldEntity is a data bag; this class provides pure methods to
///     start, advance, and resolve animation state for rendering.
/// </summary>
public static class AnimationSystem
{
    private const int DEFAULT_WALK_FRAMES = 4;
    private const float DEFAULT_WALK_FRAME_MS = 114;

    //a visible creature with no walk frames glides for this time on its standing frame
    private const float NO_FRAME_WALK_MS = 400f;
    private const float CREATURE_WALK_FRAME_MS = 100f;
    private const float MORPHED_AISLING_WALK_FRAME_MS = 75f;
    private const float MIN_WALK_DURATION_MS = 75f;

    //the part of the distance that is left of the last walk by which a walk goes faster. A walk packet that comes before
    //the last glide ends (retail sends them in batches) adds its step to that distance. At 1 the entity went two steps in
    //the time of one, which shows as a sudden double speed; at 0 it stays behind for all of a long walk
    private const float GLIDE_CATCH_UP = 0.5f;

    //the server's animationspeed value × 10 = total animation duration in ms.
    //smaller speed = faster animation (e.g. speed=25 → 250ms, speed=100 → 1000ms).
    private const float BODY_ANIM_SPEED_TO_MS = 10f;
    private const float DEFAULT_BODY_ANIM_FRAME_MS = 150f;
    private const float CREATURE_ATTACK_FRAME_MS = 300f;

    //fallback per-frame delay for idle animation (ms). applies to aislings and to uninitialized
    //entities; creature intervals come directly from CreatureAnimInfo.AnimationIntervalMs.
    private const float DEFAULT_IDLE_FRAME_MS = 300f;

    //aisling walk anim "01": frame 0 = up idle, 1-4 = up walk; frame 5 = right idle, 6-9 = right walk
    private const int AISLING_UP_WALK_BASE = 1;
    private const int AISLING_RIGHT_WALK_BASE = 6;

    #region Start
    /// <summary>
    ///     Sets up walk animation state on an entity. Call after updating tile position.
    /// </summary>
    /// <param name="walkFrameOverride">
    ///     The creature sprite's walk frame count. Null for a creature that the server moves means it has no sprite
    ///     (sprite id 0), so there is no walk animation and the walk snaps to the destination. A sprite id whose sprite
    ///     is missing gets the one-frame placeholder animation, not null. Zero is a sprite with no walk frames: it glides
    ///     on its standing frame. Null for the local player or a paperdoll aisling means the human default: the local
    ///     player's walk length paces its walk input.
    /// </param>
    /// <remarks>
    ///     The walk goes on from the place where the entity draws (BRIG-246): a step or a turn that the server sends before
    ///     the last walk ended does not make the entity jump to its tile first. A walk that the server sends goes through
    ///     <see cref="WalkFrom" />, which knows the tile that the entity comes from.
    /// </remarks>
    public static void StartWalk(
        WorldEntity entity,
        Direction direction,
        bool isCreature = false,
        bool isLocalPlayer = false,
        int? walkFrameOverride = null)
    {
        //what is left of the last walk, when that is one step at most. An entity that a burst of steps left farther
        //behind jumps to the tile that it comes from, so a walk starts two steps from its tile at most: an entity that
        //draws far from its tile is in the wrong stripe of the draw order
        var leftOfLastWalk = (Math.Abs(entity.VisualOffset.X) <= DaLibConstants.HALF_TILE_WIDTH)
                             && (Math.Abs(entity.VisualOffset.Y) <= DaLibConstants.HALF_TILE_HEIGHT)
            ? entity.VisualOffset
            : Vector2.Zero;

        //the entity faces the way that it walks, also when the server walks the player in a direction that the client
        //did not predict
        entity.Direction = direction;

        //swimming is not a form — use swim animation frame count and normal walk speed on water tiles
        var swimming = entity is { IsOnSwimmingTile: true, SwimWalkFrames: > 0 };

        //a creature that the server moves and that has no sprite snaps: there is nothing to draw on the way.
        //the local player keeps the human walk, because the walk ends before the next walk can start, and a 75 ms walk
        //would send walks faster than the server accepts them.
        var snaps = !swimming && isCreature && !isLocalPlayer && walkFrameOverride is null;

        var frameCount = swimming
            ? entity.SwimWalkFrames
            : walkFrameOverride ?? (snaps ? 0 : DEFAULT_WALK_FRAMES);

        entity.AnimState = EntityAnimState.Walking;
        entity.AnimFrameIndex = 0;
        entity.AnimElapsedMs = 0;
        entity.StepStartedAt = null;
        entity.AnimFrameCount = frameCount;

        entity.AnimFrameIntervalMs = isCreature && !swimming
            ? entity.Type == ClientEntityType.Aisling ? MORPHED_AISLING_WALK_FRAME_MS : CREATURE_WALK_FRAME_MS
            : DEFAULT_WALK_FRAME_MS;

        entity.WalkStartOffset = snaps ? Vector2.Zero : GetWalkOffset(direction) + leftOfLastWalk;
        entity.VisualOffset = entity.WalkStartOffset;
        entity.GlideElapsedMs = 0;
        entity.GlideDurationMs = snaps ? 0 : GlideDurationOf(entity.WalkStartOffset, frameCount > 0 ? WalkDurationOf(entity) : NO_FRAME_WALK_MS);
    }

    /// <summary>
    ///     The time of a glide from <paramref name="startOffset" />: <paramref name="stepMs" /> for one step, and for a
    ///     longer distance a time that makes the entity a little faster, not twice as fast.
    /// </summary>
    internal static float GlideDurationOf(Vector2 startOffset, float stepMs)
    {
        var steps = Math.Max(Math.Abs(startOffset.X) / DaLibConstants.HALF_TILE_WIDTH, Math.Abs(startOffset.Y) / DaLibConstants.HALF_TILE_HEIGHT);
        var extra = Math.Max(0f, steps - 1f);

        return stepMs * (1f + extra) / (1f + (GLIDE_CATCH_UP * extra));
    }

    /// <summary>
    ///     Sets up a body animation (attack/cast) on an aisling entity. Ignores if currently walking.
    /// </summary>
    public static void StartBodyAnimation(WorldEntity entity, BodyAnimation bodyAnim, ushort animSpeed)
    {
        if (entity.AnimState == EntityAnimState.Walking)
            return;

        (_, var framesPerDir, _, _) = ResolveBodyAnimParams(bodyAnim);

        if (framesPerDir == 0)
            return;

        var repeats = bodyAnim switch
        {
            BodyAnimation.Wave => 1,
            _                  => 0
        };

        float frameIntervalMs;

        //emotes with body animations use total duration from the emote table, divided across frames and repeats
        if (DataUtilities.IsEmote(bodyAnim))
        {
            (_, _, var emoteDuration) = ResolveEmoteFrames(bodyAnim);
            frameIntervalMs = (emoteDuration > 0 ? emoteDuration : DEFAULT_BODY_ANIM_FRAME_MS) / framesPerDir / (1 + repeats);
        } else

            //non-emote body animations: animspeed * 10 = per-frame interval
            frameIntervalMs = animSpeed > 0 ? animSpeed * BODY_ANIM_SPEED_TO_MS : DEFAULT_BODY_ANIM_FRAME_MS;

        entity.AnimState = EntityAnimState.BodyAnim;
        entity.ActiveBodyAnimation = bodyAnim;
        entity.AnimFrameIndex = 0;
        entity.AnimElapsedMs = 0;
        entity.AnimFrameCount = framesPerDir;
        entity.AnimFrameIntervalMs = frameIntervalMs;
        entity.BodyAnimRepeatsLeft = repeats;
    }

    /// <summary>
    ///     Starts an attack animation on a creature entity.
    /// </summary>
    /// <remarks>
    ///     The <see cref="BodyAnimation" /> is mapped to an attack index — Kick(131)→Attack2, RoundHouseKick(133)→Attack3,
    ///     Assail(1)/Punch(132)→Attack1 — and falls back to Attack1 when the mapped attack has no frames. Any other
    ///     motion id is ignored, matching retail. Per-frame display time for creature attacks is fixed at 300 ms.
    /// </remarks>
    public static void StartCreatureBodyAnimation(
        WorldEntity entity,
        BodyAnimation bodyAnim,
        ushort animSpeed,
        in CreatureAnimInfo animInfo)
    {
        if (entity.AnimState == EntityAnimState.Walking)
            return;

        if (DataUtilities.IsEmote(bodyAnim))
            return;

        (_, var framesPerDir) = ResolveCreatureAttack(bodyAnim, in animInfo);

        if (framesPerDir == 0)
            return;

        entity.AnimState = EntityAnimState.BodyAnim;
        entity.ActiveBodyAnimation = bodyAnim;
        entity.AnimFrameIndex = 0;
        entity.AnimElapsedMs = 0;
        entity.AnimFrameCount = framesPerDir;
        entity.AnimFrameIntervalMs = CREATURE_ATTACK_FRAME_MS;
    }

    /// <summary>
    ///     Maps a BodyAnimation to the correct creature attack range. Falls back to Attack1 if the mapped attack has no
    ///     frames. Retail's monster image session accepts only Assail (0x01), Kick (0x83), Punch (0x84) and
    ///     RoundHouseKick (0x85) and rejects every other motion id, so anything else resolves to no frames.
    /// </summary>
    private static (byte StartIndex, byte FrameCount) ResolveCreatureAttack(BodyAnimation bodyAnim, in CreatureAnimInfo info)
    {
        (var startIndex, var frameCount) = bodyAnim switch
        {
            BodyAnimation.Kick when info.Attack2FrameCount > 0           => (info.Attack2StartIndex, info.Attack2FrameCount),
            BodyAnimation.RoundHouseKick when info.Attack3FrameCount > 0 => (info.Attack3StartIndex, info.Attack3FrameCount),
            _ when HasCreatureBodyAnimation(bodyAnim)                     => (info.AttackFrameIndex, info.AttackFrameCount),
            _                                                            => ((byte)0, (byte)0)
        };

        return (startIndex, frameCount);
    }

    /// <summary>
    ///     True when the motion id is one retail's monster image session accepts — Assail (0x01), Kick (0x83),
    ///     Punch (0x84), RoundHouseKick (0x85). Every other id is rejected there rather than mapped to an attack.
    /// </summary>
    public static bool HasCreatureBodyAnimation(BodyAnimation anim)
        => anim is BodyAnimation.Assail or BodyAnimation.Kick or BodyAnimation.Punch or BodyAnimation.RoundHouseKick;
    #endregion

    #region Advance
    /// <summary>
    ///     Advances an entity's animation by the given elapsed milliseconds. Handles walk offset, frame stepping, and
    ///     completion reset to idle.
    /// </summary>
    /// <param name="entity">The entity whose animation state to advance.</param>
    /// <param name="elapsedMs">Milliseconds elapsed since the last frame.</param>
    public static void Advance(WorldEntity entity, float elapsedMs)
    {
        //idle animation ticks independently so it survives body animations.
        //aislings use idleanimframecount (from "04" epf); creature sprites always tick, including an aisling in
        //monster form. swimming aislings always tick so the swim animation cycles while idle.
        if ((entity.IdleAnimFrameCount > 0) || entity.IsRenderedAsCreatureSprite || entity.IsOnSwimmingTile)
            AdvanceIdleAnim(entity, elapsedMs);

        //the glide takes the time of the walk animation, so the two stay in step while both run (an entity with no walk
        //frames has a short walk state and a longer glide)
        AdvanceGlide(entity, elapsedMs);

        switch (entity.AnimState)
        {
            case EntityAnimState.Walking:
                AdvanceWalk(entity, elapsedMs);

                break;

            case EntityAnimState.BodyAnim:
                AdvanceBodyAnim(entity, elapsedMs);

                break;
        }
    }

    /// <summary>The length of the walk of an entity that walks: a full interval for each frame, the last one included.</summary>
    internal static float WalkDurationOf(WorldEntity entity) => Math.Max(MIN_WALK_DURATION_MS, entity.AnimFrameCount * entity.AnimFrameIntervalMs);

    //the position comes from the time of the glide, not from the frame of the legs or the animation state (BRIG-246)
    private static void AdvanceGlide(WorldEntity entity, float elapsedMs)
    {
        if (entity.GlideDurationMs <= 0)
            return;

        entity.GlideElapsedMs += elapsedMs;

        if (entity.GlideElapsedMs >= entity.GlideDurationMs)
            SnapToTile(entity);
        else
            entity.VisualOffset = GetGlideOffset(entity.WalkStartOffset, entity.GlideElapsedMs / entity.GlideDurationMs);
    }

    private static void AdvanceWalk(WorldEntity entity, float elapsedMs)
    {
        entity.AnimElapsedMs += elapsedMs;

        var progress = Math.Clamp(entity.AnimElapsedMs / WalkDurationOf(entity), 0f, 1f);

        //an entity with no walk frames has no frame stepping to do
        entity.AnimFrameIndex = entity.AnimFrameCount > 0
            ? Math.Clamp((int)(progress * entity.AnimFrameCount), 0, entity.AnimFrameCount - 1)
            : 0;

        if (progress >= 1f)
            ResetToIdle(entity);
    }

    private static void AdvanceIdleAnim(WorldEntity entity, float elapsedMs)
    {
        //per-entity interval is set by UpdateCreatureIdleCycle for creatures; aislings and
        //pre-seeded entities fall through to the default 300ms tick rate.
        var interval = entity.IdleFrameIntervalMs > 0f ? entity.IdleFrameIntervalMs : DEFAULT_IDLE_FRAME_MS;

        entity.IdleAnimElapsedMs += elapsedMs;

        while (entity.IdleAnimElapsedMs >= interval)
        {
            entity.IdleAnimTick++;
            entity.IdleAnimElapsedMs -= interval;
        }
    }

    /// <summary>
    ///     Updates a creature's idle animation cycle, selecting the per-frame interval and rolling a new active loop when
    ///     the previous one completes.
    /// </summary>
    /// <param name="entity">The creature whose idle cycle to advance.</param>
    /// <param name="info">The creature's animation metadata.</param>
    /// <remarks>
    ///     Per-frame timing comes directly from <see cref="CreatureAnimInfo.AnimationIntervalMs" />; cycle selection is
    ///     chosen from <see cref="CreatureAnimInfo.IdleType" />. Intended to be called once per update after
    ///     <see cref="Advance" />.
    /// </remarks>
    public static void UpdateCreatureIdleCycle(WorldEntity entity, in CreatureAnimInfo info)
    {
        entity.IdleFrameIntervalMs = info.AnimationIntervalMs;

        switch (info.IdleType)
        {
            case MpfIdleType.StaticNoIdle:
                entity.IdleOptionalActive = false;
                entity.IdleCycleEndsAt = int.MaxValue;

                return;

            case MpfIdleType.NormalIdle:
                entity.IdleOptionalActive = true;

                if (entity.IdleAnimTick < entity.IdleCycleEndsAt)
                    return;

                entity.IdleCycleEndsAt = entity.IdleAnimTick + Math.Max((int)info.OptionalAnimationFrameCount, 1);

                return;

            case MpfIdleType.NormalPlusOptional:
                if (entity.IdleAnimTick < entity.IdleCycleEndsAt)
                    return;

                entity.IdleOptionalActive = (info.OptionalAnimationProbability > 0)
                                            && (Random.Shared.Next(100) < info.OptionalAnimationProbability);

                int cycleLength = entity.IdleOptionalActive ? info.OptionalAnimationFrameCount : info.StandingFrameCount;
                entity.IdleCycleEndsAt = entity.IdleAnimTick + Math.Max(cycleLength, 1);

                return;
        }
    }

    private static void AdvanceBodyAnim(WorldEntity entity, float elapsedMs)
    {
        entity.AnimElapsedMs += elapsedMs;

        while (entity.AnimElapsedMs >= entity.AnimFrameIntervalMs)
        {
            entity.AnimFrameIndex++;
            entity.AnimElapsedMs -= entity.AnimFrameIntervalMs;
        }

        if (entity.AnimFrameIndex >= entity.AnimFrameCount)
        {
            if (entity.BodyAnimRepeatsLeft > 0)
            {
                entity.BodyAnimRepeatsLeft--;
                entity.AnimFrameIndex = 0;
            } else
                ResetToIdle(entity);
        }
    }

    /// <summary>
    ///     A walk that the server sends: the entity goes from the tile <paramref name="fromX" />, <paramref name="fromY" />
    ///     one tile in <paramref name="direction" />. When the client has the entity on another tile, the entity jumps
    ///     to the tile that it comes from first, so the walk does not go on from a place that is not on its way.
    /// </summary>
    public static void WalkFrom(
        WorldEntity entity,
        int fromX,
        int fromY,
        Direction direction,
        bool isLocalPlayer = false,
        int? walkFrameOverride = null)
    {
        if ((entity.TileX != fromX) || (entity.TileY != fromY))
            SnapToTile(entity);

        (var dx, var dy) = direction.ToTileOffset();
        entity.TileX = fromX + dx;
        entity.TileY = fromY + dy;

        StartWalk(
            entity,
            direction,
            entity.IsRenderedAsCreatureSprite,
            isLocalPlayer,
            walkFrameOverride);
    }

    /// <summary>Draws the entity on its tile now, and ends its glide. Call it where a packet puts the entity on a tile.</summary>
    public static void SnapToTile(WorldEntity entity)
    {
        entity.VisualOffset = Vector2.Zero;
        entity.GlideDurationMs = 0;
    }

    public static void ResetToIdle(WorldEntity entity)
    {
        entity.AnimState = EntityAnimState.Idle;
        entity.ActiveBodyAnimation = null;
        entity.AnimFrameIndex = 0;
        entity.AnimElapsedMs = 0;
    }

    /// <summary>
    ///     Restarts the idle cycle. Call it when an entity changes between a paperdoll aisling and a creature sprite: the
    ///     two forms use different frame counts and intervals, so a tick or a cycle end from one form can select a frame
    ///     that the other form does not have. It also clears the paperdoll idle frame count; the display handler that
    ///     runs after WorldState sets that count again for a paperdoll aisling.
    /// </summary>
    public static void ResetIdleCycle(WorldEntity entity)
    {
        entity.IdleAnimTick = 0;
        entity.IdleAnimElapsedMs = 0;
        entity.IdleCycleEndsAt = 0;
        entity.IdleOptionalActive = false;
        entity.IdleFrameIntervalMs = 0;
        entity.IdleAnimFrameCount = 0;
    }

    /// <summary>
    ///     Immediately terminates any walk, body animation, and emote overlay on the entity. Leaves the idle cycle
    ///     running. It does not move the entity: a glide goes on to the tile. A caller that put the entity on a tile also
    ///     calls <see cref="SnapToTile" />.
    /// </summary>
    public static void CancelAllAnimations(WorldEntity entity)
    {
        ResetToIdle(entity);

        entity.BodyAnimRepeatsLeft = 0;

        entity.ActiveEmoteFrame = -1;
        entity.EmoteElapsedMs = 0;
        entity.EmoteRemainingMs = 0;
        entity.EmoteDurationMs = 0;
        entity.EmoteStartFrame = 0;
        entity.EmoteFrameCount = 0;
    }
    #endregion

    #region Frame Resolution
    /// <summary>
    ///     Returns the correct creature sprite frame index and flip flag for the entity's current animation state.
    /// </summary>
    public static (int FrameIndex, bool Flip) GetCreatureFrame(WorldEntity entity, in CreatureAnimInfo info)
    {
        switch (entity.AnimState)
        {
            case EntityAnimState.Walking:
            {
                var framesPerDir = info.WalkFrameCount;

                if (framesPerDir == 0)
                    return GetCreatureIdleFrame(entity, in info);

                var mappedFrame = MapFrameIndex(entity.AnimFrameIndex, entity.AnimFrameCount, framesPerDir);

                //single-direction sprite: reuse base frames for all directions
                var walkOffset = (info.WalkFrameIndex + framesPerDir + mappedFrame) >= info.TotalFrameCount ? 0 : framesPerDir;

                return entity.Direction switch
                {
                    Direction.Up    => (info.WalkFrameIndex + mappedFrame, false),
                    Direction.Right => (info.WalkFrameIndex + walkOffset + mappedFrame, false),
                    Direction.Down  => (info.WalkFrameIndex + walkOffset + mappedFrame, true),
                    Direction.Left  => (info.WalkFrameIndex + mappedFrame, true),
                    _               => (info.WalkFrameIndex + mappedFrame, false)
                };
            }

            case EntityAnimState.BodyAnim when entity.ActiveBodyAnimation is { } bodyAnim:
            {
                //use the correct attack range based on the active bodyanimation
                (var attackStart, var framesPerDir) = ResolveCreatureAttack(bodyAnim, in info);

                if (framesPerDir == 0)
                    return GetCreatureIdleFrame(entity, in info);

                var animFrame = Math.Min(entity.AnimFrameIndex, framesPerDir - 1);

                //single-direction sprite: reuse base frames for all directions
                var atkOffset = (attackStart + framesPerDir + animFrame) >= info.TotalFrameCount ? 0 : framesPerDir;

                return entity.Direction switch
                {
                    Direction.Up    => (attackStart + animFrame, false),
                    Direction.Right => (attackStart + atkOffset + animFrame, false),
                    Direction.Down  => (attackStart + atkOffset + animFrame, true),
                    Direction.Left  => (attackStart + animFrame, true),
                    _               => (info.AttackFrameIndex + animFrame, false)
                };
            }

            default:
                return GetCreatureIdleFrame(entity, in info);
        }
    }

    /// <summary>
    ///     Returns the correct aisling frame index, flip flag, EPF animation suffix, and front-facing flag for the entity's
    ///     current state. IsFrontFacing determines layer draw order (front vs back).
    /// </summary>
    public static (int FrameIndex, bool Flip, string AnimSuffix, bool IsFrontFacing) GetAislingFrame(WorldEntity entity)
    {
        switch (entity.AnimState)
        {
            case EntityAnimState.Walking:
            {
                var isFront = entity.Direction is Direction.Right or Direction.Down;
                var baseFrame = isFront ? AISLING_RIGHT_WALK_BASE : AISLING_UP_WALK_BASE;
                var frameIndex = baseFrame + Math.Clamp(entity.AnimFrameIndex, 0, DEFAULT_WALK_FRAMES - 1);
                var flip = entity.Direction is Direction.Down or Direction.Left;

                return (frameIndex, flip, "01", isFront);
            }

            //an absent or unresolvable motion yields the idle pose, never a substitute animation
            case EntityAnimState.BodyAnim when entity.ActiveBodyAnimation is { } bodyAnim:
            {
                (var suffix, var framesPerDir, var upStart, var rightStart) = ResolveBodyAnimParams(bodyAnim);

                if (framesPerDir == 0)
                    return GetAislingIdleFrame(entity);

                var isFront = entity.Direction is Direction.Right or Direction.Down;
                var frameIndex = Math.Clamp(entity.AnimFrameIndex, 0, framesPerDir - 1);
                var dirBase = isFront ? rightStart : upStart;
                var flip = entity.Direction is Direction.Down or Direction.Left;

                return (dirBase + frameIndex, flip, suffix, isFront);
            }

            default:
                return GetAislingIdleFrame(entity);
        }
    }

    private static (int FrameIndex, bool Flip, string AnimSuffix, bool IsFrontFacing) GetAislingIdleFrame(WorldEntity entity)
    {
        var isFront = entity.Direction is Direction.Right or Direction.Down;
        var flip = entity.Direction is Direction.Down or Direction.Left;

        if (entity.IdleAnimFrameCount > 0)
            return (entity.IdleAnimTick % entity.IdleAnimFrameCount, flip, "04", isFront);

        return (isFront ? 5 : 0, flip, "01", isFront);
    }
    #endregion

    #region Helpers
    /// <summary>
    ///     Maps a BodyAnimation enum to its EPF animation suffix, frames-per-direction count, and the starting frame index
    ///     for Up and Right directions within that EPF file. Multiple animations can share a single suffix file.
    ///     Returns ("01", 0, 0, 0) — no body animation change — for emotes and for any motion id with no mapping.
    /// </summary>
    public static (string Suffix, int FramesPerDirection, int UpStart, int RightStart) ResolveBodyAnimParams(BodyAnimation anim)
    {
        if (DataUtilities.IsEmote(anim))

            //blowkiss and wave are emotes with body animations from "03"
            return anim switch
            {
                BodyAnimation.BlowKiss => ("03", 2, 2, 4),
                BodyAnimation.Wave     => ("03", 2, 6, 8),
                _                      => ("01", 0, 0, 0)
            };

        //reference: chaosassetmanager animationdefinitions
        return anim switch
        {
            //02 — assail (2 frames per dir)
            BodyAnimation.Assail => ("02", 2, 0, 2),

            //03 — peasant animations (shared file)
            BodyAnimation.HandsUp => ("03", 1, 0, 1),

            //b — priest/bard
            BodyAnimation.PriestCast => ("b", 3, 0, 3),
            BodyAnimation.PlayNotes  => ("b", 3, 6, 9),

            //c — warrior
            BodyAnimation.TwoHandAtk => ("c", 4, 0, 4),
            BodyAnimation.JumpAttack => ("c", 3, 8, 11),
            BodyAnimation.Swipe      => ("c", 2, 14, 16),
            BodyAnimation.HeavySwipe => ("c", 3, 18, 21),
            BodyAnimation.Jump       => ("c", 3, 24, 27),

            //d — monk
            BodyAnimation.Kick           => ("d", 3, 0, 3),
            BodyAnimation.Punch          => ("d", 2, 6, 8),
            BodyAnimation.RoundHouseKick => ("d", 4, 10, 14),

            //e — rogue
            BodyAnimation.Stab         => ("e", 2, 0, 2),
            BodyAnimation.DoubleStab   => ("e", 2, 4, 6),
            BodyAnimation.BowShot      => ("e", 4, 8, 12),
            BodyAnimation.HeavyBowShot => ("e", 6, 16, 22),
            BodyAnimation.LongBowShot  => ("e", 4, 28, 32),

            //f — wizard
            BodyAnimation.WizardCast => ("f", 2, 0, 2),
            BodyAnimation.Summon     => ("f", 4, 4, 8),

            //handsup2 — same as handsup
            BodyAnimation.HandsUp2 => ("03", 1, 0, 1),

            //unknown motion — no body animation. Retail's human image session starts a motion only when it can
            //resolve one from the current body resources, and otherwise does nothing
            _ => ("01", 0, 0, 0)
        };
    }

    /// <summary>
    ///     True when the motion id maps to a real body animation. Emotes and unmapped ids resolve to no frames — see
    ///     <see cref="ResolveBodyAnimParams" />.
    /// </summary>
    public static bool HasBodyAnimation(BodyAnimation anim) => ResolveBodyAnimParams(anim).FramesPerDirection > 0;

    private const float DEFAULT_EMOTE_DURATION_MS = 1500f;

    /// <summary>
    ///     Maps an emote BodyAnimation to the starting frame index, frame count, and total display duration in emot01.epf.
    ///     Multi-frame emotes cycle evenly across the display duration. Returns (-1, 0, 0) for non-emotes.
    /// </summary>
    public static (int StartFrame, int FrameCount, float DurationMs) ResolveEmoteFrames(BodyAnimation anim)
        => anim switch
        {
            BodyAnimation.Smile       => (0, 1, DEFAULT_EMOTE_DURATION_MS),
            BodyAnimation.Cry         => (1, 1, DEFAULT_EMOTE_DURATION_MS),
            BodyAnimation.Frown       => (2, 1, DEFAULT_EMOTE_DURATION_MS),
            BodyAnimation.Wink        => (3, 1, DEFAULT_EMOTE_DURATION_MS),
            BodyAnimation.Surprise    => (4, 1, DEFAULT_EMOTE_DURATION_MS),
            BodyAnimation.Tongue      => (5, 1, DEFAULT_EMOTE_DURATION_MS),
            BodyAnimation.Pleasant    => (6, 1, DEFAULT_EMOTE_DURATION_MS),
            BodyAnimation.Snore       => (7, 2, 2000),
            BodyAnimation.Mouth       => (9, 2, 2000),
            BodyAnimation.BlowKiss    => (2, 2, 2000),
            BodyAnimation.Wave        => (6, 2, 1375),
            BodyAnimation.RockOn      => (11, 1, DEFAULT_EMOTE_DURATION_MS),
            BodyAnimation.Peace       => (12, 1, DEFAULT_EMOTE_DURATION_MS),
            BodyAnimation.Stop        => (13, 1, DEFAULT_EMOTE_DURATION_MS),
            BodyAnimation.Ouch        => (14, 1, DEFAULT_EMOTE_DURATION_MS),
            BodyAnimation.Impatient   => (15, 3, DEFAULT_EMOTE_DURATION_MS),
            BodyAnimation.Shock       => (18, 1, DEFAULT_EMOTE_DURATION_MS),
            BodyAnimation.Pleasure    => (19, 1, DEFAULT_EMOTE_DURATION_MS),
            BodyAnimation.Love        => (20, 1, DEFAULT_EMOTE_DURATION_MS),
            BodyAnimation.SweatDrop   => (21, 1, DEFAULT_EMOTE_DURATION_MS),
            BodyAnimation.Whistle     => (22, 1, DEFAULT_EMOTE_DURATION_MS),
            BodyAnimation.Irritation  => (23, 1, DEFAULT_EMOTE_DURATION_MS),
            BodyAnimation.Silly       => (24, 1, DEFAULT_EMOTE_DURATION_MS),
            BodyAnimation.Cute        => (25, 1, DEFAULT_EMOTE_DURATION_MS),
            BodyAnimation.Yelling     => (26, 1, DEFAULT_EMOTE_DURATION_MS),
            BodyAnimation.Mischievous => (27, 1, DEFAULT_EMOTE_DURATION_MS),
            BodyAnimation.Evil        => (28, 1, DEFAULT_EMOTE_DURATION_MS),
            BodyAnimation.Horror      => (29, 1, DEFAULT_EMOTE_DURATION_MS),
            BodyAnimation.PuppyDog    => (30, 1, DEFAULT_EMOTE_DURATION_MS),
            BodyAnimation.StoneFaced  => (31, 1, DEFAULT_EMOTE_DURATION_MS),
            BodyAnimation.Tears       => (32, 3, DEFAULT_EMOTE_DURATION_MS),
            BodyAnimation.FiredUp     => (35, 3, DEFAULT_EMOTE_DURATION_MS),
            BodyAnimation.Confused    => (38, 4, 2000),
            _                         => (-1, 0, 0)
        };

    private static (int FrameIndex, bool Flip) GetCreatureIdleFrame(WorldEntity entity, in CreatureAnimInfo info)
    {
        (var baseIndex, var dirOffset, var frameCount) = GetCreatureIdleLoop(in info, entity.IdleOptionalActive);

        //cycle through the standing frames using the entity's idle tick
        var frameTick = frameCount > 1 ? entity.IdleAnimTick % frameCount : 0;

        return ToDirectionalFrame(in info, baseIndex + frameTick, dirOffset, entity.Direction);
    }

    /// <summary>
    ///     Returns the first idle frame index and flip flag for a creature sprite facing the given direction. Does not require
    ///     a WorldEntity — suitable for portraits, previews, and other static rendering. Follows the same idle rules as the
    ///     world, at the first tick of the standing loop.
    /// </summary>
    public static (int FrameIndex, bool Flip) GetCreatureIdleFrame(in CreatureAnimInfo info, Direction direction)
    {
        (var baseIndex, var dirOffset, _) = GetCreatureIdleLoop(in info, optionalActive: false);

        return ToDirectionalFrame(in info, baseIndex, dirOffset, direction);
    }

    /// <summary>
    ///     The first frame, the offset to the second facing, and the length of a creature's idle loop. The world and the
    ///     static pickers share it, so a portrait shows the frame the creature stands on in the world.
    /// </summary>
    private static (int BaseIndex, int DirOffset, int FrameCount) GetCreatureIdleLoop(in CreatureAnimInfo info, bool optionalActive)
    {
        int baseIndex;
        int dirOffset;
        int frameCount;

        //must align with UpdateCreatureIdleCycle: StaticNoIdle always holds the first walk frame
        //(even when StandingFrameCount > 0) because no idle loop is defined.
        if (info.OptionalAnimationFrameCount == 0)
        {
            baseIndex = info.WalkFrameIndex;
            dirOffset = info.WalkFrameCount;
            frameCount = 1;
        } else if ((info.StandingFrameCount == 0) || (info.StandingFrameCount == info.OptionalAnimationFrameCount))
        {
            //NormalIdle: one continuous loop that always starts at StandingFrameIndex, even when
            //StandingFrameCount is zero.
            baseIndex = info.StandingFrameIndex;
            frameCount = info.OptionalAnimationFrameCount;
            dirOffset = info.OptionalAnimationFrameCount;
        } else
        {
            //NormalPlusOptional: cycle length depends on which loop was picked this cycle.
            baseIndex = info.StandingFrameIndex;
            frameCount = optionalActive ? info.OptionalAnimationFrameCount : info.StandingFrameCount;
            dirOffset = info.OptionalAnimationFrameCount;
        }

        //single-direction sprite: second direction frames don't exist — reuse base frames for all directions
        if ((baseIndex + dirOffset) >= info.TotalFrameCount)
            dirOffset = 0;

        return (baseIndex, dirOffset, frameCount);
    }

    private static (int FrameIndex, bool Flip) ToDirectionalFrame(in CreatureAnimInfo info, int frame, int dirOffset, Direction direction)
    {
        (var index, var flip) = direction switch
        {
            Direction.Up    => (frame, false),
            Direction.Right => (frame + dirOffset, false),
            Direction.Down  => (frame + dirOffset, true),
            Direction.Left  => (frame, true),
            _               => (frame, false)
        };

        //a sprite with fewer frames than its header declares holds its last frame, and never reads past the end
        return (Math.Clamp(index, 0, Math.Max(info.TotalFrameCount - 1, 0)), flip);
    }

    /// <summary>
    ///     Computes the starting visual offset for a walk animation. The entity has already moved to the new tile; this offset
    ///     places it visually at the old position, then lerps to zero.
    /// </summary>
    private static Vector2 GetWalkOffset(Direction direction)
        => direction switch
        {
            Direction.Up    => new Vector2(-28, 14),
            Direction.Right => new Vector2(-28, -14),
            Direction.Down  => new Vector2(28, -14),
            Direction.Left  => new Vector2(28, 14),
            _               => Vector2.Zero
        };

    /// <summary>
    ///     The offset of a walk at <paramref name="progress" /> (0 to 1): from <paramref name="startOffset" /> to zero, in
    ///     whole pixels. A start on the line of a step (two pixels across for each pixel down) has one position for each
    ///     pixel down, each on that line, so the sprite and the camera do not wobble off it. A walk that goes on from the
    ///     end of a walk in another direction starts off that line, and goes straight to the tile.
    /// </summary>
    internal static Vector2 GetGlideOffset(Vector2 startOffset, float progress)
    {
        var left = 1f - Math.Clamp(progress, 0f, 1f);

        if (Math.Abs(startOffset.X) != (2 * Math.Abs(startOffset.Y)))
            return new Vector2(MathF.Round(startOffset.X * left), MathF.Round(startOffset.Y * left));

        var down = MathF.Round(Math.Abs(startOffset.Y) * left);

        return new Vector2(Math.Sign(startOffset.X) * 2 * down, Math.Sign(startOffset.Y) * down);
    }

    /// <summary>
    ///     Maps a logical frame index (0..logicalCount-1) to an actual frame index (0..actualCount-1) proportionally. Used
    ///     when the walk animation has a different frame count than the default 5.
    /// </summary>
    private static int MapFrameIndex(int logicalFrame, int logicalCount, int actualCount)
    {
        if ((logicalCount <= 0) || (actualCount <= 0))
            return 0;

        return Math.Clamp(logicalFrame * actualCount / logicalCount, 0, actualCount - 1);
    }
    #endregion
}