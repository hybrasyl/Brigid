#region
using Brigid.Data.AssetPacks;
using SkiaSharp;
#endregion

namespace Brigid.Rendering;

/// <summary>What <see cref="PackCreatureCrops.Crop" /> gave.</summary>
internal enum PackCropResult
{
    /// <summary>The frame, cropped to the box of its creature.</summary>
    Cropped,

    /// <summary>
    ///     The creature has no box yet: no frame read, or no frame has a visible pixel. The creature waits for its retry
    ///     time, which decides for every frame of it.
    /// </summary>
    CreatureWaits,

    /// <summary>The frame did not read or crop, or the creature has no such frame.</summary>
    FrameFailed
}

/// <summary>
///     The crops of the frames of the pack creatures (BRIG-178, BRIG-227). Every frame of a creature is cropped to one
///     box: the tightest rectangle that holds every visible pixel of all its pair-master frames, so the bottom-center
///     anchor stays the same in each frame. A box that a frame could not read for does not hold that frame; when the
///     frame reads later and has pixels outside the box, the box grows, and the frames cropped before it have another
///     crop. Pure of the graphics device: the renderer makes the textures. It is not thread safe.
/// </summary>
internal sealed class PackCreatureCrops(Func<long>? clock = null)
{
    private readonly Dictionary<int, (SKRectI Box, bool AllRead)> Boxes = [];

    //the creatures with no box, so their frames are decoded once for each retry of the creature, not once for each
    //retry of each frame
    private readonly MissedKeys<int> MissedCreatures = new(clock);

    /// <summary>
    ///     Crops frame <paramref name="frameIndex" /> (the pair index) of <paramref name="spriteId" />.
    ///     <paramref name="grew" /> is true when this frame grew the box of the creature, so the frames cropped before it
    ///     have another crop. The caller owns <paramref name="cropped" />.
    /// </summary>
    public PackCropResult Crop(CreaturePack pack, int spriteId, int frameIndex, out SKImage? cropped, out bool grew)
    {
        cropped = null;
        grew = false;

        if ((frameIndex < 0) || (frameIndex >= pack.GetPairCount(spriteId)))
            return PackCropResult.FrameFailed;

        if (!TryGetBox(pack, spriteId, out var box, out var allRead))
            return PackCropResult.CreatureWaits;

        if ((pack.ReadFrame(spriteId, frameIndex, out var image) != PackRead.Found) || image is null)
            return PackCropResult.FrameFailed;

        using (image)
        {
            if (!allRead)
            {
                var grown = GrowBox(box, FindAlphaBoundingBox(image));

                if (grown != box)
                {
                    box = grown;
                    Boxes[spriteId] = (grown, false);
                    grew = true;
                }
            }

            cropped = CropTo(image, box);
        }

        return cropped is null ? PackCropResult.FrameFailed : PackCropResult.Cropped;
    }

    /// <summary>
    ///     The box of <paramref name="spriteId" />, made at its first use. Every cropped frame has its size, so its height
    ///     is the height of the creature above its anchor. False while the creature has no box.
    /// </summary>
    public bool TryGetBox(CreaturePack pack, int spriteId, out SKRectI box) => TryGetBox(pack, spriteId, out box, out _);

    /// <summary>Forgets every box and every creature that waits, at a map change.</summary>
    public void Clear()
    {
        Boxes.Clear();
        MissedCreatures.Clear();
    }

    private bool TryGetBox(CreaturePack pack, int spriteId, out SKRectI box, out bool allRead)
    {
        if (Boxes.TryGetValue(spriteId, out var known))
        {
            (box, allRead) = known;

            return true;
        }

        box = SKRectI.Empty;
        allRead = false;

        if (MissedCreatures.IsWaiting(spriteId))
            return false;

        (box, allRead) = ComputeUnionBox(pack, spriteId, pack.GetPairCount(spriteId));

        if (box.IsEmpty)
        {
            MissedCreatures.Add(spriteId);

            return false;
        }

        MissedCreatures.Remove(spriteId);
        Boxes[spriteId] = (box, allRead);

        return true;
    }

    /// <summary>
    ///     The union of the boxes of all pair-master frames of a creature. The box is empty when no frame has a visible
    ///     pixel. <c>AllRead</c> is false when a frame was <see cref="PackRead.Unreadable" />, because the box then does not
    ///     hold that frame, which can read later. A bad frame (<see cref="PackRead.Missing" />) never shows, so the box is
    ///     complete without it.
    /// </summary>
    internal static (SKRectI Box, bool AllRead) ComputeUnionBox(CreaturePack pack, int spriteId, int pairCount)
    {
        var allRead = true;
        var box = SKRectI.Empty;

        for (var i = 0; i < pairCount; i++)
        {
            var read = pack.ReadFrame(spriteId, i, out var image);

            if (image is null)
            {
                allRead &= read != PackRead.Unreadable;

                continue;
            }

            using (image)
                box = GrowBox(box, FindAlphaBoundingBox(image));
        }

        return (box, allRead);
    }

    /// <summary>
    ///     Crops a frame to the box of its creature. The frames of a creature can have different sizes, so the box can go
    ///     past a smaller frame; the part outside it is transparent, and every frame keeps the size and the anchor of the
    ///     box.
    /// </summary>
    internal static SKImage? CropTo(SKImage image, SKRectI box)
    {
        if ((box.Right <= image.Width) && (box.Bottom <= image.Height))
            return image.Subset(box);

        using var surface = SKSurface.Create(new SKImageInfo(box.Width, box.Height, SKColorType.Rgba8888, SKAlphaType.Premul));

        if (surface is null)
            return null;

        surface.Canvas.Clear(SKColors.Transparent);
        surface.Canvas.DrawImage(image, -box.Left, -box.Top);

        return surface.Snapshot();
    }

    /// <summary>The box grown to hold the visible pixels of a frame. A frame with no visible pixel keeps the box.</summary>
    internal static SKRectI GrowBox(SKRectI box, SKRectI frameBox)
        => frameBox.IsEmpty ? box : box.IsEmpty ? frameBox : SKRectI.Union(box, frameBox);

    /// <summary>The tightest rectangle that holds every pixel with an alpha above 0, in the coordinates of the image.</summary>
    private static SKRectI FindAlphaBoundingBox(SKImage image)
    {
        using var bitmap = SKBitmap.FromImage(image);
        var width = bitmap.Width;
        var height = bitmap.Height;
        var minX = width;
        var minY = height;
        var maxX = -1;
        var maxY = -1;

        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
            if (bitmap.GetPixel(x, y).Alpha > 0)
            {
                minX = Math.Min(minX, x);
                maxX = Math.Max(maxX, x);
                minY = Math.Min(minY, y);
                maxY = Math.Max(maxY, y);
            }

        return maxX < 0 ? SKRectI.Empty : new SKRectI(minX, minY, maxX + 1, maxY + 1);
    }
}
