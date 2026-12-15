#region
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Brigid.Data;
using Brigid.Networking;
#endregion

namespace Brigid.Systems;

/// <summary>
///     A saved server the launcher can connect to. <see cref="Name" /> is an optional friendly label; when blank the
///     launcher shows <c>host:port</c>. <see cref="Key" /> is the stable identity used to remember the selection.
/// </summary>
public sealed class SavedServer
{
    public string? Name { get; set; }
    public string Host { get; set; } = "";
    public int Port { get; set; } = LauncherConfig.DEFAULT_PORT;

    [JsonIgnore]
    public string Key => $"{Host}:{Port}";

    [JsonIgnore]
    public string Display => string.IsNullOrWhiteSpace(Name) ? $"{Host}:{Port}" : $"{Name} ({Host}:{Port})";

    internal const string NO_HOST = "Type the host of the server.";
    internal const string BAD_HOST = "The host is not a valid host name or address.";
    internal const string BAD_PORT = "The port is a number from 1 to 65535.";
    internal const string NO_IPV6 = "Brigid connects over IPv4 only. Type an IPv4 address or a host name.";

    /// <summary>True when <paramref name="port" /> is a TCP port that a server can use: 1 to 65535.</summary>
    public static bool IsValidPort(int port) => port is >= 1 and <= 65535;

    /// <summary>
    ///     True when this server is <paramref name="host" />:<paramref name="port" />: the one rule of the same server
    ///     (<c>GlobalSettings.IsSameServer</c>: no letter case, no outer spaces and no trailing dot in the host).
    /// </summary>
    public bool IsSame(string host, int port) => GlobalSettings.IsSameServer(Host, Port, host, port);

    /// <summary>
    ///     The rules of a server that the player types (BRIG-218): a host that is a valid DNS name or IPv4 address, and a
    ///     port from 1 to 65535, or empty for <see cref="LauncherConfig.DEFAULT_PORT" />. An IPv6 address is refused, because
    ///     the client socket is IPv4 only. The host loses its outer spaces and one trailing dot (<c>da0.kru.com.</c> is
    ///     <c>da0.kru.com</c>), so that one server has one form. The name is trimmed, and an empty name is none. On false, <paramref name="error" /> says what is
    ///     wrong.
    /// </summary>
    public static bool TryCreate(string? name, string? host, string? port, out SavedServer server, out string error)
    {
        server = new SavedServer();
        var cleanHost = ServerProfileKey.HostForm(host);
        var cleanPort = port?.Trim() ?? string.Empty;

        if (cleanHost.Length == 0)
        {
            error = NO_HOST;

            return false;
        }

        var hostType = Uri.CheckHostName(cleanHost);

        //one trailing dot ends a full DNS name; a second one is not a host
        if ((hostType == UriHostNameType.Unknown) || cleanHost.EndsWith('.'))
        {
            error = BAD_HOST;

            return false;
        }

        //GameClient opens an IPv4 socket, so an IPv6 server only ever showed as offline
        if (hostType == UriHostNameType.IPv6)
        {
            error = NO_IPV6;

            return false;
        }

        var portNumber = LauncherConfig.DEFAULT_PORT;

        if ((cleanPort.Length > 0)
            && !(int.TryParse(cleanPort, NumberStyles.None, CultureInfo.InvariantCulture, out portNumber) && IsValidPort(portNumber)))
        {
            error = BAD_PORT;

            return false;
        }

        server = new SavedServer
        {
            Name = string.IsNullOrWhiteSpace(name) ? null : name.Trim(),
            Host = cleanHost,
            Port = portNumber
        };
        error = string.Empty;

        return true;
    }
}

