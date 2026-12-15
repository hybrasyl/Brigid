#region
using Brigid.Controls.Components;
using Brigid.Controls.LobbyLogin;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Systems;
using Microsoft.Xna.Framework.Input;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-218: the Servers window. It lists the saved lobby servers by name (else host) and <c>host:port</c>, marks the
///     current one, and selects it. A click selects a row; a double click, Enter or Connect picks it. A pick of another
///     server raises <see cref="SavedServersControl.ServerChosen" />, and a pick of the current server only closes the window.
///     Connect and Remove are disabled on the current server. Cancel and Escape close the window with no event.
/// </summary>
[Collection("FontEngine")]
public class ServersWindowTests
{
    private static readonly SavedServer Kru = new() { Host = "da0.kru.com", Port = 2610 };
    private static readonly SavedServer Qa = new() { Name = "Hybrasyl QA", Host = "qa.hybrasyl.com", Port = 2610 };
    private static readonly SavedServer Local = new() { Name = "Local", Host = "127.0.0.1", Port = 2611 };

    public ServersWindowTests() => FontEngine.Initialize(0);

    //qa is the lobby server, by the one rule of the same server
    private static bool IsQa(SavedServer server) => server.IsSame("QA.Hybrasyl.com ", 2610);

    private static SavedServersControl Window(SavedServer? select = null)
    {
        var window = new SavedServersControl();
        window.ShowServers([Kru, Qa, Local], IsQa, select);
        window.List.BindRowsNow();

        return window;
    }

    private static ServerListModal.ServerRow Row(ServerListModal window, int index)
        => window.List.FindChild<ServerListModal.ServerRow>($"row{index}")!;

    private static void LeftClick(UIElement element) => element.OnClick(new ClickEvent { Button = MouseButton.Left });

    //with one saved server the list was one row high, and the two arrows of its scroll bar were cramped into 20 px
    [Fact]
    public void AListOfOneServerIsThreeRowsHigh()
    {
        var window = new SavedServersControl();
        window.ShowServers([Qa], IsQa, null);

        Assert.Equal(ServerListModal.MIN_ROWS * ServerListModal.ROW_H, window.List.Height);
    }

    [Fact]
    public void TheTitleSaysTheList()
    {
        Assert.Equal("Servers", Window().TitleText);
        Assert.Equal("Worlds", new WorldSelectControl().TitleText);
    }

    [Fact]
    public void EveryChildHasAUniqueName()
    {
        Assert.Equal("servers", Window().Name);
        Assert.Equal("worlds", new WorldSelectControl().Name);
        UiAssert.NamedTree(Window());
    }

    [Fact]
    public void EachRowShowsTheNameOrTheHost_AndTheHostAndPort_AndTheCurrentMark()
    {
        var window = Window();

        Assert.Equal(["da0.kru.com", "Hybrasyl QA", "Local"], Enumerable.Range(0, 3).Select(i => Row(window, i).ServerName));
        Assert.Equal(["da0.kru.com:2610", "qa.hybrasyl.com:2610", "127.0.0.1:2611"], Enumerable.Range(0, 3).Select(i => Row(window, i).Detail));
        Assert.Equal(["", ServerListModal.CURRENT_MARK, ""], Enumerable.Range(0, 3).Select(i => Row(window, i).Mark));
    }

    [Fact]
    public void TheCurrentServerIsSelected_AndCannotBeRemovedOrConnected()
    {
        var window = Window();

        Assert.True(window.Visible);
        Assert.Equal(1, window.SelectedIndex);
        Assert.False(window.ConnectButton.Enabled);
        Assert.False(window.RemoveButton.Enabled);
        Assert.True(window.AddButton.Enabled);
    }

    [Fact]
    public void AGivenServerIsSelected()
    {
        var window = Window(Local);

        Assert.Equal(2, window.SelectedIndex);
        Assert.True(window.ConnectButton.Enabled);
        Assert.True(window.RemoveButton.Enabled);
    }

    [Fact]
    public void AnEmptyListSelectsNothing_AndDisablesConnectAndRemove()
    {
        var window = new SavedServersControl();
        window.ShowServers([], IsQa);

        Assert.Equal(-1, window.SelectedIndex);
        Assert.False(window.ConnectButton.Enabled);
        Assert.False(window.RemoveButton.Enabled);
    }

