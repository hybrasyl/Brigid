#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Data.Models;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.World.Popups.Profile;

/// <summary>
///     The player's status book on the retail layouts (BRIG-156 E4), in place of the retail <c>_nui</c> panels: Equip,
///     Legend, Skills, Events, Album and Family. It follows the state objects, so an open book shows each change. The world
///     screen opens it with the self profile of the server.
/// </summary>
internal sealed class StatusBookControl : StatusBookFrame
{
    public const string TITLE = "Status book";
    public const string NO_PICTURES = "No pictures.";

    private readonly StatusBookSources Sources;
    private bool GroupOpen;

    public StatusBookControl(StatusBookSources sources)
        : this(
            sources,
            new StatusBookEquipPage(false, sources.ItemIcon, sources.NationBadge) { SlotLines = spec => LinesOf(sources.Equipment, spec) },
            new LegendWindowControl(sources.Profile, sources.MarkIcon) { Name = "legend" },
            new StatusBookSkillsPage(sources.Skills, sources.Spells, sources.Attributes, sources.AbilityState, sources.AbilityIcon),
            new StatusBookEventsPage(sources.Events),
            new StatusBookFamilyPage()) { }

    private StatusBookControl(
        StatusBookSources sources,
        StatusBookEquipPage equip,
        LegendWindowControl legend,
        StatusBookSkillsPage skills,
        StatusBookEventsPage events,
        StatusBookFamilyPage family)
        : base(
            "status_book",
            TITLE,
            (StatusBookTab.Equipment, "Equip", equip),
            (StatusBookTab.Legend, "Legend", legend),
            (StatusBookTab.Skills, "Skills", skills),
            (StatusBookTab.Events, "Events", events),
            (StatusBookTab.Album, "Album", NewAlbum()),
            (StatusBookTab.Family, "Family", family))
    {
        Sources = sources;
        Equip = equip;
        Legend = legend;
        Skills = skills;
        Events = events;
        FamilyPage = family;

        equip.UnequipRequested += slot => UnequipRequested?.Invoke(slot);
        equip.EquipRequested += slot => EquipRequested?.Invoke(slot);
        equip.ProfileTextClicked += () => ProfileTextRequested?.Invoke();
        skills.EntryClicked += entry => AbilityDetailsRequested?.Invoke(entry);
        events.EntryClicked += (entry, state) => EventDetailsRequested?.Invoke(entry, state);

        GroupButton.TooltipLines = ButtonTooltip.Text(() => GroupOpen ? "Group open" : "Group closed");
        GroupButton.Clicked += () => GroupToggled?.Invoke();
        SetGroupOpen(false);

        Sources.Equipment.SlotChanged += ShowSlot;
        Sources.Equipment.SlotCleared += ShowSlot;
        Sources.Equipment.Cleared += ShowEquipment;
        Sources.Profile.Changed += ShowProfile;
        Sources.Attributes.Changed += ShowStats;
    }

    public event Action<EquipmentSlot>? UnequipRequested;

    /// <summary>An item of the inventory slot dropped on an equipment slot.</summary>
    public event Action<byte>? EquipRequested;

    /// <summary>A click on the profile text: open the editor.</summary>
    public event Action? ProfileTextRequested;

    /// <summary>The group button: open or close the player's group.</summary>
    public event Action? GroupToggled;

    public event Action<AbilityMetadataEntry>? AbilityDetailsRequested;
    public event Action<EventMetadataEntry, EventState>? EventDetailsRequested;

    /// <summary>The names in the ten fields of the Family page.</summary>
    public FamilyList Family
    {
        get => FamilyPage.Family;
        set => FamilyPage.Family = value;
    }

    internal StatusBookEquipPage Equip { get; }

    internal LegendWindowControl Legend { get; }

    internal StatusBookSkillsPage Skills { get; }

    internal StatusBookEventsPage Events { get; }

    internal StatusBookFamilyPage FamilyPage { get; }

