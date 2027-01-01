#region
using Brigid.Systems.Keybinds;
using Brigid.Utilities;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.Components;

/// <summary>
///     Text label with optional word-wrap, text selection, and color code support. Re-renders only when content or color
///     changes. When WordWrap is true, text wraps to the label width; use ScrollOffset to scroll when ContentHeight exceeds
///     the label bounds.
/// </summary>

// ReSharper disable once ClassCanBeSealed.Global
public class UILabel : UIElement
{
    //tightest letter spacing (px) shrink-to-fit will pull in before giving up and letting the clip trim the overflow.
    private const float MIN_CHAR_SPACING = -4f;

    private readonly TextElement TextElement = new();

    /// <summary>
    ///     The width of <paramref name="text" /> at the size and spacing of the label, before a fit to the width of the label
    ///     (<see cref="FitMargin" />).
    /// </summary>
    internal int MeasureText(string text) => TextElement.MeasureUnfitted(text);
    private int CursorPosition;
    private int SelectionAnchor;
    private bool Dragging;
    private long LastClickTime;
    private int LastClickPosition = -1;
    private int ClickCount;

    public HorizontalAlignment HorizontalAlignment { get; set; } = HorizontalAlignment.Left;

    public bool IsSelectable { get; set; }

    /// <summary>
    ///     Raised on each left press in this selectable label, also a press that selects no text. The press is handled
    ///     here and does not bubble, so a host with more than one selectable label uses this to learn which one the keys
    ///     belong to.
    /// </summary>
    public event Action? SelectionPressed;
    public bool HasSelection => IsSelectable && (SelectionAnchor != CursorPosition);
    private int SelectionStart => Math.Min(SelectionAnchor, CursorPosition);
    private int SelectionEnd => Math.Max(SelectionAnchor, CursorPosition);

    public bool ColorCodesEnabled
    {
        get => TextElement.ColorCodesEnabled;
        set => TextElement.ColorCodesEnabled = value;
    }

    /// <summary>
    ///     The text colour that was set. With a role from <see cref="SetForegroundRole" />, it is the fallback, and the label
    ///     draws in the theme colour of the role. Setting it clears the role.
    /// </summary>
    public Color ForegroundColor
    {
        get => SetColor ?? TextElement.Color;
        set
        {
            SetColor = value;
            ForegroundRole = null;
            Invalidate(TextElement.Text, value);
        }
    }

    //the colour that was set (null before the first set), and the theme colour role of the text
    private Color? SetColor;
    private string? ForegroundRole;

    /// <summary>The colour that the label draws in: the colour of its role, or <see cref="ForegroundColor" />.</summary>
    internal Color DrawnForegroundColor => TextElement.Color;

    /// <summary>
    ///     Draws the text in the theme colour of <paramref name="role" />, or in <paramref name="fallback" /> when the label is
    ///     not themed or the theme has no such colour. Use it for a colour that is part of the look, not for one that carries
    ///     meaning.
    ///     Use the one-argument form, which draws the flat value of the role, unless the flat look needs another colour.
    /// </summary>
    public void SetForegroundRole(string role, Color fallback)
    {
        //a button sets the role at each draw; the colour of the role is resolved at the draw
        if ((ForegroundRole == role) && (SetColor == fallback))
            return;

        ForegroundColor = fallback;
        ForegroundRole = role;
    }

    /// <summary>Draws the text in the theme colour of <paramref name="role" />, or in the flat value of the role.</summary>
    public void SetForegroundRole(string role) => SetForegroundRole(role, DialogPalette.ForRole(role));

    //the theme is known only at draw time, because a label takes it from its parent
    internal void ApplyForegroundRole()
    {
        //a shadow is the edge of a text that has one
        TextElement.EdgeColor = ShadowStyle == ShadowStyle.None ? ButtonLook.TextEdge(this, OnButton, ForegroundRole) : null;

        if (ForegroundRole is null)
            return;

        var color = RoleColor(OnButton is { } face ? ButtonLook.TextRole(this, face, ForegroundRole) : ForegroundRole, ForegroundColor);

        if (color != TextElement.Color)
            Invalidate(TextElement.Text, color);
    }

