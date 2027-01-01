#region
using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Brigid.Data;
using Brigid.Definitions;
using Brigid.Networking;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Systems.Keybinds;

/// <summary>
///     Central keybinding registry and resolver. Handlers ask <see cref="Matches" />/<see cref="Resolve" />
///     (discrete key events) instead of testing literal <see cref="Keys" /> values, so every bound action
///     honours user overrides and the per-OS <see cref="ChordMods.Meta" /> resolution. <see cref="IsHeld" />
///     is a poll-time variant reserved for a future fluid-movement model (no consumer yet).
///     <para>
///         Defaults live in code (<see cref="Defaults" />); <see cref="Load" /> merges overrides-only from
///         <c>keybinds.json</c>. WorldHud hotkeys resolve through per-command <see cref="Matches" /> (interleaved
///         with literal control flow in <c>WorldScreen.OnRootKeyDown</c>); the editor/read commands resolve
///         through <see cref="Resolve" /> (a closed, mutually-exclusive family dispatched in one switch). The
///         rebinding UI (Track C) edits overrides via <see cref="SetBinding" />.
///     </para>
/// </summary>
public static class Keybinds
{
    public const string FILE_NAME = "keybinds.json";

    private static readonly Lock Gate = new();

    //user overrides (command → binding); empty = pure defaults. Guarded by Gate.
    private static readonly Dictionary<CommandId, KeyBinding> Overrides = [];

    //steps at each change of the overrides
    private static int Changes;

