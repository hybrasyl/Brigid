#region
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Rendering;

/// <summary>
///     Where the camera puts the player in the world area of a HUD. Two heights were set by hand: in a world of 308 px the
///     player tile is 178 px below the top, and in a world of 424 px it is 208 px below. One rule gives both: the tile
///     moves 30 px for each 116 px of height, and each other height gets its place from that. Across, the tile is half a
///     tile left of the centre, so its middle is on the centre.
/// </summary>
internal static class CameraPlacement
{
    private const int LOW_HEIGHT = 308;
    private const int LOW_TILE_TOP = 178;
    private const int HIGH_HEIGHT = 424;
    private const int HIGH_TILE_TOP = 208;

    /// <summary>The camera offset for a world area of the size of <paramref name="viewport" />.</summary>
    public static Vector2 OffsetFor(Rectangle viewport)
    {
        var tileTop = LOW_TILE_TOP
                      + (int)Math.Round(
                          (viewport.Height - LOW_HEIGHT) * (HIGH_TILE_TOP - LOW_TILE_TOP) / (double)(HIGH_HEIGHT - LOW_HEIGHT));

        //the camera puts the tile at the centre plus the offset; the centre can be on a half pixel
        return new Vector2(-DaLibConstants.HALF_TILE_WIDTH, tileTop - viewport.Height / 2f);
    }
}
