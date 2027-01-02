#region
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Rendering;

/// <summary>
///     The colours of Brigid's own image for an icon (<see cref="IconArt" />), premultiplied. Null lines keep the colours of
///     the image, and a null fill or edge draws none.
/// </summary>
/// <param name="Lines">The colour of the lines.</param>
/// <param name="Fill">The colour inside the closed shapes of the icon.</param>
/// <param name="Edge">The colour of the edge that shows under the shape, as light on the lower rim of a cut.</param>
public readonly record struct IconPaint(Color? Lines, Color? Fill = null, Color? Edge = null)
{
    /// <summary>True when the paint also colours a theme's own image for the role: a disabled icon.</summary>
    public bool TintsThemeArt { get; private init; }

    /// <summary>One colour with no fill and no edge, on a theme's image too: the look of a disabled icon.</summary>
    public static IconPaint Flat(Color color) => new(color) { TintsThemeArt = true };
}
