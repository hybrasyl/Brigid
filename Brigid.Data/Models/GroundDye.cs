namespace Brigid.Data.Models;

/// <summary>
///     A per-map ground-tile color multiply ("dye"). Applied as an RGB multiply over the shared background-tile
///     texture at draw time, so it color-grades every ground cell on a map without allocating any new textures.
///     <see cref="None" /> (255/255/255) is the identity multiply — no visible change.
/// </summary>
/// <remarks>
///     Distinct from <see cref="GroundAttribute" />: that is a <em>per-tile</em> RGBA paint overlay from
///     <c>gndattr.tbl</c> (water submersion), keyed on background tile id; this is a <em>per-map</em> whole-ground
///     color grade keyed on the LOD map id. They can coexist.
///     Lives in <c>Brigid.Data</c> (which does not reference MonoGame), so it carries raw RGB bytes; the rendering
///     layer converts it to a <c>Microsoft.Xna.Framework.Color</c> at the draw call — the same raw-byte-then-convert
///     approach <see cref="GroundAttribute" /> uses for its <c>R/G/B/A</c>.
/// </remarks>
public readonly record struct GroundDye(byte R, byte G, byte B)
{
    /// <summary>Identity multiply — leaves the tile unchanged. The default when a map has no authored dye.</summary>
    public static GroundDye None => new(255, 255, 255);

    /// <summary>True when this dye actually changes the tile (any channel below full white).</summary>
    public bool IsDye => (R != 255) || (G != 255) || (B != 255);
}
