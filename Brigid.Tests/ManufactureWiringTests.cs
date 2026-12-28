#region
using System.Net;
using System.Net.Sockets;
using Brigid.Collections;
using Brigid.Networking;
using Brigid.Networking.Definitions;
using DALib.Networking.Crypto;
using DALib.Networking.Packets.Client;
using DALib.Networking.Packets.Server;
using DALib.Networking.Wire;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>BRIG-237: the Manufacture packets reach the state, the first request reaches the server, and the list ends with its map and its server.</summary>
[Collection("WorldState")]
public sealed class ManufactureWiringTests : IDisposable
{
    private const byte NO_SOURCE = 60;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private static readonly PacketCodec Codec = new();

    private readonly ConnectionManager Manager = new();

    public ManufactureWiringTests()
    {
        WorldState.ResetAll();
        WorldState.SubscribeTo(Manager);
        Manager.SetStateForTests(ConnectionState.World);
        Manager.HandlePacket(Map(137));
    }

    public void Dispose()
    {
        Manager.Dispose();
        WorldState.ResetAll();
    }

    private static MapInfoPacket Map(ushort id) => new() { MapId = id, Name = "a room", Width = 30, Height = 20, Flags = default, Checksum = default };

    //through the codec, so the test reads the bytes as the client does
    private void Receive(IServerPacket packet)
    {
        Assert.True(Codec.TryGetServerPacket(Codec.EncodeServer(packet, new CryptoState()), new CryptoState(), out var read, out _));
        Manager.HandlePacket(read!);
    }

    private void OpenList()
    {
        Receive(ManufactureTests.Opening(2, slot: NO_SOURCE));
        Receive(ManufactureTests.Page(0, slot: NO_SOURCE));
        Assert.Equal("Recipe 0", WorldState.Manufacture.Recipe?.Name);
    }

    [Fact]
    public async Task AnOpenSendsTheRequestForTheFirstRecipe()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        Manager.Client.ResetCrypto();
        await Manager.Client.ConnectAsync("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port);
        using var server = await listener.AcceptTcpClientAsync().WaitAsync(Timeout);

        Receive(ManufactureTests.Opening(2, slot: NO_SOURCE));

        var request = Assert.IsType<RequestManufacturePagePacket>(await ReadPacketAsync(server.GetStream()));
        Assert.Equal((9, NO_SOURCE, 0), (request.ManufactureType, request.Slot, request.PageIndex));
    }

    [Fact]
    public void AChangeOfMapEndsTheListAndARefreshDoesNot()
    {
        OpenList();
        Manager.HandlePacket(Map(137));
        Assert.True(WorldState.Manufacture.IsOpen);

        Manager.HandlePacket(Map(200));
        Assert.False(WorldState.Manufacture.IsOpen);
    }

    //the world screen calls it at each update out of the world: a lost connection or a transfer
    [Fact]
    public void LeavingTheServerEndsTheListAndTheExchange()
    {
        OpenList();
        WorldState.Exchange.Start(5, "Ana");
        WorldState.LeaveServer();

        Assert.False(WorldState.Manufacture.IsOpen);
        Assert.False(WorldState.Exchange.IsActive);
    }

    //a transfer can go by between two updates of the world screen, and the new server knows nothing of the list
    [Fact]
    public void AWorldEntryEndsTheListOfTheLastServer()
    {
        OpenList();
        WorldState.Exchange.Start(5, "Ana");
        Manager.ProcessPackets([]);

        Assert.False(WorldState.Manufacture.IsOpen);
        Assert.False(WorldState.Exchange.IsActive);
    }

    [Fact]
    public void ALoginEndsTheList()
    {
        OpenList();
        WorldState.ResetAll();

        Assert.False(WorldState.Manufacture.IsOpen);
    }

    private static async Task<IClientPacket> ReadPacketAsync(Stream stream)
    {
        using var timeout = new CancellationTokenSource(Timeout);
        var buffer = new byte[1024];
        var filled = 0;

        while (true)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(filled), timeout.Token);
            Assert.NotEqual(0, read);
            filled += read;

            if (Codec.TryGetClientPacket(buffer.AsMemory(0, filled), new CryptoState(), out var packet, out _))
                return packet!;
        }
    }
}
