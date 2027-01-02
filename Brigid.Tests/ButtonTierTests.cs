#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Main.Windows;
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

    public void Dispose()
    {
        FontEngine.Instance.SetActiveFont(0);
        FontEngine.Instance.SetButtonFont(null);
    }

    [Fact]
    public void SmallSize_IsTheLargestSizeWithInkOfTenPixels()
    {
        ForEachFace(
            (engine, style, face) =>
            {
                Assert.True(engine.InkHeight(engine.SizeOf(TextSize.Small, style), style) <= FontEngine.SMALL_INK_HEIGHT, face);
                Assert.True(engine.InkHeight(engine.SizeOf(TextSize.Small, style) + 1, style) > FontEngine.SMALL_INK_HEIGHT, face);
                Assert.True(engine.SizeOf(TextSize.Small, style) < engine.SizeOf(TextSize.Normal, style), face);
            });
    }

    //a theme rim is at most 1.5 px, and the flat border is 1 px. The symbols are taller than a letter and come from a
    //fallback face, so in a Small box they clear only the flat border.
    [Theory]
    [InlineData(PROBE, FontEngine.DESCENDER_CLEARANCE)]
    [InlineData("✓", FontEngine.DESCENDER_CLEARANCE)]
    [InlineData("↺", 1f)]
    public void TheInkOfEachFace_StaysInsideTheBorder(string text, float border)
        => ForEachFace(
            (engine, style, face) =>
            {
                //a button draws a symbol in the active face
                if ((style == FontStyle.Button) && (text != PROBE))
                    return;

                foreach (var (height, textSize) in Tiers.Select(tier => (tier.Height, tier.TextSize)))
                    foreach (var scale in Scales)
                    {
                        var size = engine.SizeOf(textSize, style);
                        var cell = (height - TextRenderer.CHAR_HEIGHT) / 2;
                        var shift = engine.CapitalShift(size, cell, height, scale, style);
                        var (top, bottom) = engine.InkAsDrawn(text, size, scale, style);
                        var place = $"{face}, {height} px, scale {scale}: ink {cell + shift + top} to {cell + shift + bottom}";

                        Assert.True(cell + shift + top >= border - 0.001f, place);
                        Assert.True(height - cell - shift - bottom >= border - 0.001f, place);
                    }
            });

    //the tiny size is for the second line of the player plate
    [Fact]
    public void TheTinySizeIsSmallerThanTheSmallSize()
        => ForEachFace(
            (engine, style, face) =>
            {
                var tiny = engine.SizeOf(TextSize.Tiny, style);

                //no text is smaller than the least size, so a face with tall ink can stop there
                Assert.True((tiny < engine.SizeOf(TextSize.Small, style)) || (tiny == FontEngine.MIN_UI_SIZE), face);
                Assert.True((engine.InkHeight(tiny, style) <= FontEngine.TINY_INK_HEIGHT) || (tiny == FontEngine.MIN_UI_SIZE), face);
            });

    //the weight and the gold of the Inventory window are digits in a box of 16 px: they are in its middle
    [Fact]
    public void DigitsAreInTheMiddleOfALowBox()
        => ForEachFace(
            (engine, style, face) =>
            {
                //a value draws in the text face, never in the button face
                if (style != FontStyle.Regular)
                    return;

                foreach (var scale in Scales)
                {
                    var size = engine.SizeOf(TextSize.Normal, style);
                    var shift = engine.CapitalShift(size, 2, 16, scale, style, hasDescenders: false);
                    var (top, bottom) = engine.InkAsDrawn("0123456789", size, scale, style);

                    Assert.True(MathF.Abs(2 + shift + ((top + bottom) / 2) - 8f) <= 1.001f, $"{face}, scale {scale}: digits {2 + shift + top} to {2 + shift + bottom}");
                }
            });

    //the offset is centred at the size that the pass draws, not at the virtual size
    [Fact]
    public void TheInkIsInTheMiddleOfTheCell_AtEachScale()
        => ForEachFace(
            (engine, style, face) =>
            {
                foreach (var scale in Scales)
                {
                    var (top, bottom) = engine.InkAsDrawn(PROBE, engine.SizeOf(TextSize.Small, style), scale, style);

                    Assert.True(
                        MathF.Abs(top - (TextRenderer.CHAR_HEIGHT - bottom)) <= (1f / scale) + 0.001f,
                        $"{face}, scale {scale}: ink {top} to {bottom}");
                }
            });

    //BRIG-233: the capitals are in the middle of a Normal box to 1 px, and a box with less room moves them less
    [Fact]
    public void TheCapitalsAreInTheMiddle_AndTheDescendersKeepTheirClearance()
        => ForEachFace(
            (engine, style, face) =>
            {
                foreach (var tier in Tiers)
                    foreach (var scale in Scales)
                    {
                        var size = engine.SizeOf(tier.TextSize, style);
                        var cell = (tier.Height - TextRenderer.CHAR_HEIGHT) / 2;
                        var shift = engine.CapitalShift(size, cell, tier.Height, scale, style);
                        var (top, bottom) = engine.InkAsDrawn("HX", size, scale, style);
                        var below = engine.InkAsDrawn(PROBE, size, scale, style).Bottom;
                        var place = $"{face}, {tier}, scale {scale}: shift {shift}, capitals {top} to {bottom}";

                        Assert.True(shift >= 0, place);
                        Assert.True(tier.Height - cell - shift - below >= FontEngine.DESCENDER_CLEARANCE - 0.001f, place);

                        if (tier != ButtonTier.Small)
                            Assert.True(MathF.Abs(cell + shift + ((top + bottom) / 2) - (tier.Height / 2f)) <= 1.001f, place);
                    }
            });

    //the caret of the Mail window is higher than the capitals in Comic Shanns, so its button drops it
    [Fact]
    public void ACaretStaysInsideTheBorderOfASmallBox()
    {
        var button = new TextButton("^", ButtonTiers.SMALL, ButtonTier.Small) { TextDrop = MailWindowControl.CARET_DROP };
        Assert.Equal(MailWindowControl.CARET_DROP, LabelsIn(button).Single().Y);

        ForEachFace(
            (engine, style, face) =>
            {
                foreach (var scale in Scales)
                {
                    var cell = (ButtonTiers.SMALL - TextRenderer.CHAR_HEIGHT) / 2;
                    var top = cell
                              + MailWindowControl.CARET_DROP
                              + engine.InkAsDrawn("^", engine.SizeOf(TextSize.Small, style), scale, style).Top
                              + engine.CapitalShift(engine.SizeOf(TextSize.Small, style), cell, ButtonTiers.SMALL, scale, style);

                    Assert.True(top >= 1f - 0.001f, $"{face}, scale {scale}: {top}");
                }
            });
    }

    //a box with no room, as a line of the player plate, does not move its text
    [Fact]
    public void ABoxOfOneLine_DoesNotMoveItsText()
        => ForEachFace((engine, style, _) => Assert.All(Scales, scale => Assert.Equal(0f, engine.CapitalShift(engine.SizeOf(TextSize.Normal, style), 0, TextRenderer.CHAR_HEIGHT, scale, style))));

    [Fact]
    public void EachPrimitive_TakesItsHeightAndTextSizeFromTheTier()
    {
        Assert.Equal([ButtonTiers.SMALL, ButtonTiers.NORMAL, ButtonTiers.LARGE], Tiers.Select(tier => tier.Height));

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
                Assert.All(labels, label => Assert.True(label.CentersCapitals));

                //the value of a stepper is on no button, and its arrows are symbols
                Assert.All(labels.Where(label => primitive is not Stepper), label => Assert.Equal(FontStyle.Button, label.FontStyle));
            }
        }
    }

    //a label that shows keeps the rule, not the number, so a change of face changes its size and its width
    [Fact]
    public void AChangeOfFace_ChangesTheTextOfASmallButton()
    {
        var engine = FontEngine.Instance;
        var label = LabelsIn(new TextButton("Confirm", 80, ButtonTier.Small)).Single();

        foreach (var name in FontEngine.ButtonFontNames)
        {
            engine.SetButtonFont(name);
            Assert.Equal(engine.MeasureWidth("Confirm", engine.SizeOf(TextSize.Small, FontStyle.Button), FontStyle.Button), label.MeasureText("Confirm"));
        }

        //an explicit size goes before the rule
        label.FontSize = engine.SizeOf(TextSize.Normal, FontStyle.Button);
        Assert.Equal(engine.MeasureWidth("Confirm", label.FontSize.Value, FontStyle.Button), label.MeasureText("Confirm"));
    }

    private static IEnumerable<UILabel> LabelsIn(UIElement element) => element switch
    {
        UILabel label => [label],
        UIPanel panel => panel.Children.SelectMany(LabelsIn),
        _             => []
    };

    //each face of the text, and each font of the buttons
    private static void ForEachFace(Action<FontEngine, FontStyle, string> check)
    {
        var engine = FontEngine.Instance;

        for (var i = 0; i < engine.FontCount; i++)
        {
            engine.SetActiveFont(i);
            check(engine, FontStyle.Regular, engine.ActiveFontName);
        }

        foreach (var name in FontEngine.ButtonFontNames)
        {
            engine.SetButtonFont(name);
            check(engine, FontStyle.Button, engine.ButtonFontName);
        }
    }
}
