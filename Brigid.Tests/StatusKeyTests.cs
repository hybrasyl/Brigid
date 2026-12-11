#region
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Screens;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-156 D-E3: on the new HUD the status key (R) reaches the status drop-down on the Social tab of Community, not
///     the classic status picker. R shows the Social tab of an open window that shows another tab; else it opens or closes
///     the window, which opens on the Social tab.
/// </summary>
public class StatusKeyTests
{
    private const int OTHER_TAB = CommunityWindowControl.SOCIAL + 1;

    [Fact]
    public void AnOpenCommunityOnAnotherTabShowsTheSocialTab()
        => Assert.True(WorldScreen.StatusKeyShowsSocialTab(true, OTHER_TAB));

    [Theory]
    [InlineData(false, CommunityWindowControl.SOCIAL)]
    [InlineData(false, OTHER_TAB)]
    [InlineData(true, CommunityWindowControl.SOCIAL)]
    public void EveryOtherStateOpensOrClosesTheWindow(bool communityOpen, int shownTab)
        => Assert.False(WorldScreen.StatusKeyShowsSocialTab(communityOpen, shownTab));
}
