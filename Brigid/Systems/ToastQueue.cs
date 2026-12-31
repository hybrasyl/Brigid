namespace Brigid.Systems;

/// <summary>
///     A toast (BRIG-162): a short notice of an event that needs no answer. <paramref name="Text" /> is one or two lines;
///     <paramref name="Source" /> names the source, for its own off switch (<see cref="ClientSettings.ShowsToast" />);
///     <paramref name="Open" /> opens the source when the player clicks the toast; <paramref name="IconRole" /> names the
///     icon role (<c>icon.*</c>) that shows at its left, drawn through <c>IconArt</c>; <paramref name="InChat" /> is true
///     when the System chat tab has the text already, so a toast that goes to that tab in place of a toast adds no line.
/// </summary>
internal sealed record Toast(string Text, string? Source = null, Action? Open = null, string? IconRole = null, bool InChat = false);

/// <summary>The motion of a shown toast.</summary>
internal enum ToastPhase
{
    /// <summary>It rises from one place lower to its place.</summary>
    Rising,

    /// <summary>It is in its place, and its time runs.</summary>
    Showing,

    /// <summary>It falls one place lower, and then it goes.</summary>
    Falling
}

/// <summary>A toast that shows, with its motion.</summary>
internal sealed class ShownToast
{
    internal ShownToast(Toast toast)
    {
        Toast = toast;
        RemainingMs = ToastQueue.SHOW_MS;
    }

    public Toast Toast { get; }

    public ToastPhase Phase { get; internal set; } = ToastPhase.Rising;

    /// <summary>The distance under its place, in places: 1 when it starts to rise and when it has fallen, 0 at rest.</summary>
    public float Drop { get; internal set; } = 1f;

    /// <summary>The place in the stack, 0 at the bottom. It moves to the toast's index when a toast under it goes.</summary>
    public float Place { get; internal set; }

    internal double RemainingMs { get; set; }
}

/// <summary>
///     The toasts that show and the toasts that wait (BRIG-162). It is pure: the caller gives the time that went by
///     (<see cref="Advance" />), so a test needs no clock.
///     <list type="bullet">
///         <item>A new toast shows at the bottom of the stack and rises; the toasts that show move up one place.</item>
///         <item>At most <see cref="MAX_SHOWN" /> show. The rest wait in their order, and the next one shows when one goes.</item>
///         <item>
///             A toast shows for <see cref="SHOW_MS" /> after its rise, and then it falls. The time of a toast under the
///             pointer does not run.
///         </item>
///         <item>When a toast starts to fall, the toasts above it move down to their new places with it.</item>
///     </list>
/// </summary>
internal sealed class ToastQueue
{
    public const int MAX_SHOWN = 3;
    public const int SHOW_MS = 5000;
    public const int MOTION_MS = 150;

    //index 0 is the bottom of the stack
    private readonly List<ShownToast> ShownList = [];
    private readonly Queue<Toast> Waiting = new();

    /// <summary>The toasts that show, from the bottom of the stack up.</summary>
    public IReadOnlyList<ShownToast> Shown => ShownList;

    /// <summary>The number of toasts that wait for a place.</summary>
    public int WaitingCount => Waiting.Count;

    /// <summary>Shows <paramref name="toast" />, or puts it in the queue while <see cref="MAX_SHOWN" /> show.</summary>
    public void Add(Toast toast)
    {
        if (ShownList.Count < MAX_SHOWN)
            ShownList.Insert(0, new ShownToast(toast));
        else
            Waiting.Enqueue(toast);
    }

    /// <summary>
    ///     Moves the toasts on by <paramref name="elapsedMs" />. The time of <paramref name="held" /> (the toast under the
    ///     pointer) does not run.
    /// </summary>
    public void Advance(double elapsedMs, ShownToast? held = null)
    {
        var motion = (float)(elapsedMs / MOTION_MS);

        for (var i = ShownList.Count - 1; i >= 0; i--)
        {
            var shown = ShownList[i];

            switch (shown.Phase)
            {
                case ToastPhase.Rising:
                    shown.Drop = Math.Max(0f, shown.Drop - motion);

                    if (shown.Drop <= 0f)
                        shown.Phase = ToastPhase.Showing;

                    break;

                case ToastPhase.Showing:
                    if (!ReferenceEquals(shown, held))
                        shown.RemainingMs -= elapsedMs;

                    if (shown.RemainingMs <= 0)
                        shown.Phase = ToastPhase.Falling;

                    break;

                case ToastPhase.Falling:
                    shown.Drop = Math.Min(1f, shown.Drop + motion);

                    if (shown.Drop >= 1f)
                        ShownList.RemoveAt(i);

                    break;
            }
        }

        MovePlaces(motion);

        while ((ShownList.Count < MAX_SHOWN) && Waiting.TryDequeue(out var next))
        {
            if (Admits?.Invoke(next) == false)
            {
                Refused?.Invoke(next);

                continue;
            }

            ShownList.Insert(0, new ShownToast(next));
        }
    }

    /// <summary>
    ///     Decides again for a toast that waited, when its place comes: false gives it to <see cref="Refused" /> and it does
    ///     not show (the player turned toasts or its source off while it waited). Null shows each toast.
    /// </summary>
    public Func<Toast, bool>? Admits { get; set; }

    /// <summary>Raised for a toast that waited and that <see cref="Admits" /> refused.</summary>
    public event Action<Toast>? Refused;

    /// <summary>Makes <paramref name="shown" /> fall and go, from where it is.</summary>
    public void Close(ShownToast shown)
    {
        if (ShownList.Contains(shown))
            shown.Phase = ToastPhase.Falling;
    }

    /// <summary>Closes each toast of <paramref name="source" /> that shows, and removes those that wait.</summary>
    public void CloseAll(string source)
    {
        foreach (var shown in ShownList)
            if (shown.Toast.Source == source)
                shown.Phase = ToastPhase.Falling;

        for (var count = Waiting.Count; count > 0; count--)
            if (Waiting.Dequeue() is var toast && (toast.Source != source))
                Waiting.Enqueue(toast);
    }

    /// <summary>Removes every toast, also the toasts that wait.</summary>
    public void Clear()
    {
        ShownList.Clear();
        Waiting.Clear();
    }

    /// <summary>
    ///     Removes every toast, and returns the toasts that did not close, oldest first: the toasts that show (but not the
    ///     toasts that fall), then the toasts that wait.
    /// </summary>
    public IReadOnlyList<Toast> TakeAll()
    {
        var open = ShownList.Where(shown => shown.Phase != ToastPhase.Falling)
                            .Reverse()
                            .Select(shown => shown.Toast)
                            .Concat(Waiting)
                            .ToList();

        Clear();

        return open;
    }

    //each toast that does not fall moves to its index among those toasts; a falling toast keeps its place
    private void MovePlaces(float motion)
    {
        var index = 0;

        foreach (var shown in ShownList)
        {
            if (shown.Phase == ToastPhase.Falling)
                continue;

            var target = index++;
            shown.Place = shown.Place < target ? Math.Min(target, shown.Place + motion) : Math.Max(target, shown.Place - motion);
        }
    }
}
