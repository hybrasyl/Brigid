using Brigid.Data;
using Brigid.Networking;

namespace Brigid;

/// <summary>
///     The folders that <see cref="LogFolder.Choose" /> picks from. <paramref name="MakeTempFolder" /> makes a new folder
///     of this user in <paramref name="TempPath" />, the temporary folder, and gives its path, or null when it cannot; the
///     choice calls it only when the other folders cannot take the log.
/// </summary>
internal readonly record struct LogFolderPlaces(string BaseDirectory, string AppRoot, string TempPath, Func<string?> MakeTempFolder, bool AppRootOverridden);

/// <summary>The folder of the logs, or null for stdout only, and the problem to write in the log, or null.</summary>
internal readonly record struct LogFolderChoice(string? Folder, string? Problem);

/// <summary>
///     The folder of <c>notice-debug.log</c> and the crash logs (BRIG-88). The logs go beside the executable, as dev builds
///     and the portable zip and tarball expect. An installed build cannot write there (<c>/opt/brigid</c>, the AppImage
///     mount, Program Files), and a write in a macOS <c>.app</c> breaks its signature, so there the logs go to the app
///     folder.
/// </summary>
internal static class LogFolder
{
    private const string DEBUG_LOG_ARGUMENT = "--debug-log";

    /// <summary>
    ///     The first folder that is not in a macOS app bundle and where <paramref name="tryStartLog" /> starts the log: the
    ///     folder beside the executable, then the app folder, then a new folder of this user in the temporary folder, so
    ///     that no other user can read the log or block it. <c>--debug-log</c> (in any case) and <c>BRIGID_APP_ROOT</c>,
    ///     which gives a temporary app folder its own logs, start at the app folder. When no folder can take the log, the
    ///     log goes to stdout only, and the problem names the folders tried.
    /// </summary>
    public static LogFolderChoice Choose(LogFolderPlaces places, IEnumerable<string> args, Func<string, bool> tryStartLog)
    {
        var appFolderAsked = places.AppRootOverridden
                             || args.Any(arg => arg.Equals(DEBUG_LOG_ARGUMENT, StringComparison.OrdinalIgnoreCase));

        if (!appFolderAsked && TakesLog(places.BaseDirectory, tryStartLog))
            return new LogFolderChoice(places.BaseDirectory, null);

        if (TakesLog(places.AppRoot, tryStartLog))
            return new LogFolderChoice(places.AppRoot, null);

        var tried = appFolderAsked ? places.AppRoot : $"{places.BaseDirectory} or {places.AppRoot}";

        //a new folder in a bundle breaks its signature too
        var temp = IsInAppBundle(places.TempPath) ? null : places.MakeTempFolder();

        if (temp is not null && tryStartLog(temp))
            return new LogFolderChoice(temp, $"could not write the log in {tried}");

        return new LogFolderChoice(null, $"could not write the log in {tried} or {temp ?? places.TempPath}; the log goes to stdout only");
    }

    //the bundle check goes first: tryStartLog writes in the folder, and a write in a bundle breaks its signature
    private static bool TakesLog(string folder, Func<string, bool> tryStartLog) => !IsInAppBundle(folder) && tryStartLog(folder);

    /// <summary>
    ///     Starts an empty log in <paramref name="folder" />, which it makes. False when the log or a crash log cannot be
    ///     written there, or when the log cannot be emptied: a player attaches the log to a public bug report, so it holds
    ///     the lines of one start only. The write has the share of <see cref="File.AppendAllText(string, string?)" />, so a
    ///     log that another program holds for a write fails here too.
    /// </summary>
    internal static bool TryStartLog(string folder)
        => DataDiagnostics.TryWrite(
            () =>
            {
                Directory.CreateDirectory(folder);

                //first, because an old log can be what fills the disk
                File.WriteAllText(Path.Combine(folder, NoticeDebugLog.FILE_NAME), string.Empty);

                var crashLogs = Path.Combine(folder, CrashLogger.LOG_DIR);

                using var entry = new FileStream(
                    Path.Combine(Directory.Exists(crashLogs) ? crashLogs : folder, $"{NoticeDebugLog.FILE_NAME}.{Environment.ProcessId}.probe"),
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    1,
                    FileOptions.DeleteOnClose);

                //a full disk can take an empty file
                entry.WriteByte(0);
            },
            "start the log");

    /// <summary>
    ///     The log of another start beside the executable while this log is in <paramref name="folder" />, or null. The new
    ///     log names it, so that a player does not attach it in place of the new one. <see cref="TryStartLog" /> empties the
    ///     log that it starts, so before the first line of this start an empty log is this one, also when the two folders
    ///     are one folder under two names.
    /// </summary>
    internal static string? OldLogBesideTheExecutable(string baseDirectory, string? folder)
    {
        //a second client that runs from this folder writes in the same log, so this log can have a line already
        if (folder == baseDirectory)
            return null;

        var log = new FileInfo(Path.Combine(baseDirectory, NoticeDebugLog.FILE_NAME));

        return log is { Exists: true, Length: > 0 } ? log.FullName : null;
    }

    /// <summary>
    ///     A new folder in the temporary folder that only this user can open (<see cref="Directory.CreateTempSubdirectory" />
    ///     makes it with mode 700 on Unix), or null when it cannot be made.
    /// </summary>
    internal static string? MakeTempFolder()
    {
        string? folder = null;
        DataDiagnostics.Try(() => folder = Directory.CreateTempSubdirectory("brigid-").FullName, "make a temporary log folder");

        return folder;
    }

    /// <summary>True when <paramref name="folder" /> is in the <c>Contents</c> folder of a <c>.app</c> bundle.</summary>
    internal static bool IsInAppBundle(string folder)
    {
        var names = folder.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);

        for (var i = 0; i < names.Length - 1; i++)
            if (names[i].EndsWith(".app", StringComparison.OrdinalIgnoreCase)
                && names[i + 1].Equals("Contents", StringComparison.OrdinalIgnoreCase))
                return true;

        return false;
    }
}
