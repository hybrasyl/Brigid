#region
using Brigid.Models;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Rendering;

/// <summary>
///     Where an entity draws in this frame, in world pixels (BRIG-246). The tile of an entity is its logical position; the
///     drawn position also has the offset of its walk. The camera, the overlays, the light and the hit boxes ask here, so
///     that one place decides how an entity moves between two positions.
/// </summary>
internal static class DrawnPosition
{
    /// <summary>The drawn position of the top left corner of the entity's tile.</summary>
    public static Vector2 OriginOf(WorldEntity entity, int mapHeight)
        => Camera.TileToWorld(entity.TileX, entity.TileY, mapHeight) + entity.VisualOffset;

    /// <summary>The drawn position of the centre of the entity's tile.</summary>
    public static Vector2 CentreOf(WorldEntity entity, int mapHeight)
        => OriginOf(entity, mapHeight) + new Vector2(DaLibConstants.HALF_TILE_WIDTH, DaLibConstants.HALF_TILE_HEIGHT);

    /// <summary>The drawn position of the centre of the entity's tile, for a caller that has the centre of the tile.</summary>
    public static Vector2 CentreOf(WorldEntity entity, float tileCenterX, float tileCenterY)
        => new Vector2(tileCenterX, tileCenterY) + entity.VisualOffset;
}