    //a click only selects, so that Remove can act on a row; the window stays open
    [Fact]
    public void AClickSelectsARow()
    {
        var window = Window();
        var chosen = new List<SavedServer>();
        window.ServerChosen += chosen.Add;

        LeftClick(Row(window, 0));

        Assert.Equal(0, window.SelectedIndex);
        Assert.True(window.Visible);
        Assert.Empty(chosen);
        Assert.True(window.ConnectButton.Enabled);
    }

    [Fact]
    public void ADoubleClickOnAnotherServerChoosesIt()
    {
        var window = Window();
        var chosen = new List<SavedServer>();
        window.ServerChosen += chosen.Add;

        Row(window, 2).OnDoubleClick(new DoubleClickEvent { Button = MouseButton.Left });

        Assert.Same(Local, Assert.Single(chosen));
        Assert.False(window.Visible);
    }

    [Fact]
    public void ConnectChoosesTheSelectedServer()
    {
        var window = Window(Kru);
        var chosen = new List<SavedServer>();
        window.ServerChosen += chosen.Add;

        LeftClick(window.ConnectButton);

        Assert.Same(Kru, Assert.Single(chosen));
    }

    [Fact]
    public void EnterOnTheCurrentServerOnlyClosesTheWindow()
    {
        var window = Window();
        var chosen = 0;
        window.ServerChosen += _ => chosen++;

        window.OnKeyDown(new KeyDownEvent { Key = Keys.Enter });

        Assert.False(window.Visible);
        Assert.Equal(0, chosen);
    }

    //a held Enter from the Add form under the window must not connect to the server that the form saved
    [Fact]
    public void ARepeatedEnterPicksNothing()
    {
        var window = Window(Local);
        var chosen = 0;
        window.ServerChosen += _ => chosen++;

        var e = new KeyDownEvent { Key = Keys.Enter, IsRepeat = true };
        window.OnKeyDown(e);

        Assert.True(e.Handled);
        Assert.True(window.Visible);
        Assert.Equal(0, chosen);
    }

    [Fact]
    public void UpAndDownMoveTheSelection_AndTheButtonsFollow()
    {
        var window = Window();

        window.OnKeyDown(new KeyDownEvent { Key = Keys.Down });

        Assert.Equal(2, window.SelectedIndex);
        Assert.True(window.RemoveButton.Enabled);

        window.OnKeyDown(new KeyDownEvent { Key = Keys.Up });

        Assert.Equal(1, window.SelectedIndex);
        Assert.False(window.RemoveButton.Enabled);
    }

    [Fact]
    public void RemoveAsksForTheSelectedServer()
    {
        var window = Window(Kru);
        var asked = new List<SavedServer>();
        window.RemoveRequested += asked.Add;

        LeftClick(window.RemoveButton);

        Assert.Same(Kru, Assert.Single(asked));
        Assert.True(window.Visible);
    }

    //the Servers window closes with no event: the connection stays
    [Fact]
    public void EscapeAndCancelCloseQuietly()
    {
        var window = Window();
        var chosen = 0;
        window.ServerChosen += _ => chosen++;

        window.OnKeyDown(new KeyDownEvent { Key = Keys.Escape });
        Assert.False(window.Visible);

        window.ShowServers([Kru, Qa], IsQa);
        LeftClick(window.CancelButton);

        Assert.False(window.Visible);
        Assert.Equal(0, chosen);
    }
}

/// <summary>
///     BRIG-218: the flow of the saved servers through <see cref="LauncherConfig" />: Add saves and selects the new server,
///     refuses a server that is saved already and does not change the saved selection; Remove asks first, and moves a
///     removed selection to the current server. The save is counted, so no test writes the config file.
/// </summary>
//it uses FontEngine and changes LauncherConfig; the FontEngine collection runs alone, so no other test reads the list
[Collection("FontEngine")]
public sealed class SavedServersFlowTests : IDisposable
{
    private readonly List<SavedServer> SavedList;
    private readonly string? SavedSelection;
    private int Saves;

    public SavedServersFlowTests()
    {
        FontEngine.Initialize(0);

        SavedList = LauncherConfig.Servers.ToList();
        SavedSelection = LauncherConfig.SelectedServer;

        LauncherConfig.Servers.Clear();
        LauncherConfig.Servers.Add(new SavedServer { Host = "da0.kru.com", Port = 2610 });
        LauncherConfig.Servers.Add(new SavedServer { Name = "QA", Host = "qa.hybrasyl.com", Port = 2610 });
        LauncherConfig.SelectedServer = "qa.hybrasyl.com:2610";
    }