    /// <summary>Steps at each change of a binding, so a control that shows a key names it again.</summary>
    public static int Generation => Volatile.Read(ref Changes);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>Default binding + context for every command. The single source of truth for out-of-box chords.</summary>
    public static readonly FrozenDictionary<CommandId, KeybindDefault> Defaults = new Dictionary<CommandId, KeybindDefault>
    {
        // ── TextEditing (UITextBox) ── primary-modifier actions bind to Meta (Ctrl on Win/Linux, Cmd on
        // macOS). On Windows Meta≡Ctrl, so these are byte-for-byte the current chords.
        [CommandId.Editor_Copy]      = new(new KeyChord(Keys.C, ChordMods.Meta), KeybindContext.TextEditing, repeats: true),
        [CommandId.Editor_Cut]       = new(new KeyChord(Keys.X, ChordMods.Meta), KeybindContext.TextEditing, repeats: true),
        [CommandId.Editor_Paste]     = new(new KeyChord(Keys.V, ChordMods.Meta), KeybindContext.TextEditing, repeats: true),
        [CommandId.Editor_Undo]      = new(new KeyChord(Keys.Z, ChordMods.Meta), KeybindContext.TextEditing, repeats: true),

        //redo has two historical chords on the same OS: Ctrl+Shift+Z (primary, → Cmd+Shift+Z on macOS) and
        //literal Ctrl+Y (secondary). Both must resolve to redo for parity with the live editor handler.
        [CommandId.Editor_Redo]      = new(new KeyChord(Keys.Z, ChordMods.Meta | ChordMods.Shift), new KeyChord(Keys.Y, ChordMods.Ctrl), KeybindContext.TextEditing, repeats: true),

        //select-all is Meta+A: on Windows that is Ctrl+A, the universal Select-All convention. Line-start is no
        //longer bound to Ctrl+A (see below), so there is nothing to collide with — we favour the average user's
        //expectation over the readline carve-out this used to preserve.
        [CommandId.Editor_SelectAll] = new(new KeyChord(Keys.A, ChordMods.Meta), KeybindContext.TextEditing, repeats: true),

        //readline line-start/end kept as remappable commands, but defaulted OFF Ctrl+A/Ctrl+E onto Alt+Left/Right
        //so Ctrl+A is free for select-all above. Alt is unread by the literal text handlers, so these are
        //collision-free with the Ctrl/Ctrl+Shift+arrow word nav and word-selection. Home/End still do line
        //start/end for everyone; power users who want emacs bindings can rebind these back to Ctrl+A/Ctrl+E.
        [CommandId.Editor_LineStart] = new(new KeyChord(Keys.Left, ChordMods.Alt), KeybindContext.TextEditing, repeats: true),
        [CommandId.Editor_LineEnd]   = new(new KeyChord(Keys.Right, ChordMods.Alt), KeybindContext.TextEditing, repeats: true),

        // ── ReadView (UILabel, read-only) ── select-all is Meta+A (Ctrl+A), matching the editor for average-user
        // consistency. NOTE: this deliberately changes the old live UILabel handler, which was Ctrl+Shift+A.
        [CommandId.Read_Copy]        = new(new KeyChord(Keys.C, ChordMods.Meta), KeybindContext.ReadView, repeats: true),
        [CommandId.Read_SelectAll]   = new(new KeyChord(Keys.A, ChordMods.Meta), KeybindContext.ReadView, repeats: true),

        // ── WorldHud (WorldScreen.OnRootKeyDown) ── plain physical chords (no primary modifier unless the
        // live handler already required one). These bind byte-for-byte to the current hotkeys; the handler
        // resolves them via Matches, so extra modifiers no longer fall through (a deliberate tightening — the
        // affected combos have no intended function). Shift is a real part of the shout/whisper/scroll chords.
        [CommandId.World_CycleWindowSize]     = new(new KeyChord(Keys.Enter, ChordMods.Alt), KeybindContext.WorldHud),
        [CommandId.World_ChatFocus]           = new(new KeyChord(Keys.Enter), KeybindContext.WorldHud),
        [CommandId.World_TogglePauseMenu]     = new(new KeyChord(Keys.Q), KeybindContext.WorldHud),
        [CommandId.World_ToggleBoard]         = new(new KeyChord(Keys.W), KeybindContext.WorldHud),
        [CommandId.World_ToggleWorldList]     = new(new KeyChord(Keys.E), KeybindContext.WorldHud),
        [CommandId.World_ToggleSocialStatus]  = new(new KeyChord(Keys.R), KeybindContext.WorldHud),
        [CommandId.World_Assail]              = new(new KeyChord(Keys.Space), KeybindContext.WorldHud, repeats: true),
        [CommandId.World_Shout]               = new(new KeyChord(Keys.D1, ChordMods.Shift), KeybindContext.WorldHud),
        [CommandId.World_Whisper]             = new(new KeyChord(Keys.OemQuotes, ChordMods.Shift), KeybindContext.WorldHud),
        [CommandId.World_ToggleTabMap]        = new(new KeyChord(Keys.Tab), KeybindContext.WorldHud),
        [CommandId.World_TabMapZoomIn]        = new(new KeyChord(Keys.PageUp), KeybindContext.WorldHud, repeats: true),
        [CommandId.World_TabMapZoomOut]       = new(new KeyChord(Keys.PageDown), KeybindContext.WorldHud, repeats: true),
        [CommandId.World_HelpMerchant]        = new(new KeyChord(Keys.F1), KeybindContext.WorldHud),
        [CommandId.World_MacroMenu]           = new(new KeyChord(Keys.F3), KeybindContext.WorldHud),
        [CommandId.World_Settings]            = new(new KeyChord(Keys.F4), KeybindContext.WorldHud),
        [CommandId.World_Refresh]             = new(new KeyChord(Keys.F5), KeybindContext.WorldHud),
        [CommandId.World_BoardList]           = new(new KeyChord(Keys.F7), KeybindContext.WorldHud),
        [CommandId.World_KeybindMenu]         = new(new KeyChord(Keys.F8), KeybindContext.WorldHud),
        [CommandId.World_IgnoreList]          = new(new KeyChord(Keys.F9), KeybindContext.WorldHud),
        [CommandId.World_FriendsList]         = new(new KeyChord(Keys.F10), KeybindContext.WorldHud),
        [CommandId.World_SwapHudLayout]       = new(new KeyChord(Keys.OemQuestion), KeybindContext.WorldHud),
        [CommandId.World_ToggleMainHud]       = new(new KeyChord(Keys.OemQuestion, ChordMods.Shift), KeybindContext.WorldHud),
        //no default key, so it takes no key from a player's bindings (BRIG-216)
        [CommandId.World_FocusedChat]         = new(new KeyChord(Keys.None), KeybindContext.WorldHud),
        //no default key: F1 is the help merchant (BRIG-153)
        [CommandId.World_ToggleHelp]          = new(new KeyChord(Keys.None), KeybindContext.WorldHud),
        [CommandId.World_ToggleRecording]     = new(new KeyChord(Keys.J, ChordMods.Alt), KeybindContext.WorldHud),
        [CommandId.World_UnequipWeaponShield] = new(new KeyChord(Keys.OemTilde), KeybindContext.WorldHud),
        [CommandId.World_GroupHighlight]      = new(new KeyChord(Keys.J), KeybindContext.WorldHud),
        [CommandId.World_PickupItem]          = new(new KeyChord(Keys.B), KeybindContext.WorldHud, repeats: true),
        [CommandId.World_TownMap]             = new(new KeyChord(Keys.T), KeybindContext.WorldHud),
        [CommandId.World_GroupPanel]          = new(new KeyChord(Keys.Y), KeybindContext.WorldHud),
        // HUD tab panels — bare key switches to the tab; the Shift-variant selects the alternate panel (or
        // expands, for Inventory). Matches the old HudTabHotkeys switch's bare/Shift cases; extra modifiers no
        // longer fall through (consistent with the WorldHud exact-chord tightening). Base and alt are
        // independent bindings.
        [CommandId.World_TabInventory]        = new(new KeyChord(Keys.A), KeybindContext.WorldHud),
        [CommandId.World_TabInventoryExpand]  = new(new KeyChord(Keys.A, ChordMods.Shift), KeybindContext.WorldHud),
        [CommandId.World_TabSkills]           = new(new KeyChord(Keys.S), KeybindContext.WorldHud),
        [CommandId.World_TabSkillsAlt]        = new(new KeyChord(Keys.S, ChordMods.Shift), KeybindContext.WorldHud),
        [CommandId.World_TabSpells]           = new(new KeyChord(Keys.D), KeybindContext.WorldHud),
        [CommandId.World_TabSpellsAlt]        = new(new KeyChord(Keys.D, ChordMods.Shift), KeybindContext.WorldHud),
        [CommandId.World_TabChat]             = new(new KeyChord(Keys.F), KeybindContext.WorldHud),
        [CommandId.World_TabChatHistory]      = new(new KeyChord(Keys.F, ChordMods.Shift), KeybindContext.WorldHud),
        [CommandId.World_TabStats]            = new(new KeyChord(Keys.G), KeybindContext.WorldHud),
        [CommandId.World_TabStatsExtended]    = new(new KeyChord(Keys.G, ChordMods.Shift), KeybindContext.WorldHud),
        [CommandId.World_TabTools]            = new(new KeyChord(Keys.H), KeybindContext.WorldHud),

        [CommandId.World_ChatScrollUp]        = new(new KeyChord(Keys.Up, ChordMods.Shift), KeybindContext.WorldHud, repeats: true),
        [CommandId.World_ChatScrollDown]      = new(new KeyChord(Keys.Down, ChordMods.Shift), KeybindContext.WorldHud, repeats: true),

        // ── Slots and emotes ── the number row (BRIG-42). A bare key is a slot, so Shift+1 stays Shout. Both take the repeats
        // of a held key: the emote plays again when the player is at rest, and the world screen consumes the repeat of a
        // slot key with no use, so the key does not go on to another command that has it.
        [CommandId.World_Slot1]               = Slot(Keys.D1),
        [CommandId.World_Slot2]               = Slot(Keys.D2),
        [CommandId.World_Slot3]               = Slot(Keys.D3),
        [CommandId.World_Slot4]               = Slot(Keys.D4),
        [CommandId.World_Slot5]               = Slot(Keys.D5),
        [CommandId.World_Slot6]               = Slot(Keys.D6),
        [CommandId.World_Slot7]               = Slot(Keys.D7),
        [CommandId.World_Slot8]               = Slot(Keys.D8),
        [CommandId.World_Slot9]               = Slot(Keys.D9),
        [CommandId.World_Slot10]              = Slot(Keys.D0),
        [CommandId.World_Slot11]              = Slot(Keys.OemMinus),
        [CommandId.World_Slot12]              = Slot(Keys.OemPlus),

        [CommandId.Emote_Smile]               = Emote(Keys.D1, ChordMods.Ctrl),
        [CommandId.Emote_Cry]                 = Emote(Keys.D2, ChordMods.Ctrl),
        [CommandId.Emote_Frown]               = Emote(Keys.D3, ChordMods.Ctrl),
        [CommandId.Emote_Wink]                = Emote(Keys.D4, ChordMods.Ctrl),
        [CommandId.Emote_Surprise]            = Emote(Keys.D5, ChordMods.Ctrl),
        [CommandId.Emote_Tongue]              = Emote(Keys.D6, ChordMods.Ctrl),
        [CommandId.Emote_Pleasant]            = Emote(Keys.D7, ChordMods.Ctrl),
        [CommandId.Emote_Snore]               = Emote(Keys.D8, ChordMods.Ctrl),
        [CommandId.Emote_Mouth]               = Emote(Keys.D9, ChordMods.Ctrl),
        [CommandId.Emote_BlowKiss]            = Emote(Keys.D0, ChordMods.Ctrl),
        [CommandId.Emote_Wave]                = Emote(Keys.OemMinus, ChordMods.Ctrl),
        [CommandId.Emote_RockOn]              = Emote(Keys.D1, ChordMods.Ctrl | ChordMods.Alt),
        [CommandId.Emote_Peace]               = Emote(Keys.D2, ChordMods.Ctrl | ChordMods.Alt),
        [CommandId.Emote_Stop]                = Emote(Keys.D3, ChordMods.Ctrl | ChordMods.Alt),
        [CommandId.Emote_Ouch]                = Emote(Keys.D4, ChordMods.Ctrl | ChordMods.Alt),
        [CommandId.Emote_Impatient]           = Emote(Keys.D5, ChordMods.Ctrl | ChordMods.Alt),
        [CommandId.Emote_Shock]               = Emote(Keys.D6, ChordMods.Ctrl | ChordMods.Alt),
        [CommandId.Emote_Pleasure]            = Emote(Keys.D7, ChordMods.Ctrl | ChordMods.Alt),
        [CommandId.Emote_Love]                = Emote(Keys.D8, ChordMods.Ctrl | ChordMods.Alt),
        [CommandId.Emote_SweatDrop]           = Emote(Keys.D9, ChordMods.Ctrl | ChordMods.Alt),
        [CommandId.Emote_Whistle]             = Emote(Keys.D0, ChordMods.Ctrl | ChordMods.Alt),
        [CommandId.Emote_Irritation]          = Emote(Keys.OemMinus, ChordMods.Ctrl | ChordMods.Alt),
        [CommandId.Emote_Silly]               = Emote(Keys.D1, ChordMods.Alt),
        [CommandId.Emote_Cute]                = Emote(Keys.D2, ChordMods.Alt),
        [CommandId.Emote_Yelling]             = Emote(Keys.D3, ChordMods.Alt),
        [CommandId.Emote_Mischievous]         = Emote(Keys.D4, ChordMods.Alt),
        [CommandId.Emote_Evil]                = Emote(Keys.D5, ChordMods.Alt),
        [CommandId.Emote_Horror]              = Emote(Keys.D6, ChordMods.Alt),
        [CommandId.Emote_PuppyDog]            = Emote(Keys.D7, ChordMods.Alt),
        [CommandId.Emote_StoneFaced]          = Emote(Keys.D8, ChordMods.Alt),
        [CommandId.Emote_Tears]               = Emote(Keys.D9, ChordMods.Alt),
        [CommandId.Emote_FiredUp]             = Emote(Keys.D0, ChordMods.Alt),
        [CommandId.Emote_Confused]            = Emote(Keys.OemMinus, ChordMods.Alt),

        // ── Movement ── arrow (primary) + Z/X/C/V (secondary), both bare — byte-for-byte the old direction
        // switch (Up/C, Right/V, Down/X, Left/Z), now exact-chord and rebindable. The bare arrows carry no
        // Shift, so they never collide with the Shift-arrow chat-scroll chords above.
        [CommandId.Move_Up]    = new(new KeyChord(Keys.Up), new KeyChord(Keys.C), KeybindContext.WorldHud, repeats: true),
        [CommandId.Move_Right] = new(new KeyChord(Keys.Right), new KeyChord(Keys.V), KeybindContext.WorldHud, repeats: true),
        [CommandId.Move_Down]  = new(new KeyChord(Keys.Down), new KeyChord(Keys.X), KeybindContext.WorldHud, repeats: true),
        [CommandId.Move_Left]  = new(new KeyChord(Keys.Left), new KeyChord(Keys.Z), KeybindContext.WorldHud, repeats: true)
    }.ToFrozenDictionary();

