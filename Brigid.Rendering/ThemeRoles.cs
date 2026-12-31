namespace Brigid.Rendering;

/// <summary>
///     The role names that themed primitives look up in a <c>ui_theme</c> pack. A role is a shared look, not one control,
///     so every themed button uses the same <see cref="ButtonNormal" /> art. The names are part of the pack format: a
///     shipped name is published and does not change.
/// </summary>
public static class ThemeRoles
{
    //art parts
    public const string FramePanel = "frame.panel";
    public const string ButtonNormal = "button.normal";
    public const string ButtonHover = "button.hover";
    public const string ButtonPressed = "button.pressed";
    public const string ButtonDisabled = "button.disabled";
    public const string TabNormal = "tab.normal";
    public const string TabSelected = "tab.selected";
    public const string DropDownList = "dropdown.list";
    public const string MainMenuBackground = "background.mainmenu";
    public const string MainMenuTitle = "title.mainmenu";
    public const string StoryBackground = "background.story";
    public const string ScrollTrack = "scrollbar.track";
    public const string ScrollThumb = "scrollbar.thumb";
    public const string ScrollThumbHover = "scrollbar.thumb.hover";
    public const string ScrollThumbPressed = "scrollbar.thumb.pressed";
    public const string ScrollUp = "scrollbar.up";
    public const string ScrollUpPressed = "scrollbar.up.pressed";
    public const string ScrollDown = "scrollbar.down";
    public const string ScrollDownPressed = "scrollbar.down.pressed";
    public const string ScrollHTrack = "scrollbar.htrack";
    public const string ScrollHThumb = "scrollbar.hthumb";
    public const string ScrollHThumbHover = "scrollbar.hthumb.hover";
    public const string ScrollHThumbPressed = "scrollbar.hthumb.pressed";
    public const string ScrollLeft = "scrollbar.left";
    public const string ScrollLeftPressed = "scrollbar.left.pressed";
    public const string ScrollRight = "scrollbar.right";
    public const string ScrollRightPressed = "scrollbar.right.pressed";
    public const string InputSlot = "input.slot";
    public const string InputSlotFocus = "input.slot.focus";
    public const string CheckBoxNormal = "checkbox.normal";
    public const string CheckBoxHover = "checkbox.hover";
    public const string CheckBoxMark = "checkbox.mark";
    public const string SliderTrack = "slider.track";
    public const string SliderFill = "slider.fill";
    public const string SliderThumb = "slider.thumb";
    public const string ProgressTrack = "progress.track";
    public const string ProgressFill = "progress.fill";
    public const string FrameSign = "frame.sign";
    public const string FramePopup = "frame.popup";

    //the new HUD (BRIG-144): the bar over the world, the area under it, the strips beside it, and a box of the top bar
    public const string HudTopBar = "hud.top_bar";
    public const string HudBottomBar = "hud.bottom_bar";
    public const string HudSideEdge = "hud.side_edge";
    public const string HudBox = "hud.box";
    public const string HudChatBox = "hud.chat_box";
    public const string HudChatScrollTrack = "hud.chat_scroll.track";
    public const string HudChatScrollThumb = "hud.chat_scroll.thumb";

    //the slim scroll bar of a window of the new HUD (BRIG-186, the movable inventory first): a track and a thumb
    public const string HudWindowScrollTrack = "hud.window_scroll.track";
    public const string HudWindowScrollThumb = "hud.window_scroll.thumb";

    //the health, mana and experience meters of the new HUD (BRIG-148): a track and a fill for each meter, and the fill
    //of the experience meter at the level cap
    public const string HudHealthTrack = "hud.health.track";
    public const string HudHealthFill = "hud.health.fill";
    public const string HudManaTrack = "hud.mana.track";
    public const string HudManaFill = "hud.mana.fill";
    //the health and mana columns of the retail layout Regular (BRIG-156): one track, and a fill of the full column for
    //each, which the value clips from the top
    public const string HudOrbColumnTrack = "hud.orb_column.track";
    public const string HudOrbColumnHealthFill = "hud.orb_column.health.fill";
    public const string HudOrbColumnManaFill = "hud.orb_column.mana.fill";
    public const string HudExperienceTrack = "hud.experience.track";
    public const string HudExperienceFill = "hud.experience.fill";
    public const string HudExperienceCapFill = "hud.experience.cap_fill";

    //the effect bar of the new HUD (BRIG-147): the strip, and the slot of each effect
    public const string HudEffectBar = "hud.effect_bar";
    public const string HudEffectSlot = "hud.effect_bar.slot";