    public void Dispose()
    {
        LauncherConfig.Servers.Clear();
        LauncherConfig.Servers.AddRange(SavedList);
        LauncherConfig.SelectedServer = SavedSelection;
    }

    private SavedServersFlow Flow() => new(server => server.IsSame("qa.hybrasyl.com", 2610), () => Saves++);

    private static void LeftClick(UIElement element) => element.OnClick(new ClickEvent { Button = MouseButton.Left });

    private static void Type(AddServerFormControl form, string name, string host, string port)
    {
        form.NameField.Text = name;
        form.HostField.Text = host;
        form.PortField.Text = port;
        LeftClick(form.SubmitButton);
    }

    [Fact]
    public void AddSavesTheServer_SelectsItInTheWindow_AndKeepsTheSavedSelection()
    {
        var flow = Flow();
        flow.Show();
        LeftClick(flow.Window.AddButton);

        Assert.True(flow.AddForm.Visible);
        Assert.Equal(AddServerFormControl.Hint, flow.AddForm.StatusText);

        Type(flow.AddForm, "Local", "127.0.0.1", "2611");

        Assert.False(flow.AddForm.Visible);
        Assert.Equal(1, Saves);
        Assert.Equal("127.0.0.1:2611", LauncherConfig.Servers[^1].Key);
        Assert.Equal(2, flow.Window.SelectedIndex);
        Assert.Equal("qa.hybrasyl.com:2610", LauncherConfig.SelectedServer);
    }

    //the same host in another form (case, a trailing dot) is the same server
    [Theory]
    [InlineData("DA0.KRU.COM")]
    [InlineData("da0.kru.com.")]
    public void AServerThatIsSavedAlreadyIsAnError(string host)
    {
        var flow = Flow();
        flow.Show();
        flow.AddForm.Show();

        Type(flow.AddForm, "Kru again", host, "");

        Assert.True(flow.AddForm.Visible);
        Assert.Equal(SavedServersFlow.ALREADY_SAVED, flow.AddForm.StatusText);
        Assert.Equal(2, LauncherConfig.Servers.Count);
        Assert.Equal(0, Saves);
    }

    [Fact]
    public void AWrongEntryShowsItsErrorInTheForm()
    {
        var flow = Flow();
        flow.AddForm.Show();

        Type(flow.AddForm, "", "qa.hybrasyl.com", "70000");

        Assert.True(flow.AddForm.Visible);
        Assert.Equal(SavedServer.BAD_PORT, flow.AddForm.StatusText);
        Assert.Equal(0, Saves);
    }

    [Fact]
    public void RemoveAsks_ThenRemovesTheServer()
    {
        var flow = Flow();
        flow.Show(LauncherConfig.Servers[0]);
        LeftClick(flow.Window.RemoveButton);

        Assert.True(flow.RemovePrompt.Visible);
        Assert.Equal(["da0.kru.com:2610", "qa.hybrasyl.com:2610"], LauncherConfig.Servers.Select(server => server.Key));

        LeftClick(flow.RemovePrompt.OkButton);

        Assert.False(flow.RemovePrompt.Visible);
        Assert.Equal(["qa.hybrasyl.com:2610"], LauncherConfig.Servers.Select(server => server.Key));
        Assert.Equal(1, Saves);
        Assert.True(flow.Window.Visible);
    }

    [Fact]
    public void CancelOnThePromptRemovesNothing()
    {
        var flow = Flow();
        flow.Show(LauncherConfig.Servers[0]);
        LeftClick(flow.Window.RemoveButton);
        LeftClick(flow.RemovePrompt.CancelButton!);

        Assert.False(flow.RemovePrompt.Visible);
        Assert.Equal(2, LauncherConfig.Servers.Count);
        Assert.Equal(0, Saves);
    }

