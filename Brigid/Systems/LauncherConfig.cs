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
///     screen. The file is a <see cref="GuardedFile" />, so a save that does not go through reaches <c>SaveNotices</c>.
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
    private const string FILE_DESCRIPTION = "launcher settings (servers, data folder and window size)";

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

    //the file of the last load
    private static GuardedFile? Loaded;

    /// <summary>
    ///     True when the last <see cref="Load()" /> could not read the file (another program held it, or it was denied), or
    ///     could not take the legacy file into it. The client then runs on the defaults, and each save is refused, so that the
    ///     defaults never replace the player's servers and data folder. A file that is missing or does not parse is not
    ///     unreadable.
    /// </summary>
    public static bool IsUnreadable => Loaded?.IsUnreadable ?? false;

    /// <summary>
    ///     Why the last <see cref="Load()" /> lost the player's choice, or null: the file did not parse, or the selected
    ///     server was not valid and was dropped. The start then shows the launcher (<c>GlobalSettings.DecideStart</c>), so
    ///     the client does not connect to another server, and the launcher shows this text.
    /// </summary>
    public static string? LoadNotice { get; private set; }

    /// <summary>
    ///     <c>%LOCALAPPDATA%\Erisco\Brigid</c> (Windows), <c>~/Library/Application Support/Erisco/Brigid</c> (macOS),
    ///     <c>~/.config/Erisco/Brigid</c> (Linux) via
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
    private static string? LegacyFilePath =>
        AppPaths.LegacySource(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)) is { } folder
            ? Path.Combine(folder, "Brigid", LEGACY_FILE_NAME)
            : null;

    //the one GuardedFile of a config path for the session
    private static GuardedFile FileAt(string path) => GuardedFile.ForSession(path, FILE_DESCRIPTION);

    /// <summary>
    ///     Loads the config file into the static state. A missing, unreadable or corrupt file, or an empty list, gives
    ///     <see cref="DefaultServers" />. A file that cannot be read sets <see cref="IsUnreadable" />. A corrupt file is copied
    ///     to <c>&lt;name&gt;.bad</c>, the saves are allowed, and <see cref="LoadNotice" /> says so. A server with no host or a
    ///     port that is not valid is dropped; when it was the selection, <see cref="LoadNotice" /> says so. The legacy single
    ///     host/port shape (from the first version of this file) becomes a list entry.
    /// </summary>
    public static void Load() => Load(FilePath, LegacyFilePath);

    /// <summary>
    ///     Copies the legacy config at <paramref name="legacyPath" /> when <paramref name="path" /> is missing or empty,
    ///     then loads <paramref name="path" />. A legacy file that cannot be copied refuses the saves for the session: a
    ///     save of the defaults would make the file, and the legacy servers would never be copied. With no legacy path (a
    ///     temporary app folder, BRIGID_APP_ROOT) it loads <paramref name="path" /> only. Internal for the tests.
    /// </summary>
    internal static void Load(string path, string? legacyPath)
    {
        if (legacyPath is null)
        {
            Load(path);

            return;
        }

        var legacyUnread = TakesLegacyConfig(path) && !CopyLegacyConfig(legacyPath, path);
        Load(path);

        //the full path in the notice, because the two files have one name
        if (legacyUnread)
            FileAt(path).RefuseSavesUntilRead(legacyPath);
    }

    /// <summary>Loads the config file at <paramref name="path" />, with no legacy migration, for <see cref="Load()" /> and the tests.</summary>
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

    //the read goes through the GuardedFile of the path: a file that cannot be read refuses the saves, and a file that does
    //not parse is copied to <name>.bad. When the copy fails, the file is the one copy, so it is not saved
    private static Model? ReadModel(string path, Func<string, string> read)
    {
        var file = Loaded = FileAt(path);

        if (file.Read(read, (string?)null) is not { } text)
            return null;

        try
        {
            return JsonSerializer.Deserialize<Model>(text, SerializerOptions);
        } catch (JsonException ex)
        {
            file.MarkCorrupt(ex.Message);

            if (!file.IsUnreadable)
                LoadNotice = $"Brigid could not parse {file.FileName}, so the default servers load. {file.FileName}.bad holds the old file.";

            return null;
        }
    }

    /// <summary>
    ///     Copies the pre-Erisco config at <paramref name="legacyPath" /> to <paramref name="path" />. False when the legacy
    ///     file cannot be read or the copy cannot be written: the caller refuses the saves of <paramref name="path" /> for
    ///     the session, as a save of the defaults would make the file, and the legacy servers would never be copied. A
    ///     missing legacy file copies nothing. Internal for the tests.
    /// </summary>
    internal static bool CopyLegacyConfig(string legacyPath, string path)
    {
        var legacy = FileAt(legacyPath);
        var bytes = legacy.Read(File.ReadAllBytes, (byte[]?)null);

        if (legacy.IsUnreadable)
            return false;

        return bytes is null || FileAt(path).Save(temp => File.WriteAllBytes(temp, bytes)) == SaveResult.Saved;
    }

    /// <summary>
    ///     True when the config at <paramref name="path" /> is not found, or is empty (a crash during the first save of an
    ///     older client). A file that cannot be read is not replaced: <see cref="File.Exists" /> is also false when the check
    ///     fails, so the legacy config was copied over a file that a check could not see. The read opens the file behind a
    ///     link, so a linked config file has the size of its file: the size of a link is 0 on Windows, and the copy wrote over
    ///     it. Internal for the tests.
    /// </summary>
    internal static bool TakesLegacyConfig(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

            return stream.Length == 0;
        } catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return true;
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    ///     Saves the config file. Returns false when the save is refused (<see cref="IsUnreadable" />) or the write fails;
    ///     the <see cref="GuardedFile" /> of the file then tells the player once in the session.
    /// </summary>
    public static bool Save() => Save(FilePath) == SaveResult.Saved;

    /// <summary>Saves the config file at <paramref name="path" />, for <see cref="Save()" /> and the tests.</summary>
    internal static SaveResult Save(string path)
    {
        var model = new Model
        {
            Servers = Servers,
            SelectedServer = SelectedServer,
            AssetPath = AssetPath,
            WindowMultiplier = WindowMultiplier,
            ShowLauncherAtStart = ShowLauncherAtStart,
            LoadFailedFolders = LoadFailedFolders.Count > 0 ? LoadFailedFolders : null
        };

        return FileAt(path).SaveJson(model, SerializerOptions);
    }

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
