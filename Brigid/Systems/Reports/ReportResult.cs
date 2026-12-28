namespace Brigid.Systems.Reports;

/// <summary>What became of a send.</summary>
internal enum ReportOutcome
{
    /// <summary>The server has the report. <see cref="ReportResult.Reference" /> names it.</summary>
    Stored,

    /// <summary>The server takes no more reports now. <see cref="ReportResult.RetryAfter" /> can say when it does.</summary>
    TooMany,

    /// <summary>
    ///     The server answered and did not take the report: the report is not valid, the client is denied, or there is no
    ///     report address there. The same send does not help.
    /// </summary>
    Refused,

    /// <summary>No answer of the report server came: no connection, the time limit, or an answer of something else.</summary>
    Unreachable
}

internal readonly record struct ReportResult(ReportOutcome Outcome, string? Reference = null, TimeSpan? RetryAfter = null);
