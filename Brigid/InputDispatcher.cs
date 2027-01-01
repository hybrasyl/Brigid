#region
using Brigid.Controls.Components;
using Brigid.Extensions;
using Brigid.Systems.Keybinds;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid;

public sealed class InputDispatcher : IDisposable
{
    private const float DOUBLE_CLICK_MS = 500f;
    private const int DRAG_THRESHOLD_SQ = 16; //4px squared

    //control stack — ordered list of panels that participate in keyboard dispatch.
    //last element is the "top" (active keyboard target).
    private readonly List<UIPanel> ControlStack = [];

    //the selectable text that the last left press went to: it takes the copy and select all keys also where no panel takes
    //the keys
    private UILabel? PressedText;

    //the control stack at that press: a panel that came on the stack after it takes the copy and select all keys
    private UIPanel[] PressedTextStack = [];

    //focus active before each panel pushed onto the stack. lets RemoveControl restore
    //the original textbox (etc.) when the panel pops, instead of falling through to
    //the new top panel — which would route keys to a panel that doesn't accept text.
    private readonly Dictionary<UIPanel, UIElement?> StashedFocus = [];

    //the stack entries that were pushed over a focused text box and left it its focus; their removal changes no focus
    private readonly HashSet<UIPanel> TextFocusKeepers = [];

    //explicit focus — the single element (typically a uitextbox) that receives
    //keyboard events before the control stack. set via textboxfocusgained.
    private UIElement? ExplicitFocusElement;


    //hover state
    private UIElement? HoveredElement;

    //mouse capture state
    private UIElement? CapturedElement;
    //the bind version of the captured element at the press: a release on an element that binds again during the press is
    //on another entry
    private (UIElement? Entry, int Version) CapturedBinding;
    private Point MouseDownPosition;
    private MouseButton MouseDownButton;

    //click synthesis
    private UIElement? LastClickTarget;
    private MouseButton LastClickButton;
    private float LastClickTime;
    private (UIElement? Entry, int Version) LastClickBinding;

    //drag state: the source gets the end of the drag; the element under the drag gets a leave when the pointer leaves it
    private bool DragActive;
    private object? DragPayload;
    private UIElement? DragSource;
    private UIElement? DragOverElement;

    //previous mouse position for delta
    private int PreviousMouseX;
    private int PreviousMouseY;

    //pooled event instances — reused each frame to avoid per-frame allocations.
    //safe because dispatch is synchronous (event is fully consumed before the next dispatch).
    private readonly MouseDownEvent MouseDown = new();
    private readonly MouseUpEvent MouseUp = new();
    private readonly ClickEvent Click = new();
    private readonly DoubleClickEvent DoubleClick = new();
    private readonly MouseMoveEvent MouseMove = new();
    private readonly MouseScrollEvent MouseScroll = new();
    private readonly KeyDownEvent KeyDown = new();
    private readonly KeyUpEvent KeyUp = new();
    private readonly TextInputEvent TextInput = new();
    private readonly DragStartEvent DragStart = new();
    private readonly DragMoveEvent DragMove = new();
    private readonly DragDropEvent DragDrop = new();
    private readonly DragEndEvent DragEnd = new();

    //per-frame scratch set used to filter out OS key-repeat KeyDowns. cleared at
    //the top of ProcessInput so the same allocation is reused every frame.
    private readonly HashSet<Keys> DispatchedKeys = [];

    //the top of the control stack at the press of each key that is down
    private readonly Dictionary<Keys, UIPanel?> PressedOn = [];

    /// <summary>
    ///     Raised at each press of a mouse button, before the press goes to an element, also when a popup or a modal takes it.
    /// </summary>
    internal event Action? MousePressed;

    //the key whose text input is dropped while it is held, and whether its next text input is. The text of a key can come in
    //the frame after its press, so both stay until the key is released or another key goes down
    private Keys SilentKey;
    private bool SuppressNextTextInput;

    /// <summary>
    ///     Singleton accessor for use by UI controls that need to push/remove themselves
    ///     from the control stack (e.g. PrefabPanel.Show/Hide).
    /// </summary>
    public static InputDispatcher? Instance { get; private set; }

    public InputDispatcher()
        : this(true) { }

    /// <summary>
    ///     With <paramref name="registerAsInstance" /> false, the dispatcher does not replace <see cref="Instance" />, so a
    ///     test can make one without changing the dispatcher that other tests see.
    /// </summary>
    internal InputDispatcher(bool registerAsInstance)
    {
        if (registerAsInstance)
            Instance = this;

        UITextBox.TextBoxFocusGained += OnTextBoxFocusGained;
        UITextBox.TextBoxFocusLost += OnTextBoxFocusLost;
    }

    /// <summary>
    ///     Removes the subscriptions to the static <see cref="UITextBox" /> focus events, and clears
    ///     <see cref="Instance" /> when it is this dispatcher.
    /// </summary>
    public void Dispose()
    {
        UITextBox.TextBoxFocusGained -= OnTextBoxFocusGained;
        UITextBox.TextBoxFocusLost -= OnTextBoxFocusLost;

        if (Instance == this)
            Instance = null;
    }

    /// <summary>
    ///     Routes keyboard events to the newly focused textbox by setting it as the explicit focus target.
    /// </summary>
    private void OnTextBoxFocusGained(UITextBox textBox) => SetExplicitFocus(textBox);

    /// <summary>
    ///     Releases the explicit focus when the textbox that holds it loses focus. A hidden panel unfocuses its textboxes,
    ///     and an explicit focus left on one of them blocked every click outside that panel.
    /// </summary>
    private void OnTextBoxFocusLost(UITextBox textBox)
    {
        if (ExplicitFocusElement == textBox)
            ClearExplicitFocus();
    }

    //── explicit focus ──

    /// <summary>
    ///     Current explicit focus target (typically a UITextBox). When set, keyboard events
    ///     are delivered to this element first (Phase 1) before the control stack (Phase 2).
    /// </summary>
    public UIElement? ExplicitFocus => ExplicitFocusElement;