    /// <summary>Shows the abilities of the player's class with their states now, or none for null.</summary>
    public void ShowAbilities(AbilityMetadata? metadata) => Skills.ShowMetadata(metadata);

    public void ShowSpouse(string? name) => FamilyPage.ShowSpouse(name ?? string.Empty);

    public void ShowStatus(SocialStatus status) => Equip.ShowStatus(status);

    /// <summary>Shows whether the player's group is open: G is dim while it is closed.</summary>
    public void SetGroupOpen(bool open)
    {
        GroupOpen = open;
        GroupButton.SetDimmed(!open);
    }

    /// <summary>Shows the player's figure; the book owns it.</summary>
    public void SetModel(Texture2D? figure) => Equip.Model.SetTexture(figure);

    //a closed book does not follow its sources, so each open reads them. The slots ask for their icons again, so the art of
    //a pack that could not be read shows (BRIG-227)
    public override void Show()
    {
        base.Show();
        ShowEquipment();
        ShowProfile();
        ShowStats();
    }

    public override void Dispose()
    {
        Sources.Equipment.SlotChanged -= ShowSlot;
        Sources.Equipment.SlotCleared -= ShowSlot;
        Sources.Equipment.Cleared -= ShowEquipment;
        Sources.Profile.Changed -= ShowProfile;
        Sources.Attributes.Changed -= ShowStats;

        base.Dispose();
    }

    protected override void OnClosed()
    {
        FamilyPage.EndTyping();

        //the next open brings a new figure
        SetModel(null);
    }

    private static IReadOnlyList<TooltipLine> LinesOf(Equipment items, EquipmentSlotSpec spec)
        => items.GetSlot(spec.Wire!.Value) is { } item
            ? ItemTooltip.LinesOf(item.Name ?? string.Empty, item.CurrentDurability, item.MaxDurability)
            : ItemTooltip.LinesOf(spec.Name, 0, 0);

    private static UILabel NewAlbum()
    {
        var album = HudText.Label("album", ThemeRoles.TextDisabled, HorizontalAlignment.Center);
        album.Text = NO_PICTURES;

        return album;
    }

    private void ShowEquipment()
    {
        foreach (var slot in Equip.SlotControls)
            ShowSlot(slot.Spec.Wire!.Value);
    }

    private void ShowSlot(EquipmentSlot slot)
    {
        if (Visible)
            Equip.ShowItem(slot, Sources.Equipment.GetSlot(slot) is { } item ? (item.Sprite, item.Color) : null);
    }

    private void ShowProfile()
    {
        if (!Visible)
            return;

        var profile = Sources.Profile;
        Equip.ShowFields(profile.Name, profile.ClassName, profile.GuildName, profile.GuildRank, profile.Title);
        Equip.ShowNation(profile.NationId, profile.NationName);
        Equip.ShowPortrait(profile.Portrait);
        Equip.ShowProfileText(profile.ProfileText);
        FamilyPage.ShowSelf(profile.Name);
    }

    private void ShowStats()
    {
        if (!Visible)
            return;

        var stats = Sources.Attributes;
        Equip.ShowStats(stats.Str, stats.Wis, stats.Dex, stats.Int, stats.Con, stats.Ac);
    }
}

/// <summary>The state that the status book shows, and the sources of its images; a null source reads the UI renderer.</summary>
internal sealed record StatusBookSources(
    Equipment Equipment,
    SelfProfile Profile,
    PlayerAttributes Attributes,
    EventList Events,
    SkillBook Skills,
    SpellBook Spells)
{
    public Func<ushort, DisplayColor, IconTexture?>? ItemIcon { get; init; }
    public Func<byte, Texture2D?>? NationBadge { get; init; }
    public Func<byte, Texture2D?>? MarkIcon { get; init; }
    public Func<AbilityMetadataEntry, AbilityIconState>? AbilityState { get; init; }
    public Func<AbilityMetadataEntry, AbilityIconState, IconTexture?>? AbilityIcon { get; init; }
}