/// <summary>
///     Launcher configuration: the saved server list, the remembered selection, and the Dark Ages asset (<c>.dat</c>)
///     directory. Unlike <see cref="ClientSettings" /> (retail <c>Darkages.cfg</c>, stored inside the asset path), this
///     is serialized as JSON to the per-user application-data directory — it must live <em>outside</em> the asset path
///     because it is what tells the client where the asset path is. Read at each start, for the start rule and the launcher
///     screen.
/// </summary>
public static class LauncherConfig
{
    public const int DEFAULT_PORT = 2610;
    public const string DEFAULT_HOST = "production.hybrasyl.com";
    private const string HYBRASYL_NAME = "Hybrasyl";
    private const string RETAIL_HOST = "da0.kru.com";
    private const string RETAIL_NAME = "Dark Ages (legacy)";

    //frozen: the config filename in the pre-Erisco home, used only to locate the file to migrate FROM. The live
    //config name is owned by AppPaths.ConfigFile and may diverge from this without affecting migration.
    private const string LEGACY_FILE_NAME = "config.json";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static List<SavedServer> Servers { get; private set; } = [];

    /// <summary>The <see cref="SavedServer.Key" /> of the last-selected server, or null. Persisted across launches.</summary>
    public static string? SelectedServer { get; set; }

    public static string? AssetPath { get; set; }

    /// <summary>
    ///     When true, the launcher screen shows at each start, also when the data folder is valid (BRIG-218). When false (the
    ///     default), it shows only when the client is not set up (see <c>GlobalSettings.DecideStart</c>). The launcher and
    ///     the lobby's Config panel set it. The old <c>SuppressLauncher</c> field of a saved file is not read: its default,
    ///     false, meant "show", and that was not a choice of the player.
    /// </summary>
    public static bool ShowLauncherAtStart { get; set; }

    /// <summary>
    ///     Window size as an integer multiple of the 640×480 virtual resolution (e.g. 2 = 1280×960). Null when the user
    ///     has never chosen one, in which case the client falls back to its default multiplier. Persisted across launches.
    /// </summary>
    public static int? WindowMultiplier { get; set; }

    /// <summary>
    ///     The data folders whose load ended a start (<see cref="LoadDataFolder" />), each with the stamp of its archive files
    ///     at that time. The start takes a valid folder that is not marked, else shows the launcher
    ///     (<c>GlobalSettings.DecideStart</c>), so a damaged data file does not end each start, also when <c>DA_ASSET_PATH</c>
    ///     and the saved folder are both damaged. A repair of the folder changes its stamp, so the mark stops, and the start
    ///     takes the folder again.
    /// </summary>
    public static List<FailedFolder> LoadFailedFolders { get; private set; } = [];

    /// <summary>True when <paramref name="folder" /> has a mark (<see cref="LoadFailureOf" />).</summary>
    public static bool IsLoadFailed(string? folder) => LoadFailureOf(folder) is not null;

    /// <summary>
    ///     The mark of <paramref name="folder" /> when its load ended a start and its archive files did not change after it
    ///     (<see cref="LoadFailedFolders" />, <see cref="DatArchiveFiles.StampOf" />), else null.
    /// </summary>
    public static FailedFolder? LoadFailureOf(string? folder)
        => LoadFailedFolders.Find(marked => GlobalSettings.IsSameFolder(marked.Folder, folder)
                                            && ((marked.Stamp ?? string.Empty) == DatArchiveFiles.StampOf(folder!.Trim())));

    /// <summary>True when <paramref name="folder" /> is one of <paramref name="failed" />, as <c>GlobalSettings.IsSameFolder</c> compares them.</summary>
    public static bool IsLoadFailed(IEnumerable<string> failed, string? folder) => failed.Any(marked => GlobalSettings.IsSameFolder(marked, folder));

    /// <summary>
    ///     True when the last <see cref="Load()" /> could not read the file (another program held it, or it was denied). The
    ///     client then runs on the defaults, and each save is refused, so that the defaults never replace the player's
    ///     servers and data folder. A file that is missing or does not parse is not unreadable.
    /// </summary>
    public static bool IsUnreadable { get; private set; }

