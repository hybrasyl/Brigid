#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.LobbyLogin;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Systems;
using Microsoft.Xna.Framework.Input;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-218: the Servers view of the server list. It lists the saved lobby servers by name and <c>host:port</c>, marks
///     the current one, and selects it. A click selects a row; a double click, Enter or Connect picks it. A pick of another
///     server raises <see cref="ServerSelectControl.ServerChosen" />, and a pick of the current server only closes the
///     window. Remove asks for the selected server, but never the current one. Cancel and Escape close the window with no
///     event, so the connection stays.
/// </summary>
[Collection("FontEngine")]
public class ServersWindowTests
{
    private const string CURRENT = "qa.hybrasyl.com:2610";

    private static readonly ServerEntry Kru = new() { Host = "da0.kru.com", Port = 2610 };
    private static readonly ServerEntry Qa = new() { Name = "Hybrasyl QA", Host = "qa.hybrasyl.com", Port = 2610 };
    private static readonly ServerEntry Local = new() { Name = "Local", Host = "127.0.0.1", Port = 2611 };

    public ServersWindowTests() => FontEngine.Initialize(0);

    private static ServerSelectControl Window(string? selectKey = null)
    {
        var window = new ServerSelectControl(ServerListView.Servers);
        window.ShowServers([Kru, Qa, Local], CURRENT, selectKey);
        window.List.BindRowsNow();

        return window;
    }

    private static ServerSelectControl.ServerRow Row(ServerSelectControl window, int index)
        => window.List.FindChild<ServerSelectControl.ServerRow>($"row{index}")!;

    private static void LeftClick(UIElement element) => element.OnClick(new ClickEvent { Button = MouseButton.Left });

    [Fact]
    public void TheTitleSaysTheView()
    {
        Assert.Equal("Servers", Window().TitleText);
        Assert.Equal("Worlds", new ServerSelectControl().TitleText);
    }

    [Fact]
    public void EveryChildHasAUniqueName() => UiAssert.NamedTree(Window());

    [Fact]
    public void EachRowShowsTheNameOrTheHost_AndTheHostAndPort_AndTheCurrentMark()
    {
        var window = Window();

        Assert.Equal(["da0.kru.com", "Hybrasyl QA", "Local"], Enumerable.Range(0, 3).Select(i => Row(window, i).ServerName));
        Assert.Equal(["da0.kru.com:2610", "qa.hybrasyl.com:2610", "127.0.0.1:2611"], Enumerable.Range(0, 3).Select(i => Row(window, i).Description));
        Assert.Equal(["", ServerSelectControl.CURRENT_MARK, ""], Enumerable.Range(0, 3).Select(i => Row(window, i).Mark));
    }

    //the host of the current server ignores case, as DNS does
    [Fact]
    public void TheCurrentServerMatchesInAnyCase()
    {
        var window = new ServerSelectControl(ServerListView.Servers);
        window.ShowServers([Kru, Qa], "QA.Hybrasyl.com:2610");
        window.List.BindRowsNow();

        Assert.Equal(ServerSelectControl.CURRENT_MARK, Row(window, 1).Mark);
    }

    [Fact]
    public void TheCurrentServerIsSelected_AndCannotBeRemovedOrConnected()
    {
        var window = Window();

        Assert.True(window.Visible);
        Assert.Equal(1, window.SelectedIndex);
        Assert.False(window.ConnectButton!.Enabled);
        Assert.False(window.RemoveButton!.Enabled);
        Assert.True(window.AddButton!.Enabled);
    }

    [Fact]
    public void AGivenServerIsSelected()
    {
        var window = Window("127.0.0.1:2611");

        Assert.Equal(2, window.SelectedIndex);
        Assert.True(window.ConnectButton!.Enabled);
        Assert.True(window.RemoveButton!.Enabled);
    }

    //a click only selects, so that Remove can act on a row; the window stays open
    [Fact]
    public void AClickSelectsARow()
    {
        var window = Window();
        var chosen = new List<ServerEntry>();
        window.ServerChosen += chosen.Add;

        LeftClick(Row(window, 0));

        Assert.Equal(0, window.SelectedIndex);
        Assert.True(window.Visible);
        Assert.Empty(chosen);
        Assert.True(window.ConnectButton!.Enabled);
    }

    [Fact]
    public void ADoubleClickOnAnotherServerChoosesIt()
    {
        var window = Window();
        var chosen = new List<ServerEntry>();
        window.ServerChosen += chosen.Add;

        Row(window, 2).OnDoubleClick(new DoubleClickEvent { Button = MouseButton.Left });

        Assert.Same(Local, Assert.Single(chosen));
        Assert.False(window.Visible);
    }

