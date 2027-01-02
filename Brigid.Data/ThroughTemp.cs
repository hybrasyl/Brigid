#region
using System.Collections.Concurrent;
using System.Text;
#endregion

namespace Brigid.Data;

/// <summary>
///     The one safe write of a settings file: the text goes to a temporary file beside the target, which then replaces it,
///     so a crash or a write that fails part way (a full disk) keeps the old file. A link keeps its place: the write
///     replaces the file that it names. Each process has its own temporary file, so two clients that save at once do not
///     write one file. A failure is logged through <see cref="DataDiagnostics" />, and the temporary file is deleted.
///     <see cref="GuardedFile" /> saves through it.
/// </summary>
public static class ThroughTemp
{
    /// <summary>The extension of each temporary file of a save.</summary>
    public const string TEMP_EXTENSION = ".tmp";

    /// <summary>The temporary file of this process for <paramref name="target" />.</summary>
    public static string TempPathOf(string target) => $"{target}.{Environment.ProcessId}{TEMP_EXTENSION}";

    /// <summary>
    ///     UTF-8 with no byte order mark. A lone half of a surrogate pair (half an emoji) is written as U+FFFD: the default
    ///     encoder of <see cref="File.WriteAllText(string, string)" /> throws on it, which no caller catches.
    /// </summary>
    public static readonly Encoding FileText = new UTF8Encoding(false);

    /// <summary>Writes <paramref name="text" /> to <paramref name="path" />. Returns false on a failure.</summary>
    public static bool WriteText(string path, string text, string what) => Write(path, temp => File.WriteAllText(temp, text, FileText), what);

    /// <summary>Writes <paramref name="lines" /> to <paramref name="path" />. Returns false on a failure.</summary>
    internal static bool WriteLines(string path, IEnumerable<string> lines, string what)
        => Write(path, temp => File.WriteAllLines(temp, lines, FileText), what);

    /// <summary>
    ///     Writes <paramref name="path" /> through <paramref name="write" />, which writes the temporary file that it gets.
    ///     Returns false on a failure.
    /// </summary>
    public static bool Write(string path, Action<string> write, string what) => Write(path, write, Replace, what);

    internal static void Replace(string temp, string target) => File.Move(temp, target, overwrite: true);

    internal static void MoveIfMissing(string temp, string target)
    {
        //a file that is there does not go away, so the move is not tried again
        if (File.Exists(target))
            throw new FileInTheWayException(target);

        File.Move(temp, target);
    }

    private sealed class FileInTheWayException(string target) : IOException($"{Path.GetFileName(target)} is there already");

    /// <param name="path">The file to write.</param>
    /// <param name="write">Writes the temporary file that it gets.</param>
    /// <param name="move">
    ///     Moves the temporary file over the target. A move of a legacy file gives a move that does not replace a file
    ///     (<see cref="MoveIfMissing" />); the tests give a move that fails for a moment.
    /// </param>
    /// <param name="what">The write, for the log.</param>
    internal static bool Write(string path, Action<string> write, Action<string, string> move, string what)
    {
        string? temp = null;

        if (DataDiagnostics.TryWrite(
                () =>
                {
                    var target = FileLinks.Behind(path);
                    temp = TempPathOf(target);

                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(target))!);
                    write(temp);
                    MoveOver(temp, target, move);
                }, what))
        {
            if (Swept.TryAdd(Path.GetFullPath(temp!), 0))
                DeleteStaleTemps(temp!, what);

            return true;
        }

        if (temp is { } written)
            DataDiagnostics.Try(() => File.Delete(written), $"{what} (delete {Path.GetFileName(written)})");

        return false;
    }

    /// <summary>The tries of the move over the file, which a virus scanner or a search indexer can hold for a moment.</summary>
    internal const int MOVE_TRIES = 3;

    private const int MOVE_RETRY_MS = 50;

    //a program that opens the new file just after the write (a virus scanner, the search indexer) makes the move fail
    //for a moment; the last failure goes on to the caller
    internal static void MoveOver(string temp, string target, Action<string, string> move)
    {
        for (var tries = 1; ; tries++)
            try
            {
                move(temp, target);

                return;
            } catch (Exception ex) when ((ex is (IOException and not FileInTheWayException) or UnauthorizedAccessException) && (tries < MOVE_TRIES))
            {
                Thread.Sleep(MOVE_RETRY_MS);
            }
    }

    //a temporary file that is older than this is not the save of another client that runs now
    private static readonly TimeSpan STALE_AGE = TimeSpan.FromMinutes(1);

    //the targets whose old temporary files this process deleted, keyed by the temporary file of this process
    private static readonly ConcurrentDictionary<string, byte> Swept = new(StringComparer.Ordinal);

    //a process that stopped during a save (a crash, a kill) left its temporary file, and each process has its own name, so
    //the files add up. The first good save of a file in a session deletes the old temporary files of that file
    private static void DeleteStaleTemps(string temp, string what)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(temp))!;
        var name = Path.GetFileName(temp)[..^$".{Environment.ProcessId}{TEMP_EXTENSION}".Length];
        var cutoff = DateTime.UtcNow - STALE_AGE;

        DataDiagnostics.Try(
            () =>
            {
                foreach (var file in new DirectoryInfo(folder).EnumerateFiles($"{name}.*"))
                    if (IsTempOf(name, file.Name) && (file.LastWriteTimeUtc < cutoff))
                        file.Delete();
            },
            $"{what} (delete old temporary files)");
    }

    /// <summary>
    ///     True when <paramref name="candidate" /> is a temporary file of a save of <paramref name="name" />:
    ///     <c>&lt;name&gt;.&lt;process id&gt;.tmp</c>, or <c>&lt;name&gt;.tmp</c> of the earlier versions. Internal for the tests.
    /// </summary>
    internal static bool IsTempOf(string name, string candidate)
    {
        var prefix = $"{name}.";

        if (!candidate.StartsWith(prefix, StringComparison.Ordinal) || !candidate.EndsWith(TEMP_EXTENSION, StringComparison.Ordinal))
            return false;

        if (candidate.Length == prefix.Length + TEMP_EXTENSION.Length - 1)
            return true;

        var id = candidate.AsSpan(prefix.Length, candidate.Length - prefix.Length - TEMP_EXTENSION.Length);

        return (id.Length > 0) && !id.ContainsAnyExceptInRange('0', '9');
    }
}
