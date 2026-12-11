#region
using Brigid.Controls.Components;
using Brigid.Systems;
#endregion

namespace Brigid.Controls.LobbyLogin;

/// <summary>
///     The form that adds a lobby server to the saved servers, from the Servers window (BRIG-218). It has a name, a host and
///     a port; the name is optional, and an empty port is the default port 2610. Add raises <see cref="LobbyFormPanel.OnOk" />:
///     the screen reads <see cref="TryRead" />, and shows its error in the status line or saves the server. The form sends
///     nothing to a server, so it never waits.
/// </summary>
public sealed class AddServerFormControl : LobbyFormPanel
{
    private const int PANEL_W = 300;
    private const int PANEL_H = 186;

    private const int NAME_LENGTH = 32;

    //the longest DNS name
    private const int HOST_LENGTH = 253;
    private const int PORT_LENGTH = 5;

    internal const string NO_HOST = "Type the host of the server.";
    internal const string BAD_HOST = "The host is not a valid host name or address.";
    internal const string BAD_PORT = "The port is a number from 1 to 65535.";

    private readonly InputSlotPane Fields;

    public UITextBox NameField { get; }
    public UITextBox HostField { get; }
    public UITextBox PortField { get; }

    public AddServerFormControl()
        : base(
            name: "addserver",
            title: "Add Server",
            submitText: "Add",
            submitName: "add",
            busyText: string.Empty,
            width: PANEL_W,
            height: PANEL_H)
    {
        Fields = new InputSlotPane { Name = "fields" };
        AddFieldLabel(Fields, "name_label", "Name", 0);
        NameField = AddField(Fields, "name", 0, NAME_LENGTH, false);
        AddFieldLabel(Fields, "host_label", "Host", 1);
        HostField = AddField(Fields, "host", 1, HOST_LENGTH, false);
        AddFieldLabel(Fields, "port_label", "Port", 2);
        PortField = AddField(Fields, "port", 2, PORT_LENGTH, false);
        AddChild(Fields);

        LayoutContent();
    }

    //the fields at the top of the content and the status line at its bottom
    protected override void LayoutContent()
    {
        var content = ContentBounds;
        PlaceStatus(content);

        Fields.X = content.X;
        Fields.Y = content.Y + PADDING;
        Fields.Width = content.Width;
        Fields.Height = RowsHeight(3);
        SetFieldWidths(content.Width);
    }

    /// <summary>Reads the fields: the server to add, or the error that the status line shows.</summary>
    public bool TryRead(out ServerEntry server, out string error) => TryRead(NameField.Text, HostField.Text, PortField.Text, out server, out error);

    /// <summary>
    ///     The rules of a server entry: a host that is a valid DNS name or IP address, and a port from 1 to 65535, or empty for
    ///     the default port. The name is trimmed, and an empty name is none.
    /// </summary>
    internal static bool TryRead(string name, string host, string port, out ServerEntry server, out string error)
    {
        server = new ServerEntry();
        host = host.Trim();
        port = port.Trim();

        if (host.Length == 0)
        {
            error = NO_HOST;

            return false;
        }

        if (Uri.CheckHostName(host) == UriHostNameType.Unknown)
        {
            error = BAD_HOST;

            return false;
        }

        var portNumber = LauncherConfig.DEFAULT_PORT;

        if ((port.Length > 0) && !(int.TryParse(port, out portNumber) && portNumber is >= 1 and <= 65535))
        {
            error = BAD_PORT;

            return false;
        }

        server = new ServerEntry
        {
            Name = string.IsNullOrWhiteSpace(name) ? null : name.Trim(),
            Host = host,
            Port = portNumber
        };
        error = string.Empty;

        return true;
    }
}
