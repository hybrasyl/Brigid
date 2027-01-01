namespace Brigid.Data;

/// <summary>
///     The one rule for the file behind a symbolic link. The size and the write time of a link are the link's, not the
///     file's: on Windows the size of a link is 0, and on Linux and macOS it is the length of the path that it holds. A read
///     of the size or the write time of a file that can be a link, and a write that must keep the link, go through
///     <see cref="Behind" />.
/// </summary>
public static class FileLinks
{
    /// <summary>
    ///     The path of the file that a link at <paramref name="path" /> names, through each link; <paramref name="path" />
    ///     itself when it is not a link (or not there yet), or when the links cannot be followed (a loop, a link that cannot
    ///     be read): the read or the write of the path then fails, and its caller reports that.
    /// </summary>
    public static string Behind(string path)
    {
        var file = new FileInfo(path);

        try
        {
            return file.LinkTarget is null ? path : file.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? path;
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return path;
        }
    }

    /// <summary>
    ///     The size and the write time of the file at <paramref name="path" />, or of the file behind it when it is a link;
    ///     null when the file is not there. Another stamp is another version of the file.
    /// </summary>
    public static FileStamp? StampOf(string path)
    {
        var file = new FileInfo(Behind(path));

        return file.Exists ? new FileStamp(file.Length, file.LastWriteTimeUtc) : null;
    }
}

/// <summary>The size and the write time of a file (<see cref="FileLinks.StampOf" />).</summary>
public readonly record struct FileStamp(long Length, DateTime WrittenUtc);
