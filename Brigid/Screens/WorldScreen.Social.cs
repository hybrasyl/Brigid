#region
using Brigid.Collections;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Controls.World.Popups;
using Brigid.Controls.World.Popups.Social;
using Brigid.Data;
using Brigid.Data.Models;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Networking;
using Brigid.Systems;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using Chaos.Extensions.Common;
using DALib.Networking.Packets.Server;
#endregion

namespace Brigid.Screens;

/// <summary>
///     The player's friends, ignored Aislings and family (BRIG-154): the files of the character, the Friends, Ignore and
///     Family modals of the new HUD, the player menu's entries, and the classic views that read the same lists.
/// </summary>
public sealed partial class WorldScreen
{
    private SocialListModal FriendsModal = null!;
    private SocialListModal IgnoreModal = null!;
    private NoteEditorModal NoteEditor = null!;
    private FamilyModal FamilyWindow = null!;
    private FamilyAddModal FamilyAdd = null!;

    //the files of the lists: read at the display of the player, saved at each change
    private readonly SocialListFiles SocialFiles = new(WorldState.Social, DataContext.LocalPlayerSettings);

    private ScreenPlayerMenuActions? MenuActions;

    //the modals of the lists, which the viewport places
    private CenteredModalPanel[] SocialModals = [];

    //true while a self profile that RefreshGroup asked for has not come back
    private bool GroupRefreshPending;

    //the family that the classic Family tab got last
    private FamilyList? ShownLegacyFamily;

    //the player asked for the own group box, and its answer did not come yet
    private bool OwnGroupBoxAsked;

    //the modals of the lists, above the HUD and the other popups (ZIndex 3), and the save of each list that changes
    private void CreateSocialModals()
    {
        FriendsModal = new SocialListModal("friends_modal", "Friends", "No friends yet.") { ZIndex = 3 };
        FriendsModal.AddRequested += () => NoteEditor.AskName("Add a friend", string.Empty, name => WorldState.Social.AddFriend(name));
        FriendsModal.NoteRequested += entry => NoteEditor.EditNote(entry.Note, entry.NoteDate, note => WorldState.Social.SetFriendNote(entry.Name, note));
        FriendsModal.RemoveRequested += entry => WorldState.Social.RemoveFriend(entry.Name);

        IgnoreModal = new SocialListModal("ignore_modal", "Ignored Aislings", "No ignored Aislings.") { ZIndex = 3 };
        IgnoreModal.AddRequested += () => NoteEditor.AskName("Ignore an Aisling", string.Empty, IgnoreAisling);
        IgnoreModal.NoteRequested += entry => NoteEditor.EditNote(entry.Note, entry.NoteDate, note => WorldState.Social.SetIgnoredNote(entry.Name, note));
        IgnoreModal.RemoveRequested += entry => UnignoreAisling(entry.Name);

        FamilyWindow = new FamilyModal { ZIndex = 3 };
        FamilyWindow.AddRequested += () => FamilyAdd.Open();
        FamilyWindow.ParentEditRequested += (index, current) => NoteEditor.AskName("Parent", current, name => WorldState.Social.SetParent(index, name));
        FamilyWindow.RemoveRequested += member => WorldState.Social.RemoveRelative(member);

        FamilyAdd = new FamilyAddModal { ZIndex = 4 };
        FamilyAdd.Added += (relation, name) => WorldState.Social.AddRelative(relation, name);

        //the note editor is over the modal that opened it
        NoteEditor = new NoteEditorModal { ZIndex = 4 };

        SocialModals = [FriendsModal, IgnoreModal, FamilyWindow, FamilyAdd, NoteEditor];

        foreach (var modal in SocialModals)
        {
            modal.SetViewportBounds(WorldHud.ViewportBounds);
            Root!.AddChild(modal);
        }

        SocialFiles.Notice += text => ShowToast(new Toast(text));
        WorldState.Social.Changed += OnSocialChanged;
    }

