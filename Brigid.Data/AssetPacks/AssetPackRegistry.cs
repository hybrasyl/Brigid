#region
using System.IO.Compression;
using System.Text.Json;
using SkiaSharp;
#endregion

namespace Brigid.Data.AssetPacks;

/// <summary>
///     Discovers and registers <c>.datf</c> asset packs from the per-user Erisco assets directory
///     (<see cref="AppPaths.AssetsDir" />) at startup. Packs are identified by the <c>content_type</c> field in their
///     embedded <c>_manifest.json</c>. Missing manifests, malformed JSON, or unsupported schema versions cause the pack
///     to be skipped with a warning rather than failing startup.
///     <para>
///     A content type can have several packs. The registry keeps them in order of the manifest <c>priority</c>, the
///     highest first; packs with the same priority stay in registration order, and the registry registers the files in
///     file-name order (ordinal, case ignored), so the order is the same on every OS. A lookup asks for a key (an id, a
///     name) and tries each pack of the type in that order: a pack that has no entry for the key, or whose entry does
///     not decode, passes the lookup to the next pack, and after the last pack the caller uses legacy art. So when two
///     packs cover the same key, the pack with the higher priority wins, and at the same priority the pack that
///     registered first wins. A temporary pack, for example a holiday pack, uses a higher priority to replace the art
///     of the packs below it while it is installed. Registration logs a warning that names both packs, the shared keys
///     and the pack that a lookup asks first.
///     </para>
///     <para>
///     There are four kinds of lookup. For a key that is one image, the registry gives a <c>Read…</c> lookup that
///     decodes the image and asks the next pack when it is not found; its <see cref="PackRead" /> follows <see
///     cref="PackWalk" />, so a caller keeps a fallback for good only for <see cref="PackRead.Missing" />. For a key
///     with several values that must come from one pack (a creature: its frames, its pair count and its bounding box;
///     an ambient bed: its sound and its loop flag), the first pack that covers the key owns it (<see
///     cref="GetCreaturePackFor" />, <see cref="GetAmbientPackFor" />), and an entry of that pack that does not decode
///     shows the placeholder or gives no bed. When only the caller can tell whether an entry works, or must keep a
///     second decision with the pack that answered, the caller goes through the ordered <c>…Packs</c> sequence itself:
///     audio, which SDL decodes, and items, whose dye the pack that gives the image decides (<c>ItemIconSource</c>). A
///     UI theme is the fourth kind: themes are alternatives, not layers, so one theme is active (<see
///     cref="GetUiThemePack" />) and a part that it does not have takes the flat look, never the part of another theme.
///     </para>
///     <para>
///     Adding a new pack type is one factory entry in <see cref="Factories" /> plus its typed accessors.
///     </para>
/// </summary>
public static class AssetPackRegistry
{
    internal const int SUPPORTED_SCHEMA_VERSION = 1;
    private const string MANIFEST_ENTRY_NAME = "_manifest.json";
    internal const string UI_THEME = "ui_theme";

    //a larger manifest is a damaged or hostile pack
    private const long MAX_MANIFEST_BYTES = 1024 * 1024;

    //the pre-Erisco pack location, relative to the retail data path. Packs found here are migrated once into
    //AppPaths.AssetsDir on first launch after the move, smoothing existing manual installs.
    private const string LEGACY_PACK_SUBFOLDER = "hybrasyl-data";

    //sentinel dropped in the assets dir after the one-and-only legacy-migration attempt. Gates migration on
    //"has it ever run" instead of "is the dir empty", so (a) a launcher-placed pack of one type no longer blocks
    //migrating legacy packs of other types, and (b) clearing the assets dir to force a launcher re-fetch never
    //resurrects stale legacy packs. Not a .datf, so pack discovery ignores it.
    private const string MIGRATION_MARKER_NAME = ".legacy-migrated";

    //the SearchOption overload matches with MatchCasing.PlatformDefault, which is case-sensitive on Linux and so
    //missed a pack named Wood.DATF there. The other options keep that overload's behaviour.
    private static readonly EnumerationOptions PackFileSearch = new()
    {
        MatchCasing = MatchCasing.CaseInsensitive,
        AttributesToSkip = 0,
        IgnoreInaccessible = false
    };

    //factories know how to build each pack type from a (ZipArchive, AssetPackManifest) pair. Adding a new content
    //type = add one line here + write the pack class. Keyed by manifest.content_type.
    private static readonly Dictionary<string, Func<ZipArchive, AssetPackManifest, IAssetPack>> Factories = new()
    {
        ["ability_icons"] = static (a, m) => new IconPack(a, m),
        ["nation_badges"] = static (a, m) => new NationBadgePack(a, m),
        ["item_icons"]          = static (a, m) => new ItemPack(a, m),
        ["npc_portraits"]       = static (a, m) => new NpcPortraitPack(a, m),
        ["static_tiles"]        = static (a, m) => new StaticTilePack(a, m),
        ["legend_mark_icons"]   = static (a, m) => new LegendMarkIconPack(a, m),
        ["ui_sprite_overrides"] = static (a, m) => new UiSpriteOverridePack(a, m),
        ["creature_sprites"]    = static (a, m) => new CreaturePack(a, m),
        ["music"]               = static (a, m) => new MusicPack(a, m),
        ["sound_effects"]       = static (a, m) => new SfxPack(a, m),
        ["ambient_sounds"]      = static (a, m) => new AmbientPack(a, m),
        ["world_maps"]          = static (a, m) => new WorldMapPack(a, m),
        ["town_maps"]           = static (a, m) => new TownMapPack(a, m),
        [UI_THEME]              = static (a, m) => new UiThemePack(a, m)
    };

