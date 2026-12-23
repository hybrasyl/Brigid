#region
using Brigid.Data.AssetPacks;
using Brigid.Systems;
using Xunit;
using static Brigid.Tests.TestPacks;
#endregion

namespace Brigid.Tests;

//BRIG-227: the reads of the audio packs give the result of the walk, so a sound that loaded while a pack could not be
//read is read again
public sealed class SoundPackReadTests
{
    private long Now;
    private readonly List<nint> Freed = [];
    private bool Live;

    [Fact]
    public void ASoundEffectWhoseReadFailsOneTime_LoadsThePackChunk_AtItsNextPlayAfterTheRetryTime()
    {
        (var archive, var stream) = Archive(new() { ["sfx_1.wav"] = [5, 6] });
        SfxPack[] packs = [new(archive, Manifest("sound_effects", "a"))];
        var cache = new SoundChunkCache<int>(id => SoundSystem.LoadEffect(packs, id, Decode, static _ => 7), Freed.Add, _ => Live, 8, () => Now);
        stream.Failure = static () => new IOException("gone");

        Assert.Equal(7, cache.Get(1));

        stream.Failure = null;
        Assert.Equal(7, cache.Get(1));

        Now = MissedKeys<int>.RETRY_MS;
        Live = true;
        Assert.Equal(105, cache.Get(1));

        cache.FreeRetired();
        Assert.Empty(Freed);

        Live = false;
        cache.FreeRetired();
        Assert.Equal([7], Freed);
    }

    [Fact]
    public void AnEntryThatDoesNotDecode_PassesToTheNextPack()
    {
        (var first, _) = Archive(new() { ["sfx_1.wav"] = [0] });
        (var second, _) = Archive(new() { ["sfx_1.wav"] = [5] });
        SfxPack[] packs = [new(first, Manifest("sound_effects", "a")), new(second, Manifest("sound_effects", "b"))];

        Assert.Equal(new SoundLoad(105, true, PackRead.Found), SoundSystem.LoadEffect(packs, 1, Decode, static _ => 7));
    }

    [Fact]
    public void ALowerPacksEntry_IsUnreadable_WhileAHigherPackCannotBeRead()
    {
        (var first, var stream) = Archive(new() { ["sfx_1.wav"] = [4] });
        (var second, _) = Archive(new() { ["sfx_1.wav"] = [5] });
        SfxPack[] packs = [new(first, Manifest("sound_effects", "a")), new(second, Manifest("sound_effects", "b"))];
        stream.Failure = static () => new IOException("gone");

        Assert.Equal(new SoundLoad(105, true, PackRead.Unreadable), SoundSystem.LoadEffect(packs, 1, Decode, static _ => 7));
    }

    [Fact]
    public void AnEffectThatNoPackHas_IsTheLegacySound_AndMissing()
    {
        (var archive, _) = Archive(new() { ["sfx_2.wav"] = [5] });
        SfxPack[] packs = [new(archive, Manifest("sound_effects", "a"))];

        Assert.Equal(new SoundLoad(7, false, PackRead.Missing), SoundSystem.LoadEffect(packs, 1, Decode, static _ => 7));
    }

    [Fact]
    public void AnEmptyEntry_PassesToTheNextPack_WithNoTake()
    {
        (var first, _) = Archive(new() { ["sfx_1.wav"] = [] });
        (var second, _) = Archive(new() { ["sfx_1.wav"] = [5] });
        AudioPack[] packs = [new SfxPack(first, Manifest("sound_effects", "a")), new SfxPack(second, Manifest("sound_effects", "b"))];
        var taken = new List<int>();

        Assert.Equal(PackRead.Found, AudioPack.ReadFirst(packs, 1, bytes =>
        {
            taken.Add(bytes.Length);

            return true;
        }));
        Assert.Equal([1], taken);
    }

    [Fact]
    public void AnAmbientPack_GivesNoEntryOutsideItsRange_ThroughTheWalk()
    {
        (var archive, _) = Archive(new() { ["amb_300.wav"] = [5] });
        AudioPack[] packs = [new AmbientPack(archive, Manifest("ambient_sounds", "a"))];

        Assert.Equal(PackRead.Missing, AudioPack.ReadFirst(packs, 300, static _ => true));
    }

    [Fact]
    public void AMusicProbe_ReplacesTheLooseTrack_WhenItsPackReadsAgain()
    {
        (var archive, var stream) = Archive(new() { ["music_3.mp3"] = [1, 2] });
        MusicPack[] packs = [new(archive, Manifest("music", "a"))];
        stream.Failure = static () => new IOException("gone");

        Assert.Equal((PackRead.Unreadable, false), Probe(packs, null));

        stream.Failure = null;

        Assert.Equal((PackRead.Found, true), Probe(packs, null));
    }

