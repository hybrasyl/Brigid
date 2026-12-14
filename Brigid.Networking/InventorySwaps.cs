namespace Brigid.Networking;

/// <summary>
///     The inventory slots of the swaps that the server has not answered yet. The server holds the new layout when it
///     gets a swap, and the client shows it only when the slot updates arrive, so until then a slot number of a swap names
///     an item that the player does not see there. <see cref="ConnectionManager" /> sends no request that names a held
///     slot. A slot is held until an update of the slot arrives, or for <see cref="WAIT_MS" /> at most, because the server
///     can refuse a swap and send nothing for it. A batch of swaps (the compact of the Inventory window) locks the whole
///     inventory: every slot is held until each slot of the batch has had one update for each swap that names it, or until
///     no update of the batch has come for <see cref="WAIT_MS" />: a slow server answers a long batch over more than that
///     time, and a refused swap gets no update. The game loop sends and handles the packets, so one thread uses it.
/// </summary>
internal sealed class InventorySwaps(Func<long>? clock = null)
{
    /// <summary>The longest time that a slot is held, or that the inventory stays locked with no update of the batch.</summary>
    public const long WAIT_MS = 2000;

    private readonly Func<long> Clock = clock ?? (() => Environment.TickCount64);
    private readonly Dictionary<byte, long> SentAt = [];
    private readonly Dictionary<byte, int> BatchUpdates = [];
    private long BatchLastUpdate;

    /// <summary>A swap of <paramref name="first" /> and <paramref name="second" /> went to the server.</summary>
    public void Sent(byte first, byte second)
    {
        var now = Clock();
        SentAt[first] = now;
        SentAt[second] = now;
    }

    /// <summary>
    ///     A batch of swaps went to the server: the inventory is locked until the server answers each swap. The server
    ///     sends one update of each slot of a swap, so a slot that two swaps name waits for two updates.
    /// </summary>
    public void SentBatch(IReadOnlyList<(byte From, byte To)> swaps)
    {
        BatchUpdates.Clear();
        BatchLastUpdate = Clock();

        foreach (var (from, to) in swaps)
        {
            BatchUpdates[from] = BatchUpdates.GetValueOrDefault(from) + 1;
            BatchUpdates[to] = BatchUpdates.GetValueOrDefault(to) + 1;
        }
    }

    /// <summary>A new world entry: the server answers no swap of the last one.</summary>
    public void Clear()
    {
        SentAt.Clear();
        BatchUpdates.Clear();
    }

    /// <summary>An update of <paramref name="slot" /> arrived.</summary>
    public void Answered(byte slot)
    {
        SentAt.Remove(slot);

        //a batch whose lock ended (a refused swap gets no update) waits for nothing: a later update of one of its slots
        //does not lock the inventory again
        if (!Locked)
            BatchUpdates.Clear();

        if (!BatchUpdates.TryGetValue(slot, out var waiting))
            return;

        BatchLastUpdate = Clock();

        if (waiting > 1)
            BatchUpdates[slot] = waiting - 1;
        else
            BatchUpdates.Remove(slot);
    }

    /// <summary>True while a batch of swaps waits for its updates: every slot is held.</summary>
    public bool Locked => (BatchUpdates.Count > 0) && (Clock() - BatchLastUpdate < WAIT_MS);

    /// <summary>True while a swap of <paramref name="slot" /> waits for its update, or while the inventory is locked.</summary>
    public bool Holds(byte slot) => Locked || (SentAt.TryGetValue(slot, out var sent) && (Clock() - sent < WAIT_MS));
}
