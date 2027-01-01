#region
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.Components;

public abstract class UIElement : IDisposable
{
    private static Texture2D? SharedPixel;

    /// <summary>
    ///     Solid color fill drawn behind this element. Null = no fill.
    /// </summary>
    public Color? BackgroundColor { get; set; }

    /// <summary>
    ///     1px border drawn around this element's bounds. Null = no border.
    /// </summary>
    public Color? BorderColor { get; set; }

    /// <summary>
    ///     The fill that <see cref="Draw" /> draws: <see cref="BackgroundColor" />. A control whose fill is part of the look
    ///     overrides it to take the theme colour, so that it does not change <see cref="BackgroundColor" /> at draw time.
    /// </summary>
    protected internal virtual Color? DrawnBackgroundColor => BackgroundColor;

    /// <summary>
    ///     The border that <see cref="Draw" /> draws: <see cref="BorderColor" />. A control whose border is part of the look
    ///     overrides it to take the theme colour.
    /// </summary>
    protected internal virtual Color? DrawnBorderColor => BorderColor;

    public bool Enabled { get; set; } = true;
    public int Height { get; set; }

    /// <summary>
    ///     When false, the element is skipped during hit-testing. Mouse events pass through
    ///     to whatever is behind it. Default true. Set false for decorative overlays.
    /// </summary>
    public bool IsHitTestVisible { get; set; } = true;

    /// <summary>
    ///     When true on a UIPanel, children are still hit-tested but the panel itself is never
    ///     returned as a hit target. Clicks that miss all children pass through to siblings
    ///     behind this panel. Used for full-screen HUD panels with large transparent areas.
    /// </summary>
    public bool IsPassThrough { get; set; }

    public string Name { get; init; } = string.Empty;
    public int PaddingBottom { get; set; }
    public int PaddingLeft { get; set; }
    public int PaddingRight { get; set; }
    public int PaddingTop { get; set; }
    public UIPanel? Parent { get; internal set; }

    /// <summary>
    ///     Goes up each time the element shows another entry, as a pooled list row does when it binds again. A double
    ///     click needs the same value at both clicks, so two clicks on a row that showed two entries are no double click.
    /// </summary>
    public int BindVersion { get; private set; }

    /// <summary>Records that the element shows another entry now. See <see cref="BindVersion" />.</summary>
    public void MarkRebound() => BindVersion++;

    /// <summary>The element that a click at a point is on: a list whose rows pass their clicks to it gives the row there.</summary>
    internal virtual UIElement ClickedAt(int screenX, int screenY) => this;

    /// <summary>
    ///     Whether this element draws the art and colours of the installed <c>ui_theme</c> pack. Null (the default) takes
    ///     the value from the parent, so one switch on a panel themes everything in it; true or false here overrides the
    ///     parent. With no theme pack, or for a role the pack does not supply, a themed element keeps its flat look.
    /// </summary>
    public bool? UseTheme { get; set; }

    /// <summary>True when <see cref="UseTheme" />, here or on the nearest parent that sets it, is true.</summary>
    public bool IsThemed => UseTheme ?? Parent?.IsThemed ?? false;

    public bool Visible
    {
        get;

        set
        {
            if (field == value)
                return;

            field = value;
            VisibilityChanged?.Invoke(value);
        }
    } = true;

    /// <summary>True when this element and each of its parents is <see cref="Visible" />.</summary>
    public bool IsEffectivelyVisible
    {
        get
        {
            for (var current = this; current is not null; current = current.Parent)
                if (!current.Visible)
                    return false;

            return true;
        }
    }

    public int Width { get; set; }
    public int X { get; set; }
    public int Y { get; set; }

    /// <summary>
    ///     Draw order within the parent panel. Higher values draw on top. Default 0. Elements with the same ZIndex draw in the
    ///     order they were added.
    /// </summary>
    public int ZIndex
    {
        get;

        set
        {
            if (field == value)
                return;

            field = value;

            Parent?.ChildOrderDirty = true;
        }
    }