    /// <summary>
    ///     The save that did not go through, or null. A save that is refused or fails sets it, and a save that succeeds clears
    ///     it. The lobby shows its text as an alert; the world and the launcher show <see cref="NOT_SAVED_LINE" />. Each
    ///     failure after a save that succeeded has a new <see cref="SaveFailure.Id" />, so a host that showed or dismissed one
    ///     failure shows the next one.
    /// </summary>
    public static SaveFailure? NotSaved { get; private set; }

    //the id of the last failure
    private static int LastFailureId;

    /// <summary>The one line that the world and the launcher show while <see cref="NotSaved" /> is set.</summary>
    public const string NOT_SAVED_LINE = "Your launcher settings were not saved (config.json).";

    /// <summary>
    ///     Why the last <see cref="Load()" /> lost the player's choice, or null: the file did not parse, or the selected
    ///     server was not valid and was dropped. The start then shows the launcher (<c>GlobalSettings.DecideStart</c>), so
    ///     the client does not connect to another server, and the launcher shows this text.
    /// </summary>
    public static string? LoadNotice { get; private set; }

    /// <summary>
    ///     <c>%LOCALAPPDATA%\Erisco\Brigid</c> (Windows), <c>~/.config/Erisco/Brigid</c> (Linux/macOS) via
    ///     <see cref="AppPaths" /> — the user-writable, cross-platform home shared by the Erisco toolset. Must live
    ///     <em>outside</em> the asset path because it is what tells the client where the asset path is.
    /// </summary>
    public static string ConfigDirectory => AppPaths.AppRoot;

    public static string FilePath => FilePathForTests ?? AppPaths.ConfigFile;

    /// <summary>A config file in place of the player's, for the tests of the callers that save it.</summary>
    internal static string? FilePathForTests { get; set; }

    /// <summary>
    ///     The pre-Erisco config location (<c>%AppData%\Brigid</c> on Windows, <c>~/.config/Brigid</c> on Unix). Read once
    ///     on first launch after the move so an existing user's server list and asset path migrate to the new home.
    /// </summary>
    private static string LegacyFilePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Brigid", LEGACY_FILE_NAME);

    /// <summary>
    ///     Loads the config file into the static state. A missing, unreadable or corrupt file, or an empty list, gives
    ///     <see cref="DefaultServers" />. A file that cannot be read sets <see cref="IsUnreadable" />. A corrupt file is copied
    ///     to <c>&lt;name&gt;.bad</c>, the saves are allowed, and <see cref="LoadNotice" /> says so. A server with no host or a
    ///     port that is not valid is dropped; when it was the selection, <see cref="LoadNotice" /> says so. The legacy single
    ///     host/port shape (from the first version of this file) becomes a list entry.
    /// </summary>
    public static void Load()
    {
        TryMigrateLegacyConfig();
        Load(FilePath);
    }

    /// <summary>Loads the config file at <paramref name="path" />, for <see cref="Load()" /> and the tests.</summary>
    /// <param name="path">The file.</param>
    /// <param name="read">Reads the file; the tests give a read that fails.</param>
    internal static void Load(string path, Func<string, string>? read = null)
    {
        LoadNotice = null;

        var model = ReadModel(path, read ?? File.ReadAllText);

        Servers = [];
        SelectedServer = model?.SelectedServer;

        foreach (var saved in model?.Servers ?? [])
            KeepChecked(saved?.Name, saved?.Host, saved?.Port);
        AssetPath = model?.AssetPath;
        WindowMultiplier = model?.WindowMultiplier;
        ShowLauncherAtStart = model?.ShowLauncherAtStart ?? false;
        LoadFailedFolders = model?.LoadFailedFolders?.Where(marked => !string.IsNullOrWhiteSpace(marked?.Folder)).ToList() ?? [];

        //migrate the pre-server-list shape: a single Host/Port becomes a list entry
        if (!string.IsNullOrWhiteSpace(model?.Host)
            && KeepChecked(null, model.Host, model.Port is { } port && SavedServer.IsValidPort(port) ? port : DEFAULT_PORT) is { } legacy)
            SelectedServer = legacy.Key;

        if (Servers.Count == 0)
            Servers = DefaultServers();

        if (FindSelected() is not null)
            return;

        //a selection that the load dropped (an IPv6 address, for example) is not replaced by another server at the start
        if (SelectedServer is not null)
        {
            NoticeDebugLog.Write($"[config] the selected server {SelectedServer} is not in the list, so the launcher shows");
            LoadNotice ??= $"The server that you chose ({SelectedServer}) is not valid. Choose a server.";
        }

        SelectedServer = Servers[0].Key;
    }

