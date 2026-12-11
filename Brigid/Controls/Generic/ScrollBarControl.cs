#region
using Brigid.Controls.Components;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     Modern-flat scrollbar drawn entirely from primitives (no sprite assets). Supports vertical (up/down) and
///     horizontal (left/right) orientations. Fixed 16px arrow buttons at each end, a recessed track groove, and a
///     <b>proportional</b> thumb sized to the visible fraction of the content. 5 hit zones: decrement arrow, page
///     decrement, thumb (draggable), page increment, increment arrow. Value is item-granular. The client reads no
///     legacy art for the bar (BRIG-217): an arrow that the theme does not have is a flat triangle in a box.
///     <para>
///         A themed vertical bar draws the <c>ui_theme</c> parts <c>scrollbar.track</c>, <c>scrollbar.thumb</c> (with
///         <c>.hover</c> and <c>.pressed</c>), <c>scrollbar.up</c> and <c>scrollbar.down</c> (with <c>.pressed</c>). A themed
///         horizontal bar draws its own parts (BRIG-126): <c>scrollbar.htrack</c>, <c>scrollbar.hthumb</c> (with
///         <c>.hover</c> and <c>.pressed</c>), <c>scrollbar.left</c> and <c>scrollbar.right</c> (with <c>.pressed</c>); the
///         vertical art is drawn upright, so a horizontal bar does not use it. Each piece that the theme does not have keeps
///         its own look.
///     </para>
/// </summary>
public sealed class ScrollBarControl : UIElement
{
    public const int DEFAULT_WIDTH = 16;

    private const int ARROW_SIZE = 16;
    private const int MIN_THUMB = 16;
    private const int ARROW_PAD = 4;

    //the base of the flat arrow: the button less 4 px at each edge, less 1 px so that the base is an odd length
    private const int ARROW_GLYPH_WIDTH = ARROW_SIZE - 2 * ARROW_PAD - 1;

    //the themed thumb sits inside the track frame, this far from each long edge
    private const int THEMED_THUMB_INSET = 2;

    //two-phase auto-repeat: a long initial delay before the fast repeat interval kicks in
    private const float REPEAT_INITIAL_MS = 400f;
    private const float REPEAT_INTERVAL_MS = 50f;

    //── the flat look: a wood palette from the HUD wood tone (#966946), with no cool greys ──
    private static readonly Color TrackColor = new(32, 22, 16, 235);        //#201610 — dark warm recess
    private static readonly Color TrackBorderColor = new(150, 105, 70, 255); //#966946 — wood outline
    private static readonly Color ThumbIdleColor = new(128, 90, 60, 255);   //#805A3C
    private static readonly Color ThumbHoverColor = new(176, 133, 90, 255);  //#B0855A — brightens on hover
    private static readonly Color ThumbPressColor = new(107, 72, 48, 255);   //#6B4830 — darker, pressed/inset
    private static readonly Color ArrowIdleColor = new(200, 164, 120, 255);  //#C8A478 (primitive-fallback glyph)
    private static readonly Color ArrowHoverColor = new(224, 195, 152, 255); //#E0C398
    private static readonly Color ArrowPressColor = new(150, 105, 70, 255);  //#966946
    private static readonly Color DisabledColor = new(92, 65, 48, 255);      //#5C4130 — muted dark wood

    private ScrollZone ActiveZone = ScrollZone.None;
    private ScrollZone HoveredZone = ScrollZone.None;

    private bool Dragging;
    private int DragOffset;
    private int DragThumbSize;
    private int RepeatMain;
    private float RepeatTimer;
    private bool RepeatPrimed;

    public int MaxValue { get; set; }
    public ScrollOrientation Orientation { get; set; } = ScrollOrientation.Vertical;
    public int TotalItems { get; set; }
    public int Value { get; set; }
    public int VisibleItems { get; set; }

    public ScrollBarControl() => Width = DEFAULT_WIDTH;

    private bool IsHorizontal => Orientation == ScrollOrientation.Horizontal;

    private bool Scrollable => TotalItems > VisibleItems;

    public event ScrollValueChangedHandler? OnValueChanged;

