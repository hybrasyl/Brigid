#region
using Brigid.Controls.Generic;
using SavedServer = Brigid.Systems.ServerEntry;
#endregion

namespace Brigid.Controls.LobbyLogin;

/// <summary>
///     The Servers window of the main menu's Servers icon (BRIG-218): the saved lobby servers, titled "Servers". Each row has
///     the name (else the host) and <c>host:port</c>. The current lobby server has a "Current" mark, and the window opens with
///     it selected.
///     <para>
///         A click selects a row, so that Remove can act on it; a double click, Enter or Connect picks it. A pick of another
///         server raises <see cref="ServerChosen" />. A pick of the current server only closes the window. Connect and Remove
///         are disabled on the current server. Add raises <see cref="AddRequested" />, and Remove raises
///         <see cref="RemoveRequested" /> for the selected server. Cancel or Escape closes the window, and the connection
///         stays. <see cref="SavedServersFlow" /> runs the Add form and the remove prompt.
///     </para>
/// </summary>
public sealed class SavedServersControl : ServerListModal
{
    private List<SavedServer> Saved = [];

    internal TextButton AddButton { get; }
    internal TextButton RemoveButton { get; }
    internal TextButton ConnectButton { get; }

    /// <summary>Raised with the saved server that the player picks, when it is not the current server.</summary>
    public event Action<SavedServer>? ServerChosen;

    /// <summary>Raised when the player clicks Add.</summary>
    public event Action? AddRequested;

    /// <summary>Raised with the selected server when the player clicks Remove.</summary>
    public event Action<SavedServer>? RemoveRequested;

    public SavedServersControl()
        : base("Servers", "servers")
    {
        //right to left after Cancel: Connect, Remove, Add
        ConnectButton = AddBottomBarButton("Connect", ACTION_W, () => Pick(SelectedIndex), "connect");
        RemoveButton = AddBottomBarButton("Remove", ACTION_W, RequestRemove, "remove");
        AddButton = AddBottomBarButton("Add", ACTION_W, () => AddRequested?.Invoke(), "add");
        OnSelectionChanged();
    }

    /// <summary>
    ///     Sets the saved servers and shows the window. The row of <paramref name="select" /> is selected, else the row of the
    ///     current server, else the first.
    /// </summary>
    /// <param name="servers">The saved servers, in their saved order.</param>
    /// <param name="isCurrent">True for the lobby server now (<c>GlobalSettings.IsLobbyServer</c>).</param>
    /// <param name="select">The server to select, for example the server that Add saved.</param>
    public void ShowServers(IReadOnlyList<SavedServer> servers, Func<SavedServer, bool> isCurrent, SavedServer? select = null)
    {
        Saved = servers.ToList();

        var rows = Saved.Select(server => new Row(NameOf(server), server.Key, isCurrent(server))).ToList();
        var index = select is null ? -1 : Saved.IndexOf(select);

        if (index < 0)
            index = rows.FindIndex(row => row.Current);

        SetRows(rows, Math.Max(index, 0));
        ShowOrRaise();
    }

    //a saved server shows its name, else its host
    private static string NameOf(SavedServer server) => string.IsNullOrWhiteSpace(server.Name) ? server.Host : server.Name;

    //Connect and Remove need a selected server that is not the current one
    protected override void OnSelectionChanged()
    {
        var other = IsRow(SelectedIndex) && !Rows[SelectedIndex].Current;

        if (ConnectButton.Enabled != other)
            ConnectButton.SetEnabled(other);

        if (RemoveButton.Enabled != other)
            RemoveButton.SetEnabled(other);
    }

    protected override void OnRowClicked(int index) => Select(index);

    protected override void OnRowDoubleClicked(int index) => Pick(index);

    /// <summary>
    ///     Picks the server at <paramref name="index" />: hides the window, and raises <see cref="ServerChosen" /> when it is
    ///     not the current server.
    /// </summary>
    internal override void Pick(int index)
    {
        if (!IsRow(index))
            return;

        Hide();

        if (!Rows[index].Current)
            ServerChosen?.Invoke(Saved[index]);
    }

    private void RequestRemove()
    {
        if (IsRow(SelectedIndex) && !Rows[SelectedIndex].Current)
            RemoveRequested?.Invoke(Saved[SelectedIndex]);
    }
}
