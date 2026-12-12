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

    /// <summary>Lobby server port. Defaults to 2610.</summary>
    public static int LobbyPort { get; private set; } = 2610;

    /// <summary>
    ///     True when the connected lobby host is Kru's retail Dark Ages (e.g. <c>da0.kru.com</c>). Kru's login notice uses a
    ///     legacy fixed-width, TAB-delimited layout with literal "." spacer lines that must be reflowed for display; Hybrasyl
    ///     (and other modern hosts) send clean newline-delimited notices that should be shown verbatim. Used to gate the
    ///     retail-only notice normalization.
    /// </summary>
    public static bool IsCursed => ServerProfileKey.IsRetail(LobbyHost);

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

    static GlobalSettings() => InitializeCore();

    private static void InitializeCore()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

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

        var envHost = Environment.GetEnvironmentVariable("DA_HOST");
        var envPort = Environment.GetEnvironmentVariable("DA_HOST_PORT");
        var envPath = Environment.GetEnvironmentVariable("DA_ASSET_PATH")?.Trim();
        var savedPath = LauncherConfig.AssetPath?.Trim();
        var envNoLauncher = IsTruthy(Environment.GetEnvironmentVariable("DA_NO_LAUNCHER"));
        var envHostSet = !string.IsNullOrWhiteSpace(envHost);

        var start = DecideStart(
            envHostSet,
            DataContext.IsValidDataDirectory(envPath) ? envPath : null,
            envNoLauncher,
            DataContext.IsValidDataDirectory(savedPath) ? savedPath : null,
            LauncherConfig.ShowLauncherAtStart);

        ShowLauncher = start.ShowLauncher;
        DataPath = start.DataFolder ?? FirstNonBlank(envPath, savedPath) ?? "";

        if (!start.ShowLauncher)
        {
            var server = LauncherConfig.GetSelectedServer();
            LobbyHost = envHostSet ? envHost! : (server?.Host ?? LauncherConfig.DEFAULT_HOST);
            LobbyPort = envHostSet ? ParsePort(envPort) : (server?.Port ?? LauncherConfig.DEFAULT_PORT);
        }

        NoticeDebugLog.Write(
            $"connection config resolved: showLauncher={ShowLauncher} ({start.Reason}), "
            + $"host={(string.IsNullOrEmpty(LobbyHost) ? "(unset)" : LobbyHost)}:{LobbyPort}, "
            + $"assetPath={(string.IsNullOrEmpty(DataPath) ? "(unset)" : DataPath)} "
            + $"(DA_HOST={envHost ?? "(unset)"}, DA_HOST_PORT={envPort ?? "(unset)"}, DA_ASSET_PATH={envPath ?? "(unset)"}, "
            + $"DA_NO_LAUNCHER={(envNoLauncher ? "1" : "(unset)")}, ShowLauncherAtStart={LauncherConfig.ShowLauncherAtStart})");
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
    ///     </list>
    ///     Pure, for the tests: each folder argument is null when it is not valid.
    /// </summary>
    internal static StartDecision DecideStart(bool envHostSet, string? validEnvFolder, bool envNoLauncher, string? validSavedFolder, bool showAtStart)
    {
        var folder = validEnvFolder ?? validSavedFolder;

        if (folder is null)
            return new StartDecision(true, null, "no-valid-data-folder");

        if (envHostSet && validEnvFolder is not null)
            return new StartDecision(false, folder, "env");

        if (envNoLauncher)
            return new StartDecision(false, folder, "env-no-launcher");

        return showAtStart ? new StartDecision(true, folder, "show-at-start") : new StartDecision(false, folder, "set-up");
    }

    /// <summary>
    ///     Loads the data archives and repositories for the resolved <see cref="DataPath" />, then initializes the
    ///     asset-derived color tables (<see cref="LegendColors" /> reads <c>legend.pal</c> via <c>LegendPalette</c>, so it
    ///     must run after the data context). Must be called exactly once, after a usable asset path is known. Separated
    ///     from the static constructor so the launcher screen can run (and render) before any asset is loaded.
    /// </summary>
    public static void InitializeAssetData()
    {
        DataContext.Initialize(ClientVersion, DataPath);

        LegendColors.Initialize();
        TextColors.Initialize();
    }

    /// <summary>
    ///     True when <paramref name="host" /> and <paramref name="port" /> name the lobby server that the client uses
    ///     now.
    /// </summary>
    public static bool IsLobbyServer(string host, int port) => IsSameServer(host, port, LobbyHost, LobbyPort);

    /// <summary>
    ///     True when two endpoints name the same server. A host name compares with no letter case and no outer spaces.
    /// </summary>
    internal static bool IsSameServer(string host, int port, string otherHost, int otherPort)
        => (port == otherPort) && string.Equals(host.Trim(), otherHost.Trim(), StringComparison.OrdinalIgnoreCase);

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
        => int.TryParse(value, out var p) && ServerEntry.IsValidPort(p) ? p : LauncherConfig.DEFAULT_PORT;

    private static bool IsTruthy(string? value)
    {
        var v = value?.Trim();

        return !string.IsNullOrEmpty(v)
               && (v.Equals("1", StringComparison.Ordinal)
                   || v.Equals("true", StringComparison.OrdinalIgnoreCase)
                   || v.Equals("yes", StringComparison.OrdinalIgnoreCase));
    }
}
