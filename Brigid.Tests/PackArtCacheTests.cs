#region
using Brigid.Data.AssetPacks;
using SkiaSharp;
using Xunit;
using static Brigid.Tests.TestPacks;
#endregion

namespace Brigid.Tests;

/// <summary>
///     The cache of pack art with a fallback (BRIG-227): a key whose pack read was unreadable keeps its fallback until
///     its retry time ends, then reads the pack again and takes the art. A key that is missing keeps its fallback with
///     no read again.
/// </summary>
[Collection("AssetPackRegistry")]
public sealed class PackArtCacheTests : IDisposable
{
    private long Now = 1_000;

    public PackArtCacheTests() => AssetPackRegistry.ResetForTest();

    public void Dispose() => AssetPackRegistry.ResetForTest();

    private sealed class Art(string name)
    {
        public string Name { get; } = name;

        public bool Released { get; set; }
    }

    private sealed class Reader
    {
        public Queue<(PackRead Result, string? Name)> Results { get; } = new();

        public int Reads { get; private set; }

        public List<Art> Given { get; } = [];

        public PackRead Read(int key, out Art? value)
        {
            Reads++;
            (var result, var name) = Results.Dequeue();
            value = name is null ? null : new Art(name);

            if (value is not null)
                Given.Add(value);

            return result;
        }
    }

    private PackArtCache<int, Art> CacheOf(Reader reader, string? fallback = "legacy", List<(int Key, Art? Old)>? replaced = null)
        => new(
            reader.Read,
            _ => fallback is null ? null : new Art(fallback),
            static art => art.Released = true,
            () => Now,
            replaced is null ? null : (key, old) => replaced.Add((key, old)));

    [Fact]
    public void AnUnreadableRead_KeepsTheFallback_ThenTakesTheArtAfterTheRetryTime()
    {
        var reader = new Reader();
        reader.Results.Enqueue((PackRead.Unreadable, null));
        reader.Results.Enqueue((PackRead.Found, "pack"));
        using var cache = CacheOf(reader);

        Assert.Equal("legacy", cache.Get(1)?.Name);

        Now += MissedKeys<int>.RETRY_MS - 1;
        Assert.Equal("legacy", cache.Get(1)?.Name);
        Assert.Equal(1, reader.Reads);

        Now += 1;
        Assert.Equal("pack", cache.Get(1)?.Name);
        Assert.Equal(2, reader.Reads);
        Assert.Equal(0, cache.WaitingCount);

        Now += MissedKeys<int>.MAX_RETRY_MS;
        Assert.Equal("pack", cache.Get(1)?.Name);
        Assert.Equal(2, reader.Reads);
    }

    [Fact]
    public void AReplacedValue_IsKeptUntilTheClear()
    {
        var reader = new Reader();
        reader.Results.Enqueue((PackRead.Unreadable, null));
        reader.Results.Enqueue((PackRead.Found, "pack"));
        var cache = CacheOf(reader);

        var legacy = cache.Get(1)!;
        Now += MissedKeys<int>.RETRY_MS;
        var pack = cache.Get(1)!;

        Assert.False(legacy.Released);
        Assert.Equal(1, cache.RetiredCount);

        cache.Clear();

        Assert.True(legacy.Released);
        Assert.True(pack.Released);
        Assert.Equal(0, cache.RetiredCount);
    }

    [Theory]
    [InlineData(PackRead.Missing)]
    [InlineData(PackRead.Found)]
    public void AReadThatIsNotUnreadable_IsNotReadAgain(PackRead first)
    {
        var reader = new Reader();
        reader.Results.Enqueue((first, first == PackRead.Found ? "pack" : null));
        using var cache = CacheOf(reader);

        var value = cache.Get(1);
        Now += MissedKeys<int>.MAX_RETRY_MS;

        Assert.Same(value, cache.Get(1));
        Assert.Equal(1, reader.Reads);
        Assert.Equal(0, cache.WaitingCount);
    }

    [Fact]
    public void ANullFallback_IsKept_AndAnUnreadableKeyStillReadsAgain()
    {
        var reader = new Reader();
        reader.Results.Enqueue((PackRead.Unreadable, null));
        reader.Results.Enqueue((PackRead.Unreadable, null));
        reader.Results.Enqueue((PackRead.Found, "pack"));
        using var cache = CacheOf(reader, null);

        Assert.Null(cache.Get(1));
        Now += MissedKeys<int>.RETRY_MS;
        Assert.Null(cache.Get(1));

        //the second miss waits twice as long
        Now += MissedKeys<int>.RETRY_MS;
        Assert.Null(cache.Get(1));
        Assert.Equal(2, reader.Reads);

        Now += MissedKeys<int>.RETRY_MS;
        Assert.Equal("pack", cache.Get(1)?.Name);
        Assert.Equal(0, cache.RetiredCount);
    }