    /// <summary>
    ///     The chat input textbox. When set, focus on this element survives popup push/pop so
    ///     typing is never interrupted by transient popups. Set once by ChatInputControl.
    /// </summary>
    public UITextBox? ChatInputTextBox { get; set; }

    /// <summary>
    ///     True when a drag operation is in progress.
    /// </summary>
    public bool IsDragging => DragActive;

    /// <summary>
    ///     The active drag payload, or null.
    /// </summary>
    public object? ActiveDragPayload => DragPayload;

    /// <summary>
    ///     Ends the drag in progress with no drop: the source gets <see cref="UIElement.OnDragCancel" />. The capture ends
    ///     too, so the drag does not start again before the release, and the release makes no click.
    /// </summary>
    public void CancelDrag()
    {
        if (!DragActive)
            return;

        CapturedElement?.OnDragCancel();
        CapturedElement = null;
        EndDrag(false, true, null);
    }

    /// <summary>
    ///     Ends the press or the drag of an element that does not show any more, with no drop and no click. The HUD calls it
    ///     when it hides: the release would hit the world behind the HUD, and drop the item on the ground. A press that did
    ///     not move yet ends too, because it could start a drag.
    /// </summary>
    public void ReleaseHiddenCapture()
    {
        if ((CapturedElement is { } captured) && !IsEffectivelyVisible(captured))
            ReleaseCapture();
    }

    /// <summary>
    ///     Ends the press or the drag of any element, with no drop and no click. The HUD calls it when its layout changes: an
    ///     element that both layouts show moves to another place, and the place under the pointer can be the world now.
    /// </summary>
    public void ReleaseCapture()
    {
        if (CapturedElement is not { } captured)
            return;

        MouseUp.Reset();
        MouseUp.ScreenX = PreviousMouseX;
        MouseUp.ScreenY = PreviousMouseY;
        MouseUp.Button = MouseDownButton;
        DispatchBubble(captured, MouseUp);

        CancelDrag();
        CapturedElement = null;
    }

    //ends the drag: the element under it gets its leave, then the source gets the end. The state clears first, so a handler
    //that asks about the drag sees none
    private void EndDrag(bool dropped, bool cancelled, UIElement? dropTarget)
    {
        var source = DragSource;
        var payload = DragPayload;

        DragActive = false;
        DragPayload = null;
        DragSource = null;
        MoveDragOver(null);

        if (source is null)
            return;

        DragEnd.Reset();
        DragEnd.Payload = payload;
        DragEnd.DropTarget = dropTarget;
        DragEnd.Dropped = dropped;
        DragEnd.Cancelled = cancelled;
        DragEnd.Target = source;
        source.OnDragEnd(DragEnd);
    }

    //the element under the drag changed: the old element and each of its parents that does not hold the new element get a
    //leave, so a slot that shows a drop border clears it also when a child of the slot was under the pointer
    private void MoveDragOver(UIElement? element)
    {
        if (element == DragOverElement)
            return;

        for (var current = DragOverElement; current is not null; current = current.Parent)
        {
            if (current.Holds(element))
                break;

            current.OnDragLeave();
        }

        DragOverElement = element;
    }

    /// <summary>
    ///     Sets explicit focus to the specified element. Pass null to clear.
    /// </summary>
    public void SetExplicitFocus(UIElement? element) => ExplicitFocusElement = element;

    /// <summary>
    ///     Clears explicit focus.
    /// </summary>
    public void ClearExplicitFocus() => SetExplicitFocus(null);

    /// <summary>
    ///     Forgets <paramref name="textBox" /> as the chat input when it is still the registered one. The world screen's
    ///     chat box goes away with that screen, and the lobby that follows has no chat box, so the no-hand-over rule of
    ///     <see cref="RemoveControl" /> holds there again.
    /// </summary>
    public void ReleaseChatInput(UITextBox textBox)
    {
        if (ChatInputTextBox == textBox)
            ChatInputTextBox = null;
    }

    //── control stack ──

    /// <summary>
    ///     Pushes a panel onto the control stack. Idempotent — if already present, removes
    ///     and re-adds to the top. The topmost panel receives keyboard events via Phase 2
    ///     when explicit focus doesn't handle them.
    ///     <para>
    ///         With <paramref name="keepTextFocus" />, a focused text box keeps its focus, so the player can still type in it,
    ///         and the removal of the panel changes no focus. Use it for a small entry that only needs the keys the text box
    ///         lets through, such as Escape (an open <c>DropDown</c> list). With any other focus, the push is as
    ///         usual.
    ///     </para>
    /// </summary>
    public void PushControl(UIPanel panel, bool keepTextFocus = false)
    {
        var alreadyOnStack = ControlStack.Contains(panel);
        ControlStack.Remove(panel);
        ControlStack.Add(panel);

        if (keepTextFocus && !alreadyOnStack && ExplicitFocusElement is UITextBox)
        {
            TextFocusKeepers.Add(panel);

            return;
        }

        UIElement? stashed = null;

        //focus follows the stack top. clear any stale focus sitting in a panel below
        //the new top so keys don't leak to it (e.g. escape hitting a login textbox
        //behind an error popup). panels that want a specific child focused on open
        //can assign IsFocused themselves during their Show() override.
        //exception: the chat input textbox is sticky — popups must not interrupt typing.
        if (ExplicitFocusElement is not null
            && (ExplicitFocusElement != ChatInputTextBox)
            && !panel.Holds(ExplicitFocusElement))
        {
            stashed = ExplicitFocusElement;
            ClearExplicitFocus();
        }

        //only stash on first push. a re-push (panel already on stack, e.g. moved to top)
        //must keep the original stash so the focus that was active before its first push
        //is still recoverable when it pops.
        if (!alreadyOnStack)
            StashedFocus[panel] = stashed;
    }

