#region
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#endregion

namespace Brigid;

/// <summary>
///     Centralized SDL2 P/Invoke declarations used by the client.
/// </summary>
internal static partial class Sdl
{
    //SDL event types we subscribe to via SDL_AddEventWatch
    public const uint KEYDOWN = 0x300;
    public const uint KEYUP = 0x301;
    public const uint TEXTINPUT = 0x303;
    public const uint KEYMAPCHANGED = 0x304;
    public const uint MOUSEBUTTONDOWN = 0x401;
    public const uint MOUSEBUTTONUP = 0x402;
    public const uint MOUSEWHEEL = 0x403;

    /// <summary>
    ///     The bit of the keycode of a key with no character of its own (an arrow, a keypad key), which is
    ///     its scancode with this bit.
    /// </summary>
    public const int SDLK_SCANCODE_MASK = 1 << 30;

    //the keypad keys that InputBuffer maps: divide (scancode 84) to the decimal point (scancode 99)
    public const int SDLK_KEYPAD_FIRST = SDLK_SCANCODE_MASK | 84;
    public const int SDLK_KEYPAD_LAST = SDLK_SCANCODE_MASK | 99;

    public const byte BUTTON_LEFT = 1;
    public const byte BUTTON_RIGHT = 3;

    //SDL_MouseButtonEvent field offsets:
    //  type(4) + timestamp(4) + windowID(4) + which(4) = 16 → button(1)
    //  + state(1) + clicks(1) + padding(1) = 20 → x(4)
    //  + x(4) = 24 → y(4)
    public const int MOUSEBUTTONEVENT_BUTTON_OFFSET = 16;
    public const int MOUSEBUTTONEVENT_X_OFFSET = 20;
    public const int MOUSEBUTTONEVENT_Y_OFFSET = 24;

    //SDL_MouseWheelEvent field offsets:
    //  type(4) + timestamp(4) + windowID(4) + which(4) = 16 → x(4) at 16, y(4) at 20
    //SDL reports y as notches (typically ±1 per detent; positive = scroll up).
    public const int MOUSEWHEELEVENT_Y_OFFSET = 20;

    //SDL_KeyboardEvent field offsets:
    //  type(4) + timestamp(4) + windowID(4) = 12 → state(1) + repeat(1) + pad(2) = 16
    //  → SDL_Keysym { scancode(4) at 16, sym(4) at 20, mod(2) at 24, unused(4) }
    public const int KEYBOARDEVENT_REPEAT_OFFSET = 13;
    public const int KEYBOARDEVENT_SCANCODE_OFFSET = 16;
    public const int KEYBOARDEVENT_SYM_OFFSET = 20;
    public const int KEYBOARDEVENT_MOD_OFFSET = 24;

    //SDL_TextInputEvent field offsets:
    //  type(4) + timestamp(4) + windowID(4) = 12 → text[32] UTF-8 null-terminated
    public const int TEXTINPUTEVENT_TEXT_OFFSET = 12;

    //SDL_Keymod bitmask values returned by SDL_GetModState()
    public const uint KMOD_LSHIFT = 0x0001;
    public const uint KMOD_RSHIFT = 0x0002;
    public const uint KMOD_LCTRL = 0x0040;
    public const uint KMOD_RCTRL = 0x0080;
    public const uint KMOD_LALT = 0x0100;
    public const uint KMOD_RALT = 0x0200;
    public const uint KMOD_LGUI = 0x0400;
    public const uint KMOD_RGUI = 0x0800;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int EventWatchCallback(nint userdata, nint sdlEvent);