    [Fact]
    public void ConnectChoosesTheSelectedServer()
    {
        var window = Window("da0.kru.com:2610");
        var chosen = new List<ServerEntry>();
        window.ServerChosen += chosen.Add;

        LeftClick(window.ConnectButton!);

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

    [Fact]
    public void UpAndDownMoveTheSelection_AndTheButtonsFollow()
    {
        var window = Window();

        window.OnKeyDown(new KeyDownEvent { Key = Keys.Down });

        Assert.Equal(2, window.SelectedIndex);
        Assert.True(window.RemoveButton!.Enabled);

        window.OnKeyDown(new KeyDownEvent { Key = Keys.Up });

        Assert.Equal(1, window.SelectedIndex);
        Assert.False(window.RemoveButton.Enabled);
    }

    [Fact]
    public void RemoveAsksForTheSelectedServer()
    {
        var window = Window("da0.kru.com:2610");
        var asked = new List<ServerEntry>();
        window.RemoveRequested += asked.Add;

        LeftClick(window.RemoveButton!);

        Assert.Same(Kru, Assert.Single(asked));
        Assert.True(window.Visible);
    }

    [Fact]
    public void AddAsksTheScreenForTheForm()
    {
        var window = Window();
        var asked = 0;
        window.AddRequested += () => asked++;

        LeftClick(window.AddButton!);

        Assert.Equal(1, asked);
    }

    //the Servers view closes with no event: the connection stays
    [Fact]
    public void EscapeAndCancelCloseQuietly()
    {
        var window = Window();
        var events = 0;
        window.Cancelled += () => events++;
        window.ServerChosen += _ => events++;

        window.OnKeyDown(new KeyDownEvent { Key = Keys.Escape });
        Assert.False(window.Visible);

        window.ShowServers([Kru, Qa], CURRENT);
        LeftClick(window.CancelButton);

        Assert.False(window.Visible);
        Assert.Equal(0, events);
    }

    [Fact]
    public void TheWorldsViewHasOnlyCancel()
    {
        var worlds = new ServerSelectControl();

        Assert.Null(worlds.AddButton);
        Assert.Null(worlds.RemoveButton);
        Assert.Null(worlds.ConnectButton);
    }
}

/// <summary>BRIG-218: the rules of the Add Server form, and the save of a new server.</summary>
[Collection("FontEngine")]
public class AddServerFormTests
{
    public AddServerFormTests() => FontEngine.Initialize(0);

    [Theory]
    [InlineData(" Local ", "127.0.0.1", "2611", "Local", "127.0.0.1", 2611)]
    [InlineData("", "qa.hybrasyl.com", "", null, "qa.hybrasyl.com", LauncherConfig.DEFAULT_PORT)]
    [InlineData("  ", " da0.kru.com ", " 2610 ", null, "da0.kru.com", 2610)]
    [InlineData("v6", "::1", "2610", "v6", "::1", 2610)]
    public void AValidEntryReadsAsAServer(string name, string host, string port, string? expectedName, string expectedHost, int expectedPort)
    {
        Assert.True(AddServerFormControl.TryRead(name, host, port, out var server, out var error));
        Assert.Equal(string.Empty, error);
        Assert.Equal(expectedName, server.Name);
        Assert.Equal(expectedHost, server.Host);
        Assert.Equal(expectedPort, server.Port);
    }

    [Theory]
    [InlineData("", "", AddServerFormControl.NO_HOST)]
    [InlineData("", "   ", AddServerFormControl.NO_HOST)]
    [InlineData("bad host", "", AddServerFormControl.BAD_HOST)]
    [InlineData("host:2610", "", AddServerFormControl.BAD_HOST)]
    [InlineData("qa.hybrasyl.com", "0", AddServerFormControl.BAD_PORT)]
    [InlineData("qa.hybrasyl.com", "65536", AddServerFormControl.BAD_PORT)]
    [InlineData("qa.hybrasyl.com", "port", AddServerFormControl.BAD_PORT)]
    public void AWrongEntryGivesItsError(string host, string port, string expected)
    {
        Assert.False(AddServerFormControl.TryRead("name", host, port, out _, out var error));
        Assert.Equal(expected, error);
    }

    [Fact]
    public void EveryChildHasAUniqueName()
    {
        var form = new AddServerFormControl();

        Assert.Equal("addserver", form.Name);
        UiAssert.NamedTree(form);
    }

    [Fact]
    public void TheFormReadsItsFields()
    {
        var form = new AddServerFormControl();
        form.Show();
        form.HostField.Text = "qa.hybrasyl.com";
        form.PortField.Text = "2612";

        Assert.True(form.TryRead(out var server, out _));
        Assert.Equal("qa.hybrasyl.com:2612", server.Key);
    }
}

/// <summary>BRIG-218: the Servers window adds a server with no change to the saved selection.</summary>
[Collection("SettingsFiles")]
public class LauncherConfigAddServerTests
{
    [Fact]
    public void AddServerKeepsTheSelection_AndReturnsASavedServerInAnyCase()
    {
        var saved = LauncherConfig.Servers.ToList();
        var selected = LauncherConfig.SelectedServer;

        try
        {
            LauncherConfig.Servers.Clear();
            LauncherConfig.Servers.Add(new ServerEntry { Host = "da0.kru.com", Port = 2610 });
            LauncherConfig.SelectedServer = "da0.kru.com:2610";

            var added = LauncherConfig.AddServer("qa.hybrasyl.com", 2610, " QA ");

            Assert.Equal("QA", added.Name);
            Assert.Equal(2, LauncherConfig.Servers.Count);
            Assert.Equal("da0.kru.com:2610", LauncherConfig.SelectedServer);

            Assert.Same(added, LauncherConfig.AddServer("QA.HYBRASYL.COM", 2610, "Other"));
            Assert.Equal(2, LauncherConfig.Servers.Count);
        }
        finally
        {
            LauncherConfig.Servers.Clear();
            LauncherConfig.Servers.AddRange(saved);
            LauncherConfig.SelectedServer = selected;
        }
    }
}
