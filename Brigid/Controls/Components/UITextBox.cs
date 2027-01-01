#region
using Brigid.Data.Utilities;
using Brigid.Rendering;
using Brigid.Systems.Keybinds;
using Brigid.Utilities;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.Components;

// ReSharper disable once ClassCanBeSealed.Global
public class UITextBox : UIElement
{
    private const int CURSOR_BLINK_MS = 530;
    private const int CURSOR_WIDTH = 1;
    private const long TRIPLE_CLICK_MS = 400;

    private static UITextBox? FocusedTextBox;

    /// <summary>The textbox that currently holds focus, if any. One box holds focus at a time, process-wide.</summary>
    public static UITextBox? CurrentlyFocused => FocusedTextBox;

    private readonly TextElement TextElement = new();
    private string CachedLayoutText = string.Empty;
    private int CachedLayoutWidth;
    private int ClickCount;
    private double CursorTimer;
    private bool CursorVisible;
    private bool Dragging;
    private long LastClickTime;
    private int LastClickPosition = -1;
    private List<int> LineStarts = [0];

    //parallel to LineStarts: entry i is true when line i ends at a soft wrap rather than a newline or the end of
    //the text. Only a soft wrap's boundary spaces are dropped from the line's text — see GetLineText.
    private List<bool> SoftLineEnds = [false];
    private int SelectionAnchor;

    //── single-level undo/redo (one step back, one forward) ──
    private readonly record struct UndoSnapshot(string Text, int Cursor, int Anchor);

    private enum EditKind { None, Typing, Delete, Paste, Newline, Cut, Other }

    private UndoSnapshot? UndoState;
    private UndoSnapshot? RedoState;
    private EditKind LastEditKind = EditKind.None;

    public HorizontalAlignment HorizontalAlignment { get; set; } = HorizontalAlignment.Left;

    /// <summary>
    ///     Where a single-line box puts its text line inside the padded area. <see cref="VerticalAlignment.Top" /> keeps
    ///     the line at <c>PaddingTop</c>, which the prefab text rects are built for; any other value centres it, as
    ///     <see cref="UILabel" /> does. A box taller than one line usually wants it centred. Multi-line boxes always start
    ///     at the top. The default is <see cref="VerticalAlignment.Top" /> on purpose, so the prefab boxes do not move;
    ///     <see cref="UILabel" /> defaults to <see cref="VerticalAlignment.Center" />.
    /// </summary>
    public VerticalAlignment VerticalAlignment { get; set; } = VerticalAlignment.Top;

    /// <summary>
    ///     When true, prevents text input that would add a line past the visible area. Only applies to multiline text boxes.
    ///     Uses the computed line layout to determine whether content fits. A text that is already past the visible area can
    ///     still be edited: a delete, or an edit that adds no line, is not refused (BRIG-100).
    /// </summary>
    public bool ClampToVisibleArea { get; set; }

    /// <summary>
    ///     When true, inline {=x} color codes in the text are parsed and rendered with the specified color. Default true.
    /// </summary>
    public bool ColorCodesEnabled
    {
        get => TextElement.ColorCodesEnabled;
        set => TextElement.ColorCodesEnabled = value;
    }

    public int CursorPosition { get; internal set; }

    /// <summary>
    ///     Background color drawn behind the textbox when focused. Null = no overlay. A themed box draws the theme's
    ///     <see cref="ThemeRoles.InputFocus" /> colour in its place, else no fill on the slot art of an
    ///     <see cref="InputSlotPane" />, else the flat <see cref="DialogPalette.InputFocus" />.
    /// </summary>
    public Color? FocusedBackgroundColor { get; set; }

    /// <summary>The text colour. Setting it clears a role from <see cref="SetForegroundRole" />.</summary>
    public Color ForegroundColor
    {
        get;
        set
        {
            field = value;
            ForegroundRole = null;
        }
    } = LegendColors.Silver;

    //the theme colour role of the text; ForegroundColor is its fallback
    private string? ForegroundRole;

    /// <summary>
    ///     Draws the text in the theme colour of <paramref name="role" />, or in <paramref name="fallback" /> when the box is not
    ///     themed or the theme has no such colour. Use it for a colour that is part of the look, not for one that carries
    ///     meaning.
    ///     Use the one-argument form, which draws the flat value of the role, unless the flat look needs another colour.
    /// </summary>
    public void SetForegroundRole(string role, Color fallback)
    {
        ForegroundColor = fallback;
        ForegroundRole = role;
    }

    /// <summary>Draws the text in the theme colour of <paramref name="role" />, or in the flat value of the role.</summary>
    public void SetForegroundRole(string role) => SetForegroundRole(role, DialogPalette.ForRole(role));

    //the theme is known only at draw time, because a box takes it from its parent
    internal Color DrawnForegroundColor => RoleColor(ForegroundRole, ForegroundColor);

    //the focused fill is part of the look: the theme's focus colour; else none on slot art, which shows its own focus;
    //else the flat focus colour
    protected internal override Color? DrawnBackgroundColor
    {
        get
        {
            if (!IsFocused || FocusedBackgroundColor is null || !IsThemed)
                return BackgroundColor;

            if (TryGetThemeColor(ThemeRoles.InputFocus, out var themed))
                return themed;

            return Parent is InputSlotPane && HasThemePart(ThemeRoles.InputSlot) ? null : DialogPalette.InputFocus;
        }
    }

    public bool IsFocused
    {
        get;

        set
        {
            if (field == value)
            {
                //re-assert the dispatcher bridge on a redundant focus-set: a popup can clear the
                //dispatcher's explicit focus without unfocusing this box (stale-true state), and a
                //transition-only event would leave keyboard routing unrecoverable by click or hotkey
                if (value)
                    TextBoxFocusGained?.Invoke(this);

                return;
            }

            field = value;
            BackgroundColor = value ? FocusedBackgroundColor : null;

            if (value)
            {
                if (FocusedTextBox is not null && (FocusedTextBox != this))
                    FocusedTextBox.IsFocused = false;

                FocusedTextBox = this;
                TextBoxFocusGained?.Invoke(this);
            } else
            {
                if (FocusedTextBox == this)
                    FocusedTextBox = null;

                TextBoxFocusLost?.Invoke(this);
            }
        }
    }

    /// <summary>
    ///     Fired when any UITextBox gains focus via IsFocused becoming true.
    ///     The InputDispatcher subscribes to this to keep keyboard routing in sync.
    /// </summary>
    public static event TextBoxFocusHandler? TextBoxFocusGained;

    /// <summary>
    ///     Fired when any UITextBox loses focus via IsFocused becoming false. The InputDispatcher subscribes to this so
    ///     that it does not keep routing input to a box that no longer has focus.
    /// </summary>
    public static event TextBoxFocusHandler? TextBoxFocusLost;

    public bool IsMasked { get; set; }
    public bool IsMultiLine { get; set; }

    public bool IsReadOnly { get; set; }

