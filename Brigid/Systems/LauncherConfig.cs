#region
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Brigid.Data;
#endregion

namespace Brigid.Systems;

/// <summary>
///     A saved server the launcher can connect to. <see cref="Name" /> is an optional friendly label; when blank the
///     launcher shows <c>host:port</c>. <see cref="Key" /> is the stable identity used to remember the selection.
/// </summary>
public sealed class ServerEntry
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

    /// <summary>
    ///     True when this server is <paramref name="host" />:<paramref name="port" />: the one rule of the same server
    ///     (<c>GlobalSettings.IsSameServer</c>, no letter case and no outer spaces in the host).
    /// </summary>
    public bool IsSame(string host, int port) => GlobalSettings.IsSameServer(Host, Port, host, port);

    /// <summary>
    ///     The rules of a server that the player types (BRIG-218): a host that is a valid DNS name or IP address, and a port
    ///     from 1 to 65535, or empty for <see cref="LauncherConfig.DEFAULT_PORT" />. The host loses its outer spaces, one
    ///     trailing dot (<c>da0.kru.com.</c> is <c>da0.kru.com</c>) and the brackets of an IPv6 address, so that one server
    ///     has one form. The name is trimmed, and an empty name is none. On false, <paramref name="error" /> says what is
    ///     wrong.
    /// </summary>
    public static bool TryCreate(string? name, string? host, string? port, out ServerEntry server, out string error)
    {
        server = new ServerEntry();
        var cleanHost = NormalizeHost(host);
        var cleanPort = port?.Trim() ?? string.Empty;

        if (cleanHost.Length == 0)
        {
            error = NO_HOST;

            return false;
        }

        if (Uri.CheckHostName(cleanHost) == UriHostNameType.Unknown)
        {
            error = BAD_HOST;

            return false;
        }

        var portNumber = LauncherConfig.DEFAULT_PORT;

        if ((cleanPort.Length > 0)
            && !(int.TryParse(cleanPort, NumberStyles.None, CultureInfo.InvariantCulture, out portNumber) && portNumber is >= 1 and <= 65535))
        {
            error = BAD_PORT;

            return false;
        }

        server = new ServerEntry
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

        if (clean.StartsWith('[') && clean.EndsWith(']'))
            clean = clean[1..^1];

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

    public static List<ServerEntry> Servers { get; private set; } = [];

    /// <summary>The <see cref="ServerEntry.Key" /> of the last-selected server, or null. Persisted across launches.</summary>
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
    ///     <c>%LOCALAPPDATA%\Erisco\Brigid</c> (Windows), <c>~/.config/Erisco/Brigid</c> (Linux/macOS) via
    ///     <see cref="AppPaths" /> — the user-writable, cross-platform home shared by the Erisco toolset. Must live
    ///     <em>outside</em> the asset path because it is what tells the client where the asset path is.
    /// </summary>
    public static string ConfigDirectory => AppPaths.AppRoot;

    public static string FilePath => AppPaths.ConfigFile;

    /// <summary>
    ///     The pre-Erisco config location (<c>%AppData%\Brigid</c> on Windows, <c>~/.config/Brigid</c> on Unix). Read once
    ///     on first launch after the move so an existing user's server list and asset path migrate to the new home.
    /// </summary>
    private static string LegacyFilePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Brigid", LEGACY_FILE_NAME);

    /// <summary>
    ///     Loads the config file into the static state. A missing or corrupt file, or an empty list, gives
    ///     <see cref="DefaultServers" />. The legacy single host/port shape (from the first version of this file) becomes a
    ///     list entry.
    /// </summary>
    public static void Load()
    {
        TryMigrateLegacyConfig();
        Load(FilePath);
    }

    /// <summary>Loads the config file at <paramref name="path" />, for <see cref="Load()" /> and the tests.</summary>
    internal static void Load(string path)
    {
        Model? model = null;

        if (File.Exists(path))
            try
            {
                model = JsonSerializer.Deserialize<Model>(File.ReadAllText(path), SerializerOptions);
            } catch
            {
                //corrupt config — fall through to defaults
            }

        Servers = model?.Servers ?? [];
        SelectedServer = model?.SelectedServer;
        AssetPath = model?.AssetPath;
        WindowMultiplier = model?.WindowMultiplier;
        ShowLauncherAtStart = model?.ShowLauncherAtStart ?? false;

        //migrate the pre-server-list shape: a single Host/Port becomes a list entry
        if (!string.IsNullOrWhiteSpace(model?.Host))
            AddOrSelectServer(model.Host, model.Port is >= 1 and <= 65535 ? model.Port.Value : DEFAULT_PORT, null);

        if (Servers.Count == 0)
            Servers = DefaultServers();

        if (GetSelectedServer() is null)
            SelectedServer = Servers[0].Key;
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

    public static void Save() => Save(FilePath);

    /// <summary>Saves the config file at <paramref name="path" />, for <see cref="Save()" /> and the tests.</summary>
    internal static void Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);

            var model = new Model
            {
                Servers = Servers,
                SelectedServer = SelectedServer,
                AssetPath = AssetPath,
                WindowMultiplier = WindowMultiplier,
                ShowLauncherAtStart = ShowLauncherAtStart
            };

            File.WriteAllText(path, JsonSerializer.Serialize(model, SerializerOptions));
        } catch
        {
            //best effort — don't crash on save failure
        }
    }

    /// <summary>
    ///     The servers of a new list: Hybrasyl first, so that it is the selection, then the legacy Dark Ages server. A list
    ///     that the player has is not changed.
    /// </summary>
    internal static List<ServerEntry> DefaultServers() =>
    [
        new() { Name = HYBRASYL_NAME, Host = DEFAULT_HOST, Port = DEFAULT_PORT },
        new() { Name = RETAIL_NAME, Host = RETAIL_HOST, Port = DEFAULT_PORT }
    ];

    /// <summary>Returns the currently-selected server, falling back to the first entry (or null if the list is empty).</summary>
    public static ServerEntry? GetSelectedServer()
    {
        if (Servers.Count == 0)
            return null;

        return Servers.FirstOrDefault(s => s.Key == SelectedServer) ?? Servers[0];
    }

    /// <summary>
    ///     Adds a server (or reselects the matching existing one by host:port) and marks it selected. Returns the entry.
    /// </summary>
    private static ServerEntry AddOrSelectServer(string host, int port, string? name)
    {
        var entry = AddServer(host, port, name);
        SelectedServer = entry.Key;

        return entry;
    }

    /// <summary>
    ///     Adds a server, or returns the saved one with the same <c>host:port</c> (the host ignores case). The selection does
    ///     not change: the Servers window adds a server, and only a pick of it changes the lobby server (BRIG-218).
    /// </summary>
    private static ServerEntry AddServer(string host, int port, string? name)
        => AddServer(new ServerEntry { Host = host, Port = port, Name = string.IsNullOrWhiteSpace(name) ? null : name.Trim() });

    /// <summary>Adds <paramref name="server" />, or returns the saved one with the same <c>host:port</c>. The selection does not change.</summary>
    public static ServerEntry AddServer(ServerEntry server)
    {
        if (FindServer(server.Host, server.Port) is { } existing)
            return existing;

        Servers.Add(server);

        return server;
    }

    /// <summary>The saved server that is <paramref name="host" />:<paramref name="port" />, or null.</summary>
    public static ServerEntry? FindServer(string host, int port) => Servers.FirstOrDefault(s => s.IsSame(host, port));

    /// <summary>
    ///     Removes a server. When it was the saved selection, the selection moves to <paramref name="fallback" /> when that is
    ///     saved (the Servers window gives the current lobby server), else to the first server.
    /// </summary>
    public static void RemoveServer(ServerEntry entry, ServerEntry? fallback = null)
    {
        Servers.Remove(entry);

        if (SelectedServer != entry.Key)
            return;

        SelectedServer = fallback is not null && Servers.Contains(fallback) ? fallback.Key
            : Servers.Count > 0 ? Servers[0].Key : null;
    }

    private sealed class Model
    {
        public List<ServerEntry>? Servers { get; set; }
        public string? SelectedServer { get; set; }
        public string? AssetPath { get; set; }
        public int? WindowMultiplier { get; set; }
        public bool ShowLauncherAtStart { get; set; }

        //legacy (pre-server-list) fields, migrated into Servers on load
        public string? Host { get; set; }
        public int? Port { get; set; }
    }
}
