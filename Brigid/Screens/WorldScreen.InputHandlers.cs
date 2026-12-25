#region
using System.Diagnostics.CodeAnalysis;
using Brigid.Collections;
using Brigid.Controls.Components;
using Brigid.Controls.LobbyLogin;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Controls.World.Hud.Panel;
using Brigid.Controls.World.Hud.Panel.Slots;
using Brigid.Controls.World.Popups;
using Brigid.Controls.World.Popups.Dialog;
using Brigid.Controls.World.Popups.Options;
using Brigid.Data;
using Brigid.Data.Models;
using Brigid.Data.Repositories;
using Brigid.Extensions;
using Brigid.Models;
using Brigid.Rendering.Utility;
using Brigid.Systems;
using Brigid.Systems.Keybinds;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using Chaos.Extensions.Common;
using Chaos.Geometry.Abstractions;
using Chaos.Geometry.Abstractions.Definitions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Pathfinder = Brigid.Systems.Pathfinder;
#endregion

namespace Brigid.Screens;

public sealed partial class WorldScreen
{
    #region UI Event Handlers
    //--- inventory ---

    private void HandleInventorySlotClicked(byte slot)
    {
        Game.Connection.UseItem(slot);
        ItemTooltip.Hide();
    }

    private void HandleInventoryHoverEnter(PanelSlot slot) => ShowItemTooltip(slot.SlotName, slot.CurrentDurability, slot.MaxDurability);

    private void HandleInventoryHoverExit() => ItemTooltip.Hide();

    //Q or the coin button of the Inventory window: the list at the centre of the Inventory panel. The server sends no
    //currencies and no item tags today, so each list is empty (BRIG-150)
    private void OpenInventoryList(InventoryListKind kind)
    {
        var panel = MainHud.Windows.PanelFor(HudWindows.Inventory);

        //the lists open over the inventory that shows: the panel or the movable window
        if (panel.Visible)
            InventoryLists.Open(kind, [], panel.ScreenBounds);
        else if (MovableInventory.Visible)
            InventoryLists.Open(kind, [], MovableInventory.ScreenBounds);
    }

    //the item under the pointer in an Inventory window of the new hud, or none. The lines are read at each update, so a
    //count or a durability that changes under the pointer stays current
    private void ShowInventoryWindowTooltip(InventoryWindowControl window, byte? slot)
        => ShowWindowTooltip(
            window,
            slot is { } number
                ? () =>
                {
                    var item = WorldState.Inventory.GetSlot(number);

                    return ItemTooltipControl.LinesOf(item.NameWithCount ?? string.Empty, item.CurrentDurability, item.MaxDurability);
                }
                : null,
            playerItem: true);

    //the slot under the pointer in the Equipment window of the new hud: its item, or the name of an empty slot (BRIG-151)
    private void ShowEquipmentWindowTooltip(EquipmentWindowControl window, EquipmentSlotSpec? slot)
        => ShowWindowTooltip(
            window,
            slot is null
                ? null
                : () => slot.Wire is { } wire && WorldState.Equipment.GetSlot(wire) is { } item
                    ? ItemTooltipControl.LinesOf(item.Name ?? string.Empty, item.CurrentDurability, item.MaxDurability)
                    : ItemTooltipControl.LinesOf(slot.Wire is null ? $"{slot.Name} (not in use yet)" : slot.Name, 0, 0),
            playerItem: true);

    //the item under the pointer in a window of the new hud shows its lines in the HUD's tooltip, at the pointer; null
    //lines hide the tooltip of that window. The dispatcher's leave ends the hover when the window hides, moves or is
    //covered, so no close clears it by hand. A blocking panel hides it (HideBlockedItemTooltips): for an item of the
    //player (the inventory, the equipment) the panels of ItemTooltipBlocked, for an item of an NPC or a trade a modal,
    //because those windows show beside the dialogue
    private void ShowWindowTooltip(UIElement window, Func<IReadOnlyList<TooltipLine>>? lines, bool playerItem = false)
    {
        if (lines is null)
        {
            MainHud.Tooltip.HideFor(window);

            if (WindowTooltipOf?.Window == window)
                WindowTooltipOf = null;

            return;
        }

        WindowTooltipOf = (window, playerItem);

        if (!WindowTooltipBlocked(playerItem))
            MainHud.Tooltip.ShowAtPointer(window, lines);
    }

    private bool WindowTooltipBlocked(bool playerItem) => playerItem ? ItemTooltipBlocked : InputDispatcher.Instance?.TopModal is not null;

    //an item tooltip hides when a panel that blocks it opens away from the item: the world does not enforce modals, so the
    //item gets no leave. It shows again at the next enter, as on retail
    private void HideBlockedItemTooltips()
    {
        if (ItemTooltip.Visible && ItemTooltipBlocked)
            ItemTooltip.Hide();

        if (WindowTooltipOf is { } shown && WindowTooltipBlocked(shown.PlayerItem))
        {
            MainHud.Tooltip.HideFor(shown.Window);
            WindowTooltipOf = null;
        }
    }

    //the item tooltip of the classic inventory at the pointer; none while a blocking panel shows
    private void ShowItemTooltip(string? name, int currentDurability, int maxDurability)
    {
        if (!ItemTooltipBlocked)
            ItemTooltip.Show(name ?? string.Empty, currentDurability, maxDurability, InputBuffer.MouseX, InputBuffer.MouseY);
    }

    //a panel that hides the item tooltip: the other profile, the npc session or the Dialogue window, or a modal
    private bool ItemTooltipBlocked => OtherProfile.Visible || NpcSession.Visible || DialogueWindow.Visible || InputDispatcher.Instance?.TopModal is not null;

    //q: the menu. The key and the menu button of the new hud call it
    private void TogglePauseMenu()
    {
        ForceCloseOtherTogglePanels(Keys.Q);

        if (PauseMenu.Visible)
        {
            OptionsModal.Hide();
            PauseMenu.Hide();
        } else
            PauseMenu.Show();
    }

    //w: the boards and the mail; on the new hud the Mail window on the Inbox
    private void ToggleBoards()
    {
        ForceCloseOtherTogglePanels(Keys.W);

        if (ShowsNewLayout)
        {
            MainHud.Windows.Toggle(HudWindows.Mail);

            return;
        }

        if (BoardsModal.Visible)
            WorldState.Board.CloseSession();
        else
        {
            WorldHud.BulletinButton?.IsSelected = true;
            RequestBoardList();
        }
    }

    /// <summary>
    ///     True when R shows the Social tab of an open Community window, which shows another tab (BRIG-156 D-E3); else R opens
    ///     or closes the window, which opens on the Social tab.
    /// </summary>
    internal static bool StatusKeyShowsSocialTab(bool communityOpen, int shownTab) => communityOpen && (shownTab != CommunityWindowControl.SOCIAL);

    //r: the status picker; on the new hud the Social tab of the Community window, which has the status drop-down
    private void ToggleSocialStatus()
    {
        ForceCloseOtherTogglePanels(Keys.R);

        if (ShowsNewLayout)
        {
            if (StatusKeyShowsSocialTab(MainHud.Windows.PanelFor(HudWindows.Community).Visible, CommunityWindow.ShownTab))
                CommunityWindow.ShowSocialTab();
            else
                MainHud.Windows.Toggle(HudWindows.Community);

            return;
        }

        ToggleSocialStatusPicker();
    }

    //e: the aisling list; on the new hud the Community window
    private void ToggleWorldList()
    {
        ForceCloseOtherTogglePanels(Keys.E);

        if (ShowsNewLayout)
        {
            MainHud.Windows.Toggle(HudWindows.Community);

            return;
        }

        if (WorldList.Visible)
            WorldList.Close();
        else
        {
            WorldHud.UsersButton?.IsSelected = true;
            WorldList.ExpectList();
            Game.Connection.RequestWorldList();
        }
    }

    //t: the town map, or the Map window on the new HUD
    private void ToggleTownMap()
    {
        if (ShowsNewLayout)
            MainHud.Windows.Toggle(HudWindows.Map);
        else if (TownMapControl.Visible)
            TownMapControl.Hide();
        else if (WorldState.GetPlayerEntity() is { } player)
            TownMapControl.Show(CurrentMapId, player.TileX, player.TileY);
    }

    //the help key (no default key): the Help window on the new HUD, or the hotkey help on a classic HUD
    private void ToggleHelp()
    {
        if (ShowsNewLayout)
            MainHud.Windows.Toggle(HudWindows.Help);
        else if (HotkeyHelp.Visible)
            HotkeyHelp.Hide();
        else
            HotkeyHelp.Show();
    }

    //y: the group window at its members tab, or Group Recruitment on the new HUD
    private void OpenGroupWindow()
    {
        if (ShowsNewLayout)
        {
            ToggleGroupRecruitment();

            return;
        }

        Game.Connection.RequestSelfProfile();
        GroupPanel.ShowMembers();
    }

    private void HandleInventoryDropInViewport(byte slot, int mouseX, int mouseY)
    {
        //dropped onto the exchange window — add item to exchange. While a cancel waits, the drop sends nothing, and it does
        //not fall through to the ground under the window. A drop on a popup over the window is not on the window
        if ((slot != 0) && Exchange.Visible && Exchange.Holds(CurrentRootDrop?.DropTarget))
        {
            OfferToExchange(slot);

            return;
        }

        //dropped onto an equipment slot — equip the item
        if ((slot != 0) && StatusBook.Visible && StatusBook.Holds(CurrentRootDrop?.DropTarget) && StatusBook.ContainsEquipmentSlotPoint(mouseX, mouseY))
        {
            Game.Connection.UseItem(slot);

            return;
        }

        //only a drop on the world: one on a window, a popup or a HUD bar is not a drop on the ground under it
        if (!RootDropOverWorld)
            return;

        if (MapFile is null)
            return;

        //check if dropped on an entity (give item/gold to npc/player) — skip self (drop on ground instead)
        (var tileX, var tileY) = ScreenToTile(mouseX, mouseY);
        var entity = GetEntityAtScreen(mouseX, mouseY);

        var droppedOnEntity = entity?.Type is ClientEntityType.Aisling or ClientEntityType.Creature
                              && (entity.Id != Game.Connection.AislingId);

        //gold bag (slot 0) — show the gold amount popup
        if (slot == 0)
        {
            GoldDrop.SetViewportBounds(WorldHud.ViewportBounds);
            GoldDrop.ShowForTarget(droppedOnEntity ? entity!.Id : null, tileX, tileY);
            WorldHud.SetDescription($"Gold( {WorldState.Inventory.Gold} )");

            return;
        }

        if (droppedOnEntity)
        {
            var itemSlot = WorldState.Inventory.GetSlot(slot);
            Game.Connection.DropItemOnCreature(slot, entity!.Id, itemSlot.Stackable ? (byte)0 : (byte)1);

            return;
        }

        //stackable items with more than one — prompt for count before dropping
        var invSlot = WorldState.Inventory.GetSlot(slot);

        if (invSlot.Stackable && (invSlot.Count > 1))
        {
            var capturedSlot = slot;
            var capturedX = tileX;
            var capturedY = tileY;

            WorldHud.ChatInput.ShowPrompt(
                $"Number of items to drop [ 0 - {(int)invSlot.Count} ]: ",
                12,
                text =>
                {
                    if (int.TryParse(text, out var count) && (count > 0))
                        Game.Connection.DropItem(capturedSlot, capturedX, capturedY, count);
                });

            return;
        }

        Game.Connection.DropItem(slot, tileX, tileY);
    }