    [Fact]
    public void AMissingReadAgain_KeepsTheFallback_AndStopsReading()
    {
        var reader = new Reader();
        reader.Results.Enqueue((PackRead.Unreadable, null));
        reader.Results.Enqueue((PackRead.Missing, null));
        using var cache = CacheOf(reader);

        var legacy = cache.Get(1);
        Now += MissedKeys<int>.RETRY_MS;

        Assert.Same(legacy, cache.Get(1));
        Now += MissedKeys<int>.MAX_RETRY_MS;
        Assert.Same(legacy, cache.Get(1));
        Assert.Equal(2, reader.Reads);
    }

    [Fact]
    public void ALaterPacksArt_ReplacesTheFallback_ThenTheArtReplacesIt()
    {
        var reader = new Reader();
        reader.Results.Enqueue((PackRead.Unreadable, "lower"));
        reader.Results.Enqueue((PackRead.Unreadable, "lower again"));
        reader.Results.Enqueue((PackRead.Found, "higher"));
        using var cache = CacheOf(reader);

        Assert.Equal("lower", cache.Get(1)?.Name);

        //the same lower art again never shows, so it is released at once and the first one stays
        Now += MissedKeys<int>.RETRY_MS;
        Assert.Equal("lower", cache.Get(1)?.Name);
        Assert.True(reader.Given[1].Released);
        Assert.Equal(0, cache.RetiredCount);

        Now += 2 * MissedKeys<int>.RETRY_MS;
        Assert.Equal("higher", cache.Get(1)?.Name);
        Assert.False(reader.Given[0].Released);
        Assert.Equal(1, cache.RetiredCount);
    }

    [Fact]
    public void ALaterPacksArt_ReplacesTheLegacyFallback_WhenItReadsAtTheRetry()
    {
        var reader = new Reader();
        reader.Results.Enqueue((PackRead.Unreadable, null));
        reader.Results.Enqueue((PackRead.Unreadable, "lower"));
        using var cache = CacheOf(reader);

        Assert.Equal("legacy", cache.Get(1)?.Name);
        Now += MissedKeys<int>.RETRY_MS;

        Assert.Equal("lower", cache.Get(1)?.Name);
        Assert.Equal(1, cache.WaitingCount);
    }

    public static TheoryData<string> Kinds() => ["floor", "wall"];

    [Theory]
    [MemberData(nameof(Kinds))]
    public void AFloorOrWallReadThatFailsOneTime_GivesThePackArtThroughTheCache_AfterTheRetryTime(string kind)
    {
        var stream = Register("static_tiles", "tiles", new() { [$"{kind}00007.png"] = Png(SKColors.Red) });
        using var cache = new PackArtCache<int, SKImage>(
            kind == "floor" ? AssetPackRegistry.ReadFloorImage : AssetPackRegistry.ReadWallImage,
            static _ => SKImage.FromBitmap(new SKBitmap(1, 1)),
            static image => image.Dispose(),
            () => Now);

        stream.Failure = static () => new IOException("the disk is gone");
        Assert.Equal(1, cache.Get(7)?.Width);

        stream.Failure = null;
        Assert.Equal(1, cache.Get(7)?.Width);

        Now += MissedKeys<int>.RETRY_MS;
        Assert.Equal(2, cache.Get(7)?.Width);
    }

    //the icons of the UI renderer take the same cache over their pack read
    [Fact]
    public void AnAbilityIconReadThatFailsOneTime_GivesThePackArtThroughTheCache_AfterTheRetryTime()
    {
        var stream = Register("ability_icons", "icons", new() { ["skill0007.png"] = Png(SKColors.Red) });
        using var cache = new PackArtCache<int, SKImage>(
            static (int id, out SKImage? image) => AssetPackRegistry.ReadIconImage("skill", id, out image),
            static _ => SKImage.FromBitmap(new SKBitmap(1, 1)),
            static image => image.Dispose(),
            () => Now);

        stream.Failure = static () => new IOException("the disk is gone");
        Assert.Equal(1, cache.Get(7)?.Width);

        stream.Failure = null;
        Now += MissedKeys<int>.RETRY_MS;
        Assert.Equal(SKColors.Red, ColorOf(cache.Get(7)));
    }

