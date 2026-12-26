#region
using Brigid.Collections;
using Brigid.Controls.Components;
using Brigid.Data;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.World.Popups;

/// <summary>
///     Display-only town map overlay of the retail layouts. When a <c>town_maps</c> .datf pack provides a full-panel image for
///     the current map it is drawn as-is (no marker); otherwise it falls back to the legacy composite built from
///     <c>national.dat</c> assets — the national map background with an animated player marker. Triggered by T key or
///     HUD button, dismissed by Escape, T, or any click. The new HUD shows the Map window instead (BRIG-202), which puts the
///     marker on a pack image too.
/// </summary>
public sealed class TownMapControl : UIPanel
{
    private const int FRAME_WIDTH = TownMapCoords.FRAME_WIDTH;
    private const int FRAME_HEIGHT = TownMapCoords.FRAME_HEIGHT;

    //uiimage children — created on show, removed on hide
    private UIImage? BackgroundImage;
    private UIImage? IconBarImage;
    private UIImage? TownImageLayer;
    private UIImage? NameLabelImage;
    private UIImage? MarkerImage;

    //marker animation frames (swapped onto markerimage.texture each tick)
    private Texture2D[]? MarkerFrames;

    //marker animation + projection state
    private int MarkerFrame;
    private float MarkerTimer;
    private TownMapProjection? Projection;

    //click-to-dismiss tracking (requires down then up)
    private bool MouseDownReceived;

    public TownMapControl()
    {
        Width = FRAME_WIDTH;
        Height = FRAME_HEIGHT;
        X = (640 - FRAME_WIDTH) / 2;
        Y = (480 - FRAME_HEIGHT) / 2;
        Visible = false;
        UsesControlStack = true;
        ZIndex = 2;
    }

    /// <summary>
    ///     Shows the town map for the given map ID if a matching town image exists. Loads all assets from national.dat,
    ///     computes the player marker position, and sets Visible = true.
    /// </summary>
    public void Show(short mapId, int playerTileX, int playerTileY)
    {
        //modern path: a town_maps .datf pack supplies a complete, pre-composited full-panel image (frame + art +
        //name baked in). Draw it in place of the legacy national.dat five-layer composite, with no player marker; the Map
        //window of the new HUD has the marker. Authored at 568x406 so a native 1:1 draw fills the panel.
        var modernTexture = UiRenderer.Instance?.GetTownMapImage(mapId);

        if (modernTexture is not null)
        {
            ShowModern(modernTexture);

            return;
        }

        if (TownMapCoords.Find(mapId) is not { } entry)
            return;

        //check that the town spf exists before committing to show
        if (!DatArchives.National.TryGetValue($"_t{mapId}.spf", out _))
            return;

        //clear previous children
        ClearLayers();

        //layer 1: background at (0, 0) — fills the panel
        BackgroundImage = LoadSpfAsImage("_t_back.spf");

        if (BackgroundImage is not null)
            AddChild(BackgroundImage);

        //layer 2: icon bar
        IconBarImage = LoadSpfAsImage("_t_icon.spf");

        if (IconBarImage is not null)
        {
            //center horizontally within the frame, position in lower area
            IconBarImage.X = (FRAME_WIDTH - IconBarImage.Width) / 2;
            IconBarImage.Y = TownMapCoords.ICON_BAR_Y;
            AddChild(IconBarImage);
        }

        //layer 3: town image — _tcoord.txt x is the left offset (see TownMapEntry.ImageX), y is the top offset
        TownImageLayer = LoadSpfAsImage($"_t{mapId}.spf");

        if (TownImageLayer is not null)
        {
            TownImageLayer.X = entry.ImageX;
            TownImageLayer.Y = entry.Y;
            AddChild(TownImageLayer);
        }

        //layer 4: name label — centered horizontally, near top
        NameLabelImage = LoadSpfAsImage($"_t{mapId}n.spf");

        if (NameLabelImage is not null)
        {
            NameLabelImage.X = (FRAME_WIDTH - NameLabelImage.Width) / 2;
            NameLabelImage.Y = TownMapCoords.NAME_Y;
            AddChild(NameLabelImage);
        }

        //layer 5: player position marker
        Projection = TownImageLayer is null ? null : TownMapProjection.Legacy(entry, TownImageLayer.Width, TownImageLayer.Height);
        MarkerFrames = TownMapMarker.LoadFrames();

        if (MarkerFrames is { Length: > 0 } && TownImageLayer is not null)
        {
            MarkerImage = new UIImage
            {
                Texture = MarkerFrames[0],
                Width = MarkerFrames[0].Width,
                Height = MarkerFrames[0].Height
            };
            UpdateMarkerPosition(playerTileX, playerTileY);
            AddChild(MarkerImage);
        }

        MarkerFrame = 0;
        MarkerTimer = 0;
        MouseDownReceived = false;
        InputDispatcher.Instance?.PushControl(this);
        Visible = true;
    }