    //--- skills / spells ---

    //a use of a skill or a spell reads the book, on every HUD (BRIG-187)
    private void HandleSkillSlotClicked(byte slot) => AbilityUse.UseSkill(slot, WorldState.SkillBook, Game.Connection);

    private void HandleSpellSlotClicked(byte slot)
    {
        var player = WorldState.GetPlayerEntity();

        AbilityUse.UseSpell(
            slot,
            CastingSystem,
            Game.Connection,
            Game.Connection.AislingId,
            player?.TileX ?? 0,
            player?.TileY ?? 0);
    }

    /// <summary>
    ///     True when a drop that reached the root landed on the world: the dispatcher hit no element under it (or the root),
    ///     and it is in the world viewport. A drop on a window, a popup, a HUD bar or a gap of the hotbar hits that element.
    ///     The viewport keeps a drop off the tile behind a bar, also when an entity's hit box reaches under it.
    /// </summary>
    internal static bool IsWorldDrop(UIElement? dropTarget, UIElement? root, Rectangle viewport, int x, int y)
        => ((dropTarget is null) || (dropTarget == root)) && viewport.Contains(x, y);

    //the drop that the root handles now is on the world; the classic panels' drops reach the handlers through the root too
    private bool RootDropOverWorld
        => CurrentRootDrop is { } drop && IsWorldDrop(drop.DropTarget, Root, WorldHud.ViewportBounds, drop.ScreenX, drop.ScreenY);

    //the drop that the root handles now, or null; a drop on a popup over a window is not on the window
    private DragDropEvent? CurrentRootDrop;

    /// <summary>True for an entity that a dropped spell is cast at: an aisling or a creature, not a ground item.</summary>
    internal static bool IsSpellDropTarget(ClientEntityType? type) => type is ClientEntityType.Aisling or ClientEntityType.Creature;

    private void HandleSpellSlotDropped(byte slot, int mouseX, int mouseY)
    {
        //a spell dropped on a HUD bar or in a gap of the hotbar is not cast at an entity behind the bar
        if (!RootDropOverWorld)
            return;

        var entity = GetEntityAtScreen(mouseX, mouseY);

        if ((entity is null) || !IsSpellDropTarget(entity.Type))
            return;

        HandleSpellSlotClicked(slot);

        //only the dropped spell takes the target; a spell that was in the target mode before keeps waiting
        if (CastingSystem.TargetingSpell?.Slot == slot)
            CastingSystem.SelectTarget(
                entity.Id,
                entity.TileX,
                entity.TileY,
                Game.Connection);
    }

    //--- hotkeys ---

    /// <summary>
    ///     HUD tab-switch commands, resolver-driven so the keys are rebindable. Each tab has a base command
    ///     (switches to the tab) and, where it has an alternate panel, a Shift-variant command (or null for
    ///     Tools). Both route to <see cref="IWorldHud.HandleTabActivation" />: the classic HUDs keep the stateful
    ///     alt-panel logic, and the new HUD opens its windows (BRIG-156 D-E5); the <c>shift</c> argument is simply
    ///     "this was the alternate-panel command".
    /// </summary>
    internal static readonly (CommandId Base, CommandId? Alt, HudTab Tab)[] TabCommands =
    [
        (CommandId.World_TabInventory, CommandId.World_TabInventoryExpand, HudTab.Inventory),
        (CommandId.World_TabSkills, CommandId.World_TabSkillsAlt, HudTab.Skills),
        (CommandId.World_TabSpells, CommandId.World_TabSpellsAlt, HudTab.Spells),
        (CommandId.World_TabChat, CommandId.World_TabChatHistory, HudTab.Chat),
        (CommandId.World_TabStats, CommandId.World_TabStatsExtended, HudTab.Stats),
        (CommandId.World_TabTools, null, HudTab.Tools)
    ];

    private bool HandleEmoteHotkey(KeyDownEvent e)
    {
        if (EmoteKeys.Of(e.Key, e.Ctrl, e.Alt) is not { } emote)
            return false;

        //past this point the keystroke is unambiguously an emote attempt — consume it
        //regardless of whether the emote actually fires, so it doesn't fall through to
        //HandleSlotHotkey and trigger an item/skill slot use as an unintended fallback.
        e.Handled = true;
        PlayEmote(emote);

        return true;
    }

    //an emote key, or a pick in the Emotes menu of focused chat (BRIG-216). Face emotes lock the body while they play, so
    //an emote starts only while the player is at rest, as a step does: not mid-walk or while another animation runs
    private void PlayEmote(BodyAnimation emote)
    {
        if (WorldState.GetPlayerEntity() is { IsAtRest: true })
            Game.Connection.SendEmote(emote);
    }

    /// <summary>True for the first press of a slot key; false for a repeat of the OS while the player holds the key.</summary>
    internal static bool UsesSlot(KeyDownEvent e) => !e.IsRepeat;

    /// <summary>
    ///     The slot of a number key, from 0, or null. On the new HUD it is a slot of the hotbar (BRIG-146, D4), and a key with
    ///     a modifier is not a slot key: Ctrl and Alt are emotes, Shift+1 is Shout, Cmd is the macOS primary modifier, and
    ///     Shift with the other keys is free for the page keys of a later card. On the classic HUDs it is a slot of the panel
    ///     that shows, with any modifier, as before.
    /// </summary>
    internal static int? SlotHotkeyOf(KeyDownEvent e, bool onNewHud)
        => (!onNewHud || (e.Modifiers == KeyModifiers.None)) && (Keybinds.NumberRowIndexOf(e.Key) is >= 0 and var index) ? index : null;

    /// <summary>What a number key uses on a classic HUD: an inventory slot, a skill or spell slot, or a chat macro.</summary>
    internal enum ClassicSlotKind
    {
        Item,
        Skill,
        Spell,
        Macro
    }

    /// <summary>
    ///     What the number key of <paramref name="slot" /> (from 1) uses on the classic panel <paramref name="tab" />, or null
    ///     for a panel whose slots the number keys do not use. The book slot of a skill or a spell is the slot of its page.
    /// </summary>
    internal static (ClassicSlotKind Kind, byte Slot)? ClassicSlotUseOf(HudTab tab, int slot)
        => tab switch
        {
            HudTab.Inventory                     => (ClassicSlotKind.Item, (byte)slot),
            HudTab.Skills                        => (ClassicSlotKind.Skill, (byte)slot),
            HudTab.SkillsAlt                     => (ClassicSlotKind.Skill, (byte)(slot + 36)),
            HudTab.Spells                        => (ClassicSlotKind.Spell, (byte)slot),
            HudTab.SpellsAlt                     => (ClassicSlotKind.Spell, (byte)(slot + 36)),
            HudTab.Tools when slot is >= 1 and <= 6 => (ClassicSlotKind.Skill, (byte)(72 + slot)),
            HudTab.Tools                         => (ClassicSlotKind.Spell, (byte)(66 + slot)),
            HudTab.Chat or HudTab.MessageHistory => (ClassicSlotKind.Macro, (byte)slot),
            _                                    => null
        };

    //the number keys: on the new HUD the hotbar, also an empty slot (BRIG-146); on the classic HUDs the slots of the
    //panel that shows. A held key uses its slot once: a potion is not drunk at each repeat of the OS. The repeat is
    //consumed where the press is used, and goes on where the press goes on
    private bool HandleSlotHotkey(KeyDownEvent e)
    {
        if (SlotHotkeyOf(e, ShowsNewLayout) is not { } index)
            return false;

        if (ShowsNewLayout)
        {
            if (UsesSlot(e))
                MainHud.HotbarStrip.Use(index);

            e.Handled = true;

            return true;
        }

        if (ClassicSlotUseOf(WorldHud.ActiveTab, index + 1) is not { } use)
            return false;

        var (kind, slot) = use;

        e.Handled = true;

        if (!UsesSlot(e))
            return true;

        switch (kind)
        {
            case ClassicSlotKind.Item:
                Game.Connection.UseItem(slot);

                break;

            case ClassicSlotKind.Skill:
                HandleSkillSlotClicked(slot);

                break;

            case ClassicSlotKind.Spell:
                HandleSpellSlotClicked(slot);

                break;

            case ClassicSlotKind.Macro:
            {
                var macroText = OptionsModal.GetMacroValue(slot - 1);

                if (macroText.Length > 0)
                {
                    WorldHud.ChatInput.Focus($"{WorldHud.PlayerName}: ", Color.White);
                    WorldHud.ChatInput.SetText(macroText, macroText.Length);
                }

                break;
            }
        }

        return true;
    }

    //--- the Abilities window of the new hud (BRIG-149) ---

    //a click on a learned ability: as a click on its book slot
    private void UseAbility(AbilityRow row)
    {
        if (row.Slot is { } slot)
            UseBookSlot(row.IsSpell, slot);
    }

    //a click or a number key on a hotbar entry: the entry as a click on its book or inventory slot (BRIG-146); a gone
    //entry does nothing
    private void UseHotbarEntry(HotbarEntry entry)
    {
        if (WorldState.Hotbar.Resolve(entry) is not { } slot)
            return;

        if (entry.Kind is HotbarKind.Skill or HotbarKind.Spell)
            UseBookSlot(entry.Kind == HotbarKind.Spell, slot);
        else
            HandleInventorySlotClicked(slot);
    }

    //a use of a skill or spell slot, as a click on it
    private void UseBookSlot(bool isSpell, byte slot)
    {
        if (isSpell)
            HandleSpellSlotClicked(slot);
        else
            HandleSkillSlotClicked(slot);
    }

    //a right click on a hotbar ability: its castable popup, as from the Abilities window (BRIG-146)
    private void ShowHotbarDetails(HotbarEntry entry)
    {
        if (WorldState.Hotbar.Resolve(entry) is { } slot)
            ShowCastablePopup(entry.Kind == HotbarKind.Spell, slot);
    }