    //the number of shared keys that an overlap warning names
    private const int OVERLAP_KEYS_SHOWN = 5;

    //registered packs keyed by manifest.content_type: the highest priority first, then in registration order. a
    //lookup tries them in this order, so the first pack that covers a key wins
    private static readonly Dictionary<string, List<IAssetPack>> Packs = new();
    private static bool Initialized;

    //the file of each registered theme that the player installed (AppPaths.ThemesDir), by its pack_id, with its size and
    //write time: another client can put a new version at the same path
    private static readonly Dictionary<string, (string Path, FileStamp? Stamp)> PlayerThemeFiles = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///     The assets folder when <see cref="Initialize" /> could not list it, so the client runs with no packs; else null.
    ///     The main menu shows an alert for it.
    /// </summary>
    public static string? UnlistableFolder { get; private set; }

    //the pack_id of the theme that the player selected, or null for the first theme. The active theme is a field, as
    //ThemeArt asks for it on each draw
    private static string? SelectedUiThemeId;
    private static UiThemePack? ActiveUiTheme;

    /// <summary>The <c>UiTheme</c> selection that makes no theme active: the flat look, with themes installed.</summary>
    public const string NO_UI_THEME = "none";

    /// <summary>
    ///     Scans <see cref="AppPaths.AssetsDir" /> for <c>*.datf</c> files and registers each pack by its declared
    ///     content type. Ensures the directory exists and migrates any legacy <c>{DataPath}/hybrasyl-data/</c> packs
    ///     into it once. Idempotent; subsequent calls are no-ops. An empty/absent directory is a clean no-op — renderers
    ///     then fall through to legacy assets.
    /// </summary>
    public static void Initialize()
    {
        if (Initialized)
            return;

        Initialized = true;

        InitializeFrom(AppPaths.AssetsDir, EnumeratePackFiles);
        RegisterPlayerThemes(AppPaths.ThemesDir);
    }

    /// <summary>
    ///     Registers the themes that the player installed, after every pack of the assets folder, so a pack that a launcher
    ///     placed keeps its <c>pack_id</c>. A pack of another type in this folder is skipped with a warning.
    /// </summary>
    internal static void RegisterPlayerThemes(string themesDir)
    {
        foreach (var path in ListPacks(themesDir))
            RegisterPlayerTheme(path);
    }

    /// <summary>Registers one theme file of the player. False when the registry refused it.</summary>
    internal static bool RegisterPlayerTheme(string path)
    {
        if (TryRegisterPack(Path.GetFileName(path), () => ZipFile.OpenRead(path), UI_THEME) is not { } manifest)
            return false;

        PlayerThemeFiles[manifest.PackId] = (path, FileLinks.StampOf(path));
        PlaceByFileName(manifest.PackId, path);

        return true;
    }

    //registration puts a pack after the others of its priority. A theme goes before the player's themes whose file name is
    //later, so the order, and the theme that Automatic takes, is the same as after the next start
    private static void PlaceByFileName(string packId, string path)
    {
        var themes = Packs[UI_THEME];
        var index = IndexOfTheme(themes, packId);
        var theme = themes[index];

        var place = themes.FindIndex(other => (other.Manifest.Priority == theme.Manifest.Priority)
                                              && PlayerThemeFiles.TryGetValue(other.Manifest.PackId, out var file)
                                              && (CompareFileNames(path, file.Path) < 0));

        if ((place < 0) || (place > index))
            return;

        themes.RemoveAt(index);
        themes.Insert(place, theme);
        UpdateActiveUiTheme();
    }

    private static int IndexOfTheme(List<IAssetPack> themes, string packId)
        => themes.FindIndex(pack => string.Equals(pack.Manifest.PackId, packId, StringComparison.OrdinalIgnoreCase));

    /// <summary>True when the registered theme <paramref name="packId" /> is one that the player installed, so the client can remove it.</summary>
    public static bool IsPlayerTheme(string? packId) => packId is not null && PlayerThemeFiles.ContainsKey(packId);

    /// <summary>
    ///     Removes a theme that the player installed, and its file. When it was the selected theme, the selection is
    ///     Automatic after. False, with no change, when the file cannot be deleted (another client can have it open) or the
    ///     player did not install the theme. Call it on the game thread: the archive closes at once.
    /// </summary>
    public static bool RemovePlayerTheme(string packId)
    {
        if (!PlayerThemeFiles.TryGetValue(packId, out var file) || !Packs.TryGetValue(UI_THEME, out var themes))
            return false;

        //the pack holds its file open, so it closes first
        var index = IndexOfTheme(themes, packId);
        themes[index].Dispose();
        themes.RemoveAt(index);
        PlayerThemeFiles.Remove(packId);

        //a file with another stamp is not the one that the player asked to remove: another client put it there
        var isSameFile = false;

        var deleted = DataDiagnostics.Try(() =>
        {
            isSameFile = FileLinks.StampOf(file.Path) is not { } stamp || (stamp == file.Stamp);

            if (isSameFile)
                File.Delete(file.Path);
        }, $"delete the theme {file.Path}") && isSameFile;

        if (!deleted)
            RegisterPlayerTheme(file.Path);
        else if (string.Equals(SelectedUiThemeId, packId, StringComparison.OrdinalIgnoreCase))
            SelectedUiThemeId = null;

        UpdateActiveUiTheme();

        return deleted;
    }

