#region
using Brigid.Controls.Components;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>
///     The drag that moves an element of the new HUD by its grab area (BRIG-216): the floating windows by their title row
///     (<see cref="HudFloatingWindow" />) and the chat box by its tab row (<see cref="ChatBoxControl" />). A press in the grab
///     area starts it, each move gives the new place of the element in its parent, and the release says whether the element
///     moved. The owner keeps the element in its area with <see cref="Clamp" />.
/// </summary>
internal sealed class PlaceDrag
{
    private Point GrabOffset;
    private Point Start;

    /// <summary>True while the player drags the element.</summary>
    public bool IsDragging { get; private set; }

    /// <summary>Starts a drag of <paramref name="moved" /> at the press at (<paramref name="screenX" />, <paramref name="screenY" />).</summary>
    public void Begin(UIElement moved, int screenX, int screenY)
    {
        IsDragging = true;
        Start = new Point(moved.X, moved.Y);
        GrabOffset = new Point(screenX - moved.ScreenX, screenY - moved.ScreenY);
    }

    /// <summary>
    ///     The place of <paramref name="moved" /> in its parent for the pointer at (<paramref name="screenX" />,
    ///     <paramref name="screenY" />), before the owner keeps it in its area; null while no drag runs.
    /// </summary>
    public Point? PlaceAt(UIElement moved, int screenX, int screenY)
        => IsDragging
            ? new Point(screenX - GrabOffset.X - (moved.Parent?.ScreenX ?? 0), screenY - GrabOffset.Y - (moved.Parent?.ScreenY ?? 0))
            : null;

    /// <summary>
    ///     Ends the drag. Returns the place of <paramref name="moved" /> when the drag moved it, else null: a click in the
    ///     grab area that did not move the element saves nothing.
    /// </summary>
    public Point? End(UIElement moved)
    {
        if (!IsDragging)
            return null;

        IsDragging = false;
        var place = new Point(moved.X, moved.Y);

        return place != Start ? place : null;
    }

    /// <summary>Stops the drag with no move (the dispatcher reset the element).</summary>
    public void Cancel() => IsDragging = false;

    /// <summary>
    ///     The place of an element of <paramref name="size" /> at <paramref name="position" />, moved in so that it is inside
    ///     <paramref name="area" />. An element larger than the area goes to the top left of the area.
    /// </summary>
    public static Point Clamp(Point position, Point size, Rectangle area)
        => new(
            Math.Clamp(position.X, area.X, Math.Max(area.X, area.Right - size.X)),
            Math.Clamp(position.Y, area.Y, Math.Max(area.Y, area.Bottom - size.Y)));
}
