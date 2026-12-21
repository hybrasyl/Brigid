#region
using Brigid.Data.AssetPacks;
using Brigid.Rendering.Utility;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Rendering;

/// <summary>
///     Renders and caches item sprites for ground display and the dialog item portrait. Separate from UiRenderer's
///     permanent icon cache — these textures are evicted on map change. Stores frame offset metadata (Left/Top) for
///     proper visual centering. Cache key includes both sprite ID and dye color.
/// </summary>
public sealed class ItemRenderer : IDisposable
{
    //square footprint of the missing-item placeholder, in pixels — roughly a tile-sized checkerboard centered on the
    //ground tile so a referenced-but-absent item sprite is a visible marker instead of an invisible pickup.
    private const int MISSING_ITEM_SIZE = 28;

    //the pack sprite, else the legacy sprite, else null (the placeholder). A sprite whose pack read was unreadable
    //reads again after its retry time, with no map change
    private readonly PackArtCache<(int SpriteId, byte Color), ItemSprite> SpriteCache
        = new(ReadPackSprite, LegacySprite, static sprite => sprite.Texture.Dispose());

    //keyed by (source sprite texture, paint height, packed argb) — gndattr water-tile tint applied to the lower portion of the sprite. Cleared on map change.
    //the tint of a sprite that the pack art replaced stays until then, with the replaced sprite
    private readonly Dictionary<(Texture2D Source, int PaintHeight, uint PackedColor), Texture2D> GroundTintCache = [];

    //shared checkerboard sprite served for any item present in neither the pack nor legacy EPF. Not stored in
    //SpriteCache (which disposes every value on map change), so it can never be double-freed; rebuilt lazily after Clear.
    private ItemSprite? MissingItemSprite;

    public void Dispose() => Clear();

    /// <summary>
    ///     Disposes all cached textures and clears the cache. Call on map change.
    /// </summary>
    public void Clear()
    {
        SpriteCache.Clear();
        GroundTintCache.DisposeAndClear();
        MissingItemSprite?.Texture.Dispose();
        MissingItemSprite = null;
    }

    /// <summary>
    ///     Lazily builds (and caches) the checkerboard placeholder served when an item sprite is present in neither the
    ///     <c>item_icons</c> pack nor the legacy EPF archive. Tightly cropped (no frame padding) so it centers on the tile.
    /// </summary>
    private ItemSprite GetMissingItemSprite()
    {
        if (MissingItemSprite is not null)
            return MissingItemSprite;

        var texture = ImageUtil.BuildMissingPlaceholder(TextureConverter.Device, MISSING_ITEM_SIZE, MISSING_ITEM_SIZE);
        var sprite = new ItemSprite(texture, 0, 0);
        MissingItemSprite = sprite;

        return sprite;
    }

    /// <summary>
    ///     Draws a ground item sprite centered on the tile, using visual content bounds to ignore transparent padding.
    /// </summary>
    public void Draw(
        SpriteBatch batch,
        Camera camera,
        int spriteId,
        byte color,
        float tileCenterX,
        float tileCenterY,
        int groundPaintHeight,
        Color groundTintColor)
    {
        var sprite = GetSprite(spriteId, color);

        if (sprite is null)
            return;

        var texture = sprite.Texture;

        var contentWidth = texture.Width - sprite.FrameLeft;
        var contentHeight = texture.Height - sprite.FrameTop;

        //integer division: odd content dimensions (e.g. gold piles 23x15, 30x17) would otherwise produce
        //fractional draw positions; with PointClamp + premultiplied alpha that drops the boundary row at the
        //rasterization edge.
        var contentCenterX = sprite.FrameLeft + contentWidth / 2;
        var contentCenterY = sprite.FrameTop + contentHeight / 2;
        var drawX = tileCenterX - contentCenterX;
        var drawY = tileCenterY - contentCenterY;
        var screenPos = camera.WorldToScreen(new Vector2(drawX, drawY));

        //items sit at the tile with the whole sprite visually "on the ground" — anchor the tint at the texture bottom so
        //the lower `paintHeight` pixels are submerged.
        var drawTexture = texture;

        if (groundPaintHeight > 0)
        {
            var key = (Source: texture, PaintHeight: groundPaintHeight, PackedColor: groundTintColor.PackedValue);

            if (!GroundTintCache.TryGetValue(key, out var groundTinted))
            {
                groundTinted = ImageUtil.BuildGroundTinted(
                    TextureConverter.Device,
                    texture,
                    groundPaintHeight,
                    texture.Height,
                    groundTintColor);
                GroundTintCache[key] = groundTinted;
            }

            drawTexture = groundTinted;
        }

        batch.Draw(drawTexture, screenPos, Color.White);
    }

    /// <summary>
    ///     Returns the ground item sprite for the given sprite and dye color. <paramref name="sprite" /> can carry the
    ///     0x8000 wire flag (the dialog item portrait gives the raw value). <see cref="ItemIconSource" /> gives the
    ///     image: the <c>item_icons</c> packs first, then the legacy EPF + palette pipeline. The cache key is the color
    ///     that the server sent, so a lookup that hits the cache asks no pack.
    /// </summary>
    public ItemSprite? GetSprite(int sprite, byte color = 0)
    {
        var spriteId = ItemSpriteIds.ToSpriteId(sprite);

        //the cache keeps a null too, so a sprite that no source has is not looked up in each frame that it shows
        if (SpriteCache.Get((spriteId, color)) is { } cachedSprite)
            return cachedSprite;

        //terminal miss: serve the shared placeholder (never itself cached, so it can't be double-freed) so a
        //referenced-but-absent item id is a visible marker rather than an invisible ground pickup. spriteId 0 stays
        //null — it is the "no sprite" sentinel, not a missing asset.
        return spriteId > 0 ? GetMissingItemSprite() : null;
    }

    private static PackRead ReadPackSprite((int SpriteId, byte Color) key, out ItemSprite? sprite)
    {
        var read = ItemIconSource.ReadFromPacks(key.SpriteId, key.Color, out var image);
        sprite = SpriteOf(image);

        return read;
    }

    private static ItemSprite? LegacySprite((int SpriteId, byte Color) key) => SpriteOf(ItemIconSource.LoadFromLegacy(key.SpriteId, key.Color));

    private static ItemSprite? SpriteOf(ItemImage? loaded)
    {
        if (loaded is not { } image)
            return null;

        using (image.Image)
        {
            var texture = TextureConverter.ToTexture2D(image.Image);

            //a pack PNG is tightly cropped (offsets 0); a legacy frame keeps its Left/Top padding
            return new ItemSprite(texture, image.FrameLeft, image.FrameTop);
        }
    }

    /// <summary>
    ///     A ground item sprite texture with its EPF frame's Left/Top transparent padding offsets, used to compute visual
    ///     content bounds for tile-centered drawing.
    /// </summary>
    public sealed record ItemSprite(Texture2D Texture, int FrameLeft, int FrameTop);
}