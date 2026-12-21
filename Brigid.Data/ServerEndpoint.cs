using System.Globalization;

namespace Brigid.Data;

/// <summary>
///     The lobby server that the player picked: the host in its <see cref="ServerProfileKey.HostForm" />, in lower case,
///     and the port. It names the folder of the server caches (BRIG-58), so the data that one server sends is never read
///     for another server.
/// </summary>
public sealed record ServerEndpoint
{
    private ServerEndpoint(string host, int port)
    {
        Host = host;
        Port = port;
    }

    public string Host { get; }

    public int Port { get; }

    public static ServerEndpoint Of(string? host, int port) => new(ServerProfileKey.KeyForm(host), port);

    /// <summary>
    ///     The folder name of the endpoint: the port, <c>-</c> and the <see cref="ServerProfileKey.EscapeName" /> form of the
    ///     host, so two endpoints never have one key. With the port first, the key is never a Windows device name
    ///     (<see cref="FileNames.IsSafeName" />). A long key is cut (<see cref="ServerProfileKey.Bounded" />).
    /// </summary>
    public string Key => ServerProfileKey.Bounded(Port.ToString(CultureInfo.InvariantCulture) + "-" + ServerProfileKey.EscapeName(Host));

    /// <summary>
    ///     The folder name of one world of the endpoint, which the player picks from the lobby's list: the
    ///     <see cref="Key" />, <c>~</c> and the <see cref="ServerProfileKey.EscapeName" /> form of the world name in lower
    ///     case, or the key alone with no name. A key has no <c>~</c>, so two worlds never have one folder, and a world of
    ///     one endpoint never has the folder of another endpoint, whatever name its server sends (BRIG-58). A long key is
    ///     cut (<see cref="ServerProfileKey.Bounded" />).
    /// </summary>
    public string WorldKey(string? world)
        => string.IsNullOrEmpty(world)
            ? Key
            : ServerProfileKey.Bounded(Key + "~" + ServerProfileKey.EscapeName(world.ToLowerInvariant()));
}
