#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Systems;
#endregion

namespace Brigid.Controls.LobbyLogin;

/// <summary>
///     The flow of the saved lobby servers (BRIG-218): the Servers window (<see cref="SavedServersControl" />), the Add form
///     (<see cref="AddServerFormControl" />) and the prompt that confirms a remove. It reads and changes
///     <see cref="LauncherConfig.Servers" /> and saves through the save that the host gives. It does not change the lobby
///     server: a pick of another server raises <see cref="ServerChosen" />, and the lobby screen changes the server.
///     <para>
///         Add saves the server and selects it in the window; it does not connect. A server that is in the list already, in
///         any form of its host, is an error in the form. Remove asks first; when the removed server was the saved
///         selection, the selection moves to the current server.
///     </para>
/// </summary>
public sealed class SavedServersFlow
{
    internal const string ALREADY_SAVED = "This server is in the list already.";

    private readonly Func<ServerEntry, bool> IsCurrent;
    private readonly Action Save;
    private ServerEntry? ServerToRemove;

    public SavedServersControl Window { get; } = new();

    public AddServerFormControl AddForm { get; } = new();

    public OkPopupMessageControl RemovePrompt { get; } = new("Remove Server", showCancel: true)
    {
        Name = "removeserver",
        ZIndex = 1
    };

    /// <summary>Raised with the saved server that the player picks, when it is not the current server.</summary>
    public event Action<ServerEntry>? ServerChosen;

    /// <param name="isCurrent">True for the lobby server now.</param>
    /// <param name="save">Saves <see cref="LauncherConfig" />; the tests give one that writes no file.</param>
    public SavedServersFlow(Func<ServerEntry, bool> isCurrent, Action save)
    {
        IsCurrent = isCurrent;
        Save = save;

        Window.ServerChosen += server => ServerChosen?.Invoke(server);
        Window.AddRequested += AddForm.Show;
        Window.RemoveRequested += AskToRemove;

        AddForm.OnOk += OnAddOk;
        AddForm.OnCancel += AddForm.Hide;

        RemovePrompt.OnOk += OnRemoveConfirmed;
        RemovePrompt.OnCancel += () =>
        {
            ServerToRemove = null;
            RemovePrompt.Hide();
        };
    }

    /// <summary>True while the window, the Add form or the remove prompt shows.</summary>
    public bool IsOpen => Window.Visible || AddForm.Visible || RemovePrompt.Visible;

    /// <summary>Adds the window, the form and the prompt to <paramref name="root" />, in their draw order.</summary>
    public void AddTo(UIPanel root)
    {
        root.AddChild(Window);
        root.AddChild(AddForm);
        root.AddChild(RemovePrompt);
    }

    /// <summary>Shows the window with the saved servers; <paramref name="select" /> is selected, else the current server.</summary>
    public void Show(ServerEntry? select = null) => Window.ShowServers(LauncherConfig.Servers, IsCurrent, select);

    private void OnAddOk()
    {
        if (!AddForm.TryRead(out var server, out var error))
        {
            AddForm.ShowError(error);

            return;
        }

        if (LauncherConfig.FindServer(server.Host, server.Port) is not null)
        {
            AddForm.ShowError(ALREADY_SAVED);

            return;
        }

        var saved = LauncherConfig.AddServer(server);
        Save();
        AddForm.Hide();
        Show(saved);
    }

    private void AskToRemove(ServerEntry server)
    {
        ServerToRemove = server;
        RemovePrompt.Show($"Remove {server.Display} from the saved servers?");
    }

    private void OnRemoveConfirmed()
    {
        RemovePrompt.Hide();

        if (ServerToRemove is not { } server)
            return;

        ServerToRemove = null;
        LauncherConfig.RemoveServer(server, LauncherConfig.Servers.FirstOrDefault(IsCurrent));
        Save();
        Show();
    }
}
