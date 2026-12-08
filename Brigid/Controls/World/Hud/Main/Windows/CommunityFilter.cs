#region
using Brigid.Models;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>The class drop-down of the Community window: all Aislings, a base class, or the masters.</summary>
internal enum CommunityClass
{
    All,
    Warrior,
    Rogue,
    Wizard,
    Priest,
    Monk,
    Peasant,
    Master
}

/// <summary>
///     The filter of the world list in the Community window (BRIG-154): a class and a level range. An entry with no level
///     (retail sends none) passes the level range; the window disables the level fields while no entry has a level.
/// </summary>
internal sealed record CommunityFilter(CommunityClass Class = CommunityClass.All, int? Lowest = null, int? Highest = null)
{
    /// <summary>The filter that shows every Aisling.</summary>
    public static readonly CommunityFilter None = new();

    /// <summary>The entries of the class drop-down, one for each <see cref="CommunityClass" /> in its order, with the server's names.</summary>
    public static string[] ClassNames(bool hybrasyl) => Enum.GetValues<CommunityClass>().Select(value => ClassName(value, hybrasyl)).ToArray();

    private static string ClassName(CommunityClass value, bool hybrasyl)
        => value switch
        {
            CommunityClass.Priest => WorldListRules.ClassName(BaseClass.Priest, hybrasyl),
            CommunityClass.Monk => WorldListRules.ClassName(BaseClass.Monk, hybrasyl),
            _ => value.ToString()
        };

    public bool Matches(WorldListEntry entry)
    {
        var classMatches = Class switch
        {
            CommunityClass.All => true,
            CommunityClass.Master => entry.IsMaster,
            CommunityClass.Warrior => entry.BaseClass == BaseClass.Warrior,
            CommunityClass.Rogue => entry.BaseClass == BaseClass.Rogue,
            CommunityClass.Wizard => entry.BaseClass == BaseClass.Wizard,
            CommunityClass.Priest => entry.BaseClass == BaseClass.Priest,
            CommunityClass.Monk => entry.BaseClass == BaseClass.Monk,
            CommunityClass.Peasant => entry.BaseClass == BaseClass.Peasant,
            _ => true
        };

        if (!classMatches || entry.Level is not { } level)
            return classMatches;

        return ((Lowest is null) || (level >= Lowest)) && ((Highest is null) || (level <= Highest));
    }
}