    //the pack files of a folder in registration order; none when it does not exist or cannot be listed
    private static List<string> ListPacks(string dir)
    {
        if (!Directory.Exists(dir))
            return [];

        try
        {
            return [.. InRegistrationOrder(EnumeratePackFiles(dir))];
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogWarning($"cannot list the folder '{dir}' for the themes: {ex.Message}");

            return [];
        }
    }

    /// <summary>
    ///     Registers the packs in <paramref name="packDir" />, as <paramref name="enumerate" /> lists them. A folder that
    ///     cannot be listed logs one warning, and the client starts with no packs. Internal for the tests, which give a
    ///     listing that fails.
    /// </summary>
    internal static void InitializeFrom(string packDir, Func<string, IEnumerable<string>> enumerate)
    {
        try
        {
            Directory.CreateDirectory(packDir);
        } catch (Exception ex)
        {
            //best effort — if the dir can't be created, the check below finds no folder and the client starts with no packs
            LogWarning($"cannot create the asset-pack folder '{packDir}': {ex.GetType().Name}: {ex.Message}");
        }

        TryMigrateLegacyPacks(packDir);

        if (!Directory.Exists(packDir))
        {
            LogInfo($"no asset-pack folder at '{packDir}'; skipping pack discovery");

            return;
        }

        List<string> paths;

        try
        {
            paths = [.. InRegistrationOrder(enumerate(packDir))];
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogWarning($"cannot list the asset-pack folder '{packDir}', so the client starts with no packs: {ex.Message}");
            UnlistableFolder = packDir;

            return;
        }

        var registeredBefore = RegisteredCount;

        foreach (var path in paths)
            TryRegisterPack(Path.GetFileName(path), () => ZipFile.OpenRead(path));

        if (paths.Count == 0)
        {
            LogInfo($"asset-pack folder '{packDir}' contains no .datf files");

            return;
        }

        LogInfo($"registered {RegisteredCount - registeredBefore} asset pack(s) from '{packDir}'");
    }

    /// <summary>
    ///     One-time, best-effort copy of legacy <c>{DataPath}/hybrasyl-data/*.datf</c> packs into
    ///     <paramref name="assetsDir" />, run at most once ever (gated by <see cref="MIGRATION_MARKER_NAME" />). A
    ///     per-file <c>File.Exists</c> skip means launcher-placed content is never clobbered, so the whole set can
    ///     migrate even when a pack of some other type already lives here. Packs are normally managed by the launcher;
    ///     this only smooths existing manual installs. Never throws.
    /// </summary>
    private static void TryMigrateLegacyPacks(string assetsDir)
    {
        if (AppPaths.LegacySource(DataContext.DataPath) is not { } dataPath)
            return;

        var legacyDir = Path.Combine(dataPath, LEGACY_PACK_SUBFOLDER);

        try
        {

            var marker = Path.Combine(assetsDir, MIGRATION_MARKER_NAME);

            //already attempted once — never run again, even if the assets dir was later cleared
            if (File.Exists(marker))
                return;

            if (Directory.Exists(legacyDir))
            {
                Directory.CreateDirectory(assetsDir);

                var migrated = 0;

                foreach (var src in EnumeratePackFiles(legacyDir))
                {
                    var dst = Path.Combine(assetsDir, Path.GetFileName(src));

                    if (File.Exists(dst))
                        continue;

                    try
                    {
                        //copy to a temp sibling then move into place, so an interrupted copy never leaves a
                        //truncated .datf that would fail ZipFile.OpenRead on every subsequent launch. One locked
                        //or unreadable source skips just that pack instead of aborting the rest of the set.
                        var tmp = dst + ".tmp";
                        File.Copy(src, tmp, true);
                        File.Move(tmp, dst, true);
                        migrated++;
                    } catch
                    {
                        //skip this pack — a locked/unreadable source shouldn't block the others
                    }
                }

                if (migrated > 0)
                    LogInfo($"migrated {migrated} legacy asset pack(s) from '{legacyDir}' to '{assetsDir}'");
            }

            //drop the marker whether or not anything was found, so we don't re-scan the legacy dir every launch
            TryWriteMigrationMarker(marker);
        } catch (Exception ex)
        {
            //best effort — a failed migration just means nothing migrated; the launcher can re-fetch packs
            LogWarning($"cannot migrate the legacy asset packs from '{legacyDir}': {ex.GetType().Name}: {ex.Message}");
        }
    }

    private static void TryWriteMigrationMarker(string markerPath)
    {
        try
        {
            File.WriteAllText(markerPath, string.Empty);
        } catch
        {
            //non-fatal — worst case migration is re-attempted next launch, and per-file skips keep that idempotent
        }
    }

    /// <summary>The <c>ability_icons</c> packs, in lookup order.</summary>
    public static IEnumerable<IconPack> IconPacks => PacksOf<IconPack>("ability_icons");