    //a right click: the castable popup of a learned ability, else the details of the status book
    private void ShowAbilityDetails(AbilityRow row)
    {
        if (row.Slot is { } slot)
            ShowCastablePopup(row.IsSpell, slot);
        else if (row.Entry is { } entry)
            AbilityMetadataDetails.ShowEntry(entry, WorldHud.ViewportBounds);
    }

    /// <summary>What the castable popup shows for a book slot: the name, the level text, the icon, the chants and the line count.</summary>
    internal readonly record struct CastableView(
        string Name,
        string Level,
        ushort Sprite,
        string[] Chants,
        int Lines);

    /// <summary>The castable popup's view of a book slot, from the book (BRIG-187), or null for an empty slot. A skill has one chant line.</summary>
    internal static CastableView? CastableOf(bool isSpell, byte slot)
    {
        if (isSpell)
        {
            ref readonly var spell = ref WorldState.SpellBook.GetSlot(slot);

            return string.IsNullOrEmpty(spell.AbilityName)
                ? null
                : new CastableView(
                    spell.AbilityName,
                    AbilityList.LevelText(spell.CurrentLevel, spell.MaxLevel),
                    spell.Sprite,
                    spell.Chants ?? [],
                    spell.CastLines);
        }

        ref readonly var skill = ref WorldState.SkillBook.GetSlot(slot);

        return string.IsNullOrEmpty(skill.AbilityName)
            ? null
            : new CastableView(
                skill.AbilityName,
                AbilityList.LevelText(skill.CurrentLevel, skill.MaxLevel),
                skill.Sprite,
                [skill.Chant ?? string.Empty],
                1);
    }

    //the castable popup of a book slot, from the book
    private void ShowCastablePopup(bool isSpell, byte slot)
    {
        if (CastableOf(isSpell, slot) is not { } view)
            return;

        var icon = isSpell ? UiRenderer.Instance?.GetSpellIcon(view.Sprite) : UiRenderer.Instance?.GetSkillIcon(view.Sprite);

        //before the chant file of the kind was read, an edit is not taken: the popup shows the lines, does not edit them,
        //and says why
        var canEdit = isSpell ? WorldState.SpellChantFile is not null : WorldState.SkillChantFile is not null;

        CastablePopup.Show(
            slot,
            view.Name,
            view.Level,
            icon?.Texture,
            view.Chants,
            view.Lines,
            isSpell,
            canEdit);
    }

    //--- chant editing ---

    private void WireAbilityRightClicks(PanelBase panel)
    {
        foreach (var slotControl in panel.Slots)
            if (slotControl is AbilitySlotControl ability)
                ability.OnRightClick += s => ShowCastablePopup(ability is SpellSlot, s);
    }

    private void HandleChantSet(string name, string[] chantLines, bool isSpell)
    {
        //a chant file is read only after the character files open (LoadLocalFilesOnEntry), so an edit that is taken can
        //save. A save that does not go through tells the player through GuardedFile, and the end of the session tries it again
        if (EditChants(name, chantLines, isSpell, DataContext.LocalPlayerSettings) is not { } result)
            return;

        ref var unsaved = ref isSpell ? ref SpellChantsUnsaved : ref SkillChantsUnsaved;
        unsaved = result == SaveResult.Failed;
    }

    /// <summary>
    ///     An edited chant from the castable popup, by the ability's name: it goes to the chant cache and to each book slot
    ///     that holds the ability, then to the character file. The popup gives the lines that the spell casts; the lines after
    ///     them keep their chants. Before the chant file of the kind was read for this character, the edit changes nothing
    ///     and the method returns null: a save would write the chants of the other abilities as blank, or the chants of the
    ///     character before a logout. Else it returns the result of the save.
    /// </summary>
    internal static SaveResult? EditChants(string name, string[] chantLines, bool isSpell, LocalPlayerSettingsRepository settings)
    {
        if (isSpell)
            return WorldState.EditSpellChants(name, chantLines) is { } spells ? settings.SaveSpellChants(spells) : null;

        return WorldState.EditSkillChant(name, chantLines.Length > 0 ? chantLines[0] : string.Empty) is { } skills
            ? settings.SaveSkillChants(skills)
            : null;
    }

    //the last save of a chant file failed; the end of the session tries it again, as the hotbar's, so the edit is not lost
    private bool SkillChantsUnsaved;
    private bool SpellChantsUnsaved;

    private void SaveUnsavedChants()
    {
        if (!LocalFilesOpen)
            return;

        if (SkillChantsUnsaved && WorldState.SkillChantFile is { } skills)
            SkillChantsUnsaved = DataContext.LocalPlayerSettings.SaveSkillChants(skills) == SaveResult.Failed;

        if (SpellChantsUnsaved && WorldState.SpellChantFile is { } spells)
            SpellChantsUnsaved = DataContext.LocalPlayerSettings.SaveSpellChants(spells) == SaveResult.Failed;
    }

    //--- cache / persistence helpers ---

    /// <summary>
    ///     Shows a save that did not go through (<see cref="SaveNotices" />): a System chat line with the full text and, on
    ///     the new HUD, a toast whose click shows the System tab. A hidden HUD shows, because the notice comes one time.
    /// </summary>
    public void ShowSaveNotice(GuardedFile file, SaveResult result)
    {
        MainHud.SetWorldOnly(false);
        ShowToast(NoticeToast(MenuAlerts.NotSavedLine(file, result), MainHud.ChatBox.ShowSystemAt));
    }

    /// <summary>True for a key of the HUD layout that the Gold prompt passes on: not a key that types a digit in its field.</summary>
    internal static bool PassesGoldPrompt(KeyDownEvent e)
        => e.Key is not (>= Keys.NumPad0 and <= Keys.NumPad9)
           && !((e.Modifiers == KeyModifiers.None) && (e.Key is >= Keys.D0 and <= Keys.D9))
           && (Keybinds.Matches(e, CommandId.World_SwapHudLayout) || Keybinds.Matches(e, CommandId.World_ToggleMainHud));

    //a toast shows two lines of the notice, so the System chat tab holds all of it, and a click on the toast shows that line
    internal static Toast NoticeToast(string text, Action<long> showLine)
    {
        var line = WorldState.Chat.NextSequence;
        ToastToChat(new Toast(text));

        return new Toast(text, Open: () => showLine(line), InChat: true);
    }

    /// <summary>
    ///     Where the character files of the lobby server go: the profile key (<see cref="ServerProfileKey.Resolve" />, the
    ///     host that the player picked) and the folder of the world in the character folder
    ///     (<see cref="ServerEndpoint.WorldKey" />, the lobby endpoint and the world name), BRIG-58.
    /// </summary>
    internal static (string ProfileKey, string World) LocalFilesPlace(string? serverName)
        => (ServerProfileKey.Resolve(GlobalSettings.LobbyHost, serverName), GlobalSettings.LobbyEndpoint.WorldKey(serverName));

    //the files open at world entry, a relog (a new screen), another character or another server (see LocalFilesKey), and
    //not at a map change: a new open makes new GuardedFiles, which forget a file that could not be read. The hotbar, the
    //pins and the level starts go in the folder of the world (ServerEndpoint.WorldKey)
    private void LoadLocalFilesOnEntry(string name)
    {
        var (serverKey, server) = LocalFilesPlace(Game.Connection.ServerName);
        var filesKey = $"{server}/{name}";

        if (filesKey == LocalFilesKey)
            return;

        var importLegacy = ClientSettings.LegacyCharacterImport == ClientSettings.MigrationImport;
        var folder = DataContext.LocalPlayerSettings.IsInitialized ? DataContext.LocalPlayerSettings.CharacterFolder : null;
        DataContext.LocalPlayerSettings.Initialize(name, serverKey, server, importLegacy);
        LocalFilesKey = filesKey;

        //the chants of another character are read again from its files
        if (DataContext.LocalPlayerSettings.CharacterFolder != folder)
            WorldState.InvalidateChantCache();
        LoadPlayerMacros();
        LoadPlayerExperience();
        LoadPersonalViewPins();
        LoadHotbar();
        LoadOwnProfile(name);
    }

    private void SavePlayerMacros()
    {
        if (LocalFilesOpen)
            DataContext.LocalPlayerSettings.SaveMacros(OptionsModal.GetMacroValues());
    }

    private void LoadPlayerMacros()
    {
        var macros = DataContext.LocalPlayerSettings.LoadMacros();
        OptionsModal.SetMacros(macros);
    }

    //the level starts that the client learned for the character, so the experience bar is correct at a new login (BRIG-148)
    private void LoadPlayerExperience()
    {
        if (DataContext.LocalPlayerSettings.LoadExperience() is { } saved)
            WorldState.Attributes.RestoreStarts(saved);
    }

    private void LoadPersonalViewPins() => EquipmentWindow.SetPins(PersonalStats.Parse(DataContext.LocalPlayerSettings.LoadPersonalViewPins() ?? []));

    //the chants of the character files go into the books. A file that was read is not read again, so a map change does not
    //put the file's chants over an edit whose save did not go through; a file that could not be read is read again at the
    //next display of the player (BRIG-187). A castable popup that shows closes when the file of its kind loads: it shows
    //the chants of before the load, and does not edit them
    private void LoadChants()
    {
        var (spells, skills) = WorldState.LoadChants();

        if (CastablePopup.Visible && (CastablePopup.ShowsSpell ? spells : skills))
            CastablePopup.Hide();
    }

    //a hotbar file that a newer client wrote: this session does not write over it. A file that could not be read is
    //GuardedFile's to refuse, so that the save tells the player
    private bool HotbarSaveBlocked;

    private void LoadHotbar()
        => HotbarSaveBlocked = DataContext.LocalPlayerSettings.LoadHotbar() is { } lines && !WorldState.Hotbar.Load(lines);

    //the files of this screen's character are open only after LoadLocalFilesOnEntry; before it, the folder can still be the
    //one of the character before a logout, and a save would write the empty state of the screen over its files. Each
    //save of a character file checks it
    private bool LocalFilesOpen => LocalFilesKey is not null;

    //the hotbar, saved for the character at each change (BRIG-146)
    private void SaveHotbar()
    {
        if (LocalFilesOpen && !HotbarSaveBlocked)
            HotbarUnsaved = DataContext.LocalPlayerSettings.SaveHotbar(WorldState.Hotbar.Format()) == SaveResult.Failed;
    }

    //the last hotbar save failed; the end of the session tries it again, so the last change of a session is not lost
    private bool HotbarUnsaved;

