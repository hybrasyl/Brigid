#region
using System.Reflection;
using System.Text;
using Brigid.Data;
using Brigid.Networking;
using Brigid.Systems;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid;

/// <summary>
///     Static configuration for the client: version, data path, lobby host/port, and sampler state. The static
///     constructor performs the one-time initialization that does NOT require the asset path (encoding providers, the
///     DALib assembly preload) and resolves the host/port/asset-path from environment variables and the saved
///     <see cref="LauncherConfig" />. Asset-path-dependent initialization (the data archives and repositories) is
///     deferred to <see cref="InitializeAssetData" />, which the client calls once a usable asset path is known —
///     either from config/env at startup, or from the launcher screen.
/// </summary>
public static class GlobalSettings
{
    private static readonly string[] PreLoadedAssemblies = ["DALib"];
    public static readonly SamplerState Sampler = SamplerState.PointClamp; //SamplerState.LinearClamp;
    private static ushort ClientVersion => 741;

    /// <summary>
    ///     The Dark Ages asset directory (the folder containing the <c>.dat</c> archives). Empty until resolved from
    ///     env/config or chosen in the launcher screen.
    /// </summary>
    public static string DataPath { get; set; } = "";

    /// <summary>
    ///     Lobby server host. Empty until resolved from env/config or the launcher screen. The one source of the lobby
    ///     server: the Servers window of the main menu changes it through <see cref="SetLobbyServer" /> (BRIG-105, BRIG-218).
    /// </summary>
    public static string LobbyHost { get; private set; } = "";

    /// <summary>GitHub API endpoint queried by the startup release check (<see cref="UpdateChecker" />).</summary>
    public const string LatestReleaseApiUrl = "https://api.github.com/repos/hybrasyl/Brigid/releases/latest";

    /// <summary>Fallback releases page for the update notice when the API response carries no html_url.</summary>
    public const string ReleasesUrl = "https://github.com/hybrasyl/Brigid/releases";

    /// <summary>The address that takes a player's report, which only the team reads (BRIG-229).</summary>
    internal const string ReportUrl = "https://api.hybrasyl.com/v1/reports";

    /// <summary>Lobby server port. Defaults to 2610.</summary>
    public static int LobbyPort { get; private set; } = 2610;

    /// <summary>
    ///     True when the connected lobby host is Kru's retail Dark Ages (e.g. <c>da0.kru.com</c>): the one rule for a retail
    ///     server. It gates the retail-only behaviour: the notice normalization (Kru's login notice uses a legacy fixed-width,
    ///     TAB-delimited layout with literal "." spacer lines), the chat length, the HUD layouts and the Options tabs that show
    ///     (BRIG-156 D-E9).
    /// </summary>
    public static bool IsCursed => ServerProfileKey.IsRetail(LobbyHost);

    /// <summary>
    ///     True when the player can use the retail layouts of the HUD: on a retail server. The smoke tests, which have no
    ///     retail server, set BRIGID_RETAIL_LAYOUTS; the client reads it only with an app root of its own (BRIGID_APP_ROOT).
    /// </summary>
    public static bool HasRetailLayouts
        => IsCursed || (AppPaths.IsAppRootOverridden && (Environment.GetEnvironmentVariable("BRIGID_RETAIL_LAYOUTS") == "1"));

    /// <summary>
    ///     True when the launcher screen shows at the start: the client is not set up, or the player asked for it. False when
    ///     the client goes to the lobby at once. See <see cref="DecideStart" />.
    /// </summary>
    public static bool ShowLauncher { get; private set; }

