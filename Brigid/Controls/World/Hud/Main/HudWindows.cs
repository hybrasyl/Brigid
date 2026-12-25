#region
using Brigid.Systems.Keybinds;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>
///     A window of the new HUD and its button (BRIG-127 D3, D29). A window with a <see cref="Panel" /> size opens as a
///     panel of the HUD; the others run the action that the world screen binds to them.
/// </summary>
/// <param name="Id">The name of the button and the end of its icon role.</param>
/// <param name="Name">The name that the tooltip shows.</param>
/// <param name="Key">The keybind of the window, which the tooltip shows as it resolves now.</param>
/// <param name="FixedKey">A key that is not a keybind (F12 for the screenshot), or null.</param>
/// <param name="Panel">The panel size of a window of the HUD, or null for a window that the world screen binds.</param>
/// <param name="TitleLink">A panel window that a button at the left end of the title row of this panel opens, or null.</param>
/// <param name="ButtonName">The name that the tooltip of the button shows, when it is not <paramref name="Name" />, or null.</param>
internal sealed record HudWindow(
    string Id,
    string Name,
    CommandId? Key = null,
    string? FixedKey = null,
    HudPanelSize? Panel = null,
    HudWindow? TitleLink = null,
    string? ButtonName = null)
{
    public string IconRole => $"icon.window.{Id}";

    /// <summary>The name that the tooltip of the button, or of a title link to the window, shows.</summary>
    public string TooltipName => ButtonName ?? Name;

    /// <summary>The icon of the title row button that opens this window from another panel.</summary>
    public string LinkRole => $"icon.panel.{Id}";
}

/// <summary>
///     The one list of the window buttons, from the left (D29), and the panel windows that have no button (BRIG-151). A button is added or removed here, and the row lays itself
///     out again. A window that a later card makes is an empty panel until that card is done (D38, D40).
/// </summary>
internal static class HudWindows
{
    public static readonly HudWindow Abilities = new("abilities", "Abilities", Panel: HudPanelSize.Compact);
    public static readonly HudWindow Inventory = new("inventory", "Inventory", Panel: HudPanelSize.Compact);

    //the Details window (BRIG-151): the Character button (D44), the player plate and G open it. A window is declared after
    //the window of its title link, so the link is not null
    public static readonly HudWindow Legend = new("legend", "Legend", Panel: HudPanelSize.Large);
    public static readonly HudWindow Details = new("details", "Details", Panel: HudPanelSize.Compact, TitleLink: Legend, ButtonName: "Character");
    public static readonly HudWindow Equipment = new("equipment", "Equipment", Panel: HudPanelSize.Compact);

    //Crafting and Achievements (D44, D58) are placeholders until the server sends their data
    public static readonly HudWindow Crafting = new("crafting", "Crafting", Panel: HudPanelSize.Compact);
    public static readonly HudWindow Mastery = new("mastery", "Mastery", Panel: HudPanelSize.Large);
    public static readonly HudWindow Achievements = new("achievements", "Achievements", Panel: HudPanelSize.Large);
    public static readonly HudWindow Quests = new("quests", "Quests", Panel: HudPanelSize.Compact);
    public static readonly HudWindow Menu = new("menu", "Menu", CommandId.World_TogglePauseMenu);
    //the Mail window (BRIG-155): the mail and the boards, in place of the boards modal of the retail layouts
    public static readonly HudWindow Mail = new("mail", "Mail", CommandId.World_ToggleBoard, Panel: HudPanelSize.Large);
    //the Diary window (BRIG-155, BRIG-183): the journals of the character; its title button and the Mail window's put
    //each in the place of the other, and Start Journal in focused chat opens it
    public static readonly HudWindow Diary = new("diary", "Diary", Panel: HudPanelSize.Large);
    //the Community window (BRIG-154): the Social tab in place of the Aisling list of the retail layouts
    public static readonly HudWindow Community = new("community", "Community", CommandId.World_ToggleWorldList, Panel: HudPanelSize.Compact);

    //the Reputation window (BRIG-196, D62): the standing with each faction and culture
    public static readonly HudWindow Reputation = new("reputation", "Reputation", Panel: HudPanelSize.Compact);
    public static readonly HudWindow Map = new("map", "Map", CommandId.World_TownMap, Panel: HudPanelSize.Large);
    //Group's key opens the group window, which is the right click, so its binding names the key
    public static readonly HudWindow Group = new("group", "Group");
    public static readonly HudWindow Screenshot = new("screenshot", "Screenshot", FixedKey: "F12");

    //the Help window (BRIG-153, D44, D45, D54): the (H) panel of the help topics
    public static readonly HudWindow Help = new("help", "Help", CommandId.World_ToggleHelp, Panel: HudPanelSize.LargeMaximizable);

    /// <summary>The row of D44 and D62, from the left.</summary>
    public static readonly HudWindow[] All =
    [
        Abilities, Inventory, Details, Equipment, Group, Quests, Crafting, Mastery, Achievements, Community, Reputation, Mail, Map,
        Screenshot, Help, Menu
    ];

    //the Merchant window (BRIG-198): a shop's buy or sell list opens it, beside the Inventory panel
    public static readonly HudWindow Merchant = new("merchant", "Merchant", Panel: HudPanelSize.Compact);

    //the Vault window (BRIG-198): a bank's withdraw or deposit list opens it, beside the Inventory panel
    public static readonly HudWindow Vault = new("vault", "Vault", Panel: HudPanelSize.Compact);

    //the NPC list window (BRIG-198): a learn, forget or other item list opens it, beside the Inventory panel
    public static readonly HudWindow NpcList = new("npc_list", "List", Panel: HudPanelSize.Compact);

    //the Inspect window (BRIG-196): another player's profile, which the player menu's inspect (a click on the aisling) opens
    public static readonly HudWindow Inspect = new("inspect", "Inspect", Panel: HudPanelSize.Compact);

    //Group Recruitment (BRIG-200): the player's group box, the members, and another player's group box; a right click on
    //the Group button, Y and the + of the unit frames open it
    public static readonly HudWindow GroupRecruitment = new("group_recruitment", "Group Recruitment", Panel: HudPanelSize.Compact);

    //the Events window (BRIG-211, D63): the Quest Log links to it, and on a retail server the Quests button opens it
    public static readonly HudWindow Events = new("events", "Events", Panel: HudPanelSize.Compact);

    /// <summary>The panel windows that have no button in the row; another window or a server reply opens them.</summary>
    public static readonly HudWindow[] Unlisted = [Legend, Merchant, Vault, NpcList, Inspect, GroupRecruitment, Events, Diary];

    /// <summary>The windows that show an NPC's list in place of the dialogue (<see cref="NpcWindowSwitch" />).</summary>
    public static readonly HudWindow[] NpcWindows = [Merchant, Vault, NpcList];
}
