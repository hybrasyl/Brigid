#region
using Brigid.Extensions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.Components;

/// <summary>
///     Stores text-draw state and renders it via the font texture atlas. Re-measures only when content, color,
///     <see cref="WrapWidth" />, or <see cref="ShadowStyle" /> changes between successive <see cref="Update" /> calls.
///     No GPU resources are held — the shared font atlas handles all rendering.
/// </summary>
public sealed class TextElement
{
    private int LastWrapWidth;
    private int LastBaseSize;
    private int LastFitWidth;
    private FontStyle LastFontStyle;

    //the size that fits FitWidth, from the last Update; null when the text fits at its own size
    private int? FittedSize;
    private float LastCharacterSpacing;
    private int LastFontGeneration = -1;
    private ShadowStyle LastShadowStyle;

    public bool ColorCodesEnabled { get; set; } = true;
    public Color Color { get; private set; } = LegendColors.Silver;
    public int Height { get; private set; }
    public string Text { get; private set; } = string.Empty;
    public int Width { get; private set; }
    public IReadOnlyList<string>? WrappedLines { get; private set; }
    public bool HasContent => Width > 0;

    /// <summary>
    ///     Width to wrap at, in pixels. Zero disables wrapping. Read by <see cref="Update" />.
    /// </summary>
    public int WrapWidth { get; set; }

    /// <summary>
    ///     Explicit glyph pixel size, or null for <see cref="Rendering.FontEngine.UiSize" />. Measurement, wrapping
    ///     and drawing all honour it, so a caller that shrinks text to fit gets a wrap that agrees with what is drawn.
    ///     The line grid (<see cref="TextRenderer.CHAR_HEIGHT" />) is unaffected — this changes ink, not layout pitch.
    /// </summary>
    public int? FontSize { get; set; }

    /// <summary>
    ///     The size rule of the text while <see cref="FontSize" /> is null. The size in pixels comes from the active face at
    ///     each measurement and draw, so a change of face changes it.
    /// </summary>
    public TextSize TextSize { get; set; }

    /// <summary>
    ///     The face of the text: <see cref="Rendering.FontStyle.Button" /> for the label of a button or a tab. Measurement,
    ///     wrapping of one line and drawing all use it. A text that wraps draws in the active face.
    /// </summary>
    public FontStyle FontStyle { get; set; }

    /// <summary>
    ///     The width that a line must fit, or 0 for none: a longer line draws at a smaller size. Read by
    ///     <see cref="Update" />.
    /// </summary>
    public int FitWidth { get; set; }

    /// <summary>The colour of the soft edge round the text (<see cref="TextRenderer.DrawInsetEdge" />), or null for none.</summary>
    public Color? EdgeColor { get; set; }

    /// <summary>The glyph pixel size that measurement and drawing use.</summary>
    internal int DrawnSize => FittedSize ?? BaseSize;

    //the size before the fit
    private int BaseSize => FontSize ?? Rendering.FontEngine.Instance.SizeOf(TextSize, FontStyle);

    /// <summary>The width of <paramref name="text" /> at the size of the element with no fit, for a host that sizes itself to a text.</summary>
    internal int MeasureUnfitted(string text) => MeasureAt(text, BaseSize);

    private int MeasureAt(string text, int size) => TextRenderer.MeasureWidth(text, size, CharacterSpacing, ColorCodesEnabled, FontStyle);

    /// <summary>
    ///     Persistent letter-spacing stacked on top of the face's tracking (<see cref="Rendering.FontEngine.TrackingOf" />), honoured by
    ///     measurement, wrapping and drawing alike. Pass <c>-TrackingOf()</c> to render at the face's natural advances.
    ///     Distinct from the per-call spacing shrink-to-fit passes to <see cref="Draw" />, which stacks on top of this.
    /// </summary>
    public float CharacterSpacing { get; set; }