    //a slot of the Inventory window of the new HUD (BRIG-150)
    public const string HudInventorySlot = "hud.inventory.slot";

    //the box of the weight and of the gold in that window (BRIG-251); a theme with no part for it draws its hud.box
    public const string HudInventoryBox = "hud.inventory.box";

    //a slot of the Equipment window of the new HUD (BRIG-151); a theme with no part for it draws its inventory slot
    public const string HudEquipmentSlot = "hud.equipment.slot";

    //a slot of the hotbar of the new HUD (BRIG-146, D27); a theme with no part for it draws its inventory slot
    public const string HudHotbarSlot = "hud.hotbar.slot";

    //the cursor (BRIG-217): drawn through CursorArt on every screen; with no part, Brigid's own cursor, never legacy art.
    //A part can give its hotspot in theme.json
    public const string CursorPointer = "cursor.pointer";
    public const string CursorHand = "cursor.hand";

    //content roles: icons, drawn on every host through IconArt, not only on a themed host
    //social status icons, one image for each status
    public const string StatusAwake = "icon.status.awake";
    public const string StatusDoNotDisturb = "icon.status.do_not_disturb";
    public const string StatusDayDreaming = "icon.status.daydreaming";
    public const string StatusNeedGroup = "icon.status.need_group";
    public const string StatusGrouped = "icon.status.grouped";
    public const string StatusLoneHunter = "icon.status.lone_hunter";
    public const string StatusGroupHunting = "icon.status.group_hunting";
    public const string StatusNeedHelp = "icon.status.need_help";

    //the icons of the top bar of the new HUD (BRIG-144)
    public const string IconHudLatencyNone = "icon.hud.latency.none";
    public const string IconHudLatencyGood = "icon.hud.latency.good";
    public const string IconHudLatencyFair = "icon.hud.latency.fair";
    public const string IconHudLatencyPoor = "icon.hud.latency.poor";
    public const string IconHudSecure = "icon.hud.secure";
    public const string IconHudGold = "icon.hud.gold";
    public const string IconHudWeight = "icon.hud.weight";
    public const string IconHudMail = "icon.hud.mail";
    public const string IconHudParcel = "icon.hud.parcel";

    //the buttons of the chat box of the new HUD (BRIG-145)
    public const string IconChatHide = "icon.chat.hide";
    public const string IconChatShow = "icon.chat.show";
    public const string IconChatAdd = "icon.chat.add";

    //focused chat (BRIG-216): the max button of the windowed box, and the Emotes, Start Journal and Windowed buttons of
    //the focused bottom row
    public const string IconChatMaximize = "icon.chat.maximize";
    public const string IconChatEmotes = "icon.chat.emotes";
    public const string IconChatJournal = "icon.chat.journal";
    public const string IconChatWindowed = "icon.chat.windowed";

    //the icons of the window buttons of the new HUD (BRIG-144)
    public const string IconWindowAbilities = "icon.window.abilities";
    public const string IconWindowInventory = "icon.window.inventory";
    public const string IconWindowDetails = "icon.window.details";
    public const string IconWindowEquipment = "icon.window.equipment";
    public const string IconWindowCrafting = "icon.window.crafting";
    public const string IconWindowMastery = "icon.window.mastery";
    public const string IconWindowAchievements = "icon.window.achievements";
    public const string IconWindowQuests = "icon.window.quests";
    public const string IconWindowHelp = "icon.window.help";
    public const string IconWindowMenu = "icon.window.menu";
    public const string IconWindowMail = "icon.window.mail";
    public const string IconWindowCommunity = "icon.window.community";
    public const string IconWindowReputation = "icon.window.reputation";
    public const string IconWindowMap = "icon.window.map";
    public const string IconWindowGroup = "icon.window.group";
    public const string IconWindowScreenshot = "icon.window.screenshot";

    //the gold bag of the Inventory window of the new HUD (BRIG-150), which a drag drops or gives gold from
    public const string IconInventoryGoldBag = "icon.inventory.gold_bag";

    //the button of that window that opens the currencies (BRIG-251): not a coin, which is the gold of the top bar
    public const string IconInventoryCurrency = "icon.inventory.currency";

    //the button of a compact window panel of the new HUD that changes the sides of the compact panels (BRIG-150)
    public const string IconPanelSwapSides = "icon.panel.swap_sides";

    //the button in the title row of a window panel of the new HUD that opens the Legend window (BRIG-151): a book
    public const string IconPanelLegend = "icon.panel.legend";

    //the button in the title row of the Inventory panel of the new HUD that changes it to the movable window (BRIG-186)
    public const string IconPanelFloat = "icon.panel.float";

