#region
using Brigid.Networking;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     The inventory slots of the swaps that the server has not answered (<see cref="InventorySwaps" />). After a compact
///     sent 2 to 1 and 5 to 2, a use of a slot that the client showed acted on the server's new item of that slot.
/// </summary>
public class InventorySwapsTests
{
    private long Now;

    [Fact]
    public void ASwapHoldsBothSlotsAndNoOther()
    {
        var swaps = new InventorySwaps(() => Now);

        swaps.Sent(2, 5);

        Assert.True(swaps.Holds(2));
        Assert.True(swaps.Holds(5));
        Assert.False(swaps.Holds(1));
    }

    //on Hybrasyl a dead player's compact is refused, and no update comes: after the lock ends, a later update of one of
    //its slots does not lock every slot again
    [Fact]
    public void AnUpdateAfterTheLockOfARefusedBatchEndedDoesNotLockAgain()
    {
        var swaps = new InventorySwaps(() => Now);
        swaps.SentBatch([(2, 1), (5, 2)]);

        Now += InventorySwaps.WAIT_MS;
        swaps.Answered(2);

        Assert.False(swaps.Locked);
        Assert.False(swaps.Holds(7));
    }

    [Fact]
    public void AnUpdateOfASlotEndsItsHold()
    {
        var swaps = new InventorySwaps(() => Now);
        swaps.Sent(2, 5);

        swaps.Answered(5);

        Assert.True(swaps.Holds(2));
        Assert.False(swaps.Holds(5));

        swaps.Answered(2);
        Assert.False(swaps.Holds(2));
    }

    //the server can refuse a swap and send nothing for it
    [Fact]
    public void AHoldEndsAfterTheLongestWait()
    {
        var swaps = new InventorySwaps(() => Now);
        swaps.Sent(2, 5);

        Now += InventorySwaps.WAIT_MS - 1;
        Assert.True(swaps.Holds(2));

        Now += 1;
        Assert.False(swaps.Holds(2));
    }

    [Fact]
    public void ANewSwapOfASlotHoldsItAgainFromItsOwnTime()
    {
        var swaps = new InventorySwaps(() => Now);
        swaps.Sent(2, 5);

        Now += InventorySwaps.WAIT_MS - 1;
        swaps.Sent(5, 7);
        Now += 1;

        Assert.False(swaps.Holds(2));
        Assert.True(swaps.Holds(5));
        Assert.True(swaps.Holds(7));
    }

    //a compact sends its swaps together: until the server answers them, a slot number names an item that the player does not see there
    [Fact]
    public void ABatchLocksEverySlot()
    {
        var swaps = new InventorySwaps(() => Now);

        swaps.SentBatch([(2, 1), (5, 2)]);

        Assert.True(swaps.Locked);
        Assert.True(swaps.Holds(1));
        Assert.True(swaps.Holds(40));
    }

    //2 to 1, then 3 to 2: the server sends two updates of slot 2, and the lock waits for both
    [Fact]
    public void TheLockEndsWhenEachSlotHasAnUpdateForEachSwapThatNamesIt()
    {
        var swaps = new InventorySwaps(() => Now);
        swaps.SentBatch([(2, 1), (3, 2)]);

        swaps.Answered(2);
        swaps.Answered(1);
        swaps.Answered(3);
        Assert.True(swaps.Locked);

        swaps.Answered(2);
        Assert.False(swaps.Locked);
        Assert.False(swaps.Holds(2));
    }

    [Fact]
    public void AnUpdateOfASlotThatTheBatchDoesNotNameDoesNotEndTheLock()
    {
        var swaps = new InventorySwaps(() => Now);
        swaps.SentBatch([(2, 1)]);

        swaps.Answered(7);
        swaps.Answered(1);

        Assert.True(swaps.Locked);
    }

    //the server can refuse a swap and send nothing for it
    [Fact]
    public void TheLockEndsAfterTheLongestWait()
    {
        var swaps = new InventorySwaps(() => Now);
        swaps.SentBatch([(2, 1)]);

        Now += InventorySwaps.WAIT_MS - 1;
        Assert.True(swaps.Locked);

        Now += 1;
        Assert.False(swaps.Locked);
        Assert.False(swaps.Holds(1));
    }

    //a slow server can take more than the wait of one swap to answer every swap of a compact: each update keeps the lock
    [Fact]
    public void EachUpdateOfTheBatchKeepsTheLock()
    {
        var swaps = new InventorySwaps(() => Now);
        swaps.SentBatch([(2, 1), (4, 3)]);

        Now += InventorySwaps.WAIT_MS - 1;
        swaps.Answered(1);
        Now += InventorySwaps.WAIT_MS - 1;

        Assert.True(swaps.Locked);

        Now += 1;
        Assert.False(swaps.Locked);
    }

    //a new world entry: the server answers no swap of the last one
    [Fact]
    public void AClearEndsTheHoldsAndTheLock()
    {
        var swaps = new InventorySwaps(() => Now);
        swaps.Sent(4, 6);
        swaps.SentBatch([(2, 1)]);

        swaps.Clear();

        Assert.False(swaps.Locked);
        Assert.False(swaps.Holds(4));
    }

    [Fact]
    public void ANewBatchReplacesTheUpdatesThatTheOldBatchWaitedFor()
    {
        var swaps = new InventorySwaps(() => Now);
        swaps.SentBatch([(2, 1)]);
        Now += InventorySwaps.WAIT_MS;

        swaps.SentBatch([(9, 8)]);
        swaps.Answered(9);
        swaps.Answered(8);

        Assert.False(swaps.Locked);
    }
}
