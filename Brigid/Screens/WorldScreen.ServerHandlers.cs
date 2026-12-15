#region
using Brigid.Collections;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Controls.World.Popups.Boards;
using Brigid.Controls.World.Popups.Dialog;
using Brigid.Data;
using Brigid.Data.AssetPacks;
using Brigid.Data.Repositories;
using Brigid.Data.Utilities;
using Brigid.Extensions;
using Brigid.Models;
using Brigid.Networking;
using Brigid.Networking.Definitions;
using Brigid.Rendering.Models;
using Brigid.Systems;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using Chaos.Extensions.Common;
using Chaos.Geometry.Abstractions.Definitions;
using DALib.Drawing;
using DALib.Networking.Packets.Server;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Screens;

public sealed partial class WorldScreen
{
    #region Server Event Handlers
    //--- entity display / removal ---

    private void HandleDisplayAisling(DisplayUserPacket args)
    {
        //update player name in hud when the player's own aisling is displayed.
        //a hidden aisling (Hide/invisibility) is broadcast with a blank name so no floating name tag renders
        //over the invisible sprite — but that blank must NOT reach the persistent HUD "ID" box (which shows who
        //you are, not your on-map visibility). Guard on a non-empty name so hide/unhide never clears it; the
        //on-map tag still hides correctly via entity.Name in AddOrUpdateAisling.
        if (args.Id == Game.Connection.AislingId && !string.IsNullOrEmpty(args.Name))
        {
            WorldState.PlayerName = args.Name;
            WorldState.SelfProfile.SetName(args.Name);
            UpdateHuds(HudOps.SetPlayerName, args.Name);
            UpdateHuds(HudOps.SetServerName, Game.Connection.ServerName);
            var serverKey = ServerProfileKey.Resolve(GlobalSettings.LobbyHost, Game.Connection.ServerName);
            var importLegacy = ClientSettings.LegacyCharacterImport == ClientSettings.MigrationImport;
            DataContext.LocalPlayerSettings.Initialize(args.Name, serverKey, $"{GlobalSettings.LobbyHost} {Game.Connection.ServerName}", importLegacy);
            SocialFiles.Load();
            LoadPlayerMacros();
            MainHud.ConvertsExperiencePastCap = OnHybrasyl;
            LoadPlayerExperience();
            LoadPersonalViewPins();
            LoadHotbar();
            WorldState.ReloadChants();
            LoadOwnProfile(args.Name);
            Recorder.StopIfNotIn(DataContext.LocalPlayerSettings.CharacterFolder);
            DiaryWindow.UseDiary(DataContext.LocalPlayerSettings.CharacterFolder, args.Name);

            //the class — and so the SClass ability metadata behind the castable popup's Details tab — is only
            //revealed by a self-profile reply. Ask for one unsolicited (SelfProfileRequested stays false, so the
            //handler populates state without opening the status book), but only until we have it: this runs on
            //every map change, and a self-profile reply rebuilds group and paperdoll state as a side effect.
            if (WorldState.AbilityMetadata is null)
                Game.Connection.RequestSelfProfile();
        }

        //check for idle animation ("04") frames on this aisling's body
        var entity = WorldState.GetEntity(args.Id);

        if (entity?.Appearance is { } appearance)
        {
            entity.IdleAnimFrameCount = Game.AislingRenderer.GetIdleAnimFrameCount(in appearance);

            //start idle cycling if entity is currently idle
            if (entity.AnimState == EntityAnimState.Idle)
                AnimationSystem.ResetToIdle(entity);

            //keep the profile paperdolls in sync with the aisling's live appearance: armor swaps arrive as a
            //DisplayAisling (0x33) that overwrites entity.Appearance, not as a Self/Other Profile packet. Refreshing
            //here — where the appearance is freshly rebuilt — mirrors how the world avatar re-renders every frame from
            //entity.Appearance. (Doing this on Equipment.SlotChanged would race the 0x37 that precedes the 0x33.)
            //Self and other profiles each no-op unless they are the one currently showing this id.
            if (args.Id == Game.Connection.AislingId)
            {
                StatusBook.SetPaperdoll(Game.AislingRenderer, in appearance);
                MainHud.SetPlayerAppearance(Game.AislingRenderer, in appearance);
                EquipmentWindow.SetModel(Game.AislingRenderer.RenderSouthIdle(in appearance));
            } else
            {
                OtherProfile.RefreshPaperdoll(args.Id, Game.AislingRenderer, in appearance);

                //the figure of the Inspect window, while it shows that aisling; a new profile renders it again at the open
                if ((InspectWindow.Profile?.EntityId == args.Id) && MainHud.Windows.PanelFor(HudWindows.Inspect).Visible)
                    InspectWindow.SetModel(Game.AislingRenderer.RenderSouthIdle(in appearance));
            }
        } else if (args.Id == Game.Connection.AislingId)
        {
            MainHud.ClearPlayerAppearance();
            EquipmentWindow.SetModel(null);
        }
    }

    private void HandleRemoveEntity(uint id)
    {
        //capture creature sprite for death dissolve before removing from worldstate
        var entity = WorldState.GetEntity(id);

        if (entity is { Type: ClientEntityType.Creature })
            CreateDyingEffect(entity);
        else if (entity is { Type: ClientEntityType.Aisling, Name: { Length: > 0 } name })
            WorldState.Group.ClearHealth(name);

        //clean up aisling composited texture cache
        Game.AislingRenderer.RemoveCachedEntity(id);

        //clean up all overlay caches (name tag, chat bubble, health bar, chant)
        Overlays.RemoveEntity(id);

        //clean up cached debug label texture
        DebugRenderer.RemoveEntity(id);

        //remove entity from worldstate (chaosgame skips removal when worldscreen is active)
        WorldState.RemoveEntity(id);
    }

    private void CreateDyingEffect(WorldEntity entity)
    {
        var creatureRenderer = Game.CreatureRenderer;
        var animInfo = creatureRenderer.GetAnimInfo(entity.SpriteId);

        if (animInfo is null)
            return;

        var info = animInfo.Value;
        (var frameIndex, var flip) = AnimationSystem.GetCreatureFrame(entity, in info);

        if (creatureRenderer.GetFrame(entity.SpriteId, frameIndex) is not { Texture: { } texture } frame)
            return;

        var dyingEffect = new EntityRemovalAnimation(
            Device,
            texture,
            entity.TileX,
            entity.TileY,
            frame.CenterX,
            frame.CenterY,
            frame.Left,
            frame.Top,
            flip);

        WorldState.DyingEffects.Add(dyingEffect);
    }

    //--- movement ---

    /// <summary>
    ///     Client-side prediction: sends Walk packet and immediately starts the walk animation locally without waiting for
    ///     server confirmation. The server response reconciles position if needed.
    /// </summary>
    private void PredictAndWalk(WorldEntity player, Direction direction)
    {
        //bounds check — don't walk off the map edge
        (var dx, var dy) = direction.ToTileOffset();
        var newX = player.TileX + dx;
        var newY = player.TileY + dy;

        if (MapFile is null || (newX < 0) || (newY < 0) || (newX >= MapFile.Width) || (newY >= MapFile.Height))
            return;

        //swimming gate — retail behavior, off by default, toggled via GlobalSettings.RequireSwimmingSkill
        if (GlobalSettings.RequireSwimmingSkill
            && player.IsOnSwimmingTile
            && !IsGameMaster
            && !WorldState.SkillBook.HasSkillByName("swimming"))
        {
            WorldState.Chat.Add(ChatChannel.System, "You need to learn how to swim.", TextColors.System);

            return;
        }

        //collision check — gm bypasses all collision
        if (!IsGameMaster && !IsTilePassable(newX, newY))
            return;

        Game.Connection.Walk(direction);

        //one more ack outstanding from the server
        InFlightWalkAcks++;

        //predict position locally
        player.TileX = newX;
        player.TileY = newY;
        WorldState.MarkSortDirty();

        var walkFrames = player.IsRenderedAsCreatureSprite
            ? Game.CreatureRenderer.GetWalkFrameCount(player.SpriteId)
            : null;

        AnimationSystem.StartWalk(
            player,
            direction,
            player.IsRenderedAsCreatureSprite,
            true,
            walkFrames);
        UpdateHuds(HudOps.SetCoords, player.TileX, player.TileY);
    }

