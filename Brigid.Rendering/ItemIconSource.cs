#region
using Brigid.Data;
using Brigid.Data.AssetPacks;
using Chaos.DarkAges.Definitions;
using DALib.Drawing;
using SkiaSharp;
#endregion

namespace Brigid.Rendering;

/// <summary>
///     Gives the image of an item sprite, for every item surface: ground items and the dialog portrait
///     (<see cref="ItemRenderer" />), and the inventory, bank, shop, item menu, exchange and equipment icons
///     (<see cref="UiRenderer.GetItemIcon" />). It removes the item flag of a wire value, asks the <c>item_icons</c>
///     packs in their order (priority, then file name) through <see cref="ReadFromPacks" />, and then reads the legacy
///     EPF through <see cref="LoadFromLegacy" />. A pack entry that does not decode passes the lookup to the next pack.
///     The caches of the surfaces keep the pack art and the legacy art apart, so they read the packs again after an
///     unreadable result (<see cref="PackArtCache{TKey,TValue}" />).
/// </summary>
public static class ItemIconSource
{
    /// <summary>
    ///     Asks the <c>item_icons</c> packs in their order for <paramref name="sprite" />, dyed with
    ///     <paramref name="color" />. A pack that cannot read the entry does not stop the walk, but the result is then
    ///     <see cref="PackRead.Unreadable" />, also with a later pack's image (<see cref="PackWalk" />). The caller owns
    ///     the returned image.
    /// </summary>
    public static PackRead ReadFromPacks(int sprite, byte color, out ItemImage? image)
    {
        image = null;
        var spriteId = ItemSpriteIds.ToSpriteId(sprite);

        if (spriteId == 0)
            return PackRead.Missing;

        var walk = new PackWalk();

        foreach (var pack in AssetPackRegistry.ItemPacks)
        {
            if (!pack.HasItem(spriteId) || !walk.Take(pack.ReadItemImage(spriteId, out var decoded)) || decoded is null)
                continue;

            image = new ItemImage(DyeFromPack(pack, spriteId, decoded, color), 0, 0);

            return walk.Found;
        }

        return walk.NotFound;
    }

    //the pack that gives the image also decides the dye. gives the dyed image and disposes the source, or gives the
    //source when there is no dye
    private static SKImage DyeFromPack(ItemPack pack, int spriteId, SKImage source, byte color)
    {
        if ((color == 0) || !pack.IsDyeable(spriteId, source) || !DataContext.AislingDrawData.DyeColorTable.Contains(color))
            return source;

        var dyed = ItemDyePass.ApplyDyeFindReplace(source, DataContext.AislingDrawData.DyeColorTable[color]);
        source.Dispose();

        return dyed;
    }

    /// <summary>
    ///     The legacy EPF image of <paramref name="sprite" />, dyed with <paramref name="color" />, or null when the legacy
    ///     sheet does not have it (and for sprite 0). The caller owns the returned image.
    /// </summary>
    public static ItemImage? LoadFromLegacy(int sprite, byte color)
    {
        var spriteId = ItemSpriteIds.ToSpriteId(sprite);

        if (spriteId == 0)
            return null;

        var palettized = DataContext.PanelSprites.GetItemSprite(spriteId);

        if (palettized is null)
            return null;

        //ApplyDye leaves a palette without the dye ramp as it is, so a dye cannot overwrite unrelated colors
        var palette = DataContext.AislingDrawData.ApplyDye(palettized.Palette, (DisplayColor)color);
        var image = Graphics.RenderImage(palettized.Entity, palette);

        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        return image is null ? null : new ItemImage(image, palettized.Entity.Left, palettized.Entity.Top);
    }
}

/// <summary>
///     An item image and its frame offsets. A pack image is tightly cropped, so its frame offsets are 0. A legacy image
///     keeps its EPF frame's Left/Top padding.
/// </summary>
public readonly record struct ItemImage(SKImage Image, int FrameLeft, int FrameTop);