    /// <summary>
    ///     When true, Tab key cycles focus to the next sibling UITextBox with IsTabStop=true
    ///     instead of inserting a tab character. The parent panel handles the actual cycling.
    /// </summary>
    public bool IsTabStop { get; set; }
    public bool IsSelectable { get; set; } = true;

    public int MaxLength { get; set; } = 12;

    /// <summary>
    ///     The most characters that a paste makes the text, for a host that checks the length itself and tells the player;
    ///     null for <see cref="MaxLength" />, which cuts the paste. The keys never type past <see cref="MaxLength" />.
    /// </summary>
    public int? PasteMaxLength { get; set; }

    /// <summary>
    ///     A <see cref="PasteMaxLength" /> for a short text: a paste goes in whole, and the host says how much is too long. A
    ///     longer paste is cut here, and <see cref="IsPasteFull" /> tells it.
    /// </summary>
    public const int WHOLE_PASTE = 2000;

    /// <summary>True when the text has the length at which a paste is cut, so more of the paste can be gone.</summary>
    public bool IsPasteFull => PasteMaxLength is { } max && (Text.Length >= max - 1);

    /// <summary>
    ///     When true, the box takes only the digits 0 to 9: a typed character that is not a digit does nothing, and a paste
    ///     keeps only its digits. Text that code sets is not filtered.
    /// </summary>
    public bool DigitsOnly { get; set; }

    /// <summary>
    ///     Non-editable prefix rendered before the editable text (e.g. "Name: " for chat). Not included in <see cref="Text" />
    ///     and cannot be deleted by the user.
    /// </summary>
    public string Prefix { get; set; } = string.Empty;

    public int ScrollOffset { get; set; }

    //horizontal pixel scroll for single-line boxes: keeps the caret in view when the text is wider than the box,
    //instead of hard-rejecting characters that would overflow the visible width (which silently dropped pasted tails).
    private int HScrollOffset;

    public string Text { get; set; } = string.Empty;

    /// <summary>
    ///     Explicit glyph pixel size, or null for the default. Changing it resets the layout cache: line breaks, caret
    ///     pixel positions and hit-testing are all measured at this size.
    /// </summary>
    public int? FontSize
    {
        get => TextElement.FontSize;

        set
        {
            if (TextElement.FontSize == value)
                return;

            TextElement.FontSize = value;
            InvalidateLayout();
        }
    }

    //the element's size and spacing reach every draw through here. Repeating the pair at each call site is what let
    //UILabel's equivalents get missed; one helper means there is nothing left to forget.
    private void DrawRun(SpriteBatch spriteBatch, Vector2 position, string text, Color color)
        => DrawTextClipped(
            spriteBatch,
            position,
            text,
            color,
            ColorCodesEnabled,
            size: FontSize,
            characterSpacing: TextElement.CharacterSpacing);

    //the color of the text that starts at index: a line and the text after a selection are drawn on their own, so each
    //starts with the last {=x} code before it. A masked box draws stars, with no code.
    internal Color ColorAt(int index)
        => ColorCodesEnabled && !IsMasked ? TextRenderer.ColorAt(Text, index, DrawnForegroundColor) : DrawnForegroundColor;

    internal Color LineColor(int line) => ColorAt(LineStarts[line]);

    //force ComputeLineLayout to re-run: it early-outs on unchanged width+text, and neither changes when only the
    //glyph metrics do
    private void InvalidateLayout() => CachedLayoutWidth = -1;

    public static bool IsAnyFocused
    {
        get
        {
            if (FocusedTextBox is null)
                return false;

            //verify the focused text box is still effectively visible
            //(its own visible flag and all ancestors are visible)
            if (!FocusedTextBox.IsEffectivelyVisible)
            {
                FocusedTextBox.IsFocused = false;

                return false;
            }

            return true;
        }
    }

    private int FirstVisibleLine => ScrollOffset / TextRenderer.CHAR_HEIGHT;

    /// <summary>
    ///     Number of laid-out lines in the current text (multiline only; 1 when empty).
    /// </summary>
    public int LineCount => LineStarts.Count;

    public bool HasSelection => IsSelectable && (SelectionAnchor != CursorPosition);

    public string SelectedText => HasSelection ? Text[SelectionStart..Math.Min(SelectionEnd, Text.Length)] : string.Empty;

    public int SelectionEnd => Math.Max(SelectionAnchor, CursorPosition);
    public int SelectionLength => SelectionEnd - SelectionStart;

    public int SelectionStart => Math.Min(SelectionAnchor, CursorPosition);

    public int VisibleLineCount => (Height - PaddingTop - PaddingBottom) / TextRenderer.CHAR_HEIGHT;

    public UITextBox()
    {
        PaddingLeft = 2;
        PaddingRight = 2;
        PaddingTop = 2;
        PaddingBottom = 2;
    }

    /// <summary>
    ///     Ensures cursor and anchor are within valid range after external Text changes.
    /// </summary>
    private void ClampPositions()
    {
        var len = Text.Length;

        if (CursorPosition > len)
            CursorPosition = len;

        if (SelectionAnchor > len)
            SelectionAnchor = len;
    }

    private void ComputeLineLayout()
    {
        var innerWidth = Width - PaddingLeft - PaddingRight;

        if ((innerWidth == CachedLayoutWidth) && (Text == CachedLayoutText))
            return;

        CachedLayoutWidth = innerWidth;
        CachedLayoutText = Text;
        LineStarts = [0];
        SoftLineEnds = [false];

        if (string.IsNullOrEmpty(Text) || (innerWidth <= 0))
            return;

        var pos = 0;

        while (pos <= Text.Length)
        {
            var nlIndex = Text.IndexOf('\n', pos);
            var paraEnd = nlIndex < 0 ? Text.Length : nlIndex;
            var para = Text[pos..paraEnd];

            if (para.Length == 0)
            {
                pos = paraEnd + 1;

                if ((nlIndex >= 0) && (pos <= Text.Length))
                    StartLine(pos, false);

                continue;
            }

            var paraOffset = pos;
            var remaining = para;

            while (remaining.Length > 0)
            {
                var lineEnd = TextRenderer.FindLineBreak(remaining, innerWidth, ColorCodesEnabled, FontSize, TextElement.CharacterSpacing);
                var consumed = lineEnd;

                while ((consumed < remaining.Length) && (remaining[consumed] == ' '))
                    consumed++;

                remaining = remaining[consumed..];
                paraOffset += consumed;

                if (remaining.Length > 0)
                    StartLine(paraOffset, true);
            }

            pos = paraEnd + 1;

            if ((nlIndex >= 0) && (pos <= Text.Length))
                StartLine(pos, false);
        }

        //ensure trailing \n produces a final empty line
        if ((Text.Length > 0) && (Text[^1] == '\n') && (LineStarts[^1] != Text.Length))
            StartLine(Text.Length, false);

        //opens a new line at start, recording how the line it displaces ended
        void StartLine(int start, bool previousEndedSoft)
        {
            SoftLineEnds[^1] = previousEndedSoft;
            LineStarts.Add(start);
            SoftLineEnds.Add(false);
        }
    }