    //a hand edit can save a server that the Servers window refuses (no host, a bad host or port, an IPv6 address), and the
    //window cannot show it. A saved server takes the rules of a typed one (SavedServer.TryCreate), or the load drops it.
    //A row with a DNS name keeps its trailing dot: a certificate is saved under the host, so a host that lost the dot
    //lost it. An address takes the form of the rules, because the connect parses an address with no dot. Outer spaces go:
    //the name lookup of a host with them fails, so nothing is saved under it. A host in another form of the same server
    //(GlobalSettings.IsSameServer) merges with the saved one, so a selection that names the server of the row takes the
    //key of the server that the list keeps
    private static SavedServer? KeepChecked(string? name, string? host, int? port)
    {
        var portText = port?.ToString(CultureInfo.InvariantCulture);

        if (!SavedServer.TryCreate(name, host, portText, out var server, out var error))
        {
            NoticeDebugLog.Write($"[config] the saved server {host}:{portText} is dropped: {error}");

            return null;
        }

        if (Uri.CheckHostName(server.Host) == UriHostNameType.Dns)
            server.Host = host!.Trim();

        var kept = AddServer(server);

        if (Names(SelectedServer, kept))
            SelectedServer = kept.Key;

        return kept;
    }

    //true when key ("host:port") names server by the rules of a typed server (GlobalSettings.IsSameServer)
    private static bool Names(string? key, SavedServer server)
    {
        var colon = key?.LastIndexOf(':') ?? -1;

        return (colon > 0)
               && SavedServer.TryCreate(null, key![..colon], key[(colon + 1)..], out var named, out _)
               && server.IsSame(named.Host, named.Port);
    }

    //the saved server whose key is the selection, with no fall back to the first
    private static SavedServer? FindSelected() => Servers.FirstOrDefault(s => s.Key == SelectedServer);

    //the read opens the file, and only a file that it does not find is missing: File.Exists is also false when the check
    //fails, and a file that a check could not see then loaded as missing, and the next save wrote the defaults over it
    private static Model? ReadModel(string path, Func<string, string> read)
    {
        var name = Path.GetFileName(path);
        string? text = null;

        IsUnreadable = !DataDiagnostics.Try(
            () =>
            {
                try
                {
                    text = read(path);
                } catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
                {
                    //a missing file gives the defaults, and the first save makes it
                }
            }, $"read {name}");

        if (IsUnreadable)
            NoticeDebugLog.Write($"[config] {name} is not saved this session: it could not be read");

        if (text is null)
            return null;

        try
        {
            return JsonSerializer.Deserialize<Model>(text, SerializerOptions);
        } catch (JsonException ex)
        {
            KeepCorruptCopy(path, ex.Message);

            return null;
        }
    }

    //the player's contents go to <name>.bad, so the next save can write the defaults. When the copy fails, the file is
    //the one copy, so it is not saved
    private static void KeepCorruptCopy(string path, string reason)
    {
        var name = Path.GetFileName(path);

        if (DataDiagnostics.Try(() => File.Copy(path, path + ".bad", true), $"copy {name} to {name}.bad"))
        {
            NoticeDebugLog.Write($"[config] {name} could not be parsed ({reason}); the defaults load, and {name}.bad holds the file");
            LoadNotice = $"Brigid could not parse {name}, so the default servers load. {name}.bad holds the old file.";
        }
        else
        {
            IsUnreadable = true;
            NoticeDebugLog.Write($"[config] {name} could not be parsed ({reason}), and no copy could be made, so it is not saved this session");
        }
    }