    /// <summary>
    ///     Shows a pack-provided full-panel town map: a single image child at the panel origin, no marker/name/icon
    ///     layers. The texture is a cached <see cref="UiRenderer" /> asset, so its disposal is a no-op — <see
    ///     cref="ClearLayers" /> just detaches it like the legacy layers.
    /// </summary>
    private void ShowModern(Texture2D texture)
    {
        ClearLayers();

        //Projection, MarkerImage and MarkerFrames stay null (ClearLayers) — this path has no player marker, so Update's
        //marker animation and UpdateMarkerPosition both null-guard out.
        TownImageLayer = new UIImage
        {
            Texture = texture,
            Width = texture.Width,
            Height = texture.Height,
            //centered so a pack that ships a non-568x406 image degrades gracefully; a correctly-authored full panel
            //(568x406) lands at (0, 0) and fills the frame exactly.
            X = (FRAME_WIDTH - texture.Width) / 2,
            Y = (FRAME_HEIGHT - texture.Height) / 2
        };
        AddChild(TownImageLayer);

        MarkerFrame = 0;
        MarkerTimer = 0;
        MouseDownReceived = false;
        InputDispatcher.Instance?.PushControl(this);
        Visible = true;
    }

    /// <summary>
    ///     Hides the town map and disposes all loaded assets.
    /// </summary>
    public void Hide()
    {
        InputDispatcher.Instance?.RemoveControl(this);
        Visible = false;
        ClearLayers();
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        Hide();
        base.Dispose();
    }

    public override void OnKeyDown(KeyDownEvent e)
    {
        if (e.Key is Keys.Escape or Keys.T)
        {
            Hide();
            e.Handled = true;
        }
    }

    public override void OnMouseDown(MouseDownEvent e)
    {
        MouseDownReceived = true;
        e.Handled = true;
    }

    public override void OnMouseUp(MouseUpEvent e)
    {
        base.OnMouseUp(e);

        if (MouseDownReceived)
            Hide();
    }

    public override void Update(GameTime gameTime)
    {
        if (!Visible)
            return;

        //update marker position to follow player
        var player = WorldState.GetPlayerEntity();

        if (player is not null)
            UpdateMarkerPosition(player.TileX, player.TileY);

        //animate player marker
        MarkerTimer += (float)gameTime.ElapsedGameTime.TotalSeconds;

        if (MarkerTimer >= TownMapMarker.FRAME_SECONDS)
        {
            MarkerTimer -= TownMapMarker.FRAME_SECONDS;

            if (MarkerImage is not null && MarkerFrames is { Length: > 0 })
            {
                MarkerFrame = (MarkerFrame + 1) % MarkerFrames.Length;
                MarkerImage.Texture = MarkerFrames[MarkerFrame];
            }
        }

        base.Update(gameTime);
    }

    #region Asset Loading
    private static UIImage LoadSpfAsImage(string fileName)
    {
        var texture = UiRenderer.Instance!.GetNationalSpfTexture(fileName);

        return new UIImage
        {
            Texture = texture,
            Width = texture.Width,
            Height = texture.Height
        };
    }
    #endregion

    #region Marker Projection
    //the projection gives the top corner of the player's tile in the frame, where the marker's point goes
    private void UpdateMarkerPosition(int playerTileX, int playerTileY)
    {
        if (MarkerImage is null || Projection is not { } projection)
            return;

        var (x, y) = projection.Project(playerTileX, playerTileY);
        MarkerImage.X = (int)x - TownMapMarker.POINT_X;
        MarkerImage.Y = (int)y - TownMapMarker.POINT_Y;
    }
    #endregion

    #region Cleanup
    private void ClearLayers()
    {
        //all textures are cachedtexture2d from uirenderer — dispose is a no-op, just detach
        BackgroundImage = null;
        IconBarImage = null;
        TownImageLayer = null;
        NameLabelImage = null;
        MarkerImage = null;
        MarkerFrames = null;
        Projection = null;

        //null out textures before clearing so uiimage.dispose doesn't try to release cached textures
        foreach (var child in Children)
            if (child is UIImage image)
                image.Texture = null;

        Children.Clear();
    }
    #endregion

}