    /// <summary>
    ///     The state of the button face under the text, or null for a text that is not on one. The label then takes the
    ///     colours of the theme for a text on a button, and its edge (<see cref="ButtonLook" />).
    /// </summary>
    internal ButtonFaceState? OnButton { get; set; }

    /// <summary>The colour of the edge that the last draw put round the text, for the tests.</summary>
    internal Color? DrawnEdgeColor => TextElement.EdgeColor;

    /// <summary>The face of the text: <see cref="Rendering.FontStyle.Button" /> for the label of a button or a tab.</summary>
    public FontStyle FontStyle
    {
        get => TextElement.FontStyle;

        set
        {
            if (TextElement.FontStyle == value)
                return;

            TextElement.FontStyle = value;
            Invalidate(TextElement.Text, TextElement.Color);
        }
    }

    /// <summary>
    ///     Draws a line that is too wide for the label at a smaller size, for the text of a button: its letters keep their
    ///     spacing. The value is the width in px that the line leaves free, for the rims of the button; null for no fit.
    /// </summary>
    public int? FitMargin { get; set; }

    /// <summary>
    ///     Vertical scroll offset in pixels for wrapped text content.
    /// </summary>
    public int ScrollOffset { get; set; }

    //delegate to TextElement and re-invalidate on change so the shadow/outline takes effect immediately — even when set
    //after Text in an object initializer (otherwise the glyphs stay measured/cached without it until the next invalidate).
    public ShadowStyle ShadowStyle
    {
        get => TextElement.ShadowStyle;
        set
        {
            if (TextElement.ShadowStyle == value)
                return;

            TextElement.ShadowStyle = value;
            Invalidate(TextElement.Text, TextElement.Color);
        }
    }

    public string Text
    {
        get => TextElement.Text;
        set => Invalidate(value, TextElement.Color);
    }

    public float Opacity { get; set; } = 1f;
    public VerticalAlignment VerticalAlignment { get; set; }

    /// <summary>
    ///     Puts the capitals of a centred line in the middle of the height (<see cref="FontEngine.CapitalShift(int, int, int)" />),
    ///     for the text of a box: a button, a tab, a meter. A label beside a text field does not set it, because it keeps the
    ///     baseline of the field.
    /// </summary>
    public bool CentersCapitals { get; set; }

    /// <summary>
    ///     True for a text with no letters that go below the line, such as a number: with <see cref="CentersCapitals" />, it keeps no space for a descender, so it is in
    ///     the middle of a low box too.
    /// </summary>
    public bool NoDescenders { get; set; }

    /// <summary>
    ///     When a single (non-wrapped) line overflows its box, shrink the whole text to fit instead of letting it
    ///     overflow/clip. Set false where natural overflow is wanted (e.g. scrolling labels, fixed-width columns).
    /// </summary>
    public bool ShrinkToFit { get; set; } = true;
    public bool WordWrap { get; set; }

    /// <summary>
    ///     Explicit glyph pixel size, or null for the default. Affects ink only — lines still sit on the
    ///     <see cref="TextRenderer.CHAR_HEIGHT" /> grid, so a label set smaller does not pack more lines into the
    ///     same box.
    /// </summary>
    //re-invalidate on change, like ShadowStyle: the cached measurement is size-dependent, and a label whose Text was
    //assigned before its FontSize would otherwise keep a width measured at the previous size — which then trips
    //ShrinkToFit and squeezes that one line, so a font switch left neighbouring lines visibly different.
    public int? FontSize
    {
        get => TextElement.FontSize;

        set
        {
            if (TextElement.FontSize == value)
                return;

            TextElement.FontSize = value;
            Invalidate(TextElement.Text, TextElement.Color);
        }
    }

