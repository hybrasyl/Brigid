#region
using Brigid.Data.Models;
using Brigid.Models;
using Brigid.Rendering;
using Chaos.DarkAges.Definitions;
using Chaos.Extensions.Common;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.ViewModel;

/// <summary>
///     The rules of the world list (<see cref="WorldList" />) that the classic Aisling list and the Community window of the
///     new HUD share: the class names, the text of an entry after its name, the colour of a name, and the family names
///     that colour it.
/// </summary>
internal static class WorldListRules
{
    /// <summary>
    ///     True for a Hybrasyl server, which uses the names Archon and Animist for the Priest and Monk paths. It reads the
    ///     server name (<c>ConnectionManager.ServerName</c>); a structured server-type flag can replace it later.
    /// </summary>
    public static bool IsHybrasyl(string serverName) => serverName.ContainsI("Hybrasyl");

    /// <summary>The name of a base class, as the server calls it.</summary>
    public static string ClassName(BaseClass baseClass, bool hybrasyl)
        => baseClass switch
        {
            BaseClass.Priest when hybrasyl => "Archon",
            BaseClass.Monk when hybrasyl => "Animist",
            _ => baseClass.ToString()
        };

    /// <summary>
    ///     The text of an entry after its name: "71 Human Priest, Mileth" with the parts that the server sends, so a retail
    ///     entry reads "Priest".
    /// </summary>
    public static string DetailText(WorldListEntry entry, bool hybrasyl)
    {
        var parts = new List<string>(3);

        if (entry.Level is { } level)
            parts.Add(level.ToString(System.Globalization.CultureInfo.InvariantCulture));

        if (!string.IsNullOrWhiteSpace(entry.Species))
            parts.Add(entry.Species);

        parts.Add(ClassName(entry.BaseClass, hybrasyl));

        var text = string.Join(' ', parts);

        return string.IsNullOrWhiteSpace(entry.Location) ? text : $"{text}, {entry.Location}";
    }

    /// <summary>What a name is to the player: family, a friend, or neither.</summary>
    public static NameKind KindOf(WorldListEntry entry, IReadOnlySet<string> family, IReadOnlySet<string> friends)
        => family.Contains(entry.Name) ? NameKind.Family
            : friends.Contains(entry.Name) ? NameKind.Friend
            : NameKind.Other;

    /// <summary>The colour of a name: family in hot pink, a friend in lime, else the colour that the server sends.</summary>
    public static Color NameColor(WorldListEntry entry, IReadOnlySet<string> family, IReadOnlySet<string> friends)
        => KindOf(entry, family, friends) switch
        {
            NameKind.Family => LegendColors.HotPink,
            NameKind.Friend => LegendColors.Lime,
            _ => ServerColor(entry.Color)
        };

    private static Color ServerColor(WorldListColor color)
        => color switch
        {
            WorldListColor.Invisble => Color.Transparent,
            WorldListColor.White => LegendColors.White,
            _ => LegendColors.Get((int)color)
        };

    /// <summary>The names of the player's family list that colour a name in the list.</summary>
    public static IEnumerable<string> FamilyNames(FamilyList? family)
        => family is null
            ? []
            : new[]
                {
                    family.Mother,
                    family.Father,
                    family.Son1,
                    family.Son2,
                    family.Brother1,
                    family.Brother2,
                    family.Brother3,
                    family.Brother4,
                    family.Brother5,
                    family.Brother6
                }.Where(name => !string.IsNullOrWhiteSpace(name))
                 .Select(name => name!);
}

/// <summary>What a name in the list is to the player, which sets its colour.</summary>
internal enum NameKind
{
    Other,
    Family,
    Friend
}