    /// <summary>
    ///     Screen-space rectangle this element is allowed to draw within. Intersection of own ScreenBounds with
    ///     Parent.ClipRect. Recomputed at the start of each Draw call.
    /// </summary>
    protected Rectangle ClipRect;

    /// <summary>The clip of the parent, for a draw that can leave the bounds of this element, such as an icon on a pressed button.</summary>
    protected Rectangle ParentClip => Parent?.ClipRect ?? ClipRect;

    public Rectangle Bounds
        => new(
            X,
            Y,
            Width,
            Height);

    /// <summary>Sets the position and the size of the element from <paramref name="bounds" />, in its parent's space.</summary>
    public virtual void SetBounds(Rectangle bounds)
    {
        X = bounds.X;
        Y = bounds.Y;
        Width = bounds.Width;
        Height = bounds.Height;
    }

    public Rectangle ScreenBounds
        => new(
            ScreenX,
            ScreenY,
            Width,
            Height);

    // ReSharper disable once FunctionRecursiveOnAllPaths
    public int ScreenX => (Parent?.ScreenX ?? 0) + X;

    // ReSharper disable once FunctionRecursiveOnAllPaths
    public int ScreenY => (Parent?.ScreenY ?? 0) + Y;

    public virtual void Dispose() => GC.SuppressFinalize(this);

    public bool ContainsPoint(int screenX, int screenY) =>
        (screenX >= ClipRect.X) && (screenX < ClipRect.Right) &&
        (screenY >= ClipRect.Y) && (screenY < ClipRect.Bottom);

    /// <summary>
    ///     Draws the element's background fill and border if set. Subclasses should call base.Draw() before drawing their own
    ///     content so the background appears behind everything.
    /// </summary>
    public virtual void Draw(SpriteBatch spriteBatch)
    {
        if (!Visible)
            return;

        UpdateClipRect();

        //fully clipped by ancestor — skip all drawing
        if ((ClipRect.Width <= 0) || (ClipRect.Height <= 0))
            return;

        var fill = DrawnBackgroundColor;
        var border = DrawnBorderColor;

        if (fill.HasValue || border.HasValue)
        {
            var bounds = new Rectangle(ScreenX, ScreenY, Width, Height);

            if (fill.HasValue)
                DrawRectClipped(spriteBatch, bounds, fill.Value);

            if (border.HasValue)
                DrawBorderClipped(spriteBatch, bounds, border.Value);
        }
    }

    /// <summary>
    ///     Draws a 1px border rectangle (no fill). Utility for ad-hoc drawing outside the element tree.
    /// </summary>
    public static void DrawBorder(SpriteBatch spriteBatch, Rectangle bounds, Color color)
    {
        var pixel = GetPixel();

        spriteBatch.Draw(
            pixel,
            new Rectangle(
                bounds.X,
                bounds.Y,
                bounds.Width,
                1),
            color);

        spriteBatch.Draw(
            pixel,
            new Rectangle(
                bounds.X,
                bounds.Y + bounds.Height - 1,
                bounds.Width,
                1),
            color);

        spriteBatch.Draw(
            pixel,
            new Rectangle(
                bounds.X,
                bounds.Y,
                1,
                bounds.Height),
            color);

        spriteBatch.Draw(
            pixel,
            new Rectangle(
                bounds.X + bounds.Width - 1,
                bounds.Y,
                1,
                bounds.Height),
            color);
    }

    /// <summary>
    ///     Draws a filled rectangle with a 1px border. Utility for ad-hoc drawing outside the element tree.
    /// </summary>
    public static void DrawBorderedRect(
        SpriteBatch spriteBatch,
        Rectangle bounds,
        Color fillColor,
        Color borderColor)
    {
        DrawRect(spriteBatch, bounds, fillColor);

        DrawBorder(spriteBatch, bounds, borderColor);
    }

    /// <summary>
    ///     Draws a filled rectangle with the given color. Utility for ad-hoc drawing outside the element tree.
    /// </summary>
    public static void DrawRect(SpriteBatch spriteBatch, Rectangle bounds, Color color) => spriteBatch.Draw(GetPixel(), bounds, color);