    private void HandleClientWalkResponse(Direction direction, int oldX, int oldY)
    {
        var player = WorldState.GetPlayerEntity();

        if (player is null)
            return;

        //if any predicted walk is still un-acked, this packet is the FIFO ack for one of them.
        //treat it as a silent confirmation: the predicted state already reflects the move,
        //and any later Location packet will override if there was a true divergence.
        if (InFlightWalkAcks > 0)
        {
            InFlightWalkAcks--;

            return;
        }

        //no prediction in flight — this is a genuine server-initiated walk (push tile, knockback,
        //admin teleport). snap to the server's source position and animate the walk to the destination.
        QueuedWalkDirection = null;

        (var dx, var dy) = direction.ToTileOffset();
        var serverX = oldX + dx;
        var serverY = oldY + dy;

        player.TileX = serverX;
        player.TileY = serverY;
        WorldState.MarkSortDirty();

        var walkFrames = player.IsRenderedAsCreatureSprite
            ? Game.CreatureRenderer.GetWalkFrameCount(player.SpriteId)
            : null;

        AnimationSystem.StartWalk(
            player,
            direction,
            player.IsRenderedAsCreatureSprite,
            true,
            walkFrames);

        UpdateHuds(HudOps.SetCoords, serverX, serverY);
        Pathfinding.Clear();
    }

    //--- attributes ---

    //--- chat / messages ---

    private void HandleDisplayPublicMessage(PublicMessagePacket args)
    {
        var messageType = (PublicMessageType)args.Type;
        var entityExists = WorldState.GetEntity(args.SourceId) is not null;

        if (messageType == PublicMessageType.Chant)
        {
            if (entityExists)
                Overlays.AddChantOverlay(args.SourceId, args.Message);

            return;
        }

        var entity = WorldState.GetEntity(args.SourceId);
        var isNpc = entity is not null && entity.Type is not ClientEntityType.Aisling;

        //an ignored Aisling's say or shout does not show, in the chat or over the aisling (BRIG-154)
        if (!isNpc && IsIgnoredSpeaker(WorldState.Social, entity?.Name, args.Message, messageType == PublicMessageType.Shout))
            return;

        var color = messageType switch
        {
            PublicMessageType.Shout => TextColors.Shout,
            _                       => LegendColors.White
        };

        if (!isNpc || ClientSettings.RecordNpcChat)
            WorldState.Chat.Add(PublicChannelOf(messageType, isNpc), args.Message, color);

        if (entity is null)
            return;

        var isShout = messageType == PublicMessageType.Shout;
        Overlays.AddChatBubble(args.SourceId, args.Message, isShout);
    }

    /// <summary>The channel of a public message: a shout, the speech of a creature or a merchant, else a say.</summary>
    internal static ChatChannel PublicChannelOf(PublicMessageType type, bool isNpc)
        => type == PublicMessageType.Shout ? ChatChannel.Shout
            : isNpc ? ChatChannel.Npc
            : ChatChannel.Say;

    /// <summary>
    ///     The chat channel of a server message, or null for a type that the chat log does not hold (a window, the
    ///     persistent message, the user options). A group message that is a line of Hybrasyl's combat log is
    ///     <see cref="ChatChannel.Combat" />. Every other type, also an unknown one, is a system notice.
    /// </summary>
    internal static ChatChannel? ServerChannelOf(ServerMessageType type, string text)
        => type switch
        {
            ServerMessageType.Whisper   => ChatChannel.Whisper,
            ServerMessageType.GroupChat => CombatLog.IsCombatLine(text) ? ChatChannel.Combat : ChatChannel.Group,
            ServerMessageType.GuildChat => ChatChannel.Guild,
            ServerMessageType.PersistentMessage
                or ServerMessageType.ScrollWindow
                or ServerMessageType.NonScrollWindow
                or ServerMessageType.WoodenBoard
                or ServerMessageType.UserOptions
                or ServerMessageType.ClosePopup => null,
            _ => ChatChannel.System
        };

    /// <summary>True for the server message types that the system message pane of the viewport also shows.</summary>
    internal static bool ShowsInSystemPane(ServerMessageType type)
        => type is ServerMessageType.Whisper or ServerMessageType.GroupChat or ServerMessageType.GuildChat
            or ServerMessageType.ActiveMessage;

    private static Color ServerMessageColor(ChatChannel channel)
        => channel switch
        {
            ChatChannel.Whisper                      => TextColors.Whisper,
            ChatChannel.Group or ChatChannel.Combat => TextColors.GroupChat,
            ChatChannel.Guild                        => TextColors.GuildChat,
            _                                        => TextColors.System
        };

    private void HandleServerMessage(SystemMessagePacket args)
    {
        //Hybrasyl extension value — not part of the retail block DALib names or the switch below models
        if (args.MessageType == HybrasylMessageType.MarkdownNotice)
        {
            MarkdownNotice.Show(args.Message);

            return;
        }

        var type = (ServerMessageType)(byte)args.MessageType;

        if (ServerChannelOf(type, args.Message) is { } channel)
        {
            //an ignored Aisling's whisper does not show (BRIG-154); a retail server also blocks it on the ignore packet
            if ((channel == ChatChannel.Whisper) && IsIgnoredWhisper(WorldState.Social, args.Message))
                return;

            var color = ServerMessageColor(channel);
            WorldState.Chat.Add(channel, args.Message, color);

            //the server tells the other members of a join or a leave only by a text, so the client asks for the self
            //profile on any HUD: the unit frames follow the group (BRIG-200), and a request to group checks the members
            if ((channel == ChatChannel.System) && GroupState.IsGroupNotice(args.Message))
                RefreshGroup();

            //the pane draws an active message in its own default colour
            //the new hud hides the pane; its tabs hold these messages
            if (ShowsInSystemPane(type) && SystemMessagePane.Visible)
                SystemMessagePane.AddMessage(args.Message, channel == ChatChannel.System ? null : color);

            return;
        }

        switch (type)
        {
            case ServerMessageType.PersistentMessage:
                UpdateHuds(HudOps.ShowPersistentMessage, args.Message);

                break;

            case ServerMessageType.ScrollWindow:
                TextPopup.Show(args.Message);

                break;

            case ServerMessageType.NonScrollWindow:
                TextPopup.Show(args.Message, PopupStyle.NonScroll);

                break;

            case ServerMessageType.WoodenBoard:
                TextPopup.Show(args.Message, PopupStyle.Wooden);

                break;

            case ServerMessageType.UserOptions:
                ParseUserOptions(args.Message);

                break;

            case ServerMessageType.ClosePopup:
                TextPopup.Hide();
                MarkdownNotice.Hide();

                break;
        }
    }

