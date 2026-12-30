#region
using System.Net;
using System.Text;
using Brigid.Data.Utilities;
#endregion

namespace Brigid.Systems.Reports;

/// <summary>What the client knows at the time of a report. The map is null before a map loads.</summary>
internal sealed record ReportFacts(string Version, string ServerHost, int ServerPort, string WorldName, ReportPlace? Place);

internal readonly record struct ReportPlace(int MapId, string MapName, int X, int Y);

/// <summary>
///     The block of facts that goes with a report. The player reads and changes it before the send. The log is its last
///     section, under <see cref="LOG_HEADING" />, so that it can go and come back with the text above it kept.
/// </summary>
internal static class ReportBlock
{
    /// <summary>The most bytes of UTF-8 that the server takes.</summary>
    internal const int MAX_BYTES = 32 * 1024;

    internal const string LOG_HEADING = "--- The end of the log ---";

    /// <summary>
    ///     The facts, a line for each, with no log. The map name goes through the scrub, because a map can be named for a
    ///     player.
    /// </summary>
    public static string Of(ReportFacts facts, ScrubFacts scrub)
    {
        var server = IPAddress.TryParse(facts.ServerHost.Trim('[', ']'), out _) ? "<ip>" : facts.ServerHost;
        var place = facts.Place is { } at ? $"{ReportScrub.Scrub(at.MapName, scrub)} ({at.MapId}) at {at.X}, {at.Y}" : "none";

        //one lobby can have more than one world, and the address is the lobby's
        var world = string.IsNullOrWhiteSpace(facts.WorldName) ? string.Empty : $" ({ReportScrub.Scrub(facts.WorldName, scrub)})";

        return $"App: Brigid {facts.Version}\nSystem: {OsFamily}\nServer: {server}:{facts.ServerPort}{world}\nMap: {place}";
    }

    //the family only: a build number says more about the player than about the fault
    private static string OsFamily
        => OperatingSystem.IsWindows() ? "Windows" : OperatingSystem.IsMacOS() ? "macOS" : OperatingSystem.IsLinux() ? "Linux" : "other";

    /// <summary>
    ///     The block with <paramref name="log" /> as its last section, in place of the one that it has, cut to
    ///     <see cref="MAX_BYTES" />, so that the player reads what goes.
    /// </summary>
    public static string WithLog(string block, string log) => Fit(Join(WithoutLog(block), log), MAX_BYTES);

    private static string Join(string top, string log) => top.Length == 0 ? $"{LOG_HEADING}\n{log}" : $"{top}\n\n{LOG_HEADING}\n{log}";

    /// <summary>The text under the log heading, or null when the block has no log section.</summary>
    public static string? LogOf(string block)
    {
        var start = LogStartAt(block);

        return start < 0 ? null : block[start..];
    }

    /// <summary>
    ///     Takes the log section out of <paramref name="block" />, and gives its log for a later <see cref="WithLog" />. The
    ///     text of the player under an unchanged <paramref name="made" /> log stays. Under a changed log, no one can say
    ///     where the log ends, so all of it goes with the log. False when the heading is gone and the log is not there as
    ///     it was made: the log cannot be found.
    /// </summary>
    public static bool TryTakeLog(string block, string made, out string rest, out string log)
    {
        var at = LogStartAt(block);
        var madeAt = at >= 0 ? at : made.Length > 0 ? block.LastIndexOf(made, StringComparison.Ordinal) : -1;
        rest = block;
        log = made;

        if (madeAt < 0)
            return false;

        var top = at >= 0 ? WithoutLog(block) : block[..madeAt].TrimEnd();

        if (!block.AsSpan(madeAt).StartsWith(made, StringComparison.Ordinal))
        {
            log = block[madeAt..];
            rest = top;

            return true;
        }

        var after = block[(madeAt + made.Length)..].Trim('\n');
        rest = after.Length == 0 ? top : top.Length == 0 ? after : $"{top}\n{after}";

        return true;
    }

    /// <summary>The block up to its log section.</summary>
    public static string WithoutLog(string block)
    {
        var heading = HeadingAt(block);

        return heading < 0 ? block : block[..heading].TrimEnd();
    }

    /// <summary>
    ///     The block in <paramref name="maxBytes" /> of UTF-8. The oldest lines of the log go first, because the fault is
    ///     near the end; then the end of the text above it.
    /// </summary>
    public static string Fit(string block, int maxBytes)
    {
        if (Encoding.UTF8.GetByteCount(block) <= maxBytes)
            return block;

        var heading = HeadingAt(block);
        var top = heading < 0 ? block : block[..heading].TrimEnd();

        if (heading >= 0)
        {
            var lines = block[heading..].Split('\n')[1..];
            var room = maxBytes - Encoding.UTF8.GetByteCount(Join(top, string.Empty));
            var first = lines.Length;

            while ((first > 0) && (room >= Encoding.UTF8.GetByteCount(lines[first - 1]) + 1))
                room -= Encoding.UTF8.GetByteCount(lines[--first]) + 1;

            if (first < lines.Length)
                return Join(top, string.Join('\n', lines[first..]));
        }

        return TextCut.ToBytes(top, maxBytes);
    }

    //the start of the text under the heading, or -1 with no heading
    private static int LogStartAt(string block)
    {
        var heading = HeadingAt(block);

        return heading < 0 ? -1 : Math.Min(block.Length, heading + LOG_HEADING.Length + 1);
    }

    //the heading is a line of its own; the same words in a line of the player are not
    private static int HeadingAt(string block)
    {
        for (var at = block.IndexOf(LOG_HEADING, StringComparison.Ordinal); at >= 0; at = block.IndexOf(LOG_HEADING, at + 1, StringComparison.Ordinal))
        {
            var end = at + LOG_HEADING.Length;

            if (((at == 0) || (block[at - 1] == '\n')) && ((end == block.Length) || (block[end] == '\n')))
                return at;
        }

        return -1;
    }
}
