#region
using System.Collections.Frozen;
using System.Runtime.InteropServices;
using Brigid.Systems.Keybinds;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid;

/// <summary>
///     Static, process-global input buffer. Captures keyboard, text, mouse button, and
///     mouse wheel events from SDL via a single <c>SDL_AddEventWatch</c> callback so that
///     every discrete event is preserved in its true OS post order and carries the modifier
///     state that was live at the moment it fired. Also tracks the live cursor position
///     (refreshed from <c>SDL_GetMouseState</c> on every <see cref="Update" />).
///     <para>
///         Lifecycle: call <see cref="Initialize" /> once at startup (installs the SDL
///         watcher), then <see cref="Update" /> at the start of every frame (drains the
///         accumulated events into the frame snapshot and refreshes the cursor position),
///         and <see cref="Shutdown" /> on application exit (removes the watcher). Any code
///         can read the static query surface: <see cref="MouseX" /> / <see cref="MouseY" />,
///         <see cref="IsKeyHeld" /> / <see cref="WasKeyPressed" /> / <see cref="WasKeyReleased" />,
///         <see cref="TextInput" />, and the chronologically-ordered <see cref="Events" /> stream.
///     </para>
/// </summary>
public static class InputBuffer
{
    //─────────────────────────────────────────────────────────────────────────────
    //  live state (held / tracked across frames, updated by the SDL watcher)
    //─────────────────────────────────────────────────────────────────────────────

    //each held key by its scancode, and the label of its press: the main minus and the keypad's minus are one Keys value
    private static readonly Dictionary<int, (Keys Key, Keys Label)> HeldKeys = [];

    //the first scancode of each key: the main Enter and minus keys, not the numpad keys that map to them
    private static readonly Lazy<FrozenDictionary<Keys, int>> Scancodes = new(BuildScancodes);
    private static int RawMouseX;
    private static int RawMouseY;
    private static float VirtualScaleX = 1f;
    private static float VirtualScaleY = 1f;

    //the cursor position that the BRIG-184 test driver gives, in virtual pixels, used in place of SDL_GetMouseState while
    //it is set. A pushed SDL motion event does not move SDL's cursor, and SDL_WarpMouseInWindow moves the real one.
    private static (int X, int Y)? PointerOverride;

    //─────────────────────────────────────────────────────────────────────────────
    //  accumulation buffer (filled by the watcher between Update() calls)
    //─────────────────────────────────────────────────────────────────────────────

    //authoritative chronological event stream — keyboard, text, mouse button, and
    //mouse wheel events interleaved in true OS post order. the dispatcher walks it
    //each frame, and Update() scans it once to populate the query-style frame
    //snapshot (FrameKeyPresses/FrameKeyReleases/TextBuffer).
    private static readonly List<BufferedInputEvent> PendingEvents = [];

    //─────────────────────────────────────────────────────────────────────────────
    //  frame snapshot (frozen at the start of each Update())
    //─────────────────────────────────────────────────────────────────────────────

    private static readonly HashSet<Keys> FrameKeyPresses = [];
    private static readonly HashSet<Keys> FrameKeyReleases = [];
    private static BufferedInputEvent[] EventBuffer = [];
    private static int EventCount;
    private static char[] TextBuffer = [];
    private static int TextCount;
    private static bool WasActivePreviousFrame = true;

    //─────────────────────────────────────────────────────────────────────────────
    //  unmanaged callback lifetime
    //─────────────────────────────────────────────────────────────────────────────

    //the SDL event watcher delegate — must be held in a static field so the GC doesn't
    //collect it while SDL still has the function pointer. SdlEventWatchPtr is also kept
    //so Shutdown() can pass the exact same pointer to SDL_DelEventWatch.
    private static Sdl.EventWatchCallback? SdlEventWatch;
    private static nint SdlEventWatchPtr;
    private static bool Initialized;

    //─────────────────────────────────────────────────────────────────────────────
    //  public query surface
    //─────────────────────────────────────────────────────────────────────────────

