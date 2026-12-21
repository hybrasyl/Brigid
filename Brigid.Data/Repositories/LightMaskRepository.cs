#region
using Brigid.Data.Abstractions;
using Brigid.Data.Models;
using Chaos.DarkAges.Definitions;
using DALib.Drawing;
using Microsoft.Extensions.Caching.Memory;
#endregion

namespace Brigid.Data.Repositories;

public sealed class LightMaskRepository : RepositoryBase
{
    private readonly Func<string, LightMask?> Load;

    public LightMaskRepository()
        : this(LoadFromLegend) { }

    internal LightMaskRepository(Func<string, LightMask?> load) => Load = load;

    protected override void ConfigureEntry(ICacheEntry entry) => entry.SetPriority(CacheItemPriority.NeverRemove);

    public LightMask? Get(LanternSize size)
        => size switch
        {
            LanternSize.Small => Get("mask101"),
            LanternSize.Large => Get("mask102"),
            _                 => null
        };

    //the lighting system asks for each lantern in each frame, so a cached mask reads nothing
    public LightMask? Get(string epfName)
        => GetOrCreateOrNull(epfName, (Load, epfName), static state => state.Load(state.epfName));

    private static LightMask? LoadFromLegend(string epfName)
    {
        if (!DatArchives.Legend.TryGetValue($"{epfName}.epf", out var entry))
            return null;

        var epf = EpfFile.FromEntry(entry);

        if (epf.Count == 0)
            return null;

        var frame = epf[0];

        return FromFrame(epfName, frame.Data, frame.PixelWidth, frame.PixelHeight);
    }

    /// <summary>
    ///     The mask of a frame. The darkness pass reads <paramref name="width" /> × <paramref name="height" /> pixels with no
    ///     check, so a frame with fewer pixels than its size says gives an empty mask, which lights nothing. The mask is
    ///     not null, so the cache keeps it, and the frame is read and logged once. Internal for the tests.
    /// </summary>
    internal static LightMask FromFrame(string epfName, byte[] pixels, int width, int height)
    {
        if ((width <= 0) || (height <= 0) || (pixels.Length < (long)width * height))
        {
            DataDiagnostics.Log?.Invoke($"[light] {epfName}.epf: {pixels.Length} pixels for a frame of {width} x {height}; the lantern gives no light");

            return new LightMask { Pixels = [], Width = 0, Height = 0 };
        }

        return new LightMask
        {
            Pixels = pixels,
            Width = width,
            Height = height
        };
    }
}
