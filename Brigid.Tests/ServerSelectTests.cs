#region
using System.Net;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.LobbyLogin;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Screens;
using DALib.Networking.Packets.Server;
using Microsoft.Xna.Framework.Input;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-217: the lobby server list is a themed primitive modal made with no game data. It has a row for each server
///     with the name and the description, fits its height to the rows up to a cap, and selects the first server. A click
///     on a row or Enter picks the server; Up and Down move the selection; Cancel and Escape cancel; a hide by the screen
///     is quiet.
/// </summary>
[Collection("FontEngine")]
public class ServerSelectTests
{
    public ServerSelectTests() => FontEngine.Initialize(0);

    private static ServerEntry Server(byte id, string name) => new() { Id = id, Name = name, IpAddress = IPAddress.Loopback, Port = 2610 };

    private static ServerSelectControl ListOf(params ServerEntry[] servers)
    {
        var list = new ServerSelectControl();
        list.SetServers(servers);
        list.Show();
        list.List.BindRowsNow();

        return list;
    }

    private static ServerSelectControl.ServerRow Row(ServerSelectControl list, int index)
        => list.List.FindChild<ServerSelectControl.ServerRow>($"row{index}")!;

    [Fact]
    public void TheListIsAThemedModal()
    {
        var list = new ServerSelectControl();

        Assert.True(list.IsModal);
        Assert.Equal(true, list.UseTheme);
        Assert.False(list.Visible);
    }

    [Fact]
    public void EveryChildHasAUniqueName() => UiAssert.NamedTree(ListOf(Server(1, "Temuair;The main world"), Server(2, "Test;A test world")));

    [Fact]
    public void EachRowShowsTheNameAndTheDescription()
    {
        var list = ListOf(Server(1, "Temuair;The main world"), Server(2, "Test"));

        Assert.Equal("Temuair", Row(list, 0).ServerName);
        Assert.Equal("The main world", Row(list, 0).Description);
        Assert.Equal("Test", Row(list, 1).ServerName);
        Assert.Equal(string.Empty, Row(list, 1).Description);
        Assert.Equal(2, list.List.VisibleRows);
    }

    [Fact]
    public void TheHeightFitsTheRowsUpToTheCap()
    {
        var two = ListOf(Server(1, "A"), Server(2, "B"));
        var three = ListOf(Server(1, "A"), Server(2, "B"), Server(3, "C"));
        var many = ListOf(Enumerable.Range(1, 30).Select(i => Server((byte)i, $"S{i}")).ToArray());
        var cap = ListOf(Enumerable.Range(1, ServerSelectControl.MAX_ROWS).Select(i => Server((byte)i, $"S{i}")).ToArray());

        Assert.Equal(ServerSelectControl.ROW_H, three.Height - two.Height);
        Assert.Equal(cap.Height, many.Height);
        Assert.Equal(ServerSelectControl.MAX_ROWS, many.List.VisibleRows);
        Assert.True(many.Height <= 480);
    }

    [Fact]
    public void TheFirstServerIsSelected()
    {
        var list = ListOf(Server(1, "A"), Server(2, "B"));

        Assert.Equal(0, list.SelectedIndex);
        Assert.True(Row(list, 0).IsSelected);
        Assert.False(Row(list, 1).IsSelected);
    }

    [Fact]
    public void AClickOnARowPicksItsServer()
    {
        var list = ListOf(Server(4, "A"), Server(7, "B"));
        byte? picked = null;
        list.OnServerSelected += id => picked = id;

        Row(list, 1).OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.Equal((byte)7, picked);
        Assert.False(list.Visible);
    }

    [Fact]
    public void ARightClickPicksNothing()
    {
        var list = ListOf(Server(4, "A"), Server(7, "B"));
        var picked = 0;
        list.OnServerSelected += _ => picked++;

        Row(list, 1).OnClick(new ClickEvent { Button = MouseButton.Right });

        Assert.Equal(0, picked);
        Assert.True(list.Visible);
    }

    [Fact]
    public void UpAndDownMoveTheSelectionAndEnterPicksIt()
    {
        var list = ListOf(Server(4, "A"), Server(7, "B"), Server(9, "C"));
        byte? picked = null;
        list.OnServerSelected += id => picked = id;

        list.OnKeyDown(new KeyDownEvent { Key = Keys.Down });
        list.OnKeyDown(new KeyDownEvent { Key = Keys.Down });
        list.OnKeyDown(new KeyDownEvent { Key = Keys.Down });
        Assert.Equal(2, list.SelectedIndex);

        list.OnKeyDown(new KeyDownEvent { Key = Keys.Up });
        Assert.Equal(1, list.SelectedIndex);

        list.OnKeyDown(new KeyDownEvent { Key = Keys.Enter });

        Assert.Equal((byte)7, picked);
        Assert.False(list.Visible);
    }