    /// <summary>The glyph pixel size that the label draws at, from <see cref="FontSize" /> or <see cref="TextSize" />.</summary>
    protected int GlyphSize => TextElement.DrawnSize;

    /// <summary>
    ///     The size rule of the text while <see cref="FontSize" /> is null: the size follows the active face, as the default
    ///     size does.
    /// </summary>
    public TextSize TextSize
    {
        get => TextElement.TextSize;

        set
        {
            if (TextElement.TextSize == value)
                return;

            TextElement.TextSize = value;
            Invalidate(TextElement.Text, TextElement.Color);
        }
    }

    /// <summary>
    ///     Total pixel height of the rendered content. For wrapped text, this may exceed the label bounds.
    /// </summary>
    public int ContentHeight => TextElement.Height;

    public override void Draw(SpriteBatch spriteBatch)
    {
        if (!Visible)
            return;

        ApplyForegroundRole();
        FitToWidth();

        //empty labels still need a valid ClipRect so ContainsPoint hit-testing works.
        //ClipRect is otherwise only refreshed inside base.Draw, which the next early
        //return would skip.
        if (!TextElement.HasContent)
        {
            UpdateClipRect();

            return;
        }

        base.Draw(spriteBatch);

        //re-measure if the UI font was cycled since this label last changed, so alignment uses live glyph widths
        TextElement.RefreshForFont();

        //a text on a pressed button moves with its face; the place in the box comes from the box, so it does not change
        var press = OnButton is { } state ? ButtonLook.PressOffset(this, state) : 0;
        var innerX = ScreenX + PaddingLeft + press;
        var innerY = ScreenY + PaddingTop + press;
        var innerW = Width - PaddingLeft - PaddingRight;
        var innerH = Height - PaddingTop - PaddingBottom;

        if (HasSelection)
        {
            if (TextElement.WrappedLines is not null)
                DrawWrappedWithSelection(spriteBatch, innerX, innerY, innerW, innerH);
            else
                DrawSingleLineWithSelection(spriteBatch, innerX, innerY, innerW, innerH);
        } else if (TextElement.WrappedLines is not null)
        {
            var firstLine = ScrollOffset / TextRenderer.CHAR_HEIGHT;
            var maxLines = (innerH + TextRenderer.CHAR_HEIGHT - 1) / TextRenderer.CHAR_HEIGHT;
            var endLine = Math.Min(TextElement.WrappedLines.Count, firstLine + maxLines);

            for (var lineIdx = firstLine; lineIdx < endLine; lineIdx++)
            {
                var lineY = innerY + (lineIdx - firstLine) * TextRenderer.CHAR_HEIGHT;

                var line = TextElement.WrappedLines[lineIdx];

                if (line.Length > 0)
                    TextElement.Draw(spriteBatch, new Vector2(WrappedLineX(line, innerX, innerW), lineY), ClipRect, line, Opacity);
            }
        } else if (ShrinkToFit && (TextElement.Width > innerW))
        {
            //fit by tightening the letter spacing (negative tracking) so the whole text shows, rather than truncating
            //with an ellipsis. Floored so glyphs don't pile up; the clip trims any remainder. Keeps glyph size.
            //Spread the tightening over the glyph COUNT, not n-1 gaps: FontStashSharp applies characterSpacing once per
            //glyph (matching TextRenderer's per-run advance), so sizing over n-1 makes fittedWidth overshoot the real
            //draw width and leaves ~1px of slack on the right while the text pins left. Over n, predicted == drawn.
            var units = Math.Max(1, PlainText.Length);
            var spacing = Math.Max(MIN_CHAR_SPACING, (float)(innerW - TextElement.Width) / units);
            var fittedWidth = TextElement.Width + spacing * units;

            var textX = HorizontalAlignment switch
            {
                HorizontalAlignment.Center => innerX + (int)((innerW - fittedWidth) / 2f),
                HorizontalAlignment.Right  => innerX + (int)(innerW - fittedWidth),
                _                          => innerX
            };
            var pos = new Vector2(textX, SingleLineY(innerY, innerH));

            //route through TextElement so a shrunk line still gets its ShadowStyle passes — TextRenderer has no shadow concept
            TextElement.Draw(spriteBatch, pos, ClipRect, opacity: Opacity, characterSpacing: spacing);
        } else
        {
            //center alignment clamps to the left edge when the text is wider than the
            //bounds, so overflow clips off the right rather than both sides. Right
            //alignment keeps its natural overflow so clipping stays on the left.
            var textX = HorizontalAlignment switch
            {
                HorizontalAlignment.Center when TextElement.Width <= innerW => innerX + (innerW - TextElement.Width) / 2,
                HorizontalAlignment.Right                                   => innerX + innerW - TextElement.Width,
                _                                                           => innerX
            };

            var pos = new Vector2(textX, SingleLineY(innerY, innerH));

            TextElement.Draw(spriteBatch, pos, ClipRect, opacity: Opacity);
        }
    }

