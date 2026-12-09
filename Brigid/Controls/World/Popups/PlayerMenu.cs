#region
using Brigid.Controls.Generic;
#endregion

namespace Brigid.Controls.World.Popups;

/// <summary>
///     The player menu (BRIG-125, BRIG-154): the menu that a Ctrl+click on another aisling, and a right click on a row of the
///     Community window, open. The player's name is the title; <see cref="PlayerMenuEntries.For" /> gives the entries. A
///     <see cref="PopupMenu" />, so it takes the theme's <c>frame.popup</c> part.
/// </summary>
public sealed class PlayerMenu : PopupMenu
{
    /// <summary>The most entries of the menu: inspect, group request, whisper, the friend and ignore entries, and kick.</summary>
    public const int MAX_ENTRIES = 6;

    public PlayerMenu()
        : base(MAX_ENTRIES) => Name = "aislingmenu";
}

/// <summary>The player that the menu is for, and what the entries need to know about the player.</summary>
/// <param name="Name">The player's name, the title of the menu.</param>
/// <param name="EntityId">The aisling on the screen, or null for a player who is not on it.</param>
/// <param name="IsFriend">True for a friend: the menu offers remove friend, else add friend.</param>
/// <param name="IsIgnored">True for an ignored Aisling: the menu offers unignore, else ignore.</param>
/// <param name="IsGroupMember">
///     True for a member of the player's group: the menu offers no group request, because the server takes a group request
///     to a member as a kick (BRIG-200).
/// </param>
/// <param name="CanKick">True for a group mate of a player who leads the group: the menu offers kick (BRIG-200).</param>
public sealed record PlayerMenuTarget(
    string Name,
    uint? EntityId,
    bool IsFriend = false,
    bool IsIgnored = false,
    bool IsGroupMember = false,
    bool CanKick = false);

/// <summary>What the entries of the player menu do; the world screen gives the packets and the chat.</summary>
public interface IPlayerMenuActions
{
    /// <summary>Clicks the aisling, which shows its profile.</summary>
    void Inspect(uint entityId);

    /// <summary>Asks the player to join the group.</summary>
    void GroupRequest(string name);

    /// <summary>Starts a whisper to the player.</summary>
    void Whisper(string name);

    void AddFriend(string name);

    void RemoveFriend(string name);

    void Ignore(string name);

    void Unignore(string name);

    /// <summary>Kicks the group mate from the player's group.</summary>
    void Kick(string name);
}

/// <summary>The entries of the player menu, in their order.</summary>
public static class PlayerMenuEntries
{
    /// <summary>
    ///     The entries for <paramref name="target" />. Inspect needs the aisling on the screen: the profile comes from a click
    ///     on it, so a player who is not on the screen has none.
    /// </summary>
    public static IReadOnlyList<(string Label, Action Callback)> For(PlayerMenuTarget target, IPlayerMenuActions actions)
    {
        List<(string, Action)> entries = [];

        if (target.EntityId is { } id)
            entries.Add(("inspect", () => actions.Inspect(id)));

        if (!target.IsGroupMember)
            entries.Add(("group request", () => actions.GroupRequest(target.Name)));
        entries.Add(("whisper", () => actions.Whisper(target.Name)));
        entries.Add(target.IsFriend ? ("remove friend", () => actions.RemoveFriend(target.Name)) : ("add friend", () => actions.AddFriend(target.Name)));
        entries.Add(target.IsIgnored ? ("unignore", () => actions.Unignore(target.Name)) : ("ignore", () => actions.Ignore(target.Name)));

        if (target.CanKick)
            entries.Add(("kick", () => actions.Kick(target.Name)));

        return entries;
    }
}
