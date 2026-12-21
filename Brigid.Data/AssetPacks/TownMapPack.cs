#region
using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using SkiaSharp;
#endregion

namespace Brigid.Data.AssetPacks;

/// <summary>
///     A town-map asset pack backed by a <c>.datf</c> ZIP archive. Exposes per-map-number lookup via
///     <see cref="ReadTownMapImage" />. Filename convention: <c>town_{mapId:D5}.png</c> at the archive root, where
///     <c>mapId</c> is the numeric map identifier the client tracks as <c>CurrentMapId</c>.
///     <para>
///     Each entry is a complete, pre-composited town-map panel (background frame, stylized art, and name baked into a
///     single image) drawn full-panel in place of the legacy <c>national.dat</c> <c>_t*</c> five-layer composite. A
///     present map replaces the legacy town map; a missing one falls back. Decoded <see cref="SKImage" /> results must be
///     disposed by the caller.
///     </para>
///     <para>
///     The manifest can declare the projection of a map (BRIG-202, HTOO-711), so that the Map window of the new HUD puts
///     the player's marker on the image: <c>covers.town_maps["&lt;mapId&gt;"].projection = { "origin": [x, y], "tile":
///     [w, h] }</c>, the top corner of tile (0, 0) and the size of one tile diamond, in the image's own pixels. A map with no
///     valid projection takes <see cref="TownMapProjection.Default" />.
///     </para>
/// </summary>
public sealed class TownMapPack : AssetPack
{
    private const string CONTENT_TYPE = "town_maps";

    private readonly Dictionary<short, TownMapProjection> Projections = [];

    internal TownMapPack(ZipArchive archive, AssetPackManifest manifest)
        : base(archive, manifest)
    {
        //a null covers value is legal JSON. treat it as no entries, so that the pack still loads
        if ((manifest.Covers is null)
            || !manifest.Covers.TryGetValue(CONTENT_TYPE, out var coverage)
            || (coverage?.OtherMembers is not { } members))
            return;

        foreach ((var key, var entry) in members)
            if (short.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var mapId)
                && (mapId > 0)
                && ParseProjection(entry) is { } projection)
                Projections[mapId] = projection;
    }

    /// <summary>The projection that the manifest declares for <paramref name="mapId" />, or null.</summary>
    public TownMapProjection? ProjectionFor(short mapId) => Projections.TryGetValue(mapId, out var projection) ? projection : null;

    /// <summary>
    ///     Reads <c>{ "projection": { "origin": [x, y], "tile": [w, h] } }</c>. Null when a part is absent, is not a pair
    ///     of numbers, or gives a tile that is not wider and taller than 0.
    /// </summary>
    internal static TownMapProjection? ParseProjection(JsonElement entry)
    {
        if ((entry.ValueKind != JsonValueKind.Object)
            || !entry.TryGetProperty("projection", out var projection)
            || (projection.ValueKind != JsonValueKind.Object)
            || !TryGetPair(projection, "origin", out var originX, out var originY)
            || !TryGetPair(projection, "tile", out var tileWidth, out var tileHeight)
            || (tileWidth <= 0)
            || (tileHeight <= 0))
            return null;

        return TownMapProjection.Declared(originX, originY, tileWidth, tileHeight);
    }

    private static bool TryGetPair(JsonElement parent, string name, out float first, out float second)
    {
        first = second = 0;

        if (!parent.TryGetProperty(name, out var pair) || (pair.ValueKind != JsonValueKind.Array) || (pair.GetArrayLength() != 2))
            return false;

        return TryGetNumber(pair[0], out first) && TryGetNumber(pair[1], out second);
    }

    private static bool TryGetNumber(JsonElement element, out float value)
    {
        value = 0;

        return (element.ValueKind == JsonValueKind.Number) && element.TryGetSingle(out value) && float.IsFinite(value);
    }

    /// <summary>
    ///     Decodes the full-panel PNG for the given map ID. A map ID that is not positive is <see cref="PackRead.Missing" />.
    ///     When it is not <see cref="PackRead.Found" />, the caller falls back to the legacy <c>national.dat</c> town-map
    ///     composite.
    /// </summary>
    public PackRead ReadTownMapImage(short mapId, out SKImage? image)
    {
        image = null;

        if (mapId <= 0)
            return PackRead.Missing;

        return ReadImage($"town_{mapId:D5}.png", out image);
    }
}
