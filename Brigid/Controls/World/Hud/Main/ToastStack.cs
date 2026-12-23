#region
using Brigid.Controls.Components;
using Brigid.Systems;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>
///     The toasts of the new HUD (BRIG-162, D56), at the bottom right of the world area, above the panels. It shows the
///     <see cref="ToastQueue" />: the bottom toast at the place of <see cref="MainHudLayout.Toast" />, the others above it.
///     <list type="bullet">
///         <item>
///             The stack ends at the bottom of the world, or at the top of what covers that bottom (focused chat, the bar of a
///             hidden chat box), so a toast that rises from there, or falls to it, is clipped and covers no part of it.
///         </item>
///         <item>
///             A toast takes no keyboard focus and is not on the control stack. Only a toast takes the mouse: the rest of
///             the stack passes it to the world.
///         </item>
///         <item>
///             The time of the toast under the pointer does not run. The stack reads the pointer at each update, not the
///             hover events, because a new toast can show in a control under a still pointer, which gets no new enter.
///         </item>
///         <item>A lower toast draws over a higher one, so a toast that falls goes behind the toast under it.</item>
///         <item>
///             A toast keeps its control while it shows, so a new toast or a toast that goes does not move the other
///             toasts to other controls under a press or the pointer.
///         </item>
///     </list>
/// </summary>
internal sealed class ToastStack : UIPanel
{
    private readonly ToastControl[] Toasts = new ToastControl[ToastQueue.MAX_SHOWN];
    private readonly Func<Point> Pointer;

    /// <param name="queue">The toasts; null for a new queue.</param>
    /// <param name="pointer">The pointer on the virtual screen; null for <see cref="InputBuffer" />.</param>
    public ToastStack(ToastQueue? queue = null, Func<Point>? pointer = null)
    {
        Queue = queue ?? new ToastQueue();
        Pointer = pointer ?? (static () => new Point(InputBuffer.MouseX, InputBuffer.MouseY));
        Name = "toasts";
        SetBounds(MainHudLayout.ToastStack);
        IsPassThrough = true;

        for (var i = 0; i < Toasts.Length; i++)
        {
            var toast = new ToastControl { Name = $"toast_{i + 1}" };
            toast.OpenRequested += Open;
            toast.CloseRequested += Close;
            Toasts[i] = toast;
            AddChild(toast);
        }
    }

    /// <summary>The toasts that show and wait.</summary>
    public ToastQueue Queue { get; }

    /// <summary>The toast controls. Internal for the tests.</summary>
    internal IReadOnlyList<ToastControl> Controls => Toasts;

    /// <summary>The control that shows <paramref name="shown" />, or null.</summary>
    internal ToastControl? ControlOf(ShownToast? shown)
    {
        //runs each frame, so it makes no closure
        foreach (var toast in Toasts)
            if (ReferenceEquals(toast.Shown, shown))
                return toast;

        return null;
    }

    /// <summary>Shows <paramref name="toast" />, or puts it in the queue.</summary>
    public void Add(Toast toast)
    {
        Queue.Add(toast);
        Sync();
    }

    /// <summary>Removes every toast, and returns the toasts that did not close (<see cref="ToastQueue.TakeAll" />).</summary>
    public IReadOnlyList<Toast> TakeAll()
    {
        var open = Queue.TakeAll();
        Sync();

        return open;
    }

    public override void Update(GameTime gameTime)
    {
        Advance(gameTime.ElapsedGameTime.TotalMilliseconds);
        base.Update(gameTime);
    }

    /// <summary>Moves the toasts on by <paramref name="elapsedMs" />. Internal for the tests.</summary>
    internal void Advance(double elapsedMs)
    {
        //the toast under the pointer is the top one: toasts overlap while one rises or falls, and the higher z-index draws
        //over the other
        var pointer = Pointer();
        ToastControl? top = null;

        foreach (var toast in Toasts)
            if (toast.Visible && toast.ContainsPoint(pointer.X, pointer.Y) && ((top is null) || (toast.ZIndex > top.ZIndex)))
                top = toast;

        var held = top?.Shown;

        Queue.Advance(elapsedMs, held);
        Sync();
    }

    /// <summary>The top of a toast in the stack, at its place and drop. Internal for the tests.</summary>
    internal static int TopOf(ShownToast shown)
        => MainHudLayout.ToastStack.Height - MainHudLayout.Toast.Height - (int)MathF.Round((shown.Place - shown.Drop) * MainHudLayout.TOAST_PITCH);

    //a control whose toast went is free; a new toast takes a free control. A lower toast has the higher z-index: it draws
    //over the toasts above it and takes the mouse first
    private void Sync()
    {
        var shown = Queue.Shown;

        foreach (var toast in Toasts)
            if (toast.Shown is { } held && !shown.Contains(held))
                toast.Clear();

        for (var i = 0; i < shown.Count; i++)
        {
            var control = ControlOf(shown[i]) ?? ControlOf(null)!;
            control.Show(shown[i]);
            control.Y = TopOf(shown[i]);
            control.ZIndex = Toasts.Length - i;
        }
    }

    //a click opens the source and closes the toast; a toast that falls already closed
    private void Open(ShownToast shown)
    {
        if (shown.Phase == ToastPhase.Falling)
            return;

        shown.Toast.Open?.Invoke();
        Queue.Close(shown);
    }

    private void Close(ShownToast shown) => Queue.Close(shown);
}
