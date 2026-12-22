#region
using Brigid.Controls.Components;
using Brigid.Data.AssetPacks;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>
///     The Map window of the new HUD (BRIG-202, D53, D64): the town map of the current map in the map area, fitted with no
///     crop and centred (<see cref="TownMapImage" />), with the animated <c>tmuser.epf</c> marker on the player's tile. A map
///     with no town map shows "No map". The legend at the right shows the map's name in its header; its pins are BRIG-213.
///     The world screen gives the map (<see cref="ShowMap" />) when the window opens and at each map change. The window
///     keeps the image of its map over a close, so an open on the same map loads nothing; a change of map while it is
///     closed lets the image go (<see cref="Release" />). A load whose pack could not be read (BRIG-227) shows what it got
///     and loads the map again after the retry time, at an open or while the window shows. A pack image replaces the
///     legacy image, and only the pack that the read found replaces a lower pack's image.
/// </summary>
internal sealed class MapWindowControl : HudWindowContent
{
    private const string NO_MAP = "No map";

    private readonly Func<(int X, int Y)?> PlayerTile;
    private readonly HudBox MapBox;
    private readonly TownMapView View;
    private readonly UIImage Marker;
    private readonly UILabel NoMapText;
    private readonly HudBox Legend;
    private readonly UILabel LegendHeader;
    private float ImageScale;
    private (int Id, int Width, int Height)? ShownMap;
    private Func<(TownMapImage? Image, PackRead Read)>? LoadShown;
    private readonly MissedKeys<(int Id, int Width, int Height)> MissedMaps;
    private Texture2D[]? MarkerFrames;
    private int MarkerFrame;
    private float MarkerTimer;

    /// <param name="playerTile">The player's tile now, or null when the player is not on the map.</param>
    /// <param name="clock">The time of the retries, in ms; the tests give their own.</param>
    public MapWindowControl(Func<(int X, int Y)?> playerTile, Func<long>? clock = null)
    {
        Name = "map_window";
        PlayerTile = playerTile;
        MissedMaps = new MissedKeys<(int Id, int Width, int Height)>(clock);

        MapBox = new HudBox("map", Rectangle.Empty);
        AddChild(MapBox);

        View = new TownMapView { Name = "town_map" };
        MapBox.AddChild(View);

        Marker = new UIImage { Name = "marker", IsHitTestVisible = false, Visible = false };
        MapBox.AddChild(Marker);

        NoMapText = HudText.Label("no_map", ThemeRoles.TextDisabled, HorizontalAlignment.Center);
        NoMapText.Text = NO_MAP;
        MapBox.AddChild(NoMapText);

        Legend = new HudBox("legend", Rectangle.Empty);
        AddChild(Legend);

        LegendHeader = HudText.Label("header", ThemeRoles.TextTitle, HorizontalAlignment.Center);
        Legend.AddChild(LegendHeader);
    }

    /// <summary>The town map shown, or null.</summary>
    internal TownMapImage? Image => View.Image;

    /// <summary>The place of the image in the map area.</summary>
    internal Rectangle ImageBounds => View.Bounds;

    internal bool NoMapShown => NoMapText.Visible;

    internal string LegendTitle => LegendHeader.Text;

    /// <summary>The pixel of the map area that the marker points at, or null when the marker does not show.</summary>
    internal Point? MarkerPoint { get; private set; }

    /// <summary>
    ///     Shows the town map of <paramref name="map" /> (its id and size), or "No map" when <paramref name="load" /> gives
    ///     no image, and <paramref name="name" /> in the legend header. The window keeps the image of the map that it
    ///     shows, so for that map it calls <paramref name="load" /> only when the last load could not read a pack and its
    ///     retry time has ended. The window owns the image and disposes it when it shows another map.
    /// </summary>
    public void ShowMap((int Id, int Width, int Height) map, Func<(TownMapImage? Image, PackRead Read)> load, string name)
    {
        LegendHeader.Text = name;
        LoadShown = load;

        if (ShownMap != map)
        {
            View.Image?.Dispose();
            MissedMaps.Clear();
            (View.Image, var read) = load();
            ShownMap = map;
            NoteRead(map, read);
        }
        else if (MissedMaps.IsDue(map))
            LoadAgain(map);

        ShowImage();
    }

    private void NoteRead((int Id, int Width, int Height) map, PackRead read)
    {
        if (read == PackRead.Unreadable)
            MissedMaps.Add(map);
        else
            MissedMaps.Remove(map);
    }