    /// <summary>
    ///     Pixel width of <paramref name="text" /> at <em>this element's</em> size and spacing. Owning controls measure
    ///     through here rather than calling <see cref="TextRenderer" /> directly: measuring at the default while
    ///     drawing at an explicit size is what puts carets, selection rects and hit-tests out of step with the glyphs,
    ///     and it is a whole class of bug that cannot occur if the size never has to be passed by hand.
    /// </summary>
    public int Measure(string text) => MeasureAt(text, DrawnSize);

    /// <summary>
    ///     The caret index nearest to <paramref name="x" /> pixels from the start of <paramref name="text" />, for a
    ///     mouse click. Measures each candidate prefix whole, as the caret and the selection are drawn. Do not add up
    ///     single-glyph widths: a single glyph has no tracking to the next glyph, so the sum is wider than the drawn
    ///     text. A {=x} color code (when <see cref="ColorCodesEnabled" />) and a surrogate pair are one step. Each
    ///     prefix is measured with the same code rule, so the prefix widths only grow, and a binary search finds the
    ///     glyph with log n measurements. A drag-select calls this on each mouse move.
    /// </summary>
    public int IndexAtX(string text, int x)
    {
        if ((text.Length == 0) || (x <= 0))
            return 0;

        var glyphs = new List<(int Start, int End)>();

        for (var i = 0; i < text.Length;)
        {
            if (ColorCodesEnabled && TextRenderer.IsColorCode(text, i))
            {
                i += 3;

                continue;
            }

            var end = char.IsHighSurrogate(text[i]) && (i + 1 < text.Length) && char.IsLowSurrogate(text[i + 1]) ? i + 2 : i + 1;
            glyphs.Add((i, end));
            i = end;
        }

        //the caret goes before the first glyph whose midpoint is right of x
        var low = 0;
        var high = glyphs.Count;

        while (low < high)
        {
            var mid = (low + high) / 2;
            var (start, end) = glyphs[mid];
            //doubled, not halved: a glyph 1 px wide (a space of a pixel font) has its midpoint on a half pixel, and
            //an integer half rounds it down to the glyph's left edge, so the caret before the glyph was out of reach
            if (2 * x < Measure(text[..start]) + Measure(text[..end]))
                high = mid;
            else
                low = mid + 1;
        }

        return low < glyphs.Count ? glyphs[low].Start : text.Length;
    }

    /// <summary>
    ///     Shadow style applied during <see cref="Draw" />; also widens/heightens the bounding box reported by
    ///     <see cref="Width" /> and <see cref="Height" />.
    /// </summary>
    public ShadowStyle ShadowStyle { get; set; }

    /// <summary>
    ///     Shadow color used when <see cref="ShadowStyle" /> is not <see cref="ShadowStyle.None" />.
    /// </summary>
    public Color ShadowColor { get; set; } = Color.Black;

