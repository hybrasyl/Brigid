#region
using Brigid.Data.AssetPacks;
#endregion

namespace Brigid.Systems;

/// <summary>
///     The music track that the game wants, and whether a pack read of it is owed (BRIG-227). The server sends a track one
///     time for each map, so a track that started, or did not start, while a music pack could not be read stays wanted, and
///     <see cref="SoundSystem.Update" /> tries it again when <see cref="IsDue" />. Game thread only.
/// </summary>
internal sealed class WantedMusic(Func<long>? clock = null)
{
    private readonly MissedKeys<int> Misses = new(clock);

    /// <summary>The wanted track; 0 for no music.</summary>
    public int Id { get; private set; }

    /// <summary>True when a music pack could not be read for the wanted track and its retry time ended.</summary>
    public bool IsDue => (Id > 0) && Misses.IsDue(Id);

    public void Want(int musicId) => Id = musicId;

    /// <summary>Takes the result of a read of the music packs for the wanted track, also when no source gave a track.</summary>
    public void Note(PackRead read) => Misses.Note(Id, read);
}