    /// <summary>
    ///     Removes a panel from the control stack. If the removed panel contains the explicitly focused element, clears
    ///     explicit focus. A panel that is not on the stack changes nothing: a Hide on a hidden panel calls this. A lower
    ///     panel changes no focus in the panels above it, and gives its stashed focus to the panel directly above it. A
    ///     shown text box outside the panel that has the focus keeps it.
    /// </summary>
    public void RemoveControl(UIPanel panel)
    {
        var index = ControlStack.IndexOf(panel);

        if (index < 0)
            return;

        var wasTop = index == (ControlStack.Count - 1);
        ControlStack.RemoveAt(index);

        //a key that went down in the panel is a held one when the panel opens again
        foreach (var (key, pressedOn) in PressedOn)
            if (pressedOn == panel)
                PressedOn.Remove(key);

        if (TextFocusKeepers.Remove(panel))
            return;

        StashedFocus.Remove(panel, out var stashed);
        var focusWasInside = ExplicitFocusElement is not null && IsDescendantOf(panel, ExplicitFocusElement);

        if (focusWasInside)
            ClearExplicitFocus();

        if (!wasTop)
        {
            PassStashUp(panel, stashed, index);

            if (!focusWasInside)
                return;

            //the stash now belongs to the panel above, so the focus goes to the top
            stashed = null;
        }

        //a text box outside this panel that the player focused while this panel was on top keeps the keys: neither the
        //stash nor the new top takes them from it
        if (ExplicitFocusElement is UITextBox { IsFocused: true } live && IsEffectivelyVisible(live))
            return;

        //prefer the focus that was active before this panel pushed (typically a textbox
        //in the panel below). without this, a popup over a login textbox would leave
        //the new top *panel* as the focus target — phase 1 dispatches to the panel
        //instead of the textbox, so typing silently does nothing until the user clicks
        //the textbox to refocus it.
        if (stashed is not null && IsEffectivelyVisible(stashed))
        {
            //if a textbox inside the popup stole IsFocused while the popup was up,
            //the stashed textbox now has IsFocused=false — re-assert it so OnTextInput
            //(which gates on IsFocused) actually runs.
            if (stashed is UITextBox tb && !tb.IsFocused)
                tb.IsFocused = true;
            else
                SetExplicitFocus(stashed);

            return;
        }

        //focus follows the stack top: after removal, the new top becomes the focus
        //target so keys route into it via Phase 1/1.5 before Phase 2 stack dispatch.
        //when the stack is now empty, leave focus clear (root-level hotkeys take over).
        //exception: don't override the chat input textbox — it owns its focus track. the lobby has no chat box and gets
        //no hand-over: a panel that holds the explicit focus blocks each click outside it (IsMouseBlocked)
        if (TopControl is { } newTop
            && IsEffectivelyVisible(newTop)
            && ChatInputTextBox is not null
            && (ExplicitFocusElement != ChatInputTextBox))
            SetExplicitFocus(newTop);
    }

    /// <summary>
    ///     The topmost panel on the control stack, or null if the stack is empty.
    /// </summary>
    public UIPanel? TopControl => ControlStack.Count > 0 ? ControlStack[^1] : null;

    /// <summary>The panels on the control stack, the topmost last.</summary>
    internal IReadOnlyList<UIPanel> Stack => ControlStack;

    /// <summary>
    ///     Number of panels on the control stack.
    /// </summary>
    public int ControlStackCount => ControlStack.Count;

    /// <summary>
    ///     The modal panel that has the input. It is the topmost visible panel on the control stack that sets
    ///     <see cref="UIPanel.IsModal" />, or null. The control stack decides, not the tree. Thus a modal that is the child of
    ///     another panel counts, for example the Story view in the main menu.
    /// </summary>
    public UIPanel? TopModal => TopModalIndex() is var index and >= 0 ? ControlStack[index] : null;

    private int TopModalIndex()
    {
        for (var i = ControlStack.Count - 1; i >= 0; i--)
            if (ControlStack[i].IsModal && IsEffectivelyVisible(ControlStack[i]))
                return i;

        return -1;
    }

    /// <summary>
    ///     When true, a mouse event outside the <see cref="TopModal" /> is consumed. A visible stack panel above the modal
    ///     also takes the mouse, because the modal opened it (for example a list or a sub-popup). The lobby screen sets this
    ///     flag. <see cref="Clear" /> resets it, so a world popup does not block the mouse.
    /// </summary>
    public bool EnforceModals { get; set; }

    /// <summary>
    ///     Resets all dispatcher state. Called by ScreenManager.Switch to prevent stale
    ///     elements from persisting across screen transitions.
    /// </summary>
    public void Clear()
    {
        EnforceModals = false;
        PressedText = null;
        PressedTextStack = [];
        ControlStack.Clear();
        PressedOn.Clear();
        StashedFocus.Clear();
        TextFocusKeepers.Clear();
        ClearExplicitFocus();
        if (DragActive)
        {
            CapturedElement?.OnDragCancel();
            EndDrag(false, true, null);
        }

        CapturedElement = null;

        //the hovered element gets its leave, so a tooltip that it showed does not outlive the screen
        SetHover(null);
    }

    //── main per-frame entry point ──

    /// <summary>
    ///     Main per-frame entry point. Reads buffered input, produces events, dispatches them.
    /// </summary>
    public void ProcessInput(UIPanel root, GameTime gameTime)
    {
        var totalMs = (float)gameTime.TotalGameTime.TotalMilliseconds;
        var mouseX = InputBuffer.MouseX;
        var mouseY = InputBuffer.MouseY;
        var modifiers = InputBuffer.CurrentModifiers;

        //live UI nudge tool (F11 debug layer) — grabs/moves/resizes the element under the cursor against the art
        Controls.Generic.DebugOverlay.UpdateNudge(root, mouseX, mouseY);

        ReleaseHiddenExplicitFocus();
        TrackPointer(root, mouseX, mouseY, modifiers);

        //── unified event stream (keyboard + mouse button + wheel in true OS order) ──
        //every event the SDL watcher captured this frame lives in a single chronologically
        //ordered list. this matters for macros that mix input kinds: a sequence of
        //key → click → scroll → key fires in exactly that order instead of being
        //reordered to one-mode-then-another-mode (which would cause the first event to
        //miss the state the earlier event was supposed to set up).
        //
        //WM_KEYDOWN always precedes its WM_CHAR, so when a KeyDown handler gains
        //textbox focus we suppress the immediately following TextInput to prevent the
        //hotkey character from leaking into the newly-focused textbox.
        DispatchEvents(root, InputBuffer.Events, totalMs);
    }

