namespace Brigid.Systems.Keybinds;

/// <summary>
///     The focus context a command belongs to. The active context follows the same signals
///     <c>InputDispatcher</c> already routes by (explicit focus, top control), so each handler resolves
///     only its own context's commands. Context lets the <i>same physical chord</i> mean different things
///     by focus (e.g. Meta+C copies in both an editable field and a read-only view, but they are distinct
///     commands so either can be rebound independently).
/// </summary>
public enum KeybindContext
{
    /// <summary>Editable text field (<c>UITextBox</c>).</summary>
    TextEditing,

    /// <summary>Read-only selectable text (<c>UILabel</c>).</summary>
    ReadView,

    /// <summary>A focused popup/modal on the control stack.</summary>
    Modal,

    /// <summary>World HUD / global hotkeys (<c>WorldScreen.OnRootKeyDown</c>).</summary>
    WorldHud
}

/// <summary>
///     Stable identifier for a rebindable action. Names are the JSON keys in <c>keybinds.json</c>, so they
///     must stay stable across releases (renaming a member orphans a user's override; the loader tolerates
///     that by skipping unknown names). Grouped by context; each has a default binding and context in
///     <see cref="Keybinds" />.
///     <para>
///         The <c>&lt;Group&gt;_&lt;Action&gt;</c> underscore naming is a <b>deliberate</b> convention (C# can't
///         nest enums): the prefix namespaces the command and doubles as a readable JSON-key separator. It
///         diverges from the codebase's other enums intentionally, and scales to <c>World_ToggleInventory</c>,
///         <c>Slot_Use1</c>, etc. as later phases add commands.
///     </para>
///     <para>
///         Only the TextEditing/ReadView commands are populated in the B1 foundation (the B2 pilot surface).
///         WorldHud/Modal and held-action movement commands are added by their migration phases (B3/B4),
///         where their defaults can be verified byte-for-byte against the live handler.
///     </para>
/// </summary>
public enum CommandId
{
    // ── TextEditing (UITextBox) ──
    Editor_Copy,
    Editor_Cut,
    Editor_Paste,
    Editor_Undo,
    Editor_Redo,
    Editor_SelectAll,

    /// <summary>
    ///     Line-start. Defaults to Alt+Left (Home also does line-start literally, for everyone). Kept as a
    ///     remappable command so power users can rebind it to classic readline Ctrl+A if they want.
    /// </summary>
    Editor_LineStart,

    /// <summary>Line-end. Defaults to Alt+Right (End also does line-end literally). Remappable (see Editor_LineStart).</summary>
    Editor_LineEnd,

    // ── ReadView (UILabel, read-only) ──
    Read_Copy,
    Read_SelectAll,

    // ── WorldHud (WorldScreen.OnRootKeyDown) ── discrete, single-chord player hotkeys. Contextual keys
    // (Escape) and the debug hotkeys stay literal in the handler — they
    // don't fit the one-command-one-chord model, so they're not rebindable via this catalog. The HUD tab
    // keys (Inventory/Skills/Spells/Chat/Stats/Tools) ARE rebindable: each has a base command (bare key) and,
    // where it has an alternate page, a separate Shift-variant command. Both route to
    // MainHudControl.HandleTabActivation: on the retail layouts it selects a tab or its alternate page
    // (UseShiftKeyForAltPanels, or a second press). On the new HUD A, S, G and Shift+G open windows, F and
    // Shift+F act on the chat box, and Shift+A, Shift+S, D, Shift+D and H do nothing (BRIG-156 D-E5). Base and
    // alt are independent bindings.

    /// <summary>Alt+Enter — cycle window size.</summary>
    World_CycleWindowSize,

    /// <summary>Enter — focus the chat input.</summary>
    World_ChatFocus,

    World_TogglePauseMenu,
    World_ToggleBoard,
    World_ToggleWorldList,
    World_ToggleSocialStatus,

    /// <summary>Spacebar — assail.</summary>
    World_Assail,

    /// <summary>Shift+1 — focus chat for a shout.</summary>
    World_Shout,

    /// <summary>Shift+" — focus chat for a whisper.</summary>
    World_Whisper,

    World_ToggleTabMap,
    World_TabMapZoomIn,
    World_TabMapZoomOut,
    World_HelpMerchant,
    World_MacroMenu,
    World_Settings,
    World_Refresh,
    World_BoardList,

