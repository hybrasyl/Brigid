using System.Runtime.CompilerServices;
using Brigid.Data;

namespace Brigid.Tests;

/// <summary>
///     Puts <see cref="AppPaths.AppRoot" /> in a temporary folder for the whole test run, so no test reads or writes the
///     developer's own settings. A test that needs another folder sets its own, and its reset comes back to this one.
/// </summary>
internal static class TestAppRoot
{
    internal static readonly string Folder = Path.Combine(Path.GetTempPath(), $"brigid-tests-{Environment.ProcessId}");

    //the variable must be set before the first read of AppPaths, which reads it one time
    [ModuleInitializer]
    internal static void Install()
    {
        Environment.SetEnvironmentVariable(AppPaths.APP_ROOT_VARIABLE, Folder);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => DeleteFolder();
    }

    private static void DeleteFolder()
    {
        if (Directory.Exists(Folder))
            DataDiagnostics.Try(() => Directory.Delete(Folder, true), "delete the app folder of the tests");
    }
}
