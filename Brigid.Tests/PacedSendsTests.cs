#region
using Brigid.Networking;
using Chaos.DarkAges.Definitions;
using DALib.Networking.Wire;
using Xunit;
using Cli = DALib.Networking.Packets.Client;
#endregion

namespace Brigid.Tests;

/// <summary>
///     The NPC replies that wait for their turn (<see cref="PacedSends" />): Hybrasyl drops a menu reply that comes sooner
///     than 200 ms after the last one, and a dialogue reply sooner than 100 ms, so a reply of each kind waits for its gap.
/// </summary>
public class PacedSendsTests
{
    private const int WORLD = 1;

    private readonly List<IClientPacket> Sent = [];
    private long Now = 1000;

    private PacedSends NewPaced() => new(Sent.Add, () => Now);

    private static Cli.NpcMainMenuSelectPacket Menu(ushort pursuit) => new() { ObjectType = 1, ObjectId = 7, PursuitId = pursuit };

    private static Cli.DialogNavigationPacket Dialog(ushort index) => new() { ObjectType = 1, ObjectId = 7, PursuitId = 1, PursuitIndex = index };

    [Fact]
    public void AMenuReplyWaitsForItsGapAfterTheLastOne()
    {
        var paced = NewPaced();

        paced.Send(PacedKind.Menu, Menu(1), WORLD);
        paced.Send(PacedKind.Menu, Menu(2), WORLD);

        Assert.Single(Sent);
        Assert.Equal(1, paced.Count);

        Now += PacedSends.MENU_GAP_MS - 1;
        paced.Flush(WORLD);

        Assert.Single(Sent);

        Now += 1;
        paced.Flush(WORLD);

        Assert.Equal(2, Sent.Count);
        Assert.Equal(0, paced.Count);
    }

    //the replies go in their order: a dialogue reply after a waiting menu reply waits for it
    [Fact]
    public void TheRepliesGoInTheirOrder()
    {
        var paced = NewPaced();
        var first = Menu(1);
        var second = Menu(2);
        var dialog = Dialog(3);

        paced.Send(PacedKind.Menu, first, WORLD);
        paced.Send(PacedKind.Menu, second, WORLD);
        paced.Send(PacedKind.Dialog, dialog, WORLD);

        Assert.Equal([first], Sent);

        Now += PacedSends.MENU_GAP_MS;
        paced.Flush(WORLD);

        Assert.Equal([first, second, dialog], Sent);
    }

    [Fact]
    public void EachKindHasItsOwnGap()
    {
        var paced = NewPaced();

        paced.Send(PacedKind.Menu, Menu(1), WORLD);
        paced.Send(PacedKind.Dialog, Dialog(1), WORLD);
        paced.Send(PacedKind.Dialog, Dialog(2), WORLD);

        Assert.Equal(2, Sent.Count);

        Now += PacedSends.DIALOG_GAP_MS;
        paced.Flush(WORLD);

        Assert.Equal(3, Sent.Count);
    }

    //a reply of a world entry that ended does not go into the next one
    [Fact]
    public void RepliesOfAnEarlierWorldEntryDoNotGo()
    {
        var paced = NewPaced();
        paced.Send(PacedKind.Menu, Menu(1), WORLD);
        paced.Send(PacedKind.Menu, Menu(2), WORLD);

        Now += PacedSends.MENU_GAP_MS;
        paced.Flush(WORLD + 1);

        Assert.Single(Sent);
        Assert.Equal(0, paced.Count);
    }

    //a click on an entity waits behind the replies, so a dialogue close that waits does not close the dialogue that the
    //click opens; with nothing waiting it goes at once
    [Fact]
    public void AnOrderedRequestWaitsBehindTheRepliesAndHasNoGap()
    {
        var paced = NewPaced();
        var click = Menu(9);
        paced.Send(PacedKind.Ordered, click, WORLD);
        paced.Send(PacedKind.Dialog, Dialog(1), WORLD);
        paced.Send(PacedKind.Dialog, Dialog(2), WORLD);
        paced.Send(PacedKind.Ordered, click, WORLD);

        Assert.Equal(2, Sent.Count);

        Now += PacedSends.DIALOG_GAP_MS;
        paced.Flush(WORLD);

        Assert.Equal(4, Sent.Count);
        Assert.Same(click, Sent[3]);
    }

    //a pick by slot holds its slot until it goes, so that no move changes the slot first
    [Fact]
    public void AWaitingPickHoldsItsSlotUntilItGoes()
    {
        var paced = NewPaced();
        paced.Send(PacedKind.Menu, Menu(1), WORLD);
        paced.Send(PacedKind.Menu, Menu(2), WORLD, (PanelType.Inventory, 5));

        Assert.True(paced.Holds(PanelType.Inventory, 5));
        Assert.False(paced.Holds(PanelType.Inventory, 6));
        Assert.False(paced.Holds(PanelType.SkillBook, 5));

        Now += PacedSends.MENU_GAP_MS;
        paced.Flush(WORLD);

        Assert.False(paced.Holds(PanelType.Inventory, 5));
    }
}
