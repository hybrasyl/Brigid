#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Data.AssetPacks;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.World;

/// <summary>
///     The town map of one map (<see cref="TownMapImage" />), fitted into the pane with no crop and centred, with the animated
///     <c>tmuser.epf</c> marker on the player's tile, or "No map". The Map window of New (BRIG-202) and the town map of the
///     retail layouts (<see cref="Popups.TownMapControl" />) show it. The pane owns its image. A load whose pack could not be
///     read (BRIG-227) shows what it got, and the pane loads the map again after the retry time, at a
///     <see cref="ShowMap" /> or while it shows. A pack image replaces the legacy image, and only the pack that the read
///     found replaces a lower pack's image. The pane takes no mouse.
/// </summary>
internal sealed class TownMapPane : UIPanel
{
    private const string NO_MAP = "No map";

    private readonly Func<(int X, int Y)?> PlayerTile;
    private readonly TownMapView View = new() { Name = "image" };
    private readonly UIImage Marker = new() { Name = "marker", IsHitTestVisible = false, Visible = false };
    private readonly UILabel NoMapText = ThemedText.Label("no_map", ThemeRoles.TextDisabled, HorizontalAlignment.Center);
    private readonly MissedKeys<(int Id, int Width, int Height)> MissedMaps;
    private float ImageScale;
    private (int Id, int Width, int Height)? ShownMap;
    private Func<(TownMapImage? Image, PackRead Read)>? LoadShown;
    private Texture2D[]? MarkerFrames;
    private int MarkerFrame;
    private float MarkerTimer;

    /// <param name="playerTile">The player's tile now, or null when the player is not on the map.</param>
    /// <param name="clock">The time of the retries, in ms; the tests give their own.</param>
    public TownMapPane(Func<(int X, int Y)?> playerTile, Func<long>? clock = null)
    {
        Name = "town_map";
        IsHitTestVisible = false;
        PlayerTile = playerTile;
        MissedMaps = new MissedKeys<(int Id, int Width, int Height)>(clock);
        NoMapText.Text = NO_MAP;

        AddChild(View);
        AddChild(Marker);
        AddChild(NoMapText);
    }

    /// <summary>The town map shown, or null.</summary>
    internal TownMapImage? Image => View.Image;

    /// <summary>The place of the image in the pane.</summary>
    internal Rectangle ImageBounds => View.Bounds;

    internal bool NoMapShown => NoMapText.Visible;

    /// <summary>The pixel of the pane that the marker points at, or null when the marker does not show.</summary>
    internal Point? MarkerPoint { get; private set; }

    /// <summary>
    ///     Shows the town map of <paramref name="map" /> (its id and size), or "No map" when <paramref name="load" /> gives
    ///     no image. The pane keeps the image of the map that it shows, so for that map it calls <paramref name="load" />
    ///     only when the last load could not read a pack and its retry time has ended.
    /// </summary>
    public void ShowMap((int Id, int Width, int Height) map, Func<(TownMapImage? Image, PackRead Read)> load)
    {
        LoadShown = load;

        if (ShownMap != map)
        {
            View.Image?.Dispose();
            MissedMaps.Clear();
            (View.Image, var read) = load();
            ShownMap = map;
            MissedMaps.Note(map, read);
        }
        else if (MissedMaps.IsDue(map))
            LoadAgain(map);

        ShowImage();
    }

    /// <summary>Lets the image go.</summary>
    public void Release()
    {
        View.Image?.Dispose();
        View.Image = null;
        ShownMap = null;
        LoadShown = null;
        MissedMaps.Clear();
        ShowImage();
    }

    public override void SetBounds(Rectangle bounds)
    {
        base.SetBounds(bounds);
        NoMapText.SetBounds(new Rectangle(0, 0, bounds.Width, bounds.Height));
        PlaceImage();
    }

    //a load gives the art: an image from the pack replaces the image, and a lower pack's image replaces only the legacy one
    private void LoadAgain((int Id, int Width, int Height) map)
    {
        var (image, read) = LoadShown!();
        MissedMaps.Note(map, read);

        if (image is null)
            return;

        //the legacy image again, or a lower pack's image in place of a pack image: the new image never showed
        if (View.Image is { } shown && !PackWalk.Replaces(read, image.FromPack, shown.FromPack))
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

    private void PlaceImage()
    {
        if (View.Image is not { } image)
        {
            View.SetBounds(Rectangle.Empty);

            return;
        }

        var (bounds, scale) = TownMapImage.Fit(image.Width, image.Height, new Rectangle(0, 0, Width, Height));
        View.SetBounds(bounds);
        ImageScale = scale;
    }

    //the projection gives the image pixel of the player's tile; the image's scale and place give the pixel of the pane
    private void PlaceMarker()
    {
        MarkerPoint = (View.Image?.Projection is { } projection) && (PlayerTile() is { } tile)
            ? ToPane(projection.Project(tile.X, tile.Y))
            : null;

        if (MarkerPoint is { } point)
        {
            Marker.X = point.X - TownMapMarker.POINT_X;
            Marker.Y = point.Y - TownMapMarker.POINT_Y;
        }

        Marker.Visible = MarkerPoint is not null && (Marker.Texture is not null);
    }

    private Point ToPane((float X, float Y) pixel) => new(View.X + (int)MathF.Round(pixel.X * ImageScale), View.Y + (int)MathF.Round(pixel.Y * ImageScale));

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
