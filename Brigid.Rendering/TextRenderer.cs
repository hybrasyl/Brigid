#region
using Brigid.Data;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Rendering;

/// <summary>
///     Draws and measures UI text. The glyph backend is <see cref="FontEngine" /> (FontStashSharp / TTF); this class
///     owns the higher-level concerns layered on top of it: inline <c>{=x}</c> color codes, drop shadows, per-glyph
///     clipping, line drawing, measurement, and word wrapping. The public API is unchanged from the legacy bitmap-font
///     implementation so existing controls keep calling it verbatim.
/// </summary>
public static class TextRenderer
{
    /// <summary>Legacy nominal character cell width. Retained for column-count layouts; real widths come from measurement.</summary>
    public const int CHAR_WIDTH = 6;

    /// <summary>Line-grid height in pixels. Layout positions each line on this grid; glyph ink size is independent.</summary>
    public const int CHAR_HEIGHT = 12;

    #region Draw Methods
    /// <summary>
    ///     Draws a single line of text. Handles inline <c>{=x}</c> color codes by drawing each color run separately.
    /// </summary>
    public static void DrawText(
        SpriteBatch spriteBatch,
        Vector2 position,
        string text,
        Color color,
        bool colorCodesEnabled = true,
        float opacity = 1f,
        float characterSpacing = 0f,
        int? size = null,
        FontStyle style = FontStyle.Regular)
        => DrawCore(spriteBatch, position, text, color, colorCodesEnabled, opacity, null, characterSpacing, size, style);

    /// <summary>
    ///     Draws a single line in an explicit font style (e.g. <see cref="FontStyle.Bold" />) on the band-centered
    ///     legacy baseline, so a styled run aligns vertically with regular runs. No inline color-code parsing — for
    ///     short single-colour emphasis runs (counts, labels). Pair with the styled <see cref="MeasureWidth(string,
    ///     FontStyle)" /> for alignment.
    /// </summary>
    public static void DrawText(SpriteBatch spriteBatch, Vector2 position, string text, Color color, FontStyle style)
        => FontEngine.Instance.DrawLine(spriteBatch, text, position, color, clip: null, style: style);

    /// <summary>
    ///     Draws text with per-glyph clipping against a clip rectangle. Only called when text partially intersects the
    ///     clip bounds — the common fully-inside case bypasses this.
    /// </summary>
    public static void DrawTextClipped(
        SpriteBatch spriteBatch,
        Vector2 position,
        string text,
        Color color,
        Rectangle clipRect,
        bool colorCodesEnabled = true,
        float opacity = 1f,
        float characterSpacing = 0f,
        int? size = null,
        FontStyle style = FontStyle.Regular)
        => DrawCore(spriteBatch, position, text, color, colorCodesEnabled, opacity, clipRect, characterSpacing, size, style);

    //the passes of an inset edge, in edge px from the glyph: a soft ring that sits a little low, then a ring next to the
    //glyph. The passes lie over each other, so the ring is almost solid next to a stroke.
    private static readonly (int X, int Y, float Opacity)[] InsetPasses =
    [
        (-2, -1, 0.2f), (2, -1, 0.2f), (-2, 2, 0.25f), (2, 2, 0.25f), (0, 3, 0.25f), (0, -2, 0.2f),
        (-1, -1, 0.35f), (1, -1, 0.35f), (-1, 1, 0.35f), (1, 1, 0.35f),
        (-1, 0, 0.6f), (1, 0, 0.6f), (0, -1, 0.6f), (0, 1, 0.6f)
    ];