    /// <summary>Fits the size of the text to the width of the label now (<see cref="FitMargin" />).</summary>
    internal void FitToWidth()
    {
        var width = FitMargin is { } margin && !WordWrap ? Math.Max(1, Width - PaddingLeft - PaddingRight - margin) : 0;

        if (TextElement.FitWidth == width)
            return;

        TextElement.FitWidth = width;
        TextElement.Update(TextElement.Text, TextElement.Color);
    }

    /// <summary>The width and the size of the text after its fit, for the tests.</summary>
    internal (int Width, int Size) FittedLine
    {
        get
        {
            TextElement.RefreshForFont();

            return (TextElement.Measure(TextElement.Text), TextElement.DrawnSize);
        }
    }

    //the one place of a line that does not wrap. It centres TextElement.Height, the shadow margin included, so a shadowed
    //label does not move when it starts to shrink
    internal float SingleLineY(int innerY, int innerH)
    {
        if (VerticalAlignment == VerticalAlignment.Top)
            return innerY;

        var cellTop = (innerH - TextElement.Height) / 2;

        return innerY + cellTop + (CentersCapitals ? FontEngine.Instance.CapitalShift(GlyphSize, cellTop, innerH, FontStyle, !NoDescenders) : 0f);
    }

    private void DrawSingleLineWithSelection(SpriteBatch spriteBatch, int innerX, int innerY, int innerW, int innerH)
    {
        var text = PlainText;
        var selStart = SnapSelectionBoundary(Math.Min(SelectionStart, text.Length));
        var selEnd = Math.Min(SelectionEnd, text.Length);

        var drawX = HorizontalAlignment switch
        {
            HorizontalAlignment.Center when TextElement.Width <= innerW => innerX + (innerW - TextElement.Width) / 2,
            HorizontalAlignment.Right                                   => innerX + innerW - TextElement.Width,
            _                                                           => innerX
        };

        var drawY = SingleLineY(innerY, innerH);

        //pre-selection segment
        if (selStart > 0)
            DrawRun(spriteBatch, new Vector2(drawX, drawY), text[..selStart], TextElement.Color);

        //selection segment: white rect + black text
        var selStartX = drawX + (selStart > 0 ? TextElement.Measure(text[..selStart]) : 0);
        var selText = text[selStart..selEnd];
        var selWidth = TextElement.Measure(selText);

        DrawRectClipped(spriteBatch, new Rectangle(selStartX, (int)drawY, selWidth, TextRenderer.CHAR_HEIGHT), Color.White);
        DrawRun(spriteBatch, new Vector2(selStartX, drawY), selText, Color.Black, true);

        //post-selection segment
        if (selEnd < text.Length)
        {
            var postX = selStartX + selWidth;
            DrawRun(spriteBatch, new Vector2(postX, drawY), text[selEnd..], ColorAfter(text, selEnd));
        }
    }

