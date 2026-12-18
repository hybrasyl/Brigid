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
    ///     The folder name of the endpoint: the port, <c>-</c> and the <see cref="ServerProfileKey.EscapeHost" /> form of the
    ///     host, so two endpoints never have one key. With the port first, the key is never a Windows device name
    ///     (<see cref="FileNames.IsSafeName" />).
    /// </summary>
    public string Key => Port.ToString(CultureInfo.InvariantCulture) + "-" + ServerProfileKey.EscapeHost(Host);
}
