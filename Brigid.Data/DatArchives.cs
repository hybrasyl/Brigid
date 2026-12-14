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
    ///     <c>Cious.dat</c>. An archive that is cut short throws here, so the load of the data folder fails at the start (and
    ///     the next start shows the launcher), not when a screen first reads the lost entry.
    /// </summary>
    public static DataArchive Load(string key)
    {
        var path = DatArchiveFiles.PathOf(DataContext.DataPath, key);
        var archive = DataArchive.FromFile(path);

        if (DatArchiveFiles.FirstEntryPastEnd(archive, new FileInfo(path).Length) is not { } entry)
            return archive;

        archive.Dispose();

        throw new InvalidDataException($"{Path.GetFileName(path)} is cut short: its entry {entry.EntryName} ends past the end of the file.");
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
    ///     A stamp of the archive files under <paramref name="root" />: a hash of the size and the write time of each one that
    ///     is there, or an empty string when the folder is not there. A copy or a repair of an archive changes the stamp.
    /// </summary>
    public static string StampOf(string root)
    {
        if (!Directory.Exists(root))
            return string.Empty;

        var text = new StringBuilder();

        foreach (var key in Keys)
        {
            var file = new FileInfo(PathOf(root, key));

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
