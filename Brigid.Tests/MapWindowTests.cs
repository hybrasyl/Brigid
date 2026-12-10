using System.Reflection;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Definitions;
using Brigid.Controls.World.Hud;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Data;
using Brigid.Rendering;
using Brigid.ViewModel;
using Microsoft.Xna.Framework;
using SkiaSharp;
using Xunit;

namespace Brigid.Tests;

// BRIG-202: the Map window of the new HUD. The town map fits the map area, the marker follows the player's tile through
// the projection, a map with no town map shows "No map", and the legend header names the map.
[Collection("FontEngine")]
public sealed class MapWindowTests : IDisposable
{
    private readonly List<UIElement> Owned = [];
    private (int X, int Y)? Player = (0, 0);

    public MapWindowTests() => FontEngine.Initialize(0);

    public void Dispose()
    {
        foreach (var owned in Owned)
            owned.Dispose();
    }

    private static readonly (int Id, int Width, int Height) Mileth = (500, 60, 60);
    private static readonly (int Id, int Width, int Height) Abel = (502, 60, 60);

    private static TownMapImage Image(int width, int height, TownMapProjection? projection) => Image(width, height, projection, out _);

    private static TownMapImage Image(int width, int height, TownMapProjection? projection, out SKImage source)
    {
        using var bitmap = new SKBitmap(width, height);
        source = SKImage.FromBitmap(bitmap);

        return new TownMapImage(source, projection, fromPack: true);
    }

    private MapWindowControl NewWindow()
    {
        var window = new MapWindowControl(() => Player);
        window.SetBounds(new HudPanel(HudWindows.Map).ContentBounds);
        Owned.Add(window);

        return window;
    }

    [Fact]
    public void TheMapAreaAndTheLegendFillTheContent()
    {
        var areas = MainHudLayout.MapIn(612, 311);

        Assert.Equal(new Rectangle(0, 0, 450, 311), areas[0]);
        Assert.Equal(new Rectangle(454, 0, MainHudLayout.MAP_LEGEND_WIDTH, 311), areas[1]);
    }

    [Fact]
    public void AMapWithNoTownMapSaysSo()
    {
        var window = NewWindow();

        window.ShowMap(Mileth, () => null, "Mileth");

        Assert.True(window.NoMapShown);
        Assert.Equal("Mileth", window.LegendTitle);
        Assert.Null(window.MarkerPoint);
        UiAssert.NamedTree(window);
    }

    //a 568 × 406 image fills the height of the map area inside its inset, and the marker scales with it
    [Fact]
    public void TheImageFitsTheAreaAndTheMarkerFollowsTheTile()
    {
        var window = NewWindow();
        var map = window.FindChild<HudBox>("map")!;
        var projection = TownMapProjection.Declared(284, 100, 20, 10);

        window.ShowMap(Mileth, () => Image(568, 406, projection), "Mileth");

        var (bounds, scale) = TownMapImage.Fit(568, 406, new Rectangle(2, 2, map.Width - 4, map.Height - 4));
        Assert.False(window.NoMapShown);
        Assert.Equal(bounds, window.ImageBounds);
        Assert.Equal(map.Height - 4, window.ImageBounds.Height);
        Assert.Equal(new Point(bounds.X + (int)MathF.Round(284 * scale), bounds.Y + (int)MathF.Round(100 * scale)), window.MarkerPoint);

        Player = (3, 1);
        window.Update(new GameTime());

        var (x, y) = projection.Project(3, 1);
        Assert.Equal(new Point(bounds.X + (int)MathF.Round(x * scale), bounds.Y + (int)MathF.Round(y * scale)), window.MarkerPoint);

        Player = null;
        window.Update(new GameTime());
        Assert.Null(window.MarkerPoint);
    }

    [Fact]
    public void AnImageWithNoProjectionShowsNoMarker()
    {
        var window = NewWindow();

        window.ShowMap(Mileth, () => Image(568, 406, null), "Mileth");

        Assert.Null(window.MarkerPoint);
        Assert.False(window.NoMapShown);
    }

