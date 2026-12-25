#region
using Brigid.Data.Models;
using Brigid.Definitions;
using Chaos.DarkAges.Definitions;
#endregion

namespace Brigid.ViewModel;

/// <summary>
///     The retail <c>SEvent</c> list of the Events window (BRIG-211, D63) and the rules of each entry's state. A retail
///     server sends the <c>SEvent</c> metafiles, a list of tasks by circle that takes the place of a quest log; the self
///     profile gives the marks that complete them, and the player's level gives the circle. A Hybrasyl server has a quest
///     log, so its Events window shows its world and seasonal events, not this list (Sabrael, 2026-12-09); no packet sends
///     those yet. The status book's Events tab uses <see cref="Resolve" /> until BRIG-156 E4.
/// </summary>
public sealed class EventList
{
    private const int MASTER_CIRCLE = 6;

    private readonly PlayerAttributes Attributes;

    //the circle that the states were last given for; a level-up that changes it changes the states
    private int ShownCircle;

    public EventList(PlayerAttributes attributes)
    {
        Attributes = attributes;
        ShownCircle = Circle;
        Attributes.Changed += OnAttributesChanged;
    }

    /// <summary>The entries of the <c>SEvent</c> metafiles, in the order of the files.</summary>
    public IReadOnlyList<EventMetadataEntry> Entries { get; private set; } = [];

    /// <summary>The ids of the completed events: the keys of the player's legend marks.</summary>
    public IReadOnlySet<string> Completed { get; private set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public BaseClass BaseClass { get; private set; }

    /// <summary>True when the master events apply: the player's circle is the master circle.</summary>
    public bool Master { get; private set; }

    /// <summary>The player's circle now.</summary>
    public int Circle => CircleOf(Attributes.Level, Master);

    /// <summary>Raised after each change of the entries, of the facts of the self profile, or of the player's circle.</summary>
    public event Action? Changed;

    /// <summary>Sets the <c>SEvent</c> entries and the facts of the self profile that decide their states.</summary>
    public void SetMetadata(IReadOnlyList<EventMetadataEntry> entries, IEnumerable<string?> completedIds, BaseClass baseClass, bool master)
    {
        Entries = entries;
        Completed = new HashSet<string>(completedIds.OfType<string>().Where(id => id.Length > 0), StringComparer.OrdinalIgnoreCase);
        BaseClass = baseClass;
        Master = master;
        RaiseChanged();
    }

    /// <summary>
    ///     Sets the <c>SEvent</c> entries again and keeps the facts of the self profile: the metadata sync ended, and the
    ///     files can have changed after the self profile read them.
    /// </summary>
    public void SetEntries(IReadOnlyList<EventMetadataEntry> entries)
    {
        Entries = entries;
        RaiseChanged();
    }

    /// <summary>Forgets the character: a logout or a character switch.</summary>
    public void Clear()
    {
        Entries = [];
        Completed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        BaseClass = default;
        Master = false;
        RaiseChanged();
    }

    /// <summary>The state of <paramref name="entry" /> for the player now.</summary>
    public EventState StateOf(EventMetadataEntry entry) => Resolve(entry, Completed, Attributes.Level, BaseClass, Master);

    /// <summary>
    ///     The state of an <c>SEvent</c> entry: completed when a legend mark has its id; else unavailable when the player's
    ///     circle or class does not qualify or the prerequisite is not completed; else available.
    /// </summary>
    public static EventState Resolve(EventMetadataEntry entry, IReadOnlySet<string> completed, int level, BaseClass baseClass, bool master)
    {
        if ((entry.Id.Length > 0) && completed.Contains(entry.Id))
            return EventState.Completed;

        if ((entry.QualifyingCircles.Length > 0) && !entry.QualifyingCircles.Contains((char)('0' + CircleOf(level, master))))
            return EventState.Unavailable;

        if ((entry.QualifyingClasses.Length > 0) && !entry.QualifyingClasses.Contains((char)('0' + (int)baseClass)))
            return EventState.Unavailable;

        if ((entry.PreRequisiteId.Length > 0) && !completed.Contains(entry.PreRequisiteId))
            return EventState.Unavailable;

        return EventState.Available;
    }

    /// <summary>The circle of a player of <paramref name="level" />: 1 to 5 by level, or the master circle.</summary>
    public static int CircleOf(int level, bool master)
        => master
            ? MASTER_CIRCLE
            : level switch
            {
                >= 99 => 5,
                >= 71 => 4,
                >= 41 => 3,
                >= 11 => 2,
                _     => 1
            };

    private void OnAttributesChanged()
    {
        if (Circle != ShownCircle)
            RaiseChanged();
    }

    private void RaiseChanged()
    {
        ShownCircle = Circle;
        Changed?.Invoke();
    }
}
