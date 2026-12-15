#region
using Brigid.Data.AssetPacks;
using Brigid.Data.Repositories;
#endregion

namespace Brigid.Data;

public static class DataContext
{
    public static AislingDrawDataRepository AislingDrawData { get; private set; } = null!;

    /// <summary>
    ///     The Dark Ages protocol version this client identifies as.
    /// </summary>
    public static ushort ClientVersion { get; private set; }

    public static CreatureSpriteRepository CreatureSprites { get; private set; } = null!;

    /// <summary>
    ///     The root path to the Dark Ages data installation directory.
    /// </summary>
    public static string DataPath { get; private set; } = null!;

    public static EffectsRepository Effects { get; private set; } = null!;

    public static LightMaskRepository LightMasks { get; private set; } = null!;

    public static LocalPlayerSettingsRepository LocalPlayerSettings { get; private set; } = null!;

    public static MessageTable Messages { get; private set; } = null!;
    public static MetaFileRepository MetaFiles { get; private set; } = null!;
    public static PanelSpriteRepository PanelSprites { get; private set; } = null!;
    public static TileRepository Tiles { get; private set; } = null!;
    public static UiComponentRepository UserControls { get; private set; } = null!;

    /// <summary>Sets the character settings repository with no game data, for the tests.</summary>
    internal static void UseLocalPlayerSettingsForTests(LocalPlayerSettingsRepository settings) => LocalPlayerSettings = settings;

    public static void Initialize(ushort clientVersion, string dataPath)
    {
        ClientVersion = clientVersion;
        DataPath = dataPath;

        LegendPalette.Initialize();

        //scan for .datf asset packs before building repositories so renderer paths can query the registry at first use
        AssetPackRegistry.Initialize();

        AislingDrawData = new AislingDrawDataRepository();
        CreatureSprites = new CreatureSpriteRepository();
        Effects = new EffectsRepository();
        LightMasks = new LightMaskRepository();
        LocalPlayerSettings = new LocalPlayerSettingsRepository();
        Messages = MessageTable.Load();
        MetaFiles = new MetaFileRepository();
        PanelSprites = new PanelSpriteRepository();
        Tiles = new TileRepository();
        UserControls = new UiComponentRepository();

        CheckItemDyeRamp();
    }

    //the item dye pass finds the hardcoded ramp. if the game's color0.tbl entry 0 has other colors, a pack icon would
    //not be found dyeable and would not be dyed, so say so in the log. only an item pack needs the check
    private static void CheckItemDyeRamp()
    {
        if (!AssetPackRegistry.ItemPacks.Any() || !AislingDrawData.DyeColorTable.Contains(0))
            return;

        foreach (var difference in ItemDyeRamp.DifferencesFrom(AislingDrawData.DyeColorTable[0].Colors))
            DataDiagnostics.Log?.Invoke($"[asset-pack] warning: {difference}");
    }

    /// <summary>
    ///     True when <paramref name="path" /> is a usable Dark Ages data directory: it has each archive that the asset load
    ///     opens (<see cref="DatArchiveFiles.Keys" />), whatever the case of the names on disk. A folder with only some of
    ///     them stops the load, so it is not usable. The launcher and the start rule use this test before
    ///     <see cref="Initialize" /> loads from the folder. See <see cref="DataDirectoryProblem" />.
    /// </summary>
    public static bool IsValidDataDirectory(string? path) => DataDirectoryProblem(path) is null;

    /// <summary>
    ///     Why <paramref name="path" /> is not a usable data directory, in words for the player ("it has no legend.dat"),
    ///     or null when it is usable. The log names the first missing archive, or says why the folder cannot be read.
    /// </summary>
    public static string? DataDirectoryProblem(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return "no folder is chosen";

        string? missing = null;
        var read = DataDiagnostics.Try(
            () => missing = DatArchiveFiles.Keys.FirstOrDefault(key => !File.Exists(DatArchiveFiles.PathOf(path, key))),
            $"list {path}");

        if (!read)
            return "the folder cannot be read";

        if (missing is null)
            return null;

        DataDiagnostics.Log?.Invoke($"[data] {path} is not a data folder: it has no {missing}.dat");

        return $"it has no {missing}.dat";
    }
}