    /// <summary>
    ///     A sensible default to pre-fill the asset-path field with: the directory above the executable, where the game
    ///     data typically sits relative to the client binary.
    /// </summary>
    public static string DefaultAssetPathGuess => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, ".."));

    /// <summary>
    ///     When true, walking onto a water tile requires either the GM flag or the "Swimming" skill.
    ///     When false (default), any character can swim freely and pathfinding routes through water tiles.
    /// </summary>
    public static bool RequireSwimmingSkill => false;

    /// <summary>
    ///     True when <c>BRIGID_DEV_MODULES</c> is set: the client loads the dev modules in <see cref="AppPaths.DevModulesDir" />
    ///     and Shift+F11 opens the dev menu (BRIG-29). This keeps developer tools away from players by default. It is not
    ///     a security control: the client is open source, and a fork can remove it.
    /// </summary>
    public static bool DevModulesEnabled => DevModulesOverride ?? IsTruthy(Environment.GetEnvironmentVariable(DEV_MODULES_VARIABLE));

    //the tests set the setting; null reads the environment variable
    private static bool? DevModulesOverride;

    static GlobalSettings() => InitializeCore();

    private static void InitializeCore()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        if (DevModulesEnabled)
            NoticeDebugLog.Write($"[dev-module] BRIGID_DEV_MODULES is set; dev modules load from {AppPaths.DevModulesDir}");

        foreach (var name in PreLoadedAssemblies)
            Assembly.Load(name);
    }

    /// <summary>
    ///     Loads the saved launcher config and decides whether to show the launcher screen (<see cref="DecideStart" />).
    ///     <c>Program</c> calls it once at the start, before <c>ChaosGame</c> is made. It is not in the static constructor,
    ///     so the tests do not read the player's config. When the launcher does not show, the host comes from
    ///     <c>DA_HOST</c>, then the saved server, then <see cref="LauncherConfig.DEFAULT_HOST" />. When it shows,
    ///     <see cref="DataPath" /> seeds its data folder row (a valid folder first), and the launcher sets the host and the
    ///     folder at Connect; <c>DA_HOST</c> does not apply then.
    /// </summary>
    public static void ResolveStart()
    {
        LauncherConfig.Load();

        var env = new StartEnvironment(
            Environment.GetEnvironmentVariable("DA_HOST"),
            Environment.GetEnvironmentVariable("DA_HOST_PORT"),
            Environment.GetEnvironmentVariable("DA_ASSET_PATH"),
            Environment.GetEnvironmentVariable("DA_NO_LAUNCHER"));
        var resolved = Resolve(env, DataContext.IsValidDataDirectory);

        ShowLauncher = resolved.Decision.ShowLauncher;
        DataPath = resolved.DataPath;

        if (resolved.LobbyHost is { } host)
        {
            LobbyHost = host;
            LobbyPort = resolved.LobbyPort;
        }

        NoticeDebugLog.Write(
            $"connection config resolved: showLauncher={ShowLauncher} ({resolved.Decision.Reason}), "
            + $"host={(string.IsNullOrEmpty(LobbyHost) ? "(unset)" : LobbyHost)}:{LobbyPort}, "
            + $"assetPath={(string.IsNullOrEmpty(DataPath) ? "(unset)" : DataPath)} "
            + $"(DA_HOST={env.Host ?? "(unset)"}, DA_HOST_PORT={env.Port ?? "(unset)"}, DA_ASSET_PATH={env.AssetPath ?? "(unset)"}, "
            + $"DA_NO_LAUNCHER={env.NoLauncher ?? "(unset)"}, ShowLauncherAtStart={LauncherConfig.ShowLauncherAtStart}, "
            + $"LoadFailedFolders=[{string.Join(", ", LauncherConfig.LoadFailedFolders.Select(marked => marked.Folder))}])");
    }

    /// <summary>The environment variables that the start reads: <c>DA_HOST</c>, <c>DA_HOST_PORT</c>, <c>DA_ASSET_PATH</c> and <c>DA_NO_LAUNCHER</c>.</summary>
    internal readonly record struct StartEnvironment(string? Host, string? Port, string? AssetPath, string? NoLauncher);

    /// <summary>
    ///     What the start resolves: the decision, the data path, and the lobby server when the launcher does not show
    ///     (<see cref="LobbyHost" /> is null when it shows: the launcher sets the server at Connect).
    /// </summary>
    internal readonly record struct ResolvedStart(StartDecision Decision, string DataPath, string? LobbyHost, int LobbyPort);

    /// <summary>
    ///     Resolves the start from the environment and the loaded <see cref="LauncherConfig" /> (<see cref="ResolveStart" />).
    ///     <paramref name="isValidFolder" /> is the data folder check. Internal for the tests.
    /// </summary>
    internal static ResolvedStart Resolve(StartEnvironment env, Func<string?, bool> isValidFolder)
    {
        var envPath = env.AssetPath?.Trim();
        var savedPath = LauncherConfig.AssetPath?.Trim();
        var envHostSet = !string.IsNullOrWhiteSpace(env.Host);

        var start = DecideStart(
            envHostSet,
            isValidFolder(envPath) ? envPath : null,
            IsTruthy(env.NoLauncher),
            isValidFolder(savedPath) ? savedPath : null,
            LauncherConfig.ShowLauncherAtStart,
            LauncherConfig.IsUnreadable,
            [.. new[] { envPath, savedPath }.Where(LauncherConfig.IsLoadFailed).OfType<string>()],
            LauncherConfig.LoadNotice is not null);

        var dataPath = start.DataFolder ?? FirstNonBlank(envPath, savedPath) ?? "";

        if (start.ShowLauncher)
            return new ResolvedStart(start, dataPath, null, 0);

        var server = LauncherConfig.GetSelectedServer();

        return envHostSet
            ? new ResolvedStart(start, dataPath, env.Host!, ParsePort(env.Port))
            : new ResolvedStart(start, dataPath, server?.Host ?? LauncherConfig.DEFAULT_HOST, server?.Port ?? LauncherConfig.DEFAULT_PORT);
    }

    /// <summary>
    ///     How the client starts: with the launcher screen, or in the lobby. <see cref="DataFolder" /> is the valid data
    ///     folder, or null when there is none; the lobby loads from it, and the launcher shows it first.
    /// </summary>
    internal readonly record struct StartDecision(bool ShowLauncher, string? DataFolder, string Reason);

    /// <summary>
    ///     The start rule (BRIG-218): the launcher shows only when the client is not set up, or when the player asked for it.
    ///     <list type="bullet">
    ///         <item>The data folder is <c>DA_ASSET_PATH</c> when it is valid, else the saved folder when it is valid.</item>
    ///         <item>With no valid folder, the launcher shows, so the player can choose one. A first start has no saved folder.</item>
    ///         <item>
    ///             With a valid folder, the client goes to the lobby, unless <see cref="LauncherConfig.ShowLauncherAtStart" />
    ///             is set. <c>DA_NO_LAUNCHER</c> (Epona), and <c>DA_HOST</c> with a valid <c>DA_ASSET_PATH</c> (scripted runs),
    ///             go to the lobby also when it is set.
    ///         </item>
    ///         <item>
    ///             The launcher also shows when the config file could not be read, so the client does not connect to the
    ///             default server in place of the player's, and when the load of the data folder ended a start
    ///             (<see cref="LauncherConfig.LoadFailedFolders" />), so a damaged data file does not end each start. The two
    ///             environment rules above still go to the lobby.
    ///         </item>
    ///         <item>
    ///             The launcher also shows when the load of the config file lost the player's choice
    ///             (<see cref="LauncherConfig.LoadNotice" />: the file did not parse, or the selected server was dropped), so
    ///             the client does not connect to a server that the player did not choose.
    ///         </item>
    ///         <item>
    ///             A folder whose load ended a start is skipped for the other valid folder when that one is not marked: a
    ///             damaged <c>DA_ASSET_PATH</c> does not end every second start. When each valid folder is marked, the
    ///             launcher shows, except for the two environment rules, which go to the lobby. A folder whose archive files
    ///             changed after the failed load is not marked (<see cref="LauncherConfig.IsLoadFailed(string)" />), so the
    ///             start takes a repaired folder again.
    ///         </item>
    ///     </list>
    ///     Pure, for the tests: each folder argument is null when it is not valid, and <paramref name="loadFailedFolders" />
    ///     are the folders that are marked now.
    /// </summary>
    internal static StartDecision DecideStart(
        bool envHostSet,
        string? validEnvFolder,
        bool envNoLauncher,
        string? validSavedFolder,
        bool showAtStart,
        bool configUnreadable = false,
        IReadOnlyCollection<string>? loadFailedFolders = null,
        bool choiceLost = false)
    {
        var failed = loadFailedFolders ?? [];
        string?[] valid = [validEnvFolder, validSavedFolder];
        var folder = valid.FirstOrDefault(candidate => candidate is not null && !LauncherConfig.IsLoadFailed(failed, candidate))
                     ?? validEnvFolder
                     ?? validSavedFolder;

        if (folder is null)
            return new StartDecision(true, null, "no-valid-data-folder");

        if (envHostSet && (folder == validEnvFolder))
            return new StartDecision(false, folder, "env");

        if (envNoLauncher)
            return new StartDecision(false, folder, "env-no-launcher");

        if (configUnreadable)
            return new StartDecision(true, folder, "config-unreadable");

        if (choiceLost)
            return new StartDecision(true, folder, "choice-lost");

        if (LauncherConfig.IsLoadFailed(failed, folder))
            return new StartDecision(true, folder, "last-load-failed");

        return showAtStart ? new StartDecision(true, folder, "show-at-start") : new StartDecision(false, folder, "set-up");
    }

    /// <summary>
    ///     True when two folder paths name the same folder: no outer spaces and no end separator, and no letter case on
    ///     Windows and macOS, whose file systems ignore it by default.
    /// </summary>
    internal static bool IsSameFolder(string? folder, string? other)
    {
        if (string.IsNullOrWhiteSpace(folder) || string.IsNullOrWhiteSpace(other))
            return false;

        var comparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

        return string.Equals(Path.TrimEndingDirectorySeparator(folder.Trim()), Path.TrimEndingDirectorySeparator(other.Trim()), comparison);
    }

    /// <summary>
    ///     Loads the data archives and repositories for the resolved <see cref="DataPath" />, then initializes the
    ///     asset-derived color tables (<see cref="LegendColors" /> reads <c>legend.pal</c> via <c>LegendPalette</c>, so it
    ///     must run after the data context). Must be called exactly once, after a usable asset path is known. Separated
    ///     from the static constructor so the launcher screen can run (and render) before any asset is loaded. A data file
    ///     that is there but damaged throws here, and <see cref="LauncherConfig.LoadDataFolder" /> marks the folder, so the
    ///     next start shows the launcher and does not end the same way.
    /// </summary>
    public static void InitializeAssetData() => InitializeAssetData(LoadAssetData);

    /// <summary>The start's load of the data folder with <paramref name="load" /> in place of the data load, for the tests of the mark.</summary>
    internal static void InitializeAssetData(Action load) => LauncherConfig.LoadDataFolder(DataPath, load);

    private static void LoadAssetData()
    {
        DataContext.Initialize(ClientVersion, DataPath);

        LegendColors.Initialize();
        TextColors.Initialize();
    }

    /// <summary>
    ///     True when <paramref name="host" /> and <paramref name="port" /> name the lobby server that the client uses
    ///     now.
    /// </summary>
    public static bool IsLobbyServer(string host, int port) => ServerEndpoint.Of(host, port) == LobbyEndpoint;

    /// <summary>The lobby server as a <see cref="ServerEndpoint" />: the folder of its caches and of its world files (BRIG-58).</summary>
    internal static ServerEndpoint LobbyEndpoint => ServerEndpoint.Of(LobbyHost, LobbyPort);

    /// <summary>
    ///     True when two endpoints name the same server: the same <see cref="ServerEndpoint" /> (the host in its
    ///     <see cref="ServerProfileKey.HostForm" />, with no letter case, and the port), so the server is the same when its
    ///     cache folder is the same.
    /// </summary>
    internal static bool IsSameServer(string host, int port, string otherHost, int otherPort)
        => ServerEndpoint.Of(host, port) == ServerEndpoint.Of(otherHost, otherPort);

    /// <summary>
    ///     Makes <paramref name="host" />:<paramref name="port" /> the lobby server. Returns false, and changes
    ///     nothing, when it is the server that the client uses now. The caller moves the server caches
    ///     (<c>ChaosGame</c>).
    /// </summary>
    internal static bool SetLobbyServer(string host, int port)
    {
        if (IsLobbyServer(host, port))
            return false;

        LobbyHost = host.Trim();
        LobbyPort = port;

        return true;
    }

    private static string? FirstNonBlank(string? primary, string? fallback)
    {
        if (!string.IsNullOrWhiteSpace(primary))
            return primary;

        return string.IsNullOrWhiteSpace(fallback) ? null : fallback;
    }

    private static int ParsePort(string? value)
        => int.TryParse(value, out var p) && SavedServer.IsValidPort(p) ? p : LauncherConfig.DEFAULT_PORT;

    /// <summary>The environment variable that turns on the dev modules (BRIG-29).</summary>
    internal const string DEV_MODULES_VARIABLE = "BRIGID_DEV_MODULES";

    /// <summary>Sets <see cref="DevModulesEnabled" />, for the tests; null reads the environment variable again. A test puts it back when it ends.</summary>
    internal static void SetDevModulesEnabledForTests(bool? enabled) => DevModulesOverride = enabled;

    internal static bool IsTruthy(string? value)
    {
        var v = value?.Trim();

        return !string.IsNullOrEmpty(v)
               && (v.Equals("1", StringComparison.Ordinal)
                   || v.Equals("true", StringComparison.OrdinalIgnoreCase)
                   || v.Equals("yes", StringComparison.OrdinalIgnoreCase));
    }
}
