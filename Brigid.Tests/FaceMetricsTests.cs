#region
using Brigid.Rendering;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     The measures of each selectable face: the wrap agrees with the measured width, and the UI size fits the line cell.
/// </summary>
[Collection("FontEngine")]
public class FaceMetricsTests
{
    //the characters of the probe line
    private const int PROBE_LENGTH = 69;

    /// <summary>
    ///     The wrapper accumulates width one character at a time while everything else measures whole runs. A single
    ///     character has no inter-character gap, so per-character measurement silently drops the tracking that both a
    ///     string measurement and the draw apply between glyphs — which made every line break ~1px per character early.
    ///     <para>
    ///         The assertion is deliberately an <em>exact prefix</em> one, and it sweeps several spacings. Asserting
    ///         "at the full measured width, take the whole run" cannot catch a broken accumulation: the whole-string
    ///         fast path answers it without ever entering the loop. And sweeping only the natural spacing
    ///         cannot catch it either, because the per-glyph term is the face's tracking plus <c>extraSpacing</c>, which
    ///         at natural spacing is identically zero — the one value at which the thing under test is a no-op. Both of
    ///         those were true of the original version of this test, verified by mutation: disabling the tracking
    ///         add-back left it green. The tracking of Pixelzone and Xanh Mono is 0, so 0 is natural spacing there too,
    ///         and the sweep also takes 1 px.
    ///     </para>
    /// </summary>
    [Fact]
    public void WrapAccumulation_AgreesWithWholeStringMeasurement()
    {
        FontEngine.Initialize(0);

        var probe = new string('M', PROBE_LENGTH);
        var failures = new List<string>();

        using var face = new ActiveFaceScope();

        for (var i = 0; i < FontEngine.Instance.FontCount; i++)
        {
            FontEngine.Instance.SetActiveFont(i);

            foreach (var size in new[] { FontEngine.RENDER_SIZE, 13, 11 })
                //the natural spacing; 0, the face's own tracking that every other wrap in the app runs at; and 1, so the
                //per-glyph tracking term is non-zero also on a face whose tracking is 0
                foreach (var spacing in new[] { -FontEngine.Instance.TrackingOf(), 0f, 1f })
                {
                    //an exact prefix: the width of k glyphs must admit exactly k glyphs and no more. Over-estimating
                    //the accumulation breaks early (returns < k), under-estimating runs long (> k) — both caught.
                    foreach (var k in new[] { PROBE_LENGTH / 3, PROBE_LENGTH / 2, PROBE_LENGTH - 1 })
                    {
                        var prefixWidth = FontEngine.Instance.MeasureWidth(probe[..k], size, FontStyle.Regular, spacing);
                        var broke = TextRenderer.FindLineBreak(probe, prefixWidth, size: size, extraSpacing: spacing);

                        if (broke != k)
                            failures.Add(
                                $"face {i} size {size} spacing {spacing}: {k} glyphs measure {prefixWidth}px, "
                                + $"but the wrapper fit {broke} of them into exactly that width");
                    }

                    //and the whole run must still be taken at its own measured width
                    var whole = FontEngine.Instance.MeasureWidth(probe, size, FontStyle.Regular, spacing);

                    if (TextRenderer.FindLineBreak(probe, whole, size: size, extraSpacing: spacing) != PROBE_LENGTH)
                        failures.Add($"face {i} size {size} spacing {spacing}: measured {whole}px but the wrapper still broke");
                }
        }

        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    /// <summary>
    ///     Every text rect in the Dark Ages prefabs is exactly CHAR_HEIGHT tall — s_Str 10..22, s_EXP 62..74, SZ_ZONE
    ///     464..476, SystemMessage 316..328. So the size ordinary UI text draws at must ink no taller than that cell, or
    ///     glyphs clip against the box and descenders (commas, p, g) spill onto the surrounding art. This is per-face:
    ///     at RENDER_SIZE, Noto and Iosevka ink exactly 12 while Anonymous Pro inks 13 and Comic Shanns 16.
    /// </summary>
    [Fact]
    public void UiSize_InksWithinTheLayoutCell_ForEveryFace()
    {
        FontEngine.Initialize(0);

        var failures = new List<string>();

        using var face = new ActiveFaceScope();

        for (var i = 0; i < FontEngine.Instance.FontCount; i++)
        {
            FontEngine.Instance.SetActiveFont(i);

            var size = FontEngine.Instance.UiSize;
            var ink = FontEngine.Instance.InkHeight(size);

            if (ink > TextRenderer.CHAR_HEIGHT)
                failures.Add($"face {i}: UiSize {size} inks {ink}px, taller than the {TextRenderer.CHAR_HEIGHT}px cell");

            if (size > FontEngine.RENDER_SIZE)
                failures.Add($"face {i}: UiSize {size} exceeds RENDER_SIZE {FontEngine.RENDER_SIZE}");
        }

        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }
}
