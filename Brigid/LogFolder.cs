namespace Brigid;

/// <summary>The folders that <see cref="LogFolder.Choose" /> picks from.</summary>
internal readonly record struct LogFolderPlaces(string BaseDirectory, string AppRoot, string TempDirectory, bool AppRootOverridden);

/// <summary>The folder of the logs, and the problem to write in the log, or null.</summary>
internal readonly record struct LogFolderChoice(string Folder, string? Problem);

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
    ///     folder beside the executable, then the app folder, then the temporary folder. <c>--debug-log</c> (in any case)
    ///     and <c>BRIGID_APP_ROOT</c>, which gives a temporary app folder its own logs, start at the app folder. When no
    ///     folder can take the log, the temporary folder stays the choice, and the problem names the folders tried.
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

        return TakesLog(places.TempDirectory, canWrite)
            ? new LogFolderChoice(places.TempDirectory, $"could not write the log in {tried}")
            : new LogFolderChoice(places.TempDirectory, $"could not write the log in {tried} or {places.TempDirectory}");
    }

    private static bool TakesLog(string folder, Func<string, bool> canWrite) => !IsInAppBundle(folder) && canWrite(folder);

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
