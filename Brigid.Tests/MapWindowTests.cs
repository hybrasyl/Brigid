using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Definitions;
using Brigid.Controls.World.Hud;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Data;
using Brigid.Data.AssetPacks;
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
    private long Now;

    public MapWindowTests() => FontEngine.Initialize(0);

    public void Dispose()
    {
        foreach (var owned in Owned)
            owned.Dispose();
    }

    private static readonly (int Id, int Width, int Height) Mileth = (500, 60, 60);
    private static readonly (int Id, int Width, int Height) Abel = (502, 60, 60);

    //the tests compare images with ReferenceEquals, not Assert.Same: the message of a failed Same reads a disposed image,
    //which ends the test host
    private static TownMapImage Image(int width, int height, TownMapProjection? projection) => Image(width, height, projection, out _);

    private static TownMapImage Image(int width, int height, TownMapProjection? projection, out SKImage source, bool fromPack = true)
    {
        using var bitmap = new SKBitmap(width, height);
        source = SKImage.FromBitmap(bitmap);

        return new TownMapImage(source, projection, fromPack);
    }

    private MapWindowControl NewWindow()
    {
        var window = new MapWindowControl(() => Player, () => Now);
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

        window.ShowMap(Mileth, () => (null, PackRead.Missing), "Mileth");

        Assert.True(window.Pane.NoMapShown);
        Assert.Equal("Mileth", window.LegendTitle);
        Assert.Null(window.Pane.MarkerPoint);
        UiAssert.NamedTree(window);
    }

    //a 568 × 406 image fills the height of the map area inside its inset, and the marker scales with it
    [Fact]
    public void TheImageFitsTheAreaAndTheMarkerFollowsTheTile()
    {
        var window = NewWindow();
        var map = window.FindChild<HudBox>("map")!;
        var projection = TownMapProjection.Declared(284, 100, 20, 10);

        window.ShowMap(Mileth, () => (Image(568, 406, projection), PackRead.Found), "Mileth");

        var (bounds, scale) = TownMapImage.Fit(568, 406, new Rectangle(0, 0, map.Width - 4, map.Height - 4));
        Assert.Equal(new Rectangle(2, 2, map.Width - 4, map.Height - 4), window.Pane.Bounds);
        Assert.False(window.Pane.NoMapShown);
        Assert.Equal(bounds, window.Pane.ImageBounds);
        Assert.Equal(map.Height - 4, window.Pane.ImageBounds.Height);
        Assert.Equal(new Point(bounds.X + (int)MathF.Round(284 * scale), bounds.Y + (int)MathF.Round(100 * scale)), window.Pane.MarkerPoint);

        Player = (3, 1);
        window.Update(new GameTime());

        var (x, y) = projection.Project(3, 1);
        Assert.Equal(new Point(bounds.X + (int)MathF.Round(x * scale), bounds.Y + (int)MathF.Round(y * scale)), window.Pane.MarkerPoint);

        Player = null;
        window.Update(new GameTime());
        Assert.Null(window.Pane.MarkerPoint);
    }

    [Fact]
    public void AnImageWithNoProjectionShowsNoMarker()
    {
        var window = NewWindow();

        window.ShowMap(Mileth, () => (Image(568, 406, null), PackRead.Found), "Mileth");

        Assert.Null(window.Pane.MarkerPoint);
        Assert.False(window.Pane.NoMapShown);
    }

    [Fact]
    public void ReleaseLetsTheImageGo()
    {
        var window = NewWindow();
        SKImage? source = null;
        window.ShowMap(Mileth, () => (Image(568, 406, null, out source), PackRead.Found), "Mileth");

        window.Release();

        Assert.Null(window.Pane.Image);
        Assert.True(window.Pane.NoMapShown);
        Assert.Equal(Rectangle.Empty, window.Pane.ImageBounds);
        Assert.Equal("Mileth", window.LegendTitle);
        Assert.Equal(IntPtr.Zero, source!.Handle);

        var loads = 0;
        window.ShowMap(Mileth, () => { loads++; return (null, PackRead.Missing); }, "Mileth");
        Assert.Equal(1, loads);
    }

    //the same map keeps its image and loads nothing, also the "No map" of a map with no town map
    [Fact]
    public void TheSameMapKeepsItsImage()
    {
        var window = NewWindow();
        var loads = 0;
        window.ShowMap(Mileth, () => { loads++; return (Image(568, 406, null), PackRead.Found); }, "Mileth");
        var image = window.Pane.Image;

        window.ShowMap(Mileth, () => { loads++; return (Image(568, 406, null), PackRead.Found); }, "Mileth Town");

        Assert.True(ReferenceEquals(image, window.Pane.Image));
        Assert.Equal(1, loads);
        Assert.Equal("Mileth Town", window.LegendTitle);

        window.ShowMap(Abel, () => { loads++; return (null, PackRead.Missing); }, "Abel");
        window.ShowMap(Abel, () => { loads++; return (null, PackRead.Missing); }, "Abel");

        Assert.Equal(2, loads);
        Assert.True(window.Pane.NoMapShown);
    }

    [Fact]
    public void AnotherMapDisposesTheImageOfTheLastMap()
    {
        var window = NewWindow();
        SKImage? first = null;
        SKImage? second = null;
        window.ShowMap(Mileth, () => (Image(568, 406, null, out first), PackRead.Found), "Mileth");

        window.ShowMap(Abel, () => (Image(568, 406, null, out second), PackRead.Found), "Abel");

        Assert.Equal(IntPtr.Zero, first!.Handle);
        Assert.NotEqual(IntPtr.Zero, second!.Handle);
        Assert.False(window.Pane.NoMapShown);
    }

    //a close keeps the image, and an open on the same map shows it again with no load
    [Fact]
    public void ACloseKeepsTheImageOfTheMap()
    {
        var hud = new MainHudControl(attributes: new PlayerAttributes(), chat: new Chat());
        Owned.Add(hud);
        var window = NewWindow();
        var loads = 0;
        hud.Windows.BindPanel(HudWindows.Map, window, () => window.ShowMap(Mileth, () => { loads++; return (Image(568, 406, null), PackRead.Found); }, "Mileth"));

        hud.Windows.Open(HudWindows.Map);
        var image = window.Pane.Image;
        hud.Windows.Close(HudWindows.Map);
        hud.Windows.Open(HudWindows.Map);

        Assert.NotNull(image);
        Assert.True(ReferenceEquals(image, window.Pane.Image));
        Assert.Equal(1, loads);
    }

    //the Map button and T open the Map window as a large panel; the window's content is the town map
    [Fact]
    public void TheMapButtonOpensTheLargeMapPanel()
    {
        var hud = new MainHudControl(attributes: new PlayerAttributes(), chat: new Chat());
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

    //BRIG-227: a load that could not read a pack shows the legacy map, and the window loads it again after the retry
    //time while it shows; the pack image then takes its place, and the window loads no more
    [Fact]
    public void ALoadThatCouldNotReadAPack_LoadsAgainAfterTheRetryTime()
    {
        var window = NewWindow();
        var loads = new Queue<(TownMapImage?, PackRead)>();
        var legacyMap = Image(568, 406, null, out var legacy, fromPack: false);
        loads.Enqueue((legacyMap, PackRead.Unreadable));
        window.ShowMap(Mileth, () => loads.Dequeue(), "Mileth");

        Now += MissedKeys<int>.RETRY_MS - 1;
        window.Update(new GameTime());
        Assert.True(ReferenceEquals(legacyMap, window.Pane.Image));

        var packMap = Image(568, 406, null);
        loads.Enqueue((packMap, PackRead.Found));
        Now += 1;
        window.Update(new GameTime());

        Assert.True(ReferenceEquals(packMap, window.Pane.Image));
        Assert.Equal(IntPtr.Zero, legacy.Handle);
        Assert.Empty(loads);

        Now += MissedKeys<int>.MAX_RETRY_MS;
        window.Update(new GameTime());
        window.ShowMap(Mileth, () => throw new InvalidOperationException("no load"), "Mileth");
    }

    //an open of the same map loads it again when its retry time has ended, also while the window was closed
    [Fact]
    public void AnOpenAfterTheRetryTime_LoadsTheMapAgain()
    {
        var window = NewWindow();
        var loads = 0;
        window.ShowMap(Mileth, () => { loads++; return (null, PackRead.Unreadable); }, "Mileth");

        window.ShowMap(Mileth, () => { loads++; return (null, PackRead.Unreadable); }, "Mileth");
        Assert.Equal(1, loads);

        Now += MissedKeys<int>.RETRY_MS;
        window.ShowMap(Mileth, () => { loads++; return (Image(568, 406, null), PackRead.Found); }, "Mileth");

        Assert.Equal(2, loads);
        Assert.False(window.Pane.NoMapShown);
    }

    //a lower pack's image again, while the window shows a pack image already, does not replace it
    [Fact]
    public void ALowerPacksImage_DoesNotReplaceAPackImage()
    {
        var window = NewWindow();
        window.ShowMap(Mileth, () => (Image(568, 406, null, out var _), PackRead.Unreadable), "Mileth");
        var shown = window.Pane.Image;

        Now += MissedKeys<int>.RETRY_MS;
        SKImage? again = null;
        window.ShowMap(Mileth, () => (Image(568, 406, null, out again), PackRead.Unreadable), "Mileth");

        Assert.True(ReferenceEquals(shown, window.Pane.Image));
        Assert.Equal(IntPtr.Zero, again!.Handle);
    }

    //an unreadable pack again with no lower pack gives the legacy map again: the shown legacy map stays
    [Fact]
    public void ALegacyImageAtTheRetry_KeepsTheShownLegacyImage()
    {
        var window = NewWindow();
        window.ShowMap(Mileth, () => (Image(568, 406, null, fromPack: false, source: out _), PackRead.Unreadable), "Mileth");
        var shown = window.Pane.Image;

        Now += MissedKeys<int>.RETRY_MS;
        SKImage? again = null;
        window.ShowMap(Mileth, () => (Image(568, 406, null, out again, fromPack: false), PackRead.Unreadable), "Mileth");

        Assert.True(ReferenceEquals(shown, window.Pane.Image));
        Assert.Equal(IntPtr.Zero, again!.Handle);
    }

    //a lower pack's image replaces the legacy map, also while the higher pack still cannot be read
    [Fact]
    public void ALowerPacksImage_ReplacesTheLegacyImage()
    {
        var window = NewWindow();
        window.ShowMap(Mileth, () => (Image(568, 406, null, out _, fromPack: false), PackRead.Unreadable), "Mileth");

        Now += MissedKeys<int>.RETRY_MS;
        var lower = Image(568, 406, null);
        window.ShowMap(Mileth, () => (lower, PackRead.Unreadable), "Mileth");

        Assert.True(ReferenceEquals(lower, window.Pane.Image));
    }

    //a missing pack image at the retry keeps the legacy map, and the window loads no more
    [Fact]
    public void AMissingImageAtTheRetry_KeepsTheMapAndStops()
    {
        var window = NewWindow();
        window.ShowMap(Mileth, () => (Image(568, 406, null, fromPack: false, source: out _), PackRead.Unreadable), "Mileth");
        var shown = window.Pane.Image;

        Now += MissedKeys<int>.RETRY_MS;
        window.ShowMap(Mileth, () => (null, PackRead.Missing), "Mileth");
        Now += MissedKeys<int>.MAX_RETRY_MS;
        window.ShowMap(Mileth, () => throw new InvalidOperationException("no load"), "Mileth");

        Assert.True(ReferenceEquals(shown, window.Pane.Image));
    }
}
