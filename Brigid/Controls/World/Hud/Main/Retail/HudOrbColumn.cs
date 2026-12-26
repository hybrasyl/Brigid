#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.World.Hud.Main.Retail;

/// <summary>
///     The health or mana column of Regular (BRIG-156 D-E12): a tube of orbs that fills from the bottom, as on retail. The
///     theme part of the fill is the full column, clipped at the value, over the part of the track. With no part for the fill,
///     each orb shows its colour under the fill line and a dim shade above it. The colour carries meaning, so it stays literal.
/// </summary>
internal sealed class HudOrbColumn : UIPanel
{
    /// <summary>The orbs of the tube.</summary>
    public const int ORBS = 8;

    private const int ORB = 13;
    private const int PITCH = 14;
    private const float DIM = 0.3f;

    //the span of each row of an orb, from its left edge
    private static readonly (int X, int Width)[] Spans = Enumerable.Range(0, ORB).Select(SpanOf).ToArray();

    private readonly string FillRole;
    private readonly Color Fill;

    public HudOrbColumn(string name, string fillRole, Color fill)
    {
        Name = name;
        FillRole = fillRole;
        Fill = fill;
        BackgroundColor = DialogPalette.MeterTrack;
        BorderColor = DialogPalette.Divider;
    }

    /// <summary>The part of the column that is full, from 0 to 1.</summary>
    public float Fraction { get; private set; }

    /// <summary>Fills <paramref name="current" /> of <paramref name="max" />; a maximum of 0 gives an empty column.</summary>
    public void SetFill(uint current, uint max) => Fraction = HudMeter.FractionOf(current, max);

    /// <summary>
    ///     The full part of <paramref name="bounds" /> at <paramref name="fraction" />, from the bottom
    ///     (<see cref="ProgressBarControl.FillLength" />).
    /// </summary>
    internal static Rectangle FillIn(Rectangle bounds, float fraction)
    {
        var height = ProgressBarControl.FillLength(bounds.Height, fraction);

        return new Rectangle(bounds.X, bounds.Bottom - height, bounds.Width, height);
    }

    /// <summary>The square of orb <paramref name="index" />, from the top, in <paramref name="bounds" />.</summary>
    internal static Rectangle OrbIn(Rectangle bounds, int index)
    {
        var top = bounds.Y + (bounds.Height - (ORBS * PITCH - (PITCH - ORB))) / 2;

        return new Rectangle(bounds.X + (bounds.Width - ORB) / 2, top + index * PITCH, ORB, ORB);
    }

    /// <summary>The span of the row <paramref name="y" /> of an orb, from its left edge.</summary>
    internal static (int X, int Width) SpanOf(int y)
    {
        const float RADIUS = ORB / 2f;
        var offset = y + 0.5f - RADIUS;
        var half = (int)MathF.Round(MathF.Sqrt(RADIUS * RADIUS - offset * offset) - 0.5f);

        return (ORB / 2 - half, 2 * half + 1);
    }

    protected internal override Color? DrawnBorderColor => ThemeColor(ThemeRoles.Divider);

    protected override void DrawChrome(SpriteBatch spriteBatch, Rectangle bounds)
    {
        if (!TryDrawThemePart(spriteBatch, ThemeRoles.HudOrbColumnTrack, bounds))
            base.DrawChrome(spriteBatch, bounds);

        if (TryDrawThemePart(spriteBatch, FillRole, bounds, shown: FillIn(bounds, Fraction)))
            return;

        //the fill runs over the orbs, not the tube, so each part of the value moves the line
        var orbs = Rectangle.Union(OrbIn(bounds, 0), OrbIn(bounds, ORBS - 1));
        var line = FillIn(orbs, Fraction).Y;

        for (var i = 0; i < ORBS; i++)
        {
            var orb = OrbIn(bounds, i);

            for (var y = 0; y < ORB; y++)
            {
                var (x, width) = Spans[y];
                DrawRectClipped(spriteBatch, new Rectangle(orb.X + x, orb.Y + y, width, 1), orb.Y + y >= line ? Fill : Color.Lerp(DialogPalette.MeterTrack, Fill, DIM));
            }
        }
    }
}
