namespace Brigid.Rendering;

/// <summary>
///     Compares the key of a frame of a file: the file name with no regard to case, as the archives and the packs read
///     it, and the frame number. So two cases of one name share one texture (BRIG-227).
/// </summary>
internal sealed class FileFrameComparer : IEqualityComparer<(string File, int Frame)>
{
    public static readonly FileFrameComparer Instance = new();

    public bool Equals((string File, int Frame) x, (string File, int Frame) y)
        => (x.Frame == y.Frame) && StringComparer.OrdinalIgnoreCase.Equals(x.File, y.File);

    public int GetHashCode((string File, int Frame) key)
        => HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(key.File), key.Frame);
}
