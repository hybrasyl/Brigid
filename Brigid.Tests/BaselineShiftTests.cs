using Brigid.Rendering;
using Xunit;

namespace Brigid.Tests;

/// <summary>
///     FontStashSharp gives a line the ascent of the font of its first glyph. A symbol or an emoji that a face lacks comes
///     from a fallback with another ascent, so a line that started with one sat off the baseline of the face. A space
///     comes from the face's own font, so after a space the same glyph is on the face's baseline: both must put its ink
///     at the same height.
/// </summary>
[Collection("FontEngine")]
public class BaselineShiftTests
{
    [Theory]
    [InlineData("✓")]
    [InlineData("↺")]
    [InlineData("😀 hello")]
    public void ALineThatStartsWithAFallbackGlyph_SitsOnTheFaceBaseline(string text)
    {
        FontEngine.Initialize(0);
        var engine = FontEngine.Instance;
        using var face = new ActiveFaceScope();
        var failures = new List<string>();

        for (var i = 0; i < engine.FontCount; i++)
        {
            engine.SetActiveFont(i);

            foreach (var size in new[] { engine.UiSize, 34 })
                foreach (var scale in new[] { 1f, 2.25f })
                {
                    var first = engine.InkAsDrawn(text, size, scale).Top;
                    var afterSpace = engine.InkAsDrawn(" " + text, size, scale).Top;

                    if (MathF.Abs(first - afterSpace) > 0.01f)
                        failures.Add($"{engine.ActiveFontName} at {size} px, scale {scale}: the ink top is {first}, after a space {afterSpace}");
                }
        }

        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }
}