    private static KeybindDefault Slot(Keys key) => new(new KeyChord(key), KeybindContext.WorldHud, repeats: true);

    private static KeybindDefault Emote(Keys key, ChordMods mods) => new(new KeyChord(key, mods), KeybindContext.WorldHud, repeats: true);

    /// <summary>
    ///     Per-OS default-value overlay: commands whose out-of-box binding differs on macOS beyond the
    ///     <see cref="ChordMods.Meta" /> resolution the base table already handles for free. Applied over
    ///     <see cref="Defaults" /> only when macOS defaults are active (see <see cref="MacDefaultsActive" />).
    ///     The context never diverges by OS, so it is read from <see cref="Defaults" />, not here.
    ///     <para>
    ///         Seeded only with line-nav today; this is also the home for future non-additive mac defaults the
    ///         plan mentions (e.g. Cmd+, for settings, Fn-key ergonomics) which would <i>replace</i> a primary
    ///         rather than add a secondary. Entries store the full binding so either shape is expressible.
    ///     </para>
    /// </summary>
    private static readonly FrozenDictionary<CommandId, KeyBinding> MacDefaults = new Dictionary<CommandId, KeyBinding>
    {
        //mac-native line nav: Cmd+Left/Right, added as a SECONDARY on top of the cross-OS Alt+Left/Right primary
        //so macOS users get both the portable chord and the platform-native one. The primary MUST stay equal to
        //the base default's (MacDefaults_LineNav_KeepTheBasePrimary guards this) — this entry is purely additive.
        [CommandId.Editor_LineStart] = new(new KeyChord(Keys.Left, ChordMods.Alt), new KeyChord(Keys.Left, ChordMods.Meta)),
        [CommandId.Editor_LineEnd]   = new(new KeyChord(Keys.Right, ChordMods.Alt), new KeyChord(Keys.Right, ChordMods.Meta))
    }.ToFrozenDictionary();

