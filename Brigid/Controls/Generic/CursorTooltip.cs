#region
using Brigid.Controls.Components;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     The tooltip of an <see cref="ITooltipHost" /> that draws it at the cursor, at the end of the host's own draw: a
///     <see cref="TooltipModal" /> and the lobby main menu. The frame has no parent, so the host does not clip it. The tooltip
///     shows for the element under the pointer and goes with its leave.
/// </summary>
internal sealed class CursorTooltip : IDisposable
{
    private readonly TooltipFrame Frame;
    private UIElement? Anchor;
    private Func<IReadOnlyList<TooltipLine>>? Source;

    public CursorTooltip(int maxTextWidth) => Frame = new TooltipFrame(maxTextWidth) { Name = "tooltip" };

    /// <summary>The lines of the tooltip that shows, or none.</summary>
    public IReadOnlyList<TooltipLine> LinesShown => Source?.Invoke() ?? [];

    public void Show(UIElement anchor, Func<IReadOnlyList<TooltipLine>> lines) => (Anchor, Source) = (anchor, lines);

    public void Hide(UIElement anchor)
    {
        if (Anchor == anchor)
            Clear();
    }

    public void Clear() => (Anchor, Source) = (null, null);

    public void Draw(SpriteBatch spriteBatch)
    {
        if (Source?.Invoke() is not { Count: > 0 } lines)
            return;

        //the frame wraps its lines again only when they change
        Frame.SetLines(lines);
        Frame.DrawAtCursor(spriteBatch, InputBuffer.MouseX, InputBuffer.MouseY);
    }

    public void Dispose() => Frame.Dispose();
}
