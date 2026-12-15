namespace Brigid.Systems;

/// <summary>
///     The homepage URL that a world sent for the homepage request (0x68), and the name of that world. The lobby keeps it
///     while the player stays with that world, and forgets it at a pick of another world.
/// </summary>
public sealed record LobbyHomepage(string World, string Url);
