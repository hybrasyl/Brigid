#region
using Brigid.Controls.Generic;
using Brigid.Controls.World.ViewPort;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-217: the map loading window is a framed primitive at the size of the legacy <c>_nloadm</c> panel, with a title
///     and a progress bar inside its margin, made with no game data. Its pacing is the legacy pacing: a show starts the
///     bar at its value, the cosmetic fill eases toward 90 % while the window shows, and a real progress sets the bar.
/// </summary>
public class MapLoadingBarTests
{
    [Fact]
    public void TheWindowHasTheLegacySizeAndItsContentIsInsideTheMargin()
    {
        using var window = new MapLoadingBar();

        Assert.Equal((310, 87), (window.Width, window.Height));
        Assert.False(window.Visible);
        Assert.Equal(true, window.UseTheme);

        foreach (var child in window.Children)
        {
            Assert.True(child.X >= MapLoadingBar.MARGIN, $"{child.Name} starts left of the margin");
            Assert.True(child.Y >= MapLoadingBar.MARGIN, $"{child.Name} starts above the margin");
            Assert.True(child.X + child.Width <= window.Width - MapLoadingBar.MARGIN, $"{child.Name} ends right of the margin");
            Assert.True(child.Y + child.Height <= window.Height - MapLoadingBar.MARGIN, $"{child.Name} ends below the margin");
        }

        Assert.IsType<DisplayTitle>(window.FindChild<DisplayTitle>("title"));
        Assert.Same(window.Bar, window.FindChild<ProgressBarControl>("bar"));
    }

    [Fact]
    public void ShowSetsTheStartValueAndHideHides()
    {
        using var window = new MapLoadingBar();

        window.Show(0.3f);

        Assert.True(window.Visible);
        Assert.Equal(0.3f, window.Bar.Fraction);

        window.Hide();

        Assert.False(window.Visible);
    }

    [Fact]
    public void TheCosmeticFillEasesTowardNinetyPercentWhileShown()
    {
        using var window = new MapLoadingBar();

        //a hidden window does not move
        window.Tick(1000);
        Assert.Equal(0f, window.Bar.Fraction);

        window.Show();
        window.Tick(1500);
        var oneTau = window.Bar.Fraction;

        Assert.Equal(0.9f * (1f - MathF.Exp(-1f)), oneTau, 4);

        window.Tick(60_000);

        Assert.True(window.Bar.Fraction > oneTau);
        Assert.True(window.Bar.Fraction <= 0.9f);
    }

    //a world transfer shows the window again while it eases; the cosmetic time starts again from the new value
    [Fact]
    public void ASecondShowRestartsTheCosmeticFill()
    {
        using var window = new MapLoadingBar();

        window.Show();
        window.Tick(60_000);
        Assert.True(window.Bar.Fraction > 0.89f);

        window.Show();
        Assert.Equal(0f, window.Bar.Fraction);

        window.Tick(1500);
        Assert.Equal(0.9f * (1f - MathF.Exp(-1f)), window.Bar.Fraction, 4);
    }

    [Fact]
    public void ARealProgressSetsTheBar()
    {
        using var window = new MapLoadingBar();
        window.Show();

        window.SetProgress(1f);
        Assert.Equal(1f, window.Bar.Fraction);

        window.SetProgress(2f);
        Assert.Equal(1f, window.Bar.Fraction);
    }
}