    public void ClearSelection() => SelectionAnchor = CursorPosition;

    /// <summary>
    ///     Records the pre-edit state for single-level undo, for a mutation that cannot be rejected (delete/backspace/cut).
    ///     The current text is the pre-edit state since this is called before mutating. See <see cref="CommitUndo" />.
    /// </summary>
    private void RecordUndo(EditKind kind) => CommitUndo(kind, new UndoSnapshot(Text, CursorPosition, SelectionAnchor));

    /// <summary>
    ///     Commits <paramref name="preEdit" /> as the undo point for an edit that stuck. Contiguous same-kind runs (typing
    ///     after typing, delete after delete) coalesce so one undo reverts the whole burst rather than one keystroke; any
    ///     other edit, or a caret move (see <see cref="MoveCursor" />), starts a fresh group. Additive handlers capture the
    ///     snapshot up front and only call this once the edit is known to fit, so a rejected overflow never touches undo.
    /// </summary>
    private void CommitUndo(EditKind kind, UndoSnapshot preEdit)
    {
        var groupable = kind is EditKind.Typing or EditKind.Delete;

        if (!(groupable && (kind == LastEditKind) && (UndoState is not null)))
            UndoState = preEdit;

        RedoState = null;
        LastEditKind = kind;
    }

    private void RestoreSnapshot(UndoSnapshot s)
    {
        Text = s.Text;
        CursorPosition = Math.Min(s.Cursor, Text.Length);
        SelectionAnchor = Math.Min(s.Anchor, Text.Length);
        ResetCursor();

        if (IsMultiLine)
        {
            //invalidate the cached layout so Update recomputes line starts for the restored text
            InvalidateLayout();
            EnsureCursorVisible();
        }
    }

    /// <summary>
    ///     Drops the single undo/redo slot. Call after a programmatic <see cref="Text" /> replacement (e.g. clearing the box
    ///     or swapping in message history) so a later Ctrl+Z can't resurrect content the user did not type.
    /// </summary>
    public void ResetUndoHistory()
    {
        UndoState = null;
        RedoState = null;
        LastEditKind = EditKind.None;
    }

    //the selection as the clipboard takes it: stars for a masked box, the text with no colour codes for a box that draws
    //them as colour, and the text as typed for a box that shows them as text (a Diary note)
    private string ClipboardText()
        => IsMasked ? new string('*', SelectionLength) : ColorCodesEnabled ? TextRenderer.StripColorCodes(SelectedText) : SelectedText;

    /// <summary>
    ///     Gives the box a new <paramref name="text" /> that the player did not type: the cursor at the start (or at the end),
    ///     no selection, no scroll, and no undo to the text before it. A box that a new prompt or paper uses again starts
    ///     with this, so the last text cannot come back and a kept selection does not take the first typed character.
    /// </summary>
    public void ResetText(string text = "", bool cursorAtEnd = false)
    {
        Text = text;
        CursorPosition = cursorAtEnd ? text.Length : 0;
        ClearSelection();
        ScrollOffset = 0;
        ResetUndoHistory();
    }

    /// <summary>
    ///     A key that the focused box does not take, and that goes on to its parent and the screen: true passes the key.
    ///     Null (the default) takes every key, as a focused box does. Give it only keys that the box cannot type.
    /// </summary>
    public Func<KeyDownEvent, bool>? PassesKey { get; set; }

    /// <summary>
    ///     Takes a text that the player typed in another field (a HUD switch moves a prompt): the rules of a paste, digits
    ///     only in a digits box and no more than <see cref="MaxLength" />, with the cursor at its end.
    /// </summary>
    internal void TakeTypedText(string text)
    {
        text = AllowedCharacters(text);
        ResetText(TextCut.To(text, MaxLength), cursorAtEnd: true);
    }

    //a digits box takes only the digits of a text that it is given
    private string AllowedCharacters(string text) => DigitsOnly ? string.Concat(text.Where(char.IsAsciiDigit)) : text;

    /// <summary>Reverts the most recent edit group (single level). A second consecutive undo is inert.</summary>
    public void Undo()
    {
        if (UndoState is not { } s)
            return;

        RedoState = new UndoSnapshot(Text, CursorPosition, SelectionAnchor);
        RestoreSnapshot(s);
        UndoState = null;
        LastEditKind = EditKind.Other;
    }

    /// <summary>Re-applies the edit reverted by the last <see cref="Undo" />; only valid immediately after an undo.</summary>
    public void Redo()
    {
        if (RedoState is not { } s)
            return;

        UndoState = new UndoSnapshot(Text, CursorPosition, SelectionAnchor);
        RestoreSnapshot(s);
        RedoState = null;
        LastEditKind = EditKind.Other;
    }

    private void DeleteSelection()
    {
        if (!HasSelection)
            return;

        var start = SelectionStart;
        var length = Math.Min(SelectionLength, Text.Length - start);

        Text = Text.Remove(start, length);
        CursorPosition = start;
        SelectionAnchor = start;
    }

    public override void Draw(SpriteBatch spriteBatch)
    {
        if (!Visible)
            return;

        base.Draw(spriteBatch);

        if (IsMultiLine)
            DrawMultiLine(spriteBatch);
        else
            DrawSingleLine(spriteBatch);
    }

    private void DrawMultiLine(SpriteBatch spriteBatch)
    {
        var sx = ScreenX;
        var sy = ScreenY;
        var textX = sx + PaddingLeft;
        var textY = sy + PaddingTop;
        var firstLine = FirstVisibleLine;
        var visibleCount = VisibleLineCount;
        var lastLine = Math.Min(firstLine + visibleCount, LineStarts.Count);
        var selStart = SnapSelectionBoundary(SelectionStart);
        var selEnd = SelectionEnd;

        for (var i = firstLine; i < lastLine; i++)
        {
            var lineText = GetLineText(i);
            var lineY = textY + (i - firstLine) * TextRenderer.CHAR_HEIGHT;
            var lineStartIdx = LineStarts[i];
            var lineEndIdx = lineStartIdx + lineText.Length;

            if (HasSelection && (selStart < lineEndIdx) && (selEnd > lineStartIdx) && (lineText.Length > 0))
            {
                var hlStart = Math.Max(selStart, lineStartIdx) - lineStartIdx;
                var hlEnd = Math.Min(selEnd, lineEndIdx) - lineStartIdx;

                //pre-selection segment
                if (hlStart > 0)
                    DrawRun(spriteBatch, new Vector2(textX, lineY), lineText[..hlStart], LineColor(i));

                //selection segment: white rect + black text
                var hlX = textX + (hlStart > 0 ? TextElement.Measure(lineText[..hlStart]) : 0);
                var hlText = lineText[hlStart..hlEnd];
                var hlWidth = TextElement.Measure(hlText);

                DrawRectClipped(spriteBatch, new Rectangle(hlX, lineY, hlWidth, TextRenderer.CHAR_HEIGHT), Color.White);
                DrawRun(spriteBatch, new Vector2(hlX, lineY), hlText, Color.Black);

                //post-selection segment
                if (hlEnd < lineText.Length)
                {
                    var postX = hlX + hlWidth;
                    DrawRun(spriteBatch, new Vector2(postX, lineY), lineText[hlEnd..], ColorAt(lineStartIdx + hlEnd));
                }
            } else if (lineText.Length > 0)
                DrawRun(spriteBatch, new Vector2(textX, lineY), lineText, LineColor(i));
        }

        if (!IsFocused || !CursorVisible || IsReadOnly)
            return;

        var cursorLine = GetLineForPosition(CursorPosition);

        if ((cursorLine >= firstLine) && (cursorLine < lastLine))
        {
            var cLineText = GetLineText(cursorLine);
            var colOffset = Math.Min(CursorPosition - LineStarts[cursorLine], cLineText.Length);
            var cursorX = textX + (colOffset > 0 ? TextElement.Measure(cLineText[..colOffset]) : 0);
            var cursorY = textY + (cursorLine - firstLine) * TextRenderer.CHAR_HEIGHT;

            DrawRectClipped(
                spriteBatch,
                new Rectangle(
                    cursorX,
                    cursorY,
                    CURSOR_WIDTH,
                    TextRenderer.CHAR_HEIGHT),
                DrawnForegroundColor);
        }
    }