    /// <summary>The <c>nation_badges</c> packs, in lookup order.</summary>
    public static IEnumerable<NationBadgePack> NationBadgePacks => PacksOf<NationBadgePack>("nation_badges");

    /// <summary>The <c>item_icons</c> packs, in lookup order.</summary>
    public static IEnumerable<ItemPack> ItemPacks => PacksOf<ItemPack>("item_icons");

    /// <summary>The <c>npc_portraits</c> packs, in lookup order.</summary>
    public static IEnumerable<NpcPortraitPack> NpcPortraitPacks => PacksOf<NpcPortraitPack>("npc_portraits");

    /// <summary>The <c>static_tiles</c> packs, in lookup order.</summary>
    public static IEnumerable<StaticTilePack> StaticTilePacks => PacksOf<StaticTilePack>("static_tiles");

    /// <summary>The <c>legend_mark_icons</c> packs, in lookup order.</summary>
    public static IEnumerable<LegendMarkIconPack> LegendMarkIconPacks => PacksOf<LegendMarkIconPack>("legend_mark_icons");

    /// <summary>The <c>ui_sprite_overrides</c> packs, in lookup order.</summary>
    public static IEnumerable<UiSpriteOverridePack> UiSpriteOverridePacks => PacksOf<UiSpriteOverridePack>("ui_sprite_overrides");

    /// <summary>The <c>creature_sprites</c> packs, in lookup order.</summary>
    public static IEnumerable<CreaturePack> CreaturePacks => PacksOf<CreaturePack>("creature_sprites");

    /// <summary>The <c>music</c> packs, in lookup order.</summary>
    public static IEnumerable<MusicPack> MusicPacks => PacksOf<MusicPack>("music");

    /// <summary>The <c>sound_effects</c> packs, in lookup order.</summary>
    public static IEnumerable<SfxPack> SfxPacks => PacksOf<SfxPack>("sound_effects");

    /// <summary>The <c>ambient_sounds</c> packs, in lookup order. A bed comes from <see cref="GetAmbientPackFor" />.</summary>
    public static IEnumerable<AmbientPack> AmbientPacks => PacksOf<AmbientPack>("ambient_sounds");

    /// <summary>The <c>world_maps</c> packs, in lookup order.</summary>
    public static IEnumerable<WorldMapPack> WorldMapPacks => PacksOf<WorldMapPack>("world_maps");

    /// <summary>The <c>town_maps</c> packs, in lookup order.</summary>
    public static IEnumerable<TownMapPack> TownMapPacks => PacksOf<TownMapPack>("town_maps");

    /// <summary>The installed <c>ui_theme</c> packs, in priority order. Only one is active; see <see cref="GetUiThemePack" />.</summary>
    public static IEnumerable<UiThemePack> UiThemePacks => PacksOf<UiThemePack>(UI_THEME);

    /// <summary>True when at least one <c>static_tiles</c> pack is registered. Lets the map preload skip its pack pass.</summary>
    public static bool HasStaticTilePacks => Packs.TryGetValue("static_tiles", out var list) && (list.Count > 0);

    /// <summary>The first <c>ability_icons</c> pack that decodes <c>{prefix}{id:D4}.png</c>. The caller owns the image.</summary>
    public static PackRead ReadIconImage(string prefix, int spriteId, out SKImage? image)
        => ReadFirstImage("ability_icons", (prefix, spriteId), static (IconPack pack, (string Prefix, int Id) key, out SKImage? img) => pack.ReadIconImage(key.Prefix, key.Id, out img), out image);

    /// <summary>The first <c>nation_badges</c> pack that decodes the badge. The caller owns the image.</summary>
    public static PackRead ReadBadgeImage(byte nationId, out SKImage? image)
        => ReadFirstImage("nation_badges", nationId, static (NationBadgePack pack, byte key, out SKImage? img) => pack.ReadBadgeImage(key, out img), out image);

    /// <summary>The first <c>npc_portraits</c> pack that gives a valid illustration for the key. The caller owns the image.</summary>
    public static PackRead ReadNpcIllustration(string portraitKey, out SKImage? image)
        => ReadFirstImage("npc_portraits", portraitKey, static (NpcPortraitPack pack, string key, out SKImage? img) => pack.ReadIllustration(key, out img), out image);

    /// <summary>The first <c>static_tiles</c> pack that decodes the floor tile. The caller owns the image.</summary>
    public static PackRead ReadFloorImage(int tileId, out SKImage? image)
        => ReadFirstImage("static_tiles", tileId, static (StaticTilePack pack, int key, out SKImage? img) => pack.ReadFloorImage(key, out img), out image);

    /// <summary>The first <c>static_tiles</c> pack that decodes the wall tile. The caller owns the image.</summary>
    public static PackRead ReadWallImage(int tileId, out SKImage? image)
        => ReadFirstImage("static_tiles", tileId, static (StaticTilePack pack, int key, out SKImage? img) => pack.ReadWallImage(key, out img), out image);

    /// <summary>The first <c>legend_mark_icons</c> pack that decodes the icon. The caller owns the image.</summary>
    public static PackRead ReadLegendMarkImage(byte iconId, out SKImage? image)
        => ReadFirstImage("legend_mark_icons", iconId, static (LegendMarkIconPack pack, byte key, out SKImage? img) => pack.ReadLegendMarkImage(key, out img), out image);

