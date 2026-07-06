namespace Brigid.Data.Models;

/// <summary>
///     A map's ground dyes, one <see cref="GroundDye" /> per <see cref="TerrainClass" />. Resolved once at load with
///     class-level fallback to <see cref="Default" />, so <see cref="For" /> is a plain switch at draw-prep time.
///     <see cref="None" /> (every class identity white) is the value for a map with no authored dye.
/// </summary>
public readonly record struct GroundDyeSet(
    GroundDye Default,
    GroundDye Plant,
    GroundDye Dirt,
    GroundDye Stone,
    GroundDye Water)
{
    /// <summary>All classes identity — the map is not dyed.</summary>
    public static GroundDyeSet None
        => new(GroundDye.None, GroundDye.None, GroundDye.None, GroundDye.None, GroundDye.None);

    /// <summary>True when any class carries a real (non-identity) dye — lets callers skip per-tile work entirely.</summary>
    public bool HasAnyDye
        => Default.IsDye || Plant.IsDye || Dirt.IsDye || Stone.IsDye || Water.IsDye;

    /// <summary>The dye for <paramref name="cls" />; unrecognized values fall back to <see cref="Default" />.</summary>
    public GroundDye For(TerrainClass cls)
        => cls switch
        {
            TerrainClass.Plant => Plant,
            TerrainClass.Dirt  => Dirt,
            TerrainClass.Stone => Stone,
            TerrainClass.Water => Water,
            _                  => Default
        };
}
