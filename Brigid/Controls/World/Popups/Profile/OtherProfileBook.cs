#region
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.World.Popups.Profile;

/// <summary>
///     The status book of another player on the retail layouts (BRIG-156 E4), read-only, as the Inspect window is on New: the
///     Equip and the Legend page. The title is the player's name. G asks to join the player's group; while the group is
///     closed, G is dim and a click sends nothing.
/// </summary>
internal sealed class OtherProfileBook : StatusBookFrame
{
    private readonly LegendWindowControl Legend;

    public OtherProfileBook(
        Func<ushort, DisplayColor, IconTexture?>? itemIcon = null,
        Func<byte, Texture2D?>? nationBadge = null,
        Func<byte, Texture2D?>? markIcon = null)
        //the legend page shows only the marks of ShowOther, so its own profile stays empty
        : this(new StatusBookEquipPage(true, itemIcon, nationBadge), new LegendWindowControl(new SelfProfile(), markIcon) { Name = "legend" }) { }

    private OtherProfileBook(StatusBookEquipPage equip, LegendWindowControl legend)
        : base("other_profile", string.Empty, (StatusBookTab.Equipment, "Equip", equip), (StatusBookTab.Legend, "Legend", legend))
    {
        Equip = equip;
        Legend = legend;
        GroupButton.TooltipLines = ButtonTooltip.Text(() => Profile?.GroupHint ?? string.Empty);

        GroupButton.Clicked += () =>
        {
            if (Profile is { CanAskToJoin: true } profile)
                GroupRequested?.Invoke(profile.Name);
        };
    }

    /// <summary>The group button: ask to join the group of the player with this name.</summary>
    public event Action<string>? GroupRequested;

    /// <summary>The profile that shows, or null while the book is closed.</summary>
    public InspectProfile? Profile { get; private set; }

    internal StatusBookEquipPage Equip { get; }

    internal IReadOnlyList<LegendMarkEntry> MarksShown => Legend.Marks;

    /// <summary>Opens the book on the Equip page of <paramref name="profile" />, in place of the profile before it.</summary>
    public void Show(InspectProfile profile, Texture2D? figure)
    {
        Profile = profile;
        SetTitle(profile.Name);
        SetModel(figure);

        foreach (var slot in Equip.SlotControls)
        {
            var wire = slot.Spec.Wire!.Value;
            Equip.ShowItem(wire, profile.ItemIn(wire) is { } item ? (item.Sprite, item.Color) : null);
        }

        Equip.ShowFields(profile.Name, profile.ClassName, profile.GuildName, profile.GuildRank, profile.Title);
        Equip.ShowNation(profile.NationId, profile.NationName);
        Equip.ShowStatus(profile.Status);
        Equip.ShowPortrait(profile.Portrait);
        Equip.ShowProfileText(profile.ProfileText);
        Legend.ShowOther(profile.LegendMarks);
        GroupButton.SetDimmed(!profile.GroupOpen);

        SwitchTab(StatusBookTab.Equipment);
        Show();
    }

    /// <summary>Shows the player's figure; the book owns it. Null when the aisling is not on the screen.</summary>
    public void SetModel(Texture2D? figure) => Equip.Model.SetTexture(figure);

    //the next open brings all of it again, so the closed book keeps no texture
    protected override void OnClosed()
    {
        Profile = null;
        SetModel(null);
        Equip.ShowPortrait(null);
    }
}
