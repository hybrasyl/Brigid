using Brigid.Networking;

namespace Brigid.Tests;

/// <summary>
///     Writes <see cref="NoticeDebugLog" /> to a new temporary folder while it lives, and puts the last folder back at
///     <see cref="Dispose" />. Other tests that run at the same time can write lines to it too, so a test reads only the
///     lines that it looks for.
/// </summary>
internal sealed class LogCapture : IDisposable
{
    private readonly string Folder = Directory.CreateTempSubdirectory("brigid-log-test-").FullName;
    private readonly string? Previous = NoticeDebugLog.Folder;

    public LogCapture() => NoticeDebugLog.UseFolder(Folder);

    /// <summary>The text of the log so far.</summary>
    public string Text
    {
        get
        {
            if (!File.Exists(LogFile))
                return string.Empty;

            //another thread can write a line now: a read that does not share the write fails, or makes the log lose the line
            using var file = new FileStream(LogFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(file);

            return reader.ReadToEnd();
        }
    }

    private string LogFile => Path.Combine(Folder, NoticeDebugLog.FILE_NAME);

    public void Dispose()
    {
        NoticeDebugLog.UseFolder(Previous);
        Directory.Delete(Folder, true);
    }
}