    /// <summary>
    ///     Current cursor X in virtual coordinates (640×480). Refreshed from
    ///     <c>SDL_GetMouseState</c> at the end of every <see cref="Update" /> after
    ///     <c>SDL_PumpEvents</c>, so it reflects the true end-of-frame cursor position
    ///     even when a macro fires its trailing move mid-frame.
    /// </summary>
    public static int MouseX => ToVirtualX(RawMouseX);

    /// <summary>
    ///     Current cursor Y in virtual coordinates (640×480). See <see cref="MouseX" />.
    /// </summary>
    public static int MouseY => ToVirtualY(RawMouseY);

    /// <summary>
    ///     The cursor position in virtual coordinates with the fractional part, which <see cref="MouseX" /> and
    ///     <see cref="MouseY" /> drop. The cursor draws at this point, so that it moves by native pixels (BRIG-217).
    /// </summary>
    public static Vector2 PointerPosition => new(ToVirtual(RawMouseX, VirtualScaleX), ToVirtual(RawMouseY, VirtualScaleY));

    /// <summary>
    ///     True while the pointer is in the game window. Outside it, <see cref="PointerPosition" /> keeps the last position in
    ///     the window, so the drawn cursor does not show (BRIG-217). Refreshed on every <see cref="Update" />.
    /// </summary>
    public static bool PointerInWindow { get; private set; } = true;

    //single point where raw window pixels → virtual 640×480 coords. called from the
    //MouseX/MouseY getters and from the per-event coordinate capture in the SDL
    //watcher — must always use the same transform so polled and event positions agree.
    //scale is per-axis because the backbuffer can be non-4:3 when the window is maximized
    //(the render target is stretch-drawn to fill in that case, not letterboxed).
    private static float ToVirtual(int raw, float scale) => raw / scale;
    private static int ToVirtualX(int raw) => (int)ToVirtual(raw, VirtualScaleX);
    private static int ToVirtualY(int raw) => (int)ToVirtual(raw, VirtualScaleY);

    /// <summary>
    ///     The window pixel that <see cref="MouseX" />/<see cref="MouseY" /> read back as the virtual point
    ///     (<paramref name="x" />, <paramref name="y" />): the centre of that virtual pixel. For the BRIG-184 test driver,
    ///     which puts a mouse event at a control.
    /// </summary>
    internal static (int X, int Y) ToWindowPoint(int x, int y) => ToWindowPoint(x, y, VirtualScaleX, VirtualScaleY);

    internal static (int X, int Y) ToWindowPoint(int x, int y, float scaleX, float scaleY)
        => ((int)((x + 0.5f) * scaleX), (int)((y + 0.5f) * scaleY));

    /// <summary>
    ///     Puts the cursor at the virtual point (<paramref name="x" />, <paramref name="y" />) from the next
    ///     <see cref="Update" /> on, in place of the real cursor. Only the BRIG-184 test driver calls it; the real cursor
    ///     does not move.
    /// </summary>
    internal static void SetPointerOverride(int x, int y) => PointerOverride = (x, y);

    /// <summary>Gives the cursor back to SDL from the next <see cref="Update" /> on.</summary>
    internal static void ClearPointerOverride() => PointerOverride = null;

    /// <summary>
    ///     Returns true if the key is currently held down (event-tracked, not polled).
    /// </summary>
    public static bool IsKeyHeld(Keys key)
    {
        foreach (var held in HeldKeys.Values)
            if (held.Key == key)
                return true;

        return false;
    }

    /// <summary>
    ///     Returns true if the key had a rising edge (was pressed) during this frame. OS
    ///     key-repeat events are filtered out — only the initial press fires.
    /// </summary>
    public static bool WasKeyPressed(Keys key) => FrameKeyPresses.Contains(key);

    /// <summary>
    ///     Returns true if the key had a falling edge (was released) during this frame.
    /// </summary>
    public static bool WasKeyReleased(Keys key) => FrameKeyReleases.Contains(key);

