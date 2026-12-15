#region
using Brigid.Networking;
using Brigid.Networking.Definitions;
using Chaos.DarkAges.Definitions;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     The calls of <see cref="ConnectionManager" /> into <see cref="PacedSends" /> and <see cref="InventorySwaps" />, with no
///     socket: the NPC replies wait for their gap, the game loop sends them, a slot reply holds its slot while it waits, and
///     a compact locks the inventory. The rules of the two classes have their own tests; these test that the manager uses
///     them.
/// </summary>
public sealed class ConnectionPacingTests : IDisposable
{
    private const byte NPC_TYPE = 1;
    private const uint NPC = 7;

    private readonly ConnectionManager Manager;
    private long Now = 1000;

    public ConnectionPacingTests()
    {
        Manager = new ConnectionManager(() => Now);
        Manager.SetStateForTests(ConnectionState.World);
    }

    public void Dispose() => Manager.Dispose();

    [Fact]
    public void AMenuReplyWaitsForTheGapAfterTheLastOne()
    {
        Manager.SendMenuResponse(NPC_TYPE, NPC, 0xFF01);
        Manager.SendMenuResponse(NPC_TYPE, NPC, 0xFF02);

        Assert.Equal(1, Manager.PacedCountForTests);
    }

    [Fact]
    public void TheGameLoopSendsAReplyWhenItsGapHasPassed()
    {
        Manager.SendMenuResponse(NPC_TYPE, NPC, 0xFF01);
        Manager.SendMenuResponse(NPC_TYPE, NPC, 0xFF02);

        Now += PacedSends.MENU_GAP_MS;
        Manager.ProcessPackets([]);

        Assert.Equal(0, Manager.PacedCountForTests);
    }

    [Fact]
    public void ADialogueReplyWaitsForTheGapAfterTheLastOne()
    {
        Manager.SendDialogResponse(NPC_TYPE, NPC, 1, 1);
        Manager.SendDialogResponse(NPC_TYPE, NPC, 1, 2);

        Assert.Equal(1, Manager.PacedCountForTests);
    }

    [Fact]
    public void ASlotReplyThatWaitsHoldsItsSlot()
    {
        Manager.SendSlotMenuResponse(NPC_TYPE, NPC, 0xFF23, PanelType.Inventory, 2);
        Manager.SendSlotMenuResponse(NPC_TYPE, NPC, 0xFF23, PanelType.Inventory, 4);

        Assert.True(Manager.HoldsInventorySlot(4));
        Assert.False(Manager.HoldsInventorySlot(5));
    }

    [Fact]
    public void ACompactLocksTheInventory()
    {
        Assert.True(Manager.CompactInventory([(2, 1)]));

        Assert.True(Manager.InventoryLocked);
        Assert.True(Manager.HoldsInventorySlot(9));
    }
}