    /// <summary>
    ///     Re-measures, and (when <see cref="WrapWidth" /> is positive) re-wraps the text. No-op when
    ///     <paramref name="text" />, <paramref name="color" />, <see cref="WrapWidth" />, and
    ///     <see cref="ShadowStyle" /> all match the previous call.
    /// </summary>
    public void Update(string text, Color color)
    {
        //re-measure when the active font changes (cycling fonts) so cached widths/wraps don't go stale
        var fontGeneration = Rendering.FontEngine.Instance.Generation;

        if ((text == Text) && (color == Color) && (WrapWidth == LastWrapWidth) && (ShadowStyle == LastShadowStyle)
            && (BaseSize == LastBaseSize) && (FitWidth == LastFitWidth) && (FontStyle == LastFontStyle) && (CharacterSpacing.Equals(LastCharacterSpacing))
            && (fontGeneration == LastFontGeneration))
            return;

        Text = text;
        Color = color;
        LastWrapWidth = WrapWidth;
        LastBaseSize = BaseSize;
        LastFitWidth = FitWidth;
        LastFontStyle = FontStyle;
        FittedSize = null;
        LastCharacterSpacing = CharacterSpacing;
        LastShadowStyle = ShadowStyle;
        LastFontGeneration = fontGeneration;

        if (string.IsNullOrEmpty(text))
        {
            Width = 0;
            Height = 0;
            WrappedLines = null;

            return;
        }

        if (WrapWidth > 0)
        {
            WrappedLines = TextRenderer.WrapText(text, WrapWidth, DrawnSize, CharacterSpacing, ColorCodesEnabled);
            Width = WrapWidth;
            Height = Math.Max(TextRenderer.CHAR_HEIGHT, WrappedLines.Count * TextRenderer.CHAR_HEIGHT);

            return;
        }

        WrappedLines = null;

        if (FitWidth > 0)
        {
            var size = BaseSize;

            while ((size > Rendering.FontEngine.MIN_UI_SIZE) && (MeasureAt(text, size) > FitWidth))
                size--;

            FittedSize = size;
        }

        (var marginX, var marginY) = ShadowStyle.ShadowMargin;
        Width = Measure(text) + marginX;
        Height = TextRenderer.CHAR_HEIGHT + marginY;
    }

    /// <summary>
    ///     Re-measures (and re-wraps) if the active font changed since the last <see cref="Update" /> — i.e. the user
    ///     cycled the UI font at runtime. Static labels never call <see cref="Update" /> again on their own, so without
    ///     this their cached <see cref="Width" />/<see cref="Height" /> stay measured in the previous face while the
    ///     glyphs draw in the new one, throwing off center/right alignment. Cheap no-op when the font is unchanged.
    /// </summary>
    public void RefreshForFont()
    {
        if (!string.IsNullOrEmpty(Text) && (Rendering.FontEngine.Instance.Generation != LastFontGeneration))
            Update(Text, Color);
    }

    /// <summary>
    ///     Draws <paramref name="text" /> (or <see cref="Text" /> when null) at <paramref name="position" />,
    ///     applying <see cref="ShadowStyle" /> and clipping each pass to <paramref name="clipRect" />. Pass
    ///     <see cref="Rectangle.Empty" /> (or omit) to skip clipping entirely. <paramref name="characterSpacing" />
    ///     is the per-glyph tracking adjustment (negative tightens) used by shrink-to-fit callers; every shadow pass
    ///     uses the same value so the offsets stay aligned with the glyph pass.
    /// </summary>
    public void Draw(
        SpriteBatch spriteBatch,
        Vector2 position,
        Rectangle clipRect = default,
        string? text = null,
        float opacity = 1f,
        float characterSpacing = 0f)
    {
        text ??= Text;

        if (string.IsNullOrEmpty(text))
            return;

        DrawEdge(spriteBatch, position, text, clipRect, opacity, characterSpacing);

        switch (ShadowStyle)
        {
            case ShadowStyle.None:
                DrawClipped(spriteBatch, position, text, Color, clipRect, opacity, characterSpacing);

                break;
            case ShadowStyle.BottomLeft:
                DrawClipped(spriteBatch, position + new Vector2(0, 1), text, ShadowColor, clipRect, opacity, characterSpacing);
                DrawClipped(spriteBatch, position + new Vector2(1, 0), text, Color, clipRect, opacity, characterSpacing);

                break;
            case ShadowStyle.BottomRight:
                DrawClipped(spriteBatch, position + new Vector2(1, 1), text, ShadowColor, clipRect, opacity, characterSpacing);
                DrawClipped(spriteBatch, position, text, Color, clipRect, opacity, characterSpacing);

                break;
            case ShadowStyle.BothSides:
                DrawClipped(spriteBatch, position + new Vector2(2, 1), text, ShadowColor, clipRect, opacity, characterSpacing);
                DrawClipped(spriteBatch, position + new Vector2(0, 1), text, ShadowColor, clipRect, opacity, characterSpacing);
                DrawClipped(spriteBatch, position + new Vector2(1, 0), text, Color, clipRect, opacity, characterSpacing);

                break;
            case ShadowStyle.Outline:
                //8-way dark ring around the glyphs, then the glyph centered in the +1 margin on top
                DrawClipped(spriteBatch, position + new Vector2(0, 0), text, ShadowColor, clipRect, opacity, characterSpacing);
                DrawClipped(spriteBatch, position + new Vector2(1, 0), text, ShadowColor, clipRect, opacity, characterSpacing);
                DrawClipped(spriteBatch, position + new Vector2(2, 0), text, ShadowColor, clipRect, opacity, characterSpacing);
                DrawClipped(spriteBatch, position + new Vector2(0, 1), text, ShadowColor, clipRect, opacity, characterSpacing);
                DrawClipped(spriteBatch, position + new Vector2(2, 1), text, ShadowColor, clipRect, opacity, characterSpacing);
                DrawClipped(spriteBatch, position + new Vector2(0, 2), text, ShadowColor, clipRect, opacity, characterSpacing);
                DrawClipped(spriteBatch, position + new Vector2(1, 2), text, ShadowColor, clipRect, opacity, characterSpacing);
                DrawClipped(spriteBatch, position + new Vector2(2, 2), text, ShadowColor, clipRect, opacity, characterSpacing);
                DrawClipped(spriteBatch, position + new Vector2(1, 1), text, Color, clipRect, opacity, characterSpacing);

                break;
        }
    }

