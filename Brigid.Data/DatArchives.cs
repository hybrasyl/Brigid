#region
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Chaos.Extensions.Common;
using DALib.Data;
using DALib.Extensions;
#endregion

namespace Brigid.Data;

public static class DatArchives
{
    public static DataArchive Cious { get; }
    public static DataArchive Hades { get; }
    public static DataArchive Ia { get; }
    public static DataArchive Khanmad { get; }
    public static DataArchive Khanmeh { get; }
    public static DataArchive Khanmim { get; }
    public static DataArchive Khanmns { get; }
    public static DataArchive Khanmtz { get; }
    public static DataArchive Khanpal { get; }
    public static DataArchive Khanwad { get; }
    public static DataArchive Khanweh { get; }
    public static DataArchive Khanwim { get; }
    public static DataArchive Khanwns { get; }
    public static DataArchive Khanwtz { get; }
    public static DataArchive Legend { get; }
    public static DataArchive Misc { get; }
    public static DataArchive National { get; }
    public static DataArchive Npcbase { get; }
    public static DataArchive Roh { get; }
    public static DataArchive Seo { get; }
    public static DataArchive Setoa { get; }

    static DatArchives()
    {
        Cious = Load(nameof(Cious));
        Hades = Load(nameof(Hades));
        Ia = Load(nameof(Ia));
        Khanmad = Load(nameof(Khanmad));
        Khanmeh = Load(nameof(Khanmeh));
        Khanmim = Load(nameof(Khanmim));
        Khanmns = Load(nameof(Khanmns));
        Khanmtz = Load(nameof(Khanmtz));
        Khanpal = Load(nameof(Khanpal));
        Khanwad = Load(nameof(Khanwad));
        Khanweh = Load(nameof(Khanweh));
        Khanwim = Load(nameof(Khanwim));
        Khanwns = Load(nameof(Khanwns));
        Khanwtz = Load(nameof(Khanwtz));
        Legend = Load(nameof(Legend));
        Misc = Load(nameof(Misc));
        National = Load(nameof(National));
        Roh = Load(nameof(Roh));
        Seo = Load(nameof(Seo));
        Setoa = Load(nameof(Setoa));
        Npcbase = Load(nameof(Npcbase));
    }

    /// <summary>
    ///     Opens <c>{key}.dat</c> from the data directory, or <c>npc/npcbase.dat</c> for <c>npcbase</c>. The key and the
    ///     <c>npc</c> folder match the names on disk whatever their case, so <c>Cious</c> opens <c>cious.dat</c> or
    ///     <c>Cious.dat</c>. See <see cref="DatArchiveFiles.Open(string, string)" />.
    /// </summary>
    public static DataArchive Load(string key) => DatArchiveFiles.Open(DataContext.DataPath, key);
}

/// <summary>
///     An archive of the data folder that could not be read: it could not be opened (it is locked, or a link whose file is
///     gone), or it is cut short. <see cref="FileName" /> names it.
/// </summary>
public sealed class ArchiveReadException(string fileName, string message, Exception? inner = null) : IOException(message, inner)
{
    /// <summary>The archive in the data folder, for example <c>cious.dat</c> or <c>npc/npcbase.dat</c>.</summary>
    public string FileName { get; } = fileName;

    /// <summary>
    ///     The file name of the damaged archive that <paramref name="exception" /> or an exception inside it names, or null. The
    ///     archives open in a static constructor, so the load gives a <see cref="TypeInitializationException" /> around it.
    /// </summary>
    public static string? FileNameIn(Exception? exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
            if (current is ArchiveReadException damaged)
                return damaged.FileName;

        return null;
    }
}

/// <summary>
///     The archive files that <see cref="DatArchives" /> opens. A data folder is valid only when it has each of them
///     (<see cref="DataContext.IsValidDataDirectory" />), because a missing archive stops the asset load. This class is
///     separate from <see cref="DatArchives" />: a read of a member of that class opens every archive.
/// </summary>
public static class DatArchiveFiles
{
    /// <summary>The keys of the archives, in the order that <see cref="DatArchives" /> opens them.</summary>
    public static IReadOnlyList<string> Keys { get; } =
    [
        "cious", "hades", "ia", "khanmad", "khanmeh", "khanmim", "khanmns", "khanmtz", "khanpal", "khanwad", "khanweh",
        "khanwim", "khanwns", "khanwtz", "legend", "misc", "national", "roh", "seo", "setoa", "npcbase"
    ];

    /// <summary>
    ///     The path of the archive of <paramref name="key" /> under <paramref name="root" />: <c>{key}.dat</c>, or
    ///     <c>npc/npcbase.dat</c> for <c>npcbase</c>, in the case of the names on disk.
    /// </summary>
    public static string PathOf(string root, string key)
    {
        key = key.WithExtension(".dat");

        return key.StartsWithI("npcbase") ? DataPathResolver.Resolve(root, "npc", key) : DataPathResolver.Resolve(root, key);
    }

    /// <summary>
    ///     Opens the archive of <paramref name="key" /> under <paramref name="root" /> (<see cref="PathOf" />). An archive
    ///     that cannot be opened (it is locked, or a link whose file is gone, which the folder check passes), or that is cut
    ///     short, throws an <see cref="ArchiveReadException" /> that names it in the data folder, so the load of the data
    ///     folder fails at the start (and the next start shows the launcher, which names the archive), not when a screen
    ///     first reads the lost entry. The size is the size of the file behind a link (<see cref="FileLinks.Behind" />).
    /// </summary>
    public static DataArchive Open(string root, string key)
    {
        var path = PathOf(root, key);
        var name = Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');
        DataArchive? archive = null;

        try
        {
            archive = DataArchive.FromFile(path);

            if (FirstEntryPastEnd(archive, new FileInfo(FileLinks.Behind(path)).Length) is not { } entry)
                return archive;

            archive.Dispose();

            throw new ArchiveReadException(name, $"{name} is cut short: its entry {entry.EntryName} ends past the end of the file.");
        } catch (Exception ex) when (ex is not ArchiveReadException)
        {
            archive?.Dispose();

            throw new ArchiveReadException(name, $"{name} could not be read: {ex.Message}", ex);
        }
    }

    /// <summary>
    ///     A stamp of the archive files under <paramref name="root" />: a hash of the size and the write time of each one that
    ///     is there (the file behind a link), or an empty string when the folder is not there. A copy or a repair of an
    ///     archive changes the stamp.
    /// </summary>
    public static string StampOf(string root)
    {
        if (!Directory.Exists(root))
            return string.Empty;

        var text = new StringBuilder();

        foreach (var key in Keys)
        {
            var file = new FileInfo(FileLinks.Behind(PathOf(root, key)));

            if (file.Exists)
                text.Append(CultureInfo.InvariantCulture, $"{key}:{file.Length}:{file.LastWriteTimeUtc.Ticks};");
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())), 0, 8);
    }

    /// <summary>
    ///     The first entry that is not inside a file of <paramref name="length" /> bytes, or null. The header of an archive
    ///     that is cut short (a copy or a download that stopped) still lists each entry, and a read of a lost entry throws.
    /// </summary>
    public static DataArchiveEntry? FirstEntryPastEnd(IEnumerable<DataArchiveEntry> entries, long length)
        => entries.FirstOrDefault(entry => (entry.Address < 0) || (entry.FileSize < 0) || ((long)entry.Address + entry.FileSize > length));
}