    private void DrawSingleLine(SpriteBatch spriteBatch)
    {
        var displayText = IsMasked ? new string('*', Text.Length) : Text;
        var sx = ScreenX;
        var sy = ScreenY;
        var innerY = sy + PaddingTop;
        var textHeight = Height - PaddingTop - PaddingBottom;

        var textY = VerticalAlignment == VerticalAlignment.Top
            ? innerY
            : innerY + Math.Max(0, (textHeight - TextRenderer.CHAR_HEIGHT) / 2);

        //prefix offset — non-editable text rendered before editable content
        var prefixWidth = 0;

        if ((Prefix.Length > 0) && IsFocused)
        {
            prefixWidth = TextElement.Measure(Prefix);
            DrawRun(spriteBatch, new Vector2(sx + PaddingLeft, textY), Prefix, DrawnForegroundColor);
        }

        //when focused, scroll horizontally so the caret stays visible; unfocused boxes render from the start (or via
        //the alignment branch below), matching prior behavior.
        var availableWidth = Width - PaddingLeft - PaddingRight - prefixWidth;

        if (IsFocused)
            UpdateHorizontalScroll(displayText, availableWidth);
        else
            HScrollOffset = 0;

        var textStartX = sx + PaddingLeft + prefixWidth - HScrollOffset;

        if (HasSelection && (displayText.Length > 0))
        {
            var selStart = SnapSelectionBoundary(Math.Min(SelectionStart, displayText.Length));
            var selEnd = Math.Min(SelectionEnd, displayText.Length);

            //pre-selection segment
            if (selStart > 0)
                DrawRun(spriteBatch, new Vector2(textStartX, textY), displayText[..selStart], DrawnForegroundColor);

            //selection segment: white rect + black text
            var selStartX = textStartX + (selStart > 0 ? TextElement.Measure(displayText[..selStart]) : 0);
            var selText = displayText[selStart..selEnd];
            var selWidth = TextElement.Measure(selText);

            DrawRectClipped(spriteBatch, new Rectangle(selStartX, textY, selWidth, TextRenderer.CHAR_HEIGHT), Color.White);
            DrawRun(spriteBatch, new Vector2(selStartX, textY), selText, Color.Black);

            //post-selection segment
            if (selEnd < displayText.Length)
            {
                var postX = selStartX + selWidth;
                DrawRun(spriteBatch, new Vector2(postX, textY), displayText[selEnd..], ColorAt(selEnd));
            }
        } else
        {
            TextElement.Update(displayText, DrawnForegroundColor);

            if ((HorizontalAlignment != HorizontalAlignment.Left) && !IsFocused)
            {
                var alignBounds = new Rectangle(
                    sx + PaddingLeft,
                    innerY,
                    Width - PaddingLeft - PaddingRight,
                    textHeight);

                var alignX = HorizontalAlignment switch
                {
                    HorizontalAlignment.Center => alignBounds.X + (alignBounds.Width - TextElement.Width) / 2,
                    HorizontalAlignment.Right  => alignBounds.X + alignBounds.Width - TextElement.Width,
                    _                    => alignBounds.X
                };

                //textY, not a second centring formula: the text must not move up or down when the box gets focus
                DrawRun(spriteBatch, new Vector2(alignX, textY), displayText, DrawnForegroundColor);
            } else
                DrawRun(spriteBatch, new Vector2(textStartX, textY), displayText, DrawnForegroundColor);
        }

        if (!IsFocused || !CursorVisible || IsReadOnly)
            return;

        var cursorX = textStartX;
        var clampedPos = Math.Min(CursorPosition, displayText.Length);

        if (clampedPos > 0)
            cursorX += TextElement.Measure(displayText[..clampedPos]);

        DrawRectClipped(
            spriteBatch,
            new Rectangle(
                cursorX,
                textY,
                CURSOR_WIDTH,
                TextRenderer.CHAR_HEIGHT),
            DrawnForegroundColor);
    }

    /// <summary>
    ///     Nudges <see cref="HScrollOffset" /> so the caret stays within the visible width of a single-line box. Only
    ///     scrolls when the caret would fall outside the window, so a stable view is kept while editing mid-text; clamps
    ///     back to 0 whenever the whole text fits.
    /// </summary>
    private void UpdateHorizontalScroll(string displayText, int availableWidth)
    {
        if (availableWidth <= 0)
        {
            HScrollOffset = 0;

            return;
        }

        var clampedPos = Math.Min(CursorPosition, displayText.Length);
        var caretPixel = clampedPos > 0 ? TextElement.Measure(displayText[..clampedPos]) : 0;

        if (caretPixel < HScrollOffset)
            HScrollOffset = caretPixel;
        else if (caretPixel > (HScrollOffset + availableWidth - CURSOR_WIDTH))
            HScrollOffset = caretPixel - availableWidth + CURSOR_WIDTH;

        //never scroll past the end or leave a gap once the text fits within the box
        var maxOffset = Math.Max(0, TextElement.Measure(displayText) - availableWidth + CURSOR_WIDTH);
        HScrollOffset = Math.Clamp(HScrollOffset, 0, maxOffset);
    }

    private void EnsureCursorVisible()
    {
        var cursorLine = GetLineForPosition(CursorPosition);
        var firstVisible = FirstVisibleLine;
        var visibleCount = VisibleLineCount;

        if (visibleCount <= 0)
            return;

        if (cursorLine < firstVisible)
            ScrollOffset = cursorLine * TextRenderer.CHAR_HEIGHT;
        else if (cursorLine >= (firstVisible + visibleCount))
            ScrollOffset = (cursorLine - visibleCount + 1) * TextRenderer.CHAR_HEIGHT;
    }

