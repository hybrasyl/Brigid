#region
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Systems.Keybinds;

/// <summary>A key of the hotkey help: its place on the keyboard, its name on a layout that gives it no character, and its group.</summary>
/// <param name="Key">The place of the key (the scancode).</param>
/// <param name="Cap">The text on a key that types no character, or null: then the layout names the key.</param>
/// <param name="Bounds">The rectangle of the key on the keyboard.</param>
/// <param name="Group">The keys with the same number explain together; a key with none explains alone.</param>
public sealed record BoardKey(Keys Key, string? Cap, Rectangle Bounds, int? Group = null)
{
    /// <summary>The text on the key: the character that the active layout puts on it (BRIG-83), else its cap.</summary>
    public string Label => Cap ?? KeyLabels.NameOnLayout(Key) ?? KeybindCatalog.KeyName(Key);
}

/// <summary>A line of the hotkey help: a chord and what it does.</summary>
public readonly record struct KeyHelpLine(string Keys, string Text);

/// <summary>
///     The hotkey help of the retail layouts (BRIG-156 E4): the keys at the places of the retail keyboard picture, with the
///     key groups of its control file (<c>_nhotkey</c>, C00 to C13), and what each key does now. The commands come from
///     <see cref="KeybindCatalog" /> with the player's keys, so a key that the player changed shows at its new place.
/// </summary>
public static class KeyBoardHelp
{
    public const int WIDTH = 536;
    public const int HEIGHT = 172;

    /// <summary>The group of the number row, which explains together while the slots are on it in their order.</summary>
    public const int NUMBER_GROUP = 9;

    private const int KEY = 27;
    private const int PITCH = 28;

    //the tops of the six rows of the keyboard
    private const int F_ROW = 0;
    private const int NUMBER_ROW = 31;
    private const int TOP_ROW = 59;
    private const int HOME_ROW = 87;
    private const int LOW_ROW = 115;
    private const int SPACE_ROW = 143;

    //the left edges of the main block and of the block at its right
    private const int LEFT = 11;
    private const int NAV = 444;

    //the number row: the default keys of the slots, from the left
    private static readonly Keys[] NumberRow =
    [
        Keys.D1, Keys.D2, Keys.D3, Keys.D4, Keys.D5, Keys.D6, Keys.D7, Keys.D8, Keys.D9, Keys.D0, Keys.OemMinus, Keys.OemPlus
    ];

    /// <summary>Each key of the keyboard.</summary>
    public static IReadOnlyList<BoardKey> Board { get; } =
    [
        Cap(Keys.Escape, "Esc", LEFT, F_ROW),
        .. Row([Keys.F1, Keys.F2, Keys.F3, Keys.F4], 67, F_ROW, 5),
        .. Row([Keys.F5, Keys.F6, Keys.F7, Keys.F8], 193, F_ROW, 6),
        .. Row([Keys.F9, Keys.F10, Keys.F11, Keys.F12], 319, F_ROW, 7),
        Cap(Keys.PrintScreen, "Prt", NAV, F_ROW),
        Cap(Keys.Scroll, "Scr", NAV + PITCH, F_ROW),
        Cap(Keys.Pause, "Pau", NAV + 2 * PITCH, F_ROW),

        .. Row([Keys.OemTilde], LEFT, NUMBER_ROW, 4),
        .. Row(NumberRow, LEFT + PITCH, NUMBER_ROW, NUMBER_GROUP),
        .. Row([Keys.OemPipe], 375, NUMBER_ROW),
        Cap(Keys.Back, "Bk", 403, NUMBER_ROW),
        Cap(Keys.Insert, "Ins", NAV, NUMBER_ROW),
        Cap(Keys.Home, "Hm", NAV + PITCH, NUMBER_ROW),
        Cap(Keys.PageUp, "PgU", NAV + 2 * PITCH, NUMBER_ROW, group: 8),

        Cap(Keys.Tab, "Tab", LEFT, TOP_ROW, 42, 4),
        .. Row([Keys.Q, Keys.W, Keys.E, Keys.R, Keys.T, Keys.Y], 54, TOP_ROW, 1),
        .. Row([Keys.U, Keys.I, Keys.O, Keys.P, Keys.OemOpenBrackets, Keys.OemCloseBrackets], 54 + 6 * PITCH, TOP_ROW),
        Cap(Keys.Delete, "Del", NAV, TOP_ROW),
        Cap(Keys.End, "End", NAV + PITCH, TOP_ROW),
        Cap(Keys.PageDown, "PgD", NAV + 2 * PITCH, TOP_ROW, group: 8),

        Cap(Keys.CapsLock, "Caps", LEFT, HOME_ROW, 50),
        .. Row([Keys.A, Keys.S, Keys.D, Keys.F, Keys.G, Keys.H], 62, HOME_ROW, 0),
        .. Row([Keys.J, Keys.K, Keys.L, Keys.OemSemicolon], 62 + 6 * PITCH, HOME_ROW),
        .. Row([Keys.OemQuotes], 342, HOME_ROW, 3),
        Cap(Keys.Enter, "Enter", 370, HOME_ROW, 60, 3),

        Cap(Keys.LeftShift, "Shift", LEFT, LOW_ROW, 63),
        .. Row([Keys.Z, Keys.X, Keys.C, Keys.V], 75, LOW_ROW, 2),
        .. Row([Keys.B, Keys.N, Keys.M, Keys.OemComma, Keys.OemPeriod, Keys.OemQuestion], 75 + 4 * PITCH, LOW_ROW),
        Cap(Keys.RightShift, "Shift", 355, LOW_ROW, 75),
        Cap(Keys.Up, "↑", NAV + PITCH, LOW_ROW, group: 2),

        Cap(Keys.LeftControl, "Ctrl", LEFT, SPACE_ROW, 35),
        Cap(Keys.LeftWindows, "Win", 47, SPACE_ROW),
        Cap(Keys.LeftAlt, "Alt", 75, SPACE_ROW, 35),
        Cap(Keys.Space, "Space", 111, SPACE_ROW, 191),
        Cap(Keys.RightAlt, "Alt", 303, SPACE_ROW, 35),
        Cap(Keys.RightWindows, "Win", 339, SPACE_ROW),
        Cap(Keys.Apps, "Mnu", 367, SPACE_ROW),
        Cap(Keys.RightControl, "Ctrl", 395, SPACE_ROW, 35),
        Cap(Keys.Left, "←", NAV, SPACE_ROW, group: 2),
        Cap(Keys.Down, "↓", NAV + PITCH, SPACE_ROW, group: 2),
        Cap(Keys.Right, "→", NAV + 2 * PITCH, SPACE_ROW, group: 2)
    ];

