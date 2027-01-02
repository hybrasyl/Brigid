namespace Brigid.Rendering;

/// <summary>
///     The text size of a control, as a rule and not as a number: each face has its own pixel size for it
///     (<see cref="FontEngine.SizeOf" />), so the size changes with the active face.
/// </summary>
public enum TextSize
{
    /// <summary>The size of ordinary UI text, <see cref="FontEngine.UiSize" />.</summary>
    Normal,

    /// <summary>The size of the text in a small button or tab, <see cref="FontEngine.SmallSize" />.</summary>
    Small,

    /// <summary>The size of a second line under a name, <see cref="FontEngine.TINY_INK_HEIGHT" /> px of ink.</summary>
    Tiny
}
