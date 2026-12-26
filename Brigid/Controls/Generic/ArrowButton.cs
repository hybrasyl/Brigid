#region
using Brigid.Controls.Components;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>A small button with a flat arrow on the button parts of the theme.</summary>
internal sealed class ArrowButton : ButtonBase
{
    private const int GLYPH_WIDTH = 5;

    private readonly ArrowDirection Direction;

    public ArrowButton(ArrowDirection direction)
    {
        Direction = direction;
        BorderColor = DialogPalette.FrameBorder;
    }

    protected internal override Color? DrawnBackgroundColor => DialogPalette.ButtonFill(Enabled && Pressed, Enabled && Hovered);

    protected internal override Color? DrawnBorderColor => ThemeColor(Enabled ? ThemeRoles.Border : ThemeRoles.Divider);

    protected override void DrawChrome(SpriteBatch spriteBatch, Rectangle bounds)
    {
        base.DrawChrome(spriteBatch, bounds);
        DrawArrowClipped(spriteBatch, bounds, Direction, GLYPH_WIDTH, ThemeColor(Enabled ? ThemeRoles.Text : ThemeRoles.TextDisabled));
    }

    public override void OnClick(ClickEvent e)
    {
        if (e.Button == MouseButton.Left)
            PerformClick();

        e.Handled = true;
    }
}
