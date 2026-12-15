#region
using Brigid.Data;
using Brigid.Data.Models;
using Brigid.Data.Repositories;
using Brigid.ViewModel;
#endregion

namespace Brigid.Systems;

/// <summary>
///     The files of the player's friends, ignored Aislings and family (BRIG-154): Friendlist.cfg and its notes, the ignore
///     file, and Family.cfg, else the ten fields of the legacy Familylist.cfg once. A file that could not be read is not
///     saved (its <c>GuardedFile</c> refuses the save), so its list does not replace the player's file, and each load reads
///     it again. A save that does not go through is tried again at the end of the session. <c>GuardedFile.NotSaved</c>
///     tells the player of it.
/// </summary>
public sealed class SocialListFiles(SocialLists lists, LocalPlayerSettingsRepository files)
{
    private static readonly SocialList[] All = [SocialList.Friends, SocialList.Ignored, SocialList.Family];

    //the lists whose file could not be read: each load reads them again
    private readonly HashSet<SocialList> Blocked = [];

    //the lists whose last save failed: the end of the session saves them again
    private readonly HashSet<SocialList> Unsaved = [];

    //what each file holds, as it was last read or written: a change that does not change a file is not written. A change
    //of a note does not write Friendlist.cfg, so a second client on the same character does not get its names written over
    //by the old names of this one; a change of the spouse, which is not in Family.cfg, does not write Family.cfg
    private List<string> SavedFriendNames = [];
    private List<SocialEntry> SavedFriendNotes = [];
    private List<FamilyMember> SavedFamily = [];
    private List<SocialEntry> SavedIgnored = [];

    //true while a load sets the lists: the changes of a load save nothing
    private bool Reading;

    //true once the files of the character are in the model: a change before then (the spouse of an early self profile)
    //saves nothing, so it does not write empty lists over the files. The world screen makes one for each login
    private bool Loaded;

    /// <summary>
    ///     The first load reads every list; a later load (the world screen calls it at each display of the player) reads
    ///     again only the lists whose file could not be read. A list whose read fails again keeps what it shows. A friends or
    ///     family list that is read shows its file, in place of the changes that did not save; an ignore list that is read
    ///     keeps the Aislings that the player ignored meanwhile, because the server got each ignore. A list that the read
    ///     changes from its file (the legacy family, those ignores) is saved at once.
    /// </summary>
    public void Load()
    {
        var read = Loaded ? Blocked.ToArray() : All;

        if (read.Length == 0)
            return;

        Reading = true;

        try
        {
            foreach (var list in read)
                Read(list);
        } finally
        {
            Reading = false;
        }

        Loaded = true;

        //a save writes only a file that changes, so a blocked list that the read did not change asks for no save
        foreach (var list in read)
            Save(list);
    }

    //reads one list from its file. A file that could not be read (null) is read again at the next load; at the first load
    //the list takes what could be read, and a later load keeps what the list shows. A list of names that could not be
    //read blocks the notes too: a save would write the notes of no friends
    private void Read(SocialList list)
    {
        var keepOnFailure = Loaded;
        bool read;

        switch (list)
        {
            case SocialList.Friends:
                var names = files.LoadFriendList();
                var notes = files.LoadFriendNotes();
                read = (names is not null) && (notes is not null);

                if (read || !keepOnFailure)
                {
                    lists.SetFriends(names ?? [], notes ?? []);
                    SavedFriendNames = FriendNames();
                    SavedFriendNotes = FriendNotes();
                }

                break;

            case SocialList.Ignored:
                var ignored = files.LoadIgnored();
                read = ignored is not null;

                if (read || !keepOnFailure)
                {
                    //a read again adds the ignores of the session after the file's; a name in both keeps the file's entry
                    SavedIgnored = ignored ?? [];
                    lists.SetIgnored(keepOnFailure ? SavedIgnored.Concat(lists.Ignored).ToList() : SavedIgnored);
                }

                break;

            default:
                //Family.cfg, else the legacy Familylist.cfg once; a legacy file that could not be read blocks the family
                //too, so an empty Family.cfg does not take its place for good
                var family = files.LoadFamily(out var fromLegacy);

                if (fromLegacy)
                    family = files.LoadFamilyList() is { } legacy ? SocialLists.FromLegacy(legacy).ToList() : null;

                read = family is not null;

                if (read || !keepOnFailure)
                {
                    lists.SetFamily(family ?? []);
                    SavedFamily = fromLegacy ? [] : lists.FamilyForFile.ToList();
                }

                break;
        }

        if (read)
            Blocked.Remove(list);
        else
            Blocked.Add(list);
    }

    /// <summary>
    ///     A list changed: saves its file once the files loaded. The file of a blocked list refuses the save. A save that does
    ///     not go through is tried again at the end of the session.
    /// </summary>
    public void Save(SocialList list)
    {
        if (!Loaded || Reading)
            return;

        if (Write(list))
            Unsaved.Remove(list);
        else
            Unsaved.Add(list);
    }

    /// <summary>The end of the session: saves again each list whose last save failed.</summary>
    public void EndSession()
    {
        foreach (var list in Unsaved.ToList())
            if (Write(list))
                Unsaved.Remove(list);
    }

    //writes only a file that changes: a change that is not in the file (the spouse, which the server sends) writes nothing
    private bool Write(SocialList list)
    {
        switch (list)
        {
            //the names first: notes of names that did not save would name friends that the file does not have
            case SocialList.Friends:
                var names = FriendNames();

                if (!names.SequenceEqual(SavedFriendNames))
                {
                    if (files.SaveFriendList(names) != SaveResult.Saved)
                        return false;

                    SavedFriendNames = names;
                }

                var notes = FriendNotes();

                if (notes.SequenceEqual(SavedFriendNotes))
                    return true;

                if (files.SaveFriendNotes(notes) != SaveResult.Saved)
                    return false;

                SavedFriendNotes = notes;

                return true;

            case SocialList.Ignored:
                var ignored = lists.Ignored.ToList();

                if (ignored.SequenceEqual(SavedIgnored))
                    return true;

                if (files.SaveIgnored(ignored) != SaveResult.Saved)
                    return false;

                SavedIgnored = ignored;

                return true;

            default:
                var family = lists.FamilyForFile.ToList();

                if (family.SequenceEqual(SavedFamily))
                    return true;

                if (files.SaveFamily(family) != SaveResult.Saved)
                    return false;

                SavedFamily = family;

                return true;
        }
    }

    private List<string> FriendNames() => lists.Friends.Select(friend => friend.Name).ToList();

    private List<SocialEntry> FriendNotes() => lists.Friends.Where(friend => friend.Note.Length > 0).ToList();
}
