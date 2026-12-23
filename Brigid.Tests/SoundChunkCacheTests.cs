#region
using Brigid.Data.AssetPacks;
using Brigid.Systems;
using Xunit;
#endregion

namespace Brigid.Tests;

//BRIG-227: a sound effect that loaded while a pack could not be read kept the legacy sound until the cache evicted it
public sealed class SoundChunkCacheTests
{
    private long Now;
    private readonly List<nint> Freed = [];
    private bool Live;

    private SoundChunkCache<int> Cache(Func<int, SoundLoad> load, int capacity = 8)
        => new(load, Freed.Add, _ => Live, capacity, () => Now);

    private static Func<int, SoundLoad> Loads(params SoundLoad[] loads)
    {
        var index = 0;

        return _ => loads[Math.Min(index++, loads.Length - 1)];
    }

    [Fact]
    public void AChunkLoadedWhileAPackCouldNotBeRead_IsReadAgain_AfterTheRetryTime()
    {
        var reads = 0;
        var cache = Cache(_ => reads++ == 0 ? new SoundLoad(10, false, PackRead.Unreadable) : new SoundLoad(20, true, PackRead.Found));

        Assert.Equal(10, cache.Get(1));

        Now = MissedKeys<int>.RETRY_MS - 1;
        Assert.Equal(10, cache.Get(1));
        Assert.Equal(1, reads);

        Now = MissedKeys<int>.RETRY_MS;
        Assert.Equal(20, cache.Get(1));
        Assert.Equal(2, reads);

        Now = 10 * MissedKeys<int>.MAX_RETRY_MS;
        Assert.Equal(20, cache.Get(1));
        Assert.Equal(2, reads);
    }

    [Fact]
    public void AReplacedChunkThatPlays_IsNotFreed_UntilItsKeyStops()
    {
        var cache = Cache(Loads(new SoundLoad(10, false, PackRead.Unreadable), new SoundLoad(20, true, PackRead.Found)));
        cache.Get(1);
        Now = MissedKeys<int>.RETRY_MS;
        Live = true;
        cache.Get(1);

        cache.FreeRetired();

        Assert.Empty(Freed);
        Assert.Equal(1, cache.RetiredCount);

        Live = false;
        cache.FreeRetired();

        Assert.Equal([10], Freed);
        Assert.Equal(0, cache.RetiredCount);
    }

    [Fact]
    public void AChunkOfALowerPack_StaysWhenTheHigherPackStillFails_AndTheRetryTimeDoubles()
    {
        var reads = 0;
        var cache = Cache(_ => new SoundLoad(10 + reads++, true, PackRead.Unreadable));
        cache.Get(1);

        Now = MissedKeys<int>.RETRY_MS;
        Assert.Equal(10, cache.Get(1));
        Assert.Equal([11], Freed);

        Now += (2 * MissedKeys<int>.RETRY_MS) - 1;
        cache.Get(1);
        Assert.Equal(2, reads);

        Now++;
        cache.Get(1);
        Assert.Equal(3, reads);
        Assert.Equal(0, cache.RetiredCount);
    }

    [Fact]
    public void ALegacyChunk_TakesThePackChunkOfALowerPack_WhileTheHigherPackStillFails()
    {
        var cache = Cache(Loads(new SoundLoad(10, false, PackRead.Unreadable), new SoundLoad(20, true, PackRead.Unreadable)));
        cache.Get(1);

        Now = MissedKeys<int>.RETRY_MS;

        Assert.Equal(20, cache.Get(1));
        Assert.Equal(1, cache.RetiredCount);
    }

    [Fact]
    public void AReadThatGivesAMissingEntry_EndsTheRetries_AndKeepsTheChunk()
    {
        var reads = 0;
        var cache = Cache(_ => reads++ == 0 ? new SoundLoad(10, false, PackRead.Unreadable) : new SoundLoad(11, false, PackRead.Missing));
        cache.Get(1);

        Now = MissedKeys<int>.RETRY_MS;
        Assert.Equal(10, cache.Get(1));
        Assert.Equal([11], Freed);

        Now = 10 * MissedKeys<int>.MAX_RETRY_MS;
        cache.Get(1);
        Assert.Equal(2, reads);
    }

    [Fact]
    public void AFoundChunk_IsNotReadAgain()
    {
        var reads = 0;
        var cache = Cache(_ =>
        {
            reads++;

            return new SoundLoad(10, true, PackRead.Found);
        });

        cache.Get(1);
        Now = 10 * MissedKeys<int>.MAX_RETRY_MS;
        cache.Get(1);

        Assert.Equal(1, reads);
    }