    private static List<string> FriendNames() => WorldState.Social.Friends.Select(friend => friend.Name).ToList();

    //a list changed: its file, the classic view that reads it, and the modal that shows it
    private void OnSocialChanged(SocialList list)
    {
        switch (list)
        {
            case SocialList.Friends:
                OptionsModal.SetFriends(FriendNames());
                FriendsModal.SetEntries(WorldState.Social.Friends);

                break;

            case SocialList.Ignored:
                IgnoreModal.SetEntries(WorldState.Social.Ignored);

                break;

            case SocialList.Family:
                //the classic Family tab shows ten fields: a change that it does not show (the spouse) keeps an edit in it
                var legacy = WorldState.Social.ToLegacy();

                if ((ShownLegacyFamily is null) || !SocialLists.FromLegacy(legacy).SequenceEqual(SocialLists.FromLegacy(ShownLegacyFamily)))
                {
                    ShownLegacyFamily = legacy;
                    StatusBook.SetFamilyMembers(legacy);
                }

                FamilyWindow.SetFamily(WorldState.Social.Family);

                break;
        }

        SocialFiles.Save(list);
    }

    //the classic Options tab committed its 20 names: each name keeps its note
    private void SavePlayerFriendList() => WorldState.Social.SetFriendNames(OptionsModal.GetFriendNames());

    //the classic Family tab closed: its ten fields replace the members that it shows
    private void SavePlayerFamilyList()
    {
        if (StatusBook.GetFamilyMembers() is { } family)
            WorldState.Social.ApplyLegacy(family);
    }

    //the client hides an ignored Aisling's lines; the ignore packet also asks a retail server to block the whispers
    //a retail server keeps its own ignore list, which can differ from the file (a name ignored before this client), so the
    //packet goes also when the file did not change, as the classic F9 prompt always sent it
    private void IgnoreAisling(string name)
    {
        name = name.Trim();
        WorldState.Social.AddIgnored(name);

        if (name.Length > 0)
            Game.Connection.SendAddIgnore(name);
    }

    private void UnignoreAisling(string name)
    {
        name = name.Trim();
        WorldState.Social.RemoveIgnored(name);

        if (name.Length > 0)
            Game.Connection.SendRemoveIgnore(name);
    }

    private void OpenFriendsModal() => FriendsModal.Open(WorldState.Social.Friends);

    private void OpenIgnoreModal() => IgnoreModal.Open(WorldState.Social.Ignored);

    private void OpenFamilyModal() => FamilyWindow.Open(WorldState.Social.Family);

    //another player's profile (0x34) in the Inspect window, titled with the name: the facts, the equipment, the portrait,
    //the profile text, the legend for L, and the figure from the aisling's look on the map (none when it is not there)
    private void ShowInspect(ProfilePacket args, List<LegendMarkEntry> marks)
    {
        var profile = InspectProfile.From(args, DataContext.MetaFiles.GetNationName(args.NationFlag), marks);

        InspectWindow.Show(profile);
        InspectWindow.SetModel(WorldState.GetEntity(args.Id)?.Appearance is { } appearance ? Game.AislingRenderer.RenderSouthIdle(in appearance) : null);
        MainHud.Windows.PanelFor(HudWindows.Inspect).SetTitle(args.Name);
        MainHud.Windows.Open(HudWindows.Inspect);
    }

    //the player menu (BRIG-154), from a Ctrl+click on an aisling or a right click on a row of the Community window
    private void ShowPlayerMenu(PlayerMenuTarget target, int screenX, int screenY)
        => PlayerMenuPopup.Show(screenX, screenY, target.Name, PlayerMenuEntries.For(target, MenuActions ??= new ScreenPlayerMenuActions(this)));