    public override void Draw(SpriteBatch spriteBatch)
    {
        if (!Visible)
            return;

        UpdateClipRect();

        if ((ClipRect.Width <= 0) || (ClipRect.Height <= 0))
            return;

        ComputeGeometry(out var trackStart, out var trackEnd, out var usableTrack, out var thumbSize, out var thumbOffset);

        //track groove
        if (usableTrack > 0)
            DrawTrack(spriteBatch, MainRect(trackStart, usableTrack));

        //arrow buttons — decrement at the start, increment at the end
        DrawArrowButton(spriteBatch, MainRect(trackStart - ARROW_SIZE, ARROW_SIZE), ScrollZone.DecArrow);
        DrawArrowButton(spriteBatch, MainRect(trackEnd, ARROW_SIZE), ScrollZone.IncArrow);

        //proportional thumb — only when there is something to scroll
        if (Scrollable && (thumbSize > 0))
            DrawThumb(spriteBatch, MainRect(thumbOffset, thumbSize));
    }

    private void DrawTrack(SpriteBatch spriteBatch, Rectangle trackRect)
    {
        if (TryDrawThemePart(spriteBatch, TrackRole(IsHorizontal), trackRect))
            return;

        DrawRectClipped(spriteBatch, trackRect, TrackColor);
        DrawBorderClipped(spriteBatch, trackRect, TrackBorderColor);
    }

    private void DrawThumb(SpriteBatch spriteBatch, Rectangle thumbRect)
    {
        var (role, normal) = ThumbRoles(IsHorizontal, (ActiveZone == ScrollZone.Thumb) || Dragging, HoveredZone == ScrollZone.Thumb);

        //the themed thumb sits in from the long edges of the track, which are the top and bottom of a horizontal bar
        var inset = IsHorizontal
            ? new Rectangle(thumbRect.X, thumbRect.Y + THEMED_THUMB_INSET, thumbRect.Width, thumbRect.Height - 2 * THEMED_THUMB_INSET)
            : new Rectangle(thumbRect.X + THEMED_THUMB_INSET, thumbRect.Y, thumbRect.Width - 2 * THEMED_THUMB_INSET, thumbRect.Height);

        if (TryDrawThemePart(spriteBatch, role, inset, normal))
            return;

        //primitive proportional bar (a fixed grip sprite can't scale cleanly); shares the wood outline
        DrawRectClipped(spriteBatch, thumbRect, ThumbColor());
        DrawBorderClipped(spriteBatch, thumbRect, TrackBorderColor);
    }

    //the pressed part only on an actual press; a disabled (non-scrollable) bar keeps the normal look, so that it does not
    //read as pushed in
    private void DrawArrowButton(SpriteBatch spriteBatch, Rectangle button, ScrollZone zone)
    {
        var decrement = zone == ScrollZone.DecArrow;
        var (role, normal) = ArrowRoles(IsHorizontal, decrement, ActiveZone == zone);

        if (TryDrawThemePart(spriteBatch, role, button, normal))
            return;

        var box = FlatArrowBox(button, IsHorizontal, decrement);

        DrawRectClipped(spriteBatch, box, ArrowBoxColor(zone));
        DrawBorderClipped(spriteBatch, box, TrackBorderColor);

        DrawArrowClipped(spriteBatch, button, ArrowDirOf(IsHorizontal, decrement), ARROW_GLYPH_WIDTH, ArrowColor(zone));
    }

    /// <summary>
    ///     The box of a flat arrow button. It goes 1 px into the track, so that its border is on the border of the track:
    ///     one line between the two, not two lines. Internal for the tests.
    /// </summary>
    internal static Rectangle FlatArrowBox(Rectangle button, bool horizontal, bool decrement)
        => horizontal
            ? new Rectangle(decrement ? button.X : button.X - 1, button.Y, button.Width + 1, button.Height)
            : new Rectangle(button.X, decrement ? button.Y : button.Y - 1, button.Width, button.Height + 1);

    /// <summary>The theme part of the track. Internal for the tests.</summary>
    internal static string TrackRole(bool horizontal) => horizontal ? ThemeRoles.ScrollHTrack : ThemeRoles.ScrollTrack;

    /// <summary>The theme part of the thumb in its state, and the normal part that a missing state uses. Internal for the tests.</summary>
    internal static (string Role, string Normal) ThumbRoles(bool horizontal, bool pressed, bool hovered)
    {
        var normal = horizontal ? ThemeRoles.ScrollHThumb : ThemeRoles.ScrollThumb;

        if (pressed)
            return (horizontal ? ThemeRoles.ScrollHThumbPressed : ThemeRoles.ScrollThumbPressed, normal);

        return (hovered ? horizontal ? ThemeRoles.ScrollHThumbHover : ThemeRoles.ScrollThumbHover : normal, normal);
    }