    /// <summary>
    ///     Characters typed during this frame (from TextInput events). Includes OS
    ///     key-repeat characters.
    /// </summary>
    public static ReadOnlySpan<char> TextInput => TextBuffer.AsSpan(0, TextCount);

    /// <summary>
    ///     Chronologically ordered input events for this frame. Keyboard, text, mouse
    ///     button, and mouse wheel events interleaved in the exact OS post order captured
    ///     by the SDL watcher. Consumers walk this stream and dispatch each event in
    ///     sequence so that rapid macros which mix multiple input kinds fire in their
    ///     original order rather than being reordered to all-of-type-A-then-all-of-type-B.
    /// </summary>
    public static ReadOnlySpan<BufferedInputEvent> Events => EventBuffer.AsSpan(0, EventCount);

    /// <summary>
    ///     Live modifier state from SDL — the same snapshot stamped onto each per-event
    ///     modifier field. Used for synthesized events (e.g. MouseMove) that don't have
    ///     an underlying buffered event to source modifiers from.
    /// </summary>
    public static KeyModifiers CurrentModifiers => TranslateSdlMods(Sdl.SDL_GetModState());

    /// <summary>
    ///     Sets the virtual-to-raw scale factor used by <see cref="MouseX" /> /
    ///     <see cref="MouseY" /> and by the per-click coordinate capture in the SDL watcher.
    ///     Called by <c>ChaosGame</c> whenever the window size changes.
    /// </summary>
    public static void SetVirtualScale(float scale)
    {
        VirtualScaleX = scale;
        VirtualScaleY = scale;
    }

    /// <summary>
    ///     Sets the per-axis raw→virtual scale. Used when the window is non-4:3 (maximized) and
    ///     the 640×480 render target is stretched to fill the backbuffer.
    /// </summary>
    public static void SetVirtualScale(float scaleX, float scaleY)
    {
        VirtualScaleX = scaleX;
        VirtualScaleY = scaleY;
    }

    //─────────────────────────────────────────────────────────────────────────────
    //  lifecycle
    //─────────────────────────────────────────────────────────────────────────────

    /// <summary>
    ///     Installs the SDL event watcher. Call once at startup, before the first
    ///     <see cref="Update" />. Idempotent — repeat calls are no-ops.
    /// </summary>
    public static void Initialize()
    {
        if (Initialized)
            return;

        SdlEventWatch = OnSdlEvent;
        SdlEventWatchPtr = Marshal.GetFunctionPointerForDelegate(SdlEventWatch);
        Sdl.SDL_AddEventWatch(SdlEventWatchPtr, nint.Zero);
        KeyLabels.UseSdlLayout();
        Initialized = true;
    }

    /// <summary>
    ///     Removes the SDL event watcher. Call once at application exit.
    /// </summary>
    public static void Shutdown()
    {
        if (!Initialized)
            return;

        Sdl.SDL_DelEventWatch(SdlEventWatchPtr, nint.Zero);
        SdlEventWatchPtr = nint.Zero;
        SdlEventWatch = null;
        Initialized = false;
    }