    //the facts of a player that the menu's entries need
    private static PlayerMenuTarget PlayerTarget(string name, uint? entityId)
        => new(name, entityId, WorldState.Social.IsFriend(name), WorldState.Social.IsIgnored(name), WorldState.Group.IsMember(name), WorldState.Group.CanKick(name));

    //--- group (BRIG-200) ---

    //a group box that the player makes or changes, from either HUD
    private void SendGroupBox(GroupBoxRequest box)
    {
        //USDA reads wire bytes 2 and 4 as Monk and Rogue, the reverse of what the retail client sends, so the caps must be
        //pre-swapped for it to store what the player asked for. See RetailGroupBoxQuirk; no-op off retail
        var (rogueField, monkField) = RetailGroupBoxQuirk.CapsForWire(box.Wanted[GroupBoxRules.ROGUE], box.Wanted[GroupBoxRules.MONK], GlobalSettings.IsCursed);

        Game.Connection.SendCreateGroupBox(
            WorldState.PlayerName,
            box.Name,
            box.Note,
            box.LowestLevel,
            box.HighestLevel,
            box.Wanted[GroupBoxRules.WARRIOR],
            box.Wanted[GroupBoxRules.WIZARD],
            rogueField,
            box.Wanted[GroupBoxRules.PRIEST],
            monkField);
        WorldState.Group.MarkGroupBoxActive();

        //the server can refuse the box (a member who does not lead posts one): the self profile tells whether it has it. The
        //request goes also while another waits, because the profile that answers that one can come from before the box
        GroupRefreshPending = true;
        Game.Connection.RequestSelfProfile();
    }

    private void RemoveGroupBox()
    {
        //RemoveGroupBox (0x2E/6) writes the owner's own name in the TargetName field on the wire per the retail client
        //(ref: group-ui-original-re.md §6.3). The server doesn't validate the value but protocol parity matters
        Game.Connection.SendGroupInvite(ClientGroupSwitch.RemoveGroupBox, WorldState.PlayerName);

        //Retail sends a SelfProfileRequest (0x2D) after RemoveGroupBox so the server's profile response confirms the state
        //transition. Queue both packets on the wire before flipping the local flag. Ref: group-ui-original-re.md §7.2.7
        Game.Connection.RequestSelfProfile();
        WorldState.Group.MarkGroupBoxInactive();

        //Server's RemoveGroupBox handler sets Aisling.GroupBox = null but does NOT broadcast Display(), so no fresh
        //DisplayAisling (0x33) packet arrives and WorldEntity.GroupBoxText stays stale. Clear our own overhead banner
        //manually. Ref: group-protocol-spec.md §Gap 2
        if (WorldState.GetPlayerEntity() is { } player)
            player.GroupBoxText = null;
    }

    //Retail sends a SelfProfileRequest (0x2D) after a kick to refresh group state. Ref: group-ui-original-re.md §7.2.7
    private void KickGroupMember(string name)
    {
        Game.Connection.SendGroupInvite(ClientGroupSwitch.TryInvite, name);
        Game.Connection.RequestSelfProfile();
    }

    //a request to join a player's group: the G of Inspect, the player menu and the classic profile. Hybrasyl reads an
    //invite of a member of the player's group as a removal, also from a member who does not lead, so a member gets no
    //packet. The members follow each change of the group (RefreshGroup on a group notice, on any HUD)
    private void AskToGroup(string name)
        => AskToGroup(
            WorldState.Group,
            name,
            player => Game.Connection.SendGroupInvite(ClientGroupSwitch.TryInvite, player),
            text => WorldState.Chat.Add(ChatChannel.System, text, TextColors.System));

    //the request, or the line that tells the player that the name is a member. Internal for the tests
    internal static void AskToGroup(GroupState group, string name, Action<string> sendInvite, Action<string> tell)
    {
        if (group.IsMember(name))
        {
            tell($"{name} is already in your group.");

            return;
        }

        sendInvite(name);
    }