    /// <summary>
    ///     The theme part of an arrow button: the decrement arrow is left or up, the increment arrow right or down. The
    ///     normal part is what a missing pressed state uses. Internal for the tests.
    /// </summary>
    internal static (string Role, string Normal) ArrowRoles(bool horizontal, bool decrement, bool pressed)
        => (horizontal, decrement) switch
        {
            (true, true) => (pressed ? ThemeRoles.ScrollLeftPressed : ThemeRoles.ScrollLeft, ThemeRoles.ScrollLeft),
            (true, false) => (pressed ? ThemeRoles.ScrollRightPressed : ThemeRoles.ScrollRight, ThemeRoles.ScrollRight),
            (false, true) => (pressed ? ThemeRoles.ScrollUpPressed : ThemeRoles.ScrollUp, ThemeRoles.ScrollUp),
            (false, false) => (pressed ? ThemeRoles.ScrollDownPressed : ThemeRoles.ScrollDown, ThemeRoles.ScrollDown)
        };

    /// <summary>The direction of an arrow: the decrement arrow points left or up. Internal for the tests.</summary>
    internal static ArrowDirection ArrowDirOf(bool horizontal, bool decrement)
        => horizontal
            ? decrement ? ArrowDirection.Left : ArrowDirection.Right
            : decrement ? ArrowDirection.Up : ArrowDirection.Down;

    //builds a bounds rect from a main-axis position/size; the cross axis is the fixed 16px strip
    private Rectangle MainRect(int mainPos, int mainSize)
        => IsHorizontal
            ? new Rectangle(mainPos, ScreenY, mainSize, ARROW_SIZE)
            : new Rectangle(ScreenX, mainPos, ARROW_SIZE, mainSize);

    //single axis-parameterized geometry — the sole source of truth for track/thumb bounds, shared by draw + input
    private void ComputeGeometry(out int trackStart, out int trackEnd, out int usableTrack, out int thumbSize, out int thumbOffset)
    {
        var mainStart = IsHorizontal ? ScreenX : ScreenY;
        var mainSize = IsHorizontal ? Width : Height;

        trackStart = mainStart + ARROW_SIZE;
        trackEnd = mainStart + mainSize - ARROW_SIZE;
        usableTrack = Math.Max(0, trackEnd - trackStart);

        if ((TotalItems > 0) && (usableTrack > 0))
        {
            var raw = (int)((float)VisibleItems / TotalItems * usableTrack);

            thumbSize = Math.Clamp(raw, Math.Min(MIN_THUMB, usableTrack), usableTrack);
        } else
            thumbSize = 0;

        var travel = usableTrack - thumbSize;
        var ratio = MaxValue > 0 ? (float)Value / MaxValue : 0f;

        thumbOffset = trackStart + (int)(ratio * travel);
    }

    private ScrollZone ZoneAt(int m, int trackStart, int trackEnd, int thumbOffset, int thumbSize)
    {
        if (m < trackStart)
            return ScrollZone.DecArrow;

        if (m >= trackEnd)
            return ScrollZone.IncArrow;

        if ((m >= thumbOffset) && (m < (thumbOffset + thumbSize)))
            return ScrollZone.Thumb;

        return m < thumbOffset ? ScrollZone.PageDec : ScrollZone.PageInc;
    }

    private Color ArrowColor(ScrollZone zone)
    {
        if (!Scrollable)
            return DisabledColor;

        if (ActiveZone == zone)
            return ArrowPressColor;

        return HoveredZone == zone ? ArrowHoverColor : ArrowIdleColor;
    }

    //the flat arrow box takes the colours of the thumb, so that it reads as a button; a bar with nothing to scroll shows
    //the box in the colour of the track
    private Color ArrowBoxColor(ScrollZone zone)
    {
        if (!Scrollable)
            return TrackColor;

        if (ActiveZone == zone)
            return ThumbPressColor;

        return HoveredZone == zone ? ThumbHoverColor : ThumbIdleColor;
    }

    private Color ThumbColor()
    {
        if ((ActiveZone == ScrollZone.Thumb) || Dragging)
            return ThumbPressColor;

        return HoveredZone == ScrollZone.Thumb ? ThumbHoverColor : ThumbIdleColor;
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);

        if (Dragging || ActiveZone is not (ScrollZone.DecArrow or ScrollZone.PageDec or ScrollZone.PageInc or ScrollZone.IncArrow))
            return;