    /// <summary>
    ///     The pointer part of a frame: the mouse move and the drag move when the pointer moved, then the element under a
    ///     drag and the hover, which change also under a still pointer. Internal for the tests.
    /// </summary>
    internal void TrackPointer(UIPanel root, int mouseX, int mouseY, KeyModifiers modifiers)
    {
        var mouseBlocked = IsMouseBlocked(mouseX, mouseY);
        var moved = (mouseX != PreviousMouseX) || (mouseY != PreviousMouseY);
        var deltaX = mouseX - PreviousMouseX;
        var deltaY = mouseY - PreviousMouseY;
        PreviousMouseX = mouseX;
        PreviousMouseY = mouseY;

        //one hit-test a frame, also under a still pointer: a panel that opens, hides or moves changes the element under it.
        //A blocked cursor is over nothing
        var hitUnderCursor = mouseBlocked ? null : HitTest(root, mouseX, mouseY);

        if (!mouseBlocked)
        {
            //── mouse position changed -> mousemove ──
            if (moved)
            {
                if (CapturedElement is not null)
                {
                    //route mousemove to captured element (for scrollbar drag, text selection, etc.)
                    MouseMove.Reset();
                    MouseMove.ScreenX = mouseX;
                    MouseMove.ScreenY = mouseY;
                    MouseMove.DeltaX = deltaX;
                    MouseMove.DeltaY = deltaY;
                    MouseMove.Modifiers = modifiers;
                    MouseMove.Target = CapturedElement;
                    CapturedElement.OnMouseMove(MouseMove);

                    if (!DragActive)
                        TryStartDrag(mouseX, mouseY);

                    //dragmove fires on element under cursor (hit-tested, not captured)
                    if (DragActive)
                    {
                        DragMove.Reset();
                        DragMove.ScreenX = mouseX;
                        DragMove.ScreenY = mouseY;
                        DragMove.Button = MouseDownButton;
                        DragMove.Payload = DragPayload;
                        DispatchBubble(hitUnderCursor ?? root, DragMove);
                    }
                } else
                {
                    //no capture — dispatch mousemove to the hit-tested element (for hover effects)
                    MouseMove.Reset();
                    MouseMove.ScreenX = mouseX;
                    MouseMove.ScreenY = mouseY;
                    MouseMove.DeltaX = deltaX;
                    MouseMove.DeltaY = deltaY;
                    MouseMove.Modifiers = modifiers;
                    DispatchBubble(hitUnderCursor ?? root, MouseMove);
                }
            }
        }

        //the element under a drag gets its leave when the pointer leaves it, also when the element moves or hides
        if (DragActive)
            MoveDragOver(hitUnderCursor);

        //a blocked cursor hovers nothing, so a button behind a modal or in it does not stay lit. A drag hovers nothing: the
        //element under the pointer at its start gets its leave, and the hover comes back when the drag ends
        SetHover(DragActive ? null : hitUnderCursor);
    }

    //the hovered element changed: the old one gets its leave, then the new one its enter
    private void SetHover(UIElement? element)
    {
        if (element == HoveredElement)
            return;

        var old = HoveredElement;
        HoveredElement = element;
        old?.SetPointerOn(false);
        element?.SetPointerOn(true);
    }

    /// <summary>The element under the pointer that has the hover, or null. Internal for the tests.</summary>
    internal UIElement? Hovered => HoveredElement;