    private void DrawWrappedWithSelection(SpriteBatch spriteBatch, int innerX, int innerY, int innerW, int innerH)
    {
        var lines = TextElement.WrappedLines!;
        var firstLine = ScrollOffset / TextRenderer.CHAR_HEIGHT;
        var maxLines = (innerH + TextRenderer.CHAR_HEIGHT - 1) / TextRenderer.CHAR_HEIGHT;
        var endLine = Math.Min(lines.Count, firstLine + maxLines);
        var selStart = SnapSelectionBoundary(SelectionStart);
        var selEnd = SelectionEnd;
        var charOffset = 0;

        //compute character offset up to firstline
        for (var i = 0; i < firstLine; i++)
            charOffset += lines[i].Length;

        for (var i = firstLine; i < endLine; i++)
        {
            var lineText = lines[i];
            var lineX = WrappedLineX(lineText, innerX, innerW);
            var lineY = innerY + (i - firstLine) * TextRenderer.CHAR_HEIGHT;
            var lineStartIdx = charOffset;
            var lineEndIdx = charOffset + lineText.Length;

            if ((selStart < lineEndIdx) && (selEnd > lineStartIdx) && (lineText.Length > 0))
            {
                var hlStart = Math.Max(selStart, lineStartIdx) - lineStartIdx;
                var hlEnd = Math.Min(selEnd, lineEndIdx) - lineStartIdx;

                //pre-selection segment
                if (hlStart > 0)
                    DrawRun(spriteBatch, new Vector2(lineX, lineY), lineText[..hlStart], TextElement.Color);

                //selection segment: white rect + black text
                var hlX = lineX + (hlStart > 0 ? TextElement.Measure(lineText[..hlStart]) : 0);
                var hlText = lineText[hlStart..hlEnd];
                var hlWidth = TextElement.Measure(hlText);

                DrawRectClipped(spriteBatch, new Rectangle(hlX, lineY, hlWidth, TextRenderer.CHAR_HEIGHT), Color.White);
                DrawRun(spriteBatch, new Vector2(hlX, lineY), hlText, Color.Black, true);

                //post-selection segment
                if (hlEnd < lineText.Length)
                {
                    var postX = hlX + hlWidth;
                    DrawRun(spriteBatch, new Vector2(postX, lineY), lineText[hlEnd..], ColorAfter(lineText, hlEnd));
                }
            } else if (lineText.Length > 0)
                DrawRun(spriteBatch, new Vector2(lineX, lineY), lineText, TextElement.Color);

            charOffset = lineEndIdx;
        }
    }

    //the x of a wrapped line in the inner width, by the label's alignment; a centred or right line is placed by its text
    //without the spaces at its end, where the wrap broke it
    internal int WrappedLineX(string line, int innerX, int innerW)
    {
        if (HorizontalAlignment == HorizontalAlignment.Left)
            return innerX;

        var width = TextElement.Measure(line.TrimEnd());

        if (width > innerW)
            return innerX;

        return HorizontalAlignment == HorizontalAlignment.Center ? innerX + (innerW - width) / 2 : innerX + innerW - width;
    }

    private string PlainText => TextElement.Text;

    //the color of the text after a selection, which is drawn on its own; a wrapped line starts with the code that it continues
    internal Color ColorAfter(string line, int index)
        => ColorCodesEnabled ? TextRenderer.ColorAt(line, index, TextElement.Color) : TextElement.Color;

    //one place the element's size and spacing reach a draw. Every selection branch below bypasses TextElement.Draw
    //(it draws whole runs in one colour, these draw segments in two), so without this they silently render at the
    //default size while the ordinary path honours FontSize — which is exactly how they were missed.
    //the selected text is flat on its white box; the text beside it keeps its edge
    private void DrawRun(SpriteBatch spriteBatch, Vector2 position, string text, Color color, bool selected = false)
    {
        if (!selected)
            TextElement.DrawEdge(spriteBatch, position, text, ClipRect);

        DrawTextClipped(
            spriteBatch,
            position,
            text,
            color,
            ColorCodesEnabled,
            size: GlyphSize,
            characterSpacing: TextElement.CharacterSpacing);
    }