    /// <summary>
    ///     Freezes all buffered input for this frame. Call once at the start of each
    ///     game update before any consumer reads the query surface or the event stream.
    /// </summary>
    /// <param name="isActive">Whether the game window currently has focus. When <c>false</c>, all buffered input is dropped.</param>
    public static void Update(bool isActive)
    {
        //drain the OS event queue → our watcher fires for every event posted since
        //MonoGame's start-of-tick pump, SDL's internal cursor state advances to its
        //real current position, and any wheel notches arriving mid-frame are captured.
        //without this a macro that fires move→click→move→click→move in one frame would
        //leave the cursor's last-known position stuck at the penultimate move until
        //the next pump.
        Sdl.SDL_PumpEvents();

        EventCount = 0;
        TextCount = 0;
        FrameKeyPresses.Clear();
        FrameKeyReleases.Clear();

        //clear stuck held state on the active→inactive edge. while another window has
        //focus SDL doesn't deliver key-up events to us, so held keys would otherwise
        //persist as stale state until the user refocuses and re-taps.
        if (WasActivePreviousFrame && !isActive)
            HeldKeys.Clear();

        WasActivePreviousFrame = isActive;

        //do NOT early-return on !isActive: when the user clicks the unfocused window
        //with SDL_HINT_MOUSE_FOCUS_CLICKTHROUGH enabled, SDL queues MOUSEBUTTONDOWN one
        //frame before MonoGame's IsActive transitions to true. the watcher has already
        //captured it into PendingEvents — dropping here would swallow the focus click.
        //the watcher only delivers events for our window, so buffered events are always
        //legitimately ours regardless of the IsActive snapshot at Update time.

        //freeze the unified event stream and derive the query-style frame snapshot
        //in one pass. FrameKeyPresses/FrameKeyReleases/TextBuffer exist only so that
        //the O(1) accessors (WasKeyPressed etc.) don't have to scan Events each call.
        var pendingCount = PendingEvents.Count;

        if (pendingCount > 0)
        {
            if (EventBuffer.Length < pendingCount)
                EventBuffer = new BufferedInputEvent[Math.Max(pendingCount, 16)];

            //TextBuffer is sized to twice the total pending count: a text event is one scalar, at most two chars —
            //conservative but only grows on spikes.
            if (TextBuffer.Length < (pendingCount * 2))
                TextBuffer = new char[Math.Max(pendingCount * 2, 16)];

            for (var i = 0; i < pendingCount; i++)
            {
                var evt = PendingEvents[i];
                EventBuffer[EventCount++] = evt;

                switch (evt.Kind)
                {
                    case BufferedInputKind.KeyDown:
                        FrameKeyPresses.Add(evt.Key);

                        break;
                    case BufferedInputKind.KeyUp:
                        FrameKeyReleases.Add(evt.Key);

                        break;
                    case BufferedInputKind.TextInput:
                        foreach (var ch in evt.Text!)
                            TextBuffer[TextCount++] = ch;

                        break;
                }
            }

            PendingEvents.Clear();
        }

        if (PointerOverride is { } pointer)
        {
            //mapped at each update, so a new window scale (another display) keeps the same virtual point; the test
            //driver's pointer is in the window
            (RawMouseX, RawMouseY) = ToWindowPoint(pointer.X, pointer.Y);
            PointerInWindow = true;
        } else
        {
            //read the latest cursor position from SDL's internal state. the pump at the
            //top of this method guarantees this reflects every OS event up to now, so
            //MouseX / MouseY always show the true end-state of the cursor this frame.
            _ = Sdl.SDL_GetMouseState(out RawMouseX, out RawMouseY);
            PointerInWindow = Sdl.SDL_GetMouseFocus() != 0;
        }
    }

    /// <summary>
    ///     Drops input events the watcher buffered but that <see cref="Update" /> has not yet frozen into the per-frame
    ///     <see cref="Events" /> stream. Call right after a blocking modal (e.g. a native file dialog) that ran its own
    ///     message loop while the game loop was stalled, so clicks/keys captured during the block don't leak into the
    ///     next frame. Main-thread only, same as the watcher that fills the buffer.
    /// </summary>
    public static void DiscardPending() => PendingEvents.Clear();

    /// <summary>The events that the watcher buffered and <see cref="Update" /> has not frozen yet, for the tests.</summary>
    internal static IReadOnlyList<BufferedInputEvent> PendingForTests => PendingEvents;

    //─────────────────────────────────────────────────────────────────────────────
    //  SDL event watcher
    //─────────────────────────────────────────────────────────────────────────────