    /// <summary>
    ///     Dispatches the frame's events in their order. A left press that closes a popup outside it goes no further
    ///     (<see cref="DismissPopupsOutside" />). Internal for the tests.
    /// </summary>
    internal void DispatchEvents(UIPanel root, ReadOnlySpan<BufferedInputEvent> events, float totalMs)
    {
        DispatchedKeys.Clear();

        for (var i = 0; i < events.Length; i++)
        {
            var evt = events[i];

            switch (evt.Kind)
            {
                case BufferedInputKind.MouseButton:
                {
                    if (evt.IsPress)
                    {
                        MousePressed?.Invoke();
                        EndTypingOnPressOutside(evt.X, evt.Y);
                    }

                    if (evt.IsPress && DismissPopupsOutside(evt.X, evt.Y, evt.Button))
                        break;

                    DispatchMouseButton(root, evt.X, evt.Y, totalMs, evt.Modifiers, evt.Button, evt.IsPress);

                    break;
                }

                case BufferedInputKind.MouseWheel:
                {
                    //a wheel turn can move other content under the pointer: the next click is a first click
                    LastClickTarget = null;

                    //per-event wheel dispatch — hit-test at the captured cursor position
                    //so a scroll that lands in a different panel than the frame-end cursor
                    //is still routed correctly.
                    if (!IsMouseBlocked(evt.X, evt.Y))
                    {
                        var scrollTarget = HitTest(root, evt.X, evt.Y);

                        MouseScroll.Reset();
                        MouseScroll.ScreenX = evt.X;
                        MouseScroll.ScreenY = evt.Y;
                        MouseScroll.Delta = evt.WheelDelta;
                        MouseScroll.Modifiers = evt.Modifiers;
                        DispatchBubble(scrollTarget ?? root, MouseScroll);
                    }

                    break;
                }

                case BufferedInputKind.KeyDown:
                {
                    //OS key-repeat emits repeated WM_KEYDOWN for a single held press.
                    //DispatchedKeys is reset per-key on KeyUp so genuine re-presses
                    //inside the same frame still dispatch.
                    if (!DispatchedKeys.Add(evt.Key))
                    {
                        SuppressNextTextInput = evt.Key == SilentKey;

                        break;
                    }

                    var focusBefore = ExplicitFocusElement;

                    KeyDown.Reset();
                    KeyDown.Key = evt.Key;
                    KeyDown.LabelKey = evt.LabelKey;
                    KeyDown.Modifiers = evt.Modifiers;
                    KeyDown.IsRepeat = evt.IsRepeat;

                    if (!evt.IsRepeat)
                        PressedOn[evt.Key] = TopControl;

                    KeyDown.IsHeldFromElsewhere = !PressedOn.TryGetValue(evt.Key, out var pressedOn) || (pressedOn != TopControl);
                    DispatchKeyboardEvent(root, KeyDown);

                    //a key that gives the focus to a field does not type into it (the HUD key moves an open prompt to
                    //the field of the other HUD). The flag covers only the text input of this key: a key with no text
                    //input (Tab, Enter, Escape) must not drop the character of the next key. A key that is a text command
                    //(a player can bind a letter) does not type its letter too, and the repeats of
                    //such a key type nothing while it is held. A shortcut such as Ctrl+C has no text input, so a text that
                    //comes while it is held is not of this key (an IME)
                    SuppressNextTextInput = CanType(evt.LabelKey, evt.Modifiers)
                                            && (KeyDown.IsTextCommand
                                                || (evt.IsRepeat && (evt.Key == SilentKey))
                                                || ((ExplicitFocusElement is not null) && (ExplicitFocusElement != focusBefore)));

                    //the repeats of the key in this frame type nothing too
                    SilentKey = SuppressNextTextInput ? evt.Key : Keys.None;

                    break;
                }

                case BufferedInputKind.KeyUp:
                {
                    DispatchedKeys.Remove(evt.Key);
                    PressedOn.Remove(evt.Key);

                    //the text input of a key comes before its release, so a later one is not of this key (an IME, or a key
                    //that InputBuffer does not map)
                    if (evt.Key == SilentKey)
                    {
                        SilentKey = Keys.None;
                        SuppressNextTextInput = false;
                    }

                    KeyUp.Reset();
                    KeyUp.Key = evt.Key;
                    KeyUp.LabelKey = evt.LabelKey;
                    KeyUp.Modifiers = evt.Modifiers;
                    DispatchKeyboardEvent(root, KeyUp);

                    break;
                }

                case BufferedInputKind.TextInput:
                {
                    if (SuppressNextTextInput)
                    {
                        SuppressNextTextInput = false;

                        break;
                    }

                    TextInput.Reset();
                    TextInput.Character = evt.Character;
                    TextInput.Text = evt.Text ?? string.Empty;
                    DispatchKeyboardEvent(root, TextInput);

                    break;
                }
            }
        }
    }

    //true when a key can give a text input with these modifiers. A letter gives none with Ctrl or Cmd, but it does with
    //Ctrl+Alt, which is AltGr. Ctrl+Space gives a space, and X11 can give the character of a digit or a punctuation key
    private static bool CanType(Keys label, KeyModifiers modifiers)
        => label is not (>= Keys.A and <= Keys.Z)
           || ((modifiers & (KeyModifiers.Ctrl | KeyModifiers.Meta)) == 0)
           || modifiers.HasFlag(KeyModifiers.Alt);

    /// <summary>
    ///     A press at (<paramref name="x" />, <paramref name="y" />) outside the focused text box of a pane that ends the typing
    ///     on such a press (<see cref="InputSlotPane.EndsTypingOnPressOutside" />: the fields of the windows of the new HUD)
    ///     ends the typing first, so the press goes to what is under it; a focused text box otherwise takes no press outside
    ///     its panel (<see cref="IsMouseBlocked" />). Internal for the tests.
    /// </summary>
    internal void EndTypingOnPressOutside(int x, int y)
    {
        if (ExplicitFocusElement is UITextBox box && EndsTypingOnPressOutside(box) && !box.ContainsPoint(x, y))
            box.IsFocused = false;
    }

    //a field of a window of the new HUD: its pane ends the typing on a press outside it
    private static bool EndsTypingOnPressOutside(UIElement element)
        => element is UITextBox { Parent: InputSlotPane { EndsTypingOnPressOutside: true } };

    /// <summary>
    ///     Closes the popups that a press at (<paramref name="x" />, <paramref name="y" />) is outside: the visible stack
    ///     panels that set <see cref="UIPanel.DismissesOnPressOutside" />, from the top. A left press closes the top one that
    ///     it is outside and returns true, so the press goes no further; a right press closes each one that it is outside and
    ///     returns false, so it goes on. A press in such a popup closes none under it. A press in another panel (a window, the
    ///     exchange) still closes them, as the world screen's list did. Each press sees the popups as the presses before it
    ///     left them. Internal for the tests.
    /// </summary>
    internal bool DismissPopupsOutside(int x, int y, MouseButton button)
    {
        if (button is not (MouseButton.Left or MouseButton.Right))
            return false;

        //a close removes its panel from the stack, so the walk goes down from the top by index
        for (var i = ControlStack.Count - 1; i >= 0; i--)
        {
            if (i >= ControlStack.Count)
                continue;

            var panel = ControlStack[i];

            if (!IsEffectivelyVisible(panel))
                continue;

            if (!panel.DismissesOnPressOutside)
                continue;

            //a press in a popup closes no popup under it: the popup is in front of them
            if (panel.ContainsPoint(x, y))
                return false;

            panel.DismissForPressOutside();

            if (button == MouseButton.Left)
                return true;
        }

        return false;
    }