    //test seam: whether the macOS default-value overlay applies. Defaults to the real OS; tests flip it to
    //exercise the overlay on a non-mac host, mirroring how WinKey/MacKey simulate per-OS events in the resolver.
    //NOTE: KeybindCatalog.Format's Cmd/Ctrl rendering keys off the real OS, not this seam — equal in production
    //(both derive from the OS), so display and value stay consistent; only a test flipping this on a non-mac host
    //would see them diverge.
    internal static bool MacDefaultsActive = OperatingSystem.IsMacOS();

    /// <summary>
    ///     The out-of-box binding for <paramref name="id" /> on the active platform: the macOS overlay value when
    ///     one exists and macOS defaults are active, else the cross-OS <see cref="Defaults" /> value. The single
    ///     accessor every default read goes through, so per-OS values flow to resolve/display/reset uniformly.
    /// </summary>
    public static KeyBinding EffectiveDefault(CommandId id) =>
        MacDefaultsActive && MacDefaults.TryGetValue(id, out var mac) ? mac : Defaults[id].Binding;

    /// <summary>The binding currently bound to <paramref name="id" /> (override if set, else default).</summary>
    public static KeyBinding Effective(CommandId id)
    {
        using var scope = Gate.EnterScope();

        return Overrides.TryGetValue(id, out var binding) ? binding : EffectiveDefault(id);
    }