    [Fact]
    public void AZeroChunk_IsNotKept_SoTheNextPlayLoadsItAgain()
    {
        var reads = 0;
        var cache = Cache(_ => new SoundLoad(reads++ == 0 ? nint.Zero : 10, false, PackRead.Missing));

        Assert.Equal(nint.Zero, cache.Get(1));
        Assert.False(cache.Contains(1));
        Assert.Equal(10, cache.Get(1));
    }

    [Fact]
    public void TheEviction_FreesTheLeastRecentlyUsedChunk_ThatDoesNotPlay()
    {
        var live = new HashSet<int> { 1 };
        var cache = new SoundChunkCache<int>(key => new SoundLoad(10 + key, false, PackRead.Missing), Freed.Add, live.Contains, 2, () => Now);

        cache.Get(1);
        cache.Get(2);
        cache.Get(3);

        Assert.Equal([12], Freed);
        Assert.True(cache.Contains(1));
        Assert.True(cache.Contains(3));
    }

    [Fact]
    public void TheEviction_KeepsEveryChunk_WhenEachOnePlays()
    {
        Live = true;
        var cache = Cache(key => new SoundLoad(10 + key, false, PackRead.Missing), 1);

        cache.Get(1);
        cache.Get(2);

        Assert.Empty(Freed);
        Assert.Equal(2, cache.Count);
    }

    [Fact]
    public void AnEvictedKey_ForgetsItsRetry()
    {
        var reads = 0;
        var cache = Cache(key =>
        {
            reads++;

            return new SoundLoad(10 + key, false, key == 1 ? PackRead.Unreadable : PackRead.Missing);
        }, 1);

        cache.Get(1);
        cache.Get(2);
        Assert.False(cache.Contains(1));

        //a kept miss would double its retry time at this load, so the retry below would not be due
        Now = MissedKeys<int>.RETRY_MS;
        cache.Get(1);
        Assert.Equal(3, reads);

        Now = 2 * MissedKeys<int>.RETRY_MS;
        cache.Get(1);
        Assert.Equal(4, reads);
    }

    [Fact]
    public void Clear_FreesEveryChunk_TheReplacedOnesToo()
    {
        Live = true;
        var cache = Cache(Loads(new SoundLoad(10, false, PackRead.Unreadable), new SoundLoad(20, true, PackRead.Found)));
        cache.Get(1);
        Now = MissedKeys<int>.RETRY_MS;
        cache.Get(1);

        cache.Clear();

        Assert.Equal(new nint[] { 10, 20 }, Freed.Order());
        Assert.Equal((0, 0), (cache.Count, cache.RetiredCount));
    }

    //a play gives the chunk that it loaded to the mixer, so the eviction never frees it, also when each other chunk plays
    [Fact]
    public void TheEviction_KeepsTheChunkThatThePlayJustLoaded()
    {
        var live = new HashSet<int> { 1 };
        var cache = new SoundChunkCache<int>(key => new SoundLoad(10 + key, false, PackRead.Missing), Freed.Add, live.Contains, 1, () => Now);

        cache.Get(1);

        Assert.Equal(12, cache.Get(2));
        Assert.Empty(Freed);
        Assert.Equal(2, cache.Count);
    }

    [Fact]
    public void AHit_MakesItsChunkTheMostRecentlyUsed()
    {
        var cache = Cache(key => new SoundLoad(10 + key, false, PackRead.Missing), 2);

        cache.Get(1);
        cache.Get(2);
        cache.Get(1);
        cache.Get(3);

        Assert.Equal([12], Freed);
        Assert.True(cache.Contains(1));
    }

    //a sound with no legacy sound, whose pack cannot be read, read the pack at each play
    [Fact]
    public void ALoadThatGivesNoChunkWhileAPackCannotBeRead_WaitsForTheRetryTime()
    {
        var reads = 0;
        var cache = Cache(_ => new SoundLoad(reads++ < 2 ? nint.Zero : 10, true, reads <= 2 ? PackRead.Unreadable : PackRead.Found));

        Assert.Equal(nint.Zero, cache.Get(1));
        Assert.True(cache.WillLoadAgain(1));

        Now = MissedKeys<int>.RETRY_MS - 1;
        Assert.Equal(nint.Zero, cache.Get(1));
        Assert.Equal(1, reads);

        //the retry time can end between a Get and this call: the ambient bed still waits
        Now = MissedKeys<int>.RETRY_MS;
        Assert.True(cache.WillLoadAgain(1));
        Assert.Equal(nint.Zero, cache.Get(1));
        Assert.Equal(2, reads);

        Now += 2 * MissedKeys<int>.RETRY_MS;
        Assert.Equal(10, cache.Get(1));
        Assert.False(cache.WillLoadAgain(1));
    }
}
