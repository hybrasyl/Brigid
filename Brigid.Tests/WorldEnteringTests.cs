using System.Diagnostics;
using System.Reflection;
using Brigid.Networking;
using Brigid.Networking.Definitions;
using DALib.Networking.Packets.Server;
using DALib.Networking.Wire;
using Hybrasyl.Protocol.Packets;
using Xunit;

namespace Brigid.Tests;

/// <summary>
///     BRIG-184: the server can send the first world packets before the lobby screen switches to the world screen.
///     <see cref="ConnectionManager.WorldEntering" /> is raised on the game thread the first time
///     <see cref="ConnectionManager.ProcessPackets" /> runs in the world state, before any packet is dispatched, so the
///     lobby switches there. It is raised one time for each hop, and never outside the world state.
/// </summary>
public sealed class WorldEnteringTests
{
    [Fact]
    public void ItIsRaisedOneTimeForEachHopToTheWorld()
    {
        using var manager = new ConnectionManager();
        var raised = 0;
        manager.WorldEntering += () => raised++;
        List<IServerPacket> buffer = [];

        manager.SetStateForTests(ConnectionState.World);
        manager.ProcessPackets(buffer);
        manager.ProcessPackets(buffer);

        Assert.Equal(1, raised);

        //a world transfer: the next hop raises it again
        manager.ResetEntryForHop();
        manager.ProcessPackets(buffer);

        Assert.Equal(2, raised);
    }

    //the lobby switches to the world screen on the event, so the screen exists before the first world packet: a packet in
    //the buffer is handled after the event
    [Fact]
    public void ItIsRaisedBeforeTheFirstPacketIsHandled()
    {
        using var manager = new ConnectionManager();
        List<string> order = [];
        manager.WorldEntering += () => order.Add("entering");
        manager.OnMapInfo += _ => order.Add("map info");
        List<IServerPacket> buffer = [new MapInfoPacket { MapId = 137, Name = "a room", Width = 30, Height = 20, Flags = default, Checksum = default }];

        manager.SetStateForTests(ConnectionState.World);
        manager.ProcessPackets(buffer);

        Assert.Equal(["entering", "map info"], order);
    }

    //the extension packets of the frame are handled after the event too: a drain before it handled them before the world
    //screen existed
    [Fact]
    public void AnExtensionPacketIsHandledAfterTheEvent()
    {
        using var manager = new ConnectionManager();
        List<string> order = [];
        manager.WorldEntering += () => order.Add("entering");
        manager.OnEchoReply += _ => order.Add("echo");
        manager.Client.EnqueueExtensionForTests(new ClientEcho((ulong)Stopwatch.GetTimestamp()));

        manager.SetStateForTests(ConnectionState.World);
        manager.ProcessPackets([]);

        Assert.Equal(["entering", "echo"], order);
    }

    [Theory]
    [InlineData(ConnectionState.Disconnected)]
    [InlineData(ConnectionState.Connecting)]
    [InlineData(ConnectionState.Lobby)]
    [InlineData(ConnectionState.Login)]
    public void ItIsNotRaisedOutsideTheWorld(ConnectionState state)
    {
        using var manager = new ConnectionManager();
        var raised = 0;
        manager.WorldEntering += () => raised++;

        manager.SetStateForTests(state);
        manager.ProcessPackets([]);

        Assert.Equal(0, raised);
    }

    [Fact]
    public void AHopClearsTheMapOfTheLastConnection()
    {
        using var manager = new ConnectionManager();
        typeof(ConnectionManager).GetMethod("HandleMapInfo", BindingFlags.Instance | BindingFlags.NonPublic)!
                                 .Invoke(manager, [new MapInfoPacket { MapId = 137, Name = "a room", Width = 30, Height = 20, Flags = default, Checksum = default }]);
        Assert.NotNull(manager.MapInfo);

        manager.ResetEntryForHop();

        Assert.Null(manager.MapInfo);
    }
}