    /// <summary>
    ///     True if <paramref name="e" /> hits either chord of the binding for <paramref name="id" />. A key repeat of the OS
    ///     matches only a command that repeats (<see cref="KeybindDefault.Repeats" />).
    /// </summary>
    public static bool Matches(KeyEvent e, CommandId id) => (!e.IsRepeat || Defaults[id].Repeats) && IsChordOf(e, id);

    /// <summary>True if <paramref name="e" /> hits either chord of <paramref name="id" />, also as a key repeat.</summary>
    public static bool IsChordOf(KeyEvent e, CommandId id)
    {
        var binding = Effective(id);
        var match = Defaults[id].Match;

        return ChordMatches(binding.Primary, e, match) || (binding.Secondary is { } secondary && ChordMatches(secondary, e, match));
    }

    /// <summary>The key of the debug overlay, and with Shift of the dev menu. The client takes it before the keybinds.</summary>
    public const Keys DEBUG_OVERLAY_KEY = Keys.F11;

    /// <summary>The key of the screenshot. The client takes it before the keybinds.</summary>
    public const Keys SCREENSHOT_KEY = Keys.F12;

    /// <summary>True for a key that the client takes before the keybinds, with any modifier.</summary>
    public static bool IsReserved(Keys key) => key is DEBUG_OVERLAY_KEY or SCREENSHOT_KEY;

    /// <summary>How the chords of <paramref name="id" /> match a key: by its place, or by its label (BRIG-83).</summary>
    public static KeyMatch MatchOf(CommandId id) => Defaults[id].Match;

    /// <summary>
    ///     Whether <paramref name="e" /> is one of the mutually-exclusive Q/W/E/R toggle-panel hotkeys (Pause,
    ///     Bulletin Board, World List, Social Status). One home for that group so a new toggle panel is added in a
    ///     single place rather than being silently missed by callers that switch between them.
    /// </summary>
    public static bool IsToggleGroupCommand(KeyEvent e) =>
        Matches(e, CommandId.World_TogglePauseMenu)
        || Matches(e, CommandId.World_ToggleBoard)
        || Matches(e, CommandId.World_ToggleWorldList)
        || Matches(e, CommandId.World_ToggleSocialStatus);

    /// <summary>
    ///     The command bound to <paramref name="e" /> within <paramref name="context" />, or null. Bindings
    ///     never overlap within a context by design (enforced by test), so match order is irrelevant.
    /// </summary>
    public static CommandId? Resolve(KeyEvent e, KeybindContext context)
    {
        foreach (var (id, def) in Defaults)
        {
            if (def.Context != context)
                continue;

            if (Matches(e, id))
                return id;
        }

        return null;
    }

    /// <summary>
    ///     Poll-time held check for a bound chord: its key is down and the live modifier state matches.
    ///     Reserved for a future polled / fluid-movement model — B4 kept movement keydown-driven and resolves
    ///     it via <see cref="Matches" />, so nothing consumes this yet.
    /// </summary>
    public static bool IsHeld(CommandId id)
    {
        var binding = Effective(id);

        return ChordHeld(binding.Primary) || (binding.Secondary is { } secondary && ChordHeld(secondary));
    }

    //the key of an event that a chord of the match names
    private static Keys KeyOf(KeyEvent e, KeyMatch match) => match == KeyMatch.Label ? e.LabelKey : e.Key;

    //an unbound chord (no key) matches no event
    private static bool ChordMatches(KeyChord chord, KeyEvent e, KeyMatch match) =>
        chord.IsBound && (KeyOf(e, match) == chord.Key) && ModsMatch(chord, e.Shift, e.Alt, e.Ctrl, e.Meta);

    private static bool ChordHeld(KeyChord chord)
    {
        if (!InputBuffer.IsKeyHeld(chord.Key))
            return false;

        var mods = InputBuffer.CurrentModifiers;

        return ModsMatch(
            chord,
            (mods & KeyModifiers.Shift) != 0,
            (mods & KeyModifiers.Alt) != 0,
            (mods & KeyModifiers.Ctrl) != 0,
            (mods & KeyModifiers.Meta) != 0);
    }

    /// <summary>
    ///     Modifier comparison shared by <see cref="ChordMatches" /> and <see cref="ChordHeld" />. Shift/Alt
    ///     match exactly. The primary modifier has two channels: a <see cref="ChordMods.Meta" /> chord matches
    ///     when Meta is down (Ctrl on Win/Linux, Cmd on macOS); a literal <see cref="ChordMods.Ctrl" /> chord
    ///     matches when Ctrl is down; a chord with neither requires no primary modifier at all.
    ///     <para>
    ///         On Windows Ctrl and Meta are the same physical key (both bits set together), so a Meta chord
    ///         must ignore the shadow Ctrl bit rather than demand an exact set. The same leniency is applied on
    ///         macOS where the keys are distinct — intentional asymmetry: an obscure Cmd+Ctrl+C still counts as
    ///         Copy. That's harmless, and keeping one branch keeps the Windows entanglement correct.
    ///     </para>
    /// </summary>
    private static bool ModsMatch(KeyChord chord, bool shift, bool alt, bool ctrl, bool meta)
    {
        if (chord.HasShift != shift || chord.HasAlt != alt)
            return false;

        if (chord.HasMeta)
            return meta;

        if (chord.HasCtrl)
            return ctrl;

        return !meta && !ctrl;
    }