    private void Invalidate(string text, Color color)
    {
        //clear selection when text content changes
        if (text != TextElement.Text)
        {
            CursorPosition = 0;
            SelectionAnchor = 0;
        }

        TextElement.WrapWidth = WordWrap ? Width - PaddingLeft - PaddingRight : 0;
        TextElement.ShadowStyle = ShadowStyle;
        TextElement.Update(text, color);
    }

    /// <summary>Drops the selection, leaving the text unchanged.</summary>
    public void ClearSelection() => SelectionAnchor = CursorPosition;

    public override void ResetInteractionState()
    {
        Dragging = false;
        ClickCount = 0;
        CursorPosition = 0;
        SelectionAnchor = 0;
    }

    private void MoveCursor(int newPosition, bool extendSelection)
    {
        if (extendSelection && !HasSelection)
            SelectionAnchor = CursorPosition;

        CursorPosition = Math.Clamp(SnapPastColorCode(newPosition), 0, PlainText.Length);

        if (!extendSelection)
            SelectionAnchor = CursorPosition;
    }

    private int FindWordBoundaryLeft(int from)
    {
        if (from <= 0)
            return 0;

        var text = PlainText;
        var i = from - 1;

        while ((i > 0) && (text[i] == ' '))
            i--;

        while ((i > 0) && (text[i - 1] != ' '))
            i--;

        return SnapPastColorCode(i);
    }

    private int FindWordBoundaryRight(int from)
    {
        var text = PlainText;

        if (from >= text.Length)
            return text.Length;

        var i = from;

        while ((i < text.Length) && (text[i] != ' '))
            i++;

        while ((i < text.Length) && (text[i] == ' '))
            i++;

        return SnapPastColorCode(i);
    }

    /// <summary>
    ///     If position lands inside a {=x} color code, snap forward past it.
    /// </summary>
    private int SnapPastColorCode(int position)
    {
        var text = PlainText;

        if (!ColorCodesEnabled || (position <= 0) || (position >= text.Length))
            return position;

        if ((position >= 2) && TextRenderer.IsColorCode(text, position - 2))
            return Math.Min(position + 1, text.Length);

        if (((position + 1) < text.Length) && TextRenderer.IsColorCode(text, position - 1))
            return Math.Min(position + 2, text.Length);

        return position;
    }

    /// <summary>
    ///     Snaps a selection boundary to the start of a color code if position lands inside one.
    /// </summary>
    private int SnapSelectionBoundary(int position)
    {
        var text = PlainText;

        if (!ColorCodesEnabled || (position <= 0) || (position >= text.Length))
            return position;

        if ((position >= 2) && TextRenderer.IsColorCode(text, position - 2))
            return position - 2;

        if (((position + 1) < text.Length) && TextRenderer.IsColorCode(text, position - 1))
            return position - 1;

        return position;
    }

    /// <summary>
    ///     Moves position left, skipping entirely over any {=x} color code.
    /// </summary>
    private int StepLeft(int position)
    {
        if (position <= 0)
            return 0;

        var text = PlainText;

        if (ColorCodesEnabled && (position >= 3) && TextRenderer.IsColorCode(text, position - 3))
            return position - 3;

        return position - 1;
    }

    /// <summary>
    ///     Moves position right, skipping entirely over any {=x} color code.
    /// </summary>
    private int StepRight(int position)
    {
        var text = PlainText;

        if (position >= text.Length)
            return text.Length;

        if (ColorCodesEnabled && TextRenderer.IsColorCode(text, position))
            return Math.Min(position + 3, text.Length);

        return position + 1;
    }

    private int HitTestSingleLine(int mouseX)
    {
        var innerX = ScreenX + PaddingLeft;
        var innerW = Width - PaddingLeft - PaddingRight;

        var drawX = HorizontalAlignment switch
        {
            HorizontalAlignment.Center => innerX + (innerW - TextElement.Width) / 2,
            HorizontalAlignment.Right  => innerX + innerW - TextElement.Width,
            _                    => innerX
        };

        var localX = mouseX - drawX;
        var text = PlainText;

        return TextElement.IndexAtX(text, localX);
    }

