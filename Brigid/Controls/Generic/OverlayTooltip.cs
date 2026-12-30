#region
using Brigid.Controls.Components;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     The tooltip of an <see cref="ITooltipHost" /> that draws it at the end of its own draw, over all of its content: a
///     <see cref="TooltipModal" /> and the lobby main menu. The frame has no parent, so the host does not clip it. The tooltip
///     shows for the element under the pointer and goes with its leave. It draws at the cursor, or with
///     <c>aboveAnchor</c> over the element, as the new HUD shows the tooltip of a button in the lower half of the screen.
/// </summary>
internal sealed class OverlayTooltip : IDisposable
{
    /// <summary>The width of the wrapped text.</summary>
    public const int TEXT_WIDTH = 180;

    //the space between the element and a tooltip over it
    private const int ANCHOR_GAP = 3;

    private readonly bool AboveAnchor;
    private readonly TooltipFrame Frame = new(TEXT_WIDTH) { Name = "tooltip" };
    private UIElement? Anchor;
    private Func<IReadOnlyList<TooltipLine>>? Source;

    public OverlayTooltip(bool aboveAnchor = false) => AboveAnchor = aboveAnchor;

    /// <summary>The lines of the tooltip that shows, or none.</summary>
    public IReadOnlyList<TooltipLine> LinesShown => Source?.Invoke() ?? [];

    public void Show(UIElement anchor, Func<IReadOnlyList<TooltipLine>> lines) => (Anchor, Source) = (anchor, lines);

    /// <summary>Hides the tooltip of <paramref name="anchor" />. False when it does not show.</summary>
    public bool Hide(UIElement anchor)
    {
        if (Anchor != anchor)
            return false;

        Clear();

        return true;
    }

    public void Clear() => (Anchor, Source) = (null, null);

    public void Draw(SpriteBatch spriteBatch)
    {
        if (Place() is not { } frame)
            return;

        frame.Visible = true;
        frame.Draw(spriteBatch);
    }

    /// <summary>
    ///     Sets the lines of the frame and places it, at the cursor or over the element. Null when no tooltip shows. Internal
    ///     for the tests.
    /// </summary>
    internal TooltipFrame? Place()
    {
        if (Anchor is null || Source?.Invoke() is not { Count: > 0 } lines)
            return null;

        //the frame wraps its lines again only when they change
        Frame.SetLines(lines);

        if (AboveAnchor)
            Frame.PlaceAbove(new Rectangle(Anchor.ScreenX, Anchor.ScreenY, Anchor.Width, Anchor.Height), ANCHOR_GAP);
        else
            Frame.PlaceAtCursor(InputBuffer.MouseX, InputBuffer.MouseY);

        return Frame;
    }

    public void Dispose() => Frame.Dispose();
}
