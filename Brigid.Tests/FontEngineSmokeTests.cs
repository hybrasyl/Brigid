using Brigid.Rendering;
using Xunit;

namespace Brigid.Tests;

/// <summary>
///     Headless smoke checks for the FontStashSharp-backed <see cref="FontEngine" />: the bundled TTF parses and loads,
///     and metric queries (used by all UI layout) work without a GraphicsDevice — measurement happens off the render path.
/// </summary>
[Collection("FontEngine")]
public class FontEngineSmokeTests
{
    [Fact]
    public void Initialize_LoadsPrimaryFont()
    {
        FontEngine.Initialize(0);

        Assert.NotNull(FontEngine.Instance);
    }

    [Fact]
    public void MeasureWidth_ReturnsPositiveForText_AndZeroForEmpty()
    {
        FontEngine.Initialize(0);

        Assert.Equal(0, FontEngine.Instance.MeasureWidth(string.Empty));

        var width = FontEngine.Instance.MeasureWidth("Hybrasyl");
        Assert.True(width > 0, $"expected positive width, got {width}");

        //wider string must measure wider — sanity that per-string layout is real, not a constant
        Assert.True(FontEngine.Instance.MeasureWidth("Hybrasyl Brigid") > width);
    }

    [Fact]
    public void LineHeight_IsSane()
    {
        FontEngine.Initialize(0);

        var lineHeight = FontEngine.Instance.LineHeight;
        Assert.InRange(lineHeight, 1, 64);
    }

    //Pixelzone keeps one pixel of gap in each advance, and Xanh Mono about 0.7 px at its UiSize; the default tracking
    //made their letters touch
    [Theory]
    [InlineData("Pixelzone")]
    [InlineData("Xanh Mono")]
    public void AFaceThatKeepsItsGap_HasNoTracking(string name)
    {
        FontEngine.Initialize(0);
        var engine = FontEngine.Instance;
        using var face = new ActiveFaceScope();

        engine.SetActiveFont(engine.IndexOfFont(name));

        Assert.Equal(0f, engine.TrackingOf());
    }

    //Pixelzone keeps the one pixel of gap in its 4 px advance at 15 px; the other faces keep the default tracking
    [Fact]
    public void Pixelzone_KeepsTheGapInItsAdvance()
    {
        FontEngine.Initialize(0);
        var engine = FontEngine.Instance;
        using var face = new ActiveFaceScope();

        var pixelzone = engine.IndexOfFont("Pixelzone");
        engine.SetActiveFont(pixelzone);

        Assert.Equal(15, engine.UiSize);
        Assert.Equal(4, engine.MeasureWidth("TTT") - engine.MeasureWidth("TT"));

        engine.SetActiveFont(pixelzone == 0 ? 1 : 0);

        Assert.Equal(FontEngine.DEFAULT_TRACKING, engine.TrackingOf());
    }
}