    [Fact]
    public void AMusicProbe_ReplacesTheLooseTrack_WithALowerPacksTrack_WhileAHigherPackCannotBeRead()
    {
        (var first, var stream) = Archive(new() { ["music_3.mp3"] = [1] });
        (var second, _) = Archive(new() { ["music_3.mp3"] = [2] });
        MusicPack[] packs = [new(first, Manifest("music", "a")), new(second, Manifest("music", "b"))];
        stream.Failure = static () => new IOException("gone");

        Assert.Equal((PackRead.Unreadable, true), Probe(packs, null));
    }

    //the track that plays is a pack's track: a lower pack's track cannot take its place, so it is not read
    [Fact]
    public void AMusicProbe_OverAPacksTrack_StopsAtAPackThatCannotBeRead()
    {
        (var first, var stream) = Archive(new() { ["music_3.mp3"] = [1] });
        (var second, var lower) = Archive(new() { ["music_3.mp3"] = [2] });
        MusicPack[] packs = [new(first, Manifest("music", "a")), new(second, Manifest("music", "b"))];
        stream.Failure = static () => new IOException("gone");
        var reads = lower.Reads;

        Assert.Equal((PackRead.Unreadable, false), Probe(packs, packs[1]));
        Assert.Equal(reads, lower.Reads);

        stream.Failure = null;

        Assert.Equal((PackRead.Found, true), Probe(packs, packs[1]));
    }

    //an entry that the mixer refuses must not start the track that plays again: the loose track, or the lower pack's track
    //that then answers
    [Fact]
    public void AMusicProbe_KeepsTheTrackThatPlays_WhenTheMixerRefusesTheEntryThatReadsAgain()
    {
        (var first, _) = Archive(new() { ["music_3.mp3"] = [0] });
        (var second, _) = Archive(new() { ["music_3.mp3"] = [2] });
        MusicPack[] packs = [new(first, Manifest("music", "a")), new(second, Manifest("music", "b"))];

        Assert.Equal((PackRead.Missing, false), Probe(packs[..1], null));
        Assert.Equal((PackRead.Found, false), Probe(packs, packs[1]));
    }

    private static (PackRead Read, bool Replaces) Probe(MusicPack[] packs, AudioPack? kept)
        => (SoundSystem.ProbeMusic(packs, 3, Loads, kept, out var replaces), replaces);

    //the server sends a track one time for each map, so a track with no other source stayed silent
    [Fact]
    public void AWantedTrack_IsDueAfterTheRetryTime_UntilItsPackReads()
    {
        var music = new WantedMusic(() => Now);
        music.Want(3);
        Assert.False(music.IsDue);

        music.Note(PackRead.Unreadable);
        Assert.False(music.IsDue);

        Now = MissedKeys<int>.RETRY_MS;
        Assert.True(music.IsDue);

        music.Note(PackRead.Found);
        Assert.False(music.IsDue);
    }

    [Fact]
    public void ATrackThatIsNotWantedAnyMore_IsNotDue()
    {
        var music = new WantedMusic(() => Now);
        music.Want(3);
        music.Note(PackRead.Unreadable);
        Now = MissedKeys<int>.RETRY_MS;

        music.Want(4);
        Assert.False(music.IsDue);

        music.Want(0);
        Assert.False(music.IsDue);
    }

    //over kept art that is from a pack, only the first pack's art takes its place; over the fallback, any pack's art does
    [Theory]
    [InlineData(PackRead.Found, true, true, true)]
    [InlineData(PackRead.Found, true, false, true)]
    [InlineData(PackRead.Unreadable, true, false, true)]
    [InlineData(PackRead.Unreadable, true, true, false)]
    [InlineData(PackRead.Unreadable, false, false, false)]
    [InlineData(PackRead.Missing, false, false, false)]
    [InlineData(PackRead.Missing, true, false, true)]
    public void NewArt_ReplacesTheKeptArt_OnlyFromTheFirstPack_OrOverTheFallback(PackRead read, bool fromPack, bool keptFromPack, bool replaces)
        => Assert.Equal(replaces, PackWalk.Replaces(read, fromPack, keptFromPack));

    private static bool Loads(byte[] bytes) => Decode(bytes) != nint.Zero;

    //a first byte of 0 does not decode
    private static nint Decode(byte[] bytes) => bytes[0] == 0 ? nint.Zero : 100 + bytes[0];
}
