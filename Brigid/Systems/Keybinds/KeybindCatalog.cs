#region
using System.Collections.Frozen;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Systems.Keybinds;

/// <summary>
///     Display metadata for the rebinding UI (Track C): the ordered, human-labelled list of commands the
///     Keybinds tab exposes, grouped into <see cref="KeybindSection" />s, plus chord/binding → text
///     formatting. This is purely presentational — the resolver (<see cref="Keybinds" />) neither knows nor
///     needs any of it, so display concerns stay out of the dispatch core.
///     <para>
///         Lists the <see cref="KeybindContext.WorldHud" /> commands (world hotkeys + movement) and the
///         <see cref="KeybindContext.TextEditing" /> editor commands. The <see cref="KeybindContext.ReadView" />
///         commands are deliberately NOT listed — they are consumed but not independently rebindable. A test
///         asserts the catalog and the resolver's exposed defaults (WorldHud ∪ TextEditing) stay in one-to-one
///         sync, so a new command can't be silently omitted from the rebinder.
///     </para>
/// </summary>
public static class KeybindCatalog
{
    /// <summary>A display grouping for the rebind list. Independent of <see cref="KeybindContext" />, which
    ///     is about focus routing, not presentation.</summary>
    public enum KeybindSection
    {
        Movement,
        Panels,
        HudTabs,
        Slots,
        Chat,
        Actions,
        Emotes,
        TextEditing
    }

    /// <summary>One row in the rebind list: the command, its label, and the section it renders under.</summary>
    public readonly record struct KeybindEntry(CommandId Id, string DisplayName, KeybindSection Section);

    /// <summary>Sections in display order.</summary>
    public static readonly IReadOnlyList<KeybindSection> SectionOrder =
    [
        KeybindSection.Movement,
        KeybindSection.Panels,
        KeybindSection.HudTabs,
        KeybindSection.Slots,
        KeybindSection.Chat,
        KeybindSection.Actions,
        KeybindSection.Emotes,
        KeybindSection.TextEditing
    ];