    [Fact]
    public void ReleaseLetsTheImageGo()
    {
        var window = NewWindow();
        SKImage? source = null;
        window.ShowMap(Mileth, () => Image(568, 406, null, out source), "Mileth");

        window.Release();

        Assert.Null(window.Image);
        Assert.True(window.NoMapShown);
        Assert.Equal(Rectangle.Empty, window.ImageBounds);
        Assert.Equal("Mileth", window.LegendTitle);
        Assert.Equal(IntPtr.Zero, source!.Handle);

        var loads = 0;
        window.ShowMap(Mileth, () => { loads++; return null; }, "Mileth");
        Assert.Equal(1, loads);
    }

    //the same map keeps its image and loads nothing, also the "No map" of a map with no town map
    [Fact]
    public void TheSameMapKeepsItsImage()
    {
        var window = NewWindow();
        var loads = 0;
        window.ShowMap(Mileth, () => { loads++; return Image(568, 406, null); }, "Mileth");
        var image = window.Image;

        window.ShowMap(Mileth, () => { loads++; return Image(568, 406, null); }, "Mileth Town");

        Assert.Same(image, window.Image);
        Assert.Equal(1, loads);
        Assert.Equal("Mileth Town", window.LegendTitle);

        window.ShowMap(Abel, () => { loads++; return null; }, "Abel");
        window.ShowMap(Abel, () => { loads++; return null; }, "Abel");

        Assert.Equal(2, loads);
        Assert.True(window.NoMapShown);
    }

    [Fact]
    public void AnotherMapDisposesTheImageOfTheLastMap()
    {
        var window = NewWindow();
        SKImage? first = null;
        SKImage? second = null;
        window.ShowMap(Mileth, () => Image(568, 406, null, out first), "Mileth");

        window.ShowMap(Abel, () => Image(568, 406, null, out second), "Abel");

        Assert.Equal(IntPtr.Zero, first!.Handle);
        Assert.NotEqual(IntPtr.Zero, second!.Handle);
        Assert.False(window.NoMapShown);
    }

    //a close keeps the image, and an open on the same map shows it again with no load
    [Fact]
    public void ACloseKeepsTheImageOfTheMap()
    {
        var hud = new MainHudControl(DispatchProxy.Create<IWorldHud, MainHudControlTests.RecordingHud>(), attributes: new PlayerAttributes(), chat: new Chat());
        Owned.Add(hud);
        var window = NewWindow();
        var loads = 0;
        hud.Windows.BindPanel(HudWindows.Map, window, () => window.ShowMap(Mileth, () => { loads++; return Image(568, 406, null); }, "Mileth"));

        hud.Windows.Open(HudWindows.Map);
        var image = window.Image;
        hud.Windows.Close(HudWindows.Map);
        hud.Windows.Open(HudWindows.Map);

        Assert.NotNull(image);
        Assert.Same(image, window.Image);
        Assert.Equal(1, loads);
    }

    //the Map button and T open the Map window as a large panel; the window's content is the town map
    [Fact]
    public void TheMapButtonOpensTheLargeMapPanel()
    {
        var hud = new MainHudControl(DispatchProxy.Create<IWorldHud, MainHudControlTests.RecordingHud>(), attributes: new PlayerAttributes(), chat: new Chat());
        Owned.Add(hud);
        var window = NewWindow();
        var opened = 0;
        hud.Windows.BindPanel(HudWindows.Map, window, () => opened++);
        var button = hud.FindChild<UIPanel>("window_buttons")!.FindChild<IconButton>("map")!;

        button.OnClick(new ClickEvent { Button = MouseButton.Left });

        var panel = hud.Windows.PanelFor(HudWindows.Map);
        Assert.True(panel.Visible);
        Assert.Equal(MainHudLayout.LargePanel, panel.Bounds);
        Assert.Equal(1, opened);
        Assert.True(button.IsSelected);
    }
}
