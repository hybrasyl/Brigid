#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Rendering;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     The button tiers of BRIG-233: the ink of each face keeps clear of the border of its box at each window scale, each
///     primitive takes its height and text size from its tier, and a change of face changes the size of a label that shows.
/// </summary>
[Collection("FontEngine")]
public sealed class ButtonTierTests : IDisposable
{
    private const string PROBE = "AXhkbdfgjpqy";

    private static readonly float[] Scales = [1f, 1.5f, 2f, 2.25f, 3f];
    private static readonly ButtonTier[] Tiers = [ButtonTier.Small, ButtonTier.Normal, ButtonTier.Large];

    public ButtonTierTests() => FontEngine.Initialize(0);

    public void Dispose() => FontEngine.Instance.SetActiveFont(0);

    [Fact]
    public void SmallSize_IsTheLargestSizeWithInkOfTenPixels()
    {
        ForEachFace(
            engine =>
            {
                Assert.True(engine.InkHeight(engine.SmallSize) <= FontEngine.SMALL_INK_HEIGHT, engine.ActiveFontName);
                Assert.True(engine.InkHeight(engine.SmallSize + 1) > FontEngine.SMALL_INK_HEIGHT, engine.ActiveFontName);
                Assert.True(engine.SmallSize < engine.UiSize, engine.ActiveFontName);
            });
    }

    //a theme rim is at most 1.5 px, and the flat border is 1 px. The symbols are taller than a letter and come from a
    //fallback face, so in a Small box they clear only the flat border.
    [Theory]
    [InlineData(PROBE, 1.5f)]
    [InlineData("✓", 1.5f)]
    [InlineData("↺", 1f)]
    public void TheInkOfEachFace_StaysInsideTheBorder(string text, float border)
        => ForEachFace(
            engine =>
            {
                foreach (var tier in Tiers)
                    foreach (var scale in Scales)
                    {
                        var (top, bottom) = engine.InkAsDrawn(text, engine.SizeOf(tier.TextSize), scale);
                        var cell = (tier.Height - TextRenderer.CHAR_HEIGHT) / 2;
                        var place = $"{engine.ActiveFontName}, {tier}, scale {scale}: ink {cell + top} to {cell + bottom}";

                        Assert.True(cell + top >= border - 0.001f, place);
                        Assert.True(tier.Height - cell - bottom >= border - 0.001f, place);
                    }
            });

    //the offset is centred at the size that the pass draws, not at the virtual size
    [Fact]
    public void TheInkIsInTheMiddleOfTheCell_AtEachScale()
        => ForEachFace(
            engine =>
            {
                foreach (var scale in Scales)
                {
                    var (top, bottom) = engine.InkAsDrawn(PROBE, engine.SmallSize, scale);

                    Assert.True(
                        MathF.Abs(top - (TextRenderer.CHAR_HEIGHT - bottom)) <= (1f / scale) + 0.001f,
                        $"{engine.ActiveFontName}, scale {scale}: ink {top} to {bottom}");
                }
            });

    [Fact]
    public void EachPrimitive_TakesItsHeightAndTextSizeFromTheTier()
    {
        foreach (var tier in Tiers)
        {
            UIElement[] primitives =
            [
                new TextButton("OK", 40, tier),
                new SelectableTab("Tab", 40, tier),
                new TabStrip(["One", "Two"], 40, tier),
                new Stepper(100, tier),
                new BorderedLabel(tier) { Width = 40, Text = "Row" }
            ];

            foreach (var primitive in primitives)
            {
                Assert.Equal(tier.Height, primitive.Height);
                var labels = LabelsIn(primitive).ToList();
                Assert.NotEmpty(labels);
                Assert.All(labels, label => Assert.Equal(tier.TextSize, label.TextSize));
            }
        }
    }

    //a label that shows keeps the rule, not the number, so a change of face changes its size and its width
    [Fact]
    public void AChangeOfFace_ChangesTheTextOfASmallButton()
    {
        var engine = FontEngine.Instance;
        var label = LabelsIn(new TextButton("Confirm", 80, ButtonTier.Small)).Single();

        ForEachFace(_ => Assert.Equal(engine.MeasureWidth("Confirm", engine.SmallSize), label.MeasureText("Confirm")));

        //an explicit size goes before the rule
        label.FontSize = engine.UiSize;
        Assert.Equal(engine.MeasureWidth("Confirm"), label.MeasureText("Confirm"));
    }

    private static IEnumerable<UILabel> LabelsIn(UIElement element) => element switch
    {
        UILabel label => [label],
        UIPanel panel => panel.Children.SelectMany(LabelsIn),
        _             => []
    };

    private static void ForEachFace(Action<FontEngine> check)
    {
        var engine = FontEngine.Instance;

        for (var i = 0; i < engine.FontCount; i++)
        {
            engine.SetActiveFont(i);
            check(engine);
        }
    }
}