    //all keyboard, text-input, mouse-button and mouse-wheel events funnel through
    //this single watcher callback. SDL fires it synchronously during SDL_PumpEvents
    //on the main thread, in the exact order the OS posted events — that shared
    //ordering is what lets the dispatcher later reconstruct per-event modifier state
    //and preserve the true temporal relationship between keyboard and mouse input.
    internal static int OnSdlEvent(nint userdata, nint sdlEvent)
    {
        var eventType = (uint)Marshal.ReadInt32(sdlEvent);

        switch (eventType)
        {
            case Sdl.KEYDOWN:
            case Sdl.KEYUP:
                HandleKeyEvent(sdlEvent, eventType == Sdl.KEYDOWN);

                break;

            case Sdl.TEXTINPUT:
                HandleTextInputEvent(sdlEvent);

                break;

            case Sdl.MOUSEBUTTONDOWN:
            case Sdl.MOUSEBUTTONUP:
                HandleMouseButtonEvent(sdlEvent, eventType == Sdl.MOUSEBUTTONDOWN);

                break;

            case Sdl.MOUSEWHEEL:
                HandleMouseWheelEvent(sdlEvent);

                break;

            case Sdl.KEYMAPCHANGED:
                KeyLabels.LayoutChanged();

                break;
        }

        return 1;
    }

    internal static void HandleKeyEvent(nint sdlEvent, bool isDown)
    {
        var scancode = Marshal.ReadInt32(sdlEvent, Sdl.KEYBOARDEVENT_SCANCODE_OFFSET);
        var key = TranslateScancode(scancode);

        if (key == Keys.None)
            return;

        //SDL stamps keysym.mod with the live modifier state at event time. reading
        //it per-event keeps a chorded keydown's modifier bit attached to the event
        //itself, so a macro's KEYDOWN(D) still reports Shift even when the bracketing
        //KEYDOWN(Shift) lands in a different frame.
        var sdlMods = (uint)(ushort)Marshal.ReadInt16(sdlEvent, Sdl.KEYBOARDEVENT_MOD_OFFSET);
        var mods = TranslateSdlMods(sdlMods);

        //a key that the player holds gives one press and then the OS repeats; a slot key uses its slot once a press
        var repeat = isDown && (Marshal.ReadByte(sdlEvent, Sdl.KEYBOARDEVENT_REPEAT_OFFSET) != 0);

        //the repeats and the release keep the label of the press, so a change of layout does not turn a held undo into a redo
        var label = (!isDown || repeat) && HeldKeys.TryGetValue(scancode, out var held)
            ? held.Label
            : KeyLabels.FromKeycode(Marshal.ReadInt32(sdlEvent, Sdl.KEYBOARDEVENT_SYM_OFFSET), key);

        if (isDown)
        {
            HeldKeys[scancode] = (key, label);
            PendingEvents.Add(BufferedInputEvent.ForKeyDown(key, mods, label) with { IsRepeat = repeat });
        } else
        {
            HeldKeys.Remove(scancode);
            PendingEvents.Add(BufferedInputEvent.ForKeyUp(key, mods, label));
        }
    }

    internal static void HandleTextInputEvent(nint sdlEvent)
    {
        //SDL delivers text as a UTF-8 null-terminated string inline in the event struct.
        //For ASCII input (the common case for Dark Ages) it's one byte per character,
        //but IME composition can deliver multi-character strings in a single event.
        var textPtr = sdlEvent + Sdl.TEXTINPUTEVENT_TEXT_OFFSET;
        var text = Marshal.PtrToStringUTF8(textPtr);

        if (string.IsNullOrEmpty(text))
            return;

        //one event for each Unicode scalar, so that a consumer never gets half an emoji (a surrogate pair)
        foreach (var rune in text.EnumerateRunes())
            PendingEvents.Add(BufferedInputEvent.ForTextInput(rune.ToString()));
    }