    //a load gives the art: an image from the pack replaces the image, and a lower pack's image replaces only the legacy one
    private void LoadAgain((int Id, int Width, int Height) map)
    {
        var (image, read) = LoadShown!();
        NoteRead(map, read);

        if (image is null)
            return;

        //the legacy image again, or a lower pack's image in place of a pack image: the new image never showed
        if (View.Image is { } shown && (!image.FromPack || ((read != PackRead.Found) && shown.FromPack)))
        {
            image.Dispose();

            return;
        }

        View.Image?.Dispose();
        View.Image = image;
    }

    private void ShowImage()
    {
        NoMapText.Visible = View.Image is null;
        PlaceImage();
        PlaceMarker();
    }

    /// <summary>Shows <paramref name="name" /> in the legend header: a refresh of the same map can rename it.</summary>
    public void SetMapName(string name) => LegendHeader.Text = name;

    /// <summary>Lets the image go: the player left its map while the window was closed.</summary>
    public void Release()
    {
        View.Image?.Dispose();
        View.Image = null;
        ShownMap = null;
        LoadShown = null;
        MissedMaps.Clear();
        NoMapText.Visible = true;
        PlaceImage();
        PlaceMarker();
    }

    protected override void LayOut(int width, int height)
    {
        var areas = MainHudLayout.MapIn(width, height);
        MapBox.SetBounds(areas[0]);
        NoMapText.SetBounds(new Rectangle(0, 0, areas[0].Width, areas[0].Height));
        Legend.SetBounds(areas[1]);
        LegendHeader.SetBounds(new Rectangle(0, 0, areas[1].Width, MainHudLayout.PLACEHOLDER_HEADER));
        PlaceImage();
    }

    private void PlaceImage()
    {
        if (View.Image is not { } image)
        {
            View.SetBounds(Rectangle.Empty);

            return;
        }

        var inset = MainHudLayout.MAP_IMAGE_INSET;
        var area = new Rectangle(inset, inset, MapBox.Width - 2 * inset, MapBox.Height - 2 * inset);
        var (bounds, scale) = TownMapImage.Fit(image.Width, image.Height, area);
        View.SetBounds(bounds);
        ImageScale = scale;
    }

    //the projection gives the image pixel of the player's tile; the image's scale and place give the map area pixel
    private void PlaceMarker()
    {
        MarkerPoint = (View.Image?.Projection is { } projection) && (PlayerTile() is { } tile)
            ? ToArea(projection.Project(tile.X, tile.Y))
            : null;

        if (MarkerPoint is { } point)
        {
            Marker.X = point.X - TownMapMarker.POINT_X;
            Marker.Y = point.Y - TownMapMarker.POINT_Y;
        }

        Marker.Visible = MarkerPoint is not null && (Marker.Texture is not null);
    }

    private Point ToArea((float X, float Y) pixel) => new(View.X + (int)MathF.Round(pixel.X * ImageScale), View.Y + (int)MathF.Round(pixel.Y * ImageScale));

    public override void Update(GameTime gameTime)
    {
        if (!Visible)
            return;

        if ((ShownMap is { } map) && MissedMaps.IsDue(map))
        {
            LoadAgain(map);
            ShowImage();
        }

        MarkerFrames ??= TownMapMarker.LoadFrames();

        if (MarkerFrames is { Length: > 0 } frames)
        {
            MarkerTimer += (float)gameTime.ElapsedGameTime.TotalSeconds;

            if (MarkerTimer >= TownMapMarker.FRAME_SECONDS)
            {
                MarkerTimer -= TownMapMarker.FRAME_SECONDS;
                MarkerFrame = (MarkerFrame + 1) % frames.Length;
            }

            Marker.Texture = frames[MarkerFrame];
            Marker.Width = Marker.Texture.Width;
            Marker.Height = Marker.Texture.Height;
        }

        PlaceMarker();
        base.Update(gameTime);
    }

    public override void Dispose()
    {
        View.Image?.Dispose();
        View.Image = null;

        //the frames belong to the renderer's cache
        Marker.Texture = null;
        base.Dispose();
    }

    /// <summary>The image of the town map, drawn at the native pixels of its place.</summary>
    private sealed class TownMapView : UIElement
    {
        public TownMapView() => IsHitTestVisible = false;

        public TownMapImage? Image { get; set; }

        public override void Draw(SpriteBatch spriteBatch)
        {
            base.Draw(spriteBatch);

            if (Visible && (Image is not null) && (ClipRect.Width > 0) && (ClipRect.Height > 0))
                Image.Draw(spriteBatch, ScreenBounds, ClipRect);
        }
    }
}
