#region
using Brigid.Controls.Components;
using Brigid.Data.AssetPacks;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>
///     The Map window of the new HUD (BRIG-202, D53, D64): the town map of the current map in the map area
///     (<see cref="TownMapPane" />). The legend at the right shows the map's name in its header; its pins are BRIG-213.
///     The world screen gives the map (<see cref="ShowMap" />) when the window opens and at each map change. The window
///     keeps the image of its map over a close, so an open on the same map loads nothing; a change of map while it is
///     closed lets the image go (<see cref="Release" />).
/// </summary>
internal sealed class MapWindowControl : HudWindowContent
{
    private readonly HudBox MapBox;
    private readonly HudBox Legend;
    private readonly UILabel LegendHeader;

    /// <param name="playerTile">The player's tile now, or null when the player is not on the map.</param>
    /// <param name="clock">The time of the retries, in ms; the tests give their own.</param>
    public MapWindowControl(Func<(int X, int Y)?> playerTile, Func<long>? clock = null)
    {
        Name = "map_window";

        MapBox = new HudBox("map", Rectangle.Empty);
        AddChild(MapBox);

        Pane = new TownMapPane(playerTile, clock);
        MapBox.AddChild(Pane);

        Legend = new HudBox("legend", Rectangle.Empty);
        AddChild(Legend);

        LegendHeader = HudText.Label("header", ThemeRoles.TextTitle, HorizontalAlignment.Center);
        Legend.AddChild(LegendHeader);
    }

    /// <summary>The town map in the map area.</summary>
    internal TownMapPane Pane { get; }

    internal string LegendTitle => LegendHeader.Text;

    /// <summary>
    ///     Shows the town map of <paramref name="map" /> (<see cref="TownMapPane.ShowMap" />), and <paramref name="name" /> in
    ///     the legend header.
    /// </summary>
    public void ShowMap((int Id, int Width, int Height) map, Func<(TownMapImage? Image, PackRead Read)> load, string name)
    {
        LegendHeader.Text = name;
        Pane.ShowMap(map, load);
    }

    /// <summary>Shows <paramref name="name" /> in the legend header: a refresh of the same map can rename it.</summary>
    public void SetMapName(string name) => LegendHeader.Text = name;

    /// <summary>Lets the image go: the player left its map while the window was closed.</summary>
    public void Release() => Pane.Release();

    protected override void LayOut(int width, int height)
    {
        var areas = MainHudLayout.MapIn(width, height);
        MapBox.SetBounds(areas[0]);
        var inset = MainHudLayout.MAP_IMAGE_INSET;
        Pane.SetBounds(new Rectangle(inset, inset, areas[0].Width - 2 * inset, areas[0].Height - 2 * inset));
        Legend.SetBounds(areas[1]);
        LegendHeader.SetBounds(new Rectangle(0, 0, areas[1].Width, MainHudLayout.PLACEHOLDER_HEADER));
    }
}