    /// <summary>Every rebindable command in display order, grouped by section (see <see cref="SectionOrder" />).</summary>
    public static readonly IReadOnlyList<KeybindEntry> Entries =
    [
        new(CommandId.Move_Up, "Move Up", KeybindSection.Movement),
        new(CommandId.Move_Down, "Move Down", KeybindSection.Movement),
        new(CommandId.Move_Left, "Move Left", KeybindSection.Movement),
        new(CommandId.Move_Right, "Move Right", KeybindSection.Movement),
        new(CommandId.World_Refresh, "Refresh", KeybindSection.Movement),

        new(CommandId.World_TogglePauseMenu, "Menu / Pause", KeybindSection.Panels),
        new(CommandId.World_ToggleBoard, "Bulletin Board", KeybindSection.Panels),
        new(CommandId.World_BoardList, "Board List", KeybindSection.Panels),
        new(CommandId.World_ToggleWorldList, "World List", KeybindSection.Panels),
        new(CommandId.World_FriendsList, "Friends List", KeybindSection.Panels),
        new(CommandId.World_ToggleSocialStatus, "Social Status", KeybindSection.Panels),
        new(CommandId.World_ToggleTabMap, "Map Overlay", KeybindSection.Panels),
        new(CommandId.World_TownMap, "Town Map", KeybindSection.Panels),
        new(CommandId.World_GroupPanel, "Group Panel", KeybindSection.Panels),
        new(CommandId.World_HelpMerchant, "Help", KeybindSection.Panels),
        new(CommandId.World_MacroMenu, "Macros (retail)", KeybindSection.Panels),
        new(CommandId.World_Settings, "Settings", KeybindSection.Panels),
        new(CommandId.World_KeybindMenu, "Keybinds", KeybindSection.Panels),
        new(CommandId.World_SwapHudLayout, "Hide HUD", KeybindSection.Panels),
        new(CommandId.World_ToggleMainHud, "HUD Layout (retail)", KeybindSection.Panels),
        new(CommandId.World_FocusedChat, "Focused Chat", KeybindSection.Panels),
        new(CommandId.World_ToggleHelp, "Help Window", KeybindSection.Panels),

        new(CommandId.World_TabInventory, "Inventory", KeybindSection.HudTabs),
        new(CommandId.World_TabInventoryExpand, "Inv. Expand (retail)", KeybindSection.HudTabs),
        new(CommandId.World_TabSkills, "Abilities / Skills", KeybindSection.HudTabs),
        new(CommandId.World_TabSkillsAlt, "Skills Alt (retail)", KeybindSection.HudTabs),
        new(CommandId.World_TabSpells, "Spells (retail)", KeybindSection.HudTabs),
        new(CommandId.World_TabSpellsAlt, "Spells Alt (retail)", KeybindSection.HudTabs),
        new(CommandId.World_TabChat, "Chat Box / Chat", KeybindSection.HudTabs),
        new(CommandId.World_TabChatHistory, "System / History", KeybindSection.HudTabs),
        new(CommandId.World_TabStats, "Details / Stats", KeybindSection.HudTabs),
        new(CommandId.World_TabStatsExtended, "Equipment / Ext Stats", KeybindSection.HudTabs),
        new(CommandId.World_TabTools, "Tools (retail)", KeybindSection.HudTabs),

        .. Keybinds.SlotCommands.Select(static (id, index) => new KeybindEntry(id, $"Slot {index + 1}", KeybindSection.Slots)),

        new(CommandId.World_ChatFocus, "Chat", KeybindSection.Chat),
        new(CommandId.World_Shout, "Shout", KeybindSection.Chat),
        new(CommandId.World_Whisper, "Whisper", KeybindSection.Chat),
        new(CommandId.World_ChatScrollUp, "Scroll Chat Up", KeybindSection.Chat),
        new(CommandId.World_ChatScrollDown, "Scroll Chat Down", KeybindSection.Chat),
        new(CommandId.World_ToggleRecording, "Start/Stop Journal", KeybindSection.Chat),
        new(CommandId.World_IgnoreList, "Ignore List", KeybindSection.Chat),

        new(CommandId.World_Assail, "Assail", KeybindSection.Actions),
        new(CommandId.World_PickupItem, "Pick Up Item", KeybindSection.Actions),
        new(CommandId.World_GroupHighlight, "Highlight Group", KeybindSection.Actions),
        new(CommandId.World_UnequipWeaponShield, "Unequip Weapon/Shield", KeybindSection.Actions),
        new(CommandId.World_CycleWindowSize, "Cycle Window Size", KeybindSection.Actions),
        new(CommandId.World_TabMapZoomIn, "Map Zoom In", KeybindSection.Actions),
        new(CommandId.World_TabMapZoomOut, "Map Zoom Out", KeybindSection.Actions),

        .. EmoteKeys.All.Select(static emote => new KeybindEntry(emote.Id, emote.Name, KeybindSection.Emotes)),

        new(CommandId.Editor_SelectAll, "Select All", KeybindSection.TextEditing),
        new(CommandId.Editor_Copy, "Copy", KeybindSection.TextEditing),
        new(CommandId.Editor_Cut, "Cut", KeybindSection.TextEditing),
        new(CommandId.Editor_Paste, "Paste", KeybindSection.TextEditing),
        new(CommandId.Editor_Undo, "Undo", KeybindSection.TextEditing),
        new(CommandId.Editor_Redo, "Redo", KeybindSection.TextEditing),
        new(CommandId.Editor_LineStart, "Line Start", KeybindSection.TextEditing),
        new(CommandId.Editor_LineEnd, "Line End", KeybindSection.TextEditing)
    ];

    private static readonly FrozenDictionary<CommandId, KeybindEntry> ById =
        Entries.ToFrozenDictionary(static e => e.Id);

    /// <summary>The catalog entry for a command, or null if it isn't exposed by the rebinder.</summary>
    public static KeybindEntry? Entry(CommandId id) => ById.TryGetValue(id, out var e) ? e : null;

    /// <summary>Human label for a display section.</summary>
    public static string SectionLabel(KeybindSection section) => section switch
    {
        KeybindSection.Movement     => "Movement",
        KeybindSection.Panels       => "Panels & Windows",
        KeybindSection.HudTabs      => "Windows / Retail Tabs",
        KeybindSection.Slots        => "Hotbar / Retail Slots",
        KeybindSection.Chat         => "Chat",
        KeybindSection.Actions      => "Actions",
        KeybindSection.Emotes       => "Emotes",
        KeybindSection.TextEditing  => "Text Editing",
        _                           => section.ToString()
    };

    /// <summary>The key of <paramref name="command" /> as the keybinds resolve it now, or null while it has no key.</summary>
    public static string? KeyText(CommandId command)
        => Keybinds.Effective(command) is { IsBound: true } binding
            ? Format(binding, Keybinds.MatchOf(command))
            : null;

    /// <summary>
    ///     Formats a binding for the chord button: the primary chord, plus <c>" / "</c> and the secondary when
    ///     the command has an alternate chord (movement's zxcv, redo's Ctrl+Y). A command with an alternate chord only
    ///     shows that chord.
    /// </summary>
    public static string Format(KeyBinding binding, KeyMatch match)
    {
        if (binding.Secondary is not { } secondary)
            return Format(binding.Primary, match);

        return binding.Primary.IsBound ? $"{Format(binding.Primary, match)} / {Format(secondary, match)}" : Format(secondary, match);
    }

