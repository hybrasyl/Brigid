#region
using System.Text.Json;
using System.Text.Json.Serialization;
using Brigid.Data.Models;
#endregion

namespace Brigid.Data;

/// <summary>
///     Client-authored map-to-ground-dye lookup. Loaded once at startup from an optional JSON file at
///     <c>{AppPaths.AppRoot}/ground-dye.json</c>; when the file is absent or malformed, every map resolves to
///     <see cref="GroundDyeSet.None" /> (identity) so ground tiles render unchanged. Keyed on the LOD map id the server
///     sends in MapInfo. A future server-driven biome field can layer over this without changing the resolver's shape.
/// </summary>
/// <remarks>
///     Each map resolves to a <see cref="GroundDyeSet" /> — one <see cref="GroundDye" /> per <see cref="TerrainClass" />
///     (Phase 2). The v1 flat form (<c>{ "r", "g", "b" }</c> per map) is still accepted and applies to every class; the
///     v2 form adds optional per-class nested colors (<c>default</c>/<c>plant</c>/<c>dirt</c>/<c>stone</c>/<c>water</c>),
///     each falling back to <c>default</c>, then to the flat color, then to identity.
///     Deliberately not a <c>.dat</c>-backed repository: the dye mapping is Brigid-owned content that must stay
///     decoupled from whichever retail game-data folder the user points at, exactly like the <c>.datf</c> asset packs
///     (see <see cref="AppPaths" />). Startup is kept resilient in the same spirit as <c>AssetPackRegistry</c> — a bad
///     file logs a warning and yields an empty table rather than blocking launch.
/// </remarks>
public sealed class GroundDyeTable
{
    private const string DYE_FILE_NAME = "ground-dye.json";

    /// <summary>Highest <c>schema_version</c> this build understands. A file declaring a newer version is rejected
    ///     wholesale (matching <c>AssetPackRegistry</c>); an absent version is treated as the current version.</summary>
    private const int SUPPORTED_SCHEMA_VERSION = 2;

    private readonly Dictionary<int, GroundDyeSet> MapSets;

    public GroundDyeTable() => MapSets = Load();

    /// <summary>
    ///     Returns the authored per-terrain dye set for <paramref name="mapId" />, or <see cref="GroundDyeSet.None" />
    ///     when the map has no entry. Never returns null — callers can resolve a class and multiply unconditionally.
    /// </summary>
    public GroundDyeSet GetSet(int mapId)
        => MapSets.GetValueOrDefault(mapId, GroundDyeSet.None);

    private static Dictionary<int, GroundDyeSet> Load()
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

            var result = new Dictionary<int, GroundDyeSet>(config.Maps.Count);

            //per-entry tolerance: skip a null map entry so one bad row doesn't discard the file.
            foreach ((var mapId, var entry) in config.Maps)
                if (entry is not null)
                    result[mapId] = entry.ToSet();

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

    /// <summary>
    ///     JSON root. v1 flat form: <c>{ "maps": { "&lt;mapId&gt;": { "r", "g", "b" } } }</c>.
    ///     v2 per-class form: <c>{ "schema_version": 2, "maps": { "&lt;mapId&gt;": { "default": {…}, "plant": {…},
    ///     "dirt": {…}, "stone": {…}, "water": {…} } } }</c>. The two may be mixed on one entry.
    /// </summary>
    private sealed class GroundDyeConfig
    {
        /// <summary>Absent (0) is treated as the current version. See <see cref="SUPPORTED_SCHEMA_VERSION" />.</summary>
        [JsonPropertyName("schema_version")]
        public int SchemaVersion { get; init; }

        [JsonPropertyName("maps")]
        public Dictionary<int, GroundDyeMapEntry?>? Maps { get; init; }
    }

    private sealed class GroundDyeMapEntry
    {
        //flat (v1) channels — present only in the old form. int? so absence is distinguishable from an authored 0.
        [JsonPropertyName("r")]
        public int? R { get; init; }

        [JsonPropertyName("g")]
        public int? G { get; init; }

        [JsonPropertyName("b")]
        public int? B { get; init; }

        //per-class (v2) — each optional, falling back to default then flat then identity.
        [JsonPropertyName("default")]
        public GroundDyeColor? Default { get; init; }

        [JsonPropertyName("plant")]
        public GroundDyeColor? Plant { get; init; }

        [JsonPropertyName("dirt")]
        public GroundDyeColor? Dirt { get; init; }

        [JsonPropertyName("stone")]
        public GroundDyeColor? Stone { get; init; }

        [JsonPropertyName("water")]
        public GroundDyeColor? Water { get; init; }

        public GroundDyeSet ToSet()
        {
            //flat color present when any of r/g/b is authored; missing channels default to full (255).
            var flat = (R.HasValue || G.HasValue || B.HasValue)
                ? new GroundDye(ClampChannel(R ?? 255), ClampChannel(G ?? 255), ClampChannel(B ?? 255))
                : (GroundDye?)null;

            var def = ToDye(Default) ?? flat ?? GroundDye.None;

            return new GroundDyeSet(
                def,
                ToDye(Plant) ?? def,
                ToDye(Dirt) ?? def,
                ToDye(Stone) ?? def,
                ToDye(Water) ?? def);
        }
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

    private static GroundDye? ToDye(GroundDyeColor? color)
        => color is null ? null : new GroundDye(ClampChannel(color.R), ClampChannel(color.G), ClampChannel(color.B));

    private static byte ClampChannel(int value) => (byte)Math.Clamp(value, 0, 255);
}
