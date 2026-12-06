#region
using Brigid.Controls.Components;
using Brigid.Controls.Scrolling;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>
///     The slim scroll bar of the new HUD: a track and a thumb, with no arrows. Each user gives it its theme parts, so a
///     theme can draw the chat box bar (<see cref="ThemeRoles.HudChatScrollTrack" />) apart from the bars of the windows
///     (<see cref="ThemeRoles.HudWindowScrollTrack" />); with no part it has a flat look. It shows a
///     <see cref="ScrollModel" />: offset 0 is at the top, or at the bottom when the model counts from the bottom
///     (<see cref="ScrollModel.Inverted" />, the chat box, so the thumb is at the bottom at the newest entry). A drag of the
///     thumb sets the offset, and a click on the track above or below it moves one page. The bar does not take the wheel:
///     the view under it scrolls.
/// </summary>
internal sealed class HudScrollBar : UIPanel
{
    private const int MIN_THUMB = 8;

    //the flat look: a faint track and a thumb in the frame colour
    private static readonly Color FlatTrack = Color.Black * 0.35f;
    private static readonly Color FlatThumb = DialogPalette.FrameBorder * 0.8f;

    private readonly ScrollModel Model;
    private readonly ThumbPanel Thumb;
    private readonly string TrackRole;
    private readonly string ThumbRole;
    private int DragOffset;
    private bool Dragging;

    /// <summary>The bar of a window of the new HUD, on the <c>hud.window_scroll.*</c> parts; its user places it.</summary>
    public static HudScrollBar ForWindow(ScrollModel model, string name)
        => new(model, Rectangle.Empty, ThemeRoles.HudWindowScrollTrack, ThemeRoles.HudWindowScrollThumb) { Name = name };

    public HudScrollBar(ScrollModel model, Rectangle bounds, string trackRole, string thumbRole)
    {
        Name = "scroll_bar";
        Model = model;
        TrackRole = trackRole;
        ThumbRole = thumbRole;
        SetBounds(bounds);
        BackgroundColor = FlatTrack;

        Thumb = new ThumbPanel(this) { Name = "thumb" };
        AddChild(Thumb);

        Model.Changed += _ => Place();
        Model.MetricsChanged += Place;
        Place();
    }

    public override void SetBounds(Rectangle bounds)
    {
        base.SetBounds(bounds);

        if (Thumb is not null)
            Place();
    }

    /// <summary>The thumb's place in the bar: its top and its height. Internal for the tests.</summary>
    internal (int Top, int Height) ThumbPlace => (Thumb.Y, Thumb.Height);

    public override void OnMouseDown(MouseDownEvent e)
    {
        if ((e.Button != MouseButton.Left) || !Model.CanScroll)
            return;

        //a page toward the click: up the bar is a lower offset, or a higher one when the model counts from the bottom
        var up = e.ScreenY < ScreenY + Thumb.Y;
        Model.ScrollBy(up == Model.Inverted ? Model.Viewport : -Model.Viewport);
        e.Handled = true;
    }

    public override void ResetInteractionState() => Dragging = false;

    protected override void DrawChrome(SpriteBatch spriteBatch, Rectangle bounds)
    {
        if (TryDrawThemePart(spriteBatch, TrackRole, bounds))
            return;

        base.DrawChrome(spriteBatch, bounds);
    }

    //the thumb fills the share of the page in the extent; offset 0 is at the top, or at the bottom for a model that counts
    //from the bottom
    private void Place()
    {
        Thumb.Visible = Model.CanScroll;

        if (!Model.CanScroll || (Model.Extent <= 0))
            return;

        //a bar shorter than the least thumb is all thumb: the clamp needs its least size under its largest
        var height = Math.Clamp(Height * Model.Viewport / Model.Extent, Math.Min(MIN_THUMB, Height), Height);
        var travel = Height - height;
        var down = Model.Max == 0 ? 0 : travel * Model.Offset / Model.Max;
        var fromTop = Model.Inverted ? travel - down : down;

        Thumb.SetBounds(new Rectangle(0, fromTop, Width, height));
    }

    private void StartDrag(int screenY)
    {
        Dragging = true;
        DragOffset = screenY - (ScreenY + Thumb.Y);
    }

    private void Drag(int screenY)
    {
        if (!Dragging)
            return;

        var travel = Height - Thumb.Height;

        if (travel <= 0)
            return;

        var fromTop = Math.Clamp(screenY - DragOffset - ScreenY, 0, travel);
        var ratio = (float)fromTop / travel;
        Model.ScrollTo((int)Math.Round((Model.Inverted ? 1f - ratio : ratio) * Model.Max));
    }

    private sealed class ThumbPanel : UIPanel
    {
        private readonly HudScrollBar Bar;

        public ThumbPanel(HudScrollBar bar)
        {
            Bar = bar;
            BackgroundColor = FlatThumb;
        }

        public override void OnMouseDown(MouseDownEvent e)
        {
            if (e.Button != MouseButton.Left)
                return;

            Bar.StartDrag(e.ScreenY);
            e.Handled = true;
        }

        public override void OnMouseMove(MouseMoveEvent e) => Bar.Drag(e.ScreenY);

        public override void OnMouseUp(MouseUpEvent e) => Bar.Dragging = false;

        protected override void DrawChrome(SpriteBatch spriteBatch, Rectangle bounds)
        {
            if (TryDrawThemePart(spriteBatch, Bar.ThumbRole, bounds))
                return;

            base.DrawChrome(spriteBatch, bounds);
        }
    }
}
