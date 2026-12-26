#region
using Brigid.Controls.Components;
using Brigid.Controls.World;
using Brigid.Controls.World.Popups;
using Brigid.Data;
using Brigid.Data.AssetPacks;
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using SkiaSharp;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>BRIG-156 E4: the town map of the retail layouts. The map and the marker are in <see cref="MapWindowTests" />.</summary>
[Collection("FontEngine")]
public sealed class TownMapControlTests : IDisposable
{
    private static readonly (int Id, int Width, int Height) Mileth = (500, 60, 60);
    private static readonly TownMapProjection Projection = TownMapProjection.Declared(284, 100, 20, 10);

    private readonly TownMapControl Map;
    private SKImage? Source;

    public TownMapControlTests()
    {
        FontEngine.Initialize(0);
        Map = new TownMapControl(static () => (3, 1));
    }

    public void Dispose() => Map.Dispose();

    private TownMapPane Pane => Map.FindChild<TownMapPane>("town_map")!;

    private void Open(int width = 568, int height = 406)
        => Map.Show(
            Mileth,
            () =>
            {
                using var bitmap = new SKBitmap(width, height);
                Source = SKImage.FromBitmap(bitmap);

                return (new TownMapImage(Source, Projection, true), PackRead.Found);
            });

    [Fact]
    public void ItHasTheSizeAndThePlaceOfTheRetailFrame()
    {
        Assert.Equal(new Rectangle(36, 37, 568, 406), Map.Bounds);
        UiAssert.NamedTree(Map);
    }

    //a pack image shows at its own size, with the marker on the player's tile
    [Fact]
    public void AnImageOfTheFrameSizeFillsIt_WithTheMarker()
    {
        Open();

        Assert.True(Map.Visible);
        Assert.Equal(new Rectangle(0, 0, 568, 406), Pane.ImageBounds);
        var (x, y) = Projection.Project(3, 1);
        Assert.Equal(new Point((int)x, (int)y), Pane.MarkerPoint);
    }

    //the taller image of a panel with points of interest shows whole
    [Fact]
    public void ATallerImageFitsTheFrame()
    {
        Open(568, 515);

        Assert.Equal(406, Pane.ImageBounds.Height);
        Assert.InRange(Pane.ImageBounds.Width, 1, 567);
    }

    [Fact]
    public void AMapWithNoTownMapOpensNothing()
    {
        Map.Show(Mileth, static () => (null, PackRead.Missing));

        Assert.False(Map.Visible);
    }

    //after a failed read of the pack, the next press of the key reads it again at once
    [Fact]
    public void AMapThatDidNotOpenLoadsAgainAtTheNextOpen()
    {
        Map.Show(Mileth, static () => (null, PackRead.Unreadable));

        Open();

        Assert.True(Map.Visible);
    }

    [Fact]
    public void AClickClosesIt_AndTheImageStaysUntilThePlayerLeavesTheMap()
    {
        Open();
        var press = new MouseDownEvent { Button = MouseButton.Left };
        Map.OnMouseDown(press);
        Assert.True(press.Handled);
        Assert.True(Map.Visible);

        Map.OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.False(Map.Visible);
        Assert.NotNull(Pane.Image);

        //the same map opens with no load
        Map.Show(Mileth, static () => throw new InvalidOperationException("a load"));
        Assert.True(Map.Visible);

        Map.Leave();

        Assert.False(Map.Visible);
        Assert.Null(Pane.Image);
        Assert.Equal(IntPtr.Zero, Source!.Handle);
    }

    //the Town Map key is the world screen's, so a T bound to another command does not close the map
    [Theory]
    [InlineData(Keys.Escape, false)]
    [InlineData(Keys.T, true)]
    public void OnlyEscapeClosesItByKey(Keys key, bool stays)
    {
        Open();
        var press = new KeyDownEvent { Key = key };

        Map.OnKeyDown(press);

        Assert.Equal(stays, Map.Visible);
        Assert.Equal(!stays, press.Handled);
    }
}
