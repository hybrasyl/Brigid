using Brigid.Screens;
using Xunit;

namespace Brigid.Tests;

/// <summary>
///     BRIG-218: a list of the launcher shows up to <see cref="LauncherScreen.MAX_LIST_ROWS" /> rows, and only the rows
///     that fit in the window, so a long list stays in the window. The list scrolls through a <c>ScrollModel</c>.
/// </summary>
public sealed class LauncherListScrollTests
{
    //the server list starts at y 166 and has room for 10 rows; the window size list starts at 306 and has room for 7
    [Theory]
    [InlineData(166, LauncherScreen.MAX_LIST_ROWS)]
    [InlineData(306, 7)]
    [InlineData(470, 1)]
    public void AListShowsOnlyTheRowsThatFitInTheWindow(int top, int rows)
        => Assert.Equal(rows, LauncherScreen.VisibleListRows(top));
}