    //the pins of Personal View, saved for the character at each change (BRIG-151)
    private void SavePersonalViewPins(IReadOnlyList<PersonalStat> pins)
    {
        if (LocalFilesOpen)
            DataContext.LocalPlayerSettings.SavePersonalViewPins(PersonalStats.Format(pins));
    }

    private void SavePlayerExperience()
    {
        if (LocalFilesOpen)
            DataContext.LocalPlayerSettings.SaveExperience(WorldState.Attributes.SavedStarts());
    }

    #endregion

    #region Root Event Handlers

    /// <summary>
    ///     Handles keyboard input that bubbles up to the root panel (no focused element consumed it).
    ///     Contains all game hotkeys, chat focus, movement, emotes, and slot actions.
    /// </summary>
    private void OnRootKeyDown(KeyDownEvent e)
    {
        //while a UI element is grabbed by the debug nudge tool, arrow keys drive the nudge — swallow them here so they
        //don't also move the player or scroll panels.
        if (Controls.Generic.DebugOverlay.HasNudgeSelection && e.Key is Keys.Up or Keys.Down or Keys.Left or Keys.Right)
        {
            e.Handled = true;

            return;
        }

        //alt+enter — cycle window size
        if (Keybinds.Matches(e, CommandId.World_CycleWindowSize))
        {
            ClientChoices.CycleWindowSize(Game);
            e.Handled = true;

            return;
        }

        //alt+j — start or stop the chat recording, on every HUD (BRIG-155)
        if (Keybinds.Matches(e, CommandId.World_ToggleRecording))
        {
            ToggleRecording();
            e.Handled = true;

            return;
        }

        //a key of the hud shows it while / hides it (Q1), and does no more: it closes no window, changes no tab and
        //cancels no trade that the player cannot see
        if (MainHud.IsWorldOnly && ShowsHiddenHud(e, Game.Dispatcher.ControlStackCount, CastingSystem.IsTargeting, MainHud.Layout))
        {
            MainHud.SetWorldOnly(false);
            e.Handled = true;

            return;
        }

        //casting mode: escape cancels targeting
        if (CastingSystem.IsTargeting && (e.Key == Keys.Escape))
        {
            CastingSystem.Reset();
            e.Handled = true;

            return;
        }

        //escape with nothing else open — toggle pause menu. popups on the control stack
        //receive the escape key via phase-2 stack dispatch before this handler runs, so
        //we only reach here when the stack is empty (pause menu itself closes via its own
        //OnKeyDown while it's the top of the stack).
        if ((e.Key == Keys.Escape) && (InputDispatcher.Instance?.ControlStackCount == 0))
        {
            //on the new hud Escape cancels an open trade, as on the classic exchange window, and waits for the server
            if (TradeWindows.Escape())
            {
                e.Handled = true;

                return;
            }

            //the panels and the movable inventory of the new hud close first, and the next escape opens the menu
            if (ShowsNewLayout && (MainHud.ClosePanels() | InventorySwitch.Close()))
            {
                e.Handled = true;

                return;
            }

            PauseMenu.Show();
            e.Handled = true;

            return;
        }

        //enter — toggle chat focus
        if (Keybinds.Matches(e, CommandId.World_ChatFocus))
        {
            if (WorldHud.ChatInput is { IsFocused: false } chat)
                chat.Focus($"{WorldHud.PlayerName}: ", Color.White);

            e.Handled = true;

            return;
        }

        //q/w/e/r toggle group — must be above the stack guard because these panels
        //use the control stack themselves and need to toggle while open
        if (Keybinds.Matches(e, CommandId.World_TogglePauseMenu))
        {
            TogglePauseMenu();
            e.Handled = true;

            return;
        }

        if (Keybinds.Matches(e, CommandId.World_ToggleBoard))
        {
            ToggleBoards();
            e.Handled = true;

            return;
        }

        if (Keybinds.Matches(e, CommandId.World_ToggleWorldList))
        {
            ToggleWorldList();
            e.Handled = true;

            return;
        }

        if (Keybinds.Matches(e, CommandId.World_ToggleSocialStatus))
        {
            ToggleSocialStatus();
            e.Handled = true;

            return;
        }

        //f1 — help merchant (server-side). Above the stack guard so that it also works while an NPC or vendor window is
        //the top popup; any other popup on top still blocks it
        if (Keybinds.Matches(e, CommandId.World_HelpMerchant)
            && IsHelpAllowed(Game.Dispatcher.ControlStackCount, Game.Dispatcher.TopControl, NpcSession, DialogueWindow))
        {
            NpcSteps.ClickEntity(uint.MaxValue);
            e.Handled = true;

            return;
        }

        //the hud keys work while an NPC window is the top popup, so a dialogue that is open moves to the window of
        //the next layout (MoveNpcDialogue). A focused text field types the key ('/' and '?' can be in an answer); the Gold prompt
        //takes only digits, so it passes the two keys on (NpcGold.PassesKey)
        if (IsHelpAllowed(Game.Dispatcher.ControlStackCount, Game.Dispatcher.TopControl, NpcSession, DialogueWindow, NpcGold))
        {
            if (Keybinds.Matches(e, CommandId.World_SwapHudLayout))
            {
                ToggleHud();
                e.Handled = true;

                return;
            }

            if (Keybinds.Matches(e, CommandId.World_ToggleMainHud))
            {
                StepHudLayout();
                e.Handled = true;

                return;
            }
        }

        //stack guard: suppress all game hotkeys when a popup is active
        if (Game.Dispatcher.ControlStackCount > 0)
            return;

        //escape — collapse any expanded HUD panel back to normal size. only consume
        //the key when something was actually collapsed so it stays a no-op otherwise.
        if (e.Key == Keys.Escape)
        {
            if (WorldHud.CollapseExpanded())
                e.Handled = true;

            return;
        }

        //spacebar assail — fires on both initial press and os key-repeat keydowns
        //while held. sits after the stack guard so dialogs/menus block it; sits inside
        //the root handler so any ui element above can mark e.handled first and suppress it.
        //rate-limited to SPACEBAR_INTERVAL_MS since os key-repeat rates vary wildly.
        if (Keybinds.Matches(e, CommandId.World_Assail))
        {
            var now = Environment.TickCount64;

            if ((now - LastSpacebarMs) >= SPACEBAR_INTERVAL_MS)
            {
                Game.Connection.Spacebar();
                Pathfinding.Clear();
                LastSpacebarMs = now;
            }

            e.Handled = true;

            return;
        }

        if (Keybinds.Matches(e, CommandId.World_TownMap) && TownMapControl.Visible)
        {
            TownMapControl.Hide();
            e.Handled = true;

            return;
        }

        //shout hotkey (shift+1)
        if (Keybinds.Matches(e, CommandId.World_Shout))
        {
            WorldHud.ChatInput.Focus($"{WorldHud.PlayerName}! ", Color.Yellow);
            e.Handled = true;

            return;
        }

        //whisper hotkey (shift+")
        if (Keybinds.Matches(e, CommandId.World_Whisper))
        {
            WorldHud.ChatInput.FocusWhisper();
            e.Handled = true;

            return;
        }

        //tab panel switching — blocked while dragging the orange bar. Resolver-driven (rebindable): the base
        //command switches to the tab, the alt-variant command selects its alternate panel; both go through
        //HandleTabActivation, which keeps the stateful UseShiftKeyForAltPanels / re-press-to-alt logic on the
        //classic HUDs. A key with no action on the new HUD is still consumed there.
        if (!WorldHud.IsOrangeBarDragging)
        {
            foreach (var (baseCmd, altCmd, tab) in TabCommands)
            {
                if (Keybinds.Matches(e, baseCmd))
                {
                    WorldHud.HandleTabActivation(tab, shift: false);
                    e.Handled = true;

                    return;
                }

                if (altCmd is { } alt && Keybinds.Matches(e, alt))
                {
                    WorldHud.HandleTabActivation(tab, shift: true);
                    e.Handled = true;

                    return;
                }
            }
        }

        //tab — toggle tab map overlay (suppressed by NoTabMap map flag)
        if (Keybinds.Matches(e, CommandId.World_ToggleTabMap))
        {
            if (!CurrentMapFlags.HasFlag(MapFlags.NoTabMap))
                TabMapVisible = !TabMapVisible;

            e.Handled = true;

            return;
        }

        //pageup/pagedown — tab map zoom
        if (TabMapVisible)
        {
            if (Keybinds.Matches(e, CommandId.World_TabMapZoomIn))
            {
                TabMapRenderer.ZoomIn();
                e.Handled = true;

                return;
            }

            if (Keybinds.Matches(e, CommandId.World_TabMapZoomOut))
            {
                TabMapRenderer.ZoomOut();
                e.Handled = true;

                return;
            }
        }

        //ctrl+m while the debug overlay is up — show a test markdown notice (markdown-test.md next to the
        //binary when present, otherwise a built-in sample) so the render path is exercisable without a server
        if (Controls.Generic.DebugOverlay.IsActive && e is { Key: Keys.M, Ctrl: true })
        {
            ShowMarkdownTestNotice();
            e.Handled = true;

            return;
        }

        //ctrl+t while the debug overlay is up — a test toast (BRIG-162); quick presses show the stack and the queue
        if (Controls.Generic.DebugOverlay.IsActive && e is { Key: Keys.T, Ctrl: true })
        {
            ShowTestToast();
            e.Handled = true;

            return;
        }

        //ctrl+b while the debug overlay is up — a test book of three pages (BRIG-203); no server sends a book yet
        if (Controls.Generic.DebugOverlay.IsActive && e is { Key: Keys.B, Ctrl: true })
        {
            ShowTestBook();
            e.Handled = true;

            return;
        }

        //ctrl+p while the debug overlay is up: a test puzzle (BRIG-201). No server sends a puzzle
        if (Controls.Generic.DebugOverlay.IsActive && e is { Key: Keys.P, Ctrl: true })
        {
            ShowTestPuzzle();
            e.Handled = true;

            return;
        }

        //f3 — macro menu; the Macros tab shows on retail only (D-E4), so off retail the key does nothing until BRIG-235
        if (Keybinds.Matches(e, CommandId.World_MacroMenu))
        {
            OptionsModal.Show(OptionsModalControl.OptionsTab.Macros);

            e.Handled = true;

            return;
        }

        //f4 — settings
        if (Keybinds.Matches(e, CommandId.World_Settings))
        {
            OptionsModal.Show(OptionsModalControl.OptionsTab.Settings);
            e.Handled = true;

            return;
        }

        //f5 — refresh
        if (Keybinds.Matches(e, CommandId.World_Refresh))
        {
            Game.Connection.RequestRefresh();
            e.Handled = true;

            return;
        }

        //f7 — board list
        if (Keybinds.Matches(e, CommandId.World_BoardList))
        {
            if (ShowsNewLayout)
                OpenMailOn(MailOpenTarget.FirstBoard);
            else
                RequestBoardList();

            e.Handled = true;

            return;
        }

        //f8 — keybind menu (mirrors f3 → macros)
        if (Keybinds.Matches(e, CommandId.World_KeybindMenu))
        {
            OptionsModal.Show(OptionsModalControl.OptionsTab.Keybinds);
            e.Handled = true;

            return;
        }

        //f9 — ignore list management (toggle); on the new hud the Ignore modal (BRIG-154)
        if (Keybinds.Matches(e, CommandId.World_IgnoreList))
        {
            if (ShowsNewLayout)
                OpenIgnoreModal();
            else if (WorldHud.ChatInput.Mode != ChatMode.None)
                WorldHud.ChatInput.Unfocus();
            else
                WorldHud.ChatInput.FocusIgnore();

            e.Handled = true;

            return;
        }

        //f10 — friends list; on the new hud the Friends modal (BRIG-154)
        if (Keybinds.Matches(e, CommandId.World_FriendsList))
        {
            if (ShowsNewLayout)
                OpenFriendsModal();
            else
                OptionsModal.Show(OptionsModalControl.OptionsTab.Friends);

            e.Handled = true;

            return;
        }

        //no default key — focused chat of the new hud and back (BRIG-216)
        if (ShowsNewLayout && Keybinds.Matches(e, CommandId.World_FocusedChat))
        {
            MainHud.SetChatFocused(!MainHud.IsChatFocused);
            e.Handled = true;

            return;
        }

        //no default key — the Help window of the new hud, or the hotkey help of a classic hud (BRIG-153)
        if (Keybinds.Matches(e, CommandId.World_ToggleHelp))
        {
            ToggleHelp();
            e.Handled = true;

            return;
        }

        //` — unequip weapon and shield
        if (Keybinds.Matches(e, CommandId.World_UnequipWeaponShield))
        {
            if (WorldState.Equipment.GetSlot(EquipmentSlot.Weapon) is not null)
                Game.Connection.Unequip(EquipmentSlot.Weapon);

            if (WorldState.Equipment.GetSlot(EquipmentSlot.Shield) is not null)
                Game.Connection.Unequip(EquipmentSlot.Shield);

            e.Handled = true;

            return;
        }

        //j — flash group member highlighting (1000ms, gated while pending or active)
        if (Keybinds.Matches(e, CommandId.World_GroupHighlight) && !GroupHighlightRequested && (GroupHighlightedIds.Count == 0))
        {
            GroupHighlightRequested = true;
            Game.Connection.RequestSelfProfile();
            e.Handled = true;

            return;
        }

        //b — pick up item from under player, or from the tile in front
        if (Keybinds.Matches(e, CommandId.World_PickupItem))
        {
            TryPickupItem();
            e.Handled = true;

            return;
        }

        //t — town map toggle
        if (Keybinds.Matches(e, CommandId.World_TownMap))
        {
            ToggleTownMap();
            e.Handled = true;

            return;
        }

        //y — group panel (members tab)
        if (Keybinds.Matches(e, CommandId.World_GroupPanel))
        {
            OpenGroupWindow();
            e.Handled = true;

            return;
        }

        //emote hotkeys: ctrl/alt/ctrl+alt + number row
        if (HandleEmoteHotkey(e))
            return;

        //slot hotkeys: 1-9, 0, -, =
        if (HandleSlotHotkey(e))
            return;

        //shift+up/down scrolls the active chat-style panel (F = chat, shift+F = message history)
        var scrollUp = Keybinds.Matches(e, CommandId.World_ChatScrollUp);

        if (scrollUp || Keybinds.Matches(e, CommandId.World_ChatScrollDown))
        {
            var scrollDelta = scrollUp ? 1 : -1;

            //the new hud's chat box; the classic chat display is hidden with the classic hud
            if (ShowsNewLayout)
            {
                MainHud.ChatBox.Scroll(scrollDelta);
                e.Handled = true;

                return;
            }

            if (WorldHud.ChatDisplay.Visible)
            {
                WorldHud.ChatDisplay.Scroll(scrollDelta);
                e.Handled = true;

                return;
            }

            if (WorldHud.MessageHistory.Visible)
            {
                WorldHud.MessageHistory.Scroll(scrollDelta);
                e.Handled = true;

                return;
            }
        }

        //player movement — arrow keys and zxcv, resolved from the registry (arrow = primary, zxcv = secondary).
        //keydown-driven, not polled: Matches maps the keystroke to a direction and the turn/walk/queue logic
        //below is unchanged. Exact-chord like the other WorldHud commands, so a modifier+key no longer walks.
        Direction? direction =
            Keybinds.Matches(e, CommandId.Move_Up) ? Direction.Up
            : Keybinds.Matches(e, CommandId.Move_Right) ? Direction.Right
            : Keybinds.Matches(e, CommandId.Move_Down) ? Direction.Down
            : Keybinds.Matches(e, CommandId.Move_Left) ? Direction.Left
            : null;

        if (direction.HasValue)
        {
            //any movement intent dismisses the door context menu. a press outside the menu closes it in
            //WorldScreen.Update; this path catches keyboard movement that the open menu does not take (with no text box
            //focused, it takes Up and Down to select a row).
            if (DoorContext.Visible)
                DoorContext.Hide();

            Pathfinding.Clear();
            var player = WorldState.GetPlayerEntity();

            if (player is not null)
            {
                if (player.IsAtRest)
                {
                    //fresh input at idle invalidates any direction queued from a prior walk —
                    //the queue must not override what the user just pressed.
                    QueuedWalkDirection = null;

                    if (player.Direction != direction.Value)
                    {
                        Game.Connection.Turn(direction.Value);
                        player.Direction = direction.Value;
                    } else
                        PredictAndWalk(player, direction.Value);
                } else if (player.AnimState == EntityAnimState.Walking)
                {
                    var totalDuration = Math.Max(1f, player.AnimFrameCount * player.AnimFrameIntervalMs);
                    var progress = player.AnimElapsedMs / totalDuration;

                    if (progress >= WALK_QUEUE_THRESHOLD)
                        QueuedWalkDirection = direction.Value;
                }
            }

            e.Handled = true;
        }
    }

