using Chaos.DarkAges.Definitions;
using DALib.Networking.Wire;

namespace Brigid.Networking;

/// <summary>The kind of an NPC reply that <see cref="PacedSends" /> paces.</summary>
internal enum PacedKind
{
    /// <summary>A menu reply (0x39).</summary>
    Menu,

    /// <summary>A dialogue reply (0x3A).</summary>
    Dialog,

    /// <summary>
    ///     A request with no gap that keeps its order behind the replies that wait: a click on an entity (0x43), which a
    ///     dialogue close that waits must not come after.
    /// </summary>
    Ordered
}

/// <summary>
///     The NPC replies that wait for their turn. Hybrasyl drops a menu reply (<c>0x39</c>) that comes less than 200 ms after
///     the last one it took, and a dialogue reply (<c>0x3A</c>) that comes less than 100 ms after the last one, with no
///     answer; then it drops every reply of that kind for 1 s (the server's <c>RegisterWorldThrottles</c>). The NPC windows
///     send a follow-up as soon as an answer arrives, and a double click sends two picks, so a reply waits here until the
///     gap of its kind has passed since the last reply of that kind went. The gaps are larger than the server's limits, so
///     that a delay on the network does not bring two replies closer than the limit. The replies go in their order, and a
///     click on an entity waits behind them (<see cref="PacedKind.Ordered" />).
///     <para>
///         Each reply carries the world entry that it belongs to, and a reply of an earlier world entry does not go. A reply
///         that names a slot (a pick by inventory or book slot) holds that slot while it waits, so that no move changes the
///         slot before the pick goes. The game loop sends and flushes the replies, so one thread uses it.
///     </para>
/// </summary>
internal sealed class PacedSends(Action<IClientPacket> send, Func<long>? clock = null)
{
    /// <summary>The gap between two menu replies (0x39).</summary>
    public const long MENU_GAP_MS = 300;

    /// <summary>The gap between two dialogue replies (0x3A).</summary>
    public const long DIALOG_GAP_MS = 200;

    private readonly Func<long> Clock = clock ?? (() => Environment.TickCount64);
    private readonly Queue<Reply> Waiting = new();
    private long LastMenu = long.MinValue / 2;
    private long LastDialog = long.MinValue / 2;

    /// <summary>The number of replies that wait. Internal for the tests.</summary>
    internal int Count => Waiting.Count;

    /// <summary>
    ///     Sends <paramref name="packet" /> of the world entry <paramref name="world" /> now, or when its gap has passed and
    ///     the replies before it went. A reply that names the slot <paramref name="held" /> holds it while it waits.
    /// </summary>
    public void Send(PacedKind kind, IClientPacket packet, int world, (PanelType Panel, byte Slot)? held = null)
    {
        Waiting.Enqueue(new Reply(kind, packet, world, held));
        Flush(world);
    }

    /// <summary>
    ///     Sends each reply whose turn has come, in order; a reply of a world entry before <paramref name="world" /> does not
    ///     go. The game loop calls it each frame.
    /// </summary>
    public void Flush(int world)
    {
        while (Waiting.TryPeek(out var next))
        {
            if (next.World != world)
            {
                Waiting.Dequeue();

                continue;
            }

            if (next.Kind != PacedKind.Ordered)
            {
                var now = Clock();
                ref var last = ref next.Kind == PacedKind.Menu ? ref LastMenu : ref LastDialog;

                if (now - last < (next.Kind == PacedKind.Menu ? MENU_GAP_MS : DIALOG_GAP_MS))
                    return;

                last = now;
            }

            Waiting.Dequeue();
            send(next.Packet);
        }
    }

    /// <summary>True while a reply that waits names the slot <paramref name="slot" /> of <paramref name="panel" />.</summary>
    public bool Holds(PanelType panel, byte slot)
    {
        foreach (var reply in Waiting)
            if (reply.Held == (panel, slot))
                return true;

        return false;
    }

    private readonly record struct Reply(PacedKind Kind, IClientPacket Packet, int World, (PanelType Panel, byte Slot)? Held);
}