    /// <summary>
    ///     Parses the server's UserOptions response. Two formats:
    ///     Full request: "0{desc}:{state}\t{desc}:{state}\t..." — '0' prefix, digits stripped, options ordered by position.
    ///     Single toggle: "{digit}{desc}:{state}" — leading digit identifies the option (1-based).
    /// </summary>
    private void ParseUserOptions(string message)
    {
        if (message.Length < 2)
            return;

        //single option toggle response: "{digit}{description,-25}:{on/off,-3}"
        if (message[0] != '0')
        {
            if (!char.IsDigit(message[0]))
                return;

            var optionIndex = message[0] - '1';

            if (optionIndex is < 0 or >= UserOptions.SETTING_COUNT)
                return;

            ParseOptionEntry(optionIndex, message[1..]);

            return;
        }

        //full request response: "0{opt1_desc}:{state}\t{opt2_desc}:{state}\t..."
        //leading '0' prefix, then 8 options in order with digits stripped
        var entries = message[1..]
            .Split('\t', StringSplitOptions.RemoveEmptyEntries);

        for (var i = 0; (i < entries.Length) && (i < 8); i++)
            ParseOptionEntry(i, entries[i]);
    }

    /// <summary>
    ///     Parses a single option entry in the format "{description,-25}:{ON/OFF,-3}" and applies it.
    /// </summary>
    private void ParseOptionEntry(int optionIndex, string entry)
    {
        if (!UserOptions.IsServerSetting(optionIndex))
            return;

        var colonIdx = entry.LastIndexOf(':');

        if (colonIdx < 1)
            return;

        var stateStr = entry[(colonIdx + 1)..]
            .Trim();
        var isOn = stateStr.StartsWithI("ON");

        //server settings: use the full formatted text as the display name (includes :on/:off)
        OptionsModal.SetSettingName(optionIndex, entry.TrimEnd());
        WorldState.UserOptions.SetValue(optionIndex, isOn);
    }

    //--- npc dialog / menu ---

    private void HandleDialogChanged()
    {
        var dialog = WorldState.NpcInteraction.CurrentDialog;

        if (dialog is not null && Dialogue.AnswersPlayerClose(dialog))
        {
            CloseHiddenNpcAnswer(dialog);

            return;
        }

        if (dialog is not null)
            Dialogue.Show(dialog);
        else
            Dialogue.End();

        //a dialogue ends a request of the merchant windows that waited for a list; a close after a withdraw or a deposit
        //of the Vault asks for its items again
        var refresh = NpcWindows.OnDialogue(closed: dialog is not { DialogType: not NpcDialogType.Close });
        TakeWithdrawnRow();

        if (dialog is null || (dialog.DialogType == NpcDialogType.Close))
        {
            HideNpcDialogue();
            SendNpcMenuStep(refresh);

            return;
        }

        ShowNpcDialogue();
    }

    //the answer to a reply that waited when the player closed the dialogue does not show: a dialogue closes with the
    //echo of its step, and the merchant windows take it as a close of the dialogue (their wait ends, and a Vault withdraw
    //or deposit asks for its list again). A dialogue that shows now (another NPC) keeps its state
    private void CloseHiddenNpcAnswer(NpcDialogPacket? dialog)
    {
        NpcSteps.CloseAnswer(dialog);

        if (!Dialogue.IsOpen)
            SendNpcMenuStep(NpcWindows.OnDialogue(closed: true));
    }

    //the options of an options menu, for the menu state of the NPC
    private static List<MerchantMenuOption> MerchantOptionsOf(NpcMenuPacket menu)
        => NpcDialogue.OptionsOf(menu.Menu)?.Select(option => new MerchantMenuOption(option.Text, option.Pursuit)).ToList() ?? [];

    private void HandleMenuChanged()
    {
        var menu = WorldState.NpcInteraction.CurrentMenu;

        if (menu is null)
            return;

        //the answer to a reply that waited when the player closed the dialogue does not show; a menu closes with no packet
        if (Dialogue.AnswersPlayerClose(menu.SourceId))
        {
            CloseHiddenNpcAnswer(null);

            return;
        }

        //the menu state of the NPC (BRIG-198): a pick of the merchant windows that waited for this list goes once the
        //list is known; on the new hud a shop's buy or sell list shows in the Merchant window, a bank's list in the Vault,
        //and every other list in the NPC list window
        var menuType = (MenuType)(byte)menu.MenuType;
        NpcMenuSourceType = menu.EntityType;
        NpcMenuSourceId = menu.SourceId;

        var waitedPick = NpcWindows.OnMenu(
            menu.SourceId,
            menuType,
            menu.Menu is { } body ? NpcDialogue.PursuitOf(body) : (ushort)0,
            MerchantOptionsOf(menu),
            menu.Menu is OptionsWithArgumentMenu withArgs ? withArgs.Argument : null,
            menu.Menu is PlayerItemListMenu playerItems ? playerItems.Slots : null);

        switch (NpcWindows.WindowFor(WorldHud == MainHud))
        {
            //a list of an NPC window that the player closed does not show
            case NpcMenuWindow.None:
                return;

            //the Vault keeps the retail main menu that answered its withdraw or deposit, and asks for its list again
            case NpcMenuWindow.Kept:
                HideNpcDialogue();
                TakeWithdrawnRow();
                SendNpcMenuStep(waitedPick);

                return;
            case NpcMenuWindow.Merchant:
                ShowMerchant(menu);
                SendNpcMenuStep(waitedPick);

                return;
            case NpcMenuWindow.Vault:
                var opened = ShowVault(menu);
                SendNpcMenuStep(NpcWindows.VaultStep(opened, waitedPick));

                return;
            case NpcMenuWindow.NpcList:
                ShowNpcList(menu);
                SendNpcMenuStep(waitedPick);

                return;
        }

        SendNpcMenuStep(waitedPick);

        //(classic hud only: on the new hud every list shows in an NPC window, which says when it is empty)
        //an empty ShowItems list (e.g. withdrawing from an empty bank) shows a blank BankShopPanel and reads as a
        //dead no-op (retail behaviour). Surface it as a popup instead of showing the empty pane. A missing/non-
        //ItemListMenu body counts as empty too, covering the malformed case BankShopPanel would otherwise skip.
        if (((MenuType)(byte)menu.MenuType == MenuType.ShowItems) && (MerchantItemCount(menu) == 0))
        {
            HideNpcDialogue();
            EmptyMerchantPopup.Show("You have no items to withdraw.");

            return;
        }

        //the dialogue takes the menu only where it shows, so a list that another window takes, or that does not show,
        //leaves the dialogue that shows as it is
        Dialogue.Show(menu);
        ShowNpcDialogue();
    }

    private static int MerchantItemCount(NpcMenuPacket pkt) => pkt.Menu is ItemListMenu list ? list.Items.Count : 0;

    private void RenderNpcSessionPortrait()
    {
        //the BankShopPanel (ShowItems) suppresses the portrait entirely — don't load/own an illustration for it
        if (NpcSession.ChromeSuppressed)
        {
            NpcSession.SetPortrait(null, false);

            return;
        }

        ApplyNpcPortrait(NpcSession);
    }

