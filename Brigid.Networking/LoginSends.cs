using DALib.Networking.Wire;

namespace Brigid.Networking;

/// <summary>
///     The requests to the login server that Hybrasyl throttles: the character creation (<c>0x02</c>), the login
///     (<c>0x03</c>) and the password change (<c>0x26</c>). Hybrasyl drops one that comes within 1 s of the last one of
///     its opcode that it took, then drops each one of that opcode for 2 s, with no answer (the server's
///     <c>GenericPacketThrottle</c> in its login server); the form that waits for the answer then waits for its time
///     limit. A form enables its button again at the refusal, so a player who types the right password at once sends
///     the next request inside that second. So a request waits until <see cref="GAP_MS" /> has passed since the last
///     request of its opcode went on the same connection. The gap is larger than the server's limit, so that a delay on
///     the network does not bring two requests closer than the limit. The requests go in their order. The throttle is the
///     server's state of one connection, so a new connection starts with no wait, and a request of an earlier connection
///     does not go. The game loop sends the requests, so one thread uses it.
/// </summary>
internal sealed class LoginSends(Action<IClientPacket> send, Func<long>? clock = null)
{
    /// <summary>The gap between two requests of one opcode.</summary>
    public const long GAP_MS = 1500;

    private readonly Func<long> Clock = clock ?? (() => Environment.TickCount64);
    private readonly Dictionary<byte, long> LastSent = [];
    private readonly Queue<IClientPacket> Waiting = new();
    private int Connection;

    /// <summary>The number of requests that wait. Internal for the tests.</summary>
    internal int Count => Waiting.Count;

    /// <summary>Sends <paramref name="packet" /> on the connection <paramref name="connection" /> now, or when its gap has passed.</summary>
    public void Send(IClientPacket packet, int connection)
    {
        UseConnection(connection);
        Waiting.Enqueue(packet);
        Flush(connection);
    }

    /// <summary>
    ///     Sends each request whose turn has come, in order. On a connection other than the last one, the requests that
    ///     wait do not go. The game loop calls it each frame.
    /// </summary>
    public void Flush(int connection)
    {
        UseConnection(connection);

        while (Waiting.TryPeek(out var next))
        {
            var now = Clock();

            if (LastSent.TryGetValue(next.Opcode, out var last) && (now - last < GAP_MS))
                return;

            LastSent[next.Opcode] = now;
            Waiting.Dequeue();
            send(next);
        }
    }

    private void UseConnection(int connection)
    {
        if (connection == Connection)
            return;

        Connection = connection;
        LastSent.Clear();
        Waiting.Clear();
    }
}