    /// <summary>
    ///     Forces a layout recompute and returns true if the edit just made leaves more lines than the box shows and more
    ///     lines than <paramref name="linesBefore" />. A stored text that is already past the visible area (one saved before
    ///     the wrap width changed, BRIG-100) can still be edited: a delete, or an edit that adds no line, is not refused.
    ///     Only meaningful when both <see cref="ClampToVisibleArea" /> and <see cref="IsMultiLine" /> are true.
    /// </summary>
    private bool AddsLinePastVisibleArea(int linesBefore)
    {
        var lines = RecountLines();

        return (lines > VisibleLineCount) && (lines > linesBefore);
    }

    //the wrapped line count of the text. Unlike LineCount, it does not trust the cached layout, which keys only on the
    //text and the width: it lays the text out again
    private int RecountLines()
    {
        InvalidateLayout();
        ComputeLineLayout();

        return LineStarts.Count;
    }

    private int FindWordBoundaryLeft(int from)
    {
        if (from <= 0)
            return 0;

        var i = from - 1;

        while ((i > 0) && (Text[i] == ' '))
            i--;

        while ((i > 0) && (Text[i - 1] != ' '))
            i--;

        return SnapPastColorCode(i);
    }

    private int FindWordBoundaryRight(int from)
    {
        if (from >= Text.Length)
            return Text.Length;

        var i = from;

        while ((i < Text.Length) && (Text[i] != ' '))
            i++;

        while ((i < Text.Length) && (Text[i] == ' '))
            i++;

        return SnapPastColorCode(i);
    }

    /// <summary>
    ///     If position lands inside a {=x} color code, snap forward past it.
    ///     Returns position unchanged if not inside a color code.
    /// </summary>
    private int SnapPastColorCode(int position)
    {
        if (!ColorCodesEnabled || (position <= 0) || (position >= Text.Length))
            return position;

        //at index 2 of a 3-char {=x} code (position - 2 is the '{')
        if ((position >= 2) && TextRenderer.IsColorCode(Text, position - 2))
            return Math.Min(position + 1, Text.Length);

        //at index 1 of a 3-char {=x} code (position - 1 is the '{')
        if (((position + 1) < Text.Length) && TextRenderer.IsColorCode(Text, position - 1))
            return Math.Min(position + 2, Text.Length);

        return position;
    }

    /// <summary>
    ///     Snaps a selection boundary to not split a color code. If position lands inside
    ///     a {=x} code, adjusts it to the start of the code (for segment splitting).
    /// </summary>
    private int SnapSelectionBoundary(int position)
    {
        if (!ColorCodesEnabled || (position <= 0) || (position >= Text.Length))
            return position;

        //at index 2 of a 3-char {=x} code
        if ((position >= 2) && TextRenderer.IsColorCode(Text, position - 2))
            return position - 2;

        //at index 1 of a 3-char {=x} code
        if (((position + 1) < Text.Length) && TextRenderer.IsColorCode(Text, position - 1))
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

        //if the character before us is the end of a color code, skip the whole code
        if (ColorCodesEnabled && (position >= 3) && TextRenderer.IsColorCode(Text, position - 3))
            return position - 3;

        //a surrogate pair (an emoji) is one character: a step never leaves half of it
        if ((position >= 2) && char.IsSurrogatePair(Text[position - 2], Text[position - 1]))
            return position - 2;

        return position - 1;
    }

    /// <summary>
    ///     Moves position right, skipping entirely over any {=x} color code.
    /// </summary>
    private int StepRight(int position)
    {
        if (position >= Text.Length)
            return Text.Length;

        //if we're at the start of a color code, skip the whole code
        if (ColorCodesEnabled && TextRenderer.IsColorCode(Text, position))
            return Math.Min(position + 3, Text.Length);

        if ((position + 1 < Text.Length) && char.IsSurrogatePair(Text[position], Text[position + 1]))
            return position + 2;

        return position + 1;
    }

    //how many chars of text fit in place of the selection, under MaxLength; a cut never keeps the first half of an emoji
    private int FitInPlaceOfSelection(string text)
    {
        var fits = Math.Min(text.Length, MaxLength - Text.Length + (SelectionEnd - SelectionStart));

        if ((fits > 0) && (fits < text.Length) && char.IsHighSurrogate(text[fits - 1]))
            fits--;

        return Math.Max(fits, 0);
    }

    //a position between the two halves of a surrogate pair (an emoji) moves past the pair, so no edit keeps half of it
    private int SnapPastSurrogatePair(int position)
        => (position > 0) && (position < Text.Length) && char.IsSurrogatePair(Text[position - 1], Text[position]) ? position + 1 : position;

    private int GetLineForPosition(int position)
    {
        for (var i = LineStarts.Count - 1; i >= 0; i--)
            if (position >= LineStarts[i])
                return i;

        return 0;
    }

    private string GetLineText(int lineIndex)
    {
        if ((lineIndex < 0) || (lineIndex >= LineStarts.Count))
            return string.Empty;

        var start = LineStarts[lineIndex];
        int end;

        if ((lineIndex + 1) < LineStarts.Count)
        {
            end = LineStarts[lineIndex + 1];

            if ((end > start) && (end <= Text.Length) && (Text[end - 1] == '\n'))
                end--;
        } else
            end = Text.Length;

        //drop only a soft wrap's boundary spaces: the wrapper consumed them into this line's range, but they belong
        //to the break, not the text. A hard line's authored trailing spaces stay, so the caret can sit after them —
        //display, End, Up/Down and hit-testing all agree on where the line ends.
        if (SoftLineEnds[lineIndex])
            while ((end > start) && (Text[end - 1] == ' '))
                end--;

        return Text[start..end];
    }

    private void HandleBackspace()
    {
        if (!HasSelection && (CursorPosition <= 0))
            return;

        RecordUndo(EditKind.Delete);

        if (HasSelection)
            DeleteSelection();
        else if (CursorPosition > 0)
        {
            //delete the entire color code atomically if the cursor is right after one
            var stepPos = StepLeft(CursorPosition);
            var deleteCount = CursorPosition - stepPos;
            Text = Text.Remove(stepPos, deleteCount);
            CursorPosition = stepPos;
            SelectionAnchor = stepPos;
        }

        ResetCursor();
    }

    private int HitTestCursorPosition(int localX)
    {
        //offset by prefix width when focused
        if ((Prefix.Length > 0) && IsFocused)
            localX -= TextElement.Measure(Prefix);

        //account for horizontal scroll so clicks map to the actual character under the cursor
        if (IsFocused)
            localX += HScrollOffset;

        if ((Text.Length == 0) || (localX <= 0))
            return 0;

        var displayText = IsMasked ? new string('*', Text.Length) : Text;

        return TextElement.IndexAtX(displayText, localX);
    }