    //the portrait of the NPC that talks, from the dialogue: its illustration, else its creature or item sprite
    private void ApplyNpcPortrait(INpcPortraitHost host)
    {
        //phase 1: try full-art illustration spf. The original DA client attempts this unconditionally for every
        //dialog/menu packet — the only gate is whether the NPC name matches an entry in the merged illustration
        //metadata (npci.tbl inside npcbase.dat + server-pushed NPCIllust metafile). IllustrationIndex picks which
        //filename variant to load when a name has multiple.
        if (!string.IsNullOrEmpty(Dialogue.Name))
        {
            var illustTexture = TryLoadNpcIllustration(Dialogue.Name, Dialogue.IllustrationIndex);

            if (illustTexture is not null)
            {
                host.SetPortrait(illustTexture, true);

                return;
            }
        }

        //phase 2: fall back to entity sprite portrait based on entitytype
        if (Dialogue.Sprite == 0)
        {
            host.SetPortrait(null, false);

            return;
        }

        switch (Dialogue.FromItem ? EntityType.Item : EntityType.Creature)
        {
            case EntityType.Creature:
            {
                //the wire portrait sprite carries the 0x4000 creature-range offset (0x2F/0x30 sprite encoding); strip it
                //to the real mns id before lookup, mirroring the world-object path in WorldState. GetCreatureSprite
                //expects the bare id, so without this the lookup misses and the placeholder checkerboard surfaces
                //instead of the creature's portrait. Guard the sub-0x4000 case so a raw/unoffset value can't underflow.
                var creatureSpriteId = Dialogue.Sprite >= 0x4000
                    ? (ushort)(Dialogue.Sprite - 0x4000)
                    : Dialogue.Sprite;

                var frame = RenderCreaturePortrait(creatureSpriteId);

                if (frame is not null)
                    host.SetPortrait(frame.Value);
                else
                    host.SetPortrait(null, false);

                break;
            }

            case EntityType.Item:
            {
                var sprite = Game.ItemRenderer.GetSprite(Dialogue.Sprite, Dialogue.Color);
                host.SetPortrait(sprite?.Texture, false);

                break;
            }

            default:
                host.SetPortrait(null, false);

                break;
        }
    }

    /// <summary>
    ///     Attempts to load a full-art NPC illustration. Resolves <paramref name="npcName" /> through the merged
    ///     NPCIllust metadata (npci.tbl + server NPCIllust metafile) to get the portrait key for
    ///     <paramref name="variant" /> — for Hybrasyl this is the literal value of the XML <c>Portrait</c> attribute
    ///     (e.g. <c>"inn.spf"</c>, <c>"Gobalt"</c>). The modern <c>npc_portraits</c> pack is probed with that key
    ///     first; on miss, falls back to <c>npcbase.dat</c> SPF lookup which only succeeds when the key happens to
    ///     name a real SPF file in the archive. Returns null if neither path produces an image (caller falls through
    ///     to the entity sprite portrait).
    /// </summary>
    private static Texture2D? TryLoadNpcIllustration(string npcName, byte variant)
    {
        var illustMeta = DataContext.MetaFiles.GetNpcIllustrationMetadata();

        if (!illustMeta.Illustrations.TryGetValue(npcName, out var filenames) || (filenames.Count == 0))
            return null;

        if (variant >= filenames.Count)
            return null;

        var portraitKey = filenames[variant];

        if (AssetPackRegistry.TryGetNpcIllustration(portraitKey, out var packImage) && packImage is not null)
            using (packImage)
                return TextureConverter.ToTexture2D(packImage);

        if (!DatArchives.Npcbase.TryGetValue(portraitKey, out var entry))
            return null;

        var spf = SpfFile.FromEntry(entry);

        if (spf.Count == 0)
            return null;

        using var image = SpfRenderer.RenderFrame(spf, 0);

        return TextureConverter.ToTexture2D(image);
    }

    

    private SpriteFrame? RenderCreaturePortrait(ushort spriteId)
    {
        var info = Game.CreatureRenderer.GetAnimInfo(spriteId);

        if (info is null)
            return null;

        (var frameIndex, _) = AnimationSystem.GetCreatureIdleFrame(info.Value, Direction.Down);

        return Game.CreatureRenderer.GetFrame(spriteId, frameIndex);
    }

    private void HandleRefreshResponse()
        =>

            //server acknowledged the refresh request — re-center camera
            FollowPlayerCamera();

    //--- exchange ---

    private void HandleExchangeAmountRequested(byte fromSlot)
    {
        ItemAmount.SetViewportBounds(ExchangeBounds);
        ItemAmount.ShowForSlot(fromSlot);

        //surface the slot's hover description (e.g. "Apple[ 10 ]") in the HUD bar while the popup
        //is open — matches retail behavior of pinning the operated-on item's tooltip text.
        WorldHud.SetDescription(WorldState.Inventory.GetSlot(fromSlot).NameWithCount);
    }

    private void HandleExchangeClosed(string? message)
    {
        //a prompt that the exchange opened has nothing to act on after the close
        HideExchangePrompts();

        if (!string.IsNullOrEmpty(message))
            ExchangeResultPopup.Show(message);
    }

    private void HideExchangePrompts()
    {
        ItemAmount.Hide();

        if (GoldDrop.ForExchange)
            GoldDrop.Hide();
    }

    //--- board / mail ---

    private void HandleBoardResponse(string message, bool success, BoardResponseType type)
        => BoardRequests.OnResult(message, success, type);

    private void HandleRedirectReceived(RedirectInfo info)
    {
        RedirectInProgress = true;
        EndBoardsAtTransfer(BoardRequests, WorldState.Board, HideAllBoardControls);

        //server-initiated world transfer (dachaidh, express ship, Temuair↔Medenia): cover the reconnect gap
        //with the map loading screen and stop drawing the now-stale map, matching retail's black screen +
        //progress bar. a logout redirect (TargetState=Login) is bound for the login screen, so skip it there.
        if (info.TargetState == ConnectionState.World)
        {
            MapPreloaded = false;
            MapLoading.Show();
        }
    }

    /// <summary>
    ///     A redirect: the next server answers none of the board requests that wait, and its boards are not the boards of
    ///     this server. A send that waits counts as refused, so its form is kept, and the board windows close, so the form
    ///     that shows is kept too: the close of the session closes them (<paramref name="closeBoardWindows" /> is its
    ///     handler), and with no session they close here. The Mail window keeps a post for its world server, so the post
    ///     does not open on a board of the next server with the same id.
    /// </summary>
    internal static void EndBoardsAtTransfer(BoardSession requests, Board board, Action closeBoardWindows)
    {
        requests.Reset();

        if (board.IsSessionOpen)
            board.CloseSession();
        else
            closeBoardWindows();
    }

    private void HandleBoardListReceived() => BoardRequests.OnBoardList();

    private void HandleBoardPostListChanged() => BoardRequests.OnPostList();

    private void HandleBoardPostViewed() => BoardRequests.OnPost();

    //--- group ---

    private void HandleGroupInviteReceived()
    {
        if (WorldState.GroupInvite.Current is not { } response)
            return;

        switch (response)
        {
            case GroupPromptPacket prompt:
            {
                var sourceName = prompt.SourceName;

                //RecruitAsk: request-to-join. Retail behavior: the leader's client silently
                //auto-forwards as TryInvite with no UI prompt. Ref: docs/research/group-ui-original-re.md
                //§5.1 / §7.1 (verified round-2). The orange-bar notice is a QoL addition retail omits.
                if (prompt.ResponseType == GroupResponseType.RecruitAsk)
                {
                    WorldState.Chat.Add(ChatChannel.System, $"{sourceName} wants to join your group.", TextColors.System);
                    Game.Connection.SendGroupInvite(ClientGroupSwitch.TryInvite, sourceName);

                    break;
                }

                //Ask: a standard group invitation.
                WorldState.Chat.Add(ChatChannel.System, $"{sourceName} invites you to join a group.", TextColors.System);

                if (!ClientSettings.UseGroupWindow)
                {
                    Game.Connection.SendGroupInvite(ClientGroupSwitch.AcceptInvite, sourceName);

                    break;
                }

                ShowGroupInvitePopup($"{sourceName} invites you to join a group.", sourceName);

                break;
            }

            case GroupRecruitInfoPacket recruit:
            {
                var info = recruit.Info;
                var sourceName = info.RecruiterName;

                if (WorldHud == MainHud)
                    ShowGroupBox(sourceName, info);
                else if (sourceName.EqualsI(WorldState.PlayerName))
                {
                    WorldState.Group.MarkGroupBoxActive();
                    GroupPanel.ShowRecruitOwnerEdit(info);
                } else
                    GroupBoxViewer.ShowAsViewer(sourceName, info);

                break;
            }
        }
    }

