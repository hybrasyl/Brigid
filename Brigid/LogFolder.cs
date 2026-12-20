using Brigid.Data;
using Brigid.Networking;

namespace Brigid;

/// <summary>
///     The folders that <see cref="LogFolder.Choose" /> picks from. <paramref name="MakeTempFolder" /> makes a new folder
///     of this user in the temporary folder and gives its path, or null when it cannot; the choice calls it only when the
///     other folders cannot take the log.
/// </summary>
internal readonly record struct LogFolderPlaces(string BaseDirectory, string AppRoot, Func<string?> MakeTempFolder, bool AppRootOverridden);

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
    ///     The first folder that is not in a macOS app bundle and where <paramref name="canWrite" /> can write the log: the
    ///     folder beside the executable, then the app folder, then a new folder of this user in the temporary folder, so
    ///     that no other user can read the log or block it. <c>--debug-log</c> (in any case) and <c>BRIGID_APP_ROOT</c>,
    ///     which gives a temporary app folder its own logs, start at the app folder. When no folder can take the log, the
    ///     log goes to stdout only, and the problem names the folders tried.
    /// </summary>
    public static LogFolderChoice Choose(LogFolderPlaces places, IEnumerable<string> args, Func<string, bool> canWrite)
    {
        var appFolderAsked = places.AppRootOverridden
                             || args.Any(arg => arg.Equals(DEBUG_LOG_ARGUMENT, StringComparison.OrdinalIgnoreCase));

        if (!appFolderAsked && TakesLog(places.BaseDirectory, canWrite))
            return new LogFolderChoice(places.BaseDirectory, null);

        if (TakesLog(places.AppRoot, canWrite))
            return new LogFolderChoice(places.AppRoot, null);

        var tried = appFolderAsked ? places.AppRoot : $"{places.BaseDirectory} or {places.AppRoot}";

        var temp = places.MakeTempFolder();

        if (temp is not null && TakesLog(temp, canWrite))
            return new LogFolderChoice(temp, $"could not write the log in {tried}");

        return new LogFolderChoice(null, $"could not write the log in {tried} or {temp ?? "make a temporary folder"}; the log goes to stdout only");
    }

    //the bundle check goes first: the probe of canWrite writes in the folder, and a write in a bundle breaks its signature
    private static bool TakesLog(string folder, Func<string, bool> canWrite) => !IsInAppBundle(folder) && canWrite(folder);

    /// <summary>
    ///     True when the log and the crash logs can be written in <paramref name="folder" />, which it makes. It opens the
    ///     log with the share of <see cref="File.AppendAllText(string, string?)" />, so a log that another program holds
    ///     for a write fails here too, and it makes a new file in the folder, as a crash log is, and deletes it.
    /// </summary>
    internal static bool CanWrite(string folder)
        => DataDiagnostics.Try(
            () =>
            {
                Directory.CreateDirectory(folder);
                using var log = File.Open(Path.Combine(folder, NoticeDebugLog.FILE_NAME), FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read);
                using var entry = new FileStream(
                    Path.Combine(folder, $"{NoticeDebugLog.FILE_NAME}.{Environment.ProcessId}.probe"),
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    1,
                    FileOptions.DeleteOnClose);
            },
            "write the log");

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
