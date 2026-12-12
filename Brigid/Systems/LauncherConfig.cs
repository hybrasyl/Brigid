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
    ///     (<c>GlobalSettings.IsSameServer</c>, no letter case and no outer spaces in the host).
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
        var cleanHost = NormalizeHost(host);
        var cleanPort = port?.Trim() ?? string.Empty;

        if (cleanHost.Length == 0)
        {
            error = NO_HOST;

            return false;
        }

        var hostType = Uri.CheckHostName(cleanHost);

        if (hostType == UriHostNameType.Unknown)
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

    private static string NormalizeHost(string? host)
    {
        var clean = host?.Trim() ?? string.Empty;

        if (clean.EndsWith('.'))
            clean = clean[..^1];

        return clean;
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
    ///     The data folder whose load ended the last start, or null. <c>ChaosGame</c> sets it and saves it when the load
    ///     throws, and clears it after a load that succeeds. While it names the data folder, the next start shows the
    ///     launcher (<c>GlobalSettings.DecideStart</c>), so a damaged data file does not end each start.
    /// </summary>
    public static string? LoadFailedFolder { get; set; }

    /// <summary>
    ///     True when the last <see cref="Load()" /> could not read the file (another program held it, or it was denied). The
    ///     client then runs on the defaults, and each save is refused, so that the defaults never replace the player's
    ///     servers and data folder. A file that is missing or does not parse is not unreadable.
    /// </summary>
    public static bool IsUnreadable { get; private set; }

    /// <summary>
    ///     The text that tells the player that the file was not saved, or null. The first save that is refused or fails in a
    ///     session sets it; the lobby shows it as an alert and the world as a system message.
    /// </summary>
    public static string? NotSavedNotice { get; private set; }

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
    ///     to <c>&lt;name&gt;.bad</c>, and the saves are allowed. A server with no host or a port that is not valid is dropped.
    ///     The legacy single host/port shape (from the first version of this file) becomes a list entry.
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
        var model = ReadModel(path, read ?? File.ReadAllText);

        Servers = [];
        SelectedServer = model?.SelectedServer;

        foreach (var saved in model?.Servers ?? [])
            KeepChecked(saved?.Name, saved?.Host, saved?.Port);
        AssetPath = model?.AssetPath;
        WindowMultiplier = model?.WindowMultiplier;
        ShowLauncherAtStart = model?.ShowLauncherAtStart ?? false;
        LoadFailedFolder = model?.LoadFailedFolder;

        //migrate the pre-server-list shape: a single Host/Port becomes a list entry
        if (!string.IsNullOrWhiteSpace(model?.Host)
            && KeepChecked(null, model.Host, model.Port is { } port && SavedServer.IsValidPort(port) ? port : DEFAULT_PORT) is { } legacy)
            SelectedServer = legacy.Key;

        if (Servers.Count == 0)
            Servers = DefaultServers();

        if (GetSelectedServer() is null)
            SelectedServer = Servers[0].Key;
    }

    //a hand edit can save a server that the Servers window refuses (no host, a bad host or port, an IPv6 address), and the
    //window cannot show it. A saved server takes the rules of a typed one (SavedServer.TryCreate), or the load drops it.
    //The rules can change the host (outer spaces, a trailing dot), so a selection of the old form moves to the new form
    private static SavedServer? KeepChecked(string? name, string? host, int? port)
    {
        var portText = port?.ToString(CultureInfo.InvariantCulture);

        if (!SavedServer.TryCreate(name, host, portText, out var server, out var error))
        {
            NoticeDebugLog.Write($"[config] the saved server {host}:{portText} is dropped: {error}");

            return null;
        }

        if (SelectedServer == $"{host}:{portText}")
            SelectedServer = server.Key;

        return AddServer(server);
    }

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
            NoticeDebugLog.Write($"[config] {name} could not be parsed ({reason}); the defaults load, and {name}.bad holds the file");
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
            if (File.Exists(FilePath) && (new FileInfo(FilePath).Length > 0))
                return;

            Directory.CreateDirectory(ConfigDirectory);
            File.Copy(LegacyFilePath, FilePath, true);
        } catch
        {
            //best effort — a missing/locked legacy file just means a fresh default config
        }
    }

    /// <summary>
    ///     Saves the config file. Returns false when the save is refused (<see cref="IsUnreadable" />) or the write fails;
    ///     the first such save of a session sets <see cref="NotSavedNotice" />.
    /// </summary>
    public static bool Save() => Save(FilePath);

    /// <summary>Saves the config file at <paramref name="path" />, for <see cref="Save()" /> and the tests.</summary>
    internal static bool Save(string path)
    {
        var name = Path.GetFileName(path);

        if (IsUnreadable)
        {
            NoticeDebugLog.Write($"[config] did not save {name}: it could not be read at the start");
            NotSavedNotice ??= $"Brigid could not read `{name}` at the start, so it does not save your servers, data folder or window size this session. Close any program that uses the file, then start Brigid again.";

            return false;
        }

        var model = new Model
        {
            Servers = Servers,
            SelectedServer = SelectedServer,
            AssetPath = AssetPath,
            WindowMultiplier = WindowMultiplier,
            ShowLauncherAtStart = ShowLauncherAtStart,
            LoadFailedFolder = LoadFailedFolder
        };

        //the write goes to a file beside the target, which then replaces it, so a write that fails part way (a full disk)
        //keeps the old file
        var temp = path + ".tmp";

        if (DataDiagnostics.Try(
                () =>
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    File.WriteAllText(temp, JsonSerializer.Serialize(model, SerializerOptions));
                    File.Move(temp, path, overwrite: true);
                }, $"save {name}"))
            return true;

        NotSavedNotice ??= $"Brigid could not save `{name}`, so a change to your servers, data folder or window size is lost at the next start. Check that your user account can write to `{Path.GetDirectoryName(path)}` and that the disk has space.";
        DataDiagnostics.Try(() => File.Delete(temp), $"delete {name}.tmp");

        return false;
    }

    /// <summary>
    ///     Runs <paramref name="load" />, the load of the data folder <paramref name="folder" />. When it throws, the folder is
    ///     saved as <see cref="LoadFailedFolder" />, so the next start shows the launcher, and the exception goes on: the data
    ///     archives are static, and a second load in the same process cannot work. A load that succeeds clears the mark.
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
            NoticeDebugLog.Write($"[config] the load of the data folder {folder} failed, so the launcher shows at the next start: {ex.Message}");
            LoadFailedFolder = folder;
            Save();

            throw;
        }

        if (LoadFailedFolder is null)
            return;

        LoadFailedFolder = null;
        Save();
    }

    /// <summary>Clears <see cref="NotSavedNotice" />, for the tests.</summary>
    internal static void ClearNotSavedNoticeForTest() => NotSavedNotice = null;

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

        return Servers.FirstOrDefault(s => s.Key == SelectedServer) ?? Servers[0];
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
        public string? LoadFailedFolder { get; set; }

        //legacy (pre-server-list) fields, migrated into Servers on load
        public string? Host { get; set; }
        public int? Port { get; set; }
    }
}
