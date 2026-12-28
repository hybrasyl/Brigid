using Brigid.Screens;
using Brigid.Systems.Keybinds;
using Brigid.ViewModel;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace Brigid.Tests;

/// <summary>
///     BRIG-111 item 7: a chat view that compared the count of the log stopped when the ring buffer was full. The
///     views follow the Chat event, so the test pins that the full buffer still raises one event for each message.
///     BRIG-28: the "map did not load" message names the refresh key that the player has.
/// </summary>
public sealed class WorldMessageTests
{
    [Fact]
    public void AFullLogStillRaisesAnEventForEachMessage()
    {
        var chat = new Chat();
        var added = 0;
        chat.EntryAdded += _ => added++;

        for (var i = 0; i < Chat.MAX_ENTRIES + 5; i++)
            chat.Add(ChatChannel.System, $"message {i}", Microsoft.Xna.Framework.Color.Orange);

        Assert.Equal(Chat.MAX_ENTRIES + 5, added);
        Assert.Equal(Chat.MAX_ENTRIES, chat.Entries.Count);
        Assert.Equal($"message {Chat.MAX_ENTRIES + 4}", chat.Entries[^1].Text);
    }

    //a rebound key shows: a message with "F5" written in it fails here
    [Fact]
    public void TheIncompleteMapMessageNamesTheRefreshKeyThatThePlayerHas()
        => Assert.Equal(
            "The map did not load completely. Press F6 to load it again.",
            WorldScreen.IncompleteMapMessage(new KeyChord(Keys.F6)));
}