    private int HitTestCursorPosition(int targetPixelX, string lineText)
        => TextElement.IndexAtX(lineText, targetPixelX);

    private int HitTestMultiLine(int mouseX, int mouseY)
    {
        var localY = mouseY - ScreenY - PaddingTop;
        var clickLine = FirstVisibleLine + localY / TextRenderer.CHAR_HEIGHT;
        clickLine = Math.Clamp(clickLine, 0, LineStarts.Count - 1);
        var lineText = GetLineText(clickLine);
        var localX = mouseX - ScreenX - PaddingLeft;
        var colInLine = HitTestCursorPosition(localX, lineText);

        return LineStarts[clickLine] + colInLine;
    }

    private int HitTestFromScreenPos(int screenX, int screenY)
    {
        var position = IsMultiLine ? HitTestMultiLine(screenX, screenY) : HitTestCursorPosition(screenX - ScreenX - PaddingLeft);

        //a masked box measures one '*' for each char, so a click can land between the two halves of an emoji
        return SnapPastSurrogatePair(position);
    }

    /// <summary>
    ///     Moves the cursor to a new position. When extendSelection is false, the selection anchor follows the cursor (no
    ///     selection). When true, the anchor stays put so the selection grows or shrinks.
    /// </summary>
    private void MoveCursor(int newPosition, bool extendSelection)
    {
        //if starting a new selection, pin the anchor at the current position
        if (extendSelection && !HasSelection)
            SelectionAnchor = CursorPosition;

        CursorPosition = Math.Clamp(SnapPastColorCode(newPosition), 0, Text.Length);

        //when not extending, collapse selection by syncing anchor to new cursor position
        if (!extendSelection)
            SelectionAnchor = CursorPosition;

        //caret navigation ends the current typing/delete run so the next keystroke snapshots afresh
        LastEditKind = EditKind.Other;
        ResetCursor();
    }

    public event TextBoxFocusHandler? OnFocused;

    /// <summary>
    ///     A press of Up (1) or Down (-1) in a box of one line, after the caret moved to the start or the end. Not a repeat:
    ///     the press of a held key can be the one that gave the box its focus.
    /// </summary>
    public event Action<int>? LineKeyPressed;

    /// <summary>
    ///     Removes the line breaks from pasted text for a single-line box. For a multi-line box, changes each \r\n and each
    ///     lone \r to the one \n that Enter inserts.
    /// </summary>
    internal static string NormalizeLineBreaks(string text, bool isMultiLine)
        => isMultiLine
            ? text.Replace("\r\n", "\n").Replace('\r', '\n')
            : text.Replace("\r", "").Replace("\n", "");

    private void HandlePaste()
    {
        var clipText = Clipboard.GetText();

        if (string.IsNullOrEmpty(clipText))
            return;

        clipText = NormalizeLineBreaks(clipText, IsMultiLine);

        clipText = AllowedCharacters(clipText);

        //re-check after stripping — a newline-only clipboard becomes empty and must not record a no-op undo
        if (clipText.Length == 0)
            return;

        //capture pre-edit state once; commit it to undo only if the edit sticks (a rejected overflow never touches undo)
        var preEdit = new UndoSnapshot(Text, CursorPosition, SelectionAnchor);
        var linesBefore = ClampToVisibleArea && IsMultiLine ? RecountLines() : 0;

        //truncate to maxlength with the room of the selection; the cut keeps a surrogate pair whole. A paste that inserts
        //nothing (an emoji with room for one char) keeps the selection
        clipText = TextCut.To(clipText, Math.Max((PasteMaxLength ?? MaxLength) - Text.Length + SelectionLength, 0));

        if (clipText.Length == 0)
            return;

        if (HasSelection)
            DeleteSelection();

        var insertPos = CursorPosition;
        Text = Text.Insert(insertPos, clipText);
        CursorPosition = insertPos + clipText.Length;
        SelectionAnchor = CursorPosition;
        ResetCursor();

        //single-line boxes scroll horizontally rather than reject overflow; only multiline clamp-to-area reverts here
        if (ClampToVisibleArea && IsMultiLine && AddsLinePastVisibleArea(linesBefore))
        {
            //rejected — restore pre-edit state; undo was never committed, so nothing to roll back
            RestoreSnapshot(preEdit);

            return;
        }

        CommitUndo(EditKind.Paste, preEdit);
    }

    /// <summary>
    ///     Inserts a newline at the caret (replacing any selection), honoring MaxLength and ClampToVisibleArea.
    ///     Multiline only; reached from both the Enter key and any '\r'/'\n' text-input event.
    /// </summary>
    private void InsertNewline()
    {
        //nothing to do if the box is full and there is no selection to replace
        if (!HasSelection && (Text.Length >= MaxLength))
            return;

        //capture pre-edit state once; commit it to undo only if the edit sticks (a rejected overflow never touches undo)
        var preEdit = new UndoSnapshot(Text, CursorPosition, SelectionAnchor);
        var linesBefore = ClampToVisibleArea && IsMultiLine ? RecountLines() : 0;

        if (HasSelection)
            DeleteSelection();

        if (Text.Length < MaxLength)
        {
            var nlInsertPos = CursorPosition;
            Text = Text.Insert(nlInsertPos, "\n");
            CursorPosition = nlInsertPos + 1;
            SelectionAnchor = CursorPosition;
            ResetCursor();
        }

        if (ClampToVisibleArea && AddsLinePastVisibleArea(linesBefore))
        {
            //rejected — restore pre-edit state (also re-runs EnsureCursorVisible); undo was never committed
            RestoreSnapshot(preEdit);

            return;
        }

        CommitUndo(EditKind.Newline, preEdit);
        EnsureCursorVisible();
    }

    /// <summary>
    ///     Moves the caret to the start of the current visual line (start of text when single-line).
    /// </summary>
    private void MoveToLineStart(bool extendSelection)
    {
        if (IsMultiLine)
        {
            var line = GetLineForPosition(CursorPosition);
            MoveCursor(LineStarts[line], extendSelection);
        } else
            MoveCursor(0, extendSelection);
    }

    /// <summary>
    ///     Moves the caret to the end of the current visual line (end of text when single-line).
    /// </summary>
    private void MoveToLineEnd(bool extendSelection)
    {
        if (IsMultiLine)
        {
            var line = GetLineForPosition(CursorPosition);
            MoveCursor(LineStarts[line] + GetLineText(line).Length, extendSelection);
        } else
            MoveCursor(Text.Length, extendSelection);
    }

    private void ResetCursor()
    {
        CursorVisible = true;
        CursorTimer = 0;
    }

    public override void ResetInteractionState()
    {
        Dragging = false;

        if (IsFocused)
            IsFocused = false;
    }

    public void SelectAll()
    {
        if (!IsSelectable || (Text.Length == 0))
            return;

        SelectionAnchor = 0;
        CursorPosition = Text.Length;

        //selecting all ends the current typing/delete run so a following edit is its own undo unit
        //(mouse-based selection is already covered by OnMouseDown; this guards the Select All command path)
        LastEditKind = EditKind.Other;
    }