    //a long list scrolls with the key selection, and Enter picks the server past the rows that showed first
    [Fact]
    public void TheKeySelectionScrollsALongList()
    {
        var list = ListOf(Enumerable.Range(1, 30).Select(i => Server((byte)i, $"S{i}")).ToArray());
        byte? picked = null;
        list.OnServerSelected += id => picked = id;

        for (var i = 0; i < 12; i++)
            list.OnKeyDown(new KeyDownEvent { Key = Keys.Down });

        list.List.BindRowsNow();
        var selected = Enumerable.Range(0, list.List.VisibleRows).Select(i => Row(list, i)).Single(row => row.IsSelected);

        Assert.Equal("S13", selected.ServerName);

        list.OnKeyDown(new KeyDownEvent { Key = Keys.Enter });

        Assert.Equal((byte)13, picked);
    }

    [Fact]
    public void TheSelectedNameTakesTheSelectedTextColour()
    {
        var list = ListOf(Server(4, "A"), Server(7, "B"));

        Assert.Equal(DialogPalette.ForRole(ThemeRoles.TextSelected), Row(list, 0).FindChild<UILabel>("name")!.ForegroundColor);
        Assert.Equal(DialogPalette.ForRole(ThemeRoles.Text), Row(list, 1).FindChild<UILabel>("name")!.ForegroundColor);
        Assert.NotEqual(DialogPalette.ForRole(ThemeRoles.Text), DialogPalette.ForRole(ThemeRoles.TextSelected));
    }

    //Alt+Enter changes the window size: the list picks nothing and lets the key go on to the lobby root
    [Fact]
    public void AltEnterPicksNothingAndGoesOn()
    {
        var list = ListOf(Server(4, "A"), Server(7, "B"));
        var picked = 0;
        list.OnServerSelected += _ => picked++;
        var e = new KeyDownEvent { Key = Keys.Enter, Modifiers = KeyModifiers.Alt };

        list.OnKeyDown(e);

        Assert.Equal(0, picked);
        Assert.True(list.Visible);
        Assert.False(e.Handled);
    }

    [Fact]
    public void EscapeAndCancelCancel()
    {
        var list = ListOf(Server(4, "A"), Server(7, "B"));
        var cancelled = 0;
        var picked = 0;
        list.Cancelled += () => cancelled++;
        list.OnServerSelected += _ => picked++;

        var e = new KeyDownEvent { Key = Keys.Escape };
        list.OnKeyDown(e);

        Assert.True(e.Handled);
        Assert.False(list.Visible);
        Assert.Equal(1, cancelled);

        list.Show();
        list.CancelButton.OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.False(list.Visible);
        Assert.Equal(2, cancelled);
        Assert.Equal(0, picked);
    }

    //hold the mouse on server B, press Enter for A, then release: both picks went out, and the client took B's name
    [Fact]
    public void AHiddenListPicksNothing()
    {
        var list = ListOf(Server(4, "A"), Server(7, "B"));
        List<byte> picked = [];
        list.OnServerSelected += picked.Add;

        list.OnKeyDown(new KeyDownEvent { Key = Keys.Enter });
        Row(list, 1).OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.Equal([4], picked);
    }

    //the list waits for another panel that shows on the control stack, and does not take its keys and clicks
    [Fact]
    public void TheListWaitsForAnotherPanelThatShows()
    {
        var list = new ServerSelectControl();
        var form = new UIPanel { Visible = true };

        Assert.True(LobbyLoginScreen.MustListWait(form, list));
        Assert.False(LobbyLoginScreen.MustListWait(list, list));
        Assert.False(LobbyLoginScreen.MustListWait(null, list));

        form.Visible = false;
        Assert.False(LobbyLoginScreen.MustListWait(form, list));
    }

    //the test list opens only from the debug overlay
    [Fact]
    public void CtrlLOpensTheTestListOnlyWithTheDebugOverlay()
    {
        var ctrlL = new KeyDownEvent { Key = Keys.L, Modifiers = KeyModifiers.Ctrl };

        Assert.True(LobbyLoginScreen.OpensTestServerList(ctrlL, true));
        Assert.False(LobbyLoginScreen.OpensTestServerList(ctrlL, false));
        Assert.False(LobbyLoginScreen.OpensTestServerList(new KeyDownEvent { Key = Keys.L }, true));
    }

    //the screen hides the list when the connection goes, which is not a cancel by the player
    [Fact]
    public void AHideByTheScreenIsQuiet()
    {
        var list = ListOf(Server(4, "A"), Server(7, "B"));
        var cancelled = 0;
        list.Cancelled += () => cancelled++;

        list.Hide();

        Assert.False(list.Visible);
        Assert.Equal(0, cancelled);
    }

    //the debug opener (Ctrl+L with the F11 overlay) shows named worlds and enough more that the list scrolls
    [Fact]
    public void TheTestWorldsScrollAndHaveUniqueIds()
    {
        var servers = LobbyLoginScreen.TestServers();
        var list = ListOf(servers.ToArray());

        Assert.True(servers.Count > ServerSelectControl.MAX_ROWS);
        Assert.Equal(servers.Count, servers.Select(server => server.Id).Distinct().Count());
        Assert.Equal("Temuair", Row(list, 0).ServerName);
        Assert.Equal("The main world", Row(list, 0).Description);
    }

    [Fact]
    public void TheListHasNoCloseButton()
    {
        var list = ListOf(Server(4, "A"), Server(7, "B"));

        Assert.False(list.FindChild<TextButton>("close")!.Visible);
        Assert.True(list.CancelButton.Visible);
    }
}
