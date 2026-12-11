using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Xunit;

namespace Brigid.Tests;

// BRIG-126 step 3a: a horizontal scroll bar draws its own theme parts, never the upright vertical art, and a missing
// state falls back to the normal part of the same orientation.
public class ScrollBarThemeRoleTests
{
    [Theory]
    [InlineData(false, ThemeRoles.ScrollTrack)]
    [InlineData(true, ThemeRoles.ScrollHTrack)]
    public void TheTrackTakesThePartOfItsOrientation(bool horizontal, string role)
        => Assert.Equal(role, ScrollBarControl.TrackRole(horizontal));

    [Theory]
    [InlineData(false, false, false, ThemeRoles.ScrollThumb, ThemeRoles.ScrollThumb)]
    [InlineData(false, false, true, ThemeRoles.ScrollThumbHover, ThemeRoles.ScrollThumb)]
    [InlineData(false, true, true, ThemeRoles.ScrollThumbPressed, ThemeRoles.ScrollThumb)]
    [InlineData(true, false, false, ThemeRoles.ScrollHThumb, ThemeRoles.ScrollHThumb)]
    [InlineData(true, false, true, ThemeRoles.ScrollHThumbHover, ThemeRoles.ScrollHThumb)]
    [InlineData(true, true, true, ThemeRoles.ScrollHThumbPressed, ThemeRoles.ScrollHThumb)]
    public void TheThumbTakesThePartOfItsOrientationAndState(bool horizontal, bool pressed, bool hovered, string role, string normal)
        => Assert.Equal((role, normal), ScrollBarControl.ThumbRoles(horizontal, pressed, hovered));

    [Theory]
    [InlineData(true, true, false, ThemeRoles.ScrollLeft, ThemeRoles.ScrollLeft)]
    [InlineData(true, true, true, ThemeRoles.ScrollLeftPressed, ThemeRoles.ScrollLeft)]
    [InlineData(true, false, false, ThemeRoles.ScrollRight, ThemeRoles.ScrollRight)]
    [InlineData(true, false, true, ThemeRoles.ScrollRightPressed, ThemeRoles.ScrollRight)]
    [InlineData(false, true, false, ThemeRoles.ScrollUp, ThemeRoles.ScrollUp)]
    [InlineData(false, true, true, ThemeRoles.ScrollUpPressed, ThemeRoles.ScrollUp)]
    [InlineData(false, false, false, ThemeRoles.ScrollDown, ThemeRoles.ScrollDown)]
    [InlineData(false, false, true, ThemeRoles.ScrollDownPressed, ThemeRoles.ScrollDown)]
    public void AnArrowTakesThePartOfItsOrientationAndEnd(bool horizontal, bool decrement, bool pressed, string role, string normal)
        => Assert.Equal((role, normal), ScrollBarControl.ArrowRoles(horizontal, decrement, pressed));

    // BRIG-217: with no theme part, an arrow is the flat arrow (ArrowGlyph) in a box.
    [Theory]
    [InlineData(true, true, ArrowDirection.Left)]
    [InlineData(true, false, ArrowDirection.Right)]
    [InlineData(false, true, ArrowDirection.Up)]
    [InlineData(false, false, ArrowDirection.Down)]
    public void TheDecrementArrowPointsLeftOrUp(bool horizontal, bool decrement, ArrowDirection direction)
        => Assert.Equal(direction, ScrollBarControl.ArrowDirOf(horizontal, decrement));

    //the box goes 1 px into the track, so its border lies on the border of the track
    [Theory]
    [InlineData(false, true, 0, 0, 16, 17)]
    [InlineData(false, false, 0, -1, 16, 17)]
    [InlineData(true, true, 0, 0, 17, 16)]
    [InlineData(true, false, -1, 0, 17, 16)]
    public void TheFlatBoxSharesItsBorderWithTheTrack(bool horizontal, bool decrement, int x, int y, int width, int height)
        => Assert.Equal(new Rectangle(x, y, width, height), ScrollBarControl.FlatArrowBox(new Rectangle(0, 0, 16, 16), horizontal, decrement));

    //the flat thumb and arrow boxes take the fills of a flat button, as TextButton and DropDown do; pressed wins over hover
    [Theory]
    [InlineData(false, false, "idle")]
    [InlineData(false, true, "hover")]
    [InlineData(true, false, "press")]
    [InlineData(true, true, "press")]
    public void TheFlatFillsAreTheButtonFills(bool pressed, bool hovered, string fill)
    {
        var expected = fill switch
        {
            "press" => DialogPalette.ButtonPressFill,
            "hover" => DialogPalette.ButtonHoverFill,
            _ => DialogPalette.ButtonIdleFill
        };

        Assert.Equal(expected, ScrollBarControl.ButtonFill(pressed, hovered));
    }
}
