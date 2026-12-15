#region
using DALib.Definitions;
#endregion

namespace Brigid.Data;

/// <summary>
///     Where a tile of the map is on a town map image (BRIG-202): the image pixel of the top corner of a tile. A legacy town
///     map takes its projection from <c>_tcoord.txt</c> (<see cref="Legacy" />, the retail rule); a <c>town_maps</c> pack
///     image declares one (<see cref="Declared" />), else it takes the standard inner cutout (<see cref="Default" />).
/// </summary>
public abstract record TownMapProjection
{
    //the iso render that the town map baker fits into the cutout: DALib's RenderMap with a foreground padding of 64
    private const int RENDER_PADDING = 64;

    /// <summary>The image pixel of the top corner of tile (<paramref name="tileX" />, <paramref name="tileY" />).</summary>
    public abstract (float X, float Y) Project(int tileX, int tileY);

    /// <summary>
    ///     A declared projection: the top corner of tile (0, 0) at (<paramref name="originX" />, <paramref name="originY" />),
    ///     and a tile diamond of <paramref name="tileWidth" /> × <paramref name="tileHeight" /> pixels. A step along x goes
    ///     half a tile right and down; a step along y goes half a tile left and down.
    /// </summary>
    public static TownMapProjection Declared(float originX, float originY, float tileWidth, float tileHeight)
        => new DeclaredTownMapProjection(originX, originY, tileWidth, tileHeight);

    /// <summary>
    ///     The projection of a legacy town map: the town image of <paramref name="imageWidth" /> ×
    ///     <paramref name="imageHeight" /> at the offset of its <c>_tcoord.txt</c> line in the frame, with the map's diamond
    ///     fitted to the image, in frame pixels. Null for a line with no tiles on an axis.
    /// </summary>
    public static TownMapProjection? Legacy(TownMapEntry entry, int imageWidth, int imageHeight)
        => (entry.TileWidth > 0) && (entry.TileHeight > 0) ? new LegacyTownMapProjection(entry, imageWidth, imageHeight) : null;

    /// <summary>
    ///     The standard projection of a <c>town_maps</c> image that declares none: the map's iso render fitted, centred, into
    ///     the inner cutout of the frame (<see cref="TownMapCoords.Cutout" />), as the baker draws it. A wider image scales
    ///     the frame by its width (a 2x image is 1136 wide); a taller image keeps the cutout at the top. Null for a map or an
    ///     image with no size.
    /// </summary>
    public static TownMapProjection? Default(int mapWidth, int mapHeight, int imageWidth, int imageHeight)
    {
        if ((mapWidth <= 0) || (mapHeight <= 0) || (imageWidth <= 0) || (imageHeight <= 0))
            return null;

        const int halfWidth = CONSTANTS.HALF_TILE_WIDTH;
        const int halfHeight = CONSTANTS.HALF_TILE_HEIGHT;
        var cutout = TownMapCoords.Cutout;
        var renderWidth = (mapWidth + mapHeight + 1) * halfWidth;
        var renderHeight = (mapWidth + mapHeight + 1) * halfHeight + RENDER_PADDING;
        var fit = MathF.Min((float)cutout.Width / renderWidth, (float)cutout.Height / renderHeight);
        var left = cutout.X + (cutout.Width - renderWidth * fit) / 2;
        var top = cutout.Y + (cutout.Height - renderHeight * fit) / 2;
        var scale = (float)imageWidth / TownMapCoords.FRAME_WIDTH;

        return Declared(
            (left + mapHeight * halfWidth * fit) * scale,
            (top + RENDER_PADDING * fit) * scale,
            2 * halfWidth * fit * scale,
            2 * halfHeight * fit * scale);
    }
}

/// <summary>A projection that a pack declares, or the default one: a fixed tile diamond from an origin.</summary>
public sealed record DeclaredTownMapProjection(float OriginX, float OriginY, float TileWidth, float TileHeight) : TownMapProjection
{
    public override (float X, float Y) Project(int tileX, int tileY)
        => (OriginX + (tileX - tileY) * TileWidth / 2, OriginY + (tileX + tileY) * TileHeight / 2);
}

/// <summary>
///     The retail projection of a <c>_tcoord.txt</c> line. It keeps the retail integer arithmetic, which cuts each product
///     to whole pixels, so the marker of the classic town map stays on the retail pixel.
/// </summary>
public sealed record LegacyTownMapProjection(TownMapEntry Entry, int ImageWidth, int ImageHeight) : TownMapProjection
{
    public override (float X, float Y) Project(int tileX, int tileY)
    {
        var imageX = Entry.ImageX;
        var total = Entry.TileWidth + Entry.TileHeight;
        var pivotX = ImageWidth * Entry.TileHeight / total + imageX;

        var x = (imageX - 1 + ImageWidth - pivotX) * tileX / Entry.TileWidth
                + pivotX
                + (imageX - pivotX) * tileY / Entry.TileHeight;

        var y = ImageHeight * Entry.TileWidth / total * tileX / Entry.TileWidth
                + Entry.Y
                + ImageHeight * Entry.TileHeight / total * tileY / Entry.TileHeight;

        return (x, y);
    }
}