    /// <summary>
    ///     One-time, best-effort copy of the pre-Erisco config into the new <see cref="AppPaths.AppRoot" /> home. No-op
    ///     once the new file exists or when there is nothing to migrate. Never throws — a failed migration just falls
    ///     through to default config on first launch.
    /// </summary>
    private static void TryMigrateLegacyConfig()
    {
        try
        {
            if (!File.Exists(LegacyFilePath))
                return;

            //migrate when the new config is absent OR a 0-byte artifact of a crashed first Save (File.WriteAllText
            //truncates before writing, so a mid-write crash leaves an empty file). A present, non-empty file is
            //authoritative and left untouched — the overwrite below only ever replaces the empty placeholder.
            if (!MayMigrateOver(FilePath))
                return;

            Directory.CreateDirectory(ConfigDirectory);
            File.Copy(LegacyFilePath, FilePath, true);
        } catch
        {
            //best effort — a missing/locked legacy file just means a fresh default config
        }
    }

    /// <summary>
    ///     True when the legacy config may be copied over the config file at <paramref name="path" />: it is not there, or it
    ///     is empty. The size is the size of the file behind a link (<see cref="FileLinks.Behind" />): the size of a link is 0
    ///     on Windows, so a linked config file read as empty, and the copy wrote over it. Internal for the tests.
    /// </summary>
    internal static bool MayMigrateOver(string path) => !File.Exists(path) || (new FileInfo(FileLinks.Behind(path)).Length == 0);

    /// <summary>
    ///     Saves the config file through <see cref="ThroughTemp" />. Returns false when the save is refused
    ///     (<see cref="IsUnreadable" />) or the write fails, and sets <see cref="NotSaved" />; a save that succeeds clears it.
    /// </summary>
    public static bool Save() => Save(FilePath);

    /// <summary>Saves the config file at <paramref name="path" />, for <see cref="Save()" /> and the tests.</summary>
    internal static bool Save(string path)
    {
        var name = Path.GetFileName(path);

        if (IsUnreadable)
        {
            NoticeDebugLog.Write($"[config] did not save {name}: it could not be read at the start");
            NoteNotSaved($"Brigid could not read `{name}` at the start, so it does not save your servers, data folder or window size this session. Close any program that uses the file, then start Brigid again.");

            return false;
        }

        var model = new Model
        {
            Servers = Servers,
            SelectedServer = SelectedServer,
            AssetPath = AssetPath,
            WindowMultiplier = WindowMultiplier,
            ShowLauncherAtStart = ShowLauncherAtStart,
            LoadFailedFolders = LoadFailedFolders.Count > 0 ? LoadFailedFolders : null
        };

        if (ThroughTemp.WriteText(path, JsonSerializer.Serialize(model, SerializerOptions), $"save {name}"))
        {
            NotSaved = null;

            return true;
        }

        NoteNotSaved($"Brigid could not save `{name}`, so a change to your servers, data folder or window size is lost at the next start. Check that your user account can write to `{Path.GetDirectoryName(path)}` and that the disk has space.");

        return false;
    }

    //a failure after a save that succeeded is a new failure, which a host that dismissed the last one shows
    private static void NoteNotSaved(string notice) => NotSaved ??= new SaveFailure(++LastFailureId, notice);