    /// <summary>
    ///     The key of <paramref name="command" /> in the short form that fits a slot: the first letter of each modifier before
    ///     the key (<c>C-1</c> for Ctrl+1, <c>SA-F</c> for Shift+Alt+F; <c>M-1</c> for Cmd+1 on macOS, because Ctrl is another
    ///     key there), and at most three letters for a key with a longer
    ///     name (<c>PgU</c>, <c>N2</c>). It is the primary chord, or the alternate one when the primary has no key, and an
    ///     empty string for a command with no key.
    /// </summary>
    public static string ShortKeyText(CommandId command) => ShortKeyText(command, MetaName);

    internal static string ShortKeyText(CommandId command, string metaName)
    {
        var binding = Keybinds.Effective(command);

        if ((binding.Primary.IsBound ? binding.Primary : binding.Secondary) is not { IsBound: true } chord)
            return string.Empty;

        var mods = string.Concat(ModNames(chord, metaName).Select(static name => name == CMD ? 'M' : name[0]));
        var key = ShortKeyName(chord.Key) ?? NameOf(chord.Key, Keybinds.MatchOf(command));

        return mods.Length > 0 ? $"{mods}-{key}" : key;
    }

    /// <summary>
    ///     Formats one chord, e.g. <c>Ctrl+Shift+Z</c>, <c>Shift+1</c>, <c>Alt+Enter</c>, <c>Up</c>. A chord that matches the
    ///     place of its key names the label that the layout puts on that key, so the inventory key of QWERTY's A reads Q on
    ///     AZERTY (BRIG-83); a chord that matches the label names its key, or the key at its place when no key of the layout
    ///     has that label.
    /// </summary>
    public static string Format(KeyChord chord, KeyMatch match) => string.Join("+", ModNames(chord, MetaName).Append(NameOf(chord.Key, match)));

    //the modifiers in the order of the platform convention (Ctrl, Shift, Alt); Meta has the primary modifier's OS name, so a
    //rebind reads the way the user pressed it
    private static IEnumerable<string> ModNames(KeyChord chord, string metaName)
    {
        if (chord.HasMeta)
            yield return metaName;

        if (chord.HasCtrl)
            yield return "Ctrl";

        if (chord.HasShift)
            yield return "Shift";

        if (chord.HasAlt)
            yield return "Alt";
    }

    private static string NameOf(Keys key, KeyMatch match)
        => (match == KeyMatch.Position ? KeyLabels.NameOnLayout(key) : KeyLabels.NameOfLabel(key)) ?? KeyName(key);

    //the short name of a key whose name does not fit a slot, or null; a slot shows the key of the number pad as N and its sign
    private static string? ShortKeyName(Keys key) => key switch
    {
        >= Keys.NumPad0 and <= Keys.NumPad9 => $"N{key - Keys.NumPad0}",
        Keys.Add                            => "N+",
        Keys.Subtract                       => "N-",
        Keys.Multiply                       => "N*",
        Keys.Divide                         => "N/",
        Keys.Decimal                        => "N.",
        Keys.PageUp                         => "PgU",
        Keys.PageDown                       => "PgD",
        Keys.Down                           => "Dn",
        Keys.Left                           => "Lt",
        Keys.Right                          => "Rt",
        Keys.Space                          => "Spc",
        Keys.Enter                          => "Ent",
        Keys.Back                           => "Bks",
        Keys.Insert                         => "Ins",
        Keys.Delete                         => "Del",
        Keys.Home                           => "Hom",
        Keys.CapsLock                       => "Cap",
        Keys.NumLock                        => "NLk",
        Keys.Scroll                         => "SLk",
        Keys.Pause                          => "Pau",
        Keys.PrintScreen                    => "Prt",
        _                                   => null
    };

    //Meta is the platform primary modifier: Cmd on macOS, Ctrl elsewhere (matches ChordMods.Meta resolution).
    private static string MetaName => OperatingSystem.IsMacOS() ? CMD : "Ctrl";

    internal const string CMD = "Cmd";

    /// <summary>A readable name for a physical key. Falls back to the enum name for anything unmapped.</summary>
    public static string KeyName(Keys key) => key switch
    {
        Keys.None                 => "—",
        >= Keys.D0 and <= Keys.D9 => ((char)('0' + (key - Keys.D0))).ToString(),
        _ when KeyLabels.TryGetPunctuation(key, out var character) => character.ToString(),
        Keys.OemBackslash         => "<",
        Keys.Up                   => "Up",
        Keys.Down                 => "Down",
        Keys.Left                 => "Left",
        Keys.Right                => "Right",
        Keys.PageUp               => "Page Up",
        Keys.PageDown             => "Page Down",
        Keys.Space                => "Space",
        _                         => key.ToString()
    };
}
