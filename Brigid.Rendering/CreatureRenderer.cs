#region
using Brigid.Data;
using Brigid.Data.AssetPacks;
using Brigid.Rendering.Models;
using Brigid.Rendering.Utility;
using DALib.Definitions;
using DALib.Drawing;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Rendering;

/// <summary>
///     Renders creature/NPC sprites from MpfFile data with a per-frame Texture2D cache. Cached frames are keyed by
///     (spriteId, frameIndex). Call <see cref="Clear" /> on map change to evict all cached textures.
/// </summary>
public sealed class CreatureRenderer : IDisposable
{
    //square footprint of the missing-creature placeholder, in pixels. Bottom-center anchored so the checkerboard
    //box sits on the entity's tile — large enough to be an unmissable "this sprite is absent" marker and to give the
    //entity a clickable hitbox (see WorldScreen.DrawEntity, which only registers a hitbox when the draw returns a
    //non-zero bottom edge).
    private const int MISSING_CREATURE_SIZE = 48;

    private readonly Dictionary<(int SpriteId, int FrameIndex), SpriteFrame> FrameCache = [];
    private readonly Dictionary<Texture2D, Texture2D> GroupTintCache = [];
    private readonly Dictionary<Texture2D, Texture2D> HighlightTintCache = [];
    private readonly Dictionary<Texture2D, Texture2D> HitTintCache = [];

    //keyed by (source frame texture, paint height, packed argb) — one entry per unique gndattr/tile combo per frame. Cleared on map change.
    private readonly Dictionary<(Texture2D Source, int PaintHeight, uint PackedColor), Texture2D> GroundTintCache = [];

    //average of (CenterY - Top) across all frames, keyed by spriteId.
    //used by overlay positioning to derive a stable "sprite top" for each creature sprite.
    //uses the frame's visible top row, which differs from the bitmap top row when Top > 0 (transparent padding).
    private readonly Dictionary<int, int> AverageTopOffsetCache = [];

    //the union box of each pack creature, to which every frame of it is cropped. Cleared on map change.
    private readonly PackCreatureCrops PackCrops = new();

    //the pack frames that did not load, so a bad pack entry is not decoded again in each frame
    private readonly MissedKeys<(int SpriteId, int FrameIndex)> MissedPackFrames = new();

    //the cached pack frames whose creature box grew after their crop: each one is cropped again at its next get, and
    //keeps its old texture until a crop succeeds
    private readonly HashSet<(int SpriteId, int FrameIndex)> StaleFrames = [];

    //the frames that a new crop replaced: a deferred batch can still hold their textures, so they are disposed at the
    //next clear
    private readonly List<SpriteFrame> RetiredFrames = [];

    //shared checkerboard frame served for any creature sprite that resolves in neither the pack nor legacy MPF.
    //Built once, reused across every missing sprite (never stored in FrameCache so map-change disposal doesn't
    //double-free it), and rebuilt lazily after Clear disposes it.
    private SpriteFrame? MissingCreatureFrame;

    /// <inheritdoc />
    public void Dispose() => Clear();

    /// <summary>
    ///     Disposes all cached frame and tint textures. Call on map change.
    /// </summary>
    public void Clear()
    {
        FrameCache.DisposeAndClear();
        AverageTopOffsetCache.Clear();
        PackCrops.Clear();
        MissedPackFrames.Clear();
        StaleFrames.Clear();

        foreach (var frame in RetiredFrames)
            frame.Dispose();

        RetiredFrames.Clear();
        GroundTintCache.DisposeAndClear();
        MissingCreatureFrame?.Dispose();
        MissingCreatureFrame = null;
        ClearTintCaches();
    }

    /// <summary>
    ///     Lazily builds (and caches) the checkerboard placeholder frame served when a creature sprite is present in
    ///     neither the <c>creature_sprites</c> pack nor the legacy MPF archive. Bottom-center anchored to the tile,
    ///     matching the pack-frame anchor convention.
    /// </summary>
    private SpriteFrame GetMissingCreatureFrame()
    {
        if (MissingCreatureFrame is not null)
            return MissingCreatureFrame.Value;

        var texture = ImageUtil.BuildMissingPlaceholder(TextureConverter.Device, MISSING_CREATURE_SIZE, MISSING_CREATURE_SIZE);

        var frame = new SpriteFrame(
            texture,
            CenterX: (short)(MISSING_CREATURE_SIZE / 2),
            CenterY: MISSING_CREATURE_SIZE,
            Left: 0,
            Top: 0);

        MissingCreatureFrame = frame;

        return frame;
    }

