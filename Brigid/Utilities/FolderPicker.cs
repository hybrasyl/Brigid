namespace Brigid.Utilities;

/// <summary>
///     Cross-platform native folder chooser. Shells out to the operating system's own dialog tool — <c>osascript</c>
///     (macOS), <c>zenity</c>/<c>kdialog</c> (Linux), or PowerShell's <c>FolderBrowserDialog</c> (Windows) — so there is
///     no bundled/signed native binary to maintain. Returns the chosen absolute path, or <c>null</c> if the user
///     cancelled, the tool is unavailable, or anything failed (callers then fall back to a typed path field).
///     <para>
///         The dialog runs synchronously and blocks the calling thread until dismissed; that is acceptable for a modal
///         picker invoked from a button press.
///     </para>
/// </summary>
public static class FolderPicker
{
    public static string? Pick(string prompt, string? initialDirectory = null)
    {
        try
        {
            if (OperatingSystem.IsMacOS())
                return PickMacOs(prompt, initialDirectory);

            if (OperatingSystem.IsWindows())
                return PickWindows(prompt, initialDirectory);

            if (OperatingSystem.IsLinux())
                return PickLinux(prompt, initialDirectory);
        } catch
        {
            //any unexpected failure → caller falls back to the typed field
        }

        return null;
    }

    private static string? PickMacOs(string prompt, string? initialDirectory)
    {
        //AppleScript 'choose folder' returns an alias; convert to a POSIX path. ArgumentList avoids shell quoting; both
        //the prompt and the directory are sanitized so neither can break out of the AppleScript string literal.
        var location = !string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory)
            ? $" default location (POSIX file \"{Sanitize(initialDirectory)}\")"
            : string.Empty;

        DialogTool.TryRunAppleScript($"POSIX path of (choose folder with prompt \"{Sanitize(prompt)}\"{location})", out var path);

        return path;
    }

    private static string? PickWindows(string prompt, string? initialDirectory)
    {
        //RootFolder = MyComputer roots the tree at "This PC" (drives), instead of the default Desktop view buried under
        //Documents/Downloads/etc.; SelectedPath pre-expands to the current asset folder when we have a valid one.
        var preselect = !string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory)
            ? $"$d.SelectedPath = '{Sanitize(initialDirectory)}'; "
            : string.Empty;

        //STA is required for Windows Forms dialogs; emit the selected path on stdout, nothing on cancel.
        var script =
            DialogTool.POWERSHELL_START
            + "$d = New-Object System.Windows.Forms.FolderBrowserDialog; "
            + $"$d.Description = '{Sanitize(prompt)}'; "
            + "$d.RootFolder = [System.Environment+SpecialFolder]::MyComputer; "
            + preselect
            + "if ($d.ShowDialog() -eq [System.Windows.Forms.DialogResult]::OK) { [Console]::Out.Write($d.SelectedPath) }";

        DialogTool.TryRun("powershell", ["-NoProfile", "-STA", "-Command", script], out var path);

        return path;
    }

    private static string? PickLinux(string prompt, string? initialDirectory)
    {
        var zenityArgs = new List<string> { "--file-selection", "--directory", $"--title={prompt}" };

        if (!string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory))
            zenityArgs.Add($"--filename={initialDirectory.TrimEnd('/')}/");

        //only fall through to kdialog when zenity is absent or fails (TryRun returns false); a zenity cancel must not pop kdialog
        if (DialogTool.TryRun("zenity", zenityArgs, out var path, DialogTool.LINUX_CANCEL))
            return path;

        DialogTool.TryRun("kdialog", ["--getexistingdirectory", initialDirectory ?? "."], out var kdialogPath, DialogTool.LINUX_CANCEL);

        return kdialogPath;
    }

    //strip the few characters that would break the embedded osascript/powershell string literal
    private static string Sanitize(string text) => text.Replace("\"", string.Empty).Replace("'", string.Empty);
}
