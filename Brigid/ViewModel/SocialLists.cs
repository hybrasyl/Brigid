#region
using Brigid.Data.Models;
#endregion

namespace Brigid.ViewModel;

/// <summary>The list that changed.</summary>
public enum SocialList
{
    Friends,
    Ignored,
    Family
}

/// <summary>
///     The player's friends, ignored Aislings and family (BRIG-154), one model for the lists, the name colours and the
///     player menu. The client keeps them in the character's files; no server packet sends them, except the spouse (the
///     self profile). An ignored Aisling's whispers, says and shouts do not show. Names compare with no regard to case.
/// </summary>
public sealed class SocialLists
{
    /// <summary>The most friends, the 20 fields of the Options tab of the retail layouts that read the same file.</summary>
    public const int MAX_FRIENDS = 20;

    /// <summary>The parents of the Family modal: two rows, which the player edits and does not remove.</summary>
    public const int PARENTS = 2;

    /// <summary>The relations that Family Add offers.</summary>
    public static readonly FamilyRelation[] AddableRelations =
    [
        FamilyRelation.Grandparent, FamilyRelation.Sibling, FamilyRelation.Child, FamilyRelation.Cousin, FamilyRelation.Aunt,
        FamilyRelation.Uncle
    ];

    private readonly Func<DateOnly> Today;
    private readonly List<SocialEntry> FriendList = [];
    private readonly List<SocialEntry> IgnoredList = [];
    private readonly List<FamilyMember> FamilyList = [];
    private readonly HashSet<string> FriendSet = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> IgnoredSet = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> FamilySet = new(StringComparer.OrdinalIgnoreCase);
    private readonly string[] Parents = [string.Empty, string.Empty];
    /// <summary>The name of the player's spouse, from the self profile, or null for none.</summary>
    public string? Spouse { get; private set; }
    private IReadOnlyList<FamilyMember> FamilyRows = [];

    /// <param name="today">The day that a note is written; null for the local date.</param>
    public SocialLists(Func<DateOnly>? today = null)
    {
        Today = today ?? (() => DateOnly.FromDateTime(DateTime.Now));
        BuildFamily();
    }

    /// <summary>A list changed; the world screen saves its file, and the lists that colour names read the sets again.</summary>
    public event Action<SocialList>? Changed;

    public IReadOnlyList<SocialEntry> Friends => FriendList;

    public IReadOnlyList<SocialEntry> Ignored => IgnoredList;

    /// <summary>The family rows: the two parents, the spouse and the fae bond, then the added relations in their order.</summary>
    public IReadOnlyList<FamilyMember> Family => FamilyRows;

    /// <summary>The family of the file: the parents and the added members; the spouse comes from the server.</summary>
    public IEnumerable<FamilyMember> FamilyForFile
        => Parents.Select(name => new FamilyMember(FamilyRelation.Parent, name)).Concat(FamilyList);

    /// <summary>The names of the two parent rows. Internal for the tests.</summary>
    internal IReadOnlyList<string> ParentNames => Parents;

    /// <summary>The members that the player added. Internal for the tests.</summary>
    internal IReadOnlyList<FamilyMember> AddedFamily => FamilyList;

    public IReadOnlySet<string> FriendNames => FriendSet;

    /// <summary>True while the player ignores an Aisling: the chat checks its senders only then.</summary>
    public bool HasIgnored => IgnoredSet.Count > 0;

    /// <summary>The family names that colour a name, the spouse with them.</summary>
    public IReadOnlySet<string> FamilyNames => FamilySet;

    public bool IsFriend(string name) => FriendSet.Contains(name);

    /// <summary>
    ///     True for an Aisling's name: 1 to 12 letters or digits. The files keep a name in a field of a line, so a name that
    ///     is not one is refused.
    /// </summary>
    public static bool IsName(string name) => (name.Length is >= 1 and <= MAX_NAME) && name.All(char.IsLetterOrDigit);

    /// <summary>The most letters of an Aisling's name.</summary>
    public const int MAX_NAME = 12;

    /// <summary>True for an ignored Aisling, whose lines do not show; false for no name (a line with no sender).</summary>
    public bool IsIgnored(string? name) => name is not null && IgnoredSet.Contains(name);

    /// <summary>Empties every list with no <see cref="Changed" />: the player left the world.</summary>
    public void Clear()
    {
        FriendList.Clear();
        FriendSet.Clear();
        IgnoredList.Clear();
        IgnoredSet.Clear();
        FamilyList.Clear();
        FamilySet.Clear();
        Parents[0] = Parents[1] = string.Empty;
        Spouse = null;
        BuildFamily();
    }

    // friends