    /// <summary>
    ///     Disposes all cached highlight and group tint textures. Call when tint state changes (e.g., hovered entity changes).
    /// </summary>
    public void ClearTintCaches()
    {
        HighlightTintCache.DisposeAndClear();
        GroupTintCache.DisposeAndClear();
        HitTintCache.DisposeAndClear();
    }

    /// <summary>
    ///     Draws a creature sprite at the given tile center, applying the requested tint. Returns the screen-space Y of the
    ///     texture bottom edge, or 0 if the sprite could not be drawn.
    /// </summary>
    public int Draw(
        SpriteBatch batch,
        Camera camera,
        int spriteId,
        int frameIndex,
        bool flip,
        float tileCenterX,
        float tileCenterY,
        Vector2 visualOffset,
        EntityTintType tint,
        int groundPaintHeight,
        Color groundTintColor,
        float alpha = 1f)
    {
        if (GetFrame(spriteId, frameIndex) is not { Texture: { } texture } frame)
            return 0;

        var texCenterX = frame.CenterX - Math.Min(0, (int)frame.Left);
        var texCenterY = frame.CenterY - Math.Min(0, (int)frame.Top);
        var anchorX = flip ? texture.Width - texCenterX : texCenterX;

        var drawX = tileCenterX + visualOffset.X - anchorX;
        var drawY = tileCenterY + visualOffset.Y - texCenterY;
        var screenPos = camera.WorldToScreen(new Vector2(drawX, drawY));

        if (alpha > 0)
        {
            var effects = flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None;

            //ground tint baked into a per-(source, paintHeight, color) cache first; entity tint chains on top of the result.
            var sourceTexture = texture;

            if (groundPaintHeight > 0)
            {
                var key = (Source: texture, PaintHeight: groundPaintHeight, PackedColor: groundTintColor.PackedValue);

                if (!GroundTintCache.TryGetValue(key, out var groundTinted))
                {
                    groundTinted = ImageUtil.BuildGroundTinted(
                        TextureConverter.Device,
                        texture,
                        groundPaintHeight,
                        frame.CenterY,
                        groundTintColor);
                    GroundTintCache[key] = groundTinted;
                }

                sourceTexture = groundTinted;
            }

            var drawTexture = tint switch
            {
                EntityTintType.Highlight => HighlightTintCache.GetOrAdd(sourceTexture, static src => ImageUtil.BuildHoverTinted(TextureConverter.Device, src)),
                EntityTintType.Group     => GroupTintCache.GetOrAdd(sourceTexture, static src => ImageUtil.BuildGroupTinted(TextureConverter.Device, src)),
                EntityTintType.HitTint   => HitTintCache.GetOrAdd(sourceTexture, static src => ImageUtil.BuildHitTinted(TextureConverter.Device, src)),
                _                        => sourceTexture
            };

            batch.Draw(
                drawTexture,
                screenPos,
                null,
                Color.White * alpha,
                0f,
                Vector2.Zero,
                1f,
                effects,
                0f);
        }

        return (int)screenPos.Y + texture.Height;
    }

    /// <summary>
    ///     Returns the average height above the entity anchor reached by this sprite's frames, in pixels. Used by overlay
    ///     positioning to derive a stable "sprite top" that accounts for frame-to-frame variance without per-frame jitter.
    ///     Cached per spriteId after the first call. Returns 0 if the sprite cannot be loaded. For a pack creature it is
    ///     the height of its union box, which every cropped frame has (the anchor is at the bottom centre), with no frame
    ///     read; a creature with no box yet shows the placeholder, and its height is not cached.
    /// </summary>
    public int GetAverageTopOffset(int spriteId)
    {
        if (AverageTopOffsetCache.TryGetValue(spriteId, out var cached))
            return cached;

        if (AssetPackRegistry.GetCreaturePackFor(spriteId) is { } pack)
        {
            if (!PackCrops.TryGetBox(pack, spriteId, out var box))
                return spriteId > 0 ? MISSING_CREATURE_SIZE : 0;

            AverageTopOffsetCache[spriteId] = box.Height;

            return box.Height;
        }

        var palettized = DataContext.CreatureSprites.GetCreatureSprite(spriteId);

        if (palettized is null)
        {
            //sprite absent from both sources — the placeholder box is fully above the anchor (bottom-center), so its
            //"top offset" is its full height. Keeps overlay positioning consistent with the drawn placeholder.
            if (spriteId <= 0)
                return 0;

            AverageTopOffsetCache[spriteId] = MISSING_CREATURE_SIZE;

            return MISSING_CREATURE_SIZE;
        }

        var mpf = palettized.Entity;

        if (mpf.Count == 0)
            return 0;

        var sum = 0;

        for (var i = 0; i < mpf.Count; i++)
        {
            var frame = mpf[i];
            sum += frame.CenterY - frame.Top;
        }

        var average = sum / mpf.Count;
        AverageTopOffsetCache[spriteId] = average;

        return average;
    }