    [LibraryImport("SDL2")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void SDL_AddEventWatch(nint filter, nint userdata);

    [LibraryImport("SDL2")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void SDL_DelEventWatch(nint filter, nint userdata);

    [LibraryImport("SDL2")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial uint SDL_GetModState();

    //the keycode of a scancode on the keyboard layout that is active now (BRIG-83)
    [LibraryImport("SDL2")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int SDL_GetKeyFromScancode(int scancode);

    //forces SDL to drain the OS event queue and update its internal input state.
    //safe to call multiple times per frame — each OS event is only processed once.
    //InputBuffer.Update() calls this so that any events which arrived after
    //MonoGame's start-of-tick pump (e.g. a macro's trailing mouse move posted
    //mid-frame) fire our watcher and update the cursor position SDL_GetMouseState
    //returns.
    [LibraryImport("SDL2")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void SDL_PumpEvents();

    //reads SDL's internal cursor state. x/y are window-relative to the focused
    //window (our game, when it has focus). the return value is a button bitmask
    //testable via SDL_BUTTON(n) — InputBuffer discards it because it tracks button
    //state per-event via the SDL watcher instead.
    [LibraryImport("SDL2")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial uint SDL_GetMouseState(out int x, out int y);

    //the window that has the mouse, or 0 when the pointer is outside every window of the game
    [LibraryImport("SDL2")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial nint SDL_GetMouseFocus();

    [LibraryImport("SDL2")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int SDL_GetWindowDisplayIndex(nint window);

    [LibraryImport("SDL2")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int SDL_GetDisplayBounds(int displayIndex, out SdlRect rect);

    [LibraryImport("SDL2")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial uint SDL_GetWindowFlags(nint window);

    [LibraryImport("SDL2")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void SDL_RestoreWindow(nint window);

    [LibraryImport("SDL2")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void SDL_RaiseWindow(nint window);

    //SDL_WindowFlags bits reported by SDL_GetWindowFlags (consumed by ChaosGame for maximize detection)
    public const uint SDL_WINDOW_MAXIMIZED = 0x00000080;

    //SDL_Init subsystem flag for audio (consumed by SoundSystem during mixer bring-up)
    public const uint SDL_INIT_AUDIO = 0x00000010;

    //SDL_Init subsystem flags for input devices we don't use. MonoGame's SdlGamePlatform inits
    //all of these on startup, which causes SDL_PumpEvents to poll every connected joystick,
    //gamepad, and HID device every frame — a wedged HID can hang the pump inside an
    //NtDeviceIoControlFile syscall. ChaosGame.ctor calls SDL_QuitSubSystem on these flags
    //immediately after base() returns to disable that polling entirely (DA is keyboard+mouse only).
    public const uint SDL_INIT_JOYSTICK = 0x00000200;
    public const uint SDL_INIT_HAPTIC = 0x00001000;
    public const uint SDL_INIT_GAMECONTROLLER = 0x00002000;
    public const uint SDL_INIT_SENSOR = 0x00008000;

    //when "1", SDL delivers the mouse click that focused the window as a normal MOUSEBUTTONDOWN
    //instead of swallowing it for OS-level window activation. must be set before SDL creates the window.
    public const string SDL_HINT_MOUSE_FOCUS_CLICKTHROUGH = "SDL_MOUSE_FOCUS_CLICKTHROUGH";

    //Windows-only: sets the process DPI awareness ("unaware"/"system"/"permonitor"/"permonitorv2"). With
    //"permonitorv2" the GL framebuffer matches physical pixels and DWM stops bilinear-resampling the backbuffer
    //at non-100% display scaling — which is what causes thin (1px) glyph strokes to wash out and read as missing.
    //Must be set before SDL_Init (i.e. before GraphicsDeviceManager construction). Silently ignored on Mac/Linux.
    public const string SDL_HINT_WINDOWS_DPI_AWARENESS = "SDL_WINDOWS_DPI_AWARENESS";

    [LibraryImport("SDL2", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int SDL_SetHint(string name, string value);

    [LibraryImport("SDL2")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int SDL_InitSubSystem(uint flags);

    [LibraryImport("SDL2")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void SDL_QuitSubSystem(uint flags);

    //SDL_GetError returns a UTF-8 C string owned by SDL; copy with Marshal.PtrToStringUTF8 on demand
    [LibraryImport("SDL2")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial nint SDL_GetError();

    //SDL_RWFromConstMem wraps a read-only byte buffer as an SDL_RWops stream for Mix_LoadWAV_RW. The buffer must
    //stay pinned for the lifetime of the RWops handle. We pass it straight into Mix_LoadWAV_RW with freesrc=1 so
    //SDL closes the RWops after loading — the caller's buffer can then be freed (SDL has copied the PCM data out).
    [LibraryImport("SDL2")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial nint SDL_RWFromConstMem(nint mem, int size);

    //window-icon path: wrap a raw pixel buffer as an SDL_Surface and hand it to SDL_SetWindowIcon. We set the icon
    //ourselves (from a SkiaSharp-decoded PNG) because MonoGame's built-in Icon.bmp loader can't parse our BMP and
    //falls back to its default. SDL_SetWindowIcon copies the surface, so we free it (and unpin the pixels) right after.
    [LibraryImport("SDL2")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial nint SDL_CreateRGBSurfaceFrom(
        nint pixels,
        int width,
        int height,
        int depth,
        int pitch,
        uint rMask,
        uint gMask,
        uint bMask,
        uint aMask);

    [LibraryImport("SDL2")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void SDL_SetWindowIcon(nint window, nint icon);

    [LibraryImport("SDL2")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void SDL_FreeSurface(nint surface);

    //SDL_GetClipboardText returns a UTF-8 copy that SDL allocates. Release it with SDL_free. The copy is empty when the
    //clipboard has no text or the read fails, and SDL_GetError then gives the reason. It is NULL only when the
    //allocation fails. Both clipboard calls need the video subsystem, so call them on the game thread.
    [LibraryImport("SDL2")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial nint SDL_GetClipboardText();

    [LibraryImport("SDL2", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int SDL_SetClipboardText(string text);

    [LibraryImport("SDL2")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void SDL_free(nint memory);

    [LibraryImport("SDL2")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void SDL_ClearError();

    /// <summary>Copies the current SDL error string for diagnostics — returns empty if SDL has no pending error.</summary>
    public static string GetError()
    {
        var ptr = SDL_GetError();

        return ptr == nint.Zero ? string.Empty : (Marshal.PtrToStringUTF8(ptr) ?? string.Empty);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SdlRect
    {
        public int X;
        public int Y;
        public int W;
        public int H;
    }
}