    //Y, a right click on the Group button and the + of the unit frames: Group Recruitment, and a second Y closes it. The
    //window opens at once on a new group box; a player with a group box asks the server for it, and the reply fills the
    //form (ShowGroupBox). A box that the server no longer has gets no reply, and the form stays new. The self profile
    //refreshes the members, and tells whether the server has the player's box (HandleSelfProfile)
    private void ToggleGroupRecruitment()
    {
        var windows = MainHud.Windows;

        if (windows.PanelFor(HudWindows.GroupRecruitment).Visible)
        {
            windows.Close(HudWindows.GroupRecruitment);

            return;
        }

        RefreshGroup();
        GroupRecruitment.ShowNew();
        windows.Open(HudWindows.GroupRecruitment);

        if (WorldState.Group.HasActiveGroupBox)
            AskForGroupBox(WorldState.PlayerName);
    }

    //asks the server for a group box (0x63). Only an answer to a request for the player's own box fills Group Recruitment
    private void AskForGroupBox(string owner)
    {
        if (owner.EqualsI(WorldState.PlayerName))
            OwnGroupBoxAsked = true;

        Game.Connection.SendGroupInvite(ClientGroupSwitch.ViewGroupBox, owner);
    }

    //the members may be stale (Group Recruitment opens, its List tab shows, the server tells of a join or a leave): one
    //self profile refreshes them. A request that waits for its reply makes no second request
    private void RefreshGroup()
    {
        if (GroupRefreshPending)
            return;

        GroupRefreshPending = true;
        Game.Connection.RequestSelfProfile();
    }

    //a group box from the server (0x63) on the new HUD: the player's own in Group Recruitment, another player's read-only
    private void ShowGroupBox(string owner, GroupRecruitInfo info)
    {
        if (owner.EqualsI(WorldState.PlayerName))
        {
            WorldState.Group.MarkGroupBoxActive();

            //the player's box fills the window only for the player's request: after a close, or on a form that the player
            //changed, a late answer changes nothing on the screen
            var asked = OwnGroupBoxAsked;
            OwnGroupBoxAsked = false;

            if (!asked || (MainHud.Windows.PanelFor(HudWindows.GroupRecruitment).Visible && !GroupRecruitment.ShowsUnchangedNewBox))
                return;

            GroupRecruitment.ShowOwn(info);
        } else
            GroupRecruitment.ShowViewer(owner, info);

        MainHud.Windows.Open(HudWindows.GroupRecruitment);
    }

    //a health bar (0x13) of a group mate on the screen gives the health of its unit frame; a mate who leaves the screen
    //has none
    private static void TrackMateHealth(uint entityId, byte percent)
    {
        if (WorldState.GetEntity(entityId) is { Type: ClientEntityType.Aisling, Name: { Length: > 0 } name })
            WorldState.Group.SetHealth(name, percent);
    }

    //a row of the Community window names a player; Inspect clicks the aisling, so it needs the aisling on the screen
    private static uint? AislingOnScreen(string name)
        => WorldState.GetSortedEntities().FirstOrDefault(entity => (entity.Type == ClientEntityType.Aisling) && entity.Name.EqualsI(name))?.Id;

    //the packets, the chat and the lists of the player menu's entries
    private sealed class ScreenPlayerMenuActions(WorldScreen screen) : IPlayerMenuActions
    {
        public void Inspect(uint entityId) => screen.Game.Connection.ClickEntity(entityId);

        public void GroupRequest(string name) => screen.AskToGroup(name);

        public void Whisper(string name) => screen.WorldHud.ChatInput.FocusWhisperTo(name);

        public void AddFriend(string name) => WorldState.Social.AddFriend(name);

        public void RemoveFriend(string name) => WorldState.Social.RemoveFriend(name);

        public void Ignore(string name) => screen.IgnoreAisling(name);

        public void Unignore(string name) => screen.UnignoreAisling(name);

        public void Kick(string name) => screen.KickGroupMember(name);
    }
}