    /// <summary>
    ///     The first <c>ui_sprite_overrides</c> pack that decodes the frame. The key is the file name with its extension
    ///     and the frame, so one file can take frames from two packs. The caller owns the image.
    /// </summary>
    public static PackRead ReadUiSprite(string fileName, int frameIndex, out SKImage? image)
        => ReadFirstImage("ui_sprite_overrides", (fileName, frameIndex), static (UiSpriteOverridePack pack, (string File, int Frame) key, out SKImage? img) => pack.ReadSprite(key.File, key.Frame, out img), out image);

    /// <summary>The first <c>world_maps</c> pack that decodes the field background. The caller owns the image.</summary>
    public static PackRead ReadFieldImage(string fieldName, out SKImage? image)
        => ReadFirstImage("world_maps", fieldName, static (WorldMapPack pack, string key, out SKImage? img) => pack.ReadFieldImage(key, out img), out image);

    /// <summary>The first <c>town_maps</c> pack that decodes the town map. The caller owns the image.</summary>
    public static PackRead ReadTownMapImage(short mapId, out SKImage? image)
        => ReadFirstImage("town_maps", mapId, static (TownMapPack pack, short key, out SKImage? img) => pack.ReadTownMapImage(key, out img), out image);

    /// <summary>
    ///     The town map image of <paramref name="mapId" />, from the first <c>town_maps</c> pack that gives one, with the
    ///     projection that the same pack declares for it, or null (BRIG-202). A bad entry passes to the next pack.
    /// </summary>
    public static PackRead ReadTownMap(short mapId, out SKImage? image, out TownMapProjection? projection)
    {
        var walk = new PackWalk();

        foreach (var pack in TownMapPacks)
            if (walk.Take(pack.ReadTownMapImage(mapId, out image)))
            {
                projection = pack.ProjectionFor(mapId);

                return walk.Found;
            }

        image = null;
        projection = null;

        return walk.NotFound;
    }

    /// <summary>
    ///     The first <c>ambient_sounds</c> pack that has a bed for <paramref name="ambientId" />, or null. That pack owns
    ///     the bed: it gives the sound and the loop flag, so the two never come from different packs. An entry of that
    ///     pack that does not decode gives no bed, as an ambient bed has no legacy fallback.
    /// </summary>
    public static AmbientPack? GetAmbientPackFor(int ambientId)
    {
        if (!Packs.TryGetValue("ambient_sounds", out var list))
            return null;

        foreach (var pack in list)
            if (pack is AmbientPack ambient && ambient.Covers(ambientId))
                return ambient;

        return null;
    }

    /// <summary>
    ///     The first <c>creature_sprites</c> pack that covers <paramref name="spriteId" />, or null. That pack owns the
    ///     creature: it gives the frames, the pair count and the bounding box, so two packs never mix in one creature.
    /// </summary>
    public static CreaturePack? GetCreaturePackFor(int spriteId)
    {
        if (!Packs.TryGetValue("creature_sprites", out var list))
            return null;

        foreach (var pack in list)
            if (pack is CreaturePack creatures && creatures.Covers(spriteId))
                return creatures;

        return null;
    }

    /// <summary>
    ///     Returns the active UI theme: the installed pack whose <c>pack_id</c> the player selected with
    ///     <see cref="SelectUiTheme" />, else the first pack in <see cref="UiThemePacks" />, or null when no theme is
    ///     installed.
    /// </summary>
    public static UiThemePack? GetUiThemePack() => ActiveUiTheme;

    /// <summary>
    ///     Selects the active UI theme by its <c>pack_id</c> (case ignored); see <see cref="ResolveUiTheme" />. Call it
    ///     after <see cref="Initialize" />: a selection made before its pack registers takes effect when the pack
    ///     registers, but it first logs that the theme is not installed.
    /// </summary>
    public static void SelectUiTheme(string? packId)
    {
        SelectedUiThemeId = string.IsNullOrWhiteSpace(packId) ? null : packId;
        UpdateActiveUiTheme();

        if (SelectedUiThemeId is not null
            && !IsNoUiTheme(SelectedUiThemeId)
            && !string.Equals(ActiveUiTheme?.Manifest.PackId, SelectedUiThemeId, StringComparison.OrdinalIgnoreCase))
            LogWarning($"the selected ui_theme '{SelectedUiThemeId}' is not installed; using {(ActiveUiTheme is null ? "the flat look" : $"'{ActiveUiTheme.Manifest.PackId}'")}");
    }

    /// <summary>
    ///     The theme that a selection gives: null or blank gives the first installed theme ("Automatic"), and so does an
    ///     id that no installed theme has; <see cref="NO_UI_THEME" /> gives no theme; any other id gives the installed
    ///     theme with that <c>pack_id</c> (case ignored). Null when no theme applies.
    /// </summary>
    public static UiThemePack? ResolveUiTheme(string? selection)
    {
        if (IsNoUiTheme(selection))
            return null;

        return UiThemePacks.FirstOrDefault(pack => string.Equals(pack.Manifest.PackId, selection, StringComparison.OrdinalIgnoreCase))
               ?? UiThemePacks.FirstOrDefault();
    }

