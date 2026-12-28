#region
using Brigid.Collections;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.ViewModel;

/// <summary>
///     Authoritative chat and message state: the one chat log, in which each message is one entry with its channel. The
///     chat tabs of the new HUD are filtered views of the log (BRIG-145, BRIG-1), and so are the
///     chat lines and the message history of the retail layouts (<see cref="ShowsInChatPanel" />,
///     <see cref="ShowsInOrangeBar" />).
/// </summary>
public sealed class Chat
{
    //the history of a retail layout and each chat tab are filters on the one log, so talk must not push out their lines soon
    internal const int MAX_ENTRIES = 4000;

    private readonly CircularBuffer<ChatEntry> Log = new(MAX_ENTRIES);
    private long AddedCount;

    /// <summary>The chat log, oldest first. It holds the last <see cref="MAX_ENTRIES" /> entries.</summary>
    public IReadOnlyList<ChatEntry> Entries => Log;

    /// <summary>
    ///     The sequence number of <c>Entries[0]</c>: the entry at index i has the number <c>FirstSequence + i</c>. The
    ///     number of an entry does not change while the cap removes older entries, and a clear does not reset it.
    /// </summary>
    public long FirstSequence => AddedCount - Log.Count;

    /// <summary>The sequence number that the next entry gets.</summary>
    public long NextSequence => AddedCount;

    /// <summary>Adds one message to the log.</summary>
    public void Add(ChatChannel channel, string text, Color color)
    {
        var entry = new ChatEntry(text, color, channel);
        Log.Add(entry);
        AddedCount++;
        EntryAdded?.Invoke(entry);
    }

    /// <summary>Clears the log.</summary>
    public void Clear()
    {
        Log.Clear();
        Cleared?.Invoke();
    }

    /// <summary>Fired when the log is cleared.</summary>
    public event ClearedHandler? Cleared;

    /// <summary>Fired after an entry is added to the log.</summary>
    public event ChatEntryAddedHandler? EntryAdded;

    /// <summary>The number of listeners of <see cref="EntryAdded" /> and <see cref="Cleared" />, for the tests.</summary>
    internal int ListenerCountForTests => (EntryAdded?.GetInvocationList().Length ?? 0) + (Cleared?.GetInvocationList().Length ?? 0);

    /// <summary>True when the chat lines of the retail layouts, and a journal, show the channel: every channel but the system notices.</summary>
    public static bool ShowsInChatPanel(ChatChannel channel) => channel != ChatChannel.System;

    /// <summary>
    ///     True when the orange bar line and the message history of the retail layouts show the channel: the system notices, and the whispers,
    ///     the group and the guild messages and the combat log lines (group messages), which the orange bar repeats.
    /// </summary>
    public static bool ShowsInOrangeBar(ChatChannel channel)
        => channel is ChatChannel.System or ChatChannel.Whisper or ChatChannel.Group or ChatChannel.Guild or ChatChannel.Combat;
}

/// <summary>One message of the chat log: its text, its display colour and its channel.</summary>
public readonly record struct ChatEntry(string Text, Color Color, ChatChannel Channel);