    /// <summary>
    ///     Draws the soft dark edge round a line of text that looks cut into its button (BRIG-251). Draw the text over it
    ///     with the same arguments. The edge is one native pixel wide for each two of the pass scale, so it stays thin. A
    ///     {=x} code does not colour it, but it starts a new run, as it does in the text, so the edge stays under the glyphs.
    /// </summary>
    public static void DrawInsetEdge(
        SpriteBatch spriteBatch,
        Vector2 position,
        string text,
        Color edge,
        Rectangle? clip,
        bool colorCodesEnabled,
        float opacity,
        float characterSpacing,
        int size,
        FontStyle style)
    {
        var (scaleX, scaleY) = FontEngine.Instance.NativeScale;
        var width = MathF.Max(1f, MathF.Round(MathF.Min(scaleX, scaleY) / 2f));

        Span<GlyphPass> passes = stackalloc GlyphPass[InsetPasses.Length];

        for (var i = 0; i < passes.Length; i++)
        {
            var pass = InsetPasses[i];
            passes[i] = new GlyphPass(new Vector2(pass.X * width / scaleX, pass.Y * width / scaleY), edge * (pass.Opacity * opacity));
        }

        foreach (var (start, length, x) in RunsOf(text, colorCodesEnabled, size, characterSpacing, style))
            FontEngine.Instance.DrawLinePasses(
                spriteBatch,
                text.Substring(start, length),
                position + new Vector2(x, 0),
                passes,
                clip,
                characterSpacing,
                style,
                size);
    }

    /// <summary>
    ///     Draws a list of text lines top-to-bottom, each on its own row (<see cref="CHAR_HEIGHT" /> line height).
    /// </summary>
    public static void DrawLines(
        SpriteBatch spriteBatch,
        Vector2 position,
        IReadOnlyList<string> lines,
        Color color,
        bool colorCodesEnabled = true)
    {
        var y = position.Y;

        foreach (var line in lines)
        {
            DrawText(spriteBatch, new Vector2(position.X, y), line, color, colorCodesEnabled);
            y += CHAR_HEIGHT;
        }
    }

    /// <summary>
    ///     Draws a visible window of text lines, supporting scrollable text areas.
    /// </summary>
    public static void DrawLines(
        SpriteBatch spriteBatch,
        Vector2 position,
        IReadOnlyList<string> lines,
        int startLine,
        int maxLines,
        Color color,
        bool colorCodesEnabled = true)
    {
        var y = position.Y;
        var endLine = Math.Min(lines.Count, startLine + maxLines);

        for (var i = startLine; i < endLine; i++)
        {
            DrawText(spriteBatch, new Vector2(position.X, y), lines[i], color, colorCodesEnabled);
            y += CHAR_HEIGHT;
        }
    }

    /// <summary>
    ///     The color runs of a line, each with its start, its length and its distance from the start of the line: the text
    ///     between two {=x} codes, or the whole text with <paramref name="colorCodesEnabled" /> false. The text and its edge
    ///     both draw these runs. The advance is that of <see cref="MeasureWidth(string, int?, float, bool, FontStyle)" />.
    /// </summary>
    internal static List<(int Start, int Length, float X)> RunsOf(string text, bool colorCodesEnabled, int size, float characterSpacing, FontStyle style)
    {
        if (!colorCodesEnabled)
            return [(0, text.Length, 0f)];

        var runs = new List<(int Start, int Length, float X)>();
        var start = 0;
        var x = 0f;

        for (var i = 0; i < text.Length; i++)
        {
            if (!IsColorCode(text, i))
                continue;

            Add(i);
            i += 2;
            start = i + 1;
        }

        Add(text.Length);

        return runs;

        void Add(int end)
        {
            if (end <= start)
                return;

            runs.Add((start, end - start, x));

            if (end < text.Length)
                x += RunAdvance(FontEngine.Instance, text[start..end], size, characterSpacing, style);
        }
    }

