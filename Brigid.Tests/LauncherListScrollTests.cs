using Brigid.Screens;
using Xunit;

namespace Brigid.Tests;

/// <summary>
///     BRIG-218: a list of the launcher shows up to <see cref="LauncherScreen.MAX_LIST_ROWS" /> rows and scrolls, so a long
///     server list stays in the window. The scroll stops at both ends, and a list opens with its selection in view.
/// </summary>
public sealed class LauncherListScrollTests
{
    private const int MAX = LauncherScreen.MAX_LIST_ROWS;

    [Theory]
    [InlineData(-1, 25, 0)]
    [InlineData(5, 25, 5)]
    [InlineData(99, 25, 25 - MAX)]
    [InlineData(3, MAX, 0)]
    [InlineData(3, 2, 0)]
    [InlineData(3, 0, 0)]
    public void TheScrollStopsAtBothEnds(int scroll, int count, int expected)
        => Assert.Equal(expected, LauncherScreen.ClampListScroll(scroll, count));

    [Theory]
    [InlineData(0, 25, 0)]
    [InlineData(MAX - 1, 25, 0)]
    [InlineData(MAX, 25, 1)]
    [InlineData(24, 25, 25 - MAX)]
    [InlineData(-1, 25, 0)]
    public void AListOpensWithItsSelectionInView(int selected, int count, int expected)
    {
        var first = LauncherScreen.OpenListScroll(selected, count);

        Assert.Equal(expected, first);

        if (selected >= 0)
            Assert.InRange(selected, first, first + MAX - 1);
    }
}
