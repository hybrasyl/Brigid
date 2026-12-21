#region
using Brigid.Rendering;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     The misses that a renderer keeps (<see cref="MissedKeys{TKey}" />, BRIG-178): a pack reports a read that fails as
///     an entry that is not there, so a miss is not kept for good, and the art is tried again after a time that doubles.
/// </summary>
public sealed class MissedKeysTests
{
    private const long RETRY = MissedKeys<int>.RETRY_MS;

    private long Now = 1000;

    private MissedKeys<int> NewKeys() => new(() => Now);

    [Fact]
    public void AMissIsKeptForTheRetryTimeOnly()
    {
        var keys = NewKeys();

        Assert.False(keys.Contains(7));

        keys.Add(7);
        Now += RETRY - 1;

        Assert.True(keys.Contains(7));
        Assert.False(keys.Contains(8));

        Now += 1;

        Assert.False(keys.Contains(7));
    }

    //a renderer adds the key at each frame that it serves the placeholder, also while the key is held; that must not
    //restart the time, else the key is never tried again
    [Fact]
    public void AnAddWhileHeldKeepsTheTime()
    {
        var keys = NewKeys();
        keys.Add(7);

        for (var frame = 0; frame < 10; frame++)
        {
            Now += RETRY / 10 - 1;
            keys.Add(7);
            Assert.True(keys.Contains(7));
        }

        Now += 10;

        Assert.False(keys.Contains(7));
    }

    //art that never loads is tried at 2, 4, 8 ... s after each miss, to at most the longest time
    [Fact]
    public void EachMissAgainDoublesTheTime()
    {
        var keys = NewKeys();
        var expected = RETRY;
        keys.Add(7);

        for (var miss = 0; miss < 8; miss++)
        {
            Now += expected - 1;
            Assert.True(keys.Contains(7));

            Now += 1;
            Assert.False(keys.Contains(7));

            keys.Add(7);
            expected = Math.Min(expected * 2, MissedKeys<int>.MAX_RETRY_MS);
        }

        Assert.Equal(MissedKeys<int>.MAX_RETRY_MS, expected);
    }

    [Fact]
    public void ClearForgetsEachMiss()
    {
        var keys = NewKeys();
        keys.Add(7);
        Now += RETRY;

        //the second miss waits twice as long; the clear forgets it, so the next miss waits the first time again
        keys.Add(7);
        keys.Clear();
        keys.Add(7);
        Now += RETRY;

        Assert.False(keys.Contains(7));
    }
}