    /// <summary>
    ///     Dispatches one mouse button event at its own position. A blocked press does nothing. A blocked release still
    ///     ends a capture: the captured element gets its mouse-up, a drag ends with no drop (the source gets
    ///     <see cref="UIElement.OnDragCancel" />), and no click occurs. Thus a modal or a focused textbox that starts during
    ///     a press or a drag does not leave the capture or the drag stuck. Internal for the tests.
    /// </summary>
    internal void DispatchMouseButton(
        UIPanel root,
        int mouseX,
        int mouseY,
        float totalMs,
        KeyModifiers modifiers,
        MouseButton button,
        bool isPress)
    {
        //a press holds the mouse until its own button comes up: another button neither takes the capture nor ends it, nor
        //ends a drag, also where the mouse is blocked
        if ((CapturedElement is not null) && (button != MouseDownButton))
            return;

        if (!IsMouseBlocked(mouseX, mouseY))
        {
            ProcessMouseButton(root, mouseX, mouseY, totalMs, modifiers, button, isPress, !isPress);

            return;
        }

        if (isPress || CapturedElement is null)
            return;

        MouseUp.Reset();
        MouseUp.ScreenX = mouseX;
        MouseUp.ScreenY = mouseY;
        MouseUp.Button = button;
        MouseUp.Modifiers = modifiers;
        DispatchBubble(CapturedElement, MouseUp);

        if (DragActive)
        {
            CapturedElement.OnDragCancel();
            EndDrag(false, true, null);
        }

        CapturedElement = null;
    }

    /// <summary>
    ///     Starts a drag when the cursor is far enough from the mouse-down and the captured element gives a payload.
    ///     Returns true when a drag is active. Internal for the tests.
    /// </summary>
    internal bool TryStartDrag(int mouseX, int mouseY)
    {
        if (CapturedElement is null)
            return false;

        var dx = mouseX - MouseDownPosition.X;
        var dy = mouseY - MouseDownPosition.Y;

        if (((dx * dx) + (dy * dy)) < DRAG_THRESHOLD_SQ)
            return DragActive;

        DragStart.Reset();
        DragStart.ScreenX = mouseX;
        DragStart.ScreenY = mouseY;
        DragStart.Button = MouseDownButton;
        DragStart.Source = CapturedElement;
        DragStart.Target = CapturedElement;
        CapturedElement.OnDragStart(DragStart);

        if (DragStart.Payload is not null)
        {
            DragActive = true;
            DragPayload = DragStart.Payload;
            DragSource = CapturedElement;
        }

        return DragActive;
    }

    /// <summary>True while an element holds the mouse capture. Internal for the tests.</summary>
    internal bool HasCapture => CapturedElement is not null;

    private void ProcessMouseButton(
        UIPanel root,
        int mouseX,
        int mouseY,
        float totalMs,
        KeyModifiers modifiers,
        MouseButton button,
        bool wasPressed,
        bool wasReleased)
    {
        if (wasPressed)
        {
            var target = HitTest(root, mouseX, mouseY) ?? root;

            //set capture
            CapturedElement = target;
            CapturedBinding = BindingOf(target, mouseX, mouseY);

            MouseDownPosition = new Point(mouseX, mouseY);
            MouseDownButton = button;

            MouseDown.Reset();
            MouseDown.ScreenX = mouseX;
            MouseDown.ScreenY = mouseY;
            MouseDown.Button = button;
            MouseDown.Modifiers = modifiers;
            DispatchBubble(target, MouseDown);

            if (button == MouseButton.Left)
            {
                PressedText = target is UILabel { IsSelectable: true } text ? text : null;
                PressedTextStack = [.. ControlStack];
            }
        }

        if (wasReleased)
        {
            var wasDragging = DragActive;

            //drag drop
            if (DragActive && (button == MouseDownButton))
            {
                var dropTarget = HitTest(root, mouseX, mouseY);

                DragDrop.Reset();
                DragDrop.ScreenX = mouseX;
                DragDrop.ScreenY = mouseY;
                DragDrop.Button = button;
                DragDrop.Payload = DragPayload;
                DragDrop.DropTarget = dropTarget;
                DispatchBubble(dropTarget ?? root, DragDrop);

                EndDrag(DragDrop.Handled, false, dropTarget);
            }

            //mouseup routes to captured element
            var upTarget = CapturedElement ?? HitTest(root, mouseX, mouseY) ?? root;

            MouseUp.Reset();
            MouseUp.ScreenX = mouseX;
            MouseUp.ScreenY = mouseY;
            MouseUp.Button = button;
            MouseUp.Modifiers = modifiers;
            DispatchBubble(upTarget, MouseUp);

            //click synthesis — cursor must still be within captured element's bounds, no drag occurred, and the element still
            //shows: a list that Enter closed while the button was down must not pick a second time
            var clicked = CapturedElement;

            //the capture ends before the click: a click that changes the layout releases the capture, and it must not get a
            //second mouse-up
            CapturedElement = null;

            if ((clicked is not null)
                && !wasDragging
                && clicked.ContainsPoint(mouseX, mouseY)
                && IsEffectivelyVisible(clicked))
            {
                Click.Reset();
                Click.ScreenX = mouseX;
                Click.ScreenY = mouseY;
                Click.Button = button;
                Click.Modifiers = modifiers;
                Click.IsRebound = BindingOf(clicked, mouseX, mouseY) != CapturedBinding;
                DispatchBubble(clicked, Click);

                //doubleclick synthesis: two clicks of the same button on the same element, which shows the same entry.
                //A first click keeps the binding of its press, so a click whose element bound again while the button was
                //down is not the first click on the entry that it shows at the release
                if ((clicked == LastClickTarget)
                    && (button == LastClickButton)
                    && (BindingOf(clicked, mouseX, mouseY) == LastClickBinding)
                    && ((totalMs - LastClickTime) < DOUBLE_CLICK_MS))
                {
                    DoubleClick.Reset();
                    DoubleClick.ScreenX = mouseX;
                    DoubleClick.ScreenY = mouseY;
                    DoubleClick.Button = button;
                    DoubleClick.Modifiers = modifiers;
                    DispatchBubble(clicked, DoubleClick);
                    LastClickTarget = null;
                    LastClickTime = 0;
                } else
                {
                    LastClickTarget = clicked;
                    LastClickButton = button;
                    LastClickBinding = CapturedBinding;
                    LastClickTime = totalMs;
                }
            }
        }
    }