    /// <summary>
    ///     Returns animation metadata for a creature sprite — walk/attack/standing frame ranges and total frame count. Returns
    ///     null if the sprite cannot be loaded. Probes the modern <c>creature_sprites</c> pack first; on miss falls
    ///     back to the legacy MPF metadata.
    /// </summary>
    public CreatureAnimInfo? GetAnimInfo(int spriteId)
    {
        if (AssetPackRegistry.GetCreaturePackFor(spriteId) is { } pack)
            return SynthesizeStaticAnimInfo(pack.GetPairCount(spriteId));

        var palettized = DataContext.CreatureSprites.GetCreatureSprite(spriteId);

        if (palettized is null)
            //sprite absent from both sources — hand back single-frame info so DrawCreature proceeds to the placeholder
            //frame (GetFrame serves the same checkerboard) instead of bailing out and leaving the entity invisible.
            return spriteId > 0 ? SynthesizeStaticAnimInfo(1) : null;

        var mpf = palettized.Entity;

        return new CreatureAnimInfo(
            mpf.WalkFrameIndex,
            mpf.WalkFrameCount,
            mpf.AttackFrameIndex,
            mpf.AttackFrameCount,
            mpf.Attack2StartIndex,
            mpf.Attack2FrameCount,
            mpf.Attack3StartIndex,
            mpf.Attack3FrameCount,
            mpf.StandingFrameIndex,
            mpf.StandingFrameCount,
            mpf.OptionalAnimationFrameCount,
            mpf.OptionalAnimationProbability,
            mpf.AnimationIntervalMs,
            mpf.Count);
    }

    /// <summary>
    ///     Synthesizes single-frame <see cref="CreatureAnimInfo" /> for a pack-served creature. All animation
    ///     ranges (walk, attack, attack2, attack3, standing) collapse to a single frame so
    ///     <c>AnimationSystem.GetCreatureFrame</c> always returns frame 0 (or frame 1 for the second pair when both
    ///     <c>nw</c> and <c>es</c> masters exist). The legacy single-direction-sprite check
    ///     (<c>WalkFrameIndex + 2*WalkFrameCount + frame &gt;= TotalFrameCount</c>) yields the right behavior:
    ///     single-pair → reuse frame 0 for all directions, two-pair → frame 0 for N/W, frame 1 for E/S.
    /// </summary>
    private static CreatureAnimInfo SynthesizeStaticAnimInfo(int pairCount) =>
        new(
            WalkFrameIndex: 0,
            WalkFrameCount: 1,
            AttackFrameIndex: 0,
            AttackFrameCount: 1,
            Attack2StartIndex: 0,
            Attack2FrameCount: 0,
            Attack3StartIndex: 0,
            Attack3FrameCount: 0,
            StandingFrameIndex: 0,
            StandingFrameCount: 1,
            OptionalAnimationFrameCount: 0,
            OptionalAnimationProbability: 0,
            AnimationIntervalMs: 100,
            TotalFrameCount: pairCount);

