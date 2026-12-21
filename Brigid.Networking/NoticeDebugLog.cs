namespace Brigid.Networking;

// Temporary diagnostic logger for the Hybrasyl login-notice investigation.
// Writes to notice-debug.log in the app base directory (or the folder that UseFolder gives) and also to stdout.
public static class NoticeDebugLog
{
    public const string FILE_NAME = "notice-debug.log";
    private static readonly Lock WriteLock = new();
    private static string? CurrentFolder = AppContext.BaseDirectory;

    /// <summary>The folder of the log, or null when the log goes to stdout only. The crash logs go in it too.</summary>
    public static string? Folder
    {
        get
        {
            using var scope = WriteLock.EnterScope();

            return CurrentFolder;
        }
    }

    /// <summary>
    ///     Writes the log in <paramref name="folder" /> in place of the app base directory, or to stdout only when it is
    ///     null. <c>Program</c> calls it before the first line with the folder that <c>LogFolder</c> chooses (BRIG-88).
    /// </summary>
    public static void UseFolder(string? folder)
    {
        using var scope = WriteLock.EnterScope();
        CurrentFolder = folder;
    }

    public static void Reset()
    {
        using var scope = WriteLock.EnterScope();

        if (CurrentFolder is { } folder)
            try { File.WriteAllText(Path.Combine(folder, FILE_NAME), string.Empty); } catch { }
    }

    public static void Write(string message)
    {
        var line = $"[{DateTime.Now:HH:mm:ss.fff}] {message}{Environment.NewLine}";

        using var scope = WriteLock.EnterScope();
        Console.Write(line);

        if (CurrentFolder is { } folder)
            try { File.AppendAllText(Path.Combine(folder, FILE_NAME), line); } catch { }
    }
}