    //what a click at the point is on: the element, or the row of a list that takes the clicks of its rows, and the bind
    //versions of it and its parents, because a click can land on a label in a row, and the row binds
    private static (UIElement? Entry, int Version) BindingOf(UIElement element, int screenX, int screenY)
    {
        var entry = element.ClickedAt(screenX, screenY);
        var version = 0;

        for (UIElement? e = entry; e is not null; e = e.Parent)
            version += e.BindVersion;

        return (entry, version);
    }

    //── hit-test ──

    /// <summary>
    ///     Walks the element tree top-down, deepest-child-first, highest-ZIndex-first.
    ///     Returns the deepest visible, enabled, hit-test-visible element under the cursor, or null.
    /// </summary>
    public static UIElement? HitTest(UIPanel panel, int screenX, int screenY)
    {
        if (!panel.Visible || !panel.Enabled || !panel.IsHitTestVisible)
            return null;

        //ensure children are sorted before hit-testing — processinput runs before update,
        //so the sort from update/draw may not have run yet this frame.
        panel.EnsureChildOrder();

        //the elements that draw over the children are hit first, the last drawn first
        var first = panel.HitTestFirst;

        for (var i = first.Count - 1; i >= 0; i--)
            if (HitTestChild(first[i], screenX, screenY) is { } hit)
                return hit;

        //children are sorted by zindex ascending — iterate in reverse for highest-first
        var children = panel.Children;

        for (var i = children.Count - 1; i >= 0; i--)
            if (HitTestChild(children[i], screenX, screenY) is { } hit)
                return hit;

        //check the panel itself — pass-through panels only match children, never themselves
        if (!panel.IsPassThrough && panel.ContainsPoint(screenX, screenY))
            return panel;

        return null;
    }

    private static UIElement? HitTestChild(UIElement child, int screenX, int screenY)
    {
        if (!child.Visible || !child.Enabled || !child.IsHitTestVisible)
            return null;

        //skip panels that don't contain the cursor — children don't extend beyond parent bounds
        if (child is UIPanel childPanel)
            return childPanel.ContainsPoint(screenX, screenY) ? HitTest(childPanel, screenX, screenY) : null;

        return child.ContainsPoint(screenX, screenY) ? child : null;
    }

    //── dispatch ──

    private static void DispatchBubble(UIElement target, InputEvent e)
    {
        e.Target = target;
        var current = target;
        var isClickEvent = e is MouseDownEvent or MouseUpEvent or ClickEvent or DoubleClickEvent;

        while (current is not null)
        {
            DispatchSingle(current, e);

            if (e.Handled)
                return;

            //panels absorb click events by default so popups/dialogs don't leak clicks past their
            //visual bounds to whatever is rendered behind. drag/move/scroll still bubble normally
            //since OnRootDragDrop and similar terminal handlers depend on reaching root unhandled.
            if (isClickEvent && current is UIPanel)
            {
                e.Handled = true;

                return;
            }

            current = current.Parent;
        }
    }

    /// <summary>
    ///     Two-phase keyboard dispatch.
    ///     Phase 1: If ExplicitFocus is set and visible, deliver to it (no bubbling). Falls through to Phase 2 if unhandled.
    ///     Phase 2: Target = TopControl or root. Dispatches with normal parent bubbling.
    ///     Internal for the tests, which send a key as a frame does.
    /// </summary>
    internal void DispatchKeyboardEvent(UIPanel root, InputEvent e)
    {
        //phase 0: alt+enter while it is the window size key — always delivered to root, bypasses focus and stack. Another
        //command on a chord of alt and enter does not act while the player types. A repeat does nothing, so it does not
        //send the text of the focused form
        if (e is KeyDownEvent { Key: Keys.Enter, Alt: true } windowKey && Keybinds.IsChordOf(windowKey, CommandId.World_CycleWindowSize))
        {
            if (windowKey.IsRepeat)
            {
                e.Handled = true;

                return;
            }

            DispatchSingle(root, e);

            if (e.Handled)
                return;
        }

        //a repeat of a key that the player held before a modal opened does nothing in the modal: a held Space would answer a
        //question that just came. A text box takes it, because it has the focus only since it opened
        var isDropped = e is KeyDownEvent { IsHeldFromElsewhere: true } && TopControl is { IsModal: true };

        //phase 1: explicit focus (single target, no bubbling). the element is held in a local: a box that loses focus
        //during its own dispatch clears ExplicitFocusElement, and phase 1.5 still needs its parent
        var focused = ExplicitFocusElement;

        if (focused is not null && IsEffectivelyVisible(focused))
        {
            //a panel can have the explicit focus too: the one that comes to the top when a popup over it closes
            if (!isDropped || focused is not UIPanel)
                DispatchSingle(focused, e);

            if (e.Handled)
                return;

            //phase 1.5: if the focused element is not a panel, bubble to its immediate
            //parent panel. this lets parent controls handle keys their children don't
            //(e.g. dialogtextentrypanel closes on escape, chat panel unfocuses on escape).
            if (!isDropped && focused is not UIPanel && focused.Parent is { } parentPanel)
            {
                DispatchSingle(parentPanel, e);

                if (e.Handled)
                    return;
            }
        } else if (focused is not null)

            //explicit focus is no longer visible — clear it
            ClearExplicitFocus();

        if (isDropped)
            return;

        //phase 1.75: the copy and select all keys go to the text that the last left press went to. A window of the new HUD
        //is not on the stack, so its text gets no keys in phase 2. A focused text box owns the two keys, also with no
        //selection, so an old selection of a text is not copied over the clipboard. A panel that came on the stack after
        //the press and does not hold the text takes the keys, so the selection of a text behind a popup is not copied in
        //place of its own. With no selection, a panel that holds the text gets the keys in phase 2, because it can give them
        //to another of its texts (the body of a post, not its subject)
        if (e is KeyDownEvent key
            && ExplicitFocusElement is not UITextBox
            && PressedText is { } text
            && (TopControl is not { } top || (top.Holds(text) ? text.HasSelection : PressedTextStack.Contains(top)))
            && IsEffectivelyVisible(text)
            && text.TryHandleReadCommand(key))
            return;

        //phase 2: stack dispatch with bubbling
        var target = TopControl ?? root;
        DispatchBubble(target, e);
    }