    public override void Update(GameTime gameTime)
    {
        if (!Visible || !Enabled)
            return;

        //clamp positions in case text was changed externally
        ClampPositions();

        if (IsMultiLine)
            ComputeLineLayout();

        if (IsFocused)
            UpdateCursorBlink(gameTime);
    }

    //── event handlers ──

    public override void OnMouseDown(MouseDownEvent e)
    {
        if (e.Button != MouseButton.Left)
            return;

        var clickPos = HitTestFromScreenPos(e.ScreenX, e.ScreenY);

        if (e.Shift && IsFocused && IsSelectable)

            //shift+click extends selection to the click position
            CursorPosition = clickPos;
        else
        {
            CursorPosition = clickPos;
            SelectionAnchor = clickPos;
        }

        Dragging = true;

        //establishing a caret/selection by mouse ends the current typing/delete run
        LastEditKind = EditKind.Other;
        ResetCursor();

        //always set: on a box that is already focused, the setter links it to the dispatcher again, so a click recovers a
        //box whose explicit focus a popup took
        var wasFocused = IsFocused;
        IsFocused = true;

        if (!wasFocused)
            OnFocused?.Invoke(this);

        e.Handled = true;
    }

    public override void OnClick(ClickEvent e)
    {
        if (e.Button != MouseButton.Left)
            return;

        var clickPos = HitTestFromScreenPos(e.ScreenX, e.ScreenY);
        var now = Environment.TickCount64;

        //track click count for triple-click detection
        if (((now - LastClickTime) < TRIPLE_CLICK_MS) && (clickPos == LastClickPosition))
            ClickCount++;
        else
            ClickCount = 1;

        LastClickTime = now;
        LastClickPosition = clickPos;

        //triple-click: select line (multiline) or select all (single-line)
        if (ClickCount >= 3)
        {
            if (IsMultiLine)
            {
                var line = GetLineForPosition(clickPos);
                SelectionAnchor = LineStarts[line];
                var lineText = GetLineText(line);
                CursorPosition = LineStarts[line] + lineText.Length;
            } else
                SelectAll();

            ClickCount = 0;
            e.Handled = true;
        }
    }

    public override void OnDoubleClick(DoubleClickEvent e)
    {
        if (e.Button != MouseButton.Left)
            return;

        var clickPos = HitTestFromScreenPos(e.ScreenX, e.ScreenY);
        SelectionAnchor = FindWordBoundaryLeft(clickPos);
        CursorPosition = FindWordBoundaryRight(clickPos);

        //bump click count so the next click within the window triggers triple-click
        ClickCount = 2;
        e.Handled = true;
    }

    public override void OnMouseMove(MouseMoveEvent e)
    {
        if (!Dragging || !IsSelectable)
            return;

        var dragPos = HitTestFromScreenPos(e.ScreenX, e.ScreenY);

        if (dragPos != CursorPosition)
        {
            CursorPosition = dragPos;
            ResetCursor();
        }
    }

    public override void OnMouseUp(MouseUpEvent e)
    {
        if (e.Button == MouseButton.Left)
            Dragging = false;
    }

    public override void OnMouseScroll(MouseScrollEvent e)
    {
        if (!IsMultiLine || !IsFocused)
            return;

        var maxScroll = Math.Max(0, (LineStarts.Count - VisibleLineCount) * TextRenderer.CHAR_HEIGHT);
        ScrollOffset = Math.Clamp(ScrollOffset - e.Delta * TextRenderer.CHAR_HEIGHT, 0, maxScroll);
        e.Handled = true;
    }

    public override void OnKeyDown(KeyDownEvent e)
    {
        if (!IsFocused || !Enabled || (PassesKey?.Invoke(e) == true))
            return;

        //Update skips a hidden box, so text cleared while the box was hidden can leave the cursor past the end
        ClampPositions();

        //clipboard / undo-redo / select-all / line start-end resolve through the keybind registry so they honour
        //rebindings and the per-OS primary modifier (Ctrl on Windows/Linux, Cmd on macOS). Pure caret nav and
        //text mutation below stay literal — they are not rebindable commands.
        if (TryHandleEditorCommand(e))
        {
            if (IsMultiLine)
                EnsureCursorVisible();

            return;
        }

        var shift = e.Shift;
        var ctrl = e.Ctrl;

        switch (e.Key)
        {
            //── navigation ──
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
                else if (CursorPosition < Text.Length)
                    MoveCursor(ctrl ? FindWordBoundaryRight(CursorPosition) : StepRight(CursorPosition), shift);

                e.Handled = true;

                break;

            case Keys.Up:
                if (IsMultiLine)
                {
                    var cursorLine = GetLineForPosition(CursorPosition);

                    if (cursorLine > 0)
                    {
                        var colOffset = CursorPosition - LineStarts[cursorLine];
                        var currentLineText = GetLineText(cursorLine);
                        var colPixelX = TextElement.Measure(currentLineText[..Math.Min(colOffset, currentLineText.Length)]);
                        var targetLine = cursorLine - 1;
                        var targetText = GetLineText(targetLine);
                        var targetCol = HitTestCursorPosition(colPixelX, targetText);
                        MoveCursor(LineStarts[targetLine] + targetCol, shift);
                    } else
                        MoveCursor(0, shift);
                } else
                {
                    MoveCursor(0, shift);

                    if (!e.IsRepeat)
                        LineKeyPressed?.Invoke(1);
                }

                e.Handled = true;

                break;

            case Keys.Down:
                if (IsMultiLine)
                {
                    var cursorLine = GetLineForPosition(CursorPosition);

                    if ((cursorLine + 1) < LineStarts.Count)
                    {
                        var colOffset = CursorPosition - LineStarts[cursorLine];
                        var currentLineText = GetLineText(cursorLine);
                        var colPixelX = TextElement.Measure(currentLineText[..Math.Min(colOffset, currentLineText.Length)]);
                        var targetLine = cursorLine + 1;
                        var targetText = GetLineText(targetLine);
                        var targetCol = HitTestCursorPosition(colPixelX, targetText);
                        MoveCursor(LineStarts[targetLine] + targetCol, shift);
                    } else
                        MoveCursor(Text.Length, shift);
                } else
                {
                    MoveCursor(Text.Length, shift);

                    if (!e.IsRepeat)
                        LineKeyPressed?.Invoke(-1);
                }

                e.Handled = true;

                break;

            case Keys.Home:
                if (ctrl)
                    MoveCursor(0, shift);
                else
                    MoveToLineStart(shift);

                e.Handled = true;

                break;

            case Keys.End:
                if (ctrl)
                    MoveCursor(Text.Length, shift);
                else
                    MoveToLineEnd(shift);

                e.Handled = true;

                break;

            //── editing ──
            case Keys.Delete when ctrl && !IsReadOnly:
                if (HasSelection || (CursorPosition < Text.Length))
                    RecordUndo(EditKind.Delete);

                if (HasSelection)
                    DeleteSelection();
                else if (CursorPosition < Text.Length)
                {
                    var wordEnd = FindWordBoundaryRight(CursorPosition);
                    Text = Text.Remove(CursorPosition, wordEnd - CursorPosition);
                }

                ResetCursor();
                e.Handled = true;

                break;

            case Keys.Delete when !IsReadOnly:
                if (HasSelection || (CursorPosition < Text.Length))
                    RecordUndo(EditKind.Delete);

                if (HasSelection)
                    DeleteSelection();
                else if (CursorPosition < Text.Length)
                {
                    //delete the entire color code atomically if the cursor is at the start of one
                    var stepPos = StepRight(CursorPosition);
                    Text = Text.Remove(CursorPosition, stepPos - CursorPosition);
                }

                ResetCursor();
                e.Handled = true;

                break;

            case Keys.Back when ctrl && !IsReadOnly:
                if (HasSelection || (CursorPosition > 0))
                    RecordUndo(EditKind.Delete);

                if (HasSelection)
                    DeleteSelection();
                else if (CursorPosition > 0)
                {
                    var wordStart = FindWordBoundaryLeft(CursorPosition);
                    Text = Text.Remove(wordStart, CursorPosition - wordStart);
                    CursorPosition = wordStart;
                    SelectionAnchor = wordStart;
                }

                ResetCursor();
                e.Handled = true;

                break;

            case Keys.Back when !IsReadOnly:
                HandleBackspace();
                e.Handled = true;

                break;

            //enter never arrives as a text-input event (SDL only raises SDL_TEXTINPUT for
            //printable characters), so the newline has to be inserted from the key event.
            case Keys.Enter when IsMultiLine && !IsReadOnly:
                InsertNewline();
                e.Handled = true;

                break;

            default:
                //consume all other key presses while focused so they don't bubble
                //to hotkey handlers. actual character insertion happens via ontextinput.
                //let escape and tab bubble for unfocus / focus cycling.
                if (e.Key is not Keys.Escape && !(e.Key is Keys.Enter && !IsMultiLine) && !(e.Key is Keys.Tab && IsTabStop))
                    e.Handled = true;

                break;
        }

        if (IsMultiLine)
            EnsureCursorVisible();
    }

