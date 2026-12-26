#region
using Brigid.Rendering;
using Brigid.Systems;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using DALib.Networking.Packets.Server;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>
///     The entries of an NPC list (BRIG-198), from the list and from the player's books and inventory: a learn list has the
///     NPC's skills or spells, each marked when the book has it; a forget list has every skill or spell of the book, because
///     the packet names no slots; a list of the player's items has the inventory slots that it names; a catalog has its
///     items. Also the mode of a list and the request that a pick on it makes.
/// </summary>
internal static class NpcListContent
{
    /// <param name="menu">The body of the list.</param>
    /// <param name="type">The list type.</param>
    /// <param name="skills">The skill book.</param>
    /// <param name="spells">The spell book.</param>
    /// <param name="items">The inventory.</param>
    /// <param name="icons">The icon sources.</param>
    /// <param name="listed">
    ///     The items that the slots held when the list came (<see cref="ListedItems" />), or null for a list that just came. An
    ///     entry whose slot holds another item after a move leaves the list, so a pick does not offer an item that the server
    ///     did not name.
    /// </param>
    public static List<NpcListEntry> Build(
        NpcMenu? menu,
        MenuType type,
        SkillBook skills,
        SpellBook spells,
        Inventory items,
        NpcListIcons icons,
        IReadOnlyDictionary<byte, string>? listed = null)
    {
        var entries = new List<NpcListEntry>();

        switch (type)
        {
            case MenuType.ShowSkills when menu is SkillListMenu list:
                entries.AddRange(
                    list.Skills.Select(skill => new NpcListEntry(skill.Name, 0, icons.Skill(skill.Icon), skills.FindSlot(skill.Name) is not null)));

                break;
            case MenuType.ShowSpells when menu is SpellListMenu list:
                entries.AddRange(
                    list.Spells.Select(spell => new NpcListEntry(spell.Name, 0, icons.Spell(spell.Icon), spells.FindSlot(spell.Name) is not null)));

                break;
            case MenuType.ShowPlayerSkills:
                for (byte slot = 1; slot <= SkillBook.MAX_SLOTS; slot++)
                    if (skills.GetSlot(slot) is { IsOccupied: true } skill)
                        entries.Add(new NpcListEntry(skill.Name!, slot, icons.Skill(skill.Sprite)));

                break;
            case MenuType.ShowPlayerSpells:
                for (byte slot = 1; slot <= SpellBook.MAX_SLOTS; slot++)
                    if (spells.GetSlot(slot) is { IsOccupied: true } spell)
                        entries.Add(new NpcListEntry(spell.Name!, slot, icons.Spell(spell.Sprite)));

                break;
            case MenuType.ShowPlayerItems when menu is PlayerItemListMenu list:
                foreach (var slot in list.Slots)
                    if (items.GetSlot(slot) is { IsOccupied: true } item && (listed is null || (listed.GetValueOrDefault(slot) == item.Name)))
                        entries.Add(new NpcListEntry(item.NameWithCount ?? item.Name!, slot, icons.Item(item.Sprite, item.Color), Item: item.Name));

                break;
            case MenuType.ShowItems when menu is ItemListMenu list:
                entries.AddRange(list.Items.Select(item => new NpcListEntry(item.Name, 0, icons.Item(item.Sprite, (DisplayColor)item.Color))));

                break;
        }

        return entries;
    }

    /// <summary>The item of each inventory slot that a list names, from the entries of the list when it came.</summary>
    public static Dictionary<byte, string> ListedItems(IEnumerable<NpcListEntry> entries)
    {
        var listed = new Dictionary<byte, string>();

        foreach (var entry in entries)
            if (entry.Item is { } item)
                listed[entry.Slot] = item;

        return listed;
    }

    /// <summary>The mode of a list kind: learn, forget, or any other item list.</summary>
    public static NpcListMode ModeOf(MerchantListKind kind)
        => kind switch
        {
            MerchantListKind.LearnSkill or MerchantListKind.LearnSpell => NpcListMode.Learn,
            MerchantListKind.ForgetSkill or MerchantListKind.ForgetSpell => NpcListMode.Forget,
            _ => NpcListMode.Items
        };

    /// <summary>
    ///     The request of a pick of <paramref name="entry" /> on a list of <paramref name="kind" />: by slot on a forget list
    ///     and on a list of the player's items, with the ability or the item in that slot, else by name. The kind is the
    ///     window's, so a pick after the server's follow-up menus (which end the list in the menu state) opens the list again,
    ///     and the pick waits for it.
    /// </summary>
    public static MerchantRequest RequestFor(MerchantListKind kind, bool playerItems, NpcListEntry entry)
        => ModeOf(kind) == NpcListMode.Forget ? MerchantRequest.PickSlot(kind, entry.Slot, entry.Name)
            : playerItems ? MerchantRequest.PickSlot(kind, entry.Slot, entry.Item)
            : MerchantRequest.PickName(kind, entry.Name);
}

/// <summary>The mode of the NPC list window: what its entries are, and whether it has the tabs.</summary>
internal enum NpcListMode
{
    Learn,
    Forget,
    Items
}

/// <summary>
///     One entry of the NPC list window: the name that shows, the slot of a book or inventory entry (else 0), the icon, true
///     for a learn entry that the player knows already, and the item name of an inventory entry (else null).
/// </summary>
internal sealed record NpcListEntry(string Name, byte Slot, IconTexture? Icon, bool Known = false, string? Item = null);

/// <summary>The icon sources of <see cref="NpcListContent" />: a skill, a spell and an item sprite.</summary>
internal sealed record NpcListIcons(Func<ushort, IconTexture?> Skill, Func<ushort, IconTexture?> Spell, Func<ushort, DisplayColor, IconTexture?> Item)
{
    public static readonly NpcListIcons Renderer = new(
        static sprite => UiRenderer.Instance?.GetSkillIcon(sprite),
        static sprite => UiRenderer.Instance?.GetSpellIcon(sprite),
        HudItemSlotControl.ItemIcon);
}
