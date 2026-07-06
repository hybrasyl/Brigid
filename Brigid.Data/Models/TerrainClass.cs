namespace Brigid.Data.Models;

/// <summary>
///     Coarse terrain bucket a background tile belongs to, used to select which per-class ground dye applies. Authored
///     per tile id in <c>terrain-class.json</c>; <see cref="Water" /> additionally auto-seeds from <c>gndattr.tbl</c>
///     for any tile not explicitly classified. <see cref="Default" /> is the fallback for unclassified land.
/// </summary>
public enum TerrainClass
{
    Default = 0,
    Plant,
    Dirt,
    Stone,
    Water
}