    /// <summary>
    ///     Handles mouse scroll that bubbles up to the root panel (no child consumed it). Forwards to whichever chat-style
    ///     HUD panel is currently visible so the player can scroll chat/system messages from anywhere on screen.
    /// </summary>
    private void OnRootMouseScroll(MouseScrollEvent e)
    {
        if (ShowsNewLayout)
        {
            if (MainHud.ScrollChat(e.Delta))
                e.Handled = true;

            return;
        }

        if (WorldHud.ChatDisplay.Visible)
        {
            WorldHud.ChatDisplay.OnMouseScroll(e);

            return;
        }

        if (WorldHud.MessageHistory.Visible)
            WorldHud.MessageHistory.OnMouseScroll(e);
    }

    /// <summary>
    ///     Handles right-mouse-button presses that bubble up to the root panel. Right-click pathfinding
    ///     fires on press (not release) for snappier response — a held right-click begins moving the
    ///     player immediately instead of waiting for the button to come back up.
    /// </summary>
    private void OnRootMouseDown(MouseDownEvent e)
    {
        if (e.Button != MouseButton.Right)
            return;

        //cast mode consumes right-clicks silently so pathfinding doesn't fire under a targeting cursor
        if (CastingSystem.IsTargeting)
            return;

        if (e.Alt)
        {
            HandleAltRightClick(e.ScreenX, e.ScreenY);
            e.Handled = true;

            return;
        }

        if (e.Shift)
        {
            HandleShiftRightClick(e.ScreenX, e.ScreenY);
            e.Handled = true;

            return;
        }

        //cache the hovered entity for the upcoming doubleclick — the entity can walk between the two clicks, and a path
        //from an earlier click can move the player, so the second click's ScreenToTile can resolve to a different world
        //tile than the entity occupies
        var currentTick = Environment.TickCount;

        if ((currentTick - PendingDoubleClickTick) > DOUBLE_CLICK_CACHE_WINDOW_MS)
            PendingDoubleClickEntityId = null;

        var hoverEntity = GetEntityAtScreen(e.ScreenX, e.ScreenY);

        var isDoubleClickTarget = false;

        if (IsPursuitTarget(hoverEntity, Game.Connection.AislingId))
        {
            PendingDoubleClickEntityId = hoverEntity.Id;
            PendingDoubleClickTick = currentTick;
            isDoubleClickTarget = true;
        }

        //neither press starts a ground path; both prime the same-tile tracker so a right-doubleclick still resolves to
        //follow. Ctrl is a UI modifier (ctrl+left-click opens the aisling context menu). A press on a creature or another
        //aisling is the first half of the retail double right-click that pursues and attacks; retail has no single
        //right-click action on a living object, and a path here walked the player away on each attack attempt.
        if (e.Ctrl || isDoubleClickTarget)
        {
            if (MapFile is not null)
            {
                (var tileX, var tileY) = ScreenToTile(e.ScreenX, e.ScreenY);
                tileX = Math.Clamp(tileX, 0, MapFile.Width - 1);
                tileY = Math.Clamp(tileY, 0, MapFile.Height - 1);
                RightClickTracker.Click(tileX, tileY);
            }
        } else
            HandleWorldRightClick(e.ScreenX, e.ScreenY);

        e.Handled = true;
    }

    /// <summary>
    ///     True when the double right-click pursues <paramref name="entity" />: a creature or another aisling that is
    ///     not hidden. A right-button press on one is the first half of that double click, so the press does not walk.
    ///     A hidden aisling has a hitbox only for spell targets. The player's own sprite is never a target: a quick
    ///     right-click on the tile that the player walks off overlaps that hitbox, and following yourself starts a path
    ///     loop that walks into walls.
    /// </summary>
    internal static bool IsPursuitTarget([NotNullWhen(true)] WorldEntity? entity, uint playerId)
        => entity is { Type: ClientEntityType.Aisling or ClientEntityType.Creature, IsHidden: false }
           && (entity.Id != playerId);

    //the keys of the chat, which is a part of each layout
    private static readonly CommandId[] ChatCommands =
    [
        CommandId.World_ChatFocus,
        CommandId.World_Shout,
        CommandId.World_Whisper,
        CommandId.World_ChatScrollUp,
        CommandId.World_ChatScrollDown
    ];

