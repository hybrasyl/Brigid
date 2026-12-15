#region
using System.Text.RegularExpressions;
using Brigid.Collections;
using Chaos.Extensions.Common;
#endregion

namespace Brigid.ViewModel;

public delegate void GroupChangedHandler();

/// <summary>
///     Tracks the player's current group membership — members and leader.
/// </summary>
public sealed partial class GroupState
{
    public string? LeaderName { get; private set; }
    public List<string> Members { get; private set; } = [];
    public bool InGroup => Members.Count > 0;
    public bool IsLeader => InGroup && LeaderName?.EqualsI(WorldState.PlayerName) is true;

    /// <summary>True when <paramref name="name" /> is the leader of the group.</summary>
    public bool IsLeaderName(string name) => (LeaderName is not null) && name.EqualsI(LeaderName);

    /// <summary>True when <paramref name="name" /> is a member of the group.</summary>
    public bool IsMember(string name)
    {
        //a health bar of each aisling asks, so the check makes no allocation
        foreach (var member in Members)
            if (member.EqualsI(name))
                return true;

        return false;
    }

    /// <summary>The members, the leader first (the List tab of Group Recruitment, BRIG-200). Each call makes a new list.</summary>
    public List<string> MembersLeaderFirst() => Members.OrderByDescending(IsLeaderName).ToList();

    /// <summary>The group mates: the members less the player, the leader first (the unit frames, BRIG-200).</summary>
    public List<string> Mates() => MembersLeaderFirst().Where(name => !name.EqualsI(WorldState.PlayerName)).ToList();

    /// <summary>True when the player leads the group and <paramref name="name" /> is another member: the player can kick it.</summary>
    public bool CanKick(string name) => IsLeader && !name.EqualsI(WorldState.PlayerName) && IsMember(name);

    /// <summary>
    ///     True for a server text about the members of a group: retail tells a member of a change of members only by a text
    ///     ("X has joined your group.", "X has left the group"), so the new HUD asks for the self profile on it. Each such
    ///     text of Hybrasyl and of Chaos-Server has a word that starts with "group" ("Grouped!"); a word that only contains
    ///     it ("regroup") is not about the group.
    /// </summary>
    public static bool IsGroupNotice(string text) => GroupWord().IsMatch(text);

    [GeneratedRegex(@"\bgroup",RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GroupWord();

    //the health of each mate on the screen, in percent, from the health bar packet (0x13); retail sends no other
    private readonly Dictionary<string, byte> Health = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The health of a mate in percent, or null when the mate is not on the screen or no health bar came.</summary>
    public byte? HealthOf(string name) => Health.TryGetValue(name, out var percent) ? percent : null;

    /// <summary>Sets the health of <paramref name="name" /> from a health bar; a name that is not a member is ignored.</summary>
    public void SetHealth(string name, byte percent)
    {
        percent = Math.Min(percent, (byte)100);

        if (!IsMember(name) || (HealthOf(name) == percent))
            return;

        Health[name] = percent;
        HealthChanged?.Invoke(name);
    }

    /// <summary>Forgets the health of <paramref name="name" />, whose aisling left the screen; null forgets all (a map change).</summary>
    public void ClearHealth(string? name = null)
    {
        var removed = name is null ? Health.Count > 0 : Health.Remove(name);

        if (name is null)
            Health.Clear();

        if (removed)
            HealthChanged?.Invoke(name);
    }

    /// <summary>The health of a mate changed: its name, or null when the health of every mate changed.</summary>
    public event Action<string?>? HealthChanged;

    /// <summary>
    ///     True when the local player has published a group recruitment box that has
    ///     not yet been removed or auto-cleared by joining a group.
    /// </summary>
    public bool HasActiveGroupBox { get; private set; }

    public event GroupChangedHandler? Changed;

    /// <summary>
    ///     Sets HasActiveGroupBox = true. Called when the client sends CreateGroupbox
    ///     (optimistic) or receives ShowGroupBox with a self-source name.
    /// </summary>
    public void MarkGroupBoxActive()
    {
        if (HasActiveGroupBox)
            return;

        HasActiveGroupBox = true;
        Changed?.Invoke();
    }

    /// <summary>
    ///     Sets HasActiveGroupBox = false. Called when the client sends RemoveGroupBox,
    ///     when the player joins a group (server auto-clears the box), or on logout reset.
    /// </summary>
    public void MarkGroupBoxInactive()
    {
        if (!HasActiveGroupBox)
            return;

        HasActiveGroupBox = false;
        Changed?.Invoke();
    }

    /// <summary>
    ///     Clears group membership state (members + leader). Does NOT touch
    ///     <see cref="HasActiveGroupBox"/> — that flag is independent of group
    ///     membership (a solo player can have an active recruitment box). The
    ///     self-profile handler calls Clear() on every non-group response, so
    ///     wiping the flag here would erase it on every refresh for recruiting
    ///     solo players. Use <see cref="MarkGroupBoxInactive"/> to clear the
    ///     flag, or <see cref="ResetAll"/> for a full session reset (logout).
    /// </summary>
    public void Clear()
    {
        Health.Clear();

        //each self profile of a player with no group clears it, so a clear of no group changes nothing
        if ((Members.Count == 0) && (LeaderName is null))
            return;

        Members = [];
        LeaderName = null;
        Changed?.Invoke();
    }

    /// <summary>
    ///     Full session reset — clears membership AND the active-groupbox flag.
    ///     Called on logout / disconnect.
    /// </summary>
    public void ResetAll()
    {
        Members = [];
        LeaderName = null;
        Health.Clear();
        HasActiveGroupBox = false;
        Changed?.Invoke();
    }

    /// <summary>
    ///     Parses the server's GroupString format and updates state. Format: "Group members\n* Leader\n  Member2\nTotal N"
    /// </summary>
    public void ParseAndSet(string groupString)
    {
        var members = new List<string>();
        string? leader = null;

        foreach (var line in groupString.Split('\n'))
        {
            var trimmed = line.Trim();

            if (trimmed.StartsWithI("Group members") || trimmed.StartsWithI("Total ") || (trimmed.Length == 0))
                continue;

            if (trimmed.StartsWithI("* "))
            {
                var name = trimmed[2..];
                leader = name;
                members.Add(name);
            } else
                members.Add(trimmed);
        }

        //each self profile sends the group again, so the same group changes nothing
        var same = members.SequenceEqual(Members, StringComparer.OrdinalIgnoreCase) && string.Equals(leader, LeaderName, StringComparison.OrdinalIgnoreCase);
        var hadGroupBox = HasActiveGroupBox;

        Members = members;
        LeaderName = leader;

        //a member who left takes its health with it
        foreach (var name in Health.Keys.Where(name => !IsMember(name)).ToList())
            Health.Remove(name);

        //the server clears the group box of a player who joins a group (group-protocol-spec.md §Validation rules), but the
        //leader who founded the group keeps theirs (Hybrasyl's UserGroup.Add)
        if ((members.Count >= 2) && !IsLeader)
            HasActiveGroupBox = false;

        if (!same || (HasActiveGroupBox != hadGroupBox))
            Changed?.Invoke();
    }
}