    private static void HandleMouseButtonEvent(nint sdlEvent, bool isPress)
    {
        var sdlButton = Marshal.ReadByte(sdlEvent, Sdl.MOUSEBUTTONEVENT_BUTTON_OFFSET);

        var mouseButton = sdlButton switch
        {
            Sdl.BUTTON_LEFT  => MouseButton.Left,
            Sdl.BUTTON_RIGHT => MouseButton.Right,
            _                => (MouseButton)(-1)
        };

        if ((int)mouseButton < 0)
            return;

        //capture click position at the exact moment of the event in raw window pixels,
        //then translate to virtual coordinates via ToVirtual so polled and event
        //positions always agree. using per-event coordinates means that a click which
        //lands while the cursor is in flight (turbo-click during fast movement, or a
        //drag release) reports its true position rather than the frame-end cursor
        //position.
        var rawX = Marshal.ReadInt32(sdlEvent, Sdl.MOUSEBUTTONEVENT_X_OFFSET);
        var rawY = Marshal.ReadInt32(sdlEvent, Sdl.MOUSEBUTTONEVENT_Y_OFFSET);
        var virtualX = ToVirtualX(rawX);
        var virtualY = ToVirtualY(rawY);

        //capture modifier state at the exact moment of the event. SDL maintains its
        //own running modifier state; SDL_GetModState() reads it synchronously from
        //within the watcher callback on the same thread SDL updates it on, so the
        //value reflects what was held when the OS posted this button event.
        var mods = TranslateSdlMods(Sdl.SDL_GetModState());

        PendingEvents.Add(BufferedInputEvent.ForMouseButton(mouseButton, isPress, virtualX, virtualY, mods));
    }

    //promotes each SDL_MOUSEWHEEL event to a first-class BufferedInputEvent so that
    //a macro sequence click→scroll→click→scroll preserves relative ordering against
    //the click events. SDL reports y in notches (±1 per detent; positive = scroll up).
    //horizontal wheel and the precise* float fields (SDL 2.0.18+) are intentionally
    //ignored — consumers only want integer vertical notches.
    private static void HandleMouseWheelEvent(nint sdlEvent)
    {
        var y = Marshal.ReadInt32(sdlEvent, Sdl.MOUSEWHEELEVENT_Y_OFFSET);

        if (y == 0)
            return;

        //wheel events don't carry a click position in SDL 2.0.x — use the live
        //tracked cursor position as the wheel target. this is usually accurate because
        //cursor movement between consecutive OS events within the same pump is rare.
        var mods = TranslateSdlMods(Sdl.SDL_GetModState());
        var virtualX = ToVirtualX(RawMouseX);
        var virtualY = ToVirtualY(RawMouseY);

        PendingEvents.Add(BufferedInputEvent.ForMouseWheel(y, virtualX, virtualY, mods));
    }

    private static KeyModifiers TranslateSdlMods(uint sdlMods)
    {
        var mods = KeyModifiers.None;

        if ((sdlMods & (Sdl.KMOD_LSHIFT | Sdl.KMOD_RSHIFT)) != 0)
            mods |= KeyModifiers.Shift;

        if ((sdlMods & (Sdl.KMOD_LCTRL | Sdl.KMOD_RCTRL)) != 0)
            mods |= KeyModifiers.Ctrl;

        if ((sdlMods & (Sdl.KMOD_LALT | Sdl.KMOD_RALT)) != 0)
            mods |= KeyModifiers.Alt;

        //Meta = the platform primary modifier. On macOS it is the Cmd/GUI key; everywhere else it folds
        //onto literal Ctrl, so primary-modifier actions (clipboard/undo/select-all) bind to Meta once and
        //resolve to Ctrl on Windows/Linux, Cmd on macOS. Ctrl still surfaces literally above for chords that
        //stay on physical Ctrl (word nav Ctrl+arrows, the redo secondary Ctrl+Y, macOS physical Ctrl).
        var metaMask = OperatingSystem.IsMacOS() ? Sdl.KMOD_LGUI | Sdl.KMOD_RGUI : Sdl.KMOD_LCTRL | Sdl.KMOD_RCTRL;

        if ((sdlMods & metaMask) != 0)
            mods |= KeyModifiers.Meta;

        return mods;
    }

