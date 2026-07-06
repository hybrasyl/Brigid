#region
using System.Text.Json;
using System.Text.Json.Serialization;
using Brigid.Data.Models;
#endregion

namespace Brigid.Data;

/// <summary>
///     Client-authored map-to-ground-dye lookup. Loaded once at startup from an optional JSON file at
///     <c>{AppPaths.AppRoot}/ground-dye.json</c>; when the file is absent or malformed, every map resolves to
///     <see cref="GroundDye.None" /> (identity) so ground tiles render unchanged. This is the Phase-1 "flat multiply"
///     data source — a per-map whole-ground color grade keyed on the LOD map id the server sends in MapInfo. A future
///     server-driven biome field can layer over this without changing the resolver's shape.
/// </summary>
/// <remarks>
///     Deliberately not a <c>.dat</c>-backed repository: the dye mapping is Brigid-owned content that must stay
///     decoupled from whichever retail game-data folder the user points at, exactly like the <c>.datf</c> asset packs
///     (see <see cref="AppPaths" />). Startup is kept resilient in the same spirit as
///     <c>AssetPackRegistry</c> — a bad file logs a warning and yields an empty table rather than blocking launch.
/// </remarks>
public sealed class GroundDyeTable
{
    private const string DYE_FILE_NAME = "ground-dye.json";

    /// <summary>Highest <c>schema_version</c> this build understands. A file declaring a newer version is rejected
    ///     wholesale (matching <c>AssetPackRegistry</c>); an absent version is treated as v1.</summary>
    private const int SUPPORTED_SCHEMA_VERSION = 1;

    private readonly Dictionary<int, GroundDye> MapTints;

    public GroundDyeTable() => MapTints = Load();

    /// <summary>
    ///     Returns the authored ground dye for <paramref name="mapId" />, or <see cref="GroundDye.None" /> when the map
    ///     has no entry. Never returns null — callers can multiply unconditionally.
    /// </summary>
    public GroundDye GetMapTint(int mapId)
        => MapTints.TryGetValue(mapId, out var dye) ? dye : GroundDye.None;

    private static Dictionary<int, GroundDye> Load()
    {
        var path = Path.Combine(AppPaths.AppRoot, DYE_FILE_NAME);

        if (!File.Exists(path))
            return [];

        try
        {
            using var stream = File.OpenRead(path);
            var config = JsonSerializer.Deserialize<GroundDyeConfig>(stream);

            if (config is null)
                return [];

            if (config.SchemaVersion > SUPPORTED_SCHEMA_VERSION)
            {
                Console.Error.WriteLine($"[ground-dye] {DYE_FILE_NAME} declares schema_version={config.SchemaVersion} newer than supported ({SUPPORTED_SCHEMA_VERSION}); ignoring");

                return [];
            }

            if (config.Maps is null)
                return [];

            var result = new Dictionary<int, GroundDye>(config.Maps.Count);

            //per-entry tolerance: skip a null color and clamp each channel, so one bad row doesn't discard the file.
            foreach ((var mapId, var color) in config.Maps)
            {
                if (color is null)
                    continue;

                result[mapId] = new GroundDye(ClampChannel(color.R), ClampChannel(color.G), ClampChannel(color.B));
            }

            Console.Out.WriteLine($"[ground-dye] loaded {result.Count} map dye(s) from {DYE_FILE_NAME}");

            return result;
        }
        catch (Exception ex)
        {
            //keep startup resilient: a malformed dye file must not prevent launch, matching AssetPackRegistry.
            Console.Error.WriteLine($"[ground-dye] failed to load {DYE_FILE_NAME}: {ex.GetType().Name}: {ex.Message}");

            return [];
        }
    }

    private static byte ClampChannel(int value) => (byte)Math.Clamp(value, 0, 255);

    /// <summary>JSON root: <c>{ "schema_version": 1, "maps": { "&lt;mapId&gt;": { "r": .., "g": .., "b": .. } } }</c>.</summary>
    private sealed class GroundDyeConfig
    {
        /// <summary>Absent (0) is treated as v1. See <see cref="SUPPORTED_SCHEMA_VERSION" />.</summary>
        [JsonPropertyName("schema_version")]
        public int SchemaVersion { get; init; }

        [JsonPropertyName("maps")]
        public Dictionary<int, GroundDyeColor?>? Maps { get; init; }
    }

    //channels are int (not byte) so an out-of-range value clamps per-entry instead of aborting the whole parse.
    private sealed class GroundDyeColor
    {
        [JsonPropertyName("r")]
        public int R { get; init; } = 255;

        [JsonPropertyName("g")]
        public int G { get; init; } = 255;

        [JsonPropertyName("b")]
        public int B { get; init; } = 255;
    }
}