    /// <summary>
    ///     Returns the rendered sprite frame for a creature at the given frame index. Returns null if the sprite or frame
    ///     cannot be loaded. Probes the modern <c>creature_sprites</c> pack first; on miss falls back to legacy MPF.
    /// </summary>
    public SpriteFrame? GetFrame(int spriteId, int frameIndex)
    {
        var key = (spriteId, frameIndex);

        if (FrameCache.TryGetValue(key, out var cached))
        {
            if ((StaleFrames.Count > 0) && StaleFrames.Contains(key) && !MissedPackFrames.IsWaiting(key)
                && AssetPackRegistry.GetCreaturePackFor(spriteId) is { } stalePack)
                return CropAgain(stalePack, key, cached);

            return cached;
        }

        //the first pack that covers the sprite owns the whole creature (frames, pair count, bounding box), so frames
        //from two packs never mix in one creature
        if (AssetPackRegistry.GetCreaturePackFor(spriteId) is { } pack)
        {
            if (!MissedPackFrames.IsWaiting(key))
            {
                var result = LoadPackFrame(pack, key, out var packed);

                if (packed is not null)
                {
                    FrameCache[key] = packed.Value;
                    MissedPackFrames.Remove(key);

                    return packed;
                }

                //a creature that waits has one retry time for all its frames, so the frame keeps no time of its own
                if (result == PackCropResult.FrameFailed)
                    MissedPackFrames.Add(key);
            }

            //pack claims the sprite but the entry is degenerate/undecodable — serve the placeholder rather than
            //letting the entity vanish (a malformed pack shouldn't be less visible than a missing one).
            return spriteId > 0 ? GetMissingCreatureFrame() : null;
        }


        var palettized = DataContext.CreatureSprites.GetCreatureSprite(spriteId);

        if (palettized is null)
            //sprite absent from both pack and legacy MPF — the terminal miss. Serve the checkerboard placeholder so a
            //referenced-but-absent creature (e.g. a custom sprite id the client has no asset for) is visible and
            //clickable instead of silently invisible.
            return spriteId > 0 ? GetMissingCreatureFrame() : null;

        var mpf = palettized.Entity;

        if ((frameIndex < 0) || (frameIndex >= mpf.Count))
            return null;

        var mpfFrame = mpf[frameIndex];

        using var image = Graphics.RenderImage(mpfFrame, palettized.Palette);

        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        if (image is null)
            return null;

        var texture = TextureConverter.ToTexture2D(image);

        var spriteFrame = new SpriteFrame(
            texture,
            mpfFrame.CenterX,
            mpfFrame.CenterY,
            mpfFrame.Left,
            mpfFrame.Top);

        FrameCache[key] = spriteFrame;

        return spriteFrame;
    }

    /// <summary>
    ///     Loads a frame from the modern <c>creature_sprites</c> pack. The frame index is the pair index (0 = first
    ///     authored pair, 1 = second authored pair). Every frame of a creature is cropped to its union box
    ///     (<see cref="PackCreatureCrops" />), so the bottom-center anchor stays the same in each frame. A frame that grows
    ///     the box marks the other cached frames of the creature for another crop.
    /// </summary>
    private PackCropResult LoadPackFrame(CreaturePack pack, (int SpriteId, int FrameIndex) key, out SpriteFrame? frame)
    {
        frame = null;
        var result = PackCrops.Crop(pack, key.SpriteId, key.FrameIndex, out var cropped, out var grew);

        if (cropped is null)
            return result;

        if (grew)
        {
            AverageTopOffsetCache.Remove(key.SpriteId);

            foreach (var other in FrameCache.Keys)
                if ((other.SpriteId == key.SpriteId) && (other != key))
                    StaleFrames.Add(other);
        }

        using (cropped)
        {
            var texture = TextureConverter.ToTexture2D(cropped);
            frame = new SpriteFrame(texture, CenterX: (short)(texture.Width / 2), CenterY: (short)texture.Height, Left: 0, Top: 0);
        }

        return result;
    }

    //a frame cropped to a box that grew: the new crop replaces it, and a crop that fails keeps the old frame until its
    //retry, so the creature does not change to the placeholder
    private SpriteFrame CropAgain(CreaturePack pack, (int SpriteId, int FrameIndex) key, SpriteFrame cached)
    {
        var result = LoadPackFrame(pack, key, out var cropped);

        if (cropped is not { } frame)
        {
            if (result == PackCropResult.FrameFailed)
                MissedPackFrames.Add(key);

            return cached;
        }

        StaleFrames.Remove(key);
        MissedPackFrames.Remove(key);
        RetiredFrames.Add(cached);
        FrameCache[key] = frame;

        return frame;
    }

    /// <summary>
    ///     Returns the walk frame count for a creature sprite, or null if the sprite cannot be loaded.
    /// </summary>
    public int? GetWalkFrameCount(int spriteId)
    {
        var info = GetAnimInfo(spriteId);

        return info?.WalkFrameCount;
    }
}

/// <summary>
///     Creature animation metadata describing frame index ranges, counts, and idle timing for every animation state
///     (walk, attack, standing).
/// </summary>
public readonly record struct CreatureAnimInfo(
    byte WalkFrameIndex,
    byte WalkFrameCount,
    byte AttackFrameIndex,
    byte AttackFrameCount,
    byte Attack2StartIndex,
    byte Attack2FrameCount,
    byte Attack3StartIndex,
    byte Attack3FrameCount,
    byte StandingFrameIndex,
    byte StandingFrameCount,
    byte OptionalAnimationFrameCount,
    byte OptionalAnimationProbability,
    int AnimationIntervalMs,
    int TotalFrameCount)
{
    /// <summary>
    ///     The <see cref="MpfIdleType" /> that governs this creature's idle animation behavior.
    /// </summary>
    public MpfIdleType IdleType => MpfFile.DetectIdleType(StandingFrameCount, OptionalAnimationFrameCount);
}