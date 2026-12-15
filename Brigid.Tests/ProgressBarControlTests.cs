#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Data.AssetPacks;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using SkiaSharp;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-217: the progress bar primitive. Its fill is clamped to 0 to 1, and the bar clips its fill at that fraction,
///     with 1 px at least for a low value and 1 px short for a high value; the flat fill is inside the border; the gaps
///     of its segments are at even fractions of its width. The public bar draws the progress roles, and its flat fill is
///     the selected-text colour. The meters of the new HUD are progress bars too (<see cref="HudMeterTests" />).
/// </summary>
public class ProgressBarControlTests
{
    [Fact]
    public void ThePublicBarTakesTheProgressRolesAndTheSelectedTextFill()
    {
        using var bar = new ProgressBarControl(40, 8);

        Assert.Equal(ThemeRoles.ProgressTrack, bar.TrackRole);
        Assert.Equal(ThemeRoles.ProgressFill, bar.FillRole);
        Assert.Null(bar.FlatFill);

        //the flat look of the slider: the groove, outlined in the border colour
        Assert.Equal(DialogPalette.Groove, bar.BackgroundColor);
        Assert.Equal(ThemeRoles.Border, bar.BorderRole);
        Assert.Equal((40, 8), (bar.Width, bar.Height));
        Assert.Equal(0f, bar.Fraction);
        Assert.False(bar.IsHitTestVisible);
    }

    [Theory]
    [InlineData(0.25f, 0.25f)]
    [InlineData(1.5f, 1f)]
    [InlineData(-0.5f, 0f)]
    [InlineData(float.NaN, 0f)]
    [InlineData(float.PositiveInfinity, 1f)]
    public void TheFillIsClampedToZeroToOne(float fill, float expected)
    {
        using var bar = new ProgressBarControl(40, 8);

        bar.SetFill(fill);

        Assert.Equal(expected, bar.Fraction);
    }

    //the fill art keeps the size of the bar, and the value clips it
    [Theory]
    [InlineData(0f, 0)]
    [InlineData(0.5f, 102)]
    [InlineData(1f, 203)]
    [InlineData(2f, 203)]
    [InlineData(1f / 1500, 1)]
    [InlineData(1499f / 1500, 202)]
    public void TheFillIsClippedAtTheFractionFromTheLeft(float fraction, int width)
    {
        var bounds = new Rectangle(4, 401, 203, 16);

        Assert.Equal(bounds with { Width = width }, ProgressBarControl.FillIn(bounds, fraction));
    }

    //the flat fill does not cover the border
    [Fact]
    public void TheFlatFillIsInsideTheBorder()
        => Assert.Equal(new Rectangle(5, 402, 201, 14), ProgressBarControl.FlatFillArea(new Rectangle(4, 401, 203, 16)));

    //a theme with a sliced progress.track and no progress.fill: the flat fill painted over the track's border. The widest
    //inset is not the answer: slices of 6, 1, 6, 1 on a 10 px bar would leave a fill of -2 px
    [Fact]
    public void ASliceHasFourInsetsAndItsBorderIsTheWidest()
    {
        var slice = new SKRectI(24, 4, 24, 4);

        Assert.Equal(new SKRectI(6, 1, 6, 1), ThemeLayout.LayoutSliceInsets(slice, 64, 16, 4f));
        Assert.Equal(6, ThemeLayout.LayoutSliceBorder(slice, 64, 16, 4f));
    }

    //slices of 6 px on the 10 px loading bar left no inside, and the bar showed no progress
    [Fact]
    public void ABarWithNoRoomInsideTheThemeInsetsTakesTheFlatArea()
    {
        var bounds = new Rectangle(23, 44, 264, 10);

        Assert.Equal(new Rectangle(29, 45, 252, 8), ProgressBarControl.FlatFillAreaIn(bounds, new Rectangle(29, 45, 252, 8)));
        Assert.Equal(ProgressBarControl.FlatFillArea(bounds), ProgressBarControl.FlatFillAreaIn(bounds, new Rectangle(29, 50, 252, -2)));
        Assert.Equal(ProgressBarControl.FlatFillArea(bounds), ProgressBarControl.FlatFillAreaIn(bounds, null));
    }

    [Fact]
    public void TheGapsOfTheSegmentsAreAtEvenFractionsOfTheWidth()
    {
        var bounds = new Rectangle(4, 472, 632, 8);

        Assert.Equal(4 + 32, ProgressBarControl.GapAt(bounds, 1, 20));
        Assert.Equal(4 + 316, ProgressBarControl.GapAt(bounds, 10, 20));
        Assert.Equal(4 + 600, ProgressBarControl.GapAt(bounds, 19, 20));
    }
}

/// <summary>
///     BRIG-217: the flat fill of a bar whose theme draws the track and not the fill. The pure area had a test, and the
///     draw did not: the suite stayed green with the fill back on the flat area, over the border art.
/// </summary>
[Collection("FontEngine")]
public sealed class ProgressBarThemeTests : IDisposable
{
    private UiThemePack? Theme;

    public void Dispose()
    {
        AssetPackRegistry.SetUiThemeForTests(null);
        Theme?.Dispose();
    }

    [Fact]
    public void TheFlatFillOfAThemedTrackIsInsideItsInsets()
    {
        Theme = UiThemeTests.BuildPack(
            """{ "density": 4, "parts": { "progress.track": { "file": "t.png", "slice": [24, 4, 24, 4] } } }""",
            ("t.png", UiThemeTests.Png(64, 16)));
        AssetPackRegistry.SetUiThemeForTests(Theme);

        using var bar = new ProgressBarControl(40, 8) { UseTheme = true };
        var bounds = new Rectangle(0, 0, 40, 8);

        Assert.Equal(new Rectangle(6, 1, 28, 6), bar.FillAreaOf(bounds, true));
        Assert.Equal(ProgressBarControl.FlatFillArea(bounds), bar.FillAreaOf(bounds, false));
    }
}