    private static bool IsNoUiTheme(string? selection) => string.Equals(selection?.Trim(), NO_UI_THEME, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    ///     Makes <paramref name="pack" /> the active theme without registering it, or makes no theme active when it is
    ///     null. For the tests of the themed controls, which build a pack in memory and do not test the registry. The next
    ///     registration or selection replaces it.
    /// </summary>
    internal static void SetUiThemeForTests(UiThemePack? pack) => ActiveUiTheme = pack;

    private static void UpdateActiveUiTheme() => ActiveUiTheme = ResolveUiTheme(SelectedUiThemeId);

    /// <summary>
    ///     Opens and registers a pack. The manifest, or null when the registry refused it, with a warning. With
    ///     <paramref name="only" />, a pack of another content type is refused. Internal for the tests, which open an archive
    ///     in memory.
    /// </summary>
    internal static AssetPackManifest? TryRegisterPack(string fileName, Func<ZipArchive> open, string? only = null)
    {
        ZipArchive? archive = null;

        try
        {
            archive = open();

            if (ReadManifest(archive, out var problem) is not { } manifest)
            {
                LogWarning($"pack {fileName} {problem}; skipping");
                archive.Dispose();

                return null;
            }

            if (GetRegistrationRejection(manifest, GetDuplicateRejection, only) is { } rejection)
            {
                LogWarning($"pack {fileName} {rejection}; skipping");
                archive.Dispose();

                return null;
            }

            TryRegisterByContentType(archive, manifest);

            return manifest;
        }
        catch (Exception ex)
        {
            //swallow to keep startup resilient; a single bad pack mustn't prevent launch
            LogWarning($"failed to open pack {fileName}: {ex.GetType().Name}: {ex.Message}");
            archive?.Dispose();

            return null;
        }
    }

    //the manifest of an open pack, or null with the reason
    internal static AssetPackManifest? ReadManifest(ZipArchive archive, out string? problem)
    {
        var manifestEntry = archive.GetEntry(MANIFEST_ENTRY_NAME);

        if (manifestEntry is null)
        {
            problem = $"is missing {MANIFEST_ENTRY_NAME}";

            return null;
        }

        if (manifestEntry.Length > MAX_MANIFEST_BYTES)
        {
            problem = $"has a {MANIFEST_ENTRY_NAME} that is too large";

            return null;
        }

        using var manifestStream = manifestEntry.Open();
        var manifest = JsonSerializer.Deserialize<AssetPackManifest>(manifestStream);
        problem = manifest is null ? "has empty or invalid manifest" : null;

        return manifest;
    }

    /// <summary>
    ///     The manifests of the installed <c>ui_theme</c> packs, in the order of <see cref="UiThemePacks" />. After
    ///     <see cref="Initialize" /> they are the registered themes. Before it (the launcher), they come from a scan of
    ///     <see cref="AppPaths.AssetsDir" /> and <see cref="AppPaths.ThemesDir" /> that opens no pack for use; see
    ///     <see cref="ScanUiThemes(string, string)" />.
    /// </summary>
    public static List<AssetPackManifest> ScanUiThemes()
        => Initialized ? [.. UiThemePacks.Select(pack => pack.Manifest)] : ScanUiThemes(AppPaths.AssetsDir, AppPaths.ThemesDir);

    /// <summary>
    ///     The manifests of the <c>ui_theme</c> packs in <paramref name="dir" />, and in the folder of the player's themes
    ///     <paramref name="themesDir" />, that registration accepts, in the order of
    ///     <see cref="UiThemePacks" />: by priority, then file name. It reads only each manifest, and applies the checks of
    ///     registration through <see cref="GetRegistrationRejection" />. A folder that is absent or cannot be read gives an
    ///     empty list. Internal for the tests.
    ///     <para>
    ///         Two packs can differ from the registered list. A pack whose content fails when it loads (a
    ///         <c>theme.json</c> that cannot be read, for example) is listed, and it
    ///         keeps its <c>pack_id</c> from a later pack with the same id. On the first start after an upgrade, the themes
    ///         that are still in the legacy <c>hybrasyl-data</c> folder are not listed; <see cref="Initialize" /> moves them
    ///         to the assets folder.
    ///     </para>
    /// </summary>
    internal static List<AssetPackManifest> ScanUiThemes(string dir, string? themesDir = null)
        //a stable sort, so equal priorities keep the file-name order, as registration does
        => [.. ScanPacks(dir, themesDir).Where(manifest => manifest.ContentType == UI_THEME).OrderByDescending(manifest => manifest.Priority)];

    /// <summary>
    ///     The manifests of the packs of every type that the next start registers, in registration order. It opens no pack
    ///     for use.
    /// </summary>
    internal static List<AssetPackManifest> ScanPacks(string dir, string? themesDir)
    {
        var packs = new List<AssetPackManifest>();
        var packIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var path in ListPacks(dir))
            Scan(path, null);

        if (themesDir is not null)
            foreach (var path in ListPacks(themesDir))
                Scan(path, UI_THEME);

        return packs;

        void Scan(string path, string? only)
        {
            try
            {
                using var archive = ZipFile.OpenRead(path);

                if ((ReadManifest(archive, out _) is not { } manifest)
                    || (GetRegistrationRejection(manifest, other => packIds.Contains(other.PackId) ? "has a pack_id that an earlier pack has" : null, only) is not null))
                    return;

                packIds.Add(manifest.PackId);
                packs.Add(manifest);
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
            {
                //registration logs this pack when the assets load
            }
        }
    }

    /// <summary>
    ///     Returns why registration refuses a pack, or null when it accepts it: <see cref="GetManifestRejection" />, then a
    ///     content type that has no factory or is not <paramref name="only" />, the one type that the folder of the player's
    ///     themes takes, then <paramref name="duplicateOf" />, which says why the <c>pack_id</c> is
    ///     taken. Registration and <see cref="ScanUiThemes(string, string)" /> both use it, so the launcher lists the themes that
    ///     registration accepts.
    /// </summary>
    private static string? GetRegistrationRejection(AssetPackManifest manifest, Func<AssetPackManifest, string?> duplicateOf, string? only)
    {
        if (GetManifestRejection(manifest) is { } rejection)
            return rejection;

        if (string.IsNullOrEmpty(manifest.ContentType) || !Factories.ContainsKey(manifest.ContentType))
            return $"has unknown content_type='{manifest.ContentType}'";

        if ((only is not null) && (manifest.ContentType != only))
            return $"has content_type='{manifest.ContentType}', and this folder takes only {only}";

        return duplicateOf(manifest);
    }

    /// <summary>The <c>*.datf</c> files directly in <paramref name="dir" />, whatever the case of the extension.</summary>
    internal static IEnumerable<string> EnumeratePackFiles(string dir) => Directory.EnumerateFiles(dir, "*.datf", PackFileSearch);

    /// <summary>
    ///     Returns why the registry refuses a manifest, or null when it accepts it. The registry accepts schema versions 1
    ///     through <see cref="SUPPORTED_SCHEMA_VERSION" />. It refuses an absent, zero or negative <c>schema_version</c>
    ///     and an absent <c>pack_id</c>, as Creidhne and Taliesin also do. It also refuses a blank <c>pack_id</c>, which
    ///     the two editors accept, the reserved id <see cref="NO_UI_THEME" />, and a <c>ui_theme</c> id that is not
    ///     <see cref="IsUiThemeId" />.
    /// </summary>
    internal static string? GetManifestRejection(AssetPackManifest manifest)
    {
        if (manifest.SchemaVersion is not { } version)
            return "has no schema_version";

        if (version < 1)
            return $"declares schema_version={version} which is not a valid version";

        if (version > SUPPORTED_SCHEMA_VERSION)
            return $"declares schema_version={version} which is newer than supported ({SUPPORTED_SCHEMA_VERSION})";

        if (string.IsNullOrWhiteSpace(manifest.PackId))
            return "has no pack_id";

        if (string.Equals(manifest.PackId.Trim(), NO_UI_THEME, StringComparison.OrdinalIgnoreCase))
            return $"has pack_id '{manifest.PackId}', which is reserved (UiTheme: {NO_UI_THEME} selects the flat look)";

        if ((manifest.ContentType == UI_THEME) && !IsUiThemeId(manifest.PackId))
            return $"has pack_id '{manifest.PackId}', which a ui_theme cannot have (use only letters, digits, '-' and '_')";

        return null;
    }

    /// <summary>
    ///     True when <paramref name="packId" /> is a valid <c>ui_theme</c> id: only ASCII letters, digits, <c>-</c> and
    ///     <c>_</c>. The settings file keeps the selected id on one trimmed line, so an id with a space or a control character
    ///     does not come back the same. Taliesin makes ids of this form.
    /// </summary>
    private static bool IsUiThemeId(string packId) => packId.All(c => char.IsAsciiLetterOrDigit(c) || (c is '-' or '_'));

    /// <summary>
    ///     Single consolidated registration path. Looks up a factory for the declared content type, warns about the keys
    ///     that the new pack shares with the packs already registered for that type, and puts the new pack in the order:
    ///     after every pack with the same or a higher priority, so a higher priority wins a shared key, and equal
    ///     priorities keep the registration order.
    /// </summary>
    private static bool TryRegisterByContentType(ZipArchive archive, AssetPackManifest manifest)
    {
        if (!Factories.TryGetValue(manifest.ContentType, out var factory))
            return false;

        var pack = factory(archive, manifest);

        if (!Packs.TryGetValue(manifest.ContentType, out var list))
        {
            list = [];
            Packs[manifest.ContentType] = list;
        }

        var index = list.FindIndex(other => other.Manifest.Priority < manifest.Priority);

        if (index < 0)
            index = list.Count;

        for (var i = 0; i < list.Count; i++)
        {
            var other = list[i];
            var shared = SharedKeys(other, pack);

            if (shared.Count == 0)
                continue;

            //registration cannot tell which entries decode, so the warning gives the order, not a winner for each key
            var (first, second) = i < index ? (other.Manifest, manifest) : (manifest, other.Manifest);
            var reason = first.Priority == second.Priority
                ? "it registered first, at the same priority"
                : $"its priority {first.Priority} is higher than {second.Priority}";

            LogWarning($"{manifest.ContentType} packs '{other.Manifest.PackId}' and '{manifest.PackId}' share {shared.Count} key(s) "
                       + $"({string.Join(", ", shared.Take(OVERLAP_KEYS_SHOWN))}{(shared.Count > OVERLAP_KEYS_SHOWN ? ", ..." : string.Empty)}); "
                       + $"'{first.PackId}' is asked first, before '{second.PackId}': {reason}. "
                       + $"An entry of '{first.PackId}' that does not decode passes the lookup to '{second.PackId}'");
        }

        list.Insert(index, pack);

        if (pack is UiThemePack)
            UpdateActiveUiTheme();

        return true;
    }

    /// <summary>
    ///     The keys that both packs cover, sorted. A key is what a lookup asks for: an entry name for most types, the
    ///     id for an audio pack (so <c>sfx_1.wav</c> and <c>sfx_0001.mp3</c> are the same key). Case is ignored.
    /// </summary>
    internal static List<string> SharedKeys(IAssetPack first, IAssetPack second)
    {
        var keys = new HashSet<string>(first.CoverageKeys, StringComparer.OrdinalIgnoreCase);
        var shared = second.CoverageKeys.Where(keys.Contains).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        shared.Sort(StringComparer.OrdinalIgnoreCase);

        return shared;
    }

    /// <summary>The pack files in registration order: by file name, ordinal, case ignored.</summary>
    internal static IEnumerable<string> InRegistrationOrder(IEnumerable<string> paths)
        => paths.Order(Comparer<string>.Create(CompareFileNames));

    private static int CompareFileNames(string first, string second)
    {
        (first, second) = (Path.GetFileName(first), Path.GetFileName(second));
        var order = StringComparer.OrdinalIgnoreCase.Compare(first, second);

        return order != 0 ? order : StringComparer.Ordinal.Compare(first, second);
    }

    /// <summary>Registers an archive as if it came from a file. For tests only.</summary>
    internal static bool RegisterForTest(ZipArchive archive, AssetPackManifest manifest)
    {
        if (GetDuplicateRejection(manifest) is { } duplicate)
        {
            LogWarning($"pack '{manifest.PackId}' {duplicate}; skipping");
            archive.Dispose();

            return false;
        }

        return TryRegisterByContentType(archive, manifest);
    }

    /// <summary>
    ///     Returns why the registry refuses a pack whose <c>pack_id</c> a registered pack already has (case ignored, across
    ///     every content type), or null. The pack registered first, in file-name order, stays, also when the second pack
    ///     has a higher priority: two packs with one id are usually two copies of one pack, and the warning tells the
    ///     player to remove one. A <c>ui_theme</c> pack is selected by its id, so two packs with one id would make the
    ///     selection depend on the file names.
    /// </summary>
    private static string? GetDuplicateRejection(AssetPackManifest manifest)
        => FindPack(manifest.PackId) is { } other
            ? $"has pack_id '{manifest.PackId}', which the registered {other.ContentType} pack '{other.PackId}' already has"
            : null;

    /// <summary>The manifest of the registered pack of any type with <paramref name="packId" /> (case ignored), or null.</summary>
    internal static AssetPackManifest? FindPack(string packId)
    {
        foreach (var list in Packs.Values)
            foreach (var pack in list)
                if (string.Equals(pack.Manifest.PackId, packId, StringComparison.OrdinalIgnoreCase))
                    return pack.Manifest;

        return null;
    }

    /// <summary>
    ///     Disposes every pack and empties the registry, so that a test starts clean. For tests only. It marks the
    ///     registry as initialized, so that nothing scans the real assets folder during a test; a test of
    ///     <see cref="Initialize" /> gives false, with an app root of its own.
    /// </summary>
    internal static void ResetForTest(bool initialized = true)
    {
        foreach (var list in Packs.Values)
            foreach (var pack in list)
                pack.Dispose();

        Packs.Clear();
        PlayerThemeFiles.Clear();
        UnlistableFolder = null;
        SelectedUiThemeId = null;
        ActiveUiTheme = null;
        Initialized = initialized;
    }

    /// <summary>Each warning line that the registry logs. For tests, which must not share the global log seam.</summary>
    internal static event Action<string>? WarningLogged;

    internal static int RegisteredCount => Packs.Values.Sum(list => list.Count);

    private static IEnumerable<T> PacksOf<T>(string contentType) where T : class, IAssetPack
        => Packs.TryGetValue(contentType, out var list) ? list.OfType<T>() : [];

    private delegate PackRead ImageLookup<in TPack, in TKey>(TPack pack, TKey key, out SKImage? image);

    //asks each pack of the type in order, to the first that gives the image (PackWalk). a pack that has no entry, or whose
    //entry does not decode or cannot be read, does not stop the walk. the lookups are static lambdas with the key as an
    //argument, so a call allocates nothing: some callers run every frame
    private static PackRead ReadFirstImage<TPack, TKey>(string contentType, TKey key, ImageLookup<TPack, TKey> lookup, out SKImage? image)
        where TPack : class, IAssetPack
    {
        var walk = new PackWalk();

        if (Packs.TryGetValue(contentType, out var list))
            foreach (var pack in list)
                if ((pack is TPack typed) && walk.Take(lookup(typed, key, out image)))
                    return walk.Found;

        image = null;

        return walk.NotFound;
    }

    //through the data-layer log seam, so that the lines reach notice-debug.log and not only stderr
    private static void LogWarning(string message)
    {
        var line = $"[asset-pack] warning: {message}";
        DataDiagnostics.Log?.Invoke(line);
        WarningLogged?.Invoke(line);
    }

    private static void LogInfo(string message) => DataDiagnostics.Log?.Invoke($"[asset-pack] {message}");
}