    /// <summary>
    ///     Clears an explicit focus that is no longer visible. ContainsPoint ignores visibility, so the area of a hidden
    ///     panel would keep blocking clicks outside it. Runs at the start of each frame; the keyboard path also checks
    ///     each event, because a key can hide the focused element during the frame.
    /// </summary>
    internal void ReleaseHiddenExplicitFocus()
    {
        if (ExplicitFocusElement is not null && !IsEffectivelyVisible(ExplicitFocusElement))
            ClearExplicitFocus();
    }

    /// <summary>
    ///     Mouse blocking. With <see cref="EnforceModals" />, a mouse event outside the <see cref="TopModal" /> is consumed.
    ///     When a visible textbox has explicit focus, a mouse event outside the panel that contains it is also consumed,
    ///     unless the box is a field of a new HUD window: a press outside it ends the typing first
    ///     (<see cref="EndTypingOnPressOutside" />), so the hover, the tooltips and the wheel outside it stay.
    /// </summary>
    internal bool IsMouseBlocked(int mouseX, int mouseY)
    {
        if (IsOutsideTopModal(mouseX, mouseY))
            return true;

        if (ExplicitFocusElement is null || !IsEffectivelyVisible(ExplicitFocusElement) || EndsTypingOnPressOutside(ExplicitFocusElement))
            return false;

        var containingPanel = FindContainingStackEntry(ExplicitFocusElement) ?? ExplicitFocusElement.Parent;

        if (containingPanel is null || containingPanel.ContainsPoint(mouseX, mouseY))
            return false;

        //the chat bar is exempt from blocking: a click on it must always be deliverable
        //so it can reclaim focus after a desync (explicit focus stuck on another visible
        //element while the chat box still renders a caret) — otherwise the recovery
        //click is consumed right here and the wedge is permanent
        var chatBar = (UIElement?)ChatInputTextBox?.Parent ?? ChatInputTextBox;

        var overChatBar = chatBar is not null
                          && IsEffectivelyVisible(chatBar)
                          && chatBar.ContainsPoint(mouseX, mouseY);

        return !overChatBar;
    }

    //true when modals are enforced, there is a top modal, and the cursor is outside it and outside each visible stack
    //panel above it. A capture that started in one of them is not blocked. A drag that leaves the modal keeps its mouse
    //moves and its mouse-up
    private bool IsOutsideTopModal(int mouseX, int mouseY)
    {
        if (!EnforceModals)
            return false;

        var index = TopModalIndex();

        if (index < 0)
            return false;

        for (var i = index; i < ControlStack.Count; i++)
        {
            var panel = ControlStack[i];

            if (!IsEffectivelyVisible(panel))
                continue;

            if (panel.ContainsPoint(mouseX, mouseY))
                return false;

            if (panel.Holds(CapturedElement))
                return false;
        }

        return true;
    }

    private static bool IsEffectivelyVisible(UIElement element) => element.IsEffectivelyVisible;

    private static void DispatchSingle(UIElement element, InputEvent e)
    {
        switch (e)
        {
            case MouseDownEvent md:
                element.OnMouseDown(md);

                break;
            case MouseUpEvent mu:
                element.OnMouseUp(mu);

                break;
            case ClickEvent click:
                element.OnClick(click);

                break;
            case DoubleClickEvent dbl:
                element.OnDoubleClick(dbl);

                break;
            case MouseMoveEvent move:
                element.OnMouseMove(move);

                break;
            case MouseScrollEvent scroll:
                element.OnMouseScroll(scroll);

                break;
            case KeyDownEvent kd:
                element.OnKeyDown(kd);

                break;
            case KeyUpEvent ku:
                element.OnKeyUp(ku);

                break;
            case TextInputEvent ti:
                element.OnTextInput(ti);

                break;
            case DragStartEvent ds:
                element.OnDragStart(ds);

                break;
            case DragMoveEvent dm:
                element.OnDragMove(dm);

                break;
            case DragDropEvent dd:
                element.OnDragDrop(dd);

                break;
        }
    }

    //── helpers ──

    private static bool IsSelfOrDescendantOf(UIPanel ancestor, UIElement element)
        => (element == ancestor) || IsDescendantOf(ancestor, element);

    //a stash of the panel above that is empty or points into the removed panel was set while the removed panel was open,
    //so the focus to give back when the panel above closes is the removed panel's own stash. A panel that keeps the text
    //focus (an open drop-down list) has no stash, so the stash goes to the first panel above it that has one
    private void PassStashUp(UIPanel removed, UIElement? removedStash, int firstAboveIndex)
    {
        for (var i = firstAboveIndex; i < ControlStack.Count; i++)
        {
            var above = ControlStack[i];

            if (!StashedFocus.TryGetValue(above, out var aboveStash))
                continue;

            if (aboveStash is null || IsSelfOrDescendantOf(removed, aboveStash))
                StashedFocus[above] = removedStash;

            return;
        }
    }

    /// <summary>
    ///     True if <paramref name="descendant" /> is a child, grandchild, etc. of <paramref name="ancestor" />.
    ///     Unlike the old IsDescendantOrSelf, this does NOT return true when descendant == ancestor.
    /// </summary>
    private static bool IsDescendantOf(UIPanel ancestor, UIElement descendant)
    {
        var current = descendant.Parent;

        while (current is not null)
        {
            if (current == ancestor)
                return true;

            current = current.Parent;
        }

        return false;
    }

    /// <summary>
    ///     Walks up from the element to find the nearest ancestor that is on the control stack.
    /// </summary>
    private UIPanel? FindContainingStackEntry(UIElement element)
    {
        var current = element.Parent;

        while (current is not null)
        {
            if (ControlStack.Contains(current))
                return current;

            current = current.Parent;
        }

        return null;
    }

}