#region
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Screens;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-156 D-E3: on the new HUD the status key (R) reaches the status drop-down on the Social tab of Community, not
///     the classic status picker.
/// </summary>
public class StatusKeyTests
{
    private const int OTHER_TAB = CommunityWindowControl.SOCIAL + 1;

    [Theory]
    [InlineData(CommunityWindowControl.SOCIAL)]
    [InlineData(OTHER_TAB)]
    public void AClosedCommunityOpens(int shownTab)
        => Assert.Equal(WorldScreen.StatusKeyUse.OpenCommunity, WorldScreen.StatusKeyUseOf(false, shownTab));

    [Fact]
    public void AnOpenCommunityOnAnotherTabShowsTheSocialTab()
        => Assert.Equal(WorldScreen.StatusKeyUse.ShowSocialTab, WorldScreen.StatusKeyUseOf(true, OTHER_TAB));

    [Fact]
    public void ACommunityThatShowsTheSocialTabCloses()
        => Assert.Equal(WorldScreen.StatusKeyUse.CloseCommunity, WorldScreen.StatusKeyUseOf(true, CommunityWindowControl.SOCIAL));
}