    //the HUD tab-switch keys (A/S/D/F/G/H) used to be reserved here (they were a modifier-agnostic literal
    //switch that ran before the resolver and would shadow any rebind). They are now resolver-driven WorldHud
    //commands (World_Tab*), so the reserve and IsShadowed are gone — those keys rebind like any other.

    /// <summary>
    ///     The commands of the 12 slots, from the left (BRIG-42): the hotbar on the new HUD, the tab that shows on a retail
    ///     layout, and the macros of the retail chat tabs.
    /// </summary>
    public static readonly ImmutableArray<CommandId> SlotCommands =
    [
        CommandId.World_Slot1,
        CommandId.World_Slot2,
        CommandId.World_Slot3,
        CommandId.World_Slot4,
        CommandId.World_Slot5,
        CommandId.World_Slot6,
        CommandId.World_Slot7,
        CommandId.World_Slot8,
        CommandId.World_Slot9,
        CommandId.World_Slot10,
        CommandId.World_Slot11,
        CommandId.World_Slot12
    ];

    /// <summary>
    ///     The slot, from 0, whose key <paramref name="e" /> is, or null. A repeat of a held key gives its slot too: the
    ///     caller consumes it and does not use the slot again.
    /// </summary>
    public static int? SlotOf(KeyEvent e)
    {
        for (var i = 0; i < SlotCommands.Length; i++)
            if (Matches(e, SlotCommands[i]))
                return i;

        return null;
    }

    //bare modifier keys — never a chord on their own; the rebinder ignores them and waits for a real key.
    private static readonly FrozenSet<Keys> ModifierKeys = new[]
    {
        Keys.LeftShift, Keys.RightShift, Keys.LeftControl, Keys.RightControl,
        Keys.LeftAlt, Keys.RightAlt, Keys.LeftWindows, Keys.RightWindows
    }.ToFrozenSet();

    /// <summary>
    ///     Converts a captured key event into the chord it represents, or null when the key is a bare modifier
    ///     (the rebinder ignores pure-modifier presses and waits for a real key). Normalises the primary
    ///     modifier: a press reporting <see cref="KeyModifiers.Meta" /> (Windows Ctrl, macOS Cmd) records the
    ///     portable <see cref="ChordMods.Meta" />, while a macOS physical-Ctrl press (Ctrl without Meta) records
    ///     literal <see cref="ChordMods.Ctrl" />. The decode counterpart to <see cref="EventForChord" />. A chord of a
    ///     <see cref="KeyMatch.Label" /> command takes the label of the key, so it matches as it is saved (BRIG-83).
    /// </summary>
    public static KeyChord? ChordFromEvent(KeyEvent e, KeyMatch match)
    {
        //a key with no label (KeyLabels.FromKeycode) gives a label command no chord
        if (e.Key == Keys.None || ModifierKeys.Contains(e.Key) || KeyOf(e, match) is not (not Keys.None and var key))
            return null;

        var mods = ChordMods.None;

        if (e.Shift)
            mods |= ChordMods.Shift;

        if (e.Alt)
            mods |= ChordMods.Alt;

        if (e.Meta)
            mods |= ChordMods.Meta;
        else if (e.Ctrl)
            mods |= ChordMods.Ctrl;

        return new KeyChord(key, mods);
    }

    /// <summary>
    ///     Commands in <paramref name="context" /> — other than <paramref name="excluding" /> — whose effective
    ///     binding fires on the same physical keystroke as <paramref name="candidate" />. Built by synthesising
    ///     the event <paramref name="candidate" /> produces on the current OS (mirroring
    ///     <c>InputBuffer.TranslateSdlMods</c>), so the Windows <see cref="ChordMods.Meta" />≡Ctrl overlap is
    ///     honoured: a Meta chord and a literal-Ctrl chord on the same key conflict there but not on macOS.
    /// </summary>
    public static IReadOnlyList<CommandId> FindConflicts(CommandId excluding, KeyChord candidate, KeybindContext context)
    {
        //an unbound chord (no key, the default of focused chat, BRIG-216) conflicts with none: no chord matches its probe
        var probe = EventForChord(candidate);
        var conflicts = new List<CommandId>();

        foreach (var (id, def) in Defaults)
        {
            if (id == excluding || def.Context != context)
                continue;

            if (Matches(probe, id))
                conflicts.Add(id);
        }

        return conflicts;
    }

