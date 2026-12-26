#region
using Brigid.Controls.Components;
using Brigid.Data;
using Brigid.Data.AssetPacks;
using Brigid.Extensions;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.World.Popups;

/// <summary>
///     The town map of the retail layouts (BRIG-156 E4): the town map of the current map at the centre of the screen, at the
///     size of the retail frame, with the player's marker (<see cref="TownMapPane" />). The image has its own frame, so the
///     control draws none. A click on it or Escape closes it, and the world screen closes it on the Town Map key and at a
///     change of map. New shows the Map window instead (BRIG-202).
/// </summary>
internal sealed class TownMapControl : UIPanel
{
    private readonly TownMapPane Pane;

    /// <param name="playerTile">The player's tile now, or null when the player is not on the map.</param>
    public TownMapControl(Func<(int X, int Y)?> playerTile)
    {
        Name = "town_map_popup";
        Visible = false;
        UsesControlStack = true;
        ZIndex = 2;

        var (width, height) = (TownMapCoords.FRAME_WIDTH, TownMapCoords.FRAME_HEIGHT);
        SetBounds(new Rectangle(0, 0, width, height));
        this.CenterHorizontallyOnScreen();
        this.CenterVerticallyOnScreen();

        Pane = new TownMapPane(playerTile);
        Pane.SetBounds(new Rectangle(0, 0, width, height));
        AddChild(Pane);
    }

    /// <summary>
    ///     Opens the town map of <paramref name="map" /> (<see cref="TownMapPane.ShowMap" />). A map with no town map opens
    ///     nothing, as on retail.
    /// </summary>
    public void Show((int Id, int Width, int Height) map, Func<(TownMapImage? Image, PackRead Read)> load)
    {
        Pane.ShowMap(map, load);

        //the pane forgets a map with no image, so the next press of the key reads it again at once
        if (Pane.Image is null)
        {
            Leave();

            return;
        }

        InputDispatcher.Instance?.PushControl(this);
        Visible = true;
    }

    /// <summary>Closes the town map. It keeps the image of its map, so the next open of that map loads nothing.</summary>
    public void Hide()
    {
        InputDispatcher.Instance?.RemoveControl(this);
        Visible = false;
    }

    /// <summary>Closes the town map and lets its image go: the player leaves the map or the retail layouts.</summary>
    public void Leave()
    {
        Hide();
        Pane.Release();
    }

    public override void OnKeyDown(KeyDownEvent e)
    {
        if (e.Key != Keys.Escape)
            return;

        Hide();
        e.Handled = true;
    }

    //a press on the map does not walk the player
    public override void OnMouseDown(MouseDownEvent e) => e.Handled = true;

    public override void OnClick(ClickEvent e)
    {
        Hide();
        e.Handled = true;
    }
}
