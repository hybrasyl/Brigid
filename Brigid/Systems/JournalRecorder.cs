#region
using Brigid.Data.Repositories;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.ViewModel;
#endregion

namespace Brigid.Systems;

/// <summary>
///     The chat recording of retail's Alt+J (BRIG-155): while it records, each line that the chat panel shows goes to a
///     journal of the character (<see cref="DiaryStore.StartRecording" />), with no color codes. The System lines are not
///     recorded, as on retail. A write that fails stops the recording, and a System line says so. Alt+J and the journal
///     button of focused chat start and stop it; a logout, a change of character and the end of the session stop it.
/// </summary>
internal sealed class JournalRecorder
{
    internal const string STARTED_LINE = "Journal started.";
    internal const string STOPPED_LINE = "Journal stopped.";
    internal const string NOT_STARTED_LINE = "The journal could not be started.";
    internal const string FAILED_LINE = "The journal could not be written, and it stopped.";

    private readonly Chat Chat;
    private JournalRecording? Recording;

    //the character folder of the recording that runs
    private string? Folder;

    public JournalRecorder(Chat chat) => Chat = chat;

    /// <summary>The time that a recording starts; the tests replace it.</summary>
    internal Func<DateTime> Now { get; set; } = () => DateTime.Now;

    //opens the journal of a recording; the tests replace it to make a journal whose writes fail
    internal Func<DiaryStore, DateTime, JournalRecording?> Open { get; set; } = (store, now) => store.StartRecording(now);

    /// <summary>True while a recording writes its journal.</summary>
    public bool IsRecording => Recording is not null;

    /// <summary>The file name of the journal that the recording writes, or null.</summary>
    public string? Journal => Recording?.FileName;

    /// <summary>Raised when a recording starts or stops.</summary>
    public event Action? Changed;

    /// <summary>Starts a recording in a journal of <paramref name="store" />, or stops the recording that runs.</summary>
    public void Toggle(DiaryStore store)
    {
        if (IsRecording)
            Stop();
        else
            Start(store);
    }

    /// <summary>Stops the recording when it writes in a character folder other than <paramref name="folder" /> (a change of character).</summary>
    public void StopIfNotIn(string folder)
    {
        if (IsRecording && !string.Equals(Folder, folder, StringComparison.Ordinal))
            Stop();
    }

    /// <summary>Starts a recording. A System line says that it started, or that the journal could not be written.</summary>
    public void Start(DiaryStore store)
    {
        if (IsRecording)
            return;

        Recording = Open(store, Now());

        if (Recording is null)
        {
            Chat.Add(ChatChannel.System, NOT_STARTED_LINE, TextColors.System);

            return;
        }

        Folder = store.Folder;
        Chat.EntryAdded += OnEntryAdded;
        Chat.Add(ChatChannel.System, STARTED_LINE, TextColors.System);
        Changed?.Invoke();
    }

    /// <summary>Stops the recording, with the end line in the journal. Does nothing when no recording runs.</summary>
    public void Stop()
    {
        if (Recording is not { } recording)
            return;

        Close();
        Chat.Add(ChatChannel.System, recording.Stop() ? STOPPED_LINE : FAILED_LINE, TextColors.System);
        Changed?.Invoke();
    }

    private void Close()
    {
        Chat.EntryAdded -= OnEntryAdded;
        Recording = null;
        Folder = null;
    }

    private void OnEntryAdded(ChatEntry entry)
    {
        if (Recording is not { } recording || !Chat.ShowsInChatPanel(entry.Channel))
            return;

        if (recording.Write(TextRenderer.StripColorCodes(entry.Text)))
            return;

        Close();
        Chat.Add(ChatChannel.System, FAILED_LINE, TextColors.System);
        Changed?.Invoke();
    }
}
