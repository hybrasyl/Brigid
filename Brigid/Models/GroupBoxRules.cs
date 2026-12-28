#region
using DALib.Networking.Packets.Server;
#endregion

namespace Brigid.Models;

/// <summary>
///     A group box that the player makes or changes, from either HUD: the name, the note, the level range, and the count
///     wanted of each class in the order of <see cref="GroupBoxRules.Classes" />.
/// </summary>
public sealed record GroupBoxRequest(string Name, string Note, byte LowestLevel, byte HighestLevel, IReadOnlyList<byte> Wanted);

/// <summary>
///     The facts of the retail group box that the group window of the retail layouts and Group Recruitment of the new HUD
///     (BRIG-200) share: the classes in the order of the packet, the counts of a group box from the server, the default
///     values of a new box, and the rules of the form.
/// </summary>
public static class GroupBoxRules
{
    /// <summary>The classes of the retail group box, in the order of the packet.</summary>
    public static readonly string[] Classes = ["Warrior", "Wizard", "Rogue", "Priest", "Monk"];

    public const int WARRIOR = 0;
    public const int WIZARD = 1;
    public const int ROGUE = 2;
    public const int PRIEST = 3;
    public const int MONK = 4;

    /// <summary>The level range of a new group box.</summary>
    public const byte LOWEST_LEVEL = 1;

    public const byte HIGHEST_LEVEL = 99;

    /// <summary>The most members that a group holds: the rows of the retail group window.</summary>
    public const int MAX_MEMBERS = 13;

    public const string LEVEL_ERROR = "The level range is not valid.";
    public static readonly string SizeError = $"A group holds {MAX_MEMBERS} members at most.";

    /// <summary>The count wanted of each class, in the order of <see cref="Classes" />.</summary>
    public static byte[] Wanted(GroupRecruitInfo info) => [info.WarriorsWanted, info.WizardsWanted, info.RoguesWanted, info.PriestsWanted, info.MonksWanted];

    /// <summary>The count of each class in the group now, in the order of <see cref="Classes" />.</summary>
    public static byte[] Current(GroupRecruitInfo info) => [info.CurrentWarriors, info.CurrentWizards, info.CurrentRogues, info.CurrentPriests, info.CurrentMonks];

    /// <summary>
    ///     The error of a form, or null: a level out of 1 to 99 or a lowest level over the highest, or more members wanted
    ///     than a group holds.
    /// </summary>
    public static string? ErrorOf(int? lowest, int? highest, int wanted)
    {
        if (lowest is not (>= LOWEST_LEVEL and <= HIGHEST_LEVEL) || highest is not (>= LOWEST_LEVEL and <= HIGHEST_LEVEL) || (lowest > highest))
            return LEVEL_ERROR;

        return wanted > MAX_MEMBERS ? SizeError : null;
    }
}
