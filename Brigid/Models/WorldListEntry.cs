#region
using Chaos.DarkAges.Definitions;
#endregion

namespace Brigid.Models;

/// <summary>
///     A single entry in the online users world list. Retail sends the name, the title, the class and the social status;
///     the level, the species and the location are Hybrasyl extensions that no packet sends yet (BRIG-154), so they are
///     null until one does.
/// </summary>
public sealed record WorldListEntry(
    string Name,
    string? Title,
    BaseClass BaseClass,
    bool IsMaster,
    bool IsGuilded,
    WorldListColor Color,
    SocialStatus SocialStatus,
    int? Level = null,
    string? Species = null,
    string? Location = null);