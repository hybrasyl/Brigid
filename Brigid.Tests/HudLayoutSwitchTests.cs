#region
using Brigid.Controls.World.Hud;
using Brigid.Definitions;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-156 D-E9 and D-E13: on a retail server the world opens on the layout that the player used last, and Shift+/ steps
///     New, Regular, Mini and New. On any other server only New shows, also with a saved retail layout.
/// </summary>
public class HudLayoutSwitchTests
{
    [Theory]
    [InlineData(HudLayout.New)]
    [InlineData(HudLayout.Regular)]
    [InlineData(HudLayout.Mini)]
    public void OnlyRetailOpensOnTheSavedLayout(HudLayout saved)
    {
        Assert.Equal(saved, HudLayoutSwitch.Start(retail: true, saved));
        Assert.Equal(HudLayout.New, HudLayoutSwitch.Start(retail: false, saved));
    }

    [Theory]
    [InlineData(HudLayout.New, HudLayout.Regular)]
    [InlineData(HudLayout.Regular, HudLayout.Mini)]
    [InlineData(HudLayout.Mini, HudLayout.New)]
    public void OnlyRetailSteps(HudLayout layout, HudLayout next)
    {
        Assert.Equal(next, HudLayoutSwitch.Next(retail: true, layout));
        Assert.Equal(HudLayout.New, HudLayoutSwitch.Next(retail: false, layout));
    }
}