    /// <summary>
    ///     Returns the shared 1x1 white pixel texture, creating it on first use. Shared across all UI elements — do not
    ///     dispose individually.
    /// </summary>
    public static Texture2D GetPixel()
    {
        if (SharedPixel is null || SharedPixel.IsDisposed)
        {
            SharedPixel = new Texture2D(ChaosGame.Device, 1, 1);
            SharedPixel.SetData([Color.White]);
        }

        return SharedPixel;
    }

    /// <summary>
    ///     Resets transient interaction state (hover, press, drag) so the element appears idle. Called recursively when a
    ///     parent panel is hidden.
    /// </summary>
    public virtual void ResetInteractionState() { }

    /// <summary>
    ///     Advances time-based state: animations, timers, slide positions.
    ///     Called every frame for all visible elements regardless of input focus.
    /// </summary>
    public virtual void Update(GameTime gameTime) { }

    //── clipping ──

    /// <summary>
    ///     Recomputes ClipRect from ScreenBounds intersected with parent's ClipRect. Call at the start of Draw.
    /// </summary>
    protected void UpdateClipRect()
    {
        ClipRect = Parent is not null
            ? Rectangle.Intersect(ScreenBounds, Parent.ClipRect)
            : ScreenBounds;
    }

    /// <summary>
    ///     Clips a texture draw against a clip rectangle. Returns false if fully clipped (nothing to draw).
    ///     On return, position and sourceRect are adjusted to the visible portion.
    /// </summary>
    private static bool ClipTextureRect(
        ref Vector2 position,
        ref Rectangle sourceRect,
        in Rectangle clipRect)
    {
        var destX = (int)position.X;
        var destY = (int)position.Y;
        var destRight = destX + sourceRect.Width;
        var destBottom = destY + sourceRect.Height;

        //fully outside
        if ((destX >= clipRect.Right) || (destRight <= clipRect.X) ||
            (destY >= clipRect.Bottom) || (destBottom <= clipRect.Y))
            return false;

        //fully inside — no adjustment needed
        if ((destX >= clipRect.X) && (destRight <= clipRect.Right) &&
            (destY >= clipRect.Y) && (destBottom <= clipRect.Bottom))
            return true;

        //partially clipped
        var leftClip = Math.Max(0, clipRect.X - destX);
        var topClip = Math.Max(0, clipRect.Y - destY);
        var rightClip = Math.Max(0, destRight - clipRect.Right);
        var bottomClip = Math.Max(0, destBottom - clipRect.Bottom);

        sourceRect = new Rectangle(
            sourceRect.X + leftClip,
            sourceRect.Y + topClip,
            sourceRect.Width - leftClip - rightClip,
            sourceRect.Height - topClip - bottomClip);

        position = new Vector2(destX + leftClip, destY + topClip);

        return (sourceRect.Width > 0) && (sourceRect.Height > 0);
    }

    /// <summary>
    ///     Draws a texture clipped to this element's ClipRect.
    /// </summary>
    protected void DrawTexture(SpriteBatch spriteBatch, Texture2D? texture, Vector2 position, Color color)
    {
        if (texture is null)
            return;

        Texture2D actualTexture;
        var sourceRect = new Rectangle(0, 0, texture.Width, texture.Height);

        if (texture is CachedTexture2D { AtlasRegion: { } region })
        {
            actualTexture = region.Atlas;
            sourceRect = region.SourceRect;
        } else
            actualTexture = texture;

        if (ClipTextureRect(ref position, ref sourceRect, in ClipRect))
            spriteBatch.Draw(actualTexture, position, sourceRect, color);
    }