    private static BoardKey Cap(Keys key, string cap, int x, int y, int width = KEY, int? group = null) => new(key, cap, new Rectangle(x, y, width, KEY), group);

    private static IEnumerable<BoardKey> Row(IReadOnlyList<Keys> keys, int x, int y, int? group = null)
        => keys.Select((key, index) => new BoardKey(key, null, new Rectangle(x + index * PITCH, y, KEY, KEY), group));

    /// <summary>
    ///     The keys that explain together with <paramref name="key" />, itself included. The number row explains key by key
    ///     after the player moved a slot, because one line for the 12 slots is not true then, and 12 lines do not fit.
    /// </summary>
    public static IReadOnlyList<BoardKey> GroupOf(BoardKey key)
        => key.Group is { } group && ((group != NUMBER_GROUP) || SlotsAreOnTheNumberRow()) ? [.. Board.Where(other => other.Group == group)] : [key];

    private static bool SlotsAreOnTheNumberRow()
        => Keybinds.SlotCommands.Select(static (id, index) => Keybinds.Effective(id).Primary == new KeyChord(NumberRow[index])).All(static isOnIt => isOnIt);

    /// <summary>The keys that do something in the world now.</summary>
    public static IReadOnlySet<Keys> UsedKeys() => Bound().Select(static bound => bound.Chord.Key).ToHashSet();

    /// <summary>
    ///     What <paramref name="keys" /> do now, by key, then in the order of the catalog. The number row as a group starts
    ///     with one line for the slots, and its emotes are in <see cref="EmoteLines" />.
    /// </summary>
    public static IReadOnlyList<KeyHelpLine> LinesOf(IReadOnlyList<BoardKey> keys)
    {
        var chords = Chords();

        if (!IsNumberRow(keys))
            return [.. keys.SelectMany(key => chords.Where(chord => chord.Key == key.Key)).Select(static chord => chord.Line)];

        return
        [
            new KeyHelpLine($"{KeybindCatalog.KeyText(Keybinds.SlotCommands[0])} to {KeybindCatalog.KeyText(Keybinds.SlotCommands[^1])}", "Use the slot"),
            .. keys.SelectMany(key => chords.Where(chord => chord.Key == key.Key))
                   .Where(static chord => chord.Section is not (KeybindCatalog.KeybindSection.Slots or KeybindCatalog.KeybindSection.Emotes))
                   .Select(static chord => chord.Line)
        ];
    }

    /// <summary>The emotes on the number row, one list for each group of the emotes; empty for other keys.</summary>
    public static IReadOnlyList<IReadOnlyList<KeyHelpLine>> EmoteLines(IReadOnlyList<BoardKey> keys)
    {
        if (!IsNumberRow(keys))
            return [];

        var chords = Chords();

        return
        [
            .. EmoteKeys.Groups.Select(group => (IReadOnlyList<KeyHelpLine>)
            [
                .. group.Emotes.SelectMany(emote => chords.Where(chord => (chord.Id == emote.Id) && NumberRow.Contains(chord.Key))).Select(static chord => chord.Line)
            ])
        ];
    }

    private static bool IsNumberRow(IReadOnlyList<BoardKey> keys) => (keys.Count > 1) && (keys[0].Group == NUMBER_GROUP);

    /// <summary>The commands on a key that the keyboard does not have, for example a keypad key.</summary>
    public static IReadOnlyList<KeyHelpLine> OtherKeys()
        => [.. Chords().Where(static chord => Board.All(key => key.Key != chord.Key)).Select(static chord => chord.Line)];

    private static List<(CommandId Id, KeybindCatalog.KeybindSection Section, Keys Key, KeyHelpLine Line)> Chords()
        => [.. Bound().Select(static bound => (bound.Entry.Id, bound.Entry.Section, bound.Chord.Key, new KeyHelpLine(KeybindCatalog.Format(bound.Chord, Keybinds.MatchOf(bound.Entry.Id)), bound.Entry.DisplayName)))];

    //each chord of the world commands, in the order of the catalog; the text editing keys are not hotkeys
    private static IEnumerable<(KeybindCatalog.KeybindEntry Entry, KeyChord Chord)> Bound()
    {
        foreach (var entry in KeybindCatalog.Entries.Where(static entry => entry.Section != KeybindCatalog.KeybindSection.TextEditing))
        {
            var binding = Keybinds.Effective(entry.Id);

            if (binding.Primary.IsBound)
                yield return (entry, binding.Primary);

            if (binding.Secondary is { IsBound: true } secondary)
                yield return (entry, secondary);
        }
    }
}