    /// <summary>
    ///     Runs <paramref name="load" />, the load of the data folder <paramref name="folder" />. When it throws, the folder is
    ///     added to <see cref="LoadFailedFolders" /> and saved, so the next start does not take it, and the exception goes on:
    ///     the data archives are static, and a second load in the same process cannot work. A load that succeeds takes its
    ///     folder out of the list; the other folders stay in it.
    /// </summary>
    /// <remarks>
    ///     While the file could not be read (<see cref="IsUnreadable" />) the mark is not saved, so a start after the file
    ///     can be read again goes to the lobby and fails one more time; that start saves the mark.
    /// </remarks>
    public static void LoadDataFolder(string folder, Action load)
    {
        try
        {
            load();
        } catch (Exception ex)
        {
            NoticeDebugLog.Write($"[config] the load of the data folder {folder} failed, so the next start does not take it: {ex.Message}");

            LoadFailedFolders.RemoveAll(marked => GlobalSettings.IsSameFolder(marked.Folder, folder));
            LoadFailedFolders.Add(new FailedFolder { Folder = folder, Stamp = DatArchiveFiles.StampOf(folder.Trim()), Archive = ArchiveReadException.FileNameIn(ex) });
            Save();

            throw;
        }

        //a good load of the saved folder, which the start took in place of a marked DA_ASSET_PATH, keeps the mark of that
        //folder, so the next start does not go back to it
        if (LoadFailedFolders.RemoveAll(marked => GlobalSettings.IsSameFolder(marked.Folder, folder)) > 0)
            Save();
    }

    /// <summary>Clears <see cref="NotSaved" />, for the tests.</summary>
    internal static void ClearNotSavedForTest() => NotSaved = null;

    /// <summary>
    ///     The servers of a new list: Hybrasyl first, so that it is the selection, then the legacy Dark Ages server. A list
    ///     that the player has is not changed.
    /// </summary>
    internal static List<SavedServer> DefaultServers() =>
    [
        new() { Name = HYBRASYL_NAME, Host = DEFAULT_HOST, Port = DEFAULT_PORT },
        new() { Name = RETAIL_NAME, Host = RETAIL_HOST, Port = DEFAULT_PORT }
    ];

    /// <summary>Returns the currently-selected server, falling back to the first entry (or null if the list is empty).</summary>
    public static SavedServer? GetSelectedServer()
    {
        if (Servers.Count == 0)
            return null;

        return FindSelected() ?? Servers[0];
    }

    /// <summary>
    ///     Adds <paramref name="server" />, or returns the saved one with the same <c>host:port</c> (the host ignores case).
    ///     The selection does not change: the Servers window adds a server, and only a pick of it changes the lobby server
    ///     (BRIG-218).
    /// </summary>
    public static SavedServer AddServer(SavedServer server)
    {
        if (FindServer(server.Host, server.Port) is { } existing)
            return existing;

        Servers.Add(server);

        return server;
    }

    /// <summary>The saved server that is <paramref name="host" />:<paramref name="port" />, or null.</summary>
    public static SavedServer? FindServer(string host, int port) => Servers.FirstOrDefault(s => s.IsSame(host, port));

    /// <summary>
    ///     Removes a server. When it was the saved selection, the selection moves to <paramref name="fallback" /> when that is
    ///     saved (the Servers window gives the current lobby server), else to the first server.
    /// </summary>
    public static void RemoveServer(SavedServer entry, SavedServer? fallback = null)
    {
        Servers.Remove(entry);

        if (SelectedServer != entry.Key)
            return;

        SelectedServer = fallback is not null && Servers.Contains(fallback) ? fallback.Key
            : Servers.Count > 0 ? Servers[0].Key : null;
    }

    private sealed class Model
    {
        public List<SavedServer>? Servers { get; set; }
        public string? SelectedServer { get; set; }
        public string? AssetPath { get; set; }
        public int? WindowMultiplier { get; set; }
        public bool ShowLauncherAtStart { get; set; }
        public List<FailedFolder>? LoadFailedFolders { get; set; }

        //legacy (pre-server-list) fields, migrated into Servers on load
        public string? Host { get; set; }
        public int? Port { get; set; }
    }
}

/// <summary>
///     A data folder whose load ended a start, the stamp of its archive files at that time (<see cref="DatArchiveFiles.StampOf" />),
///     and the archive that was damaged, when the load named one (<see cref="ArchiveReadException" />).
/// </summary>
public sealed class FailedFolder
{
    public string Folder { get; set; } = "";
    public string? Stamp { get; set; }
    public string? Archive { get; set; }
}

/// <summary>A save of the launcher config that did not go through: its number in the session, and the text for the player.</summary>
public readonly record struct SaveFailure(int Id, string Text);