    //the keys that act on New: the tab keys and the keys of its windows. A window key of a retail layout opens a popup,
    //which / does not hide
    private static readonly CommandId[] NewLayoutCommands =
    [
        ..TabCommands.Where(static tab => MainHudControl.ActsOnTab(tab.Tab, false)).Select(static tab => tab.Base),
        ..TabCommands.Where(static tab => tab.Alt is not null && MainHudControl.ActsOnTab(tab.Tab, true)).Select(static tab => tab.Alt!.Value),
        ..HudWindows.All.Where(static window => window is { Panel: not null, Key: not null }).Select(static window => window.Key!.Value),
        CommandId.World_BoardList,
        CommandId.World_ToggleSocialStatus,
        CommandId.World_GroupPanel,
        CommandId.World_FocusedChat
    ];

    //the keys that act on a retail layout: each tab key selects a tab
    private static readonly CommandId[] RetailLayoutCommands =
    [
        ..TabCommands.Select(static tab => tab.Base),
        ..TabCommands.Where(static tab => tab.Alt is not null).Select(static tab => tab.Alt!.Value)
    ];

    /// <summary>
    ///     True when <paramref name="e" /> is a key of the HUD in <paramref name="layout" />, which shows a hidden HUD and does
    ///     no more (Q1). A key that does not act on the HUD (a step, an assail, a slot of the hotbar, a popup) still works.
    ///     Escape is one of the keys only while no popup is open and no spell waits for a target, because the popup or the
    ///     cancel of the target takes it first.
    /// </summary>
    internal static bool ShowsHiddenHud(KeyDownEvent e, int stackCount, bool targeting, HudLayout layout)
        => ((e.Key == Keys.Escape) && (stackCount == 0) && !targeting)
           || ChatCommands.Any(command => Keybinds.Matches(e, command))
           || (layout == HudLayout.New ? NewLayoutCommands : RetailLayoutCommands).Any(command => Keybinds.Matches(e, command));

    /// <summary>
    ///     True when F1 (help) passes the popup guard: no popup is open, or one of the NPC windows (the classic session or
    ///     the Dialogue window) is the top popup. Any other
    ///     popup on top blocks it.
    /// </summary>
    internal static bool IsHelpAllowed(int stackCount, UIPanel? top, params UIPanel?[] npcWindows)
        => (stackCount == 0) || ((top is not null) && npcWindows.Contains(top));

    /// <summary>
    ///     Handles mouse clicks that bubble up to the root panel (no child element consumed them).
    ///     Contains cast-mode target selection, Ctrl/Alt-click, and left-click world interaction.
    ///     Right-click pathfinding is handled in OnRootMouseDown for faster response.
    /// </summary>
    private void OnRootClick(ClickEvent e)
    {
        if (e.Button != MouseButton.Left)
            return;

        //cast mode — target selection or cancel
        if (CastingSystem.IsTargeting)
        {
            var hoverEntity = GetEntityAtScreen(e.ScreenX, e.ScreenY);

            if (hoverEntity?.Type is ClientEntityType.Aisling or ClientEntityType.Creature)
                CastingSystem.SelectTarget(
                    hoverEntity.Id,
                    hoverEntity.TileX,
                    hoverEntity.TileY,
                    Game.Connection);
            else
                CastingSystem.CancelTargeting();

            e.Handled = true;

            return;
        }

        //ctrl+click — context menu on aisling entities
        if (e.Ctrl)
        {
            HandleCtrlClick(e.ScreenX, e.ScreenY);
            e.Handled = true;

            return;
        }

        //alt+click on self — open self profile
        if (e.Alt)
        {
            var hoverEntity = GetEntityAtScreen(e.ScreenX, e.ScreenY);

            if (hoverEntity is not null && (hoverEntity.Id == Game.Connection.AislingId))
                OpenOwnProfile();
            else
                HandleWorldClick(e.ScreenX, e.ScreenY);

            e.Handled = true;

            return;
        }

        HandleWorldClick(e.ScreenX, e.ScreenY);
        e.Handled = true;
    }

    /// <summary>
    ///     Handles double-click events that bubble up to the root panel.
    ///     Left double-click: interact with entities (pickup ground items, click NPC/aisling).
    ///     Right double-click: follow and assail entity.
    ///     Uses TileClickTracker same-tile guard since the dispatcher only checks same-element (Root),
    ///     not same-tile.
    /// </summary>
    private void OnRootDoubleClick(DoubleClickEvent e)
    {
        if (MapFile is null)
            return;

        var viewport = WorldHud.ViewportBounds;

        if ((e.ScreenX < viewport.X)
            || (e.ScreenX >= (viewport.X + viewport.Width))
            || (e.ScreenY < viewport.Y)
            || (e.ScreenY >= (viewport.Y + viewport.Height)))
            return;

        (var tileX, var tileY) = ScreenToTile(e.ScreenX, e.ScreenY);

        if (e.Button == MouseButton.Left)
        {
            var sameTile = LeftClickTracker.Click(tileX, tileY);

            if (!sameTile)
                return;

            //shift+doubleclick bypasses hitboxes and only picks up ground items
            if (e.Shift)
            {
                var groundItem = WorldState.GetGroundItemAt(tileX, tileY);

                if (groundItem is not null)
                {
                    var firstEmptySlot = WorldState.Inventory.GetFirstEmptySlot();
                    Game.Connection.PickupItem(groundItem.TileX, groundItem.TileY, firstEmptySlot);
                }
            } else
            {
                var entity = GetEntityAtScreen(e.ScreenX, e.ScreenY);

                if (entity is not null && !entity.IsHidden)
                {
                    if (entity.Type == ClientEntityType.GroundItem)
                    {
                        var firstEmptySlot = WorldState.Inventory.GetFirstEmptySlot();
                        Game.Connection.PickupItem(entity.TileX, entity.TileY, firstEmptySlot);
                    } else if (entity.Type != ClientEntityType.Aisling)
                        NpcSteps.ClickEntity(entity.Id);
                    else if (ClientSettings.EnableProfileClick)
                    {
                        if (entity.Id == Game.Connection.AislingId)
                            OpenOwnProfile();
                        else
                            NpcSteps.ClickEntity(entity.Id);
                    }
                } else if (MapRenderer.TryHitTestForeground(MapFile, Camera, e.ScreenX - viewport.X, e.ScreenY - viewport.Y, out var fgX, out var fgY))
                    //retail UX: messageboard signposts open on double-click. Signposts are tile-attached (not broadcast
                    //as entities) so GetEntityAtScreen returns null. Resolve the click to whichever foreground SPRITE it
                    //lands on — a tall board is drawn bottom-aligned and overhangs the tiles above it, which may be
                    //non-passable walls — then send the 7-byte coord click with the floor-aligned flag so retail's
                    //signpost dispatch resolves.
                    Game.Connection.ClickFloorTile(fgX, fgY);
                else if (TileHasForeground(tileX, tileY))
                    //fallback: a direct hit on a foreground tile whose sprite bbox didn't cover the exact click point
                    Game.Connection.ClickFloorTile(tileX, tileY);
            }

            e.Handled = true;
        } else if (e.Button == MouseButton.Right)
        {
            if (!Routes.IsReady)
                return;

            var player = WorldState.GetPlayerEntity();

            if (player is null)
                return;

            tileX = Math.Clamp(tileX, 0, MapFile.Width - 1);
            tileY = Math.Clamp(tileY, 0, MapFile.Height - 1);

            //tracker still updates so any consumers relying on the last-clicked tile stay accurate
            var sameTile = RightClickTracker.Click(tileX, tileY);

            //prefer the entity captured on the first single right-click — the entity, or the player on an earlier path, can
            //have moved by now, and ScreenToTile then resolves to a different world tile
            WorldEntity? entity = null;

            if (PendingDoubleClickEntityId.HasValue
                && ((Environment.TickCount - PendingDoubleClickTick) <= DOUBLE_CLICK_CACHE_WINDOW_MS))
                entity = WorldState.GetEntity(PendingDoubleClickEntityId.Value);

            //fallback to the legacy tile-based lookup only when the cache miss AND the tiles line up
            if (entity is null)
            {
                if (!sameTile)
                {
                    PendingDoubleClickEntityId = null;

                    return;
                }

                entity = WorldState.GetEntityAt(tileX, tileY);
            }

            if (IsPursuitTarget(entity, Game.Connection.AislingId))
                Pathfinding.SetEntityTarget(entity.Id);

            PendingDoubleClickEntityId = null;
            e.Handled = true;
        }
    }

    /// <summary>
    ///     Tracks the cursor position during a drag so the ghost icon follows the mouse.
    ///     Fires on every DragMove that bubbles to root (i.e. any DragMove not consumed by a child).
    /// </summary>
    private void OnRootDragMove(DragMoveEvent e)
    {
        var dragging = GetDraggingPanel();

        dragging?.UpdateDragPosition(e.ScreenX, e.ScreenY);
    }


    /// <summary>
    ///     Handles drag-drop events that bubble up to the root panel.
    ///     If the drop was not consumed by a PanelSlot (slot swap), it means the user dropped
    ///     into the world viewport or onto a non-slot UI element — fire OnSlotDroppedOutside.
    /// </summary>
    private void OnRootDragDrop(DragDropEvent e)
    {
        //the verdict is for this drop only, so each way out resets it
        CurrentRootDrop = e;

        try
        {
            e.Handled = HandleRootDrop(e);
        } finally
        {
            CurrentRootDrop = null;
        }
    }

    //the drop of a payload that the root handles; false for a payload that it does not
    private bool HandleRootDrop(DragDropEvent e)
    {
        switch (RootDropOf(e.Payload))
        {
            //a spell from the Abilities window, dropped on an aisling or a creature, is cast at it, as retail does
            case RootDrop.Spell:
                HandleSpellSlotDropped(((AbilityDragPayload)e.Payload!).Slot, e.ScreenX, e.ScreenY);

                break;

            //an item from the Inventory window goes where an item from the classic inventory goes
            case RootDrop.Item:
                HandleInventoryDropInViewport(((ItemDragPayload)e.Payload!).Slot, e.ScreenX, e.ScreenY);

                break;

            //the gold bag of the Inventory window is the gold bag of the classic inventory, slot 0
            case RootDrop.Gold:
                HandleInventoryDropInViewport(0, e.ScreenX, e.ScreenY);

                break;

            case RootDrop.ClassicSlot when ((SlotDragPayload)e.Payload!).Source.Parent is PanelBase { IsDragging: true } panel:
                panel.CompleteDragOutside(e.ScreenX, e.ScreenY);

                break;

            case RootDrop.Ends:
                break;

            default:
                return false;
        }

        return true;
    }

    /// <summary>What a drop that reaches the root does with its payload.</summary>
    internal enum RootDrop
    {
        /// <summary>Nothing: the drop passes on.</summary>
        None,

