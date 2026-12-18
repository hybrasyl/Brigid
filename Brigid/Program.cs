#region
using System.Runtime;
using Brigid;
using Brigid.Data;
using Brigid.Networking;
using Brigid.Systems;
#endregion

//the log is not open yet, so a problem of the choice is written once it is. The folder migration below moves the entries
//that the new folder does not have, so a log written there first does not stop it
var logs = LogFolder.Choose(
    new LogFolderPlaces(AppContext.BaseDirectory, AppPaths.AppRoot, Path.GetTempPath(), AppPaths.IsAppRootOverridden),
    args,
    CanWriteLog);

NoticeDebugLog.UseFolder(logs.Folder);
NoticeDebugLog.Reset();
NoticeDebugLog.Write("Program.Main entered");
NoticeDebugLog.Write($"[paths] the logs are in {logs.Folder}");

if (logs.Problem is not null)
    NoticeDebugLog.Write($"[paths] {logs.Problem}");

//route data-layer IO diagnostics (best-effort file writes that are caught, never rethrown) into the notice log
DataDiagnostics.Log = NoticeDebugLog.Write;

//a settings file whose read failed is not saved over, and the player sees a notice for a save that did not go through;
//start before the first save
SaveNotices.Start();

AppDomain.CurrentDomain.UnhandledException += (_, e) =>
{
    var ex = e.ExceptionObject as Exception;
    NoticeDebugLog.Write($"!!! UNHANDLED {ex?.GetType().Name}: {ex?.Message}");
    NoticeDebugLog.Write($"stack: {ex?.StackTrace}");
    if (ex?.InnerException is { } inner)
    {
        NoticeDebugLog.Write($"inner {inner.GetType().Name}: {inner.Message}");
        NoticeDebugLog.Write($"inner stack: {inner.StackTrace}");
    }
};

System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, e) =>
{
    NoticeDebugLog.Write($"!!! UNOBSERVED TASK {e.Exception.GetType().Name}: {e.Exception.Message}");
    NoticeDebugLog.Write($"stack: {e.Exception.StackTrace}");
};

//before anything reads AppPaths.AppRoot: GlobalSettings, the launcher config and the client settings
AppPaths.MigrateLegacyVendorFolder();

//must run before ChaosGame constructs its GraphicsDeviceManager (which initializes SDL and creates the window)
Sdl.SDL_SetHint(Sdl.SDL_HINT_WINDOWS_DPI_AWARENESS, "permonitorv2");
Sdl.SDL_SetHint(Sdl.SDL_HINT_MOUSE_FOCUS_CLICKTHROUGH, "1");

GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;

CrashLogger.Install();
GlobalSettings.ResolveStart();
NoticeDebugLog.Write("GlobalSettings initialized");

using var game = new ChaosGame();

//MonoGame loaded SDL2 inside the ChaosGame ctor; verify it bound the same instance we did
DllResolver.LogLoadedSdlModules();

game.Run();

static bool CanWriteLog(string folder)
    => DataDiagnostics.Try(
        () =>
        {
            Directory.CreateDirectory(folder);
            using var log = File.Open(Path.Combine(folder, NoticeDebugLog.FILE_NAME), FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite);
        },
        "write the log");