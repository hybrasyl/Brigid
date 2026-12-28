#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Data.Models;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Systems;
using Brigid.ViewModel;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Popups.Profile;

/// <summary>
///     The Skills page of the status book (BRIG-156 E4): the spells and the skills of the player's class, from the class
///     metadata, with the state of each one in its icon and its second line. The states follow the books and the attributes.
/// </summary>
internal sealed class StatusBookSkillsPage : UIPanel
{
    private readonly SkillBook SkillBook;
    private readonly SpellBook SpellBook;
    private readonly PlayerAttributes Attributes;
    private readonly Func<AbilityMetadataEntry, AbilityIconState> StateOf;
    private readonly Func<AbilityMetadataEntry, AbilityIconState, IconTexture?> IconOf;
    private AbilityRequirementInputs Inputs;

    /// <param name="stateOf">The state of an ability; null for the rules of <see cref="AbilityRequirements" />.</param>
    /// <param name="iconOf">The icon of an ability in a state; null for the icons of the UI renderer.</param>
    public StatusBookSkillsPage(
        SkillBook skillBook,
        SpellBook spellBook,
        PlayerAttributes attributes,
        Func<AbilityMetadataEntry, AbilityIconState>? stateOf = null,
        Func<AbilityMetadataEntry, AbilityIconState, IconTexture?>? iconOf = null)
    {
        Name = "skills";
        SkillBook = skillBook;
        SpellBook = spellBook;
        Attributes = attributes;
        StateOf = stateOf ?? AbilityRequirements.ResolveIconState;
        IconOf = iconOf ?? ((entry, state) => AbilityRequirements.ResolveIcon(entry, state));
        Spells = NewList("spells", "Spells", StatusBookLayout.LeftColumn);
        Skills = NewList("skills", "Skills", StatusBookLayout.RightColumn);

        Inputs = AbilityRequirementInputs.Of(Attributes);
        SkillBook.SlotChanged += OnBookChanged;
        SkillBook.Cleared += ShowStates;
        SpellBook.SlotChanged += OnBookChanged;
        SpellBook.Cleared += ShowStates;
        Attributes.Changed += OnAttributesChanged;
    }

    public event Action<AbilityMetadataEntry>? EntryClicked;

    internal StatusBookEntryList<AbilityMetadataEntry> Spells { get; }

    internal StatusBookEntryList<AbilityMetadataEntry> Skills { get; }

    /// <summary>Shows <paramref name="metadata" />, or two empty lists for null. The same abilities keep the scroll.</summary>
    public void ShowMetadata(AbilityMetadata? metadata)
    {
        Spells.SetEntries(metadata?.Spells ?? []);
        Skills.SetEntries(metadata?.Skills ?? []);
    }

    public override void Dispose()
    {
        SkillBook.SlotChanged -= OnBookChanged;
        SkillBook.Cleared -= ShowStates;
        SpellBook.SlotChanged -= OnBookChanged;
        SpellBook.Cleared -= ShowStates;
        Attributes.Changed -= OnAttributesChanged;
        base.Dispose();
    }

    /// <summary>The second line of an ability: learned, or what the player needs for it.</summary>
    internal static string DetailOf(AbilityMetadataEntry entry, AbilityIconState state)
        => state == AbilityIconState.Known ? "Learned"
            : entry.RequiresMaster ? "Master"
            : entry.AbilityLevel > 0 ? $"Ability {entry.AbilityLevel}"
            : $"Level {entry.Level}";

    private void OnBookChanged(byte slot) => ShowStates();

    private void OnAttributesChanged()
    {
        var inputs = AbilityRequirementInputs.Of(Attributes);

        if (inputs == Inputs)
            return;

        Inputs = inputs;
        ShowStates();
    }

    private void ShowStates()
    {
        Spells.Refresh();
        Skills.Refresh();
    }

