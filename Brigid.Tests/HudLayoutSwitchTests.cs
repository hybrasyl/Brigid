#region
using Brigid.Controls.World.Hud;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-144 (BRIG-127 D42) and BRIG-156 (the server gate): on a retail server the world starts on the classic HUD,
///     Shift+/ changes to the new HUD and back to the HUD that showed before, and / swaps the classic and the large HUD,
///     but does nothing while the new HUD shows. On any other server only the new HUD shows.
/// </summary>
public class HudLayoutSwitchTests
{
    [Fact]
    public void TheClassicHudShowsFirstOnRetail() => Assert.Equal(HudLayout.Classic, new HudLayoutSwitch(retail: true).Active);

    //Q1: / hides the new HUD, and swaps the classic and the large HUD on retail
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SlashHidesOnlyTheMainHud(bool retail)
    {
        var huds = new HudLayoutSwitch(retail);
        Assert.Equal(!retail, huds.SlashHides);

        if (!retail)
            return;

        huds.Swap();
        Assert.False(huds.SlashHides);

        huds.ToggleMain();
        Assert.True(huds.SlashHides);
    }

    [Fact]
    public void SwapChangesBetweenTheClassicAndTheLargeHud()
    {
        var huds = new HudLayoutSwitch(retail: true);

        Assert.True(huds.Swap());
        Assert.Equal(HudLayout.Large, huds.Active);

        Assert.True(huds.Swap());
        Assert.Equal(HudLayout.Classic, huds.Active);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheMainHudGoesBackToTheHudThatShowedBefore(bool fromLarge)
    {
        var huds = new HudLayoutSwitch(retail: true);

        if (fromLarge)
            huds.Swap();

        var before = huds.Active;

        Assert.True(huds.ToggleMain());
        Assert.Equal(HudLayout.Main, huds.Active);

        Assert.True(huds.ToggleMain());
        Assert.Equal(before, huds.Active);
    }

    [Fact]
    public void SwapDoesNothingWhileTheMainHudShows()
    {
        var huds = new HudLayoutSwitch(retail: true);
        huds.ToggleMain();

        Assert.False(huds.Swap());
        Assert.Equal(HudLayout.Main, huds.Active);

        //the HUD before the main HUD is still the one it goes back to
        huds.ToggleMain();
        Assert.Equal(HudLayout.Classic, huds.Active);
    }

    [Fact]
    public void OffRetailOnlyTheMainHudShows()
    {
        var huds = new HudLayoutSwitch(retail: false);

        Assert.Equal(HudLayout.Main, huds.Active);

        Assert.False(huds.ToggleMain());
        Assert.False(huds.Swap());
        Assert.Equal(HudLayout.Main, huds.Active);
    }
}
