#region
using System.Text.Json;
using System.Text.Json.Serialization;
using Brigid.Data.Models;
#endregion

namespace Brigid.Data;

/// <summary>
///     Client-authored background-tile terrain classification. Loaded once at startup from an optional JSON file at
///     <c>{AppPaths.AppRoot}/terrain-class.json</c>; absent or malformed yields an empty table where every tile is
///     <see cref="TerrainClass.Default" />. Feeds the per-terrain ground dye (Phase 2): a tile's class selects which
///     <see cref="GroundDyeSet" /> entry applies.
/// </summary>
/// <remarks>
///     This table only carries the <em>authored</em> plant/dirt/stone/water assignments. <see cref="TerrainClass.Water" />
///     also auto-seeds from <c>gndattr.tbl</c> at draw-prep time for tiles left unclassified here. That fold is done in
///     the renderer deliberately — not because the Data layer lacks the <c>GroundAttribute</c> lookup (it doesn't), but
///     to keep this type a dependency-free authored source with no coupling to <c>TileRepository</c>/<c>gndattr</c> or
///     its construction order. Same load-once / immutable / startup-resilient shape as <see cref="GroundDyeTable" />
///     and <c>AssetPackRegistry</c>.
/// </remarks>
public sealed class TerrainClassTable
{
    private const string CLASS_FILE_NAME = "terrain-class.json";
    private const int SUPPORTED_SCHEMA_VERSION = 1;

    private readonly Dictionary<int, TerrainClass> TileClasses;

    public TerrainClassTable() => TileClasses = Load();

    /// <summary>
    ///     Returns the authored class for <paramref name="tileId" />, or <see cref="TerrainClass.Default" /> when the
    ///     tile has no entry. Never throws.
    /// </summary>
    public TerrainClass Classify(int tileId)
        => TileClasses.GetValueOrDefault(tileId, TerrainClass.Default);

    private static Dictionary<int, TerrainClass> Load()
    {
        var path = Path.Combine(AppPaths.AppRoot, CLASS_FILE_NAME);

        if (!File.Exists(path))
            return [];

        try
        {
            using var stream = File.OpenRead(path);
            var config = JsonSerializer.Deserialize<TerrainClassConfig>(stream);

            if (config is null)
                return [];

            if (config.SchemaVersion > SUPPORTED_SCHEMA_VERSION)
            {
                Console.Error.WriteLine($"[terrain-class] {CLASS_FILE_NAME} declares schema_version={config.SchemaVersion} newer than supported ({SUPPORTED_SCHEMA_VERSION}); ignoring");

                return [];
            }

            if (config.Tiles is null)
                return [];

            var result = new Dictionary<int, TerrainClass>(config.Tiles.Count);

            //per-entry tolerance: skip null/unrecognized class names so one bad row doesn't discard the file.
            foreach ((var tileId, var name) in config.Tiles)
                if (name is not null && Enum.TryParse<TerrainClass>(name, ignoreCase: true, out var cls))
                    result[tileId] = cls;

            Console.Out.WriteLine($"[terrain-class] loaded {result.Count} tile classification(s) from {CLASS_FILE_NAME}");

            return result;
        }
        catch (Exception ex)
        {
            //keep startup resilient: a malformed file must not prevent launch, matching AssetPackRegistry.
            Console.Error.WriteLine($"[terrain-class] failed to load {CLASS_FILE_NAME}: {ex.GetType().Name}: {ex.Message}");

            return [];
        }
    }

    /// <summary>JSON root: <c>{ "schema_version": 1, "tiles": { "&lt;tileId&gt;": "plant|dirt|stone|water|default" } }</c>.</summary>
    private sealed class TerrainClassConfig
    {
        [JsonPropertyName("schema_version")]
        public int SchemaVersion { get; init; }

        [JsonPropertyName("tiles")]
        public Dictionary<int, string?>? Tiles { get; init; }
    }
}
