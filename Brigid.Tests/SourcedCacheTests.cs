#region
using Brigid.Rendering;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     The cache of values made from a source (BRIG-227): a tint is made again when its icon was read again, and a prefab
///     texture when its set was read again. The old value is kept until the clear, as a bound control can hold it.
/// </summary>
public sealed class SourcedCacheTests
{
    private sealed class Source;

    private sealed class Made(Source source)
    {
        public Source From { get; } = source;

        public bool Released { get; set; }

        public bool LeftAtlas { get; set; }
    }

    private int Makes;

    private SourcedCache<Source, Made> NewCache() => new(static made => made.Released = true, static made => made.LeftAtlas = true);

    private Made Make(SourcedCache<Source, Made> cache, Source source, string key = "key")
        => cache.Get(
            key,
            source,
            this,
            static (from, test) =>
            {
                test.Makes++;

                return new Made(from);
            });

    [Fact]
    public void TheSameSource_GivesTheCachedValue()
    {
        using var cache = NewCache();
        var source = new Source();

        var first = Make(cache, source);

        Assert.Same(first, Make(cache, source));
        Assert.Equal(1, Makes);
    }

    [Fact]
    public void AnotherSource_MakesTheValueAgain_AndKeepsTheOldOneUntilTheClear()
    {
        var cache = NewCache();
        var first = Make(cache, new Source());

        var second = Make(cache, new Source());

        Assert.NotSame(first, second);
        Assert.Equal(1, cache.RetiredCount);
        Assert.True(first.LeftAtlas);
        Assert.False(first.Released);
        Assert.Same(second, Assert.Single(cache.Entries).Value);

        cache.Clear();

        Assert.True(first.Released);
        Assert.True(second.Released);
        Assert.Equal(0, cache.RetiredCount);
        Assert.Empty(cache.Entries);
    }

    [Fact]
    public void AKeyInAnotherCase_GivesTheSameValue()
    {
        using var cache = NewCache();
        var source = new Source();

        var first = Make(cache, source, "prefab:_nbk:Icon:0");

        Assert.Same(first, Make(cache, source, "prefab:_NBK:icon:0"));
        Assert.Equal(1, Makes);
    }
}
