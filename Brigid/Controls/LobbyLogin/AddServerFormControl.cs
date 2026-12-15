#region
using Brigid.Controls.Components;
using Brigid.Systems;
#endregion

namespace Brigid.Controls.LobbyLogin;

/// <summary>
///     The form that adds a lobby server to the saved servers, from the Servers window (BRIG-218). It has a name, a host and
///     a port; the name is optional, and an empty port is the default port 2610. Add raises <see cref="LobbyFormPanel.OnOk" />:
///     <see cref="SavedServersFlow" /> reads <see cref="TryRead" />, and shows its error in the status line or saves the
///     server. The form sends nothing to a server, so it never waits.
/// </summary>
public sealed class AddServerFormControl : LobbyFormPanel
{
    private const int PANEL_W = 300;
    private const int PANEL_H = 186;

    //the name column of the Servers window is narrow; a longer name draws tighter, then clips
    private const int NAME_LENGTH = 24;

    //the longest DNS name, with a trailing dot
    private const int HOST_LENGTH = 254;
    private const int PORT_LENGTH = 5;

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

    /// <summary>The status line of a form that opens: the two fields that the player can leave empty, which the labels have no room to say.</summary>
    internal static string Hint => $"Name is optional. An empty port is {LauncherConfig.DEFAULT_PORT}.";

    protected override void ResetForm() => ShowStatus(Hint);

    /// <summary>Reads the fields through the rules of <see cref="SavedServer.TryCreate" />: the server, or the error.</summary>
    public bool TryRead(out SavedServer server, out string error)
        => SavedServer.TryCreate(NameField.Text, HostField.Text, PortField.Text, out server, out error);
}