    private StatusBookEntryList<AbilityMetadataEntry> NewList(string name, string header, Rectangle bounds)
    {
        var list = new StatusBookEntryList<AbilityMetadataEntry>(name, bounds, ShowEntry);
        list.SetHeader(header);
        list.Clicked += entry => EntryClicked?.Invoke(entry);
        AddChild(list);

        return list;
    }

    private void ShowEntry(StatusBookEntryRow<AbilityMetadataEntry> row, AbilityMetadataEntry entry)
    {
        var state = StateOf(entry);
        var icon = IconOf(entry, state);
        row.Icon.Texture = icon?.Texture;
        row.Icon.TextureOffset = icon?.Offset ?? Vector2.Zero;
        row.ShowText(entry.Name, DetailOf(entry, state));
    }
}

/// <summary>
///     The Events page of the status book (BRIG-156 E4): the <c>SEvent</c> entries of <see cref="EventList" />, two circles
///     side by side, with &lt; and &gt; for the other circles. The state of an event is that of the Events window of New.
/// </summary>
internal sealed class StatusBookEventsPage : UIPanel
{
    private const int COLUMNS = 2;

    //the five circles and the Master circle
    private static readonly int Circles = EventStateArt.CircleOf(int.MaxValue);
    private static readonly int LastPage = (Circles - 1) / COLUMNS;

    private readonly EventList Events;
    private readonly StatusBookEntryList<EventMetadataEntry>[] Columns;

    public StatusBookEventsPage(EventList events)
    {
        Name = "events";
        Events = events;
        Columns = [NewList("left", StatusBookLayout.LeftColumn), NewList("right", StatusBookLayout.RightColumn)];
        Previous = NewButton("previous", "<", "Lower circles", StatusBookLayout.PreviousCircles, -1);
        Next = NewButton("next", ">", "Higher circles", StatusBookLayout.NextCircles, 1);

        Events.Changed += ShowEvents;
        ShowEvents();
    }

    public event Action<EventMetadataEntry, EventState>? EntryClicked;

    internal TextButton Previous { get; }

    internal TextButton Next { get; }

    internal IReadOnlyList<StatusBookEntryList<EventMetadataEntry>> Lists => Columns;

    /// <summary>The two circles that show, from 0.</summary>
    internal int PageShown { get; private set; }

    public override void Dispose()
    {
        Events.Changed -= ShowEvents;
        base.Dispose();
    }

    private void ShowEvents()
    {
        for (var i = 0; i < COLUMNS; i++)
        {
            var circle = PageShown * COLUMNS + i + 1;
            Columns[i].SetHeader(EventStateArt.CircleName(circle));
            Columns[i].SetEntries([.. Events.Entries.Where(entry => Math.Max(1, EventStateArt.CircleOf(entry.Page)) == circle)]);
        }

        Previous.SetEnabled(PageShown > 0);
        Next.SetEnabled(PageShown < LastPage);
    }

    private StatusBookEntryList<EventMetadataEntry> NewList(string name, Rectangle bounds)
    {
        var list = new StatusBookEntryList<EventMetadataEntry>(name, bounds, ShowEntry);
        list.Clicked += entry => EntryClicked?.Invoke(entry, Events.StateOf(entry));
        AddChild(list);

        return list;
    }

    private TextButton NewButton(string name, string text, string tooltip, Rectangle bounds, int step)
    {
        var button = new TextButton(text, bounds.Width, ButtonTier.Small)
        {
            Name = name,
            X = bounds.X,
            Y = bounds.Y,
            TooltipLines = ButtonTooltip.Text(tooltip)
        };

        button.Clicked += () =>
        {
            PageShown = Math.Clamp(PageShown + step, 0, LastPage);
            ShowEvents();
        };
        AddChild(button);

        return button;
    }

    private void ShowEntry(StatusBookEntryRow<EventMetadataEntry> row, EventMetadataEntry entry)
    {
        EventStateArt.Show(Events.StateOf(entry), row.RoleMark, row.Icon);
        row.ShowText(entry.Title, EventStateArt.CircleText(entry.Page));
    }
}
