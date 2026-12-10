#region
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Screens;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-156 D-E3: on the new HUD the status key (R) reaches the status drop-down on the Social tab of Community, not
///     the classic status picker. A classic HUD keeps its picker.
/// </summary>
public class StatusKeyTests
{
    private const int OTHER_TAB = CommunityWindowControl.SOCIAL + 1;

    [Theory]
    [InlineData(false, CommunityWindowControl.SOCIAL)]
    [InlineData(true, CommunityWindowControl.SOCIAL)]
    [InlineData(true, OTHER_TAB)]
    public void AClassicHudOpensItsStatusPicker(bool communityOpen, int shownTab)
        => Assert.Equal(WorldScreen.StatusKeyUse.ClassicPicker, WorldScreen.StatusKeyUseOf(false, communityOpen, shownTab));

    [Theory]
    [InlineData(CommunityWindowControl.SOCIAL)]
    [InlineData(OTHER_TAB)]
    public void OnTheNewHudAClosedCommunityOpens(int shownTab)
        => Assert.Equal(WorldScreen.StatusKeyUse.OpenCommunity, WorldScreen.StatusKeyUseOf(true, false, shownTab));

    [Fact]
    public void OnTheNewHudAnOpenCommunityOnAnotherTabShowsTheSocialTab()
        => Assert.Equal(WorldScreen.StatusKeyUse.ShowSocialTab, WorldScreen.StatusKeyUseOf(true, true, OTHER_TAB));

    [Fact]
    public void OnTheNewHudACommunityThatShowsTheSocialTabCloses()
        => Assert.Equal(WorldScreen.StatusKeyUse.CloseCommunity, WorldScreen.StatusKeyUseOf(true, true, CommunityWindowControl.SOCIAL));
}
