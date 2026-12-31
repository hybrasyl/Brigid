#region
using Brigid.Data;
using Brigid.Data.AssetPacks;
using Brigid.Networking;
using Brigid.Rendering;
using Brigid.Utilities;
#endregion

namespace Brigid.Systems;

/// <summary>
///     The slow part of a theme install (BRIG-133): the file dialog, then the copy and the check of the file
///     (<see cref="UiThemeInstaller.Prepare" />), on a background thread, so the game goes on and the connection stays.
///     <see cref="ChaosGame" /> owns it, so a change of screen does not lose the file. The screen that shows takes the result
///     (<c>ThemeInstallFlow</c>) and installs it on the game thread. One file at a time. Use it on the game thread only.
/// </summary>
internal sealed class ThemeInstalls
{
    /// <summary>The dialog of the player: false when the computer has none; the path is null for a cancel.</summary>
    internal delegate bool PickFile(out string? path);

    internal const string NO_DIALOG = "This computer has no file dialog that Brigid can use. Drop the theme file on the Brigid window.";
    internal const string FAILED = "The theme cannot be installed.";

    private readonly PickFile Pick;
    private readonly Func<string, PreparedTheme> Prepare;

    //the work gives null for a cancel
    private Task<PreparedTheme?>? Work;
    private bool DialogOpen;

    //the files that the player dropped while another one was in work
    private readonly Queue<string> NextFiles = new();

    public ThemeInstalls()
        : this(FilePicker.TryPick, path => UiThemeInstaller.Prepare(path, AppPaths.ThemesDir, FontFileCheck.TryValidate)) { }

    /// <summary>For the tests, which give their own dialog and check.</summary>
    internal ThemeInstalls(PickFile pick, Func<string, PreparedTheme> prepare) => (Pick, Prepare) = (pick, prepare);

    /// <summary>True from the start of a file until a screen takes its result.</summary>
    public bool IsBusy => Work is not null;

    /// <summary>Opens the file dialog, and prepares the file that the player picks. Does nothing while a file is in work.</summary>
    public void PickAndPrepare()
    {
        if (!IsBusy)
        {
            Work = Task.Run(() => !Pick(out var path) ? PreparedTheme.Refused(NO_DIALOG) : path is null ? null : Prepare(path));
            DialogOpen = true;
        }
    }

    /// <summary>Prepares a file that the player dropped on the window; while another file is in work, it waits for its turn.</summary>
    public void PrepareFile(string path)
    {
        if (IsBusy)
            NextFiles.Enqueue(path);
        else
            Work = Task.Run<PreparedTheme?>(() => Prepare(path));
    }

    /// <summary>True one time after the work of a file dialog ended: the dialog had the focus, so the game takes it back.</summary>
    public bool TakeDialogEnd()
    {
        if (!DialogOpen || Work is { IsCompleted: false })
            return false;

        DialogOpen = false;

        return true;
    }

    /// <summary>
    ///     True when the work ended, once for each file. <paramref name="theme" /> is null when the player cancelled the
    ///     dialog.
    /// </summary>
    public bool TryTake(out PreparedTheme? theme)
    {
        theme = null;

        if (Work is not { IsCompleted: true } work)
            return false;

        Work = null;

        if (work.IsCompletedSuccessfully)
            theme = work.Result;
        else
        {
            NoticeDebugLog.Write($"[theme-install] {work.Exception?.GetBaseException()}");
            theme = PreparedTheme.Refused(FAILED);
        }

        if (NextFiles.TryDequeue(out var next))
            PrepareFile(next);

        return true;
    }
}