    //the KeyDownEvent a chord would produce on the current OS. Non-macOS collapses Meta and Ctrl onto the same
    //physical key (both bits set), matching how InputBuffer reports a Ctrl press. Its label is its key, so the probe
    //hits a chord of either match.
    private static KeyEvent EventForChord(KeyChord chord)
    {
        var mods = KeyModifiers.None;

        if (chord.HasShift)
            mods |= KeyModifiers.Shift;

        if (chord.HasAlt)
            mods |= KeyModifiers.Alt;

        if (OperatingSystem.IsMacOS())
        {
            if (chord.HasMeta)
                mods |= KeyModifiers.Meta;

            if (chord.HasCtrl)
                mods |= KeyModifiers.Ctrl;
        } else if (chord.HasMeta || chord.HasCtrl)
            mods |= KeyModifiers.Ctrl | KeyModifiers.Meta;

        return new KeyDownEvent { Key = chord.Key, Modifiers = mods };
    }

    /// <summary>True if <paramref name="id" />'s default binding has a secondary chord (so the rebinder shows a
    ///     second field for it). Movement commands do; the single-chord world hotkeys don't. Reads the per-OS
    ///     default, so a command can gain a secondary on one platform (e.g. line-nav's Cmd+Left/Right on macOS).</summary>
    public static bool SupportsSecondary(CommandId id) => EffectiveDefault(id).Secondary is not null;

    /// <summary>
    ///     Rebinds one slot of <paramref name="id" /> to <paramref name="chord" />, preserving the other slot.
    ///     Unlike <see cref="SetBinding(CommandId,KeyChord)" /> (which drops the secondary), this edits a single
    ///     field of a two-chord binding in place. Persist separately via <see cref="Save" />.
    /// </summary>
    public static void SetChord(CommandId id, ChordSlot slot, KeyChord chord)
    {
        using var scope = Gate.EnterScope();

        var current = Overrides.TryGetValue(id, out var existing) ? existing : EffectiveDefault(id);

        Overrides[id] = slot == ChordSlot.Primary
            ? current with { Primary = chord }
            : current with { Secondary = chord };

        Changes++;
    }

    /// <summary>Sets (or replaces) a user override to a single-chord binding. Persist via <see cref="Save" />.</summary>
    public static void SetBinding(CommandId id, KeyChord primary) => SetBinding(id, new KeyBinding(primary));

    /// <summary>Sets (or replaces) a user override. Persist separately via <see cref="Save" />.</summary>
    public static void SetBinding(CommandId id, KeyBinding binding)
    {
        using var scope = Gate.EnterScope();
        Overrides[id] = binding;
        Changes++;
    }

    /// <summary>Clears the override for one command, restoring its default.</summary>
    public static void ResetToDefault(CommandId id)
    {
        using var scope = Gate.EnterScope();
        Overrides.Remove(id);
        Changes++;
    }

    /// <summary>Clears all overrides, restoring every default.</summary>
    public static void ResetAll()
    {
        using var scope = Gate.EnterScope();
        Overrides.Clear();
        Changes++;
    }

    private const string FILE_DESCRIPTION = "key bindings";

    //the one GuardedFile of a keybinds path for the session
    private static GuardedFile FileAt(string path) => GuardedFile.ForSession(path, FILE_DESCRIPTION);

    /// <summary>
    ///     Loads overrides-only from <see cref="AppPaths.KeybindsFile" />, after it moves a <c>keybinds.json</c> that an
    ///     older client wrote in the game data folder (see <see cref="Load(string?, string)" />). Missing file → pure
    ///     defaults. A file that cannot be read gives the defaults, and its save is refused, so the defaults do not replace
    ///     the player's keys; a file that does not parse gives the defaults and is kept as <c>keybinds.json.bad</c> (see
    ///     <see cref="GuardedFile" />). Unknown command names (a renamed/removed <see cref="CommandId" /> or a hand-edited
    ///     typo) are skipped per-entry so one stale key doesn't discard every valid override.
    /// </summary>
    public static void Load() => Load(AppPaths.LegacySource(GlobalSettings.DataPath), AppPaths.KeybindsFile);

