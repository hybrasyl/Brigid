#region
using Brigid.Networking;
using Chaos.DarkAges.Definitions;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     The compact of the inventory (<see cref="ConnectionManager.CompactInventory" />): its swaps lock the whole inventory
///     until the server answers them, and a compact does not go while a slot of it is held.
/// </summary>
public class CompactInventoryTests
{
    [Fact]
    public void ACompactLocksEverySlotOfTheInventory()
    {
        using var manager = new ConnectionManager();

        Assert.True(manager.TryLockForCompact([(2, 1), (5, 3)]));

        Assert.True(manager.InventoryLocked);
        Assert.True(manager.HoldsSlot(PanelType.Inventory, 40));
    }

    //a second compact names slots that the first one holds
    [Fact]
    public void ACompactDoesNotGoWhileASlotOfItIsHeld()
    {
        using var manager = new ConnectionManager();
        manager.TryLockForCompact([(2, 1)]);

        Assert.False(manager.TryLockForCompact([(8, 7)]));
    }

    [Fact]
    public void NoSwapsLockNothing()
    {
        using var manager = new ConnectionManager();

        Assert.False(manager.TryLockForCompact([]));
        Assert.False(manager.InventoryLocked);
    }
}