    //with DA_HOST the saved selection can be another server than the current one; its remove moves the selection to the
    //current server, not to the first one
    [Fact]
    public void ARemovedSelectionMovesToTheCurrentServer()
    {
        LauncherConfig.Servers.Insert(0, new SavedServer { Host = "first.example", Port = 2610 });
        LauncherConfig.SelectedServer = "da0.kru.com:2610";

        var flow = Flow();
        flow.Show(LauncherConfig.Servers[1]);
        LeftClick(flow.Window.RemoveButton);
        LeftClick(flow.RemovePrompt.OkButton);

        Assert.Equal("qa.hybrasyl.com:2610", LauncherConfig.SelectedServer);
    }

    [Fact]
    public void ThePartsHaveUniqueNames()
    {
        var root = new UIPanel { Name = "root", Width = 640, Height = 480 };
        Flow().AddTo(root);

        Assert.NotNull(root.FindChild<SavedServersControl>("servers"));
        Assert.NotNull(root.FindChild<AddServerFormControl>("addserver"));
        UiAssert.NamedTree(root);
    }
}

/// <summary>BRIG-218: the rules of a server that the player types (<see cref="SavedServer.TryCreate" />).</summary>
public class ServerEntryRulesTests
{
    [Theory]
    [InlineData(" Local ", "127.0.0.1", "2611", "Local", "127.0.0.1", 2611)]
    [InlineData("", "qa.hybrasyl.com", "", null, "qa.hybrasyl.com", LauncherConfig.DEFAULT_PORT)]
    [InlineData("  ", " da0.kru.com ", " 2610 ", null, "da0.kru.com", 2610)]
    //one form for one server: no trailing dot
    [InlineData(null, "da0.kru.com.", null, null, "da0.kru.com", 2610)]
    public void AValidEntryReadsAsAServer(string? name, string host, string? port, string? expectedName, string expectedHost, int expectedPort)
    {
        Assert.True(SavedServer.TryCreate(name, host, port, out var server, out var error));
        Assert.Equal(string.Empty, error);
        Assert.Equal(expectedName, server.Name);
        Assert.Equal(expectedHost, server.Host);
        Assert.Equal(expectedPort, server.Port);
    }

    [Theory]
    [InlineData("", "", SavedServer.NO_HOST)]
    [InlineData(null, "", SavedServer.NO_HOST)]
    [InlineData("   ", "", SavedServer.NO_HOST)]
    [InlineData(".", "", SavedServer.NO_HOST)]
    [InlineData("da0.kru.com..", "", SavedServer.BAD_HOST)]
    [InlineData("bad host", "", SavedServer.BAD_HOST)]
    [InlineData("host:2610", "", SavedServer.BAD_HOST)]
    //the client socket is IPv4 only, so an IPv6 server showed only as offline
    [InlineData("[::1]", "", SavedServer.NO_IPV6)]
    [InlineData("::1", "", SavedServer.NO_IPV6)]
    [InlineData("qa.hybrasyl.com", "0", SavedServer.BAD_PORT)]
    [InlineData("qa.hybrasyl.com", "65536", SavedServer.BAD_PORT)]
    [InlineData("qa.hybrasyl.com", "port", SavedServer.BAD_PORT)]
    [InlineData("qa.hybrasyl.com", "+2610", SavedServer.BAD_PORT)]
    public void AWrongEntryGivesItsError(string? host, string port, string expected)
    {
        Assert.False(SavedServer.TryCreate("name", host, port, out _, out var error));
        Assert.Equal(expected, error);
    }

    [Fact]
    public void IsSameIgnoresCaseAndOuterSpaces()
    {
        var kru = new SavedServer { Host = "da0.kru.com", Port = 2610 };

        Assert.True(kru.IsSame(" DA0.kru.com ", 2610));
        Assert.False(kru.IsSame("da0.kru.com", 2611));
    }
}

/// <summary>BRIG-218: a new server list selects Hybrasyl, and has the legacy Dark Ages server too.</summary>
public class DefaultServersTests
{
    [Fact]
    public void ANewListIsHybrasylThenTheLegacyServer()
    {
        var servers = LauncherConfig.DefaultServers();

        Assert.Equal(["production.hybrasyl.com:2610", "da0.kru.com:2610"], servers.Select(server => server.Key));
        Assert.Equal(["Hybrasyl", "Dark Ages (legacy)"], servers.Select(server => server.Name));
    }

    [Fact]
    public void EachCallGivesNewEntries() => Assert.NotSame(LauncherConfig.DefaultServers()[0], LauncherConfig.DefaultServers()[0]);
}