    /// <summary>
    ///     Draws a texture with a source rectangle, clipped to this element's ClipRect.
    /// </summary>
    protected void DrawTexture(
        SpriteBatch spriteBatch,
        Texture2D? texture,
        Vector2 position,
        Rectangle? sourceRect,
        Color color)
    {
        if (texture is null)
            return;

        Texture2D actualTexture;
        Rectangle resolvedSrc;

        if (texture is CachedTexture2D { AtlasRegion: { } region })
        {
            actualTexture = region.Atlas;

            resolvedSrc = sourceRect.HasValue
                ? new Rectangle(
                    region.SourceRect.X + sourceRect.Value.X,
                    region.SourceRect.Y + sourceRect.Value.Y,
                    sourceRect.Value.Width,
                    sourceRect.Value.Height)
                : region.SourceRect;
        } else
        {
            actualTexture = texture;
            resolvedSrc = sourceRect ?? new Rectangle(0, 0, texture.Width, texture.Height);
        }

        if (ClipTextureRect(ref position, ref resolvedSrc, in ClipRect))
            spriteBatch.Draw(actualTexture, position, resolvedSrc, color);
    }

    /// <summary>
    ///     Draws the theme part for <paramref name="role" /> (or <paramref name="fallbackRole" /> when the theme has no usable
    ///     part for it) into <paramref name="bounds" />, clipped to this element's ClipRect. Returns false, and draws nothing,
    ///     when the element is not themed or the theme has neither part; the caller then draws its flat look. Every themed
    ///     control draws its art through here, so a later per-control layer (BRIG-54 <c>ui_panels</c>) has one place to go.
    /// </summary>
    /// <param name="shown">
    ///     When set, the area of the part that shows, also clipped to the ClipRect. The fill of a meter uses it: the art keeps
    ///     the size of <paramref name="bounds" />, and the value clips it, so a gradient or a texture does not stretch.
    /// </param>
    protected bool TryDrawThemePart(
        SpriteBatch spriteBatch,
        string role,
        Rectangle bounds,
        string? fallbackRole = null,
        Rectangle? shown = null)
        => IsThemed
           && ThemeArt.TryDraw(spriteBatch, role, bounds, shown is { } area ? Rectangle.Intersect(ClipRect, area) : ClipRect, fallbackRole);

    /// <summary>
    ///     Draws a slot box in <paramref name="bounds" />: the theme part for <paramref name="role" /> (or
    ///     <paramref name="fallbackRole" />), else the flat look, a <see cref="DialogPalette.SlotFill" /> fill with a border in
    ///     the divider colour. Both are clipped to this element's ClipRect.
    /// </summary>
    protected void DrawSlotBox(SpriteBatch spriteBatch, Rectangle bounds, string role, string? fallbackRole = null)
    {
        if (TryDrawThemePart(spriteBatch, role, bounds, fallbackRole))
            return;

        DrawRectClipped(spriteBatch, bounds, DialogPalette.SlotFill);
        DrawBorderClipped(spriteBatch, bounds, ThemeColor(ThemeRoles.Divider));
    }

    /// <summary>
    ///     True when the element is themed and the theme has a usable part for <paramref name="role" /> (see
    ///     <see cref="ThemeArt.HasPart" />). A control uses it to decide its layout before the draw, for example to show a
    ///     placeholder where art is absent. A part that the theme lists but whose image entry is absent or does not decode
    ///     gives false, as it draws the flat look.
    /// </summary>
    protected bool HasThemePart(string role) => IsThemed && ThemeArt.HasPart(role);

    /// <summary>
    ///     Gets the logical width of the border art of a sliced theme part, when the element is themed and the theme slices
    ///     that part. A framed control lays its content inside it.
    /// </summary>
    protected bool TryGetThemeBorder(string role, out int border)
    {
        border = 0;

        return IsThemed && ThemeArt.TryGetSliceBorder(role, out border);
    }

    /// <summary>
    ///     Gets the area of <paramref name="bounds" /> inside the four logical insets of the border art of a sliced theme
    ///     part, when the element is themed and the theme slices that part. A control that fills the inside of the art
    ///     uses it.
    /// </summary>
    protected bool TryGetThemeInside(string role, Rectangle bounds, out Rectangle inside)
    {
        inside = bounds;

        if (!IsThemed || !ThemeArt.TryGetSliceInsets(role, out var insets))
            return false;

        inside = new Rectangle(
            bounds.X + insets.Left,
            bounds.Y + insets.Top,
            bounds.Width - insets.Left - insets.Right,
            bounds.Height - insets.Top - insets.Bottom);

        return true;
    }

