#region
using Brigid.Controls.Components;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     A modal that shows the tooltips of the buttons and rows in it (<see cref="ITooltipHost" />). A modal is
///     above the HUD, so the HUD's tooltip would draw under it: the modal draws its own tooltip at the cursor, at the end of
///     its draw (<see cref="CursorTooltip" />).
/// </summary>
public abstract class TooltipModal : CenteredModalPanel, ITooltipHost
{
    private const int TOOLTIP_TEXT_WIDTH = 180;

    private readonly CursorTooltip Tooltip = new(TOOLTIP_TEXT_WIDTH);

    protected TooltipModal(string title, int width, int height, ModalFrame frame = ModalFrame.TitleRow)
        : base(title, width, height, frame) { }

    /// <summary>The lines of the tooltip that shows, or none. Internal for the tests.</summary>
    internal IReadOnlyList<TooltipLine> TooltipLinesShown => Tooltip.LinesShown;

    public void ShowTooltip(UIElement anchor, Func<IReadOnlyList<TooltipLine>> lines) => Tooltip.Show(anchor, lines);

    public void HideTooltip(UIElement anchor) => Tooltip.Hide(anchor);

    public override void Hide()
    {
        Tooltip.Clear();
        base.Hide();
    }

    public override void Draw(SpriteBatch spriteBatch)
    {
        if (!Visible)
            return;

        base.Draw(spriteBatch);
        Tooltip.Draw(spriteBatch);
    }

    public override void Dispose()
    {
        Tooltip.Dispose();
        base.Dispose();
    }
}