    private void ShowGroupInvitePopup(string message, string sourceName)
    {
        if (Root is null)
            return;

        //high ZIndex so the popup floats above all panels (StatusBook, GroupTabControl, dialogs, ...).
        //10 matches DisconnectPopup, the only other interruption-class modal.
        var popup = new OkPopupMessageControl("Group Invite", showCancel: true)
        {
            Name = "GroupInvitePopup",
            ZIndex = 10
        };
        Root.AddChild(popup);

        popup.OnOk += () =>
        {
            Game.Connection.SendGroupInvite(ClientGroupSwitch.AcceptInvite, sourceName);
            popup.Hide();
            RemoveInvitePopup(popup);
        };

        popup.OnCancel += () =>
        {
            popup.Hide();
            RemoveInvitePopup(popup);
        };

        popup.Show(message);
    }

    //removes this popup only: a second invite has the same name, and RemoveChild(name) disposes every match, which left
    //the other popup off the tree but still on the control stack
    private void RemoveInvitePopup(OkPopupMessageControl popup)
    {
        Root?.Children.Remove(popup);
        popup.Dispose();
    }

    //--- profiles ---

    private void HandleEditableProfileRequest() => Game.Connection.SendEditableProfile(WorldState.SelfProfile.Portrait, WorldState.SelfProfile.ProfileText);

    //the player's own portrait and profile text from the character folder. SelfProfile holds them, and the status book
    //shows a copy until BRIG-156 removes it. This runs on each map change, so a changed portrait file shows after the next
    //one; an unchanged portrait is not decoded again
    private void LoadOwnProfile(string name)
    {
        var portrait = LoadPortraitFile(name);

        if (WorldState.SelfProfile.SetPortrait(portrait))
            StatusBook.SetPortrait(portrait);

        SetOwnProfileText(LoadProfileText());
    }

    //the one writer of the profile text: SelfProfile, and the copy in the status book
    private void SetOwnProfileText(string text)
    {
        WorldState.SelfProfile.SetProfileText(text);
        StatusBook.SetProfileText(text);
    }

    //the name comes from the server, and the portrait goes back to it in the editable profile, so TryGetFilePath must
    //refuse a name that leaves the character folder
    private static byte[] LoadPortraitFile(string name)
    {
        if (string.IsNullOrEmpty(name))
            return [];

        if (DataContext.LocalPlayerSettings.TryGetFilePath($"{name}.jpg", out var jpgPath) && File.Exists(jpgPath))
            return File.ReadAllBytes(jpgPath);

        if (DataContext.LocalPlayerSettings.TryGetFilePath(name, out var noExtPath) && File.Exists(noExtPath))
            return File.ReadAllBytes(noExtPath);

        return [];
    }

    private static string LoadProfileText()
        => DataContext.LocalPlayerSettings.TryGetFilePath("profile.txt", out var profilePath) && File.Exists(profilePath)
            ? File.ReadAllText(profilePath)
            : string.Empty;

    private static void SaveProfileText(string text)
    {
        if (!DataContext.LocalPlayerSettings.TryGetFilePath("profile.txt", out var profilePath))
            return;

        DataDiagnostics.Try(() => File.WriteAllText(profilePath, text), "SaveProfileText");
    }

    /// <summary>The class name of a master in the self profile.</summary>
    internal const string MASTER_CLASS_NAME = "Master";

    /// <summary>
    ///     True for a say or a shout of an ignored Aisling. The sender is the aisling's name, else the name in the text: a
    ///     shout from off the screen, an invisible aisling.
    /// </summary>
    internal static bool IsIgnoredSpeaker(SocialLists social, string? entityName, string message, bool shout)
        => social.HasIgnored && social.IsIgnored(entityName is { Length: > 0 } name ? name : ChatSender.OfPublic(message, shout));

    /// <summary>True for a whisper of an ignored Aisling.</summary>
    internal static bool IsIgnoredWhisper(SocialLists social, string message)
        => social.HasIgnored && social.IsIgnored(ChatSender.OfWhisper(message));

    private void HandleSelfProfile(SelfProfilePacket args)
    {
        GroupRefreshPending = false;

        //retail shows a master by the class name "Master": the two bytes after the class are not a master flag
        WorldState.IsMaster = args.ClassName.EqualsI(MASTER_CLASS_NAME);

        //nation emblem and text
        StatusBook.SetNation(args.NationFlag);

        //social status display
        var status = WorldState.SocialStatus;
        StatusBook.SetEmoticonState((byte)status, UiComponentRepository.GetSocialStatusName(status));

        MainHud.SetPlayerClass(args.ClassName);

        //populate and show the status book
        StatusBook.SetPlayerInfo(
            WorldHud.PlayerName,
            args.ClassName,
            args.GuildName,
            args.GuildRank,
            args.CurrentTitle);

        //legend marks
        var marks = args.Legend
                        .Select(m => new LegendMarkEntry(
                            m.Text,
                            MapMarkColor((MarkColor)m.Color),
                            m.Icon,
                            m.Prefix))
                        .ToList();

        StatusBook.SetLegendMarks(marks);

        //the Details window of the new hud reads the profile from state, and the activity log reads its marks (BRIG-151)
        var nationName = DataContext.MetaFiles.GetNationName(args.NationFlag);
        WorldState.SelfProfile.Update(args.ClassName, args.GuildName, args.GuildRank, args.CurrentTitle, nationName, marks);

        //ability metadata (skills/spells from sclass file)
        var abilityMetadata = DataContext.MetaFiles.GetAbilityMetadata(args.Class);

        //published to WorldState as well, so the castable popup can look an ability up by name without going
        //through the status book's page controls.
        WorldState.AbilityMetadata = abilityMetadata;

        if (abilityMetadata is not null)
            StatusBook.SetAbilityMetadata(abilityMetadata);
        else
            StatusBook.ClearSkills();

        //event metadata (quests from sevent files); the Events window of the new hud reads them from state (BRIG-211)
        var eventMetadata = DataContext.MetaFiles.GetEventMetadata();
        WorldState.Events.SetMetadata(eventMetadata, args.Legend.Select(mark => mark.Prefix), (BaseClass)args.Class, WorldState.IsMaster);
        ShowStatusBookEvents();

        //family info — DALib self-profile has no spouse field; derived below from the group string. The family members
        //follow the family list (OnSocialChanged), so a profile does not reset an edit in progress on the Family tab
        StatusBook.SetFamilyInfo(string.Empty);

        //paperdoll — render the player's full aisling at south-facing idle
        var playerEntity = WorldState.GetPlayerEntity();

        if (playerEntity?.Appearance is { } appearance)
            StatusBook.SetPaperdoll(Game.AislingRenderer, in appearance);

        //group open state — server is source of truth, sync all ui
        StatusBook.SetGroupOpen(args.CanGroup);
        WorldState.UserOptions.SetValue(GROUP_OPEN_OPTION, args.CanGroup);
        UpdateHuds(HudOps.SetGroupOpen, args.CanGroup);

        //group members — parse groupstring into state, ui subscribes via event. The spouse shows only when the player has
        //no group, so a profile with neither a group nor a spouse ends the marriage on the Family tab and the family list
        var groupStatus = args.GroupStatusText ?? string.Empty;

        if (groupStatus.StartsWithI(GROUP_MEMBERS_PREFIX))
            WorldState.Group.ParseAndSet(groupStatus);
        else
        {
            var spouseName = groupStatus.StartsWithI(SPOUSE_PREFIX) ? groupStatus[SPOUSE_PREFIX.Length..].Trim() : null;
            StatusBook.SetFamilyInfo(spouseName ?? string.Empty);
            WorldState.Social.SetSpouse(spouseName);
            WorldState.Group.Clear();
        }

        //the server's own group box is in the profile: a box that it deleted (the group closed) or refused is not active
        if (args.Recruit is { } recruit && recruit.RecruiterName.EqualsI(WorldState.PlayerName))
            WorldState.Group.MarkGroupBoxActive();
        else
            WorldState.Group.MarkGroupBoxInactive();

        if (GroupHighlightRequested)
        {
            GroupHighlightRequested = false;
            ApplyGroupHighlight();
        } else if (SelfProfileRequested)
        {
            SelfProfileRequested = false;
            ShowStatusBook(SelfProfileRequestedTab);
            SelfProfileRequestedTab = StatusBookTab.Equipment;
        }
    }

