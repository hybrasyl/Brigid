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
    ///     True when <paramref name="path" /> is a usable Dark Ages data directory: it exists and contains the core
    ///     archives the client always loads (<c>khanpal.dat</c> for palettes, <c>legend.dat</c>). Matched
    ///     case-insensitively because data directories vary in filename casing across platforms. Used to validate a
    ///     candidate asset path before <see cref="Initialize" /> loads from it. A folder that cannot be listed is not
    ///     usable, and the log says why.
    /// </summary>
    public static bool IsValidDataDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        var valid = false;
        DataDiagnostics.Try(() => valid = HasFile(path, "khanpal.dat") && HasFile(path, "legend.dat"), $"list {path}");

        return valid;

        static bool HasFile(string directory, string name)
            => DirectoryEntries.FindName(directory, name, StringComparison.OrdinalIgnoreCase, DirectoryEntryKind.Files)
               is not null;
    }

    /// <summary>
    ///     True when two data directory paths name the same folder: the full paths, with no spaces at the ends and no
    ///     separator at the end, and with no case on Windows and macOS, whose file systems ignore case by default. A blank
    ///     path, or a path that has a NUL character, names no folder.
    /// </summary>
    public static bool IsSameDataDirectory(string? a, string? b)
    {
        if (!IsPath(a) || !IsPath(b))
            return false;

        var comparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

        return string.Equals(Normalize(a!), Normalize(b!), comparison);

        //Path.GetFullPath refuses only a NUL character
        static bool IsPath(string? path) => !string.IsNullOrWhiteSpace(path) && !path.Contains('\0');

        static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path.Trim()));
    }
}