    /// <summary>
    ///     Loads the overrides from <paramref name="target" />. When it is missing, loads the <c>keybinds.json</c> that
    ///     clients before BRIG-184 wrote in <paramref name="dataPath" /> (the game data folder), saves it to
    ///     <paramref name="target" /> through <see cref="GuardedFile" />, and deletes the old file. Keybinds are
    ///     client-wide, like the other settings in <see cref="AppPaths.AppRoot" />; with two data folders, the file of the
    ///     first one that the client opens wins. An old file that cannot be read refuses the saves of
    ///     <paramref name="target" /> for the session: a save would make it, and the old file would never be read again.
    ///     An old file that does not parse stays where it is, and the defaults load. An old file that cannot be deleted,
    ///     or whose binds could not be saved to <paramref name="target" />, stays; after a later save makes
    ///     <paramref name="target" />, it is not read again. <paramref name="dataPath" /> is null when
    ///     <c>BRIGID_APP_ROOT</c> is set, because a temporary app folder must not take the player's file. Internal for
    ///     the tests.
    /// </summary>
    internal static void Load(string? dataPath, string target)
    {
        Load(target);

        if (!FileAt(target).WasMissing || string.IsNullOrWhiteSpace(dataPath))
            return;

        //the old file is read with no .bad copy: the data folder can be read-only, and a copy that fails marks the file
        //unreadable, which would refuse the saves of the new file at each start
        var legacy = Path.Combine(dataPath, FILE_NAME);
        var old = FileAt(legacy);
        var text = old.Read(File.ReadAllText, (string?)null);

        if (old.IsUnreadable)
        {
            FileAt(target).RefuseSavesUntilRead(legacy);

            return;
        }

        FileAt(target).EndRefusal();

        if (text is null)
            return;

        if (Parse(text) is not { } loaded)
        {
            NoticeDebugLog.Write($"[Keybinds] the old {FILE_NAME} in {dataPath} does not parse; it stays there, and the defaults load");

            return;
        }

        Apply(loaded);

        //two first starts at one time, with one app folder and two data folders, both find no file: the save of the second
        //does not replace the first, and its old file stays
        var result = FileAt(target).SaveJsonIfMissing(Snapshot(), JsonOptions);

        if (result == SaveResult.Kept)
            NoticeDebugLog.Write($"[Keybinds] another client moved its {FILE_NAME} to {target} first; the old {FILE_NAME} in {dataPath} stays");
        else if ((result == SaveResult.Saved) && DataDiagnostics.Try(() => File.Delete(legacy), $"delete the old {FILE_NAME} in {dataPath}"))
            NoticeDebugLog.Write($"[Keybinds] moved {FILE_NAME} from {dataPath} to {target}");
    }

    /// <summary>Loads the overrides from the file at <paramref name="path" />. Internal for the tests.</summary>
    internal static void Load(string path)
    {
        //string keys so an unknown command name can't fault the whole deserialize.
        if (FileAt(path).ReadJson<Dictionary<string, KeyBinding>>(JsonOptions) is { } loaded)
            Apply(loaded);
    }

    //the overrides of a file, or null when it does not parse
    private static Dictionary<string, KeyBinding>? Parse(string text)
    {
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, KeyBinding>>(text, JsonOptions);
        } catch (JsonException ex)
        {
            NoticeDebugLog.Write($"[Keybinds] {FILE_NAME} does not parse: {ex.Message}");

            return null;
        }
    }

    //replaces the overrides with those of a file; a command name that the client does not know is skipped
    private static void Apply(Dictionary<string, KeyBinding> loaded)
    {
        var skipped = 0;

        using var scope = Gate.EnterScope();
        Overrides.Clear();
        Changes++;

        foreach (var (name, binding) in loaded)
        {
            if (Enum.TryParse<CommandId>(name, out var id))
                Overrides[id] = binding;
            else
                skipped++;
        }

        if (skipped > 0)
            NoticeDebugLog.Write($"[Keybinds] skipped {skipped} unknown command(s) in {FILE_NAME}");
    }

    /// <summary>
    ///     Writes overrides-only to <see cref="AppPaths.KeybindsFile" />. Defaults are never serialized. A failed write is
    ///     logged, and a file whose read failed is not written.
    /// </summary>
    public static void Save() => Save(AppPaths.KeybindsFile);

    /// <summary>Writes the overrides to the file at <paramref name="path" />. Internal for the tests.</summary>
    internal static SaveResult Save(string path) => FileAt(path).SaveJson(Snapshot(), JsonOptions);

    private static Dictionary<CommandId, KeyBinding> Snapshot()
    {
        using (Gate.EnterScope())
            return new Dictionary<CommandId, KeyBinding>(Overrides);
    }
}

/// <summary>
///     A command's out-of-box binding, the context it resolves in, and whether a key repeat of the OS fires it again
///     (<see cref="Repeats" />). A toggle or a one-shot action does not repeat: a held key opens a window one time, and
///     does not open and close it at the repeat rate. Movement, assail, scrolls and the text editing keys repeat.
/// </summary>
public readonly record struct KeybindDefault(KeyBinding Binding, KeybindContext Context, bool Repeats = false)
{
    public KeybindDefault(KeyChord primary, KeybindContext context, bool repeats = false)
        : this(new KeyBinding(primary), context, repeats) { }

    public KeybindDefault(KeyChord primary, KeyChord secondary, KeybindContext context, bool repeats = false)
        : this(new KeyBinding(primary, secondary), context, repeats) { }

    /// <summary>The primary default chord (convenience for callers that don't care about the secondary).</summary>
    public KeyChord Chord => Binding.Primary;

    /// <summary>
    ///     How the command's chords match a key (BRIG-83). The text editing and read view shortcuts match the label, as
    ///     people know Ctrl+Z, Ctrl+A and Ctrl+C by the letter. The world keys match the place (Sabrael, 2026-10-22): the
    ///     tab row and the movement keys are places, and a letter key keeps its place on each layout. The match is the
    ///     command's, not the chord's, so <c>keybinds.json</c> has no new field; a file saved on QWERTY means the same,
    ///     and a text shortcut that a player rebound on another layout before BRIG-83 names the place of its key, which
    ///     now reads as a label.
    /// </summary>
    public KeyMatch Match => Context is KeybindContext.TextEditing or KeybindContext.ReadView ? KeyMatch.Label : KeyMatch.Position;
}
