#region
using Brigid.Data.AssetPacks;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     The misses that a renderer keeps (<see cref="MissedKeys{TKey}" />, BRIG-178, BRIG-227): a pack read that could not
///     read the art now is not kept for good, and the art is tried again after a time that doubles.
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

        Assert.False(keys.IsWaiting(7));

        keys.Add(7);
        Now += RETRY - 1;

        Assert.True(keys.IsWaiting(7));
        Assert.False(keys.IsWaiting(8));

        Now += 1;

        Assert.False(keys.IsWaiting(7));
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
            Assert.True(keys.IsWaiting(7));
        }

        Now += 10;

        Assert.False(keys.IsWaiting(7));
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
            Assert.True(keys.IsWaiting(7));

            Now += 1;
            Assert.False(keys.IsWaiting(7));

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

        Assert.False(keys.IsWaiting(7));
    }

    [Fact]
    public void AKeyIsDueWhenItsRetryTimeEnds_AndNotBefore()
    {
        var keys = NewKeys();

        Assert.False(keys.IsDue(7));

        keys.Add(7);
        Now += RETRY - 1;

        Assert.False(keys.IsDue(7));

        Now += 1;

        Assert.True(keys.IsDue(7));
        Assert.False(keys.IsDue(8));
    }

    [Fact]
    public void ADueKeyStaysDueUntilItIsAddedOrRemoved()
    {
        var keys = NewKeys();
        keys.Add(7);
        Now += RETRY * 10;

        Assert.True(keys.IsDue(7));

        keys.Add(7);

        Assert.False(keys.IsDue(7));
    }

    [Fact]
    public void RemoveForgetsOneKey_AndCountFollows()
    {
        var keys = NewKeys();
        keys.Add(7);
        keys.Add(8);

        Assert.Equal(2, keys.Count);

        keys.Remove(7);

        Assert.Equal(1, keys.Count);
        Assert.False(keys.IsWaiting(7));
        Assert.False(keys.IsDue(7));
        Assert.True(keys.IsWaiting(8));

        //a removed key starts again at the first retry time
        keys.Add(7);
        Now += RETRY;

        Assert.True(keys.IsDue(7));
    }

    [Fact]
    public void Note_AddsAnUnreadableRead_AndRemovesEachOtherRead()
    {
        var keys = NewKeys();

        keys.Note(7, PackRead.Unreadable);
        Assert.True(keys.IsWaiting(7));

        keys.Note(7, PackRead.Found);
        Assert.Equal(0, keys.Count);

        keys.Note(7, PackRead.Unreadable);
        keys.Note(7, PackRead.Missing);
        Assert.Equal(0, keys.Count);
    }
}