    private int HitTestWrapped(int mouseX, int mouseY)
    {
        var lines = TextElement.WrappedLines;

        if (lines is null || (lines.Count == 0))
            return 0;

        var innerY = ScreenY + PaddingTop;
        var firstLine = ScrollOffset / TextRenderer.CHAR_HEIGHT;
        var localY = mouseY - innerY;
        var clickLine = firstLine + localY / TextRenderer.CHAR_HEIGHT;
        clickLine = Math.Clamp(clickLine, 0, lines.Count - 1);

        var charOffset = 0;

        for (var i = 0; i < clickLine; i++)
            charOffset += lines[i].Length;

        var lineText = lines[clickLine];
        var innerX = ScreenX + PaddingLeft;
        var localX = mouseX - WrappedLineX(lineText, innerX, Width - PaddingLeft - PaddingRight);

        return charOffset + TextElement.IndexAtX(lineText, localX);
    }

    private int GetWrappedLineForPosition(int position)
    {
        var lines = TextElement.WrappedLines;

        if (lines is null)
            return 0;

        var charOffset = 0;

        for (var i = 0; i < lines.Count; i++)
        {
            if (position < (charOffset + lines[i].Length))
                return i;

            charOffset += lines[i].Length;
        }

        return Math.Max(0, lines.Count - 1);
    }

    private int GetWrappedLineStart(int lineIndex)
    {
        var lines = TextElement.WrappedLines;

        if (lines is null)
            return 0;

        var offset = 0;

        for (var i = 0; i < lineIndex; i++)
            offset += lines[i].Length;

        return offset;
    }

    private void ClampPositions()
    {
        var len = PlainText.Length;

        if (CursorPosition > len)
            CursorPosition = len;

        if (SelectionAnchor > len)
            SelectionAnchor = len;
    }

    public override void OnMouseDown(MouseDownEvent e)
    {
        if (!IsSelectable || (e.Button != MouseButton.Left))
            return;

        SelectionPressed?.Invoke();
        ClampPositions();

        var isWrapped = TextElement.WrappedLines is not null;

        var clickPos = isWrapped
            ? HitTestWrapped(e.ScreenX, e.ScreenY)
            : HitTestSingleLine(e.ScreenX);

        var now = Environment.TickCount64;

        if (((now - LastClickTime) < 400) && (clickPos == LastClickPosition))
            ClickCount++;
        else
            ClickCount = 1;

        LastClickTime = now;
        LastClickPosition = clickPos;

        if (ClickCount == 3)
        {
            if (isWrapped)
            {
                var line = GetWrappedLineForPosition(clickPos);
                SelectionAnchor = GetWrappedLineStart(line);
                CursorPosition = SelectionAnchor + TextElement.WrappedLines![line].Length;
            } else
            {
                SelectionAnchor = 0;
                CursorPosition = PlainText.Length;
            }

            ClickCount = 0;
        } else if (ClickCount == 2)
        {
            SelectionAnchor = FindWordBoundaryLeft(clickPos);
            CursorPosition = FindWordBoundaryRight(clickPos);
        } else if (e.Shift)
            CursorPosition = clickPos;
        else
        {
            CursorPosition = clickPos;
            SelectionAnchor = clickPos;
        }

        Dragging = true;
        e.Handled = true;
    }

    public override void OnMouseMove(MouseMoveEvent e)
    {
        if (!IsSelectable || !Dragging)
            return;

        var isWrapped = TextElement.WrappedLines is not null;

        var dragPos = isWrapped
            ? HitTestWrapped(e.ScreenX, e.ScreenY)
            : HitTestSingleLine(e.ScreenX);

        CursorPosition = dragPos;
    }

    public override void OnMouseUp(MouseUpEvent e)
    {
        if (e.Button == MouseButton.Left)
            Dragging = false;
    }

