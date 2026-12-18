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

        return new LightMask
        {
            Pixels = frame.Data,
            Width = frame.PixelWidth,
            Height = frame.PixelHeight
        };
    }
}