    //the button in the title row of the movable inventory window that puts the Inventory panel back (BRIG-186)
    public const string IconPanelDock = "icon.panel.dock";

    //the buttons in the title row of the Vault window of the new HUD (BRIG-198): the view that a click shows (the grid of
    //item slots, or the rows), and the gold deposit and withdraw
    public const string IconPanelViewIcons = "icon.panel.view_icons";
    public const string IconPanelViewList = "icon.panel.view_list";
    public const string IconPanelDepositGold = "icon.panel.deposit_gold";
    public const string IconPanelWithdrawGold = "icon.panel.withdraw_gold";

    //the button in the title row of each NPC window of the new HUD (the Merchant, the Vault and the NPC list) that goes back
    //to the NPC's main menu: the up chevron of icon.details.raise
    public const string IconPanelMainMenu = "icon.panel.main_menu";

    //the arrows of the stat raise of the Details window of the new HUD (BRIG-151)
    public const string IconDetailsRaise = "icon.details.raise";
    public const string IconDetailsLower = "icon.details.lower";

    //the mark under the other player's column of the Trade window of the new HUD (BRIG-199): the other player accepted
    //(a check), or did not yet (an X)
    public const string IconTradeAccepted = "icon.trade.accepted";
    public const string IconTradeNotAccepted = "icon.trade.not_accepted";

    //the page arrows of the hotbar of the new HUD (BRIG-146)
    public const string IconHotbarPageUp = "icon.hotbar.page_up";
    public const string IconHotbarPageDown = "icon.hotbar.page_down";

    //the empty-slot outlines of the Equipment window of the new HUD (BRIG-151), one for each slot
    public const string IconEquipmentEarrings = "icon.equipment.earrings";
    public const string IconEquipmentHelm = "icon.equipment.helm";
    public const string IconEquipmentNecklace = "icon.equipment.necklace";
    public const string IconEquipmentArmor = "icon.equipment.armor";
    public const string IconEquipmentLeftRing = "icon.equipment.left_ring";
    public const string IconEquipmentLeftGlove = "icon.equipment.left_glove";
    public const string IconEquipmentBelt = "icon.equipment.belt";
    public const string IconEquipmentBoots = "icon.equipment.boots";
    public const string IconEquipmentCape = "icon.equipment.cape";
    public const string IconEquipmentRightRing = "icon.equipment.right_ring";
    public const string IconEquipmentRightGlove = "icon.equipment.right_glove";
    public const string IconEquipmentGreaves = "icon.equipment.greaves";
    public const string IconEquipmentMount = "icon.equipment.mount";
    public const string IconEquipmentWeapon = "icon.equipment.weapon";
    public const string IconEquipmentOffhand = "icon.equipment.offhand";
    public const string IconEquipmentTrinket = "icon.equipment.trinket";
    public const string IconEquipmentVanityHelm = "icon.equipment.vanity_helm";
    public const string IconEquipmentVanityArmor = "icon.equipment.vanity_armor";
    public const string IconEquipmentAccessory1 = "icon.equipment.accessory_1";
    public const string IconEquipmentAccessory2 = "icon.equipment.accessory_2";
    public const string IconEquipmentAccessory3 = "icon.equipment.accessory_3";

    //the icon row of the lobby main menu (BRIG-218)
    public const string IconMenuServers = "icon.menu.servers";
    public const string IconMenuConfig = "icon.menu.config";
    public const string IconMenuHomepage = "icon.menu.homepage";
    public const string IconMenuAbout = "icon.menu.about";

    //colours
    public const string Text = "text";
    public const string TextDisabled = "text.disabled";
    public const string TextSelected = "text.selected";
    public const string TextTitle = "text.title";
    public const string TextError = "text.error";
    public const string Divider = "divider";
    public const string Border = "border";
    public const string RowHover = "row.hover";
    public const string RowSelected = "row.selected";
    public const string RowAlternate = "row.alternate";
    public const string InputText = "input.text";
    public const string InputFocus = "input.focus";

    //the colours of the text and the icons on a button or a tab, and of the other built-in icons (BRIG-251). Each is
    //optional: ButtonLook has the colour that a control draws when the theme does not set it. A theme can also name an
    //icon role (icon.window.mail) as a colour, for that icon alone.
    public const string ButtonText = "button.text";
    public const string TextEdge = "text.edge";
    public const string ButtonTextEdge = "button.text.edge";
    public const string ButtonTextPressed = "button.text.pressed";
    public const string ButtonTextDisabled = "button.text.disabled";
    public const string ButtonIcon = "button.icon";
    public const string ButtonIconFill = "button.icon.fill";
    public const string ButtonIconFillHover = "button.icon.fill.hover";
    public const string ButtonIconFillPressed = "button.icon.fill.pressed";
    public const string ButtonIconEdge = "button.icon.edge";
    public const string Icon = "icon";