    private void ApplyGroupHighlight()
    {
        GroupHighlightedIds.Clear();
        Game.AislingRenderer.ClearGroupTintCache();
        Game.CreatureRenderer.ClearTintCaches();

        var members = WorldState.Group.Members;

        if (members.Count == 0)
            return;

        var memberSet = new HashSet<string>(members, StringComparer.OrdinalIgnoreCase);

        foreach (var entity in WorldState.GetSortedEntities())
        {
            if (entity.Type != ClientEntityType.Aisling)
                continue;

            if ((entity.Id != WorldState.PlayerEntityId) && !string.IsNullOrEmpty(entity.Name) && memberSet.Contains(entity.Name))
                GroupHighlightedIds.Add(entity.Id);
        }

        if (GroupHighlightedIds.Count > 0)
            GroupHighlightTimer = 1000f;
    }

    private void ShowStatusBook(StatusBookTab tab = StatusBookTab.Equipment)
    {
        StatusBook.RefreshEquipment();

        if (WorldState.Attributes.Current is { } attrs)
            StatusBook.UpdateEquipmentStats(
                attrs.Str,
                attrs.Int,
                attrs.Wis,
                attrs.Con,
                attrs.Dex,
                attrs.Ac);

        StatusBook.SwitchTab(tab);
        StatusBook.Show();
    }

    private void HandleOtherProfile(ProfilePacket args)
    {
        var marks = args.Legend
                        .Select(m => new LegendMarkEntry(
                            m.Text,
                            MapMarkColor((MarkColor)m.Color),
                            m.Icon,
                            m.Prefix))
                        .ToList();

        //the new hud shows another player in the Inspect window (BRIG-196); the classic huds keep the other-profile view
        if (WorldHud == MainHud)
        {
            ShowInspect(args, marks);

            return;
        }

        OtherProfile.Show(args, marks, Game.AislingRenderer);
    }

    //--- animations / effects / sound ---

    private void HandleBodyAnimation(PlayerAnimationPacket args)
    {
        var entity = WorldState.GetEntity(args.SourceId);

        if (entity is null)
            return;

        //emotes are body animations — ignore if any body anim or emote overlay is already playing
        if ((entity.AnimState == EntityAnimState.BodyAnim) || (entity.ActiveEmoteFrame >= 0))
            return;

        var bodyAnimation = (BodyAnimation)args.Animation;

        //creature sprites (including an aisling in monster form) use their mpffile attack frame counts; paperdoll
        //aislings use epf suffix-based frame counts
        if (entity.IsRenderedAsCreatureSprite)
        {
            if (!AnimationSystem.HasCreatureBodyAnimation(bodyAnimation))
            {
                LogUnmappedMotion(args);

                return;
            }

            if (Game.CreatureRenderer.GetAnimInfo(entity.SpriteId) is { } info)
                AnimationSystem.StartCreatureBodyAnimation(
                    entity,
                    bodyAnimation,
                    args.Speed,
                    in info);

            return;
        }

        if (AnimationSystem.HasBodyAnimation(bodyAnimation))
        {
            if (entity.Appearance.HasValue && !Game.AislingRenderer.HasArmorAnimation(entity.Appearance.Value, bodyAnimation))
                return;

            AnimationSystem.StartBodyAnimation(entity, bodyAnimation, args.Speed);

            return;
        }

        if (!DataUtilities.IsEmote(bodyAnimation))
        {
            LogUnmappedMotion(args);

            return;
        }

        //emote overlay — face/bubble icon composited into the aisling sprite
        (var startFrame, var frameCount, var durationMs) = AnimationSystem.ResolveEmoteFrames(bodyAnimation);

        if (startFrame >= 0)
        {
            entity.EmoteStartFrame = startFrame;
            entity.EmoteFrameCount = frameCount;
            entity.ActiveEmoteFrame = startFrame;
            entity.EmoteDurationMs = durationMs;
            entity.EmoteElapsedMs = 0;
            entity.EmoteRemainingMs = durationMs;
        }
    }

    private static readonly HashSet<byte> LoggedUnmappedMotions = [];

    /// <summary>
    ///     Reports a motion id we can't resolve. Retail's image session ignores those, so this is not an error — but a
    ///     server sending one means an unmodelled motion or a protocol divergence. Reported once per id per session:
    ///     NoticeDebugLog appends synchronously, and a repeating server action would otherwise write every packet.
    /// </summary>
    private static void LogUnmappedMotion(PlayerAnimationPacket args)
    {
        if (!LoggedUnmappedMotions.Add(args.Animation))
            return;

        NoticeDebugLog.Write($"0x1A unmapped motion {args.Animation} (0x{args.Animation:X2}) speed={args.Speed}");
    }

    //TargetAnimation values in [PROJECTILE_ANIMATION_BASE, PROJECTILE_ANIMATION_MAX_EXCLUSIVE) are MEFC projectiles;
    //the meffect id is recovered by subtracting the base.
    private const int PROJECTILE_ANIMATION_BASE = 10000;
    private const int PROJECTILE_ANIMATION_MAX_EXCLUSIVE = 12000;

    private void HandleAnimation(SpellAnimationPacket args)
    {
        //projectile (MEFC): targeted form with a projectile-range target animation
        if (!args.IsAreaEffect
            && args is { SourceId: > 0, TargetAnimation: >= PROJECTILE_ANIMATION_BASE and < PROJECTILE_ANIMATION_MAX_EXCLUSIVE })
        {
            var meffectId = args.TargetAnimation - PROJECTILE_ANIMATION_BASE;
            CreateProjectile(meffectId, args.SourceId, args.TargetId);

            if (args.SourceAnimation > 0)
                CreateEffect(args.SourceAnimation, args.Speed, args.SourceId);

            return;
        }

        //ground-targeted (area) effect
        if (args.IsAreaEffect && (args.TargetAnimation > 0))
            CreateEffect(
                args.TargetAnimation,
                args.Speed,
                targetTileX: args.X,
                targetTileY: args.Y);

        //entity-targeted effect on target
        if (!args.IsAreaEffect && args is { TargetId: > 0, TargetAnimation: > 0 })
            CreateEffect(args.TargetAnimation, args.Speed, args.TargetId);

        //source-side effect (caster visual)
        if (!args.IsAreaEffect && args is { SourceId: > 0, SourceAnimation: > 0 })
            CreateEffect(args.SourceAnimation, args.Speed, args.SourceId);
    }