    //Shared draw path: one FontEngine line draw for each color run. A null clip draws unclipped.
    private static void DrawCore(
        SpriteBatch spriteBatch,
        Vector2 position,
        string text,
        Color color,
        bool colorCodesEnabled,
        float opacity,
        Rectangle? clip,
        float characterSpacing,
        int? size,
        FontStyle style)
    {
        if (string.IsNullOrEmpty(text))
            return;

        var engine = FontEngine.Instance;
        var px = size ?? engine.SizeOf(TextSize.Normal, style);

        //most lines have no code, so they draw with no list of runs
        if (!colorCodesEnabled || !text.Contains("{=", StringComparison.Ordinal))
        {
            engine.DrawLine(spriteBatch, text, position, opacity < 1f ? color * opacity : color, clip, characterSpacing, style, px);

            return;
        }

        foreach (var (start, length, x) in RunsOf(text, colorCodesEnabled, px, characterSpacing, style))
        {
            //a run that is not at the start of the text comes after its code
            var runColor = start == 0 ? color : GetColorCode(text[start - 1])!.Value;

            engine.DrawLine(
                spriteBatch,
                text.Substring(start, length),
                position + new Vector2(x, 0),
                opacity < 1f ? runColor * opacity : runColor,
                clip,
                characterSpacing,
                style,
                px);
        }
    }
    #endregion

    #region Measurement
    /// <summary>
    ///     Finds the character index at which to break a line to fit within maxWidth pixels. Prefers breaking at the last
    ///     space; falls back to force-breaking mid-word. When colorCodesEnabled is true, {=x} color codes are skipped for
    ///     width measurement (they have zero visual width). When false, they are measured as literal characters.
    /// </summary>
    public static int FindLineBreak(
        string text,
        int maxWidth,
        bool colorCodesEnabled = true,
        int? size = null,
        float extraSpacing = 0f)
    {
        //whole-string fast path: one MeasureString instead of one per character, and it is the measurement the draw
        //actually uses. Most lines fit, and a resize drag wraps the chat lines that show again at each frame.
        //MeasureWidth takes the same code rule, so the fast path is valid with codes on and off.
        if (MeasureWidth(text, size, extraSpacing, colorCodesEnabled) <= maxWidth)
            return text.Length;

        //summed unrounded (MeasureWidthExact): rounding each glyph lost up to half a pixel apiece off 1x, so wrapped
        //lines drew wider than maxWidth. Kerning is left out of the sum; it is almost always negative, so the estimate
        //errs toward an early break, never a late one.
        var px = size ?? FontEngine.Instance.UiSize;
        var gap = FontEngine.Instance.TrackingOf() + extraSpacing;
        var width = 0f;
        var lastSpace = -1;
        var glyphs = 0;
        var i = 0;

        while (i < text.Length)
        {
            if (colorCodesEnabled && IsColorCode(text, i))
            {
                i += 3;

                continue;
            }

            if (text[i] == ' ')
                lastSpace = i;

            //a surrogate pair is one scalar: measure and step it atomically. Breaking between the halves leaves a
            //lone surrogate on each side, and SanitizeSurrogates turns each into U+FFFD — so an emoji that overflows
            //became two replacement glyphs instead of wrapping. Every index this returns is a scalar boundary
            //because the walk only ever advances by whole scalars.
            var step = char.IsHighSurrogate(text[i]) && (i + 1 < text.Length) && char.IsLowSurrogate(text[i + 1])
                ? 2
                : 1;

            //measuring one glyph at a time loses the inter-character tracking that a whole-string measurement (and
            //the draw) applies between glyphs, which over-estimated every wrapped line by ~1px per character and
            //broke lines well before they actually overflowed. Add it back for every glyph after the first.
            width += FontEngine.Instance.MeasureWidthExact(step == 1 ? text[i].ToString() : text.Substring(i, 2), px, FontStyle.Regular, extraSpacing);

            if (glyphs > 0)
                width += gap;

            glyphs++;

            //the floor is `step`, not 1: forcing a break at 1 inside a pair is the very split this guards against
            if (width > maxWidth)
                return lastSpace > 0 ? lastSpace + 1 : Math.Max(step, i);

            i += step;
        }

        return text.Length;
    }

