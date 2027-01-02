namespace Brigid.Data;

/// <summary>
///     Resolves the per-user, writable application-data locations Brigid owns, following the house standard shared by
///     the Erisco toolset: <c>%LOCALAPPDATA%\Erisco\&lt;appname&gt;</c> on Windows, <c>~/Library/Application Support/Erisco/&lt;appname&gt;</c>
///     on macOS and <c>~/.config/Erisco/&lt;appname&gt;</c> on Linux. These are deliberately <em>separate</em> from the retail Dark Ages <c>.dat</c> install
///     (<see cref="DataContext.DataPath" />): they hold Brigid-owned content (modern <c>.datf</c> asset packs) and the
///     launcher config, neither of which should be coupled to whichever game-data folder the user points at.
/// </summary>
/// <remarks>
///     Lives in <c>Brigid.Data</c> (the lowest layer) so both the data layer (asset-pack discovery) and the client
///     layer (launcher config) can resolve the same roots without a reverse dependency.
/// </remarks>
public static class AppPaths
{
    //the case is part of the standard: every Electron sibling writes "Erisco", and Linux keeps "erisco" a separate folder
    private const string VENDOR = "Erisco";
    private const string APP_NAME = "Brigid";

    //the lower-case vendor folder Brigid wrote before it matched the standard; read only to migrate from
    private const string LEGACY_VENDOR = "erisco";

    /// <summary>The environment variable that puts <see cref="AppRoot" /> in another folder (BRIG-184).</summary>
    public const string APP_ROOT_VARIABLE = "BRIGID_APP_ROOT";

    //read one time: every path below is relative to it, so it must not change while the client runs. Only the tests set it
    //again (SetAppRootOverrideForTests)
    private static string? AppRootOverride = ResolveAppRootOverride(Environment.GetEnvironmentVariable(APP_ROOT_VARIABLE));

    /// <summary>Sets the folder that <c>BRIGID_APP_ROOT</c> gives, or null for none, for the tests.</summary>
    internal static void SetAppRootOverrideForTests(string? root) => AppRootOverride = ResolveAppRootOverride(root);

    /// <summary>Sets the folder of <c>BRIGID_APP_ROOT</c> again from the environment, as at the start, for the tests.</summary>
    internal static void ResetAppRootOverrideForTests() => SetAppRootOverrideForTests(Environment.GetEnvironmentVariable(APP_ROOT_VARIABLE));

    /// <summary>
    ///     True when <c>BRIGID_APP_ROOT</c> gives <see cref="AppRoot" />. The smoke tests set it, so that a run never reads
    ///     or writes the developer's own settings. With it set, no migration into <see cref="AppRoot" /> runs: the folder
    ///     has only what the test put in it, and the client does not ask GitHub for a new release.
    /// </summary>
    public static bool IsAppRootOverridden => AppRootOverride is not null;

    /// <summary>
    ///     The folder that a migration reads a legacy file from: <paramref name="folder" />, or null when
    ///     <c>BRIGID_APP_ROOT</c> is set, so a temporary app folder starts with only what the test put in it. An empty folder
    ///     is null too. Each migration into <see cref="AppRoot" /> takes its source through this.
    /// </summary>
    public static string? LegacySource(string? folder) => IsAppRootOverridden || string.IsNullOrEmpty(folder) ? null : folder;

