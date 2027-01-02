#region
using Brigid.Data;
using Brigid.Data.AssetPacks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SkiaSharp;
#endregion

namespace Brigid.Rendering;

/// <summary>
///     The town map of one map for the Map window of the new HUD (BRIG-202) and the retail layouts:
///     the <c>town_maps</c> pack image, else the legacy composite of <c>national.dat</c> (the frame, the icon bar, the town image and the name, as the retail town map
///     draws them), with the <see cref="TownMapProjection" /> that puts a tile on it. The window fits the image into its map
///     area with no crop (<see cref="Fit" />). The image is scaled once at the native pixel size of that area
///     (<see cref="ThemeArt.Scale" />), as a theme part is, and made again when the native size changes (a resize). Call
///     <see cref="Draw" /> only from the UI thread; dispose the image in an update, when the window shows another map.
/// </summary>
public sealed class TownMapImage : IDisposable
{
    private readonly SKImage Source;
    private Texture2D? Scaled;

    internal TownMapImage(SKImage source, TownMapProjection? projection, bool fromPack)
    {
        Source = source;
        Projection = projection;
        FromPack = fromPack;
    }

    /// <summary>The width of the image, in its own pixels.</summary>
    public int Width => Source.Width;

    /// <summary>The height of the image, in its own pixels.</summary>
    public int Height => Source.Height;

    /// <summary>Where a tile is on the image, or null when the image has none (a map with no size).</summary>
    public TownMapProjection? Projection { get; }

    /// <summary>True for a <c>town_maps</c> pack image; false for the legacy composite.</summary>
    public bool FromPack { get; }

    /// <summary>
    ///     The town map of <paramref name="mapId" />, a map of <paramref name="mapWidth" /> × <paramref name="mapHeight" />
    ///     tiles: the pack image with its declared projection, else the standard one, else the legacy composite with the
    ///     projection of its <c>_tcoord.txt</c> line. Null when the map has neither. <paramref name="read" /> is the result
    ///     of the pack read (BRIG-227): <see cref="PackRead.Unreadable" /> when a pack could not be read, so the caller
    ///     loads the map again later.
    /// </summary>
    public static TownMapImage? Load(ushort mapId, int mapWidth, int mapHeight, out PackRead read)
    {
        read = AssetPackRegistry.ReadTownMap(mapId, out var image, out var declared);

        if (image is not null)
            return new TownMapImage(image, declared ?? TownMapProjection.Default(mapWidth, mapHeight, image.Width, image.Height), true);

        return LoadLegacy(mapId);
    }

    private static TownMapImage? LoadLegacy(ushort mapId)
    {
        if (TownMapCoords.Find(mapId) is not { } entry)
            return null;

        using var town = LoadLayer($"_t{mapId}.spf");

        if (town is null)
            return null;

        using var surface = SKSurface.Create(new SKImageInfo(TownMapCoords.FRAME_WIDTH, TownMapCoords.FRAME_HEIGHT, SKColorType.Rgba8888, SKAlphaType.Premul));

        if (surface is null)
            return null;

        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        DrawLayer(canvas, "_t_back.spf", static _ => 0, 0);
        DrawLayer(canvas, "_t_icon.spf", Centred, TownMapCoords.ICON_BAR_Y);
        canvas.DrawImage(town, entry.ImageX, entry.Y);
        DrawLayer(canvas, $"_t{mapId}n.spf", Centred, TownMapCoords.NAME_Y);

        return new TownMapImage(surface.Snapshot(), TownMapProjection.Legacy(entry, town.Width, town.Height), false);
    }

    private static int Centred(int width) => (TownMapCoords.FRAME_WIDTH - width) / 2;

    private static SKImage? LoadLayer(string fileName) => UiRenderer.LoadLegacy(fileName, static file => DataContext.UserControls.GetNationalSpfImage(file));

    private static void DrawLayer(SKCanvas canvas, string fileName, Func<int, int> x, int y)
    {
        using var layer = LoadLayer(fileName);

        if (layer is not null)
            canvas.DrawImage(layer, x(layer.Width), y);
    }

    /// <summary>
    ///     The place of an image of <paramref name="width" /> × <paramref name="height" /> in <paramref name="area" />: the
    ///     largest size that shows all of it, centred, and the scale from image pixels to that place.
    /// </summary>
    public static (Rectangle Bounds, float Scale) Fit(int width, int height, Rectangle area)
    {
        var place = ThemeLayout.ContainDestination(width, height, area.Width, area.Height);
        var fitWidth = (int)MathF.Round(place.Width);
        var fitHeight = (int)MathF.Round(place.Height);

        return (new Rectangle(area.X + (area.Width - fitWidth) / 2, area.Y + (area.Height - fitHeight) / 2, fitWidth, fitHeight), place.Width / width);
    }

    /// <summary>Draws the image scaled into the logical <paramref name="bounds" />, clipped to <paramref name="clip" />.</summary>
    public void Draw(SpriteBatch spriteBatch, Rectangle bounds, Rectangle clip)
    {
        var (scaleX, scaleY) = FontEngine.Instance.NativeScale;
        var native = ThemeLayout.ToNative(bounds, scaleX, scaleY);

        if ((native.Width <= 0) || (native.Height <= 0))
            return;

        //the UI draws once in a frame, so the batch that last used the old texture has ended: it can go at once
        if ((Scaled is null) || (Scaled.Width != native.Width) || (Scaled.Height != native.Height))
        {
            Scaled?.Dispose();
            Scaled = MakeScaled(native.Width, native.Height);
        }

        if (Scaled is not null)
            ThemeArt.DrawNative(spriteBatch, Scaled, native, clip, scaleX, scaleY);
    }

    private Texture2D? MakeScaled(int width, int height)
    {
        using var scaled = ThemeArt.Scale(Source, width, height);

        return scaled is null ? null : TextureConverter.ToTexture2D(scaled);
    }

    public void Dispose()
    {
        Scaled?.Dispose();
        Scaled = null;
        Source.Dispose();
    }
}
