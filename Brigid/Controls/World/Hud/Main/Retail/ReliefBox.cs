#region
using Brigid.Controls.Components;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.World.Hud.Main.Retail;

/// <summary>
///     A box that looks raised (the caption of a stat) or inset (its value). It draws the theme's button part or its text
///     field part, else a flat fill with a light edge and a dark edge.
/// </summary>
internal sealed class ReliefBox : UIPanel
{
    private static readonly Color LightEdge = new(104, 108, 126);
    private static readonly Color DarkEdge = new(4, 5, 8);

    public ReliefBox(string name, bool raised)
    {
        Name = name;
        Raised = raised;
        IsHitTestVisible = false;
        BackgroundColor = raised ? DialogPalette.ButtonIdleFill : DialogPalette.SlotFill;
    }

    public bool Raised { get; }

    /// <summary>The line of text in <paramref name="box" />, <paramref name="pad" /> px in from each side.</summary>
    public static Rectangle TextIn(Rectangle box, int pad)
        => new(box.X + pad, box.Y + RetailHudRects.TEXT_TOP, box.Width - 2 * pad, TextRenderer.CHAR_HEIGHT);

    protected override void DrawChrome(SpriteBatch spriteBatch, Rectangle bounds)
    {
        if (TryDrawThemePart(spriteBatch, Raised ? ThemeRoles.ButtonNormal : ThemeRoles.InputSlot, bounds))
            return;

        base.DrawChrome(spriteBatch, bounds);

        var (topLeft, bottomRight) = Raised ? (LightEdge, DarkEdge) : (DarkEdge, LightEdge);
        DrawBorderClipped(spriteBatch, bounds, topLeft, bottomRight);
    }
}