        /// <summary>
        ///     The drag ends with no action: a skill of the Abilities window, an item of the Equipment window, a hotbar slot, or
        ///     an item of the Vault window.
        /// </summary>
        Ends,

        /// <summary>A spell of the Abilities window, cast at the aisling or the creature under the pointer.</summary>
        Spell,

        /// <summary>An item of the Inventory window, dropped as from the classic inventory.</summary>
        Item,

        /// <summary>The gold bag of the Inventory window: the gold prompt, as from the classic gold bag.</summary>
        Gold,

        /// <summary>A slot of a classic panel, dropped outside its panel.</summary>
        ClassicSlot
    }

    internal static RootDrop RootDropOf(object? payload)
        => payload switch
        {
            AbilityDragPayload { IsSpell: true } => RootDrop.Spell,
            AbilityDragPayload                   => RootDrop.Ends,
            ItemDragPayload                      => RootDrop.Item,
            GoldDragPayload                      => RootDrop.Gold,
            EquipmentDragPayload                 => RootDrop.Ends,
            HotbarDragPayload                    => RootDrop.Ends,
            StockDragPayload                     => RootDrop.Ends,
            SlotDragPayload                      => RootDrop.ClassicSlot,
            _                                    => RootDrop.None
        };

    #endregion

    #region Click Handling
    /// <summary>
    ///     Converts screen mouse coordinates to tile coordinates, accounting for the HUD viewport offset. The world is
    ///     rendered with a translation matrix for the viewport origin, so mouse coords must be adjusted to match.
    /// </summary>
    private WorldEntity? GetEntityAtScreen(int mouseX, int mouseY)
    {
        if (MapFile is null)
            return null;

        //hitbox rects are stored in viewport-relative coords (the world spriteBatch applies a
        //viewport-origin translation at draw time), so mouse coords must be rebased to match.
        var viewport = WorldHud.ViewportBounds;
        var viewportMouseX = mouseX - viewport.X;
        var viewportMouseY = mouseY - viewport.Y;

        //iterate hitboxes back-to-front (last drawn = closest to camera = highest priority)
        for (var i = EntityHitBoxes.Count - 1; i >= 0; i--)
        {
            var hitbox = EntityHitBoxes[i];

            if (hitbox.ScreenRect.Contains(viewportMouseX, viewportMouseY))
                return WorldState.GetEntity(hitbox.EntityId);
        }

        //fallback: tile-based lookup for ground items
        (var tileX, var tileY) = ScreenToTile(mouseX, mouseY);

        return WorldState.GetGroundItemAt(tileX, tileY);
    }

    private (int TileX, int TileY) ScreenToTile(int mouseX, int mouseY)
    {
        var viewport = WorldHud.ViewportBounds;
        var worldPos = Camera.ScreenToWorld(new Vector2(mouseX - viewport.X, mouseY - viewport.Y));
        var tile = Camera.WorldToTile(worldPos.X, worldPos.Y, MapFile!.Height);

        return (tile.X, tile.Y);
    }

    //the virtual point at the centre of a tile, which ScreenToTile gives back as the same tile, and whether the point is
    //in the map viewport; null with no map. The test driver clicks a tile through it
    internal (Point Point, bool InViewport)? TileToScreen(int tileX, int tileY)
    {
        if (MapFile is null)
            return null;

        var viewport = WorldHud.ViewportBounds;
        var centre = Camera.TileCentreToScreen(tileX, tileY, MapFile.Height);
        var point = new Point(viewport.X + (int)MathF.Floor(centre.X), viewport.Y + (int)MathF.Floor(centre.Y));

        return (point, viewport.Contains(point));
    }

    private void TryPickupItem()
    {
        var player = WorldState.GetPlayerEntity();

        if (player is null)
            return;

        var slot = WorldState.Inventory.GetFirstEmptySlot();

        if (slot == 0)
            return;

        //first try the player's own tile
        if (WorldState.HasGroundItemAt(player.TileX, player.TileY))
        {
            Game.Connection.PickupItem(player.TileX, player.TileY, slot);

            return;
        }

        //then try the tile in front (direction the player is facing)
        (var dx, var dy) = player.Direction.ToTileOffset();
        var frontX = player.TileX + dx;
        var frontY = player.TileY + dy;

        if (WorldState.HasGroundItemAt(frontX, frontY))
            Game.Connection.PickupItem(frontX, frontY, slot);
    }

    private void HandleWorldClick(int mouseX, int mouseY)
    {
        if (MapFile is null)
            return;

        var viewport = WorldHud.ViewportBounds;

        if ((mouseX < viewport.X)
            || (mouseX >= (viewport.X + viewport.Width))
            || (mouseY < viewport.Y)
            || (mouseY >= (viewport.Y + viewport.Height)))
            return;

        (var tileX, var tileY) = ScreenToTile(mouseX, mouseY);

        //track tile for same-tile guard used by onrootdoubleclick
        LeftClickTracker.Click(tileX, tileY);

        //check group box text overlays first — they sit above entity hitboxes.
        //rects are viewport-relative, rebase mouse coords to match.
        var groupBoxViewport = WorldHud.ViewportBounds;
        var groupBoxHit = Overlays.GetGroupBoxAtScreen(mouseX - groupBoxViewport.X, mouseY - groupBoxViewport.Y);

        if (groupBoxHit.HasValue)
        {
            (_, var entityName) = groupBoxHit.Value;

            AskForGroupBox(entityName);

            return;
        }

        //single click: check for entity at hitbox first, then tile interaction
        var entity = GetEntityAtScreen(mouseX, mouseY);

        if (entity?.Type is ClientEntityType.Creature)
            NpcSteps.ClickEntity(entity.Id);
        else if (TileHasForeground(tileX, tileY))
            ClickForegroundTile(tileX, tileY);
    }

    /// <summary>
    ///     Routes a foreground-tile click to the appropriate send path. Door tiles send the above-tile
    ///     anchor flag via <see cref="ConnectionManager.ClickDoor" />; non-door foreground (signposts,
    ///     anything else) sends the floor-aligned flag via <see cref="ConnectionManager.ClickTile" />.
    /// </summary>
    private void ClickForegroundTile(int tileX, int tileY)
    {
        if (MapFile is null)
            return;

        var tile = MapFile.Tiles[tileX, tileY];

        if (DoorTable.IsDoorTile(tile.LeftForeground) || DoorTable.IsDoorTile(tile.RightForeground))
            Game.Connection.ClickDoor(tileX, tileY);
        else
            Game.Connection.ClickTile(tileX, tileY);
    }

    private void HandleCtrlClick(int mouseX, int mouseY)
    {
        if (MapFile is null)
            return;

        var viewport = WorldHud.ViewportBounds;

        if ((mouseX < viewport.X)
            || (mouseX >= (viewport.X + viewport.Width))
            || (mouseY < viewport.Y)
            || (mouseY >= (viewport.Y + viewport.Height)))
            return;

        var entity = GetEntityAtScreen(mouseX, mouseY);

        if (entity is null)
            return;

        if ((entity.Type == ClientEntityType.Aisling) && (entity.Id != Game.Connection.AislingId))
            ShowPlayerMenu(PlayerTarget(entity.Name, entity.Id), mouseX, mouseY);
    }

    //the player's social status, from the classic picker or the Community window: the server, the status book, both huds
    //and both pickers show it
    private void SetSocialStatus(SocialStatus status)
    {
        Game.Connection.SendSocialStatus(status);
        WorldState.SocialStatus = status;
        SocialStatusPicker.SetCurrent(status);
        CommunityWindow.ShowStatus(status);
        StatusBook.SetEmoticonState((byte)status, UiComponentRepository.GetSocialStatusName(status));
        UpdateHuds(HudOps.SetEmoteStatus, status);
    }

    private void HandleWorldRightClick(int mouseX, int mouseY)
    {
        if (MapFile is null || !Routes.IsReady)
            return;

        var viewport = WorldHud.ViewportBounds;

        if ((mouseX < viewport.X)
            || (mouseX >= (viewport.X + viewport.Width))
            || (mouseY < viewport.Y)
            || (mouseY >= (viewport.Y + viewport.Height)))
            return;

        var player = WorldState.GetPlayerEntity();

        if (player is null)
            return;

        (var tileX, var tileY) = ScreenToTile(mouseX, mouseY);

        //clamp to map bounds
        tileX = Math.Clamp(tileX, 0, MapFile.Width - 1);
        tileY = Math.Clamp(tileY, 0, MapFile.Height - 1);

        //track tile for same-tile guard used by onrootdoubleclick
        RightClickTracker.Click(tileX, tileY);

        //don't pathfind to current position
        if ((tileX == player.TileX) && (tileY == player.TileY))
        {
            Pathfinding.Clear();

            return;
        }

        //reject right-clicks onto walls so we don't auto-walk into them. open doors pass this filter because
        //IsTileWallBlocked consults DoorTable. gms walk through walls so skip the filter for them.
        if (!IsGameMaster && IsTileWallBlocked(tileX, tileY))
            return;

        //single right-click — pathfind to ground tile
        Pathfinding.Clear();
        PathfindToTile(player, tileX, tileY);
    }

    //alt+right-click door context radius — tile-diamond center must be within this many screen pixels
    //of the cursor to appear in the menu. DoorContextMenu caps entries at MAX_ENTRIES (3) after sort.
    private const int DOOR_CONTEXT_RADIUS_PX = 40;
    private const int DOOR_CONTEXT_RADIUS_SQ = DOOR_CONTEXT_RADIUS_PX * DOOR_CONTEXT_RADIUS_PX;

    //5x5 tile scan (±2) covers a 40px radius at default zoom with margin; zoom 2x would still be safe
    //because 40px / (HALF_TILE_HEIGHT * 2) ≈ 1.4 tiles max.
    private const int DOOR_SCAN_RADIUS_TILES = 2;

    /// <summary>
    ///     Alt+right-click: scan a 5x5 tile region around the cursor for doors whose tile-diamond center is within
    ///     <see cref="DOOR_CONTEXT_RADIUS_PX" /> screen pixels, and if any are found show <see cref="DoorContext" />
    ///     listing them. Each entry's callback issues a normal ClickTile packet — the server toggles the door and
    ///     echoes a 0x32 Door update back, exactly as if the player had left-clicked the door tile directly.
    /// </summary>
    private void HandleAltRightClick(int mouseX, int mouseY)
    {
        if (MapFile is null)
            return;

        var viewport = WorldHud.ViewportBounds;

        if ((mouseX < viewport.X)
            || (mouseX >= (viewport.X + viewport.Width))
            || (mouseY < viewport.Y)
            || (mouseY >= (viewport.Y + viewport.Height)))
            return;

        var entries = FindNearbyDoors(mouseX, mouseY);

        if (entries.Count == 0)
            return;

        DoorContext.Show(mouseX, mouseY, entries);
    }

