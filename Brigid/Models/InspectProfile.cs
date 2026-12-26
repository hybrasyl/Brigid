#region
using Chaos.DarkAges.Definitions;
using DALib.Networking.Packets.Server;
using SocialStatus = Chaos.DarkAges.Definitions.SocialStatus;
#endregion

namespace Brigid.Models;

/// <summary>An item that another player wears: the slot on the wire, the item sprite and its colour.</summary>
public readonly record struct InspectItem(EquipmentSlot Slot, ushort Sprite, DisplayColor Color);

/// <summary>
///     Another player's profile as the server sends it (<c>0x34</c>), for the Inspect window of the new HUD (BRIG-196) and the
///     status book of the retail layouts, which also shows the nation badge and the social status: the
///     facts of the Details window, the equipment, the portrait, the profile text, the legend, and whether the player's
///     group is open. Retail sends no species, so it is empty, and no item names, so the slots have no name.
/// </summary>
public sealed record InspectProfile(
    uint EntityId,
    string Name,
    string ClassName,
    string Species,
    string GuildName,
    string GuildRank,
    string NationName,
    string Title,
    byte[]? Portrait,
    string ProfileText,
    IReadOnlyList<InspectItem> Equipment,
    IReadOnlyList<LegendMarkEntry> LegendMarks,
    bool GroupOpen,
    byte NationId,
    SocialStatus Status)
{
    /// <summary>True when the player can ask to join this player's group.</summary>
    public bool CanAskToJoin => GroupOpen && (Name.Length > 0);

    /// <summary>The item in a slot, or null for an empty slot.</summary>
    public InspectItem? ItemIn(EquipmentSlot slot)
    {
        foreach (var item in Equipment)
            if ((item.Slot == slot) && (item.Sprite != 0))
                return item;

        return null;
    }

    /// <summary>The tooltip of the group button.</summary>
    public string GroupHint => GroupOpen ? "Ask to join the group" : "Group closed";

    /// <summary>
    ///     The profile of a packet. The nation name comes from the metafiles and the marks from the world screen, which
    ///     gives each mark its colour.
    /// </summary>
    public static InspectProfile From(ProfilePacket packet, string nationName, IReadOnlyList<LegendMarkEntry> marks)
        => new(
            packet.Id,
            packet.Name,
            packet.ClassName,
            string.Empty,
            packet.GuildName,
            packet.GuildRank,
            nationName,
            packet.Title,
            packet.Portrait,
            packet.ProfileText,
            packet.Equipment.Select(slot => new InspectItem((EquipmentSlot)(byte)slot.Slot, slot.Sprite, (DisplayColor)slot.Color)).ToList(),
            marks,
            packet.GroupOpen,
            packet.NationFlag,
            (SocialStatus)(byte)packet.SocialStatus);
}
