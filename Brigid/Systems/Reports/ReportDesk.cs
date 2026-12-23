#region
using Brigid.Networking;
using Brigid.Utilities;
#endregion

namespace Brigid.Systems.Reports;

/// <summary>What a report does outside the client. A test gives its own.</summary>
internal sealed record ReportEffects(
    Func<Report, Task<ReportResult>> Send,
    Func<string, bool> Copy,
    Func<string, bool> OpenFolder,
    Func<string?> LogFolder)
{
    public static ReportEffects For(ReportSender sender) => new(sender.Send, Clipboard.SetText, FolderOpener.Open, () => NoticeDebugLog.Folder);
}

/// <summary>
///     The reports of one session (BRIG-229), with no UI: the report block, the one send that can wait, and the copy. Use
///     it from the game thread.
/// </summary>
internal sealed class ReportDesk(ReportEffects effects)
{
    private ReportDraft? LastSent;
    private Guid LastId;
    private Task<ReportResult>? Sending;

    /// <summary>True while a send waits for its answer.</summary>
    public bool IsSending => Sending is not null;

    /// <summary>False when the log goes to stdout only: there is no log to add and no folder to open.</summary>
    public bool HasLogFolder => effects.LogFolder() is not null;

    /// <summary>The scrubbed end of the log, or null when it cannot be read.</summary>
    public string? ReadLog(ScrubFacts scrub) => LogTail.Read(effects.LogFolder(), scrub);

    public bool OpenLogFolder() => effects.LogFolder() is { } folder && effects.OpenFolder(folder);

    /// <summary>
    ///     Copies the report for the player to send in another way. The contact is not in it, because the player can paste it
    ///     where other people read it.
    /// </summary>
    public bool Copy(ReportDraft draft)
        => effects.Copy(string.Join("\n\n", new[] { draft.Kind == ReportKind.Bug ? "Bug report" : "Feedback", draft.Title.Trim(), draft.Text.Trim(), draft.Details.Trim() }.Where(part => part.Length > 0)));

    /// <summary>
    ///     Starts a send. False, and nothing goes, while another send waits or when the draft is not complete. A second try
    ///     of the same report keeps its id, so the server stores a report one time when only its answer was lost.
    /// </summary>
    public bool Send(ReportDraft draft)
    {
        if (IsSending || !draft.IsComplete)
            return false;

        if (LastSent?.SaysTheSameAs(draft) != true)
            LastId = Guid.NewGuid();

        LastSent = draft;
        Sending = effects.Send(new Report(LastId, draft));

        return true;
    }

    /// <summary>The result of the send that waits, one time, when it came; else null.</summary>
    /// <remarks>The world screen calls it at each update: a hidden window gets no update, and the player can close it.</remarks>
    public ReportResult? TakeResult()
    {
        if (Sending is not { IsCompleted: true } done)
            return null;

        Sending = null;

        var result = done.IsCompletedSuccessfully ? done.Result : new ReportResult(ReportOutcome.Unreachable);

        //the same words sent again after this are a new report
        if (result.Outcome == ReportOutcome.Stored)
            LastSent = null;

        return result;
    }

    /// <summary>Ends the session at a logout: a send that waits goes on, but its result reaches no one.</summary>
    public void EndSession()
    {
        Sending = null;
        LastSent = null;
    }
}
