#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Definitions;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>
///     A small framed window of the new HUD that floats above its panels and under every popup (BRIG-186, the movable
///     inventory first): <see cref="MainHudControl.AddFloatingWindow" /> puts it in the HUD, so it hides with the HUD. It draws
///     the <c>frame.panel</c> part as <see cref="HudPanel" /> does and has one size under any theme. The title row has X at
///     the left end, then a dock button when the window has one (<see cref="ThemeRoles.IconPanelDock" />: back to the
///     panel), and the title centred. The player drags the window by its title row; it stays inside the area of its parent.
///     A fixed window (<see cref="Fixed" />, the Trade window of BRIG-199) has no X and no dock button and does not move: its
///     owner places and closes it.
///     The content fills the inside of the frame, title row included, and lets a press on its background through, so a
///     press in the title row that hits no button moves the window. A drop or a wheel turn on the window goes to the content.
/// </summary>
internal sealed class HudFloatingWindow : FramePanel
{
    public const int PADDING = TitleRowSizes.PADDING;
    public const int TITLE_HEIGHT = TitleRowSizes.HEIGHT;
    public const int TITLE_BUTTON_SIZE = TitleRowSizes.BUTTON;
    private const int BUTTON_GAP = TitleRowSizes.GAP;

    private readonly UILabel Title;
    private Point GrabOffset;
    private Point DragStart;
    private bool Dragging;
    private readonly bool Moves;

    /// <param name="name">The name of the window.</param>
    /// <param name="title">The title.</param>
    /// <param name="contentSize">The size of the content, title row included; the window adds the frame padding.</param>
    /// <param name="docks">True for a dock button after the X.</param>
    /// <param name="titleClear">The space that the title keeps clear at each end of the title row, for the buttons there.</param>
    public HudFloatingWindow(string name, string title, Point contentSize, bool docks, int titleClear)
        : this(name, title, contentSize, docks, titleClear, fixedPlace: false) { }

    private HudFloatingWindow(string name, string title, Point contentSize, bool docks, int titleClear, bool fixedPlace)
    {
        Name = name;
        Visible = false;
        UseTheme = true;
        Moves = !fixedPlace;
        SetBounds(new Rectangle(0, 0, contentSize.X + 2 * PADDING, contentSize.Y + 2 * PADDING));

        var buttonY = PADDING + (TITLE_HEIGHT - TITLE_BUTTON_SIZE) / 2;

        if (!fixedPlace)
        {
            var close = new TextButton("X", TITLE_BUTTON_SIZE, TITLE_BUTTON_SIZE) { Name = "close", X = PADDING, Y = buttonY, TooltipLines = ButtonTooltip.Text("Close") };
            close.Clicked += () => CloseRequested?.Invoke();
            AddChild(close);
        }

        if (docks)
        {
            DockButton = new IconButton(
                ThemeRoles.IconPanelDock,
                new Rectangle(PADDING + TITLE_BUTTON_SIZE + BUTTON_GAP, buttonY, TITLE_BUTTON_SIZE, TITLE_BUTTON_SIZE))
            {
                Name = "dock",
                TooltipLines = ButtonTooltip.Text("Dock")
            };

            DockButton.Clicked += () => DockRequested?.Invoke();
            AddChild(DockButton);
        }

        Title = new UILabel
        {
            Name = "title",
            Text = title,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };

        Title.SetBounds(new Rectangle(PADDING + titleClear, PADDING, Math.Max(0, Width - 2 * (PADDING + titleClear)), TITLE_HEIGHT));
        Title.SetForegroundRole(ThemeRoles.TextTitle);
        AddChild(Title);

        ContentBounds = new Rectangle(PADDING, PADDING, contentSize.X, contentSize.Y);
    }

    /// <summary>A fixed window: no X, no dock button, and no drag; the title is centred on the whole title row.</summary>
    public static HudFloatingWindow Fixed(string name, string title, Point contentSize)
        => new(name, title, contentSize, docks: false, titleClear: 0, fixedPlace: true);

    /// <summary>The dock button, or null for a window with none.</summary>
    public IconButton? DockButton { get; }

    /// <summary>The place of the content, in the window: inside the frame, title row included.</summary>
    public Rectangle ContentBounds { get; }

    /// <summary>The content, or null.</summary>
    public UIElement? Content { get; private set; }

    /// <summary>True while the player drags the window.</summary>
    internal bool IsDragging => Dragging;

    /// <summary>X: the owner hides the window.</summary>
    public event Action? CloseRequested;

    /// <summary>The dock button: the owner puts the panel back in place of the window.</summary>
    public event Action? DockRequested;

    /// <summary>A drag of the window ended at its new place, in the parent.</summary>
    public event Action<Point>? Moved;

    /// <summary>
    ///     Puts the content in the window at <see cref="ContentBounds" />. The content lets a press on its background
    ///     through, so the title row moves the window.
    /// </summary>
    public void SetContent(UIElement content)
    {
        content.IsPassThrough = true;
        content.SetBounds(ContentBounds);
        AddChild(content);
        Content = content;
    }

    /// <summary>
    ///     The place of a window of <paramref name="size" /> at <paramref name="position" />, moved in so that it is inside
    ///     <paramref name="area" />. A window larger than the area goes to its top left.
    /// </summary>
    public static Point Clamp(Point position, Point size, Point area)
        => new(Math.Clamp(position.X, 0, Math.Max(0, area.X - size.X)), Math.Clamp(position.Y, 0, Math.Max(0, area.Y - size.Y)));

    /// <summary>Moves the window to <paramref name="position" /> in its parent, kept inside the parent.</summary>
    public void MoveTo(Point position)
    {
        var area = Parent is { } parent ? new Point(parent.Width, parent.Height) : new Point(int.MaxValue, int.MaxValue);
        var place = Clamp(position, new Point(Width, Height), area);

        X = place.X;
        Y = place.Y;
    }

    public override void OnMouseDown(MouseDownEvent e)
    {
        if ((e.Button != MouseButton.Left) || !Moves)
            return;

        var localY = e.ScreenY - ScreenY;

        if ((localY < PADDING) || (localY >= PADDING + TITLE_HEIGHT))
            return;

        Dragging = true;
        DragStart = new Point(X, Y);
        GrabOffset = new Point(e.ScreenX - ScreenX, e.ScreenY - ScreenY);
        e.Handled = true;
    }

    public override void OnMouseMove(MouseMoveEvent e)
    {
        if (!Dragging)
            return;

        var parentX = Parent?.ScreenX ?? 0;
        var parentY = Parent?.ScreenY ?? 0;
        MoveTo(new Point(e.ScreenX - GrabOffset.X - parentX, e.ScreenY - GrabOffset.Y - parentY));
    }

    public override void OnMouseUp(MouseUpEvent e)
    {
        if (!Dragging)
            return;

        Dragging = false;

        //a click on the title row that did not move the window saves nothing
        if (new Point(X, Y) != DragStart)
            Moved?.Invoke(new Point(X, Y));
    }

    public override void ResetInteractionState()
    {
        Dragging = false;
        base.ResetInteractionState();
    }

    //a drop on the frame or the title goes to the content, as a drop on the content does
    public override void OnDragDrop(DragDropEvent e)
    {
        if (Content is { } content && !e.Handled)
            content.OnDragDrop(e);
    }

    //the content scrolls with the wheel anywhere on the window; a turn that it does not use stops here, not at the world
    public override void OnMouseScroll(MouseScrollEvent e)
    {
        if (Content is { } content && !e.Handled)
            content.OnMouseScroll(e);

        e.Handled = true;
    }
}
