#region
using Brigid.Controls.Components;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     A modal that shows the tooltips of the buttons and rows in it (<see cref="ITooltipHost" />). A modal is
///     above the HUD, so the HUD's tooltip would draw under it: the modal draws its own tooltip at the cursor, at the end of
///     its draw, with no parent, so the modal does not clip it. The tooltip shows for the element under the pointer and goes
///     with its leave.
/// </summary>
public abstract class TooltipModal : CenteredModalPanel, ITooltipHost
{
    private const int TOOLTIP_TEXT_WIDTH = 180;

    private readonly TooltipFrame Tooltip = new(TOOLTIP_TEXT_WIDTH) { Name = "tooltip" };
    private UIElement? TooltipAnchor;
    private Func<IReadOnlyList<TooltipLine>>? TooltipSource;
    private IReadOnlyList<TooltipLine> ShownLines = [];

    protected TooltipModal(string title, int width, int height, ModalFrame frame = ModalFrame.TitleRow)
        : base(title, width, height, frame) { }

    /// <summary>True while a tooltip shows for an element. Internal for the tests.</summary>
    internal bool ShowsTooltip => TooltipSource is not null;

    /// <summary>The lines of the tooltip that shows, or none. Internal for the tests.</summary>
    internal IReadOnlyList<TooltipLine> TooltipLinesShown => TooltipSource?.Invoke() ?? [];

    public void ShowTooltip(UIElement anchor, Func<IReadOnlyList<TooltipLine>> lines) => (TooltipAnchor, TooltipSource) = (anchor, lines);

    public void HideTooltip(UIElement anchor)
    {
        if (TooltipAnchor == anchor)
            (TooltipAnchor, TooltipSource) = (null, null);
    }

    public override void Hide()
    {
        (TooltipAnchor, TooltipSource) = (null, null);
        base.Hide();
    }

    public override void Draw(SpriteBatch spriteBatch)
    {
        if (!Visible)
            return;

        base.Draw(spriteBatch);

        if (TooltipSource?.Invoke() is not { Count: > 0 } lines)
            return;

        //the frame wraps its lines again only when they change
        if (!lines.SequenceEqual(ShownLines))
        {
            ShownLines = lines;
            Tooltip.SetLines(lines);
        }

        Tooltip.DrawAtCursor(spriteBatch, InputBuffer.MouseX, InputBuffer.MouseY);
    }

    public override void Dispose()
    {
        Tooltip.Dispose();
        base.Dispose();
    }
}