    private List<(string Label, Action Callback)> FindNearbyDoors(int mouseX, int mouseY)
    {
        var results = new List<DoorProximityDedup.DoorHit<(string Label, Action Callback)>>();

        if (MapFile is null)
            return [];

        (var cursorTileX, var cursorTileY) = ScreenToTile(mouseX, mouseY);
        var viewport = WorldHud.ViewportBounds;

        for (var dy = -DOOR_SCAN_RADIUS_TILES; dy <= DOOR_SCAN_RADIUS_TILES; dy++)
            for (var dx = -DOOR_SCAN_RADIUS_TILES; dx <= DOOR_SCAN_RADIUS_TILES; dx++)
            {
                var tx = cursorTileX + dx;
                var ty = cursorTileY + dy;

                if ((tx < 0) || (ty < 0) || (tx >= MapFile.Width) || (ty >= MapFile.Height))
                    continue;

                var tile = MapFile.Tiles[tx, ty];
                var lfg = tile.LeftForeground;
                var rfg = tile.RightForeground;

                //DoorTable flags any tile whose foreground is a known door sprite — either side of a pair.
                //Used only to decide whether THIS tile is a door; the Open/Close label comes from the
                //server's state below (Doors), because DoorTable has some pairs
                //with their (closed, open) columns reversed relative to reality.
                var isDoorTile = DoorTable.GetOpenTileId(lfg).HasValue
                                 || DoorTable.GetOpenTileId(rfg).HasValue
                                 || DoorTable.GetClosedTileId(lfg).HasValue
                                 || DoorTable.GetClosedTileId(rfg).HasValue;

                if (!isDoorTile)
                    continue;

                //tile image is 56x27 with diamond centered at (HALF_TILE_WIDTH, HALF_TILE_HEIGHT) relative to top-left
                var tileWorld = Camera.TileToWorld(tx, ty, MapFile.Height)
                                + new Vector2(DaLibConstants.HALF_TILE_WIDTH, DaLibConstants.HALF_TILE_HEIGHT);
                var tileScreen = Camera.WorldToScreen(tileWorld);
                var screenX = tileScreen.X + viewport.X;
                var screenY = tileScreen.Y + viewport.Y;

                var dpx = mouseX - screenX;
                var dpy = mouseY - screenY;
                var distSq = (int)((dpx * dpx) + (dpy * dpy));

                if (distSq > DOOR_CONTEXT_RADIUS_SQ)
                    continue;

                //prefer the server-authoritative state; fall back to the table's best guess only if the
                //server hasn't told us about this door yet (cache gets populated on map-load door blast).
                string label;

                if (Doors.TryGetClosed(tx, ty, out var knownClosed))
                    label = knownClosed ? "Open Door" : "Close Door";
                else
                {
                    var isClosedByTable = DoorTable.GetOpenTileId(lfg).HasValue || DoorTable.GetOpenTileId(rfg).HasValue;
                    label = isClosedByTable ? "Open Door" : "Close Door";
                }

                var doorX = tx;
                var doorY = ty;

                Action callback = () => Game.Connection.ClickDoor(doorX, doorY);

                results.Add(new DoorProximityDedup.DoorHit<(string, Action)>(distSq, tx, ty, (label, callback)));
            }

        results.Sort(static (a, b) => a.DistanceSq.CompareTo(b.DistanceSq));

        //collapse multi-tile doors: a 2/3/4-tile door registers each panel separately, but should
        //appear as one menu entry. see DoorProximityDedup for the 4-neighbor adjacency rule.
        var deduped = DoorProximityDedup.CollapseAdjacent(results);

        var limit = Math.Min(deduped.Count, DoorContextMenu.MAX_ENTRIES);
        var final = new List<(string Label, Action Callback)>(limit);

        for (var i = 0; i < limit; i++)
            final.Add(deduped[i].Payload);

        return final;
    }

    /// <summary>
    ///     Shift+right-click: cancel pathfinding/auto-assailing, and if idle, turn toward the clicked tile.
    /// </summary>
    private void HandleShiftRightClick(int mouseX, int mouseY)
    {
        Pathfinding.Clear();

        if (MapFile is null)
            return;

        var player = WorldState.GetPlayerEntity();

        if (player is null || !player.IsAtRest)
            return;

        var viewport = WorldHud.ViewportBounds;

        if ((mouseX < viewport.X)
            || (mouseX >= (viewport.X + viewport.Width))
            || (mouseY < viewport.Y)
            || (mouseY >= (viewport.Y + viewport.Height)))
            return;

        (var tileX, var tileY) = ScreenToTile(mouseX, mouseY);

        tileX = Math.Clamp(tileX, 0, MapFile.Width - 1);
        tileY = Math.Clamp(tileY, 0, MapFile.Height - 1);

        if ((tileX == player.TileX) && (tileY == player.TileY))
            return;

        var dx = tileX - player.TileX;
        var dy = tileY - player.TileY;

        var direction = Math.Abs(dx) >= Math.Abs(dy)
            ? dx > 0 ? Direction.Right : Direction.Left
            : dy > 0 ? Direction.Down : Direction.Up;

        Face(player, direction);
    }

    private void Face(WorldEntity player, Direction direction)
    {
        if (player.Direction == direction)
            return;

        Game.Connection.Turn(direction);
        player.Direction = direction;
    }

    private void PathfindToTile(WorldEntity player, int tileX, int tileY)
    {
        if (MapFile is null || Routes.Search is not { } search)
            return;

        Pathfinding.Path = Pathfinder.FindPathToTile(
            search,
            player.TileX,
            player.TileY,
            tileX,
            tileY,
            MapFile.Width,
            MapFile.Height,
            GetPathfindingBlockedPoints(),
            IsGameMaster);
    }

    //the world of PathWalker: the screen's map, its step check and its connection; PathWalker runs only while the
    //player shows and is at rest
    private sealed class ScreenPathWorld(WorldScreen screen) : IPathWorld
    {
        private static WorldEntity Player => WorldState.GetPlayerEntity()!;

        public (int X, int Y) PlayerTile => (Player.TileX, Player.TileY);

        public bool CannotLeaveTile => screen.CannotLeaveTile(Player);

        public bool IsStepPassable(int x, int y) => screen.IsGameMaster || screen.IsTilePassable(x, y);

        public Stack<IPoint>? FindRouteToTarget(int targetX, int targetY, IReadOnlyCollection<(int X, int Y)> avoid)
        {
            if (screen.MapFile is not { } map || screen.Routes.Search is not { } search)
                return null;

            var blocked = screen.GetPathfindingBlockedPoints();

            foreach (var (x, y) in avoid)
                blocked.Add(new Chaos.Geometry.Point(x, y));

            return Pathfinder.FindPathToEntity(
                search,
                Player.TileX,
                Player.TileY,
                targetX,
                targetY,
                map.Width,
                map.Height,
                blocked,
                screen.IsGameMaster,
                IsStepPassable,
                out _);
        }

        public void Face(Direction direction) => screen.Face(Player, direction);

        public bool TryWalk(Direction direction) => screen.PredictAndWalk(Player, direction);

        public void Assail() => screen.Game.Connection.Spacebar();
    }
    #endregion

    //the number of the last test toast
    private int TestToastCount;

    //debug-only (overlay + Ctrl+T): a test toast. Each second one has an icon and a text that is too long for two lines,
    //and a click on a test toast writes a line to the System tab
    private void ShowTestToast()
    {
        var number = ++TestToastCount;
        var full = (number % 2) == 0;
        var text = full
            ? $"Test toast {number}: a longer notice, which wraps onto a second line and ends in an ellipsis when it does not fit"
            : $"Test toast {number}";

        ShowToast(
            new Toast(
                text,
                Source: "debug",
                Open: () => WorldState.Chat.Add(ChatChannel.System, $"Test toast {number} opened.", TextColors.System),
                IconRole: full ? ThemeRoles.StatusAwake : null));
    }

    //debug-only (overlay + Ctrl+P): a puzzle with a test image and eight options, so the list scrolls. An open dialogue
    //closes first, as its Close does. The answer goes to the debug log (WireDialogueWindow)
    private void ShowTestPuzzle()
    {
        //only a dialogue that shows closes; a dialogue whose list another NPC window took stays with that window
        if (NpcSession.Visible || DialogueWindow.Visible || NpcGold.Visible)
        {
            HideNpcDialogue();
            CloseNpcDialogue();
        }

        DialogueWindow.ShowPuzzle(
            new DialoguePuzzle(
                "Test Puzzle",
                "Eight stones lie before the altar. Which stone opens the door? Select an option, then OK.",
                [..Enumerable.Range(1, 8).Select(number => $"Stone {number}")]),
            TestPuzzleImage(),
            ownsImage: true);
    }

    //a checker pattern, the size of the puzzle's image area
    private Texture2D TestPuzzleImage()
    {
        const int WIDTH = 294;
        const int HEIGHT = DialogueWindowControl.PUZZLE_IMAGE_H;

        var pixels = new Color[WIDTH * HEIGHT];
        ImageUtil.FillCheckerPatternRect(pixels, WIDTH, HEIGHT, 16, new Color(60, 70, 110), new Color(90, 100, 140));

        var texture = new Texture2D(Device, WIDTH, HEIGHT);
        texture.SetData(pixels);

        return texture;
    }

    //debug-only (overlay + Ctrl+B): a book of three pages; the second page is long, so it scrolls
    private void ShowTestBook()
        => TextPopup.ShowBook(
            "Test Book",
            [
                "The first page of the test book. Use > or the Right key to turn the page.",
                string.Join("\n\n", Enumerable.Range(1, 12).Select(line => $"Line {line} of the second page, which is longer than the page and scrolls.")),
                "The last page. > is disabled here, and < turns back."
            ]);

    /// <summary>
    ///     Debug-only (overlay + Ctrl+M): shows the markdown notice with <c>markdown-test.md</c> from the app base
    ///     directory when present, otherwise a built-in sample exercising every supported construct.
    /// </summary>
    private void ShowMarkdownTestNotice()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "markdown-test.md");

        var markdown = File.Exists(path)
            ? File.ReadAllText(path)
            : """
              # Notice Test

              This is the **built-in** markdown sample — drop a *markdown-test.md* next to the
              binary to show your own content instead.

              ## Formatting

              Inline `code spans`, **bold**, *italic*, and ***both***.

              ---

              ### Lists

              - unordered item
              - another item
                - nested item

              1. ordered item
              2. second item

              ```
              fenced code block — rendered verbatim, **no markdown** inside
              ```
              """;

        MarkdownNotice.Show(markdown);
    }
}
