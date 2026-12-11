#region
using System.Diagnostics;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.Components;

/// <summary>The direction that a flat arrow points to.</summary>
public enum ArrowDirection
{
    Up,
    Down,
    Left,
    Right
}

/// <summary>
///     The flat arrow of the primitives: a triangle of 1 px bars with 45° sides, centred in a box. The base is
///     <c>width</c> px long (an odd number), and the triangle is <see cref="Depth" /> bars deep. The drop-down and the
///     scroll bar draw it through <see cref="UIElement" />'s <c>DrawArrowClipped</c>.
/// </summary>
internal static class ArrowGlyph
{
    /// <summary>The number of bars in an arrow whose base is <paramref name="width" /> px long.</summary>
    public static int Depth(int width) => (width + 1) / 2;

    /// <summary>
    ///     Writes the bars of the arrow into <paramref name="bars" />, from the base to the apex, and returns their count.
    ///     <paramref name="bars" /> must hold <see cref="Depth" /> bars.
    /// </summary>
    public static int Write(Rectangle box, ArrowDirection direction, int width, Span<Rectangle> bars)
    {
        Debug.Assert(width % 2 == 1, "the base of an arrow is an odd number of pixels, so that the apex is one pixel");

        var depth = Depth(width);

        Debug.Assert(bars.Length >= depth, "the bar buffer is shorter than the arrow");

        var vertical = direction is ArrowDirection.Up or ArrowDirection.Down;

        //the start of the base on the cross axis, and the row or column of the base on the main axis
        var crossStart = vertical ? box.X + (box.Width - width) / 2 : box.Y + (box.Height - width) / 2;
        var mainStart = vertical ? box.Y + (box.Height - depth) / 2 : box.X + (box.Width - depth) / 2;
        var baseAtStart = direction is ArrowDirection.Down or ArrowDirection.Right;

        for (var i = 0; i < depth; i++)
        {
            var main = baseAtStart ? mainStart + i : mainStart + depth - 1 - i;
            var cross = crossStart + i;
            var length = width - 2 * i;

            bars[i] = vertical ? new Rectangle(cross, main, length, 1) : new Rectangle(main, cross, 1, length);
        }

        return depth;
    }
}
