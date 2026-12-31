#region
using Brigid.Controls.Components;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Definitions;

[Flags]
public enum KeyModifiers
{
    None  = 0,
    Shift = 1,
    Ctrl  = 2,
    Alt   = 4,

    //platform primary modifier: literal Ctrl on Windows/Linux, Cmd (SDL GUI) on macOS. Set alongside
    //Ctrl on Windows/Linux, so a Meta-chord and a Ctrl-chord can collide there (keybind conflict
    //detection flags this per context).
    Meta  = 8
}

public enum MouseButton
{
    Left,
    Right
}

public abstract class InputEvent
{
    public bool Handled { get; set; }
    public UIElement? Target { get; internal set; }

    /// <summary>
    ///     Resets dispatch state for pooled reuse. Subclasses should reset their own fields
    ///     and call base.Reset().
    /// </summary>
    public virtual void Reset()
    {
        Handled = false;
        Target = null;
    }
}

//── mouse events ──

public abstract class MouseEvent : InputEvent
{
    public int ScreenX { get; set; }
    public int ScreenY { get; set; }
    public MouseButton Button { get; set; }
    public KeyModifiers Modifiers { get; set; }

    public bool Shift => (Modifiers & KeyModifiers.Shift) != 0;
    public bool Ctrl => (Modifiers & KeyModifiers.Ctrl) != 0;
    public bool Alt => (Modifiers & KeyModifiers.Alt) != 0;
    public bool Meta => (Modifiers & KeyModifiers.Meta) != 0;
}

public sealed class MouseDownEvent : MouseEvent;

public sealed class MouseUpEvent : MouseEvent;

public sealed class ClickEvent : MouseEvent
{
    /// <summary>
    ///     True when the element, or a parent of it, bound again between the press and the release, or when the release is on
    ///     another row of a list: the entry is not the one that the player pressed. A control whose click has no undo does
    ///     nothing.
    /// </summary>
    public bool IsRebound { get; set; }

    public override void Reset()
    {
        base.Reset();
        IsRebound = false;
    }
}

public sealed class DoubleClickEvent : MouseEvent;

public sealed class MouseMoveEvent : MouseEvent
{
    public int DeltaX { get; set; }
    public int DeltaY { get; set; }
}

public sealed class MouseScrollEvent : MouseEvent
{
    public int Delta { get; set; }
}

//── key events ──

public abstract class KeyEvent : InputEvent
{
    private Keys? LabelOrUnset;

    /// <summary>The key at this place on the keyboard (the SDL scancode), the same on every layout.</summary>
    public Keys Key { get; set; }

    /// <summary>
    ///     The key that the layout's label names (the SDL keycode, through
    ///     <see cref="Systems.Keybinds.KeyLabels.FromKeycode" />): Z for the key marked Z on QWERTZ, which is at the place
    ///     of Y (BRIG-83); <see cref="Keys.None" /> for a key that has no label. <see cref="Key" /> while no label is set,
    ///     as on QWERTY.
    /// </summary>
    public Keys LabelKey
    {
        get => LabelOrUnset ?? Key;
        set => LabelOrUnset = value;
    }

    public KeyModifiers Modifiers { get; set; }

    /// <summary>True for a key down that the OS repeats while the key is held, not the first press.</summary>
    public bool IsRepeat { get; set; }

    public override void Reset()
    {
        base.Reset();
        IsRepeat = false;
        LabelOrUnset = null;
    }

    public bool Shift => (Modifiers & KeyModifiers.Shift) != 0;
    public bool Ctrl => (Modifiers & KeyModifiers.Ctrl) != 0;
    public bool Alt => (Modifiers & KeyModifiers.Alt) != 0;
    public bool Meta => (Modifiers & KeyModifiers.Meta) != 0;
}

public sealed class KeyDownEvent : KeyEvent
{
    /// <summary>
    ///     True when the key is a command of the text box that took it, so the text input of the same key does not type: a
    ///     player can bind a letter to a text command.
    /// </summary>
    public bool IsTextCommand { get; set; }

    /// <summary>
    ///     True for a repeat of a key whose press did not go to the panel that has the keys now: the panel opened while the
    ///     key was down. <see cref="InputDispatcher" /> drops such a repeat for a modal; another panel that must not act on it drops it itself.
    /// </summary>
    public bool IsHeldFromElsewhere { get; set; }

    public override void Reset()
    {
        base.Reset();
        IsTextCommand = false;
        IsHeldFromElsewhere = false;
    }
}

public sealed class KeyUpEvent : KeyEvent;

public sealed class TextInputEvent : InputEvent
{
    /// <summary>The first char of <see cref="Text" />.</summary>
    public char Character { get; set; }

    /// <summary>
    ///     One Unicode scalar: one char, or both halves of a surrogate pair (an emoji), so that a consumer never gets half
    ///     an emoji. Empty when only <see cref="Character" /> is set.
    /// </summary>
    public string Text { get; set; } = string.Empty;
}

//── drag events ──

public abstract class DragEvent : InputEvent
{
    public int ScreenX { get; set; }
    public int ScreenY { get; set; }
    public MouseButton Button { get; set; }
}

public sealed class DragStartEvent : DragEvent
{
    public UIElement? Source { get; set; }
    public object? Payload { get; set; }

    public override void Reset()
    {
        base.Reset();
        Source = null;
        Payload = null;
    }
}

public sealed class DragMoveEvent : DragEvent
{
    public object? Payload { get; set; }

    public override void Reset()
    {
        base.Reset();
        Payload = null;
    }
}

public sealed class DragDropEvent : DragEvent
{
    public object? Payload { get; set; }
    public UIElement? DropTarget { get; set; }

    public override void Reset()
    {
        base.Reset();
        Payload = null;
        DropTarget = null;
    }
}

/// <summary>
///     The end of a drag, sent to its source after the drop or the cancel. <see cref="Dropped" /> is true when an element
///     handled the drop; <see cref="Cancelled" /> is true when the drag ended with no drop (a blocked release, or
///     <see cref="InputDispatcher.CancelDrag" />).
/// </summary>
public sealed class DragEndEvent : DragEvent
{
    public object? Payload { get; set; }
    public UIElement? DropTarget { get; set; }
    public bool Dropped { get; set; }
    public bool Cancelled { get; set; }

    public override void Reset()
    {
        base.Reset();
        Payload = null;
        DropTarget = null;
        Dropped = false;
        Cancelled = false;
    }
}