    /// <summary>Draws the edge of a run of the text (<see cref="EdgeColor" />), for a caller that draws the run itself.</summary>
    internal void DrawEdge(SpriteBatch spriteBatch, Vector2 position, string text, Rectangle clipRect, float opacity = 1f, float characterSpacing = 0f)
    {
        if (EdgeColor is { } edge)
            TextRenderer.DrawInsetEdge(
                spriteBatch,
                position,
                text,
                edge,
                clipRect.IsEmpty ? null : clipRect,
                ColorCodesEnabled,
                opacity,
                characterSpacing + CharacterSpacing,
                DrawnSize,
                FontStyle);
    }

    private void DrawClipped(
        SpriteBatch spriteBatch,
        Vector2 position,
        string text,
        Color color,
        Rectangle clipRect,
        float opacity,
        float characterSpacing)
    {
        if (clipRect.IsEmpty)
        {
            TextRenderer.DrawText(spriteBatch, position, text, color, ColorCodesEnabled, opacity, characterSpacing + CharacterSpacing, DrawnSize, FontStyle);

            return;
        }

        //tracking shifts the drawn width by an amount only DrawCore can compute exactly (it advances per colour
        //run, excluding {=x} code chars), so the bounds fast paths below can't be trusted — clip per glyph instead
        if (characterSpacing != 0f)
        {
            TextRenderer.DrawTextClipped(
                spriteBatch,
                position,
                text,
                color,
                clipRect,
                ColorCodesEnabled,
                opacity,
                characterSpacing + CharacterSpacing,
                DrawnSize,
                FontStyle);

            return;
        }

        var textWidth = Measure(text);
        var textBounds = new Rectangle((int)position.X, (int)position.Y, textWidth, TextRenderer.CHAR_HEIGHT);

        if (!clipRect.Intersects(textBounds))
            return;

        if (clipRect.Contains(textBounds))
        {
            TextRenderer.DrawText(spriteBatch, position, text, color, ColorCodesEnabled, opacity, characterSpacing + CharacterSpacing, DrawnSize, FontStyle);

            return;
        }

        TextRenderer.DrawTextClipped(
            spriteBatch,
            position,
            text,
            color,
            clipRect,
            ColorCodesEnabled,
            opacity,
            characterSpacing + CharacterSpacing,
            DrawnSize,
            FontStyle);
    }
}