    public override void OnKeyDown(KeyDownEvent e)
    {
        if (!IsSelectable)
            return;

        ClampPositions();

        //copy / select-all resolve through the keybind registry (ReadView context) so they honour rebindings and
        //the per-OS primary modifier. Caret nav below stays literal.
        if (TryHandleReadCommand(e))
            return;

        var shift = e.Shift;
        var ctrl = e.Ctrl;
        var isWrapped = TextElement.WrappedLines is not null;

        switch (e.Key)
        {
            case Keys.Left:
                if (!shift && HasSelection)
                    MoveCursor(SelectionStart, false);
                else if (CursorPosition > 0)
                    MoveCursor(ctrl ? FindWordBoundaryLeft(CursorPosition) : StepLeft(CursorPosition), shift);

                e.Handled = true;

                break;

            case Keys.Right:
                if (!shift && HasSelection)
                    MoveCursor(SelectionEnd, false);
                else if (CursorPosition < PlainText.Length)
                    MoveCursor(ctrl ? FindWordBoundaryRight(CursorPosition) : StepRight(CursorPosition), shift);

                e.Handled = true;

                break;

            case Keys.Up when isWrapped:
            {
                var line = GetWrappedLineForPosition(CursorPosition);

                if (line > 0)
                {
                    var lineStart = GetWrappedLineStart(line);
                    var col = CursorPosition - lineStart;
                    var prevLineStart = GetWrappedLineStart(line - 1);
                    var prevLineLen = TextElement.WrappedLines![line - 1].Length;
                    MoveCursor(prevLineStart + Math.Min(col, prevLineLen), shift);
                }

                e.Handled = true;

                break;
            }

            case Keys.Down when isWrapped:
            {
                var lines = TextElement.WrappedLines!;
                var line = GetWrappedLineForPosition(CursorPosition);

                if ((line + 1) < lines.Count)
                {
                    var lineStart = GetWrappedLineStart(line);
                    var col = CursorPosition - lineStart;
                    var nextLineStart = GetWrappedLineStart(line + 1);
                    var nextLineLen = lines[line + 1].Length;
                    MoveCursor(nextLineStart + Math.Min(col, nextLineLen), shift);
                }

                e.Handled = true;

                break;
            }

            case Keys.Home:
                if (isWrapped && !ctrl)
                {
                    var line = GetWrappedLineForPosition(CursorPosition);
                    MoveCursor(GetWrappedLineStart(line), shift);
                } else
                    MoveCursor(0, shift);

                e.Handled = true;

                break;

            case Keys.End:
                if (isWrapped && !ctrl)
                {
                    var line = GetWrappedLineForPosition(CursorPosition);
                    MoveCursor(GetWrappedLineStart(line) + TextElement.WrappedLines![line].Length, shift);
                } else
                    MoveCursor(PlainText.Length, shift);

                e.Handled = true;

                break;
        }
    }

    /// <summary>
    ///     Resolves the read-only view commands (copy, select all) through the keybind registry. Returns true when a command
    ///     was handled, and false otherwise (a copy with no selection too), so that <see cref="OnKeyDown" /> goes on to the
    ///     caret keys. The input dispatcher also calls it for the text that the last left press went to.
    /// </summary>
    internal bool TryHandleReadCommand(KeyDownEvent e)
    {
        switch (Keybinds.Resolve(e, KeybindContext.ReadView))
        {
            case CommandId.Read_SelectAll when PlainText.Length > 0:
                SelectionAnchor = 0;
                CursorPosition = PlainText.Length;
                e.Handled = true;

                return true;

            case CommandId.Read_Copy when CopySelection():
                e.Handled = true;

                return true;

            default:
                return false;
        }
    }

    //the selection to the clipboard, with no colour codes; false with no selection
    private bool CopySelection()
    {
        ClampPositions();

        if (!HasSelection)
            return false;

        Clipboard.SetText(TextRenderer.StripColorCodes(PlainText[SelectionStart..Math.Min(SelectionEnd, PlainText.Length)]));

        return true;
    }
}