    /// <summary>The full path that <paramref name="value" /> gives, or null when it is empty.</summary>
    internal static string? ResolveAppRootOverride(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : Path.GetFullPath(value.Trim());

    /// <summary>
    ///     <c>%LOCALAPPDATA%\Erisco</c> on Windows; <c>~/Library/Application Support/Erisco</c> on macOS;
    ///     <c>~/.config/Erisco</c> (or <c>$XDG_CONFIG_HOME/Erisco</c>) on Linux. The platform split is deliberate: .NET maps
    ///     <see cref="Environment.SpecialFolder.LocalApplicationData" /> to <c>~/.local/share</c> on Linux, but the standard
    ///     targets <c>~/.config</c>, which is <see cref="Environment.SpecialFolder.ApplicationData" /> there. On Windows that
    ///     same enum is roaming <c>%APPDATA%</c>, so we use <c>LocalApplicationData</c> instead. Since .NET 8 both give
    ///     <c>~/Library/Application Support</c> on macOS. The path is read with
    ///     <see cref="Environment.SpecialFolderOption.DoNotVerify" />: without it, .NET gives an empty path for a folder that
    ///     does not exist yet (a Linux account with no <c>~/.config</c>), and every setting would go to the install folder.
    /// </summary>
    public static string VendorRoot => Path.Combine(VendorBaseDirectory, VENDOR);

    private static string VendorBaseDirectory
    {
        get
        {
            var special = OperatingSystem.IsWindows()
                ? Environment.SpecialFolder.LocalApplicationData
                : Environment.SpecialFolder.ApplicationData;

            var baseDir = Environment.GetFolderPath(special, Environment.SpecialFolderOption.DoNotVerify);

            //GetFolderPath returns "" when the special folder is undefined (stripped-env / service contexts, or
            //Unix with HOME unset). Path.Combine("", VENDOR) would yield a CWD-relative "Erisco" that scatters
            //config and packs across whatever directory the process launched from; anchor to the install dir instead.
            if (string.IsNullOrEmpty(baseDir))
                baseDir = AppContext.BaseDirectory;

            return baseDir;
        }
    }

    /// <summary>
    ///     Moves the user's data from <c>erisco/Brigid</c> to <c>Erisco/Brigid</c> on a file system that keeps the two
    ///     names apart (Linux), so an existing user keeps their config, profiles, keybinds and packs. Call it once at
    ///     startup, before anything reads <see cref="AppRoot" />. Writes the result to <see cref="DataDiagnostics.Log" />.
    /// </summary>
    public static void MigrateLegacyVendorFolder()
    {
        if (IsAppRootOverridden)
        {
            DataDiagnostics.Log?.Invoke($"[paths] {APP_ROOT_VARIABLE} is set: the app folder is {AppRoot}, and no folder migration runs");

            return;
        }

        var result = MigrateLegacyVendorFolder(VendorBaseDirectory);

        if (result.Moved.Count > 0)
            DataDiagnostics.Log?.Invoke($"[paths] moved {string.Join(", ", result.Moved)} from {result.From} to {result.To}");

        if (result.LeftInPlace.Count > 0)
            DataDiagnostics.Log?.Invoke(
                $"[paths] left {string.Join(", ", result.LeftInPlace)} in {result.From}, because {result.To} already has them or the move failed");
    }

    /// <summary>
    ///     Moves each entry of <c>{baseDir}/erisco/Brigid</c> that <c>{baseDir}/Erisco/Brigid</c> does not already have,
    ///     then removes the old folders when they are empty. An entry that the new folder already has stays where it is.
    ///     The move is per entry because elatha installs the binaries in <c>Erisco/Brigid/app</c>, so the new folder can
    ///     exist before the user's data moves.
    /// </summary>
    internal static VendorFolderMigration MigrateLegacyVendorFolder(string baseDir)
    {
        var legacyVendor = Path.Combine(baseDir, LEGACY_VENDOR);
        var legacyApp = Path.Combine(legacyVendor, APP_NAME);
        var app = Path.Combine(baseDir, VENDOR, APP_NAME);
        var nothing = new VendorFolderMigration(legacyApp, app, [], []);

        //no lower-case folder on disk
        if (!HasDirectoryNamedExactly(baseDir, LEGACY_VENDOR))
            return nothing;

        //a file system that ignores case: the two names are one folder
        if (!HasDirectoryNamedExactly(baseDir, VENDOR) && Directory.Exists(Path.Combine(baseDir, VENDOR)))
            return nothing;

        string[] entries = [];

        if (!Directory.Exists(legacyApp)
            || !DataDiagnostics.Try(() => entries = Directory.GetFileSystemEntries(legacyApp), "list the legacy Brigid folder")
            || !DataDiagnostics.Try(() => Directory.CreateDirectory(app), "create the Brigid folder"))
            return nothing;

        var moved = new List<string>();
        var leftInPlace = new List<string>();

        foreach (var source in entries.Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(source);
            var target = Path.Combine(app, name);

            if (!Path.Exists(target) && DataDiagnostics.Try(() => MoveEntry(source, target), $"move {name}"))
                moved.Add(name);
            else
                leftInPlace.Add(name);
        }

        RemoveIfEmpty(legacyApp);
        RemoveIfEmpty(legacyVendor);

        return new VendorFolderMigration(legacyApp, app, moved, leftInPlace);
    }

    private static void MoveEntry(string source, string target)
    {
        if (Directory.Exists(source))
            Directory.Move(source, target);
        else
            File.Move(source, target);
    }

    private static void RemoveIfEmpty(string directory)
        => DataDiagnostics.Try(
            () =>
            {
                if (Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
                    Directory.Delete(directory);
            },
            $"remove the empty folder {directory}");

    private static bool HasDirectoryNamedExactly(string parent, string name)
    {
        var found = false;

        DataDiagnostics.Try(
            () => found = DirectoryEntries.FindName(
                              parent,
                              name,
                              StringComparison.Ordinal,
                              DirectoryEntryKind.Directories) is not null,
            $"list {parent}");

        return found;
    }

    /// <summary>
    ///     <c>{VendorRoot}/Brigid</c> — the root of all per-user state Brigid writes, or the folder that
    ///     <c>BRIGID_APP_ROOT</c> gives.
    /// </summary>
    public static string AppRoot => AppRootOverride ?? Path.Combine(VendorRoot, APP_NAME);

    /// <summary><c>{AppRoot}/assets</c> — where modern <c>.datf</c> asset packs are discovered.</summary>
    public static string AssetsDir => Path.Combine(AppRoot, "assets");

    /// <summary>
    ///     <c>{AssetsDir}/themes</c> — the <c>ui_theme</c> packs that the player installed in the client (BRIG-133). A
    ///     launcher that manages <see cref="AssetsDir" /> leaves this folder alone.
    /// </summary>
    public static string ThemesDir => Path.Combine(AssetsDir, "themes");

    /// <summary><c>{AppRoot}/config.json</c> — the launcher configuration file.</summary>
    public static string ConfigFile => Path.Combine(AppRoot, "config.json");

    /// <summary>
    ///     <c>{AppRoot}/brigid.cfg</c> — global client settings (volume, font, option toggles), formerly written as
    ///     <c>Darkages.cfg</c> inside the game-data folder. Client-wide, not per-server/character.
    /// </summary>
    public static string SettingsFile => Path.Combine(AppRoot, "brigid.cfg");

    /// <summary>
    ///     <c>{AppRoot}/keybinds.json</c> — the keybind overrides. Client-wide, not per character. Clients before BRIG-184
    ///     wrote it in the game data folder; <c>Keybinds.Load</c> moves that file here one time.
    /// </summary>
    public static string KeybindsFile => Path.Combine(AppRoot, "keybinds.json");

    /// <summary>
    ///     <c>{AppRoot}/profiles</c> — root of per-server, per-character config. Individual character config lives under
    ///     <c>{ProfilesDir}/{serverKey}/{character}</c> (see <see cref="ProfileDir" />), keyed by server so the same
    ///     character name on different servers no longer collides.
    /// </summary>
    public static string ProfilesDir => Path.Combine(AppRoot, "profiles");

    /// <summary><c>{AppRoot}/screenshots</c> — captured screenshots (<c>lod*</c> on retail, <c>hyb*</c> otherwise).</summary>
    public static string ScreenshotsDir => Path.Combine(AppRoot, "screenshots");

    /// <summary>
    ///     <c>{AppRoot}/devmodules</c> — the developer tools that the client loads when <c>BRIGID_DEV_MODULES</c> is set
    ///     (BRIG-29). A dev module never ships to players.
    /// </summary>
    public static string DevModulesDir => Path.Combine(AppRoot, "devmodules");

    /// <summary>
    ///     The folder of the server caches (metafiles and maps): the <see cref="ServerEndpoint.Key" /> of the lobby server,
    ///     which <see cref="SetServerScope" /> sets at the asset load and at each change of the lobby server. Before that,
    ///     a neutral folder, so a path read early never lands at the root of the caches.
    /// </summary>
    private const string DEFAULT_SERVER_SCOPE = "default";

    private static string ServerScope = DEFAULT_SERVER_SCOPE;

    //the cache roots of the clients before BRIG-58: one scope for every host whose name contained "hybrasyl", and no port
    private static readonly string[] LegacyServerCacheFolders = ["metafile", "maps"];

    /// <summary>
    ///     Gives the server caches the folder of <paramref name="endpoint" />. A server sends its metafiles and maps under
    ///     names that every server uses (<c>ItemInfo0</c>, <c>lod500.map</c>), and the cache checks are checksums that the
    ///     server sends, so a cache that two servers share lets one server put data in the cache of the other (BRIG-58).
    /// </summary>
    public static void SetServerScope(ServerEndpoint endpoint) => ServerScope = endpoint.Key;

    /// <summary>Gives the server caches the neutral folder of the start again, for the tests.</summary>
    internal static void ResetServerScopeForTests() => ServerScope = DEFAULT_SERVER_SCOPE;

    //{AppRoot}/servers: the server caches, one folder for each lobby endpoint
    private static string ServersDir => Path.Combine(AppRoot, "servers");

    /// <summary>
    ///     <c>{AppRoot}/servers/{endpoint}/metafile</c> — cache of server-sent metafiles (disposable).
    ///     <see cref="MetaFileSync" /> writes a file only when the client requested it and its CRC-32 matches the checksum in
    ///     the data packet.
    /// </summary>
    public static string MetaFileDir => Path.Combine(ServersDir, ServerScope, "metafile");

    /// <summary>
    ///     <c>{AppRoot}/servers/{endpoint}/maps</c> — cache of downloaded map files (disposable), in the folder of the
    ///     lobby endpoint with its metafiles.
    /// </summary>
    public static string MapsDir => Path.Combine(ServersDir, ServerScope, "maps");

    /// <summary>
    ///     Deletes the cache roots of the clients before BRIG-58 (<c>{AppRoot}/metafile</c> and <c>{AppRoot}/maps</c>), whose
    ///     folders other servers could write. The caches are disposable, and each server sends its files again. A folder
    ///     that cannot be deleted is logged and stays, and the client does not read it. Returns the folders it deleted.
    ///     While <c>BRIGID_APP_ROOT</c> is set it deletes nothing: that folder is the player's choice, and its
    ///     <c>maps</c> and <c>metafile</c> folders can be another program's (a Dark Ages folder has both). It also deletes
    ///     nothing in a folder that has a game archive: a player can unpack Dark Ages in the app folder.
    /// </summary>
    public static IReadOnlyList<string> RemoveLegacyServerCaches()
        => IsAppRootOverridden ? [] : RemoveLegacyServerCachesIn(AppRoot);

    /// <summary>Deletes the cache roots of the clients before BRIG-58 in <paramref name="root" />, for the tests.</summary>
    internal static IReadOnlyList<string> RemoveLegacyServerCachesIn(string root)
    {
        var folders = LegacyServerCacheFolders.Where(name => Directory.Exists(Path.Combine(root, name))).ToArray();

        if ((folders.Length == 0) || HasGameArchive(root))
            return [];

        return folders
            .Where(name => DataDiagnostics.Try(() => Directory.Delete(Path.Combine(root, name), recursive: true), $"delete the old {name} cache"))
            .ToArray();
    }

    //a folder that cannot be read counts as a game folder, so nothing in it is deleted
    private static bool HasGameArchive(string root)
    {
        var found = false;
        var read = DataDiagnostics.Try(() => found = DatArchiveFiles.Keys.Any(key => File.Exists(DatArchiveFiles.PathOf(root, key))), $"look for a game archive in {root}");

        return found || !read;
    }

    /// <summary>The per-character config directory for a server profile: <c>{ProfilesDir}/{serverKey}/{character}</c>.</summary>
    public static string ProfileDir(string serverKey, string character) => Path.Combine(ProfilesDir, serverKey, character);
}

/// <summary>The result of <see cref="AppPaths.MigrateLegacyVendorFolder(string)" />.</summary>
internal sealed record VendorFolderMigration(string From, string To, IReadOnlyList<string> Moved, IReadOnlyList<string> LeftInPlace);