    /// <summary>
    ///     Maps a color code character (the letter after {=) to its Color via the legend palette.
    /// </summary>
    public static Color? GetColorCode(char code)
    {
        var legendColor = LegendPalette.GetTextColor(code);

        if (!legendColor.HasValue)
            return null;

        return LegendColors.Get(legendColor.Value);
    }

    /// <summary>
    ///     Returns true if the text at position i starts a {=x color code sequence.
    /// </summary>
    public static bool IsColorCode(string text, int i)
        => ((i + 2) < text.Length) && (text[i] == '{') && (text[i + 1] == '=') && LegendPalette.GetTextColor(text[i + 2]).HasValue;

    /// <summary>The text with no {=x} color codes: the text of a copy to the clipboard, or of a chat line in a journal.</summary>
    public static string StripColorCodes(string text)
    {
        if (string.IsNullOrEmpty(text) || !text.Contains("{=", StringComparison.Ordinal))
            return text;

        var sb = new System.Text.StringBuilder(text.Length);

        for (var i = 0; i < text.Length; i++)
        {
            if (IsColorCode(text, i))
            {
                i += 2;

                continue;
            }

            sb.Append(text[i]);
        }

        return sb.ToString();
    }

    /// <summary>
    ///     Measures the pixel width of a text string. Skips {=x} color codes (zero visual width). Adds the same
    ///     <see cref="RunAdvance" /> for each color run that the draw moves the pen by, so a caret placed with this
    ///     width sits where the text is drawn. The sum is rounded once: a rounded width per run loses up to 0.5 px off
    ///     1x. With <paramref name="colorCodesEnabled" /> false, a code is text and is measured as the glyphs that the
    ///     draw shows.
    /// </summary>
    public static int MeasureWidth(
        string text,
        int? size = null,
        float extraSpacing = 0f,
        bool colorCodesEnabled = true,
        FontStyle style = FontStyle.Regular)
    {
        if (string.IsNullOrEmpty(text))
            return 0;

        var engine = FontEngine.Instance;
        var px = size ?? engine.SizeOf(TextSize.Normal, style);

        if (!colorCodesEnabled)
            return (int)MathF.Round(RunAdvance(engine, text, px, extraSpacing, style));

        var width = 0f;
        var runStart = 0;

        for (var i = 0; i < text.Length; i++)
        {
            if (!IsColorCode(text, i))
                continue;

            if (i > runStart)
                width += RunAdvance(engine, text[runStart..i], px, extraSpacing, style);

            i += 2;
            runStart = i + 1;
        }

        if (runStart < text.Length)
            width += RunAdvance(engine, text[runStart..], px, extraSpacing, style);

        return (int)MathF.Round(width);
    }

    /// <summary>
    ///     How far the pen moves for one color run, drawn at <paramref name="extraSpacing" /> on top of the default
    ///     tracking. The draw and <see cref="MeasureWidth(string, int?, float, bool, FontStyle)" /> both use it, so they cannot
    ///     disagree.
    /// </summary>
    private static float RunAdvance(FontEngine engine, string run, int px, float extraSpacing, FontStyle style)
        => engine.MeasureWidthExact(run, px, style, extraSpacing);

    /// <summary>
    ///     Pixel width of a single-run string in an explicit font style, matching the styled <see cref="DrawText(
    ///     SpriteBatch, Vector2, string, Color, FontStyle)" /> advance. No color-code handling — bold/italic glyphs are
    ///     wider than regular, so alignment must measure in the style it draws.
    /// </summary>
    public static int MeasureWidth(string text, FontStyle style)
        => string.IsNullOrEmpty(text) ? 0 : FontEngine.Instance.MeasureWidth(text, FontEngine.Instance.SizeOf(TextSize.Normal, style), style);