    //a preload keeps what it read; an unreadable key reads again after its retry time, and the art replaces the value
    [Fact]
    public void APrimedUnreadableKey_ReadsAgainAfterTheRetryTime()
    {
        var reader = new Reader();
        reader.Results.Enqueue((PackRead.Found, "pack"));
        var replaced = new List<(int Key, Art? Old)>();
        using var cache = CacheOf(reader, replaced: replaced);
        var primed = new Art("primed");

        cache.Prime(1, PackRead.Unreadable, primed);

        Assert.True(cache.Contains(1));
        Assert.Same(primed, cache.Get(1));
        Assert.Equal(0, reader.Reads);

        Now += MissedKeys<int>.RETRY_MS;

        Assert.Equal("pack", cache.Get(1)?.Name);
        Assert.Equal((1, primed), Assert.Single(replaced));
        Assert.False(primed.Released);
    }

    //a primed value is art from the read, so an unreadable read again with a later pack's art keeps it
    [Fact]
    public void APrimedValue_IsNotReplacedByALaterPacksArt()
    {
        var reader = new Reader();
        reader.Results.Enqueue((PackRead.Unreadable, "lower"));
        using var cache = CacheOf(reader);
        var primed = new Art("primed");
        cache.Prime(1, PackRead.Unreadable, primed);

        Now += MissedKeys<int>.RETRY_MS;

        Assert.Same(primed, cache.Get(1));
        Assert.True(reader.Given.Single().Released);
    }

    //a primed key that read well is not read again, and a second prime of the key releases its value
    [Fact]
    public void APrimedKey_KeepsItsFirstValue()
    {
        var reader = new Reader();
        using var cache = CacheOf(reader);
        var first = new Art("first");
        var second = new Art("second");

        cache.Prime(1, PackRead.Found, first);
        cache.Prime(1, PackRead.Found, second);
        Now += MissedKeys<int>.MAX_RETRY_MS;

        Assert.Same(first, cache.Get(1));
        Assert.True(second.Released);
        Assert.Equal(0, reader.Reads);
        Assert.True(cache.Contains(1));
        Assert.False(cache.Contains(2));
    }

    //an owner that made nothing from a null fallback still learns that the key has art now (a theme part, phase 4)
    [Fact]
    public void ARecoveryFromANullFallback_TellsTheOwner()
    {
        var reader = new Reader();
        reader.Results.Enqueue((PackRead.Unreadable, null));
        reader.Results.Enqueue((PackRead.Found, "pack"));
        var replaced = new List<(int Key, Art? Old)>();
        using var cache = CacheOf(reader, fallback: null, replaced: replaced);

        Assert.Null(cache.Get(1));
        Now += MissedKeys<int>.RETRY_MS;

        Assert.Equal("pack", cache.Get(1)?.Name);
        Assert.Equal((1, (Art?)null), Assert.Single(replaced));
        Assert.Equal(0, cache.RetiredCount);
    }

    //a primed key with no value takes the fallback, as a get that read nothing does, and reads again when unreadable
    [Fact]
    public void APrimedNullValue_TakesTheFallback()
    {
        var reader = new Reader();
        reader.Results.Enqueue((PackRead.Found, "pack"));
        using var cache = CacheOf(reader);

        cache.Prime(1, PackRead.Unreadable, null);

        Assert.Equal("legacy", cache.Get(1)?.Name);
        Assert.Equal(0, reader.Reads);

        Now += MissedKeys<int>.RETRY_MS;
        Assert.Equal("pack", cache.Get(1)?.Name);
    }

    //a comparer that ignores case lets two cases of a name share one value and one retry time
    [Fact]
    public void TheComparer_LetsTwoCasesOfAKeyShareOneValueAndOneRetry()
    {
        var reads = new Queue<PackRead>([PackRead.Unreadable, PackRead.Found]);
        using var cache = new PackArtCache<string, Art>(
            (string key, out Art? value) =>
            {
                var result = reads.Dequeue();
                value = result == PackRead.Found ? new Art(key) : null;

                return result;
            },
            static _ => new Art("legacy"),
            static art => art.Released = true,
            () => Now,
            comparer: StringComparer.OrdinalIgnoreCase);

        var first = cache.Get("Field");
        Assert.Same(first, cache.Get("FIELD"));

        Now += MissedKeys<int>.RETRY_MS;
        Assert.Equal("field", cache.Get("field")?.Name);
        Assert.Empty(reads);
    }

    [Fact]
    public void TheEntries_AreTheValuesThatAreNotNull()
    {
        var reader = new Reader();
        reader.Results.Enqueue((PackRead.Missing, null));
        reader.Results.Enqueue((PackRead.Found, "pack"));
        using var cache = CacheOf(reader, fallback: null);

        cache.Get(1);
        cache.Get(2);

        var entry = Assert.Single(cache.Entries);
        Assert.Equal(2, entry.Key);
        Assert.Equal("pack", entry.Value.Name);
    }
}
