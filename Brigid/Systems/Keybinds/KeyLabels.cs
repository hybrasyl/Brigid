#region
using System.Collections.Frozen;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Systems.Keybinds;

/// <summary>
///     How a chord matches a key (BRIG-83). <see cref="Position" /> is the place of the key on the keyboard, the same on
///     every layout; <see cref="Label" /> is the letter that the layout puts on the key, so Ctrl+Z is on the key marked
///     Z on QWERTZ and AZERTY too.
/// </summary>
public enum KeyMatch
{
    Position,
    Label
}

/// <summary>
///     The labels of the keys on the keyboard layout (BRIG-83). A label is the key that an SDL keycode names: a Latin
///     letter, a digit or a US punctuation key. A key whose keycode names no such key (a key with no character, a letter
///     with an accent, a letter of another script) takes the label of its position, as a shortcut on a Cyrillic layout
///     falls back to the QWERTY place of its letter.
/// </summary>
public static class KeyLabels
{
    //the US unshifted character of each punctuation key
    private static readonly FrozenDictionary<Keys, char> PunctuationCharacters = new Dictionary<Keys, char>
    {
        [Keys.OemMinus] = '-',
        [Keys.OemPlus] = '=',
        [Keys.OemOpenBrackets] = '[',
        [Keys.OemCloseBrackets] = ']',
        [Keys.OemPipe] = '\\',
        [Keys.OemSemicolon] = ';',
        [Keys.OemQuotes] = '\'',
        [Keys.OemTilde] = '`',
        [Keys.OemComma] = ',',
        [Keys.OemPeriod] = '.',
        [Keys.OemQuestion] = '/'
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<int, Keys> PunctuationKeys =
        PunctuationCharacters.ToFrozenDictionary(pair => (int)pair.Value, pair => pair.Key);

    //the keycode of the key at a place on the layout that is active now; QWERTY until UseSdlLayout, so a test sees QWERTY
    private static Func<Keys, int> LayoutKeycodeAt = UsKeycode;

    //the layout of a test, in its own flow, so a test that runs at the same time keeps QWERTY
    private static readonly AsyncLocal<Func<Keys, int>?> TestKeycodeAt = new();

    /// <summary>Changes at each change of the keyboard layout, so a host that keeps the name of a key names it again.</summary>
    public static int Generation { get; private set; }

    /// <summary>
    ///     The label key of an SDL <paramref name="keycode" /> of the key at <paramref name="position" />. A keycode outside
    ///     the label set takes the position, as a shortcut on a Cyrillic layout uses the QWERTY place of its letter; when
    ///     the letter of that place is on another key of the layout, that key has the label, and this key has none
    ///     (<see cref="Keys.None" />), so the shortcut does not fire from two keys. A keypad key is not a place of the
    ///     layout, so it always keeps its key: the keypad's minus is a minus on QWERTZ too. The ISO key, which a US keyboard
    ///     does not have, keeps its key while the US place of its character has no label: UK has the backslash on it, and #
    ///     at the US place of the backslash, and a shortcut can be on each of the two.
    /// </summary>
    public static Keys FromKeycode(int keycode, Keys position)
    {
        //no keycode: a key event that the test driver pushes
        if ((keycode == 0) || keycode is >= Sdl.SDLK_KEYPAD_FIRST and <= Sdl.SDLK_KEYPAD_LAST)
            return position;

        if (LabelAt(position, keycode) is { } label)
            return label;

        return IsOnAnotherKey(position) ? Keys.None : position;
    }

    /// <summary>The US unshifted character of a punctuation key, the name that the keybinds show for it.</summary>
    public static bool TryGetPunctuation(Keys key, out char character) => PunctuationCharacters.TryGetValue(key, out character);

    /// <summary>
    ///     The name of the key at <paramref name="position" /> on the layout that is active now: its label, else the
    ///     character that the layout puts on it, else null for the name of the place. A key of the number row keeps its
    ///     digit, because a layout such as AZERTY puts a symbol on the key and the digit under Shift, but not when the
    ///     layout puts the digit on another key: Hungarian has 0 at the left of 1, and Ö at the place of 0.
    /// </summary>
    public static string? NameOnLayout(Keys position)
    {
        if (position is >= Keys.D0 and <= Keys.D9 && !IsOnAnotherKey(position))
            return null;

        var keycode = KeycodeAt(position);

        if (LabelOf(keycode) is { } label)
            return KeybindCatalog.KeyName(label);

        return IsPrintable(keycode) ? char.ConvertFromUtf32(keycode).ToUpperInvariant() : null;
    }

    /// <summary>
    ///     The name of the key that a text shortcut on <paramref name="label" /> is on, or null for the name of the label. A
    ///     label that no key of the layout has stands for its place (<see cref="FromKeycode" />), so the shortcut takes the
    ///     name of that place: Ö on QWERTZ, not the semicolon. A place with a label of its own is the key of that label. A
    ///     letter keeps its name, because a Cyrillic keyboard has the Latin letters on its keys too.
    /// </summary>
    public static string? NameOfLabel(Keys label)
        => label is (>= Keys.A and <= Keys.Z) || (PositionOf(UsKeycode(label)) != Keys.None) || LabelAt(label, KeycodeAt(label)) is not null
            ? null
            : NameOnLayout(label);

    /// <summary>Reads the keys from SDL's keymap, which follows a change of layout while the client runs.</summary>
    public static void UseSdlLayout() =>
        LayoutKeycodeAt = key => InputBuffer.TryGetScancode(key, out var scancode) ? Sdl.SDL_GetKeyFromScancode(scancode) : 0;

    /// <summary>Tells the hosts that keep the name of a key that the layout changed (SDL_KEYMAPCHANGED).</summary>
    internal static void LayoutChanged() => Generation++;

    /// <summary>Gives the labels the keycode of each place for the flow of a test. Null gives back QWERTY.</summary>
    internal static void SetLayoutForTests(Func<Keys, int>? keycodeAt)
    {
        TestKeycodeAt.Value = keycodeAt;
        Generation++;
    }

    private static int KeycodeAt(Keys position) => (TestKeycodeAt.Value ?? LayoutKeycodeAt)(position);

    /// <summary>The keycode of the key at <paramref name="position" /> on a US QWERTY layout, or 0 for a key with no character.</summary>
    internal static int UsKeycode(Keys position) => position switch
    {
        >= Keys.A and <= Keys.Z   => 'a' + (position - Keys.A),
        >= Keys.D0 and <= Keys.D9 => '0' + (position - Keys.D0),
        _                         => PunctuationCharacters.TryGetValue(position, out var character) ? character : 0
    };

    //the label of the key at a place. The ISO key has none while the US place of its punctuation character has none (UK),
    //because the shortcut of that label is on the key at that place
    private static Keys? LabelAt(Keys position, int keycode)
    {
        var isSecondKey = (position == Keys.OemBackslash)
                          && PunctuationKeys.TryGetValue(keycode, out var usPlace)
                          && LabelOf(KeycodeAt(usPlace)) is null;

        return isSecondKey ? null : LabelOf(keycode);
    }

    private static Keys? LabelOf(int keycode) => keycode switch
    {
        >= 'a' and <= 'z' => Keys.A + (keycode - 'a'),
        >= '0' and <= '9' => Keys.D0 + (keycode - '0'),
        _                 => PunctuationKeys.TryGetValue(keycode, out var key) ? key : null
    };

    //whether the layout puts the US character of a place on another key, and not on its own
    private static bool IsOnAnotherKey(Keys position)
    {
        var keycode = UsKeycode(position);

        return (KeycodeAt(position) != keycode) && (PositionOf(keycode) != Keys.None);
    }

    //the place of the key that has the keycode as its label on the layout, or none; a key with no character has the
    //keycode 0
    private static Keys PositionOf(int keycode)
    {
        if (keycode == 0)
            return Keys.None;

        foreach (var key in InputBuffer.ScancodeKeys)
            if ((KeycodeAt(key) == keycode) && LabelAt(key, keycode) is not null)
                return key;

        return Keys.None;
    }

    //a character that a key shows: not a control character, not a surrogate, and not a key with no character
    //(Sdl.SDLK_SCANCODE_MASK)
    private static bool IsPrintable(int keycode) =>
        keycode is (> 0x20 and < 0x7F) or (>= 0xA0 and < 0xD800) or (> 0xDFFF and < 0x110000);
}
