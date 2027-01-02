namespace Brigid.Rendering;

/// <summary>
///     Typographic style selector for <see cref="FontEngine" /> draw/measure calls. <see cref="Bold" /> and
///     <see cref="Italic" /> are flags that combine and resolve against the target face's style variants, falling back
///     to the regular file when a variant isn't shipped. <see cref="Mono" /> redirects to the dedicated monospace face
///     regardless of the active face (used for code spans), falling back to the active face if no monospace face is
///     present; it composes with the other flags (e.g. bold code), subject to the same variant fallback.
///     <see cref="Display" /> redirects to the display face for titles (Uncial Antiqua, or the font a <c>ui_theme</c> pack
///     supplies); it is never one of the selectable faces, and it takes precedence over <see cref="Mono" />.
///     <see cref="Button" /> redirects to the button font (BRIG-251): the player's choice, else the theme's, else the
///     default. It takes precedence over <see cref="Mono" /> too.
/// </summary>
[Flags]
public enum FontStyle
{
    Regular = 0,
    Bold = 1,
    Italic = 2,
    BoldItalic = Bold | Italic,
    Mono = 4,
    Display = 16,
    Button = 32
}
