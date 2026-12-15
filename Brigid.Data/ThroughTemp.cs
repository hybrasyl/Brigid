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
/// </summary>
public static class ThroughTemp
{
    /// <summary>The temporary file of this process for <paramref name="target" />.</summary>
    public static string TempPathOf(string target) => $"{target}.{Environment.ProcessId}.tmp";

    /// <summary>
    ///     UTF-8 with no byte order mark. A lone half of a surrogate pair (half an emoji) is written as U+FFFD: the default
    ///     encoder of <see cref="File.WriteAllText(string, string)" /> throws on it, which no caller catches.
    /// </summary>
    public static readonly Encoding FileText = new UTF8Encoding(false);

    /// <summary>Writes <paramref name="text" /> to <paramref name="path" />. Returns false on a failure.</summary>
    public static bool WriteText(string path, string text, string what) => Write(path, temp => File.WriteAllText(temp, text, FileText), what);

    /// <summary>Writes <paramref name="lines" /> to <paramref name="path" />. Returns false on a failure.</summary>
    public static bool WriteLines(string path, IEnumerable<string> lines, string what)
        => Write(path, temp => File.WriteAllLines(temp, lines, FileText), what);

    /// <summary>
    ///     Writes <paramref name="path" /> through <paramref name="write" />, which writes the temporary file that it gets.
    ///     Returns false on a failure.
    /// </summary>
    public static bool Write(string path, Action<string> write, string what)
    {
        string? temp = null;

        if (DataDiagnostics.Try(
                () =>
                {
                    var target = FileLinks.Behind(path);
                    temp = TempPathOf(target);

                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(target))!);
                    write(temp);
                    File.Move(temp, target, overwrite: true);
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

    //a temporary file that is older than this is not the save of another client that runs now
    private static readonly TimeSpan STALE_AGE = TimeSpan.FromMinutes(1);

    //the targets whose old temporary files this process deleted, keyed by the temporary file of this process
    private static readonly ConcurrentDictionary<string, byte> Swept = new(StringComparer.Ordinal);

    //a process that stopped during a save (a crash, a kill) left its temporary file, and each process has its own name, so
    //the files add up. The first good save of a file in a session deletes the old temporary files of that file
    private static void DeleteStaleTemps(string temp, string what)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(temp))!;
        var name = Path.GetFileName(temp)[..^$".{Environment.ProcessId}.tmp".Length];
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

        if (!candidate.StartsWith(prefix, StringComparison.Ordinal) || !candidate.EndsWith(".tmp", StringComparison.Ordinal))
            return false;

        if (candidate.Length == prefix.Length + "tmp".Length)
            return true;

        var id = candidate.AsSpan(prefix.Length, candidate.Length - prefix.Length - ".tmp".Length);

        return (id.Length > 0) && !id.ContainsAnyExceptInRange('0', '9');
    }
}
