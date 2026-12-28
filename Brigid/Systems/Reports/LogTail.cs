#region
using System.Text;
using Brigid.Data;
using Brigid.Data.Utilities;
using Brigid.Networking;
#endregion

namespace Brigid.Systems.Reports;

/// <summary>The end of <c>notice-debug.log</c>, for a report.</summary>
internal static class LogTail
{
    internal const int LINES = 100;

    //a line of the log is about 70 characters; an exception message can be as long as it likes
    internal const int LINE_MAX = 1000;
    internal const int READ_MAX_BYTES = 256 * 1024;

    /// <summary>
    ///     The last <see cref="LINES" /> lines of the log in <paramref name="folder" />, scrubbed, or null when there is no
    ///     log or it cannot be read. The client can write the log during the read.
    /// </summary>
    public static string? Read(string? folder, ScrubFacts scrub)
    {
        if (folder is null)
            return null;

        string? tail = null;
        DataDiagnostics.Try(() => tail = ReadEnd(Path.Combine(folder, NoticeDebugLog.FILE_NAME)), "read the end of the log");

        if (string.IsNullOrWhiteSpace(tail))
            return null;

        //the scrub goes before the cut of a line, because it does not know a part of a name
        return string.Join('\n', ReportScrub.Scrub(tail, scrub).Split('\n').Select(line => TextCut.To(line, LINE_MAX)));
    }

    private static string ReadEnd(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var start = Math.Max(0, file.Length - READ_MAX_BYTES);
        file.Seek(start, SeekOrigin.Begin);

        using var reader = new StreamReader(file, Encoding.UTF8);
        var lines = reader.ReadToEnd().ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');

        //a read from the middle of the file starts in the middle of a line
        var whole = (start > 0) && (lines.Length > 1) ? lines[1..] : lines;

        return string.Join('\n', whole.TakeLast(LINES));
    }
}