    private void CreateProjectile(int meffectId, uint sourceEntityId, uint targetEntityId)
    {
        var record = DataContext.Effects.GetMeffectRecord(meffectId);

        if (record is null)
            return;

        var sourceEntity = WorldState.GetEntity(sourceEntityId);
        var targetEntity = WorldState.GetEntity(targetEntityId);

        if (sourceEntity is null || targetEntity is null)
            return;

        if (MapFile is null)
            return;

        var sourceWorld = Camera.TileToWorld(sourceEntity.TileX, sourceEntity.TileY, MapFile.Height);
        var targetWorld = Camera.TileToWorld(targetEntity.TileX, targetEntity.TileY, MapFile.Height);

        var srcX = sourceWorld.X + DaLibConstants.HALF_TILE_WIDTH;
        var srcY = sourceWorld.Y + DaLibConstants.HALF_TILE_HEIGHT;
        var tgtX = targetWorld.X + DaLibConstants.HALF_TILE_WIDTH;
        var tgtY = targetWorld.Y + DaLibConstants.HALF_TILE_HEIGHT;

        var dx = tgtX - srcX;
        var dy = tgtY - srcY;
        var distance = MathF.Sqrt(dx * dx + dy * dy);

        if (distance < 1f)
            return;

        //direction matches server's DirectionalRelationTo (tile space): Up=0, Right=1, Down=2, Left=3
        var direction = GetProjectileDirection(
            targetEntity.TileX - sourceEntity.TileX,
            targetEntity.TileY - sourceEntity.TileY);

        WorldState.ActiveProjectiles.Add(
            new Projectile
            {
                TargetEntityId = targetEntityId,
                MeffectId = meffectId,
                CurrentX = srcX,
                CurrentY = srcY,
                LastKnownTargetX = tgtX,
                LastKnownTargetY = tgtY,
                Step = record.Step,
                StepDelayMs = record.StepDelay,
                InitialDistance = distance,
                ArcRatioV = record.ArcRatioV,
                ArcRatioH = record.ArcRatioH,
                FramesPerDirection = record.FramesPerDirection,
                Direction = direction
            });
    }

    private void CreateEffect(
        int effectId,
        ushort animationSpeed,
        uint? targetEntityId = null,
        int? targetTileX = null,
        int? targetTileY = null)
    {
        var info = Game.EffectRenderer.GetEffectInfo(effectId);

        if (info is null)
            return;

        (var frameCount, var fileIntervalMs, var isEfa, var blendMode) = info.Value;

        //efa effects use the interval from the file; epf effects use the packet's animation speed
        float frameIntervalMs = isEfa
            ? fileIntervalMs > 0 ? fileIntervalMs : 50
            : animationSpeed > 0
                ? animationSpeed
                : 50;

        //cancel any existing effect on the same entity — only one effect per entity at a time
        if (targetEntityId.HasValue)
            WorldState.ActiveEffects.RemoveAll(e => e.TargetEntityId == targetEntityId);

        WorldState.ActiveEffects.Add(
            new Animation
            {
                EffectId = effectId,
                TargetEntityId = targetEntityId,
                TileX = targetTileX,
                TileY = targetTileY,
                FrameCount = frameCount,
                FrameIntervalMs = frameIntervalMs,
                BlendMode = blendMode
            });
    }

    private void HandleSound(PlaySoundPacket args)
    {
        if (args.IsMusic)
        {
            if (args.MusicTrack is { } track)
                Game.SoundSystem.PlayMusic(track);
        } else
            Game.SoundSystem.PlaySound(args.Sound);
    }

    //--- world / map / doors ---

    private void HandleWorldMap(WorldMapPacket args) => WorldMap.Show(args);

    private void HandleDoor(DoorPacket args)
    {
        if (MapFile is null)
            return;

        foreach (var door in args.Doors)
        {
            if (door.X >= MapFile.Width || door.Y >= MapFile.Height)
                continue;

            //record the server-authoritative state for the Alt+right-click door menu's Open/Close label.
            //done before the sprite swap so the cache reflects packet truth even if DoorTable is a no-op.
            KnownDoorClosedState[(door.X, door.Y)] = door.Closed;

            var tile = MapFile.Tiles[door.X, door.Y];

            if (door.Closed)
            {
                //restore closed tile: find the open tile currently set and swap it back
                var closedLeft = DoorTable.GetClosedTileId(tile.LeftForeground);
                var closedRight = DoorTable.GetClosedTileId(tile.RightForeground);

                if (closedLeft.HasValue)
                    tile.LeftForeground = closedLeft.Value;

                if (closedRight.HasValue)
                    tile.RightForeground = closedRight.Value;
            } else
            {
                //open door: find the closed tile and swap to open
                var openLeft = DoorTable.GetOpenTileId(tile.LeftForeground);
                var openRight = DoorTable.GetOpenTileId(tile.RightForeground);

                if (openLeft.HasValue)
                    tile.LeftForeground = openLeft.Value;

                if (openRight.HasValue)
                    tile.RightForeground = openRight.Value;
            }
        }
    }

    private void HandleMapChangePending()
    {
        MapPreloaded = false;
        QueuedWalkDirection = null;
        Pathfinding.Clear();
        KnownDoorClosedState.Clear();
        //WorldMap.HideMap() intentionally not called here — retail sends MapChangePending (0x67) immediately
        //after the WorldMap (0x2E) packet, which would tear down the worldmap UI before the user could
        //see it. The retail client itself has no handler for 0x67. Worldmap teardown happens naturally
        //via Show()'s ClearNodes/ClearBackground on the next worldmap, or via Escape/click→new MapInfo.
        TownMapControl.Hide();

        //a true map transition is the one place we discard outstanding walk acks: any walks that were
        //in flight on the old map will not be ack'd on the new one. (the same-map F5 refresh path,
        //which also runs ClearTransientState, must NOT touch this counter — its acks are still in flight.)
        InFlightWalkAcks = 0;
    }

    //--- health / effects / light ---

    private void HandleEffect(StatusBarPacket args)
        => UpdateHuds(HudOps.SetEffect, args.Icon, (EffectColor)(byte)args.Color);

    private void HandleHealthBar(HealthBarPacket args)
    {
        Overlays.AddOrResetHealthBar(args.SourceId, args.HealthPercent);
        TrackMateHealth(args.SourceId, args.HealthPercent);

        if (args.Sound != 0xFF)
            Game.SoundSystem.PlaySound(args.Sound);
    }

    private void HandleLightLevel(LightLevelPacket args) => DarknessRenderer.OnLightLevel((LightLevel)args.LightLevel);

    private void HandleMetaDataSyncComplete()
    {
        DarknessRenderer.ReloadMetadata();
        DarknessRenderer.ReapplyLightLevel();

        //an NPC dialog before the end of the sync can read the old files
        DataContext.MetaFiles.ClearCaches();
        DataContext.MetaFiles.BuildItemIndex();

        //the self profile can come before the sync ends, so the events are read again from the new files
        WorldState.Events.SetEntries(DataContext.MetaFiles.GetEventMetadata());
        ShowStatusBookEvents();
    }

