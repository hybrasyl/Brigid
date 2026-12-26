#region
using Brigid.Controls.Components;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     A primitive, asset-free progress bar (BRIG-217): a track, and a fill from the left to a fraction from 0 to 1. A themed
///     bar draws the part of its track role at the full bar, and the part of its fill role at the full bar clipped at the
///     fraction, so the fill art does not stretch. With no part, the flat look: a track fill with a 1 px border, and the flat
///     fill colour inside the border. A flat fill shows the gaps between its <see cref="Segments" /> over the full bar; a
///     theme that gives a fill part gives its segments in its art. A bar does not take the mouse.
///     <para>
///         The bar of the public constructor draws <see cref="ThemeRoles.ProgressTrack" /> and
///         <see cref="ThemeRoles.ProgressFill" />. Its flat look is the look of the slider: the
///         <see cref="DialogPalette.Groove" /> track, its border in the <see cref="ThemeRoles.Border" /> colour, and a fill in
///         the <see cref="ThemeRoles.TextSelected" /> colour. A subclass gives other roles, its own track and border, and a
///         flat fill colour that carries meaning, as the meters of the new HUD do.
///     </para>
/// </summary>
public class ProgressBarControl : UIPanel
{
    /// <param name="width">The width of the bar.</param>
    /// <param name="height">The height of the bar.</param>
    public ProgressBarControl(int width, int height)
        : this(ThemeRoles.ProgressTrack, ThemeRoles.ProgressFill, null, DialogPalette.Groove, ThemeRoles.Border)
    {
        Width = width;
        Height = height;
    }

    /// <param name="trackRole">The theme part of the empty bar.</param>
    /// <param name="fillRole">The theme part of the fill.</param>
    /// <param name="flatFill">The colour of the flat fill, or null for the <see cref="ThemeRoles.TextSelected" /> colour.</param>
    /// <param name="flatTrack">The colour of the flat track.</param>
    /// <param name="borderRole">The colour role of the flat border.</param>
    protected ProgressBarControl(string trackRole, string fillRole, Color? flatFill, Color flatTrack, string borderRole)
    {
        TrackRole = trackRole;
        FillRole = fillRole;
        FlatFill = flatFill;
        BorderRole = borderRole;
        BackgroundColor = flatTrack;
        IsHitTestVisible = false;
    }

    /// <summary>The theme part of the empty bar.</summary>
    public string TrackRole { get; }

    /// <summary>The theme part of the fill.</summary>
    public string FillRole { get; set; }

    /// <summary>The colour of the flat fill, or null for the <see cref="ThemeRoles.TextSelected" /> colour.</summary>
    public Color? FlatFill { get; set; }

    /// <summary>The number of segments; 1 or less shows no gaps.</summary>
    public int Segments { get; init; } = 1;

    /// <summary>The filled part of the bar, from 0 to 1.</summary>
    public float Fraction { get; private set; }

    /// <summary>The colour role of the flat border.</summary>
    public string BorderRole { get; }

    //the flat border is part of the look
    protected internal override Color? DrawnBorderColor => ThemeColor(BorderRole);

    /// <summary>Sets the fill to <paramref name="fraction" />, clamped to 0 to 1; NaN gives an empty bar.</summary>
    public void SetFill(float fraction) => Fraction = float.IsNaN(fraction) ? 0 : Math.Clamp(fraction, 0f, 1f);

    /// <summary>The filled part of <paramref name="area" /> at <paramref name="fraction" />, from the left.</summary>
    internal static Rectangle FillIn(Rectangle area, float fraction) => area with { Width = FillLength(area.Width, fraction) };

    /// <summary>
    ///     The filled part of <paramref name="length" /> px at <paramref name="fraction" />. A fraction between 0 and 1 fills
    ///     1 px at least and leaves 1 px at least, so a low value does not look empty and a high value does not look full.
    /// </summary>
    internal static int FillLength(int length, float fraction)
    {
        fraction = Math.Clamp(fraction, 0f, 1f);
        var filled = (int)MathF.Round(length * fraction);

        return (fraction > 0) && (fraction < 1) && (length > 1) ? Math.Clamp(filled, 1, length - 1) : filled;
    }

    /// <summary>The area of the flat fill: the bar inside its 1 px border.</summary>
    internal static Rectangle FlatFillArea(Rectangle bounds) => new(bounds.X + 1, bounds.Y + 1, bounds.Width - 2, bounds.Height - 2);

    /// <summary>
    ///     The area of the flat fill on a track: inside the four insets of a sliced theme track
    ///     (<paramref name="themeInside" />), so the fill does not paint over the border art; else <see cref="FlatFillArea" />.
    ///     A bar that is too small for the insets has no inside, and takes the flat area, so it still shows its progress.
    /// </summary>
    internal static Rectangle FlatFillAreaIn(Rectangle bounds, Rectangle? themeInside)
        => themeInside is { Width: > 0, Height: > 0 } inside ? inside : FlatFillArea(bounds);

    /// <summary>
    ///     The area of the flat fill of this bar: inside the insets of the track part when the theme drew it
    ///     (<paramref name="themedTrack" />), else inside the flat border (<see cref="FlatFillAreaIn" />).
    /// </summary>
    internal Rectangle FillAreaOf(Rectangle bounds, bool themedTrack)
        => FlatFillAreaIn(bounds, themedTrack && TryGetThemeInside(TrackRole, bounds, out var inside) ? inside : null);

    /// <summary>
    ///     The x of gap <paramref name="index" /> (from 1 to <paramref name="segments" /> - 1) between the segments of
    ///     <paramref name="area" />, a 1 px line at the end of each segment but the last. The segments share the width, and the
    ///     gaps are at its even fractions.
    /// </summary>
    internal static int GapAt(Rectangle area, int index, int segments) => area.X + (int)MathF.Round((float)area.Width * index / segments);

    protected override void DrawChrome(SpriteBatch spriteBatch, Rectangle bounds)
    {
        var themedTrack = TryDrawThemePart(spriteBatch, TrackRole, bounds);

        if (!themedTrack)
            DrawFlatChrome(spriteBatch, bounds);

        if (TryDrawThemePart(spriteBatch, FillRole, bounds, shown: FillIn(bounds, Fraction)))
            return;

        var area = FillAreaOf(bounds, themedTrack);

        //a bar of 2 px or less has no room inside its border
        if ((area.Width <= 0) || (area.Height <= 0))
            return;

        var fill = FillIn(area, Fraction);

        if (fill.Width > 0)
            DrawRectClipped(spriteBatch, fill, FlatFill ?? ThemeColor(ThemeRoles.TextSelected));

        if (Segments <= 1)
            return;

        var gap = ThemeColor(BorderRole);

        for (var i = 1; i < Segments; i++)
            DrawRectClipped(spriteBatch, new Rectangle(GapAt(area, i, Segments), area.Y, 1, area.Height), gap);
    }
}
