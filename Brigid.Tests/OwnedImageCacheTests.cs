#region
using Brigid.Rendering;
using SkiaSharp;
using Xunit;
#endregion

namespace Brigid.Tests;

public sealed class OwnedImageCacheTests
{
    private static readonly TimeSpan CallbackWait = TimeSpan.FromSeconds(5);

    [Fact]
    public void Clear_DisposesEachCachedImage()
    {
        using var cache = new OwnedImageCache<int>(TimeSpan.FromMinutes(1));
        var images = Enumerable.Range(0, 5).Select(_ => NewImage()).ToArray();

        for (var i = 0; i < images.Length; i++)
            cache.Set(i, images[i]);

        cache.Clear();

        Assert.True(SpinWait.SpinUntil(() => images.All(IsDisposed), CallbackWait));
        Assert.Null(cache.TryGet(0));
    }

    [Fact]
    public void Dispose_DisposesEachCachedImage()
    {
        var cache = new OwnedImageCache<int>(TimeSpan.FromMinutes(1));
        var image = NewImage();
        cache.Set(1, image);

        cache.Dispose();

        Assert.True(SpinWait.SpinUntil(() => IsDisposed(image), CallbackWait));
    }

    [Fact]
    public void TryGet_GivesTheCachedImage()
    {
        using var cache = new OwnedImageCache<int>(TimeSpan.FromMinutes(1));
        using var image = NewImage();
        cache.Set(7, image);

        Assert.Same(image, cache.TryGet(7));
    }

    private static SKImage NewImage()
    {
        using var bitmap = new SKBitmap(2, 2);

        return SKImage.FromBitmap(bitmap);
    }

    private static bool IsDisposed(SKImage image) => image.Handle == IntPtr.Zero;
}
