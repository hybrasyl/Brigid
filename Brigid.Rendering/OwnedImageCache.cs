#region
using Microsoft.Extensions.Caching.Memory;
using SkiaSharp;
#endregion

namespace Brigid.Rendering;

/// <summary>
///     A cache that owns its images: the cache disposes an image when it evicts it (its sliding expiration, or
///     <see cref="Clear" />). Callers do not dispose an image that they get from it. The eviction callbacks run on the
///     thread pool, after the call that evicts.
/// </summary>
internal sealed class OwnedImageCache<TKey>(TimeSpan slidingExpiration) : IDisposable where TKey : notnull
{
    private readonly MemoryCache Cache = new(new MemoryCacheOptions());

    private readonly MemoryCacheEntryOptions EntryOptions = new MemoryCacheEntryOptions()
        .SetSlidingExpiration(slidingExpiration)
        .RegisterPostEvictionCallback(static (_, value, _, _) => (value as IDisposable)?.Dispose());

    public SKImage? TryGet(in TKey key) => Cache.TryGetValue(key, out SKImage? image) ? image : null;

    public void Set(in TKey key, SKImage image) => Cache.Set(key, image, EntryOptions);

    //MemoryCache.Dispose runs no eviction callback, so only Clear disposes the images
    public void Clear() => Cache.Clear();

    public void Dispose()
    {
        Cache.Clear();
        Cache.Dispose();
    }
}