    /// <summary>
    ///     The theme colour for <paramref name="role" /> when the element is themed and the theme has it; otherwise
    ///     <paramref name="fallback" />.
    ///     Use the one-argument form, which draws the flat value of the role, unless the flat look needs another colour.
    /// </summary>
    protected Color ThemeColor(string role, Color fallback) => IsThemed && ThemeArt.TryGetColor(role, out var color) ? color : fallback;

    /// <summary>
    ///     The theme colour for <paramref name="role" /> when the element is themed and the theme has it; otherwise the flat
    ///     value of the role, <see cref="DialogPalette.ForRole" />.
    /// </summary>
    protected Color ThemeColor(string role) => ThemeColor(role, DialogPalette.ForRole(role));

    /// <summary>Gets the theme colour for <paramref name="role" />. False when the element is not themed or the theme has none.</summary>
    protected internal bool TryGetThemeColor(string role, out Color color)
    {
        color = default;

        return IsThemed && ThemeArt.TryGetColor(role, out color);
    }

    /// <summary>
    ///     The colour of <paramref name="role" />, or <paramref name="fallback" />: the colour of a control that can take a
    ///     colour role. A null role gives the fallback.
    /// </summary>
    protected Color RoleColor(string? role, Color fallback) => role is null ? fallback : ThemeColor(role, fallback);

    /// <summary>
    ///     Draws a filled rectangle clipped to this element's ClipRect.
    /// </summary>
    protected void DrawRectClipped(SpriteBatch spriteBatch, Rectangle bounds, Color color)
    {
        var clipped = Rectangle.Intersect(bounds, ClipRect);

        if ((clipped.Width > 0) && (clipped.Height > 0))
            spriteBatch.Draw(GetPixel(), clipped, color);
    }

    /// <summary>
    ///     Draws a 1px rectangle border clipped to this element's ClipRect.
    /// </summary>
    protected void DrawBorderClipped(SpriteBatch spriteBatch, Rectangle bounds, Color color) => DrawBorderClipped(spriteBatch, bounds, color, color);

    /// <summary>
    ///     Draws a 1px rectangle border clipped to this element's ClipRect, with one color for the top and left edges and
    ///     one for the bottom and right edges, which lie over the corners.
    /// </summary>
    protected void DrawBorderClipped(SpriteBatch spriteBatch, Rectangle bounds, Color topLeft, Color bottomRight)
    {
        DrawRectClipped(spriteBatch, new Rectangle(bounds.X, bounds.Y, bounds.Width, 1), topLeft);
        DrawRectClipped(spriteBatch, new Rectangle(bounds.X, bounds.Y, 1, bounds.Height), topLeft);
        DrawRectClipped(spriteBatch, new Rectangle(bounds.X, bounds.Bottom - 1, bounds.Width, 1), bottomRight);
        DrawRectClipped(spriteBatch, new Rectangle(bounds.Right - 1, bounds.Y, 1, bounds.Height), bottomRight);
    }

    internal enum TextClip
    {
        Outside,
        Inside,
        Partial
    }

    /// <summary>
    ///     Draws the flat arrow (<see cref="ArrowGlyph" />) centred in a box, clipped to this element's ClipRect.
    ///     <paramref name="width" /> is the length of the base, an odd number of pixels.
    /// </summary>
    protected void DrawArrowClipped(SpriteBatch spriteBatch, Rectangle box, ArrowDirection direction, int width, Color color)
    {
        Span<Rectangle> bars = stackalloc Rectangle[ArrowGlyph.Depth(width)];

        ArrowGlyph.Write(box, direction, width, bars);

        foreach (var bar in bars)
            DrawRectClipped(spriteBatch, bar, color);
    }

