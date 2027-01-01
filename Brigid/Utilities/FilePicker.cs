namespace Brigid.Utilities;

/// <summary>
///     The operating system's own dialog that picks one <c>.datf</c> file (BRIG-133), through the tools that
///     <see cref="FolderPicker" /> uses. It blocks its thread until the player answers, so do not call it on the game thread:
///     a game loop that stops answers no heartbeat, and the server closes the connection.
/// </summary>
internal static class FilePicker
{
    /// <summary>
    ///     Asks for a file. False when this computer has no dialog tool; else true, with the file, or null for a cancel.
    /// </summary>
    public static bool TryPick(out string? path)
    {
        if (OperatingSystem.IsWindows())
            return DialogTool.TryRun("powershell", ["-NoProfile", "-STA", "-Command", WINDOWS_SCRIPT], out path);

        //no type filter: macOS knows no type for .datf, and a filter would then grey out each file
        if (OperatingSystem.IsMacOS())
            return DialogTool.TryRunAppleScript("POSIX path of (choose file with prompt \"Select a theme (.datf)\")", out path);

        return DialogTool.TryRun("zenity", ["--file-selection", "--title=Select a theme", "--file-filter=Brigid themes | *.datf *.DATF"], out path, DialogTool.LINUX_CANCEL)
               || DialogTool.TryRun("kdialog", ["--getopenfilename", ".", "*.datf *.DATF|Brigid themes"], out path, DialogTool.LINUX_CANCEL);
    }

    //the dialog is a window of another process, so a topmost owner keeps it over the game window
    private const string WINDOWS_SCRIPT =
        DialogTool.POWERSHELL_START
        + "$o = New-Object System.Windows.Forms.Form -Property @{ TopMost = $true }; "
        + "$d = New-Object System.Windows.Forms.OpenFileDialog; "
        + "$d.Title = 'Select a theme'; "
        + "$d.Filter = 'Brigid themes (*.datf)|*.datf'; "
        + "if ($d.ShowDialog($o) -eq [System.Windows.Forms.DialogResult]::OK) { [Console]::Out.Write($d.FileName) }";
}