        RepeatTimer += (float)gameTime.ElapsedGameTime.TotalMilliseconds;

        var threshold = RepeatPrimed ? REPEAT_INTERVAL_MS : REPEAT_INITIAL_MS;

        if (RepeatTimer < threshold)
            return;

        RepeatTimer -= threshold;
        RepeatPrimed = true;

        //stop a held page-repeat once the thumb has travelled to the cursor (avoids overshooting to the clamp)
        if (ActiveZone is ScrollZone.PageDec or ScrollZone.PageInc && PageRepeatReachedCursor())
            return;

        ApplyZoneStep(ActiveZone);
    }

    private bool PageRepeatReachedCursor()
    {
        ComputeGeometry(out _, out _, out _, out var thumbSize, out var thumbOffset);

        return ActiveZone == ScrollZone.PageDec ? thumbOffset <= RepeatMain : RepeatMain < (thumbOffset + thumbSize);
    }

    private void ApplyZoneStep(ScrollZone zone)
    {
        var page = Math.Max(1, VisibleItems - 1);

        var delta = zone switch
        {
            ScrollZone.DecArrow => -1,
            ScrollZone.IncArrow => 1,
            ScrollZone.PageDec => -page,
            ScrollZone.PageInc => page,
            _ => 0
        };

        if (delta == 0)
            return;

        var newValue = Math.Clamp(Value + delta, 0, MaxValue);

        if (newValue == Value)
            return;

        Value = newValue;
        OnValueChanged?.Invoke(Value);
    }

    public override void OnMouseDown(MouseDownEvent e)
    {
        if ((e.Button != MouseButton.Left) || !Scrollable)
            return;

        ComputeGeometry(out var trackStart, out var trackEnd, out _, out var thumbSize, out var thumbOffset);

        var m = IsHorizontal ? e.ScreenX : e.ScreenY;
        var zone = ZoneAt(m, trackStart, trackEnd, thumbOffset, thumbSize);

        ActiveZone = zone;
        RepeatTimer = 0;
        RepeatPrimed = false;
        RepeatMain = m;

        if (zone == ScrollZone.Thumb)
        {
            Dragging = true;
            DragThumbSize = thumbSize;
            DragOffset = m - thumbOffset;
        } else
            ApplyZoneStep(zone);

        e.Handled = true;
    }

    public override void OnMouseMove(MouseMoveEvent e)
    {
        var m = IsHorizontal ? e.ScreenX : e.ScreenY;

        if (Dragging)
        {
            ComputeGeometry(out var trackStart, out _, out var usableTrack, out _, out _);

            var travel = usableTrack - DragThumbSize;

            if (travel > 0)
            {
                var ratio = Math.Clamp((float)(m - DragOffset - trackStart) / travel, 0f, 1f);
                var newValue = (int)Math.Round(ratio * MaxValue);

                if (newValue != Value)
                {
                    Value = newValue;
                    OnValueChanged?.Invoke(Value);
                }
            }

            return;
        }

        //hover feedback
        ComputeGeometry(out var ts, out var te, out _, out var thumbSize, out var thumbOffset);

        HoveredZone = Scrollable ? ZoneAt(m, ts, te, thumbOffset, thumbSize) : ScrollZone.None;
    }

    public override void OnMouseLeave() => HoveredZone = ScrollZone.None;

    public override void OnMouseScroll(MouseScrollEvent e)
    {
        if (!Scrollable)
            return;

        var newValue = Math.Clamp(Value - e.Delta, 0, MaxValue);

        if (newValue != Value)
        {
            Value = newValue;
            OnValueChanged?.Invoke(Value);
        }

        e.Handled = true;
    }

    public override void OnMouseUp(MouseUpEvent e)
    {
        if (e.Button != MouseButton.Left)
            return;

        Dragging = false;
        ActiveZone = ScrollZone.None;
        RepeatTimer = 0;
        RepeatPrimed = false;
    }

    //clears transient interaction state when a parent panel hides (fixes a bar hidden mid-drag staying stuck)
    public override void ResetInteractionState()
    {
        Dragging = false;
        ActiveZone = ScrollZone.None;
        HoveredZone = ScrollZone.None;
        RepeatTimer = 0;
        RepeatPrimed = false;
    }

    private enum ScrollZone
    {
        None = -1,
        DecArrow = 0,
        PageDec = 1,
        Thumb = 2,
        PageInc = 3,
        IncArrow = 4
    }
}
