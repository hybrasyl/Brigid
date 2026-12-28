#region
using System.ComponentModel;
using System.Diagnostics;
using Brigid.Networking;
#endregion

namespace Brigid.Utilities;

/// <summary>Opens a folder of this computer in its file manager.</summary>
public static class FolderOpener
{
    /// <summary>
    ///     Opens <paramref name="folder" />. False when it is not a folder that exists, because the OS shell runs a file that
    ///     it is given, or when no file manager starts.
    /// </summary>
    public static bool Open(string folder)
    {
        if (!Directory.Exists(folder))
            return false;

        try
        {
            using var process = Process.Start(
                new ProcessStartInfo(folder)
                {
                    UseShellExecute = true
                });

            return true;
        } catch (Exception ex) when (ex is Win32Exception or FileNotFoundException or InvalidOperationException or PlatformNotSupportedException)
        {
            NoticeDebugLog.Write($"[folder] the folder did not open: {ex.Message}");

            return false;
        }
    }
}
