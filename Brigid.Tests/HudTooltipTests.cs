using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Main;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Xunit;

namespace Brigid.Tests;

// BRIG-193: the HUD's one tooltip also shows at the pointer, for an item of a window, and follows the pointer. A hide for
// an element ends only the tooltip of that element, so a leave that comes after the next element's enter keeps the new one.
[Collection("FontEngine")]
public sealed class HudTooltipTests
{
    public HudTooltipTests() => FontEngine.Initialize(0);

    private static IReadOnlyList<TooltipLine> Lines(string text) => [TooltipLine.Themed(text, ThemeRoles.Text)];

    [Fact]
    public void ATooltipAtThePointerFollowsThePointer()
    {
        var tooltip = new HudTooltip();
        var pointer = new Point(100, 100);
        (tooltip.PointerX, tooltip.PointerY) = (() => pointer.X, () => pointer.Y);
        var row = new UIPanel { Width = 10, Height = 10 };

        tooltip.ShowAtPointer(row, () => Lines("Club"));
        var first = (tooltip.X, tooltip.Y);
        Assert.Equal(TooltipPlacement.CursorAnchored(100, 100, tooltip.Width, tooltip.Height), first);

        pointer = new Point(140, 120);
        tooltip.Update(new GameTime());

        Assert.Equal(TooltipPlacement.CursorAnchored(140, 120, tooltip.Width, tooltip.Height), (tooltip.X, tooltip.Y));
        Assert.True(tooltip.Visible);
    }

    [Fact]
    public void AHideForAnotherElementKeepsTheTooltip()
    {
        var tooltip = new HudTooltip { PointerX = () => 0, PointerY = () => 0 };
        var first = new UIPanel();
        var second = new UIPanel();

        tooltip.ShowAtPointer(first, () => Lines("Club"));
        tooltip.ShowAtPointer(second, () => Lines("Cap"));
        tooltip.HideFor(first);

        Assert.True(tooltip.Visible);

        tooltip.HideFor(second);

        Assert.False(tooltip.Visible);
    }
}