    //maps SDL_Scancode values to MonoGame Keys. Numpad minus is normalized to the main
    //minus and numpad Enter to main Enter so hotkeys don't care which one the user hits;
    //the numpad digits stay NumPad0 to NumPad9. Scancodes are physical-key positions, so hotkey behavior is
    //stable across keyboard layouts; the label of a key comes from its keycode (KeyLabels, BRIG-83).
    /// <summary>The SDL scancode of <paramref name="key" />, the reverse of <see cref="TranslateScancode" />.</summary>
    internal static bool TryGetScancode(Keys key, out int scancode) => Scancodes.Value.TryGetValue(key, out scancode);

    /// <summary>Each key that a scancode gives.</summary>
    internal static IEnumerable<Keys> ScancodeKeys => Scancodes.Value.Keys;

    private static FrozenDictionary<Keys, int> BuildScancodes()
    {
        var map = new Dictionary<Keys, int>();

        //SDL2 scancodes stop below 512
        for (var scancode = 0; scancode < 512; scancode++)
            if (TranslateScancode(scancode) is var key and not Keys.None)
                map.TryAdd(key, scancode);

        return map.ToFrozenDictionary();
    }

    /// <summary>The key of an SDL scancode, or <see cref="Keys.None" />. Internal for the BRIG-184 test driver.</summary>
    internal static Keys TranslateScancode(int scancode) => scancode switch
    {
        4   => Keys.A,
        5   => Keys.B,
        6   => Keys.C,
        7   => Keys.D,
        8   => Keys.E,
        9   => Keys.F,
        10  => Keys.G,
        11  => Keys.H,
        12  => Keys.I,
        13  => Keys.J,
        14  => Keys.K,
        15  => Keys.L,
        16  => Keys.M,
        17  => Keys.N,
        18  => Keys.O,
        19  => Keys.P,
        20  => Keys.Q,
        21  => Keys.R,
        22  => Keys.S,
        23  => Keys.T,
        24  => Keys.U,
        25  => Keys.V,
        26  => Keys.W,
        27  => Keys.X,
        28  => Keys.Y,
        29  => Keys.Z,
        30  => Keys.D1,
        31  => Keys.D2,
        32  => Keys.D3,
        33  => Keys.D4,
        34  => Keys.D5,
        35  => Keys.D6,
        36  => Keys.D7,
        37  => Keys.D8,
        38  => Keys.D9,
        39  => Keys.D0,
        40  => Keys.Enter,
        41  => Keys.Escape,
        42  => Keys.Back,
        43  => Keys.Tab,
        44  => Keys.Space,
        45  => Keys.OemMinus,
        46  => Keys.OemPlus,
        47  => Keys.OemOpenBrackets,
        48  => Keys.OemCloseBrackets,
        49  => Keys.OemPipe,
        51  => Keys.OemSemicolon,
        52  => Keys.OemQuotes,
        53  => Keys.OemTilde,
        54  => Keys.OemComma,
        55  => Keys.OemPeriod,
        56  => Keys.OemQuestion,
        57  => Keys.CapsLock,
        58  => Keys.F1,
        59  => Keys.F2,
        60  => Keys.F3,
        61  => Keys.F4,
        62  => Keys.F5,
        63  => Keys.F6,
        64  => Keys.F7,
        65  => Keys.F8,
        66  => Keys.F9,
        67  => Keys.F10,
        68  => Keys.F11,
        69  => Keys.F12,
        70  => Keys.PrintScreen,
        71  => Keys.Scroll,
        72  => Keys.Pause,
        73  => Keys.Insert,
        74  => Keys.Home,
        75  => Keys.PageUp,
        76  => Keys.Delete,
        77  => Keys.End,
        78  => Keys.PageDown,
        79  => Keys.Right,
        80  => Keys.Left,
        81  => Keys.Down,
        82  => Keys.Up,
        83  => Keys.NumLock,
        84  => Keys.Divide,
        85  => Keys.Multiply,
        86  => Keys.OemMinus,
        87  => Keys.Add,
        88  => Keys.Enter,
        89  => Keys.NumPad1,
        90  => Keys.NumPad2,
        91  => Keys.NumPad3,
        92  => Keys.NumPad4,
        93  => Keys.NumPad5,
        94  => Keys.NumPad6,
        95  => Keys.NumPad7,
        96  => Keys.NumPad8,
        97  => Keys.NumPad9,
        98  => Keys.NumPad0,
        99  => Keys.Decimal,
        100 => Keys.OemBackslash, //the ISO key between the left Shift and Z
        224 => Keys.LeftControl,
        225 => Keys.LeftShift,
        226 => Keys.LeftAlt,
        227 => Keys.LeftWindows,
        228 => Keys.RightControl,
        229 => Keys.RightShift,
        230 => Keys.RightAlt,
        231 => Keys.RightWindows,
        _   => Keys.None
    };

}