    /// <summary>
    ///     <paramref name="text" /> when it fits <paramref name="width" />, else its longest start that fits with the
    ///     ellipsis ("…") after it. <paramref name="measure" /> gives a width at the size and spacing of the draw. A start
    ///     never ends in half of a surrogate pair or in a part of a {=x} color code.
    /// </summary>
    public static string FitWithEllipsis(string text, int width, Func<string, int> measure)
    {
        if (string.IsNullOrEmpty(text) || (measure(text) <= width))
            return text;

        //the width grows with the length, so a binary search finds the longest cut that fits; a cut does not split a
        //surrogate pair or a color code
        var best = "…";
        var low = 0;
        var high = text.Length - 1;

        while (low <= high)
        {
            var length = (low + high) / 2;
            var candidate = text[..CutAtOrBefore(text, length)].TrimEnd() + "…";

            if (measure(candidate) <= width)
            {
                best = candidate;
                low = length + 1;
            } else
                high = length - 1;
        }

        return best;
    }

    //the place of a cut at or before length that does not split a surrogate pair or a color code
    private static int CutAtOrBefore(string text, int length)
    {
        if (length == 0)
            return 0;

        if (char.IsLowSurrogate(text[length]) || IsColorCode(text, length - 1))
            return length - 1;

        return (length > 1) && IsColorCode(text, length - 2) ? length - 2 : length;
    }

    /// <summary>
    ///     Clips <paramref name="text" /> to at most <paramref name="maxChars" /> characters, appending a single-glyph
    ///     ellipsis ("…") when it overflows so the result never exceeds the budget. One home for the truncation rule so
    ///     list/tab/label sites share the same ellipsis instead of each rolling their own "…" vs "..." variant.
    /// </summary>
    public static string Truncate(string text, int maxChars)
    {
        if (string.IsNullOrEmpty(text) || (text.Length <= maxChars))
            return text;

        return maxChars <= 1 ? "…" : text[..(maxChars - 1)] + "…";
    }
    #endregion

    #region Word Wrapping
    /// <summary>
    ///     Word-wraps text into lines that fit within maxWidth pixels. Splits on explicit newlines, then wraps each
    ///     paragraph by character width. An inline {=x} color code continues onto the lines after it, as in
    ///     <see cref="WrapText" />. With <paramref name="colorCodesEnabled" /> false, a code is text: it has a width
    ///     and does not continue.
    /// </summary>
    public static List<string> WrapLines(
        string text,
        int maxWidth,
        int? size = null,
        float extraSpacing = 0f,
        bool colorCodesEnabled = true)
    {
        var lines = new List<string>();

        if ((maxWidth <= 0) || string.IsNullOrEmpty(text))
            return lines;

        string? activeColorCode = null;

        foreach (var paragraph in text.Split('\n'))
            if (paragraph.Length == 0)
                lines.Add(string.Empty);
            else
                WrapParagraph(
                    paragraph,
                    maxWidth,
                    null,
                    size,
                    extraSpacing,
                    colorCodesEnabled,
                    trimLeading: true,
                    lines,
                    ref activeColorCode);

        return lines;
    }

    /// <summary>
    ///     Word-wraps text with full escape sequence preprocessing. Handles literal \n, \r, tab collapsing, and splits
    ///     on \r, \n, \t delimiters before word-wrapping each paragraph. With <paramref name="colorCodesEnabled" />
    ///     false, a {=x} code is text: it has a width and does not continue onto the next line.
    /// </summary>
    public static List<string> WrapText(
        string text,
        int maxWidth,
        int? size = null,
        float extraSpacing = 0f,
        bool colorCodesEnabled = true)
        => WrapText(text, maxWidth, null, size, extraSpacing, colorCodesEnabled);

    /// <summary>
    ///     Word-wraps text as <see cref="WrapText(string, int, int?, float, bool)" /> does, but each line takes the width that
    ///     <paramref name="lineWidth" /> gives for its index from 0, for text that flows around a picture.
    /// </summary>
    public static List<string> WrapText(
        string text,
        Func<int, int> lineWidth,
        int? size = null,
        float extraSpacing = 0f,
        bool colorCodesEnabled = true)
        => WrapText(text, 0, lineWidth, size, extraSpacing, colorCodesEnabled);