    //fonts
    public const string TitleFont = "title";
    public const string ButtonFont = "button";

    /// <summary>
    ///     The optional colours of the icons, of the edge round a text, and of the text on a button (BRIG-251). The gallery
    ///     has no chips for them, because they have no flat value: its texts, buttons and tabs draw in them.
    /// </summary>
    public static readonly string[] ButtonColours =
    [
        TextEdge, ButtonText, ButtonTextEdge, ButtonTextPressed, ButtonTextDisabled, ButtonIcon, ButtonIconFill,
        ButtonIconFillHover, ButtonIconFillPressed, ButtonIconEdge, Icon
    ];

    /// <summary>The colour roles, in the order that the primitive gallery shows them.</summary>
    public static readonly string[] Colours =
    [
        Text, TextDisabled, TextSelected, TextTitle, TextError, Divider, Border, RowHover, RowSelected, RowAlternate, InputText, InputFocus
    ];

    /// <summary>
    ///     The surfaces of the new HUD (BRIG-144): its bars, the strips beside the world, the box of the top bar, and the
    ///     chat box with its scroll bar, and the scroll bar of its windows. The HUD shows them, not the primitive gallery, which has no space for the parts of one screen.
    /// </summary>
    public static readonly string[] HudSurfaces =
        [HudTopBar, HudBottomBar, HudSideEdge, HudBox, HudChatBox, HudChatScrollTrack, HudChatScrollThumb, HudWindowScrollTrack, HudWindowScrollThumb];

    /// <summary>The parts of the meters of the new HUD (BRIG-148), which the HUD shows, not the primitive gallery.</summary>
    public static readonly string[] HudMeters =
        [HudHealthTrack, HudHealthFill, HudManaTrack, HudManaFill, HudExperienceTrack, HudExperienceFill, HudExperienceCapFill,
         HudOrbColumnTrack, HudOrbColumnHealthFill, HudOrbColumnManaFill];

    /// <summary>The parts of the effect bar of the new HUD (BRIG-147), which the HUD shows, not the primitive gallery.</summary>
    public static readonly string[] HudEffects = [HudEffectBar, HudEffectSlot];

    /// <summary>The parts of the Inventory window of the new HUD (BRIG-150), which the HUD shows, not the primitive gallery.</summary>
    public static readonly string[] HudInventory = [HudInventorySlot, HudInventoryBox];

    /// <summary>The parts of the Equipment window of the new HUD (BRIG-151), which the HUD shows, not the primitive gallery.</summary>
    public static readonly string[] HudEquipment = [HudEquipmentSlot];

    /// <summary>The parts of the hotbar of the new HUD (BRIG-146), which the HUD shows, not the primitive gallery.</summary>
    public static readonly string[] HudHotbar = [HudHotbarSlot];

    /// <summary>
    ///     The icons of the window buttons of the new HUD (BRIG-144), in the order of the row. A button is
    ///     <c>icon.window.</c> and the id of its window.
    /// </summary>
    public static readonly string[] WindowIcons =
    [
        IconWindowAbilities, IconWindowInventory, IconWindowDetails, IconWindowEquipment, IconWindowGroup, IconWindowQuests,
        IconWindowCrafting, IconWindowMastery, IconWindowAchievements, IconWindowCommunity, IconWindowReputation, IconWindowMail,
        IconWindowMap, IconWindowScreenshot, IconWindowHelp, IconWindowMenu
    ];

    //the marks of a row of the Reputation window of the new HUD (BRIG-196): the one faction that the player champions, and
    //a faction or culture that the player knows of and has not met
    public const string IconReputationChampion = "icon.reputation.champion";
    public const string IconReputationLocked = "icon.reputation.locked";

    /// <summary>The marks of the Reputation window's rows, which the HUD shows, not the primitive gallery.</summary>
    public static readonly string[] ReputationIcons = [IconReputationChampion, IconReputationLocked];

    //the tabs of the retail layouts (BRIG-156)
    public const string IconTabInventory = "icon.tab.inventory";
    public const string IconTabSkills = "icon.tab.skills";
    public const string IconTabSpells = "icon.tab.spells";
    public const string IconTabChat = "icon.tab.chat";
    public const string IconTabStats = "icon.tab.stats";
    public const string IconTabTools = "icon.tab.tools";