public enum BufferedInputKind : byte
{
    KeyDown,
    KeyUp,
    TextInput,
    MouseButton,
    MouseWheel
}

/// <summary>
///     A single captured input event — keyboard (KeyDown/KeyUp/TextInput), mouse button
///     press/release, or mouse wheel notch. <see cref="Kind" /> selects which fields are
///     meaningful; unused fields carry default values. Consumers should walk
///     <see cref="InputBuffer.Events" /> in order and switch on <see cref="Kind" /> to
///     dispatch appropriately.
/// </summary>
public readonly record struct BufferedInputEvent(
    BufferedInputKind Kind,
    Keys Key,
    char Character,
    MouseButton Button,
    bool IsPress,
    int X,
    int Y,
    int WheelDelta,
    KeyModifiers Modifiers)
{
    /// <summary>True for a key down that the OS repeats while the key is held, not the first press.</summary>
    public bool IsRepeat { get; init; }

    /// <summary>The key that the layout's label of a key event names (see <see cref="KeyEvent.LabelKey" />).</summary>
    public Keys LabelKey { get; init; } = Key;

    /// <summary>
    ///     The text of a text input: one Unicode scalar, one char or both halves of a surrogate pair (an emoji).
    ///     <see cref="Character" /> is its first char. Null for the other kinds.
    /// </summary>
    public string? Text { get; init; }

    /// <summary>A key down. <paramref name="label" /> is the key that its layout label names; null is the key itself.</summary>
    public static BufferedInputEvent ForKeyDown(Keys key, KeyModifiers modifiers, Keys? label = null)
        => new(
            BufferedInputKind.KeyDown,
            key,
            '\0',
            default,
            false,
            0,
            0,
            0,
            modifiers) { LabelKey = label ?? key };

    /// <summary>A key up. <paramref name="label" /> is the key that its layout label names; null is the key itself.</summary>
    public static BufferedInputEvent ForKeyUp(Keys key, KeyModifiers modifiers, Keys? label = null)
        => new(
            BufferedInputKind.KeyUp,
            key,
            '\0',
            default,
            false,
            0,
            0,
            0,
            modifiers) { LabelKey = label ?? key };

    public static BufferedInputEvent ForTextInput(string scalar)
        => new(
            BufferedInputKind.TextInput,
            default,
            scalar[0],
            default,
            false,
            0,
            0,
            0,
            KeyModifiers.None)
        {
            Text = scalar
        };

    public static BufferedInputEvent ForMouseButton(
        MouseButton button,
        bool isPress,
        int x,
        int y,
        KeyModifiers modifiers)
        => new(
            BufferedInputKind.MouseButton,
            default,
            '\0',
            button,
            isPress,
            x,
            y,
            0,
            modifiers);

    public static BufferedInputEvent ForMouseWheel(int delta, int x, int y, KeyModifiers modifiers)
        => new(
            BufferedInputKind.MouseWheel,
            default,
            '\0',
            default,
            false,
            x,
            y,
            delta,
            modifiers);
}