    private static List<string> WrapText(
        string text,
        int maxWidth,
        Func<int, int>? lineWidth,
        int? size,
        float extraSpacing,
        bool colorCodesEnabled)
    {
        var lines = new List<string>();

        //handle literal escape sequences (\n, \r) in addition to actual control characters
        text = text.Replace("\\n", "\n")
                   .Replace("\\r", "\r");

        //collapse consecutive tabs into a single newline
        while (text.Contains("\t\t"))
            text = text.Replace("\t\t", "\t");

        var paragraphs = text.Split('\r', '\n', '\t');
        string? activeColorCode = null;

        foreach (var paragraph in paragraphs)
        {
            if (string.IsNullOrEmpty(paragraph))
            {
                lines.Add(string.Empty);

                continue;
            }

            WrapParagraph(
                paragraph,
                maxWidth,
                lineWidth,
                size,
                extraSpacing,
                colorCodesEnabled,
                trimLeading: false,
                lines,
                ref activeColorCode);
        }

        return lines;
    }

    /// <summary>
    ///     Word-wraps one paragraph into <paramref name="lines" />. The last {=x} color code continues onto each line after
    ///     it, and onto the next paragraph through <paramref name="activeColorCode" />. When
    ///     <paramref name="trimLeading" /> is true, the spaces after a break are removed from the start of the next line.
    ///     A line is <paramref name="maxWidth" /> wide, or the width that <paramref name="lineWidth" /> gives for its index in
    ///     <paramref name="lines" />.
    /// </summary>
    private static void WrapParagraph(
        string paragraph,
        int maxWidth,
        Func<int, int>? lineWidth,
        int? size,
        float extraSpacing,
        bool colorCodesEnabled,
        bool trimLeading,
        List<string> lines,
        ref string? activeColorCode)
    {
        var remaining = activeColorCode is not null ? activeColorCode + paragraph : paragraph;

        while (remaining.Length > 0)
        {
            var lineEnd = FindLineBreak(remaining, lineWidth?.Invoke(lines.Count) ?? maxWidth, colorCodesEnabled, size, extraSpacing);
            var line = remaining[..lineEnd].TrimEnd();
            lines.Add(line);

            //with codes off a code is text, and nothing continues onto the next line
            if (colorCodesEnabled)
                activeColorCode = FindLastColorCode(line) ?? activeColorCode;
            remaining = trimLeading ? remaining[lineEnd..].TrimStart() : remaining[lineEnd..];

            //only re-prepend the active color code when the prepended length is strictly
            //less than what we just consumed — otherwise FindLineBreak on the next iteration
            //returns the same lineEnd and remaining never shrinks (infinite loop).
            if (activeColorCode is not null && (remaining.Length > 0) && (activeColorCode.Length < lineEnd))
                remaining = activeColorCode + remaining;
        }
    }

    /// <summary>
    ///     The color in force at <paramref name="index" /> of <paramref name="text" />: that of the last <c>{=x}</c> code that
    ///     ends at or before it, else <paramref name="color" />. A caller that draws a part of a text starts the part with it,
    ///     so the color goes on over a wrap or a selection.
    /// </summary>
    public static Color ColorAt(string text, int index, Color color)
    {
        for (var i = Math.Min(index, text.Length) - 3; i >= 0; i--)
            if (IsColorCode(text, i))
                return GetColorCode(text[i + 2])!.Value;

        return color;
    }

    /// <summary>The last <c>{=x}</c> code of <paramref name="line" />, which a wrap repeats on the next line, or null.</summary>
    public static string? FindLastColorCode(string line)
    {
        string? last = null;

        for (var i = 0; i <= (line.Length - 3); i++)
            if (IsColorCode(line, i))
            {
                last = line[i..(i + 3)];
                i += 2;
            }

        return last;
    }
    #endregion
}
