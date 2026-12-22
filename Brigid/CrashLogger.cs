using Brigid.Networking;

namespace Brigid;

/// <summary>
///     Captures unhandled exceptions from both managed code and the task scheduler and writes them to a per-crash file
///     under <c>crashLogs/</c> in the folder of <c>notice-debug.log</c> (<see cref="NoticeDebugLog.Folder" />), or to
///     stderr when the log has no folder. Install this before any other code runs.
/// </summary>
internal static class CrashLogger
{
    internal const string LOG_DIR = "crashLogs";

    public static void Install()
    {
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        => WriteLog("UnhandledException", e.ExceptionObject as Exception, e.IsTerminating);

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        WriteLog("UnobservedTaskException", e.Exception, false);
        e.SetObserved();
    }

    private static void WriteLog(string source, Exception? exception, bool isTerminating)
    {
        try
        {
            if (NoticeDebugLog.Folder is not { } folder)
            {
                Console.Error.WriteLine($"[{DateTime.Now:O}] {source} (IsTerminating: {isTerminating}): {exception}");

                return;
            }

            var dir = Path.Combine(folder, LOG_DIR);
            Directory.CreateDirectory(dir);

            //yyyy-MM-dd_HH-mm-ss avoids the colon characters that are illegal in Windows filenames
            var timestamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
            var path = Path.Combine(dir, $"crashLog{timestamp}.log");

            using var writer = new StreamWriter(path, true);
            writer.WriteLine($"[{DateTime.Now:O}] {source} (IsTerminating: {isTerminating})");
            writer.WriteLine($"OS: {Environment.OSVersion}");
            writer.WriteLine($"Runtime: {Environment.Version}");
            writer.WriteLine();
            writer.WriteLine(exception?.ToString() ?? "(no exception details available)");
        } catch
        {
            //don't throw to avoid infinite recursion
        }
    }
}