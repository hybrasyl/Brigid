#region
using System.Diagnostics;
using System.Text;
#endregion

namespace Brigid.Utilities;

/// <summary>
///     Runs a dialog tool of the operating system (<c>osascript</c>, <c>zenity</c>, <c>kdialog</c>, PowerShell) for
///     <see cref="FolderPicker" /> and <see cref="FilePicker" />.
/// </summary>
internal static class DialogTool
{
    /// <summary>
    ///     The start of each PowerShell script: the dialog types, and UTF-8 for the output, because the default code page of
    ///     a console changes a letter that it does not have, and the path is then wrong.
    /// </summary>
    public const string POWERSHELL_START = "[Console]::OutputEncoding = [System.Text.Encoding]::UTF8; Add-Type -AssemblyName System.Windows.Forms; ";

    /// <summary>The exit code of <c>zenity</c> and <c>kdialog</c> for a cancel.</summary>
    public const int LINUX_CANCEL = 1;

    /// <summary>
    ///     Runs the AppleScript <paramref name="expression" />, which shows a dialog. <c>osascript</c> ends with 1 for a
    ///     cancel and for an error, so the script takes the cancel (error -128) and gives no path for it.
    /// </summary>
    public static bool TryRunAppleScript(string expression, out string? path)
        => TryRun("osascript", ["-e", "try", "-e", $"return {expression}", "-e", "on error number -128", "-e", "return \"\"", "-e", "end try"], out path);

    /// <summary>
    ///     Runs <paramref name="fileName" /> and captures stdout as a path. Returns <c>false</c> when the process
    ///     could not be started (tool missing) or failed, so callers can try a fallback tool; returns <c>true</c> when it
    ///     ran, with <paramref name="path" /> set to the trimmed output or <c>null</c> for a cancel or empty output.
    ///     <paramref name="cancelExitCode" /> is the exit code of a tool that ends a cancel with one; 0 for a tool whose
    ///     cancel is an empty output.
    /// </summary>
    public static bool TryRun(string fileName, IReadOnlyList<string> arguments, out string? path, int cancelExitCode = 0)
    {
        path = null;

        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);

        Process? process;

        try
        {
            process = Process.Start(startInfo);
        } catch
        {
            //tool not installed / cannot launch → let the caller try the next option
            return false;
        }

        if (process is null)
            return false;

        using (process)
        {
            //GTK tools write warnings here; a pipe that nobody reads can fill and stop the tool
            process.ErrorDataReceived += static (_, _) => { };
            process.BeginErrorReadLine();

            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();

            //a cancel must not open another tool; any other code is a failure
            if (process.ExitCode != 0)
                return process.ExitCode == cancelExitCode;

            var trimmed = output.Trim();
            path = string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;

            return true;
        }
    }
}