    /// <summary>The friends of the files: the names, and the notes of the names that have one.</summary>
    public void SetFriends(IEnumerable<string> names, IEnumerable<SocialEntry> notes)
    {
        var noteOf = notes.GroupBy(note => note.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        Fill(FriendList, FriendSet, names.Select(name => noteOf.GetValueOrDefault(name) ?? new SocialEntry(name)).Take(MAX_FRIENDS));
        Changed?.Invoke(SocialList.Friends);
    }

    /// <summary>The names of the classic Options tab: each name keeps its note, and a name that went loses its note.</summary>
    public void SetFriendNames(IEnumerable<string> names) => SetFriends(names, FriendList);

    /// <summary>Adds a friend. False for an empty name, a friend, or a full list.</summary>
    public bool AddFriend(string name) => Add(FriendList, FriendSet, name, MAX_FRIENDS, SocialList.Friends);

    public bool RemoveFriend(string name) => Remove(FriendList, FriendSet, name, SocialList.Friends);

    /// <summary>Sets the note of a friend, with today's date; an empty note deletes it.</summary>
    public bool SetFriendNote(string name, string note) => SetNote(FriendList, name, note, SocialList.Friends);

    // ignored

    public void SetIgnored(IEnumerable<SocialEntry> entries)
    {
        Fill(IgnoredList, IgnoredSet, entries);
        Changed?.Invoke(SocialList.Ignored);
    }

    /// <summary>Ignores an Aisling. False for an empty name or an Aisling that is ignored already.</summary>
    public bool AddIgnored(string name) => Add(IgnoredList, IgnoredSet, name, int.MaxValue, SocialList.Ignored);

    public bool RemoveIgnored(string name) => Remove(IgnoredList, IgnoredSet, name, SocialList.Ignored);

    public bool SetIgnoredNote(string name, string note) => SetNote(IgnoredList, name, note, SocialList.Ignored);

    // family

    /// <summary>
    ///     The family of the file: up to two parents, then the added members. Each parent keeps its row, also after an empty
    ///     first parent, so a father with no mother stays the father.
    /// </summary>
    public void SetFamily(IEnumerable<FamilyMember> members)
    {
        Parents[0] = Parents[1] = string.Empty;
        FamilyList.Clear();
        var parents = 0;

        foreach (var member in members)
            if (member.Relation == FamilyRelation.Parent)
            {
                if (parents < PARENTS)
                    Parents[parents] = member.Name?.Trim() ?? string.Empty;

                parents++;
            } else if (!string.IsNullOrWhiteSpace(member.Name) && AddableRelations.Contains(member.Relation))
                FamilyList.Add(member with { Name = member.Name.Trim() });

        FamilyChanged();
    }

    /// <summary>
    ///     Sets the name of a parent row, 0 or 1; an empty name empties the row. False for another index, a text that is not
    ///     a name, or no change.
    /// </summary>
    public bool SetParent(int index, string name)
    {
        name = name.Trim();

        if ((index is < 0 or >= PARENTS) || (Parents[index] == name) || ((name.Length > 0) && !IsName(name)))
            return false;

        Parents[index] = name;
        FamilyChanged();

        return true;
    }

    /// <summary>The spouse that the self profile names, or null for none. The player does not set it.</summary>
    public void SetSpouse(string? name)
    {
        var spouse = string.IsNullOrWhiteSpace(name) ? null : name.Trim();

        if (spouse == Spouse)
            return;

        Spouse = spouse;
        FamilyChanged();
    }

    /// <summary>
    ///     Adds a member with a relation that Family Add offers. False for an empty name, another relation, or a member that
    ///     the list has already.
    /// </summary>
    public bool AddRelative(FamilyRelation relation, string name)
    {
        var member = new FamilyMember(relation, name.Trim());

        if (!IsName(member.Name) || !AddableRelations.Contains(relation) || FamilyList.Any(other => (other.Relation == relation) && string.Equals(other.Name, member.Name, StringComparison.OrdinalIgnoreCase)))
            return false;

        FamilyList.Add(member);
        FamilyChanged();

        return true;
    }

    /// <summary>Removes an added member; the parents, the spouse and the fae bond have no remove.</summary>
    public bool RemoveRelative(FamilyMember member)
    {
        if (!FamilyList.Remove(member))
            return false;

        FamilyChanged();

        return true;
    }

    /// <summary>
    ///     The ten fields of the legacy Familylist.cfg as family members: mother and father as parents, the sons as
    ///     children, the brothers as siblings.
    /// </summary>
    public static IEnumerable<FamilyMember> FromLegacy(FamilyList legacy)
    {
        yield return new FamilyMember(FamilyRelation.Parent, legacy.Mother);
        yield return new FamilyMember(FamilyRelation.Parent, legacy.Father);

        foreach (var son in (string[])[legacy.Son1, legacy.Son2])
            yield return new FamilyMember(FamilyRelation.Child, son);

        foreach (var brother in (string[])[legacy.Brother1, legacy.Brother2, legacy.Brother3, legacy.Brother4, legacy.Brother5, legacy.Brother6])
            yield return new FamilyMember(FamilyRelation.Sibling, brother);
    }

    /// <summary>The family in the ten fields of the Family page of the status book: the parents, the first two children, the first six siblings.</summary>
    public FamilyList ToLegacy()
    {
        var children = FamilyList.Where(member => member.Relation == FamilyRelation.Child).Select(member => member.Name).ToArray();
        var siblings = FamilyList.Where(member => member.Relation == FamilyRelation.Sibling).Select(member => member.Name).ToArray();
        string At(string[] names, int index) => index < names.Length ? names[index] : string.Empty;

        return new FamilyList
        {
            Mother = Parents[0],
            Father = Parents[1],
            Son1 = At(children, 0),
            Son2 = At(children, 1),
            Brother1 = At(siblings, 0),
            Brother2 = At(siblings, 1),
            Brother3 = At(siblings, 2),
            Brother4 = At(siblings, 3),
            Brother5 = At(siblings, 4),
            Brother6 = At(siblings, 5)
        };
    }

    /// <summary>
    ///     The ten fields of the Family page of the status book after the player edited them: they replace the parents, the children
    ///     and the siblings that the tab shows; the members it does not show (a third child, a cousin) stay.
    /// </summary>
    public void ApplyLegacy(FamilyList edited)
    {
        //the tab closes also with no edit: then nothing changes, and nothing is saved
        if (FromLegacy(edited).Select(Trimmed).SequenceEqual(FromLegacy(ToLegacy()).Select(Trimmed)))
            return;

        //the tab shows the first two children and the first six siblings, in their places; a member that it does not show
        //stays, also one with the same name as a member that it shows
        List<FamilyMember> kept = [];
        var children = 0;
        var siblings = 0;

        foreach (var member in FamilyList)
            if (!((member.Relation == FamilyRelation.Child) && (children++ < 2)) && !((member.Relation == FamilyRelation.Sibling) && (siblings++ < 6)))
                kept.Add(member);

        SetFamily(FromLegacy(edited).Concat(kept));
    }

    private static FamilyMember Trimmed(FamilyMember member) => member with { Name = member.Name.Trim() };

    private void FamilyChanged()
    {
        BuildFamily();
        FamilySet.Clear();

        foreach (var name in Parents.Concat(FamilyList.Select(member => member.Name)).Append(Spouse ?? string.Empty))
            if (!string.IsNullOrWhiteSpace(name))
                FamilySet.Add(name);

        Changed?.Invoke(SocialList.Family);
    }

    //the rows of the Family modal, built once for each change
    private void BuildFamily()
        => FamilyRows =
        [
            new FamilyMember(FamilyRelation.Parent, Parents[0]), new FamilyMember(FamilyRelation.Parent, Parents[1]),
            new FamilyMember(FamilyRelation.Spouse, Spouse ?? string.Empty), new FamilyMember(FamilyRelation.FaeBond, string.Empty),
            .. FamilyList
        ];

    private static void Fill(List<SocialEntry> list, HashSet<string> set, IEnumerable<SocialEntry> entries)
    {
        list.Clear();
        set.Clear();

        foreach (var entry in entries)
            if (!string.IsNullOrWhiteSpace(entry.Name) && set.Add(entry.Name.Trim()))
                list.Add(entry with { Name = entry.Name.Trim() });
    }

    private bool Add(List<SocialEntry> list, HashSet<string> set, string name, int max, SocialList which)
    {
        name = name.Trim();

        if (!IsName(name) || (list.Count >= max) || !set.Add(name))
            return false;

        list.Add(new SocialEntry(name));
        Changed?.Invoke(which);

        return true;
    }

    private bool Remove(List<SocialEntry> list, HashSet<string> set, string name, SocialList which)
    {
        name = name.Trim();

        if (!set.Remove(name))
            return false;

        list.RemoveAll(entry => string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase));
        Changed?.Invoke(which);

        return true;
    }

    private bool SetNote(List<SocialEntry> list, string name, string note, SocialList which)
    {
        var index = list.FindIndex(entry => string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase));

        if (index < 0)
            return false;

        list[index] = string.IsNullOrWhiteSpace(note)
            ? list[index] with { Note = string.Empty, NoteDate = null }
            : list[index] with { Note = note.Trim(), NoteDate = Today() };
        Changed?.Invoke(which);

        return true;
    }
}
