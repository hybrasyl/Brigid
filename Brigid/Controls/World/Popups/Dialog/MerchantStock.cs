#region
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Data;
using Brigid.Data.Models;
using Brigid.Rendering;
using Chaos.DarkAges.Definitions;
using Chaos.Extensions.Common;
using DALib.Networking.Packets.Server;
#endregion

namespace Brigid.Controls.World.Popups.Dialog;

/// <summary>
///     The stock of a merchant or a bank list (an <see cref="ItemListMenu" />, 0x2F type 4), read the same way by the classic
///     <see cref="BankShopPanel" /> and the new HUD's Merchant and Vault windows (BRIG-198): each entry with its icon, the
///     number of the wire's cost field (the price of a shop, the stored count of a bank), and the category, the
///     description, the level, the class and the weight from the item metafile. The categories sort by name, with "Other"
///     (an entry with no category) last. The tooltip lines are the name, the class, the level, the weight and the
///     description.
/// </summary>
internal static class MerchantStock
{
    /// <summary>The category of an entry with no category in the metafile.</summary>
    public const string OTHER = "Other";

    /// <summary>The entries of a catalog list with the icons of <see cref="UiRenderer" />; none for any other menu.</summary>
    public static List<MerchantStockEntry> Build(NpcMenu? menu) => menu is ItemListMenu items ? Build(items) : [];

    /// <summary>The entries of a list, in the order of the list.</summary>
    /// <param name="menu">The list.</param>
    /// <param name="iconSource">The icon of an item sprite in a colour; null for the icons of <see cref="UiRenderer" />.</param>
    /// <param name="metadataSource">The metafile entries of item names; null for <see cref="DataContext.MetaFiles" />.</param>
    public static List<MerchantStockEntry> Build(
        ItemListMenu menu,
        Func<ushort, DisplayColor, IconTexture?>? iconSource = null,
        Func<string[], IDictionary<string, ItemMetadataEntry>>? metadataSource = null)
    {
        iconSource ??= HudItemSlotControl.ItemIcon;
        metadataSource ??= static names => DataContext.MetaFiles.GetItemMetadata(names);

        var items = menu.Items;
        var metadata = metadataSource(items.Select(item => item.Name).ToArray());
        var entries = new List<MerchantStockEntry>(items.Count);

        foreach (var item in items)
        {
            metadata.TryGetValue(item.Name, out var meta);

            entries.Add(
                new MerchantStockEntry(
                    item.Name,
                    iconSource(item.Sprite, (DisplayColor)item.Color),
                    (int)item.Cost,
                    meta?.Category ?? string.Empty,
                    meta?.Description ?? string.Empty,
                    meta?.Level,
                    meta?.Class,
                    meta?.Weight));
        }

        return entries;
    }

    /// <summary>The category of an entry: its metafile category, else <see cref="OTHER" />.</summary>
    public static string CategoryOf(MerchantStockEntry entry) => entry.Category.Length > 0 ? entry.Category : OTHER;

    /// <summary>The categories of the entries, each once, sorted by name, with <see cref="OTHER" /> last.</summary>
    public static List<string> Categories(IEnumerable<MerchantStockEntry> entries)
    {
        var categories = entries.Select(CategoryOf).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        categories.Sort((a, b) =>
        {
            var aOther = a.EqualsI(OTHER);
            var bOther = b.EqualsI(OTHER);

            if (aOther != bOther)
                return aOther ? 1 : -1;

            return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        });

        return categories;
    }

    /// <summary>The tooltip lines of an entry: the name and "Description:" are headings in the title colour.</summary>
    public static List<TooltipLine> TooltipLines(MerchantStockEntry entry)
    {
        var lines = new List<TooltipLine> { TooltipLine.Themed(entry.Name, ThemeRoles.TextTitle) };

        if (entry.Class is { } cls)
        {
            var name = (BaseClass)cls == BaseClass.Peasant ? "all class" : ((BaseClass)cls).ToString();
            lines.Add(TooltipLine.Themed($"Class: {name}", ThemeRoles.Text));
        }

        if (entry.Level is { } level)
            lines.Add(TooltipLine.Themed($"Level: {(level == 0 ? "no limit" : level.ToString())}", ThemeRoles.Text));

        if (entry.Weight is { } weight)
            lines.Add(TooltipLine.Themed($"Weight: {weight}", ThemeRoles.Text));

        if (!string.IsNullOrWhiteSpace(entry.Description))
        {
            lines.Add(TooltipLine.Themed("Description:", ThemeRoles.TextTitle));
            lines.Add(TooltipLine.Themed(entry.Description, ThemeRoles.Text));
        }

        return lines;
    }
}

/// <summary>One entry of a merchant or bank list (<see cref="MerchantStock" />).</summary>
internal sealed record MerchantStockEntry(
    string Name,
    IconTexture? Icon,
    int Count,
    string Category = "",
    string Description = "",
    int? Level = null,
    byte? Class = null,
    int? Weight = null);