    //resolves the focused-textbox editor commands through the keybind registry. Returns true when a command was
    //handled; false when nothing resolved OR a resolved command's guard failed (e.g. Copy with no selection), so
    //OnKeyDown falls through to the literal nav switch whose default: still swallows the key while focused —
    //matching the pre-migration behaviour.
    private bool TryHandleEditorCommand(KeyDownEvent e)
    {
        var command = Keybinds.Resolve(e, KeybindContext.TextEditing);

        //also when the command has nothing to do (a cut with no selection), so a letter of a command never types
        e.IsTextCommand = command is not null;

        switch (command)
        {
            case CommandId.Editor_SelectAll when IsSelectable:
                SelectAll();
                e.Handled = true;

                return true;

            case CommandId.Editor_LineStart:
                MoveToLineStart(false);
                e.Handled = true;

                return true;

            case CommandId.Editor_LineEnd:
                MoveToLineEnd(false);
                e.Handled = true;

                return true;

            case CommandId.Editor_Copy when HasSelection:
            {
                var clipboardText = ClipboardText();
                Clipboard.SetText(clipboardText);
                e.Handled = true;

                return true;
            }

            case CommandId.Editor_Cut when HasSelection && !IsReadOnly:
            {
                var clipboardText = ClipboardText();
                e.Handled = true;

                //keep the selection when the clipboard refused it, so a cut never loses text
                if (!Clipboard.SetText(clipboardText))
                    return true;

                RecordUndo(EditKind.Cut);
                DeleteSelection();
                ResetCursor();

                return true;
            }

            case CommandId.Editor_Paste when !IsReadOnly:
                HandlePaste();
                e.Handled = true;

                return true;

            case CommandId.Editor_Undo when !IsReadOnly:
                Undo();
                e.Handled = true;

                return true;

            case CommandId.Editor_Redo when !IsReadOnly:
                Redo();
                e.Handled = true;

                return true;

            default:
                return false;
        }
    }

    public override void OnTextInput(TextInputEvent e)
    {
        if (!IsFocused || IsReadOnly || !Enabled)
            return;

        //Update skips a hidden box, so text cleared while the box was hidden can leave the cursor past the end
        ClampPositions();

        var c = e.Character;

        //backspace handled in onkeydown
        if (c == '\b')
            return;

        //tab cycles focus when istabstop is set — parent handles the actual transfer
        if ((c == '\t') && IsTabStop)
            return;

        if ((c == '\r') || (c == '\n'))
        {
            if (!IsMultiLine)
                return;

            InsertNewline();
            e.Handled = true;

            return;
        }

        if (char.IsControl(c) || (DigitsOnly && !char.IsAsciiDigit(c)))
            return;

        //one Unicode scalar: one char, or both halves of an emoji. Half an emoji alone is never typed
        var typed = e.Text.Length > 0 ? e.Text : c.ToString();

        if ((typed.Length == 1) && char.IsSurrogate(c))
            return;

        //nothing to insert when the scalar does not fit, also in place of the selection: the selection stays
        if (FitInPlaceOfSelection(typed) < typed.Length)
            return;

        //capture pre-edit state once; commit it to undo only if the edit sticks (a rejected overflow never touches undo)
        var preEdit = new UndoSnapshot(Text, CursorPosition, SelectionAnchor);
        var linesBefore = ClampToVisibleArea && IsMultiLine ? RecountLines() : 0;

        //replace selection with typed character
        if (HasSelection)
            DeleteSelection();

        if ((Text.Length + typed.Length) > MaxLength)
        {
            //a char that is not typed also keeps the selection
            RestoreSnapshot(preEdit);

            return;
        }

        //capture position before mutation to avoid setter interactions
        var insertPos = CursorPosition;
        Text = Text.Insert(insertPos, typed);
        CursorPosition = insertPos + typed.Length;
        SelectionAnchor = CursorPosition;
        ResetCursor();

        //single-line boxes scroll horizontally rather than reject overflow; only multiline clamp-to-area reverts here
        if (ClampToVisibleArea && IsMultiLine && AddsLinePastVisibleArea(linesBefore))
        {
            //rejected — restore pre-edit state; undo was never committed, so nothing to roll back
            RestoreSnapshot(preEdit);
            e.Handled = true;

            return;
        }

        CommitUndo(EditKind.Typing, preEdit);
        e.Handled = true;

        if (IsMultiLine)
            EnsureCursorVisible();
    }

    private void UpdateCursorBlink(GameTime gameTime)
    {
        CursorTimer += gameTime.ElapsedGameTime.TotalMilliseconds;

        if (CursorTimer >= CURSOR_BLINK_MS)
        {
            CursorVisible = !CursorVisible;
            CursorTimer -= CURSOR_BLINK_MS;
        }
    }
}