    /// <summary>F8 — open the Options modal to the Keybinds tab (mirrors F3 → Macros).</summary>
    World_KeybindMenu,
    World_IgnoreList,
    World_FriendsList,

    /// <summary>/ — hide and show the HUD, on each layout (BRIG-156 Q1). The name is in the saved key files.</summary>
    World_SwapHudLayout,

    /// <summary>Shift+/ — on a retail server step the layouts New, Regular and Mini (BRIG-156 D-E13); it does nothing on another server. The name is in the saved key files.</summary>
    World_ToggleMainHud,

    /// <summary>No default key — focused chat of the new HUD and back (BRIG-216); the max and Windowed buttons work without it.</summary>
    World_FocusedChat,

    /// <summary>No default key — the Help window of the new HUD (BRIG-153); the retail layouts show the hotkey help. F1 stays the help merchant.</summary>
    World_ToggleHelp,

    /// <summary>Alt+J — start or stop the chat recording to a journal, as on retail (BRIG-155).</summary>
    World_ToggleRecording,

    /// <summary>` — unequip weapon and shield.</summary>
    World_UnequipWeaponShield,

    /// <summary>J — flash group-member highlighting.</summary>
    World_GroupHighlight,

    /// <summary>B — pick up an item from under / in front of the player.</summary>
    World_PickupItem,

    /// <summary>T — toggle the town map.</summary>
    World_TownMap,

    /// <summary>Y — open the group panel (members tab).</summary>
    World_GroupPanel,

    // HUD tab panels — the bare-key command switches to the tab; the *Alt / *Expand / *History / *Extended
    // variant selects the tab's alternate panel (or expands, for Inventory). Tools has no alternate.
    World_TabInventory,
    World_TabInventoryExpand,
    World_TabSkills,
    World_TabSkillsAlt,
    World_TabSpells,
    World_TabSpellsAlt,
    World_TabChat,
    World_TabChatHistory,
    World_TabStats,
    World_TabStatsExtended,
    World_TabTools,

    World_ChatScrollUp,
    World_ChatScrollDown,

    // The slots of the hotbar, or of the tab that shows on a retail layout, from the left (BRIG-42). The number is the
    // slot, not the key: slot 10 is on 0 by default.
    World_Slot1,
    World_Slot2,
    World_Slot3,
    World_Slot4,
    World_Slot5,
    World_Slot6,
    World_Slot7,
    World_Slot8,
    World_Slot9,
    World_Slot10,
    World_Slot11,
    World_Slot12,

    // The emotes, by the name of their body animation (BRIG-42). The names are in the saved key files.
    Emote_Smile,
    Emote_Cry,
    Emote_Frown,
    Emote_Wink,
    Emote_Surprise,
    Emote_Tongue,
    Emote_Pleasant,
    Emote_Snore,
    Emote_Mouth,
    Emote_BlowKiss,
    Emote_Wave,
    Emote_RockOn,
    Emote_Peace,
    Emote_Stop,
    Emote_Ouch,
    Emote_Impatient,
    Emote_Shock,
    Emote_Pleasure,
    Emote_Love,
    Emote_SweatDrop,
    Emote_Whistle,
    Emote_Irritation,
    Emote_Silly,
    Emote_Cute,
    Emote_Yelling,
    Emote_Mischievous,
    Emote_Evil,
    Emote_Horror,
    Emote_PuppyDog,
    Emote_StoneFaced,
    Emote_Tears,
    Emote_FiredUp,
    Emote_Confused,

    // ── Movement (WorldScreen.OnRootKeyDown direction switch) ── keydown-driven, NOT polled: the handler
    // resolves each keydown to a direction via Matches, then the existing turn / predict-walk / queue logic
    // runs unchanged. Each direction carries the arrow key (primary) and the Z/X/C/V key (secondary).
    // Movement stays exact-chord like the other WorldHud commands, so a keydown with extra modifiers no
    // longer walks (the old switch ignored modifiers). Held-walking still rides OS key-repeat; Keybinds.IsHeld
    // is reserved for a future polled / fluid-movement model, which is where the plan's original "poll via
    // IsHeld" premise actually belongs.
    Move_Up,
    Move_Down,
    Move_Left,
    Move_Right
}
