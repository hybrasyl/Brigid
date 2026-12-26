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

    protected override void DrawChrome(SpriteBatch spriteBatch, Rectangle bounds)
    {
        if (TryDrawThemePart(spriteBatch, Raised ? ThemeRoles.ButtonNormal : ThemeRoles.InputSlot, bounds))
            return;

        base.DrawChrome(spriteBatch, bounds);

        var (topLeft, bottomRight) = Raised ? (LightEdge, DarkEdge) : (DarkEdge, LightEdge);
        DrawRectClipped(spriteBatch, new Rectangle(bounds.X, bounds.Y, bounds.Width, 1), topLeft);
        DrawRectClipped(spriteBatch, new Rectangle(bounds.X, bounds.Y, 1, bounds.Height), topLeft);
        DrawRectClipped(spriteBatch, new Rectangle(bounds.X, bounds.Bottom - 1, bounds.Width, 1), bottomRight);
        DrawRectClipped(spriteBatch, new Rectangle(bounds.Right - 1, bounds.Y, 1, bounds.Height), bottomRight);
    }
}