    //the Events tab of the classic status book, from the events of state: the same entries, completed marks, class and
    //master as the Events window of the new hud
    private void ShowStatusBookEvents()
    {
        var events = WorldState.Events;

        if (events.Entries.Count == 0)
        {
            StatusBook.ClearEvents();

            return;
        }

        StatusBook.SetEvents(
            events.Entries,
            new HashSet<string>(events.Completed, StringComparer.OrdinalIgnoreCase),
            events.BaseClass,
            events.Master);
    }

    //--- notepad ---

    private void HandleDisplayReadonlyNotepad(ReadonlyPaperPacket args)
    {
        ItemTooltip.Hide();

        Notepad.ShowPaper(args.Text, args.Width, args.Height, args.Centered);
    }

    private void HandleDisplayEditableNotepad(EditablePaperPacket args)
    {
        ItemTooltip.Hide();

        Notepad.ShowEditablePaper(args.Slot, args.Text, args.Width, args.Height);
    }

    //--- exit / state ---

    //Exit to Menu (closeClient false) and Exit Game (true) send the same packets; ExitFlow keeps the timers
    private void BeginExit(bool closeClient)
    {
        //the connection sends the exit packets only in the world, so an exit starts only there
        if (Game.Connection.State != ConnectionState.World)
            return;

        //the exit query. The server answers with 0x4C, which changes nothing here: OK, or the end of the confirmation
        //time, sends the confirm (0x0B 00). Retail sends the confirm when the 0x4C comes. A second exit while one is in
        //progress sends nothing. A form of the Mail window that is not sent would be lost, so only OK confirms that exit
        if (BeginsExit(ExitFlow, closeClient, MailWindow))
            Game.Connection.RequestExit(true);

        //Exit Game while the Log Out confirmation is open changes the confirmation to Exit Game
        if (ExitFlow.IsConfirming)
            ShowExitConfirmation();
    }

    /// <summary>Starts an exit; a form of <paramref name="mail" /> that is not sent makes the exit wait for OK.</summary>
    internal static bool BeginsExit(ExitFlow flow, bool closeClient, MailWindowControl mail) => flow.Begin(closeClient, mail.HasUnsentForm);

    /// <summary>Confirms an exit; a changed note of <paramref name="diary" /> saves first, and a failed save stops the exit.</summary>
    internal static bool ConfirmsExit(ExitFlow flow, DiaryWindowControl diary) => flow.Confirm(diary.SaveEdit);

    //the confirmation with its countdown. A show while it is open changes the title and the text only
    private void ShowExitConfirmation()
    {
        ShownExitSeconds = ExitFlow.ConfirmSecondsLeft;

        var (title, text) = ExitConfirmationText(ExitFlow.ClosesClient, ShownExitSeconds, ExitFlow.WaitsForOk);
        ExitConfirmPopup.Show(title, text);
    }

    /// <summary>
    ///     The title and the text of the exit confirmation, in two fixed lines, so that the text does not move when the count
    ///     changes. A confirmation that waits for OK shows no count: it says that the form of the Mail window is lost.
    /// </summary>
    internal static (string Title, string Text) ExitConfirmationText(bool closesClient, int secondsLeft, bool waitsForOk)
    {
        var (title, action) = closesClient ? ("Exit Game", "exit") : ("Log Out", "log out");

        if (waitsForOk)
            return (title, $"The Mail window has a form that is not sent.\nPress OK to {action}, and the form is lost.");

        var counting = closesClient ? "Exiting the game" : "Logging out";

        return (title, $"{counting} in {secondsLeft} s.\nPress OK to {action} now.");
    }

    private void ConfirmExit()
    {
        if (ExitConfirmPopup.Visible)
            ExitConfirmPopup.Hide();

        //a changed Diary note saves when the exit is confirmed, so a cancelled exit keeps the choice with the player. A
        //save that fails stops the exit, so the note is not lost: the Diary shows the note with its error line, and the
        //player saves it again or discards the change. The Diary is a window of the new hud, so a classic hud changes to it
        if (!ConfirmsExit(ExitFlow, DiaryWindow))
        {
            if (WorldHud != MainHud)
                ToggleMainHud();

            MainHud.Windows.Open(HudWindows.Diary);

            DiaryNotice.Show(NOTE_NOT_SAVED_EXIT);

            return;
        }

        Game.Connection.RequestExit(false);
    }

    //the client has not sent the confirm, so a cancel needs no packet; retail has no cancel
    private void CancelExit()
    {
        ExitFlow.Cancel();
        ExitConfirmPopup.Hide();
    }

    private void HandleExitResponse(ConfirmExitPacket args)
    {
        //server's 0x4C ack to the query phase. retail's 0x4C is a state-machine signal, not a control-flow
        //trigger — the user's click on the confirmation popup (or its 10s timeout) drives the actual exit.
        //hook left in place so phase 2 can update the popup text on server ack if desired.
    }

    //the logout completed: Exit Game closes the client, and every other logout goes to the login screen
    //the session ended with a logout, not a lost connection
    private bool LoggedOut;

    private void EndLogout()
    {
        LoggedOut = true;

        if (ExitFlow.CompleteLogout())
            Game.Exit();
        else
            Game.Screens.Switch(new LobbyLoginScreen(LobbyStart.ReturningFromWorld));
    }

    private void HandleStateChanged(ConnectionState oldState, ConnectionState newState)
    {
        var connectionEvent = ConnectionEventFor(oldState, newState, RedirectInProgress);

        //a redirect ends when the next connection reaches Login or World, or when its connect fails. After that, a
        //drop surfaces the "Connection lost" popup again
        if ((newState is ConnectionState.Login or ConnectionState.World) || (connectionEvent == ConnectionEvent.Closed))
            RedirectInProgress = false;

        switch (connectionEvent)
        {
            case ConnectionEvent.LoggedOut:
                Interlocked.Exchange(ref PendingConnectionEvent, (int)ConnectionEvent.LoggedOut);

                break;

            //Update decides: in the grace time it is the logout (a server that closes the connection with no Redirect,
            //or a logout redirect that cannot connect), else a lost connection. A logout recorded first stays
            case ConnectionEvent.Closed:
                Interlocked.CompareExchange(
                    ref PendingConnectionEvent,
                    (int)ConnectionEvent.Closed,
                    (int)ConnectionEvent.None);

                break;
        }
    }

    /// <summary>
    ///     What a state change of the connection means to the world screen. Login is the logout redirect (the state goes
    ///     World, Connecting, Login). A redirect closes the old connection first, and that Disconnected is not a lost
    ///     connection. A Disconnected that comes from Connecting during a redirect is a connect to the next server that
    ///     failed: that is a lost connection (BRIG-170), as the lobby screen already treats it.
    /// </summary>
    internal static ConnectionEvent ConnectionEventFor(
        ConnectionState oldState,
        ConnectionState newState,
        bool redirectInProgress)
        => newState switch
        {
            ConnectionState.Login => ConnectionEvent.LoggedOut,
            ConnectionState.Disconnected when !redirectInProgress || (oldState == ConnectionState.Connecting)
                => ConnectionEvent.Closed,
            _ => ConnectionEvent.None
        };

    //--- helpers ---

    internal static Color MapMarkColor(MarkColor color)
    {
        if (color == MarkColor.Invisible)
            return Color.Transparent;

        return LegendColors.Get((int)color);
    }
    #endregion

    //Up=0, Right=1, Down=2, Left=3 — matches server DirectionalRelationTo in tile space
    private static int GetProjectileDirection(int dtx, int dty)
    {
        var absDtx = Math.Abs(dtx);
        var absDty = Math.Abs(dty);

        if (absDtx > absDty)
            return dtx > 0 ? 1 : 3;

        if (absDty > 0)
            return dty < 0 ? 0 : 2;

        return 0;
    }
}