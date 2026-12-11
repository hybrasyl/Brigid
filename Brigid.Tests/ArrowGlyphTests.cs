using Brigid.Controls.Components;
using Microsoft.Xna.Framework;
using Xunit;

namespace Brigid.Tests;

// BRIG-217: the flat arrow of the primitives (the scroll bar and the drop-down) is a triangle of 1 px bars with 45°
// sides, centred in its box, with the apex at the end that it points to.
public class ArrowGlyphTests
{
    [Theory]
    [InlineData(1, 1)]
    [InlineData(7, 4)]
    [InlineData(9, 5)]
    public void TheDepthIsHalfTheBaseRoundedUp(int width, int depth) => Assert.Equal(depth, ArrowGlyph.Depth(width));

    [Theory]
    [InlineData(ArrowDirection.Up)]
    [InlineData(ArrowDirection.Down)]
    [InlineData(ArrowDirection.Left)]
    [InlineData(ArrowDirection.Right)]
    public void TheArrowIsA45DegreeTriangleCentredInItsBox(ArrowDirection direction)
    {
        //a 16 px scroll bar button with a 7 px base: 4 bars, 4 px from each side on the cross axis and 6 px on the main
        var box = new Rectangle(100, 200, 16, 16);
        var bars = Write(box, direction, 7);
        var vertical = direction is ArrowDirection.Up or ArrowDirection.Down;

        Assert.Equal(4, bars.Length);

        //in screen order along the main axis: 1 px thick, one row or column each, starting 6 px into the box
        var onScreen = bars.OrderBy(bar => vertical ? bar.Y : bar.X).ToArray();

        for (var i = 0; i < onScreen.Length; i++)
        {
            var bar = onScreen[i];

            Assert.Equal(1, vertical ? bar.Height : bar.Width);
            Assert.Equal(vertical ? 206 + i : 106 + i, vertical ? bar.Y : bar.X);

            //every bar is centred on the same line, the centre of the 7 px base at 104 to 110
            Assert.Equal(vertical ? 104 : 204, vertical ? bar.X - (7 - bar.Width) / 2 : bar.Y - (7 - bar.Height) / 2);
        }

        //the apex is one pixel at the end that the arrow points to, and each bar is 2 px longer toward the base
        var spans = onScreen.Select(bar => vertical ? bar.Width : bar.Height).ToArray();
        var apexFirst = direction is ArrowDirection.Up or ArrowDirection.Left;

        Assert.Equal(apexFirst ? [1, 3, 5, 7] : new[] { 7, 5, 3, 1 }, spans);
    }

    [Fact]
    public void TheDropDownArrowIsUnchanged()
    {
        //the drop-down's arrow before BRIG-217: rows of 7, 5, 3 and 1 px, each 1 px in and down from the last, centred
        //on the height of the box
        var box = new Rectangle(50, 10, 7, 20);
        var bars = Write(box, ArrowDirection.Down, 7);
        var top = 10 + (20 - 4) / 2;

        Assert.Equal(
            [new Rectangle(50, top, 7, 1), new Rectangle(51, top + 1, 5, 1), new Rectangle(52, top + 2, 3, 1), new Rectangle(53, top + 3, 1, 1)],
            bars);
    }

    private static Rectangle[] Write(Rectangle box, ArrowDirection direction, int width)
    {
        var bars = new Rectangle[ArrowGlyph.Depth(width)];
        var count = ArrowGlyph.Write(box, direction, width, bars);

        Assert.Equal(bars.Length, count);

        return bars;
    }
}