    /// <summary>The icons of the tab row of the retail layouts, in the order of the row, which the HUD shows, not the primitive gallery.</summary>
    public static readonly string[] TabIcons = [IconTabInventory, IconTabSkills, IconTabSpells, IconTabChat, IconTabStats, IconTabTools];

    //the state of a row of the Events window of the new HUD (BRIG-211), in place of the frames of leicon.epf
    public const string IconEventCompleted = "icon.event.completed";
    public const string IconEventAvailable = "icon.event.available";
    public const string IconEventUnavailable = "icon.event.unavailable";

    /// <summary>The state icons of the Events window's rows, which the HUD shows, not the primitive gallery.</summary>
    public static readonly string[] EventIcons = [IconEventCompleted, IconEventAvailable, IconEventUnavailable];

    /// <summary>The icons of the top bar of the new HUD, which the HUD shows, not the primitive gallery.</summary>
    public static readonly string[] HudIcons =
    [
        IconHudLatencyNone, IconHudLatencyGood, IconHudLatencyFair, IconHudLatencyPoor, IconHudSecure, IconHudGold, IconHudWeight,
        IconHudMail, IconHudParcel
    ];

    /// <summary>The icons of the chat box of the new HUD, which the HUD shows, not the primitive gallery.</summary>
    public static readonly string[] ChatIcons = [IconChatHide, IconChatShow, IconChatAdd, IconChatMaximize, IconChatEmotes, IconChatJournal, IconChatWindowed];

    /// <summary>The icons of the Inventory window of the new HUD (BRIG-150), which the HUD shows, not the primitive gallery.</summary>
    public static readonly string[] InventoryIcons = [IconInventoryGoldBag, IconInventoryCurrency];

    /// <summary>The icons of the window panels of the new HUD (BRIG-150), which the HUD shows, not the primitive gallery.</summary>
    public static readonly string[] PanelIcons =
    [
        IconPanelSwapSides, IconPanelLegend, IconPanelFloat, IconPanelDock, IconPanelViewIcons, IconPanelViewList, IconPanelDepositGold,
        IconPanelWithdrawGold, IconPanelMainMenu
    ];

    /// <summary>The arrows of the stat raise of the Details window of the new HUD (BRIG-151), which the HUD shows, not the primitive gallery.</summary>
    public static readonly string[] DetailsIcons = [IconDetailsRaise, IconDetailsLower];

    /// <summary>The accept marks of the Trade window of the new HUD (BRIG-199), which the HUD shows, not the primitive gallery.</summary>
    public static readonly string[] TradeIcons = [IconTradeAccepted, IconTradeNotAccepted];

    /// <summary>The page arrows of the hotbar of the new HUD (BRIG-146), which the HUD shows, not the primitive gallery.</summary>
    public static readonly string[] HotbarIcons = [IconHotbarPageUp, IconHotbarPageDown];

    /// <summary>
    ///     The empty-slot outlines of the Equipment window of the new HUD (BRIG-151), in the order of its slots, which the HUD
    ///     shows, not the primitive gallery.
    /// </summary>
    public static readonly string[] EquipmentIcons =
    [
        IconEquipmentEarrings, IconEquipmentHelm, IconEquipmentNecklace, IconEquipmentArmor, IconEquipmentLeftRing, IconEquipmentLeftGlove, IconEquipmentBelt,
        IconEquipmentBoots, IconEquipmentCape, IconEquipmentRightRing, IconEquipmentRightGlove, IconEquipmentGreaves, IconEquipmentMount, IconEquipmentWeapon,
        IconEquipmentOffhand, IconEquipmentTrinket, IconEquipmentVanityHelm, IconEquipmentVanityArmor, IconEquipmentAccessory1, IconEquipmentAccessory2, IconEquipmentAccessory3
    ];

    /// <summary>The icons of the main menu's icon row (BRIG-218), in the order of the row, which the menu shows, not the primitive gallery.</summary>
    public static readonly string[] MenuIcons = [IconMenuServers, IconMenuConfig, IconMenuHomepage, IconMenuAbout];

    /// <summary>The cursor parts (BRIG-217), which every screen shows, not the primitive gallery.</summary>
    public static readonly string[] Cursors = [CursorPointer, CursorHand];

    /// <summary>The social status icon parts, indexed by the wire value of the status (awake is 0).</summary>
    public static readonly string[] StatusIcons =
    [
        StatusAwake, StatusDoNotDisturb, StatusDayDreaming, StatusNeedGroup, StatusGrouped, StatusLoneHunter, StatusGroupHunting,
        StatusNeedHelp
    ];
}
