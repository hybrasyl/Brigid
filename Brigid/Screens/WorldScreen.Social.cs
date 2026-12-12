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

    //true once the files of this character are in the model: a change before then (the spouse of an early self profile)
    //saves nothing, so it does not write empty lists over the files. A screen is for one login, so the lists load once
    private bool SocialLoaded;

    //the lists whose file could not be read: they are not saved in this session, so the file is not written over
    private readonly HashSet<SocialList> SocialSaveBlocked = [];

    //the lists whose last save failed: the end of the session saves them again. The player is told when a list starts to
    //fail
    private readonly HashSet<SocialList> SocialUnsaved = [];

    //what each file holds, as it was last read or written: a change that does not change a file is not written. A change
    //of a note does not write Friendlist.cfg, so a second client on the same character does not get its names written over
    //by the old names of this one; a change of the spouse, which is not in Family.cfg, does not write Family.cfg
    private List<string> SavedFriendNames = [];
    private List<SocialEntry> SavedFriendNotes = [];
    private List<FamilyMember> SavedFamily = [];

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

        WorldState.Social.Changed += OnSocialChanged;
    }

    //the character's lists, once for the login (the display of the player runs at each map change): the friends
    //(Friendlist.cfg and its notes), the ignored Aislings, and the family (Family.cfg, else the ten fields of the legacy
    //Familylist.cfg once). A file that could not be read keeps its list empty and is not saved this session
    private void LoadSocialLists()
    {
        if (SocialLoaded)
            return;

        var settings = DataContext.LocalPlayerSettings;
        SocialSaveBlocked.Clear();
        SocialUnsaved.Clear();

        //a file that could not be read (null) is not saved in this session, so its list does not replace the file. A list
        //of names that could not be read blocks the notes too: a save would write the notes of no friends
        var names = settings.LoadFriendList();
        var notes = settings.LoadFriendNotes();
        WorldState.Social.SetFriends(names ?? [], notes ?? []);
        SavedFriendNames = FriendNames();
        SavedFriendNotes = FriendNotes();

        if ((names is null) || (notes is null))
            SocialSaveBlocked.Add(SocialList.Friends);

        var ignored = settings.LoadIgnored();
        WorldState.Social.SetIgnored(ignored ?? []);

        if (ignored is null)
            SocialSaveBlocked.Add(SocialList.Ignored);

        //Family.cfg, else the legacy Familylist.cfg once; a legacy file that could not be read blocks the family too, so an
        //empty Family.cfg does not take its place for good
        var family = settings.LoadFamily(out var fromLegacy);

        if (fromLegacy)
            family = settings.LoadFamilyList() is { } legacy ? SocialLists.FromLegacy(legacy).ToList() : null;

        WorldState.Social.SetFamily(family ?? []);

        if (family is null)
            SocialSaveBlocked.Add(SocialList.Family);

        //a family that came from the legacy file is not in Family.cfg yet, so it is saved at once
        SavedFamily = fromLegacy ? [] : WorldState.Social.FamilyForFile.ToList();
        SocialLoaded = true;

        if (fromLegacy)
            SaveSocialList(SocialList.Family);
    }

    private static List<string> FriendNames() => WorldState.Social.Friends.Select(friend => friend.Name).ToList();

    private static List<SocialEntry> FriendNotes() => WorldState.Social.Friends.Where(friend => friend.Note.Length > 0).ToList();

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

        if (SocialLoaded)
            SaveSocialList(list);
    }

    //saves a list; a save that fails is tried again at the end of the session, and the player is told once
    private void SaveSocialList(SocialList list)
    {
        if (SocialSaveBlocked.Contains(list))
            return;

        if (WriteSocialList(list))
        {
            SocialUnsaved.Remove(list);

            return;
        }

        if (SocialUnsaved.Add(list))
            ShowToast(new Toast($"Your {SocialListName(list)} list could not be saved. The client tries again when you log out."));
    }

    private bool WriteSocialList(SocialList list)
    {
        var settings = DataContext.LocalPlayerSettings;

        switch (list)
        {
            //the names first: notes of names that did not save would name friends that the file does not have
            case SocialList.Friends:
                var names = FriendNames();

                if (!names.SequenceEqual(SavedFriendNames))
                {
                    if (!settings.SaveFriendList(names))
                        return false;

                    SavedFriendNames = names;
                }

                var notes = FriendNotes();

                if (notes.SequenceEqual(SavedFriendNotes))
                    return true;

                if (!settings.SaveFriendNotes(notes))
                    return false;

                SavedFriendNotes = notes;

                return true;

            case SocialList.Ignored:
                return settings.SaveIgnored(WorldState.Social.Ignored);

            case SocialList.Family:
                var family = WorldState.Social.FamilyForFile.ToList();

                if (family.SequenceEqual(SavedFamily))
                    return true;

                if (!settings.SaveFamily(family))
                    return false;

                SavedFamily = family;

                return true;

            default:
                return true;
        }
    }

    private static string SocialListName(SocialList list)
        => list switch
        {
            SocialList.Friends => "friends",
            SocialList.Ignored => "ignore",
            _                  => "family"
        };

    //the end of the session saves again each list whose last save failed
    private void SaveUnsavedSocialLists()
    {
        foreach (var list in SocialUnsaved.ToList())
            if (WriteSocialList(list))
                SocialUnsaved.Remove(list);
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
    {
        if (WorldState.Group.IsMember(name))
        {
            WorldState.Chat.Add(ChatChannel.System, $"{name} is already in your group.", TextColors.System);

            return;
        }

        Game.Connection.SendGroupInvite(ClientGroupSwitch.TryInvite, name);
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
            OwnGroupBoxAsked = false;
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