    /// <summary>
    ///     Draws single-line text clipped to this element's ClipRect.
    /// </summary>
    /// <param name="size">Glyph pixel size, or null for the default.</param>
    /// <param name="characterSpacing">Letter spacing stacked on the global tracking.</param>
    protected void DrawTextClipped(
        SpriteBatch spriteBatch,
        Vector2 position,
        string text,
        Color color,
        bool colorCodesEnabled = true,
        float opacity = 1f,
        int? size = null,
        float characterSpacing = 0f)
    {
        if (string.IsNullOrEmpty(text))
            return;

        var fit = FitTextToClip(ClipRect, position, text, colorCodesEnabled, size, characterSpacing);

        if (fit == TextClip.Outside)
            return;

        if (fit == TextClip.Inside)
        {
            TextRenderer.DrawText(spriteBatch, position, text, color, colorCodesEnabled, opacity, characterSpacing, size);

            return;
        }

        //partially clipped — per-glyph clipping
        TextRenderer.DrawTextClipped(
            spriteBatch,
            position,
            text,
            color,
            ClipRect,
            colorCodesEnabled,
            opacity,
            characterSpacing,
            size);
    }

    /// <summary>
    ///     Where one line of text falls against a clip rectangle. It measures at the size, spacing and color-code rule that
    ///     the text draws with: a caller that sizes its text but measures at the default gets a run width that the glyphs
    ///     never occupy.
    /// </summary>
    internal static TextClip FitTextToClip(
        Rectangle clipRect,
        Vector2 position,
        string text,
        bool colorCodesEnabled,
        int? size,
        float characterSpacing)
    {
        var textWidth = TextRenderer.MeasureWidth(text, size, characterSpacing, colorCodesEnabled);
        var textBounds = new Rectangle((int)position.X, (int)position.Y, textWidth, TextRenderer.CHAR_HEIGHT);

        if (!clipRect.Intersects(textBounds))
            return TextClip.Outside;

        return clipRect.Contains(textBounds) ? TextClip.Inside : TextClip.Partial;
    }

    //── event handlers (dispatched by inputdispatcher) ──

    public virtual void OnMouseDown(MouseDownEvent e) { }
    public virtual void OnMouseUp(MouseUpEvent e) { }
    public virtual void OnClick(ClickEvent e) { }
    public virtual void OnDoubleClick(DoubleClickEvent e) { }
    public virtual void OnMouseMove(MouseMoveEvent e) { }
    public virtual void OnMouseScroll(MouseScrollEvent e) { }
    public virtual void OnMouseEnter() { }
    public virtual void OnMouseLeave() { }
    public virtual void OnKeyDown(KeyDownEvent e) { }
    public virtual void OnKeyUp(KeyUpEvent e) { }
    public virtual void OnTextInput(TextInputEvent e) { }
    public virtual void OnDragStart(DragStartEvent e) { }
    public virtual void OnDragMove(DragMoveEvent e) { }
    public virtual void OnDragDrop(DragDropEvent e) { }

    /// <summary>
    ///     The dispatcher ended a drag that this element started, with no drop: the mouse-up was blocked. Clear the drag
    ///     state that a drop clears.
    /// </summary>
    public virtual void OnDragCancel() { }

    /// <summary>
    ///     A drag left this element: the pointer moved to an element that is not in this element, or the drag ended. Clear
    ///     a drop look that <see cref="OnDragMove" /> set.
    /// </summary>
    public virtual void OnDragLeave() { }

    /// <summary>The dispatcher ended a drag that this element started, after the drop or the cancel.</summary>
    public virtual void OnDragEnd(DragEndEvent e) { }

    /// <summary>
    ///     The pointer came on this element: the dispatcher gave it the hover. A host that shows a tooltip for an element that
    ///     is not a button (a text line, a list row) listens here, so the element needs no override; a button has
    ///     <see cref="Brigid.Controls.Generic.ButtonBase.TooltipLines" />.
    /// </summary>
    public event Action<UIElement>? PointerEntered;

    /// <summary>
    ///     The pointer left this element: it moved away, or the element hid, moved or was covered under it, or a drag started.
    /// </summary>
    public event Action<UIElement>? PointerLeft;

    //the dispatcher's hover change: the override first, then the listeners
    internal void SetPointerOn(bool on)
    {
        if (on)
        {
            OnMouseEnter();
            PointerEntered?.Invoke(this);
        } else
        {
            OnMouseLeave();
            PointerLeft?.Invoke(this);
        }
    }

    public event VisibilityChangedHandler? VisibilityChanged;
}