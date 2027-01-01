using Brigid.Collections;
using Brigid.Networking;
using Brigid.Networking.Definitions;
using DALib.Networking.Packets.Server;
using Brigid.Systems.Reports;
using Xunit;

namespace Brigid.Tests;

// BRIG-224: Hybrasyl sends only the slots that hold an item, so a slot that a closed world entry filled showed at the next
// login, also as another character.
[Collection("WorldState")]
public sealed class WorldEntryStateTests : IDisposable
{
    public WorldEntryStateTests() => WorldState.ResetAll();

    public void Dispose() => WorldState.ResetAll();

    [Fact]
    public void Login_EmptiesTheSlotsThatAClosedWorldEntryFilled()
    {
        using var manager = new ConnectionManager();
        WorldState.SubscribeTo(manager);
        var entered = false;
        manager.WorldEntering += () => entered = true;

        //the state left World before the first ProcessPackets that saw it, so no world screen was made
        manager.SetStateForTests(ConnectionState.Disconnected);
        manager.ProcessPackets(
        [
            new AddItemPacket
            {
                Slot = 3, Sprite = 1, Color = 0, Name = "Apple", Stackable = false, Count = 1, MaxDurability = 0, CurrentDurability = 0
            }
        ]);

        Assert.False(entered);
        Assert.Equal("Apple", WorldState.Inventory.GetSlot(3).Name);

        manager.SetStateForTests(ConnectionState.Login);
        manager.Login("Other", "password");

        Assert.Null(WorldState.Inventory.GetSlot(3).Name);
        Assert.Equal("Other", WorldState.PlayerName);
    }

    //a report takes the names of the characters out of the log, which can still have the last one after a login (BRIG-245)
    [Fact]
    public void TheNamesOfTheSession_StayAfterALogin()
    {
        using var manager = new ConnectionManager();
        WorldState.SubscribeTo(manager);

        foreach (var name in (string[]) ["Aoife", "Brannoc"])
        {
            manager.SetStateForTests(ConnectionState.Login);
            manager.Login(name, "password");
        }

        WorldState.ResetAll();

        Assert.Contains("Aoife", WorldState.CharacterNames);
        Assert.Contains("Brannoc", WorldState.CharacterNames);
        Assert.DoesNotContain(string.Empty, WorldState.CharacterNames);

        //the scrub of a report takes each of them out. The account of this computer can have one of these names
        var facts = ScrubFacts.OfThisComputer(null) with { HomeFolder = null, AccountName = null };
        Assert.Equal("<character> and <character>", ReportScrub.Scrub("Aoife and Brannoc", facts));
    }

    //BRIG-224: a board list that came after the board window closed has no session to close, so its boards stayed over
    //the reset, and a board of the same id on the next server showed the first server's name
    [Fact]
    public void ResetAll_ForgetsABoardListWithNoSession()
    {
        WorldState.Board.ShowBoardList([new BoardListEntry(3, "First Server Board")]);

        Assert.False(WorldState.Board.IsSessionOpen);
        Assert.Equal("First Server Board", WorldState.Board.GetBoardName(3));

        WorldState.ResetAll();

        Assert.Null(WorldState.Board.GetBoardName(3));
    }
}
