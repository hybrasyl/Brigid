#region
using System.Diagnostics;
using Brigid.Collections;
using Brigid.Controls.Components;
using Brigid.Controls.World.Hud;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Controls.Generic;
using Brigid.Data;
using Brigid.Data.Repositories;
using Brigid.Controls.World.Hud.Panel;
using Brigid.Controls.World.Popups;
using Brigid.Controls.World.Popups.Boards;
using Brigid.Controls.World.Popups.Dialog;
using Brigid.Controls.World.Popups.Options;
using Brigid.Extensions;
using Brigid.Models;
using Brigid.Networking;
using Brigid.Systems;
using Brigid.Systems.Keybinds;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Screens;

public sealed partial class WorldScreen
{
    #region Server Event Wiring
    private void WireServerEvents()
    {
        //player identity
        Game.Connection.OnUserId += HandleUserId;

        //map assembly events
        Game.Connection.OnMapInfo += HandleMapInfo;
        Game.Connection.OnMapData += HandleMapData;
        Game.Connection.OnMapLoadComplete += HandleMapLoadComplete;
        Game.Connection.OnLocationChanged += HandleLocationChanged;

        //entity events
        //worldstate updates (entity add/remove/walk/turn) are wired in chaosgame so they
        //work during world entry before this screen exists. we subscribe here only for
        //screen-specific side effects (hud updates, cache cleanup).
        Game.Connection.OnDisplayAisling += HandleDisplayAisling;
        Game.Connection.OnRemoveEntity += HandleRemoveEntity;
        Game.Connection.OnClientWalkResponse += HandleClientWalkResponse;


        //chat events
        Game.Connection.OnDisplayPublicMessage += HandleDisplayPublicMessage;
        Game.Connection.OnServerMessage += HandleServerMessage;

        //npc dialog/menu
        WorldState.NpcInteraction.DialogChanged += HandleDialogChanged;
        WorldState.NpcInteraction.MenuChanged += HandleMenuChanged;

        //refresh response
        Game.Connection.OnRefreshResponse += HandleRefreshResponse;

        WorldState.Exchange.AmountRequested += HandleExchangeAmountRequested;
        WorldState.Exchange.Closed += HandleExchangeClosed;

        //the level starts that a level-up teaches are saved for the character (BRIG-148)
        WorldState.Attributes.SpanLearned += SavePlayerExperience;

        //board — subscribe to state events
        WorldState.Board.PostListChanged += HandleBoardPostListChanged;
        WorldState.Board.PostViewed += HandleBoardPostViewed;
        WorldState.Board.BoardListReceived += HandleBoardListReceived;
        WorldState.Board.ResponseReceived += HandleBoardResponse;

        //group invite — subscribe to state event
        WorldState.GroupInvite.Received += HandleGroupInviteReceived;

        //profiles
        Game.Connection.OnEditableProfileRequest += HandleEditableProfileRequest;
        Game.Connection.OnSelfProfile += HandleSelfProfile;
        Game.Connection.OnOtherProfile += HandleOtherProfile;

        //animations / effects / sound
        Game.Connection.OnBodyAnimation += HandleBodyAnimation;
        Game.Connection.OnAnimation += HandleAnimation;
        Game.Connection.OnSound += HandleSound;
        Game.Connection.OnCancelCasting += CastingSystem.CancelChant;

        //map transitions
        Game.Connection.OnMapChangePending += HandleMapChangePending;

        //connection details panel. Only the connection half is wired here: WireServerEvents runs from
        //Initialize, and the panel itself does not exist until LoadContent, so its own events are
        //subscribed where it is built.
        Game.Connection.OnEchoReply += HandleEchoReply;

        //logout / disconnect
        Game.Connection.OnExitResponse += HandleExitResponse;
        Game.Connection.StateChanged += HandleStateChanged;
        Game.Connection.OnRedirectReceived += HandleRedirectReceived;

        //health bars
        Game.Connection.OnHealthBar += HandleHealthBar;

        //status effects
        Game.Connection.OnEffect += HandleEffect;

        //light level
        Game.Connection.OnLightLevel += HandleLightLevel;

        //metadata sync — reload metadata consumers after server handshake completes
        Game.OnMetaDataSyncComplete += HandleMetaDataSyncComplete;

        //notepad popups
        Game.Connection.OnDisplayReadonlyNotepad += HandleDisplayReadonlyNotepad;
        Game.Connection.OnDisplayEditableNotepad += HandleDisplayEditableNotepad;

        //world map
        Game.Connection.OnWorldMap += HandleWorldMap;

        //doors
        Game.Connection.OnDoor += HandleDoor;
    }
    #endregion

    #region Exchange Wiring
    // Exchange subscriptions are intentionally layered across ExchangeControl and WorldScreen:
    //   - ExchangeControl subscribes to Started/ItemAdded/GoldSet/Accepted/Closed — updates its own UI
    //   - WorldScreen (WireServerEvents) subscribes to AmountRequested (spawn amount popup) + Closed (screen-level teardown)
    // Closed is intentionally double-subscribed: the control hides itself, the screen runs side effects.
    // Don't collapse them — they serve different layers.
    private void WireExchange()
    {
        Exchange.OnOk += SendExchangeAccept;
        Exchange.OnCancel += SendExchangeCancel;
        Exchange.OnGoldClicked += OpenExchangeGold;
    }

    //after the accept the exchange takes no more offers, so the prompts that add gold or items close
    private void SendExchangeAccept()
    {
        Game.Connection.SendExchangeInteraction(ExchangeRequestType.Accept, WorldState.Exchange.OtherUserId);
        HideExchangePrompts();
    }

    //the window stays until the server answers the cancel (BRIG-168). The prompts that add gold or items close now, because
    //the exchange takes no more offers
    private void SendExchangeCancel()
    {
        Game.Connection.SendExchangeInteraction(ExchangeRequestType.Cancel, WorldState.Exchange.OtherUserId);
        HideExchangePrompts();
    }

    //the gold button opens the gold prompt over the exchange window; its OnConfirm sends SetGold while the exchange is open
    private void OpenExchangeGold()
    {
        GoldDrop.SetViewportBounds(ExchangeBounds);
        GoldDrop.ShowForExchange();
        WorldHud.SetDescription($"Gold( {WorldState.Inventory.Gold} )");
    }

    //an inventory item offered to the exchange: nothing while the exchange takes no offers, or while a swap holds the slot,
    //because the slot can hold another item on the server
    private void OfferToExchange(byte slot)
    {
        if (TradeWindows.Offers(slot))
            Game.Connection.SendExchangeInteraction(ExchangeRequestType.AddItem, WorldState.Exchange.OtherUserId, slot);
    }

    //the window of the exchange that shows, which the prompts of the exchange show over
    private Rectangle ExchangeBounds => TradeWindows.PromptArea(Exchange.Bounds);

    #endregion

    #region NPC Session Wiring
    //the classic session: each step goes through the one reply that can wait (NpcDialogue), as the Dialogue window's
    //steps do, so a hud switch keeps the wait. The session also keeps its own latch for its buttons
    private void WireNpcSession()
    {
        NpcSession.OnClose += CloseNpcDialogue;
        NpcSession.OnTop += () => SendNpcReplyOnce(Dialogue.Top());
        NpcSession.OnNext += () => SendNpcReplyOnce(Dialogue.Next());
        NpcSession.OnPrevious += () => SendNpcReplyOnce(Dialogue.Previous());
        NpcSession.OnOptionSelected += PickNpcOption;
        NpcSession.OnTextSubmit += SubmitNpcText;
        NpcSession.OnProtectedSubmit += (id, password) => SendNpcReplyOnce(Dialogue.SubmitProtected(id, password));

        NpcSession.OnMerchantItemSelected += selectedIndex =>
        {
            if (NpcSession.GetMerchantEntryName(selectedIndex) is { } name)
                SendNpcReplyOnce(Dialogue.PickMerchantEntry(name));
        };

        NpcSession.ListItemBlocked = index => (Dialogue.CurrentMenuType is MenuType.ShowPlayerItems)
                                              && (NpcSession.GetListEntrySlot(index) is { } held)
                                              && Game.Connection.HoldsInventorySlot(held);

        NpcSession.OnListItemSelected += selectedIndex
            => SendNpcReplyOnce(Dialogue.PickListEntry(NpcSession.GetListEntrySlot(selectedIndex), NpcSession.GetListEntryName(selectedIndex)));
    }

    //the Dialogue window of the new hud (BRIG-201)
    private void WireDialogueWindow()
    {
        DialogueWindow.CloseRequested += CloseNpcDialogue;
        DialogueWindow.PreviousRequested += () => SendNpcReplyOnce(Dialogue.Previous());
        DialogueWindow.NextRequested += () => SendNpcReplyOnce(Dialogue.Next());
        DialogueWindow.OptionPicked += PickNpcOption;
        DialogueWindow.TextSubmitted += SubmitNpcText;
        DialogueWindow.ProtectedSubmitted += (id, password) => SendNpcReplyOnce(Dialogue.SubmitProtected(id, password));

        //no server sends a puzzle. The answer of the debug puzzle (Ctrl+P) goes to the debug log
        DialogueWindow.PuzzleAnswered += index => NoticeDebugLog.Write(index is { } picked ? $"[puzzle] option {picked + 1}" : "[puzzle] cancelled");
    }

    //the player closed the dialogue (the classic session or the Dialogue window): the menu state of the NPC ends with
    //it, unless the Merchant or Vault window still shows its list. Only a 0x30 dialogue closes with a packet (the echo of
    //its pursuit and dialog id, 0x3A-dialog-use.md); retail closes a menu (0x2F, the bank and the shop) on the client, and
    //reads a 0x3A there as a step out of range, which can drop the connection
    private void CloseNpcDialogue()
    {
        NpcWindows.OnSessionClosed();
        SendNpcReply(Dialogue.Close());
        Dialogue.End();
    }

    //hides the dialogue in both windows and in the Gold modal with no close: the server ended it, or another window shows
    //the NPC
    private void HideNpcDialogue()
    {
        NpcSession.HideAll();
        DialogueWindow.Hide();
        NpcGold.Hide();
    }

    //an option of the dialogue; on a retail server the text of the option names the list that comes next
    private void PickNpcOption(int index)
    {
        if ((Dialogue.PickOption(index) is not { } reply) || !Dialogue.TryBeginReply())
            return;

        NpcWindows.OnOptionPicked(Dialogue.Choices[index].Text);
        SendNpcReply(reply);
    }

    //a text of the prompt; a Speak dialogue says it in public first
    private void SubmitNpcText(string text)
    {
        var replies = Dialogue.SubmitText(text);

        if ((replies.Count == 0) || !Dialogue.TryBeginReply())
            return;

        foreach (var reply in replies)
            SendNpcReply(reply);
    }

    //a step goes when no reply waits, and then it waits for the answer (NpcDialogue.TryBeginReply)
    private void SendNpcReplyOnce(NpcReply? reply)
    {
        if ((reply is not null) && Dialogue.TryBeginReply())
            SendNpcReply(reply);
    }

    //sends one reply of NpcDialogue
    private void SendNpcReply(NpcReply? reply)
    {
        switch (reply)
        {
            case DialogReply dialog:
                Game.Connection.SendDialogResponse(
                    dialog.ObjectType,
                    dialog.SourceId,
                    dialog.PursuitId,
                    dialog.DialogId,
                    dialog.ArgsType,
                    dialog.Option,
                    dialog.Args?.ToList());

                return;
            case MenuReply menu:
                Game.Connection.SendMenuResponse(menu.ObjectType, menu.SourceId, menu.PursuitId, args: menu.Args?.ToArray());

                return;
            case MenuSlotReply slot:
                Game.Connection.SendMenuResponse(slot.ObjectType, slot.SourceId, slot.PursuitId, slot.Slot);

                return;
            case ItemSlotReply item:
                Game.Connection.SendItemMenuResponse(item.ObjectType, item.SourceId, item.PursuitId, item.Slot);

                return;
            case ClickReply click:
                Game.Connection.ClickEntity(click.SourceId);

                return;
            case SayReply say:
                Game.Connection.SendPublicMessage(say.Text);

                return;
        }
    }

    //the dialogue shows on the new hud in the Gold modal for a gold entry (BRIG-203), else in the Dialogue window; and in
    //the classic session on a classic hud or for a state that the window does not show (a list of the NPC's items)
    private void ShowNpcDialogue()
    {
        var newHud = WorldHud == MainHud;

        //the modal's question is the NPC's text, which gives the gold in the vault; a new entry starts with an empty field
        if (NpcMenuRoute.DialogueInGold(newHud, Dialogue, NpcMenus.GoldEntryShown))
        {
            HideNpcDialogue();
            NpcGold.SetViewportBounds(WorldHud.ViewportBounds);
            NpcGold.ShowForNpc(NpcMenus.GoldEntryShown == MerchantOption.DepositGold ? GoldAction.Deposit : GoldAction.Withdraw, Dialogue.Text);

            return;
        }

        NpcGold.Hide();

        if (NpcMenuRoute.DialogueInWindow(newHud, Dialogue))
        {
            NpcSession.HideAll();
            DialogueWindow.ShowDialogue();
            ApplyNpcPortrait(DialogueWindow.Portrait);

            return;
        }

        DialogueWindow.Hide();

        if (Dialogue.Dialog is { } dialog)
            NpcSession.ShowDialog(dialog);
        else if (Dialogue.Menu is { } menu)
            NpcSession.ShowMenu(menu);

        RenderNpcSessionPortrait();
    }

    //a hud switch moves an open dialogue to the window of the other hud; a list of the classic session stays there
    private void MoveNpcDialogue()
    {
        if (NpcMenuRoute.DialogueMoves(WorldHud == MainHud, DialogueWindow.Visible || NpcGold.Visible, NpcSession.Visible, Dialogue))
            ShowNpcDialogue();
    }
    #endregion

    #region Board/Mail Wiring
    private void WireBoardControls()
    {
        WireBoardView(BoardsModal);
        BoardsModal.SessionEndRequested += () => WorldState.Board.CloseSession();
        BoardsModal.OnClose += () => WorldState.Board.CloseSession();

        DeleteConfirm.OnOk += () =>
        {
            PendingDeleteAction?.Invoke();
            PendingDeleteAction = null;
            DeleteConfirm.Hide();
        };

        DeleteConfirm.OnCancel += () =>
        {
            PendingDeleteAction = null;
            DeleteConfirm.Hide();
        };

        WorldState.Board.SessionClosed += HideAllBoardControls;
        WorldState.Board.SessionOpened += OnBoardSessionOpened;
    }

    //close the other toggle-group panels whenever a board/mail session opens by ANY route (signpost, mailbox, F7),
    //not just the W hotkey. Keys.W keeps the board itself open. A named method (not a lambda) so it can be removed
    //in the teardown, matching the other Board subscriptions.
    private void OnBoardSessionOpened() => ForceCloseOtherTogglePanels(Keys.W);

    private void ToggleSocialStatusPicker()
    {
        if (SocialStatusPicker.Visible)
        {
            SocialStatusPicker.Hide();

            WorldHud.EmoteButton?.IsSelected = false;

            return;
        }

        var emoteBtn = WorldHud.EmoteButton;
        var viewport = WorldHud.ViewportBounds;

        if (emoteBtn is not null)
        {
            SocialStatusPicker.X = emoteBtn.ScreenX - SocialStatusPicker.Width / 2 + emoteBtn.Width / 2;
            SocialStatusPicker.Y = emoteBtn.ScreenY - SocialStatusPicker.Height - 2 + 24;
        } else
        {
            //fallback positioning when no emote button exists
            SocialStatusPicker.CenterHorizontallyIn(viewport);
            SocialStatusPicker.Y = viewport.Y + viewport.Height - SocialStatusPicker.Height;
        }

        if (SocialStatusPicker.X < viewport.X)
            SocialStatusPicker.X = viewport.X;

        if ((SocialStatusPicker.X + SocialStatusPicker.Width) > (viewport.X + viewport.Width))
            SocialStatusPicker.X = viewport.X + viewport.Width - SocialStatusPicker.Width;

        emoteBtn?.IsSelected = true;

        SocialStatusPicker.Show();
    }

    /// <summary>
    ///     Closes all Q/W/E/R toggle panels except the one identified by <paramref name="except" />. Button
    ///     deselection is handled by the OnClose/SessionClosed events the close raises.
    /// </summary>
    private void ForceCloseOtherTogglePanels(Keys except)
    {
        if ((except != Keys.Q) && PauseMenu.Visible)
        {
            OptionsModal.Hide();
            PauseMenu.Hide();
        }

        if ((except != Keys.W) && BoardsModal.Visible)
            WorldState.Board.CloseSession();

        if ((except != Keys.E) && WorldList.Visible)
            WorldList.Close();

        if ((except != Keys.R) && SocialStatusPicker.Visible)
        {
            SocialStatusPicker.Hide();

            WorldHud.EmoteButton?.IsSelected = false;
        }
    }

    private void HideAllBoardControls()
    {
        BoardsModal.Hide();
        MainHud.Windows.Close(HudWindows.Mail);

        //a confirm popup can outlive the session that armed it (closing the board UI while it is up). Drop the
        //pending actions so an OK afterwards can't send a delete against a closed session.
        PendingDeleteAction = null;
        PendingBoardSuccessAction = null;
        DeleteConfirm.Hide();
    }

    /// <summary>
    ///     UIPanel subclass that delegates root-level input events back to WorldScreen.
    ///     Used as the Root panel so the dispatcher's bubble-up terminates with WorldScreen's handlers.
    /// </summary>
    private sealed class WorldRootPanel : UIPanel
    {
        private readonly WorldScreen Screen;

        public WorldRootPanel(WorldScreen screen) => Screen = screen;

        public override void OnKeyDown(KeyDownEvent e) => Screen.OnRootKeyDown(e);
        public override void OnMouseDown(MouseDownEvent e) => Screen.OnRootMouseDown(e);
        public override void OnClick(ClickEvent e) => Screen.OnRootClick(e);
        public override void OnMouseScroll(MouseScrollEvent e) => Screen.OnRootMouseScroll(e);
        public override void OnDoubleClick(DoubleClickEvent e) => Screen.OnRootDoubleClick(e);
        public override void OnDragMove(DragMoveEvent e) => Screen.OnRootDragMove(e);
        public override void OnDragDrop(DragDropEvent e) => Screen.OnRootDragDrop(e);
    }

    //the packets of a board view: the boards modal and the Mail window send the same requests (BRIG-155)
    private void WireBoardView(IBoardView view)
    {
        view.BoardSelected += boardId =>
        {
            BoardReplies.Asked(view);
            Game.Connection.SendBoardInteraction(BoardRequestType.ViewBoard, boardId, startPostId: short.MaxValue);
        };

        view.PostSelected += postId =>
        {
            BoardReplies.Asked(view);
            Game.Connection.SendBoardInteraction(BoardRequestType.ViewPost, view.BoardId, postId, controls: BoardControls.RequestPost);
        };

        view.StepRequested += (currentPostId, forward) =>
        {
            var target = BoardText.StepTarget(currentPostId, forward);
            BoardReplies.Asked(view);

            Game.Connection.SendBoardInteraction(
                BoardRequestType.ViewPost,
                view.BoardId,
                target,
                controls: forward ? BoardControls.NextPage : BoardControls.PreviousPage);
        };

        view.DeleteRequested += postId =>
        {
            var boardId = view.BoardId;

            PendingDeleteAction = () =>
            {
                PendingBoardSuccessAction = () => view.RemovePost(postId);
                Game.Connection.SendBoardInteraction(BoardRequestType.Delete, boardId, postId);
            };

            DeleteConfirm.Show("Delete this post?");
        };

        view.HighlightRequested += postId =>
        {
            PendingBoardSuccessAction = () => view.ToggleHighlight(postId);
            Game.Connection.SendBoardInteraction(BoardRequestType.Highlight, view.BoardId, postId);
        };

        view.LoadMoreRequested += lastPostId =>
        {
            BoardReplies.Asked(view);
            Game.Connection.SendBoardInteraction(BoardRequestType.ViewBoard, view.BoardId, startPostId: lastPostId);
        };

        view.SubmitRequested += (recipient, subject, body) =>
        {
            var boardId = view.BoardId;

            Game.Connection.SendBoardInteraction(
                recipient is null ? BoardRequestType.NewPost : BoardRequestType.SendMail,
                boardId,
                to: recipient,
                subject: subject,
                message: body);

            //re-request the post list — compose stays visible until the server responds
            BoardReplies.Asked(view);
            Game.Connection.SendBoardInteraction(BoardRequestType.ViewBoard, boardId, startPostId: short.MaxValue);
        };
    }

    #endregion

    #region HUD Panel Wiring
    private void WireHudPanels(IWorldHud hud)
    {
        //layout/expand
        if (hud.ChangeLayoutButton is not null)
            hud.ChangeLayoutButton.Clicked += SwapHudLayout;

        if (hud.ExpandButton is not null)
            hud.ExpandButton.Clicked += () => hud.ToggleExpand();

        //action buttons
        //option button toggles the pause menu (Escape/Q also open it); reflects open state via IsSelected
        if (hud.OptionButton is not null)
        {
            hud.OptionButton.Clicked += () =>
            {
                if (PauseMenu.Visible)
                    PauseMenu.Hide();
                else
                {
                    hud.OptionButton!.IsSelected = true;
                    PauseMenu.Show();
                }
            };

            PauseMenu.OnClose += () => hud.OptionButton.IsSelected = false;
        }

        if (hud.HelpButton is not null)
            hud.HelpButton.Clicked += () => HotkeyHelp.Show();

        if (hud.SettingsButton is not null)
            hud.SettingsButton.Clicked += () => OptionsModal.Show(OptionsModalControl.OptionsTab.Settings);

        if (hud.GroupButton is not null)
            hud.GroupButton.Clicked += () =>
            {
                GroupPanel.ShowMembers();
                Game.Connection.RequestSelfProfile();
            };

        if (hud.GroupIndicator is not null)
            hud.GroupIndicator.Clicked += ToggleGroupOpen;

        if (hud.UsersButton is not null)
        {
            hud.UsersButton.Clicked += () =>
            {
                if (WorldList.Visible)
                {
                    WorldList.Hide();

                    return;
                }

                hud.UsersButton!.IsSelected = true;
                WorldList.ExpectList();
                Game.Connection.RequestWorldList();
            };

            WorldList.OnClose += () => hud.UsersButton.IsSelected = false;
        }

        WorldList.OnWhisperRequested += name => WorldHud.ChatInput.FocusWhisperTo(name);

        if (hud.BulletinButton is not null)
        {
            hud.BulletinButton.Clicked += () =>
            {
                hud.BulletinButton!.IsSelected = true;
                RequestBoardList();
            };
        }

        hud.InventoryReactivated += () => RequestStatusBook(StatusBookTab.Equipment);

        if (hud.LegendButton is not null)
            hud.LegendButton.Clicked += () => RequestStatusBook(StatusBookTab.Legend);

        if (hud.ServerBoxButton is not null)
            hud.ServerBoxButton.Clicked += ToggleServerInfo;

        if (hud.TownMapButton is not null)
            hud.TownMapButton.Clicked += () =>
            {
                if (TownMapControl.Visible)
                    TownMapControl.Hide();
                else
                {
                    var player = WorldState.GetPlayerEntity();

                    if (player is not null)
                        TownMapControl.Show(CurrentMapId, player.TileX, player.TileY);
                }
            };

        if (hud.EmoteButton is not null)
            hud.EmoteButton.Clicked += ToggleSocialStatusPicker;

        if (hud.EmoteButton is not null)
            SocialStatusPicker.OnClosed += () => hud.EmoteButton.IsSelected = false;

        if (hud.CharScreenshotButton is not null)
            hud.CharScreenshotButton.Clicked += () => Game.RequestScreenshot();

        if (hud.MailButton is not null)
        {
            hud.MailButton.Clicked += () =>
            {
                hud.MailButton!.IsSelected = true;
                RequestBoardList();
            };
        }

        WireChatInput(hud.ChatInput);

        //slot events
        hud.Inventory.OnSlotClicked += HandleInventorySlotClicked;
        hud.Inventory.OnSlotSwapped += (s, t) => Game.Connection.SwapSlot(PanelType.Inventory, s, t);
        hud.Inventory.OnSlotDroppedOutside += HandleInventoryDropInViewport;
        hud.SkillBook.OnSlotClicked += HandleSkillSlotClicked;
        hud.SkillBook.OnSlotSwapped += (s, t) => Game.Connection.SwapSlot(PanelType.SkillBook, s, t);
        hud.SkillBookAlt.OnSlotClicked += HandleSkillSlotClicked;
        hud.SkillBookAlt.OnSlotSwapped += (s, t) => Game.Connection.SwapSlot(PanelType.SkillBook, s, t);
        hud.SpellBook.OnSlotClicked += HandleSpellSlotClicked;
        hud.SpellBook.OnSlotSwapped += (s, t) => Game.Connection.SwapSlot(PanelType.SpellBook, s, t);
        hud.SpellBook.OnSlotDroppedOutside += HandleSpellSlotDropped;
        hud.SpellBookAlt.OnSlotClicked += HandleSpellSlotClicked;
        hud.SpellBookAlt.OnSlotSwapped += (s, t) => Game.Connection.SwapSlot(PanelType.SpellBook, s, t);
        hud.SpellBookAlt.OnSlotDroppedOutside += HandleSpellSlotDropped;

        //tools (h tab) — page 3 world abilities
        hud.Tools.WorldSkills.OnSlotClicked += HandleSkillSlotClicked;
        hud.Tools.WorldSkills.OnSlotSwapped += (s, t) => Game.Connection.SwapSlot(PanelType.SkillBook, s, t);
        hud.Tools.WorldSpells.OnSlotClicked += HandleSpellSlotClicked;
        hud.Tools.WorldSpells.OnSlotSwapped += (s, t) => Game.Connection.SwapSlot(PanelType.SpellBook, s, t);
        hud.Tools.WorldSpells.OnSlotDroppedOutside += HandleSpellSlotDropped;

        WireAbilityRightClicks(hud.SkillBook);
        WireAbilityRightClicks(hud.SkillBookAlt);
        WireAbilityRightClicks(hud.SpellBook);
        WireAbilityRightClicks(hud.SpellBookAlt);
        WireAbilityRightClicks(hud.Tools.WorldSkills);
        WireAbilityRightClicks(hud.Tools.WorldSpells);

        hud.StatsPanel.OnRaiseStat += stat => Game.Connection.RaiseStat(stat);

        hud.StatsPanel.OnHoverEnter += count => WorldHud.SetDescription($"Level Up Point: {count}");
        hud.StatsPanel.OnHoverExit += () => WorldHud.SetDescription(null);

        hud.Inventory.OnSlotHoverEnter += HandleInventoryHoverEnter;
        hud.Inventory.OnSlotHoverExit += HandleInventoryHoverExit;

        foreach (var panel in new PanelBase[]
                 {
                     hud.Inventory,
                     hud.SkillBook,
                     hud.SkillBookAlt,
                     hud.SpellBook,
                     hud.SpellBookAlt,
                     hud.Tools.WorldSkills,
                     hud.Tools.WorldSpells
                 })
        {
            panel.OnSlotHoverEnter += slot => WorldHud.SetDescription(slot.SlotName);
            panel.OnSlotHoverExit += () => WorldHud.SetDescription(null);
        }

        //large hud: show a tooltip popup (matching the equipment tab's style) when hovering skill/spell slots so the
        //full ability name + level details are visible above the slot
        if (hud is LargeWorldHudControl largeHud)
            foreach (var panel in new PanelBase[]
                     {
                         hud.SkillBook,
                         hud.SkillBookAlt,
                         hud.SpellBook,
                         hud.SpellBookAlt,
                         hud.Tools.WorldSkills,
                         hud.Tools.WorldSpells
                     })
            {
                panel.OnSlotHoverEnter += largeHud.ShowSlotTooltip;
                panel.OnSlotHoverExit += largeHud.HideSlotTooltip;
            }
    }

    private void OpenChatTabEditor(ChatTab? tab)
    {
        ChatTabEditor.SetViewportBounds(WorldHud.ViewportBounds);
        ChatTabEditor.Show(tab);
    }

    //the sends of a chat input; each hud has its own input
    private void WireChatInput(ChatInputControl input)
    {
        input.MessageSent += msg => Game.Connection.SendPublicMessage(msg);
        input.ShoutSent += msg => Game.Connection.SendShout(msg);
        input.WhisperSent += (target, msg) => Game.Connection.SendWhisper(target, msg);
        //the classic F9 prompt changes the same list as the Ignore modal, so the client hides the name too (BRIG-154)
        input.IgnoreAdded += IgnoreAisling;
        input.IgnoreRemoved += UnignoreAisling;
        input.IgnoreListRequested += () => Game.Connection.SendIgnoreRequest();
    }

    //the status book opens on the self profile that the server sends back
    private void RequestStatusBook(StatusBookTab tab)
    {
        SelfProfileRequested = true;
        SelfProfileRequestedTab = tab;
        Game.Connection.RequestSelfProfile();
    }

    /// <summary>
    ///     A click on the player (Alt+click, or a click with the profile click on): on the new HUD the Details window, as a click
    ///     on the player plate (D34; BRIG-156 D-E2), which asks for the self profile when it opens; on a classic HUD the
    ///     status book.
    /// </summary>
    private void OpenOwnProfile()
    {
        if (WorldHud == MainHud)
            MainHud.Windows.Open(HudWindows.Details);
        else
            RequestStatusBook(StatusBookTab.Equipment);
    }

    /// <summary>What the status key (R) does: the classic status picker, or the Community window with its Social tab.</summary>
    internal enum StatusKeyUse
    {
        ClassicPicker,
        OpenCommunity,
        ShowSocialTab,
        CloseCommunity
    }

    /// <summary>
    ///     What R does (BRIG-156 D-E3). On the new HUD the status is on the Social tab of Community: R opens the window there,
    ///     shows the Social tab when the window shows another tab, and closes the window that shows it. On a classic HUD R
    ///     opens and closes the status picker.
    /// </summary>
    internal static StatusKeyUse StatusKeyUseOf(bool onNewHud, bool communityOpen, int shownTab)
        => !onNewHud ? StatusKeyUse.ClassicPicker
            : !communityOpen ? StatusKeyUse.OpenCommunity
            : shownTab != CommunityWindowControl.SOCIAL ? StatusKeyUse.ShowSocialTab
            : StatusKeyUse.CloseCommunity;

    private void UseStatusKey()
    {
        var onNewHud = WorldHud == MainHud;
        var communityOpen = onNewHud && MainHud.Windows.PanelFor(HudWindows.Community).Visible;

        switch (StatusKeyUseOf(onNewHud, communityOpen, CommunityWindow.ShownTab))
        {
            case StatusKeyUse.ClassicPicker:
                ForceCloseOtherTogglePanels(Keys.R);
                ToggleSocialStatusPicker();

                break;

            case StatusKeyUse.OpenCommunity:
                MainHud.Windows.Open(HudWindows.Community);

                break;

            case StatusKeyUse.ShowSocialTab:
                CommunityWindow.Opened();

                break;

            case StatusKeyUse.CloseCommunity:
                MainHud.Windows.Close(HudWindows.Community);

                break;
        }
    }

    /// <summary>
    ///     Shows <paramref name="toast" /> on the new HUD (BRIG-162). While a classic HUD shows, or when the player turned
    ///     toasts or the toast's source off, the text goes to the System chat tab, so the event is not lost.
    /// </summary>
    private void ShowToast(Toast toast)
    {
        if ((WorldHud == MainHud) && ClientSettings.ShowsToast(toast.Source))
            MainHud.Toasts.Add(toast);
        else
            ToastToChat(toast);
    }

    //a toast that the new HUD does not show goes to the System chat tab
    private static void ToastToChat(Toast toast) => WorldState.Chat.Add(ChatChannel.System, toast.Text, TextColors.System);

    /// <summary>The new HUD's own controls; its legacy panels are the classic HUD's, which WireHudPanels wired.</summary>
    private void WireMainHud()
    {
        MainHud.ServerBoxClicked += ToggleServerInfo;
        MainHud.MailClicked += () => OpenMailOn(MailOpenTarget.Inbox);

        //the player plate opens and closes the Details window (BRIG-151)
        MainHud.PlateClicked += () => MainHud.Windows.Toggle(HudWindows.Details);

        //the windowed chat box and focused chat (BRIG-216) come back as the player left them, before the saves are wired.
        //Focused chat makes the world shorter, so the camera and the popups go to the new viewport; the menus of the chat
        //box close, because their buttons move
        if (ClientSettings.ChatBoxPlace is { } chatPlace)
            MainHud.ChatBox.MoveTo(new Point(chatPlace.X, chatPlace.Y));

        MainHud.SetChatFocused(ClientSettings.ChatFocused);
        MainHud.ChatFocusChanged += focused =>
        {
            ClientSettings.ChatFocused = focused;
            ClientSettings.Save();
            EmoteMenu.Hide();
            ChatTabMenu.Hide();

            if (WorldHud == MainHud)
                PlaceForViewport();
        };
        MainHud.ChatBox.Moved += place =>
        {
            ClientSettings.ChatBoxPlace = (place.X, place.Y);
            ClientSettings.Save();
        };
        MainHud.ChatBox.EmotesRequested += anchor => EmoteMenu.ShowGroups(anchor, PlayEmote);
        WireChatInput(MainHud.ChatInput);

        //the chat box opens as the player left it
        var chatBox = MainHud.ChatBox;
        chatBox.SetCustomTabs(ClientSettings.ChatTabs);
        chatBox.Select(ClientSettings.SelectedChatTab);
        chatBox.SetCollapsed(ClientSettings.ChatBoxHidden);

        chatBox.StateChanged += () =>
        {
            ClientSettings.SelectedChatTab = chatBox.SelectedTabName;
            ClientSettings.ChatBoxHidden = chatBox.IsCollapsed;
            ClientSettings.ChatTabs = chatBox.CustomTabs;
            ClientSettings.Save();
        };

        //the + button and the menu of a custom tab open the editor; the box changes its tabs on the editor's OK
        chatBox.AddTabRequested += () => OpenChatTabEditor(null);

        chatBox.TabMenuRequested += (tab, x, y) => ChatTabMenu.Show(x, y, tab, () => OpenChatTabEditor(tab), () => chatBox.RemoveCustomTab(tab));
        ChatTabEditor.Confirmed += chatBox.Apply;

        //the hotbar uses an entry as a click on its book or inventory slot (BRIG-146)
        MainHud.HotbarStrip.UseRequested += UseHotbarEntry;
        MainHud.HotbarStrip.DetailsRequested += ShowHotbarDetails;

        //each button does what its key does; group is the open and closed toggle (D18), and a right click opens its window
        var windows = MainHud.Windows;

        var abilities = new AbilitiesWindowControl(
            WorldState.SkillBook,
            WorldState.SpellBook,
            WorldState.Attributes,
            () => WorldState.AbilityMetadata,
            wedges: MainHud.AbilityWedges);
        abilities.UseRequested += UseAbility;
        abilities.DetailsRequested += ShowAbilityDetails;
        windows.BindPanel(HudWindows.Abilities, abilities);

        var inventory = new InventoryWindowControl(WorldState.Inventory, WorldState.Attributes, locked: () => Game.Connection.InventoryLocked);
        InventoryWindow = inventory;
        WireInventoryWindow(inventory);

        //the window button also selects the hidden classic inventory, as A does, until the post-merge keybind fix of
        //BRIG-127 (the number keys use the hotbar, BRIG-146). The lists close with the window. The panel and the movable
        //window are one inventory: the panel that opens (A, the window button, the dock button) closes the window
        windows.BindPanel(
            HudWindows.Inventory,
            inventory,
            () =>
            {
                SelectHiddenInventory();
                InventorySwitch.Close();
            },
            InventoryLists.Hide);

        //the movable inventory window (BRIG-186): the same content in its window form, above the panels
        var movable = new InventoryWindowControl(
            WorldState.Inventory,
            WorldState.Attributes,
            locked: () => Game.Connection.InventoryLocked,
            form: InventoryForm.Window);
        MovableInventoryContent = movable;
        WireInventoryWindow(movable);

        MovableInventory = new HudFloatingWindow(
            "movable_inventory_window",
            HudWindows.Inventory.Name,
            MainHudLayout.MovableInventorySize,
            docks: true,
            MainHudLayout.MovableInventoryTitleClear);

        MovableInventory.SetContent(movable);
        MainHud.AddFloatingWindow(MovableInventory);

        InventorySwitch = new MovableInventorySwitch(windows, MovableInventory, ClientSettings.MovableInventoryOpen, ClientSettings.MovableInventoryPlace);
        InventorySwitch.SettingsChanged += () =>
        {
            ClientSettings.MovableInventoryOpen = InventorySwitch.RemembersOpen;
            ClientSettings.MovableInventoryPlace = InventorySwitch.Place;
            ClientSettings.Save();
        };
        InventorySwitch.WindowShown += SelectHiddenInventory;
        InventorySwitch.WindowHidden += InventoryLists.Hide;
        MovableInventory.CloseRequested += () => InventorySwitch.Close();
        MovableInventory.DockRequested += InventorySwitch.Dock;
        windows.PanelFor(HudWindows.Inventory).AddTitleButton("float", ThemeRoles.IconPanelFloat, ButtonTooltip.Text("Float")).Clicked += InventorySwitch.Float;
        InventorySwitch.Restore();

        //the Trade window (BRIG-199): it opens with an exchange and closes with it (OpenTradeWindow, CloseTradeWindow)
        TradeContent = new TradeWindowControl(WorldState.Exchange, () => WorldState.PlayerName);
        TradeContent.AcceptRequested += SendExchangeAccept;
        TradeContent.CancelRequested += SendExchangeCancel;
        TradeContent.GoldRequested += OpenExchangeGold;
        TradeContent.ItemOffered += OfferToExchange;
        TradeContent.HoverChanged += name => ShowWindowTooltip(TradeContent, name is null ? null : () => [TooltipLine.Themed(name, ThemeRoles.Text)]);

        TradeWindow = HudFloatingWindow.Fixed("trade_window", "Trade", MainHudLayout.TradeSize);
        TradeWindow.SetContent(TradeContent);
        MainHud.AddFloatingWindow(TradeWindow);
        TradeWindows = new TradeWindowSwitch(
            WorldState.Exchange,
            TradeWindow,
            TradeContent,
            InventorySwitch,
            () =>
            {
                if (!Exchange.Visible)
                    Exchange.ShowCurrent();
            },
            () => Exchange.Hide(),
            () => WorldHud == MainHud,
            Game.Connection.HoldsInventorySlot);

        //the NPC windows (BRIG-198): their rules, and the menu state of the NPC that their requests go to
        NpcWindows = new NpcWindowSwitch(
            windows,
            NpcMenus,
            () => NpcSession.Visible || DialogueWindow.Visible || NpcGold.Visible,
            () => MovableInventory.Visible,
            slot => WorldState.Inventory.GetSlot(slot).Name);

        //the Merchant window: its tabs, buys and sells
        MerchantWindow = new MerchantWindowControl(NpcMenus.CanShow);
        MerchantWindow.TabRequested += kind => SendNpcMenuStep(NpcMenus.Request(MerchantRequest.Show(kind)));
        MerchantWindow.BuyRequested += name => SendNpcMenuStep(NpcMenus.Request(MerchantRequest.PickName(MerchantListKind.Buy, name)));
        MerchantWindow.SellRequested += slot => OfferInventorySlot(MerchantListKind.Sell, slot);
        MerchantWindow.HoverChanged += entry => ShowStockTooltip(MerchantWindow, entry);
        windows.BindPanel(HudWindows.Merchant, MerchantWindow, closed: () => CloseNpcWindow(HudWindows.Merchant));

        //the Vault window: withdraws, deposits and the gold; the view is kept in the settings
        //D and W wait while the Gold modal asks the amount of the last one
        VaultWindow = new VaultWindowControl(option => !NpcGold.Visible && NpcMenus.CanRequestOption(option));
        VaultWindow.WithdrawRequested += name => SendNpcMenuStep(NpcWindows.Withdraw(name));
        VaultWindow.DepositRequested += slot => OfferInventorySlot(MerchantListKind.Deposit, slot);
        VaultWindow.GoldRequested += option => SendNpcMenuStep(NpcMenus.RequestOption(option));
        VaultWindow.HoverChanged += entry => ShowStockTooltip(VaultWindow, entry);
        VaultWindow.ViewChanged += iconView =>
        {
            ClientSettings.VaultIconView = iconView;
            ClientSettings.Save();
        };
        VaultWindow.SetIconView(ClientSettings.VaultIconView);
        windows.BindPanel(HudWindows.Vault, VaultWindow, closed: () => CloseNpcWindow(HudWindows.Vault));
        //each NPC window has the up arrow beside its swap button and X: back to the NPC's main menu. It comes first, so the
        //Vault's buttons go at its left
        foreach (var npcWindow in HudWindows.NpcWindows)
            windows.PanelFor(npcWindow).AddTitleButton("main_menu", ThemeRoles.IconPanelMainMenu, ButtonTooltip.Text("Main menu")).Clicked += () => ReturnToNpcMainMenu(npcWindow);

        VaultWindow.AddTitleButtons(windows.PanelFor(HudWindows.Vault));

        //the NPC list window: learn, forget and the other item lists; a tab asks for its list, and a pick goes on the list
        //that shows
        NpcListWindow = new NpcListWindowControl(NpcMenus.CanShow, WorldState.SkillBook, WorldState.SpellBook, WorldState.Inventory);
        NpcListWindow.TabRequested += kind => SendNpcMenuStep(NpcMenus.Request(MerchantRequest.Show(kind)));
        NpcListWindow.Picked += PickNpcListEntry;
        NpcListWindow.ItemDropped += slot => OfferInventorySlot(NpcListWindow.ShownKind, slot);
        windows.BindPanel(HudWindows.NpcList, NpcListWindow, closed: () => CloseNpcWindow(HudWindows.NpcList));

        var equipment = new EquipmentWindowControl(WorldState.Equipment, WorldState.Attributes);
        EquipmentWindow = equipment;
        equipment.UnequipRequested += Game.Connection.Unequip;
        equipment.EquipRequested += slot => Game.Connection.UseItem(slot);
        equipment.HoverChanged += slot => ShowEquipmentWindowTooltip(equipment, slot);
        equipment.PinsChanged += SavePersonalViewPins;
        windows.BindPanel(HudWindows.Equipment, equipment);

        //the Details window asks for the self profile when it opens, so its facts and the legend are fresh; the reply
        //does not open the status book
        var details = new DetailsWindowControl(WorldState.SelfProfile, WorldState.Attributes, WorldState.Activity, MainHud.Tooltip);
        details.RaiseRequested += Game.Connection.RaiseStat;
        details.ProfileTextRequested += () => SelfProfileTextEditor.Show(WorldState.SelfProfile.ProfileText);
        windows.BindPanel(HudWindows.Details, details, Game.Connection.RequestSelfProfile, details.ClearPending);

        //the book in the title row of Details opens Legend, which asks for the self profile too, so its marks are fresh.
        //Legend shows another player's marks after Inspect's L, and then asks for nothing; its close shows the player's
        //own again. Legend is a large panel, so it closes Inspect: its X opens Inspect again
        LegendWindow = new LegendWindowControl(WorldState.SelfProfile);
        var legendPanel = windows.PanelFor(HudWindows.Legend);
        windows.BindPanel(
            HudWindows.Legend,
            LegendWindow,
            () =>
            {
                if (!LegendWindow.ShowsOther)
                    Game.Connection.RequestSelfProfile();
            },
            () =>
            {
                LegendReturnsToInspect = LegendWindow.ShowsOther;
                LegendWindow.ShowOwn();
                legendPanel.SetTitle(HudWindows.Legend.Name);
            });

        //the host closes the panel before this handler runs, so the close action above has set the flag
        legendPanel.CloseRequested += _ =>
        {
            if (LegendReturnsToInspect)
                windows.Open(HudWindows.Inspect);
        };

        //Inspect (BRIG-196): another player's profile, which a click on the aisling asks for; Reputation: the standings
        InspectWindow = new InspectWindowControl();
        InspectWindow.LegendRequested += profile =>
        {
            LegendWindow.ShowOther(profile.LegendMarks);
            legendPanel.SetTitle($"Legend: {profile.Name}");
            windows.Open(HudWindows.Legend);
        };
        InspectWindow.GroupRequested += name => Game.Connection.SendGroupInvite(ClientGroupSwitch.TryInvite, name);
        windows.BindPanel(HudWindows.Inspect, InspectWindow);
        InspectWindow.AddTitleButtons(windows.PanelFor(HudWindows.Inspect));
        windows.BindPanel(HudWindows.Reputation, new ReputationWindowControl());

        //the placeholder windows (BRIG-152): the layout of each wireframe, with no server data yet. Crafting keeps the
        //panel's line that says the window is not built
        windows.BindPanel(HudWindows.Mastery, PlaceholderWindowControl.Mastery());
        windows.BindPanel(HudWindows.Achievements, PlaceholderWindowControl.Achievements());
        windows.BindPanel(HudWindows.Quests, PlaceholderWindowControl.QuestLog());
        WireEventsWindow(windows);

        //Group Recruitment and the unit frames (BRIG-200); the classic HUDs keep the group window
        GroupRecruitment = new GroupRecruitmentWindowControl(WorldState.Group);
        GroupRecruitment.Submitted += SendGroupBox;
        GroupRecruitment.RemoveRequested += RemoveGroupBox;
        GroupRecruitment.JoinRequested += name => Game.Connection.SendGroupInvite(ClientGroupSwitch.RequestToJoin, name);
        GroupRecruitment.KickRequested += KickGroupMember;
        GroupRecruitment.ListShown += RefreshGroup;
        GroupRecruitment.CloseRequested += () => windows.Close(HudWindows.GroupRecruitment);
        windows.BindPanel(HudWindows.GroupRecruitment, GroupRecruitment);

        var frames = MainHud.GroupFrames;
        frames.FoldChanged += folded =>
        {
            ClientSettings.GroupFramesFolded = folded;
            ClientSettings.Save();
        };
        frames.RecruitmentRequested += ToggleGroupRecruitment;
        frames.MenuRequested += (name, x, y) => ShowPlayerMenu(PlayerTarget(name, AislingOnScreen(name)), x, y);

        windows.BindWindow(HudWindows.Menu, TogglePauseMenu, () => PauseMenu.Visible);
        WireMailWindow(windows);
        //the Community window (BRIG-154): the Social tab asks for the list when it shows; Friends, Family and Ignore open
        //their modals
        CommunityWindow = new CommunityWindowControl(
            WorldState.WorldList,
            MainHud.Tooltip,
            OnHybrasyl,
            () => WorldState.PlayerName,
            WorldState.Social);
        CommunityWindow.FriendsRequested += OpenFriendsModal;
        CommunityWindow.FamilyRequested += OpenFamilyModal;
        CommunityWindow.IgnoreRequested += OpenIgnoreModal;
        CommunityWindow.ListRequested += Game.Connection.RequestWorldList;
        CommunityWindow.StatusChanged += SetSocialStatus;
        CommunityWindow.WhisperRequested += name => WorldHud.ChatInput.FocusWhisperTo(name);
        CommunityWindow.PlayerMenuRequested += (name, x, y) => ShowPlayerMenu(PlayerTarget(name, AislingOnScreen(name)), x, y);
        CommunityWindow.ShowStatus(WorldState.SocialStatus);
        windows.BindPanel(HudWindows.Community, CommunityWindow, CommunityWindow.Opened);
        //the Map window (BRIG-202) takes the place of the classic town map on the new HUD
        MapWindow = new MapWindowControl(() => WorldState.GetPlayerEntity() is { } player ? (player.TileX, player.TileY) : null);
        windows.BindPanel(HudWindows.Map, MapWindow, RefreshMapWindow);

        windows.BindWindow(
            HudWindows.Group,
            ToggleGroupOpen,
            () => WorldState.UserOptions[GROUP_OPEN_OPTION],
            OpenGroupWindow,
            () =>
            [
                TooltipLine.Themed(WorldState.UserOptions[GROUP_OPEN_OPTION] ? "Group: open" : "Group: closed", ThemeRoles.Text),
                TooltipLine.Themed(
                    $"Right click or {KeybindCatalog.Format(Keybinds.Effective(CommandId.World_GroupPanel))}: Group Recruitment",
                    ThemeRoles.TextDisabled)
            ]);
        windows.BindWindow(HudWindows.Screenshot, Game.RequestScreenshot);

        //the Help window (BRIG-153) shows its topic again at each open, so the keys topic shows the keys now
        HelpWindow = new HelpWindowControl(HelpTopics.All());
        windows.BindPanel(HudWindows.Help, HelpWindow, HelpWindow.ShowAgain, HelpWindow.EndTyping);
    }

    //the Events window (BRIG-211). A retail server has no quest log, so the Quests button opens Events, which asks for the
    //self profile when it opens, as Details does, so that the states follow the marks now. A Hybrasyl server has a quest
    //log, and Events is its world and seasonal events, so the Quest Log and Events link to each other in one place
    private void WireEventsWindow(HudWindowHost windows)
    {
        EventsWindow = new EventsWindowControl(WorldState.Events, listsEntries: !OnHybrasyl);
        EventsWindow.RowClicked += (entry, state) => EventMetadataDetails.ShowEntry(entry, state, WorldHud.ViewportBounds);

        if (OnHybrasyl)
        {
            windows.BindPanel(HudWindows.Events, EventsWindow);
            windows.LinkPanels(HudWindows.Quests, HudWindows.Events);

            return;
        }

        windows.BindPanel(HudWindows.Events, EventsWindow, Game.Connection.RequestSelfProfile);
        windows.ButtonOpens(HudWindows.Quests, HudWindows.Events);
    }

    //the town map of the current map in the Map window, while it is open; a map with no town map shows "No map". The
    //window keeps the image of its map over a close, and lets it go at a change of map while it is closed
    private void RefreshMapWindow()
    {
        if (!MainHud.Windows.PanelFor(HudWindows.Map).Visible)
        {
            MapWindow.Release();

            return;
        }

        var (width, height) = (MapFile?.Width ?? 0, MapFile?.Height ?? 0);
        MapWindow.ShowMap((CurrentMapId, width, height), () => TownMapImage.Load(CurrentMapId, width, height), CurrentMapName);
    }

    //the inventory of the new hud opened: select the hidden classic inventory, as A does. Nothing while a classic hud shows,
    //where the end of a trade can open it, so that the classic hud keeps its tab
    private void SelectHiddenInventory()
    {
        if (WorldHud == MainHud)
            MainHud.ShowTab(HudTab.Inventory);
    }

    //the swaps of a compact go out together and lock the inventory; a drag of an inventory item ends, because its slot
    //can now hold another item on the server
    private void CompactInventory(IReadOnlyList<(byte From, byte To)> moves)
    {
        if (Game.Connection.CompactInventory(moves) && HoldsInventoryItem(InputDispatcher.Instance?.ActiveDragPayload))
            InputDispatcher.Instance!.CancelDrag();
    }

    /// <summary>True for the payload of a drag that names an inventory slot: an item of the Inventory window or of the classic inventory.</summary>
    internal static bool HoldsInventoryItem(object? payload)
        => payload is ItemDragPayload or SlotDragPayload { SourcePanel: HudTab.Inventory };

    //group open and closed, from the indicator of each hud: through UserOptions.Toggle, so the F4 settings panel and the
    //status book indicator stay in step
    private void ToggleGroupOpen() => WorldState.UserOptions.Toggle(GROUP_OPEN_OPTION);

    //the board list, where the mail is, for the board view of the hud that shows: the mail button of each hud, the
    //bulletin button and F7 of a classic hud, and the Mail window
    private void RequestBoardList()
    {
        BoardReplies.Asked(BoardView);
        Game.Connection.SendBoardInteraction(BoardRequestType.BoardList);
    }

    //the Mail window (BRIG-155) in place of the boards modal on the new HUD. It asks for the board list for its boxes; the
    //server's board or post opens it. Its close ends the board session, as the close of the modal does
    private void WireMailWindow(HudWindowHost windows)
    {
        MailWindow = new MailWindowControl(() => WorldState.PlayerName, () => IsGameMaster);
        WireBoardView(MailWindow);
        MailWindow.BoardListRequested += RequestBoardList;
        MailWindow.OpenRequested += () => windows.Open(HudWindows.Mail);
        windows.BindPanel(HudWindows.Mail, MailWindow, MailWindow.Opened, CloseMailWindow);
        WireDiaryWindow(windows);
    }

    //the Diary window (BRIG-155, BRIG-183): its title button and the Mail window's put each in the place of the other,
    //and the Note or Journal title button at the left end changes between the notes and the journals; M opens a new mail
    //with the journal or the note. Alt+J and Start Journal in
    //focused chat start and stop the chat recording. A delete, and a leave of a changed note, ask first; the question
    //closes with the window
    private void WireDiaryWindow(HudWindowHost windows)
    {
        DiaryWindow = new DiaryWindowControl();
        windows.BindPanel(HudWindows.Diary, DiaryWindow, DiaryWindow.Opened, CloseDiaryWindow);
        DiaryWindow.BindModeButton(
            windows.PanelFor(HudWindows.Diary).AddTitleTextButton("diary_mode", "Note", ButtonTooltip.Text("Notes"), atLeft: true, width: MainHudLayout.DIARY_MODE_WIDTH));
        DiaryWindow.MailRequested += (subject, body) =>
        {
            MailWindow.OpenWithDraft(subject, body);
            windows.Switch(HudWindows.Diary, HudWindows.Mail);
        };
        windows.LinkPanels(HudWindows.Mail, HudWindows.Diary);

        Recorder = new JournalRecorder(WorldState.Chat);
        Recorder.Changed += () =>
        {
            DiaryWindow.SetRecording(Recorder.Journal);
            MainHud.ChatBox.ShowsRecording = Recorder.IsRecording;
        };

        DiaryWindow.Asked += (title, question, ok) =>
        {
            PendingDiaryAction = ok;
            DiaryConfirm.Show(title, question);
        };

        DiaryWindow.QuestionWithdrawn += () =>
        {
            PendingDiaryAction = null;
            DiaryConfirm.Hide();
        };

        DiaryConfirm.OnOk += () =>
        {
            var ok = PendingDiaryAction;
            PendingDiaryAction = null;
            DiaryConfirm.Hide();
            ok?.Invoke();
        };

        DiaryConfirm.OnCancel += () =>
        {
            PendingDiaryAction = null;
            DiaryConfirm.Hide();
        };

        MainHud.ChatBox.JournalToggled += ToggleRecording;
    }

    private void CloseDiaryWindow()
    {
        DiaryWindow.Closed();
        PendingDiaryAction = null;
        DiaryConfirm.Hide();
    }

    //Alt+J and Start Journal: the chat recording starts in a journal of the character that plays, or stops
    //a recording starts only after the first display of the player, as the other character files: before it, the folder
    //can be the last character's, and the name is empty
    private void ToggleRecording()
    {
        if (Recorder.IsRecording || (CanStartRecording(CharacterFolderReady, WorldState.PlayerName) && DataContext.LocalPlayerSettings.IsInitialized))
            Recorder.Toggle(new DiaryStore(DataContext.LocalPlayerSettings.CharacterFolder, WorldState.PlayerName));
    }

    internal static bool CanStartRecording(bool characterFolderReady, string playerName) => characterFolderReady && !string.IsNullOrEmpty(playerName);

    private void CloseMailWindow()
    {
        MailWindow.Closed();

        if (WorldState.Board.IsSessionOpen)
            WorldState.Board.CloseSession();
    }

    //the Mail window on a box: the mail box of the top bar on the Inbox, F7 on the first board
    private void OpenMailOn(MailOpenTarget target)
    {
        MailWindow.OpenOn(target);
        MainHud.Windows.Open(HudWindows.Mail);
    }

    //the connection details, from the server box of each hud
    private void ToggleServerInfo()
    {
        if (ServerInfo.Visible)
        {
            ServerInfo.Hide();

            return;
        }

        RefreshServerInfo();
        ServerInfo.Show();
        SendEchoProbe();
    }

    //both legacy huds: a board can close while the hud that opened it is hidden
    private void ResetBulletinButtonSelection()
    {
        SmallHud.BulletinButton?.IsSelected = false;
        LargeHud.BulletinButton?.IsSelected = false;
    }

    private void ResetMailButtonSelection()
    {
        SmallHud.MailButton?.IsSelected = false;
        LargeHud.MailButton?.IsSelected = false;
    }

    //'/': the classic and the large hud; nothing while the new hud shows
    private void SwapHudLayout()
    {
        if (HudSwitch.Swap())
            ActivateHud(HudFor(HudSwitch.Active));
    }

    //shift+/: the new hud, and back to the hud that showed before it
    private void ToggleMainHud()
    {
        HudSwitch.ToggleMain();
        ActivateHud(HudFor(HudSwitch.Active));
    }

    private IWorldHud HudFor(HudLayout layout)
        => layout switch
        {
            HudLayout.Classic => SmallHud,
            HudLayout.Large   => LargeHud,
            HudLayout.Main    => MainHud,
            _                 => throw new UnreachableException()
        };

    //the panel and the movable window of the inventory raise the same events, and the world screen does the same with each
    private void WireInventoryWindow(InventoryWindowControl window)
    {
        window.UseRequested += UseOrOfferInventorySlot;
        window.SwapRequested += (from, to) => Game.Connection.SwapSlot(PanelType.Inventory, from, to);
        window.CompactRequested += CompactInventory;
        window.HoverChanged += slot => ShowInventoryWindowTooltip(window, slot);
        window.ListRequested += OpenInventoryList;
        window.UnequipRequested += Game.Connection.Unequip;
        window.StockDropped += name => SendNpcMenuStep(NpcWindows.Withdraw(name));
    }

    //a double click on an item of the inventory uses it, or offers it while the Merchant window shows its Sell tab, the
    //Vault window shows, or the NPC list window shows a list of the player's items
    private void UseOrOfferInventorySlot(byte slot)
    {
        switch (NpcMenuRoute.DoubleClickOf(
                    NpcWindows.Shows(HudWindows.Merchant),
                    MerchantWindow.ShownTab,
                    NpcWindows.Shows(HudWindows.Vault),
                    NpcWindows.Shows(HudWindows.NpcList) && NpcListWindow.TakesInventoryItems))
        {
            case InventoryDoubleClick.Sell:
                OfferInventorySlot(MerchantListKind.Sell, slot);

                break;
            case InventoryDoubleClick.Deposit:
                OfferInventorySlot(MerchantListKind.Deposit, slot);

                break;
            case InventoryDoubleClick.Pick:
                OfferInventorySlot(NpcListWindow.ShownKind, slot);

                break;
            default:
                HandleInventorySlotClicked(slot);

                break;
        }
    }

    //an offer of an inventory slot that a swap does not hold (a sell, a deposit, or a pick on a list of the player's items):
    //the pick when its list shows, else the option that opens the list first. An item that the list that shows does not
    //name is refused on the orange bar
    private void OfferInventorySlot(MerchantListKind kind, byte slot)
    {
        if (Game.Connection.HoldsInventorySlot(slot))
            return;

        if (NpcWindows.Refuses(kind, slot))
        {
            var refusal = kind switch
            {
                MerchantListKind.Sell => "The merchant does not buy that item.",
                MerchantListKind.Deposit => "The vault does not take that item.",
                _ => "The NPC does not take that item."
            };

            WorldState.Chat.Add(ChatChannel.System, refusal, TextColors.System);

            return;
        }

        SendNpcMenuStep(NpcWindows.Offer(kind, slot));
    }

    //a step of the menu state goes to the NPC of the last menu, in the reply form that the step names
    private void SendNpcMenuStep(MerchantStep? step)
    {
        if (step is not { } send)
            return;

        switch (send.Kind)
        {
            case MerchantStepKind.Option:
                Game.Connection.SendMenuResponse(NpcMenuSourceType, NpcMenuSourceId, send.Pursuit, args: send.Text is { } args ? [args] : null);

                break;
            case MerchantStepKind.Name:
                Game.Connection.SendMenuResponse(NpcMenuSourceType, NpcMenuSourceId, send.Pursuit, args: [send.Text ?? string.Empty]);

                break;
            case MerchantStepKind.ItemSlot:
                Game.Connection.SendItemMenuResponse(NpcMenuSourceType, NpcMenuSourceId, send.Pursuit, send.SlotNumber);

                break;
            case MerchantStepKind.Slot:
                Game.Connection.SendMenuResponse(NpcMenuSourceType, NpcMenuSourceId, send.Pursuit, send.SlotNumber);

                break;
        }
    }

    //the stock row under the pointer in the Merchant or Vault window shows its tooltip
    private void ShowStockTooltip(UIElement window, MerchantStockEntry? entry)
        => ShowWindowTooltip(window, entry is null ? null : () => MerchantStock.TooltipLines(entry));

    //the Merchant or Vault window closed (its X, a map change, a hud switch): retail closes a merchant list on the client
    //with no packet, so the window sends nothing. The switch ends its list, and the menu state when nothing of the NPC
    //shows
    private void CloseNpcWindow(HudWindow window)
    {
        VaultWindow.EndTyping();
        NpcWindows.OnWindowClosed(window);
    }

    //the up arrow of an NPC window: the window closes and the NPC is clicked, as retail's Top does, so its main menu shows
    //in the dialogue
    private void ReturnToNpcMainMenu(HudWindow window)
    {
        MainHud.Windows.Close(window);
        Game.Connection.ClickEntity(NpcMenuSourceId);
    }

    //an NPC window shows a list in place of the dialogue (D51): the dialogue hides, and the panel takes the NPC's name
    private HudPanel PrepareNpcPanel(HudWindow window, DALib.Networking.Packets.Server.NpcMenuPacket menu)
    {
        HideNpcDialogue();

        var panel = MainHud.Windows.PanelFor(window);
        panel.SetTitle(menu.Name.Length > 0 ? menu.Name : window.Name);

        return panel;
    }

    //a double click on an entry of the NPC list window: a pick of the player's items goes as an offer of that slot, every
    //other pick through the menu state, which opens the list again when the server's follow-up menus ended it. A list that
    //no option opens again closes, so that its entries do not stay with nothing to do
    private void PickNpcListEntry(MerchantRequest request)
    {
        if (NpcListWindow.TakesInventoryItems)
        {
            OfferInventorySlot(request.Kind, request.Slot);

            return;
        }

        if (NpcWindows.ListEnded(request.Kind))
            MainHud.Windows.Close(HudWindows.NpcList);
        else
            SendNpcMenuStep(NpcMenus.Request(request));
    }

    //every other list on the new hud (learn, forget, repair, another item list): the NPC list window shows it in place of
    //the dialogue (D51). The same list again from the same NPC keeps its scroll
    private void ShowNpcList(DALib.Networking.Packets.Server.NpcMenuPacket menu)
    {
        if (NpcMenus.ListShown is not { } kind)
            return;

        var opens = !PrepareNpcPanel(HudWindows.NpcList, menu).Visible;
        var keepPlace = !opens && !NpcWindows.SourceChanged && NpcListWindow.IsSameList(kind, NpcMenus.ListShownPursuit);
        NpcListWindow.Show(kind, NpcMenus.ListShownPursuit, menu.Menu, (MenuType)(byte)menu.MenuType, keepPlace);

        if (opens)
            NpcWindows.Open(HudWindows.NpcList);
    }

    //a withdraw or deposit list of a bank on the new hud: the Vault window shows it in place of the dialogue (D51), and the
    //withdraw list fills the items. Another NPC's vault starts with no filter and no items. Returns true when the window
    //opened
    private bool ShowVault(DALib.Networking.Packets.Server.NpcMenuPacket menu)
    {
        var opens = !PrepareNpcPanel(HudWindows.Vault, menu).Visible;
        var fresh = opens || NpcWindows.SourceChanged;

        if (fresh)
        {
            VaultWindow.ClearFilter();
            VaultWindow.ForgetItems();
        }

        if (opens)
            NpcWindows.Open(HudWindows.Vault);

        if (NpcMenus.ListShown == MerchantListKind.Withdraw)
            VaultWindow.ShowItems(MerchantStock.Build(menu.Menu), keepPlace: !fresh);

        return opens;
    }

    //a buy or sell list of a shop on the new hud: the Merchant window shows it in place of the dialogue (D51), beside the
    //Inventory panel, or the movable inventory when it shows
    private void ShowMerchant(DALib.Networking.Packets.Server.NpcMenuPacket menu)
    {
        var panel = PrepareNpcPanel(HudWindows.Merchant, menu);

        //the buy list again, after a buy, keeps the category and the row that showed
        if (NpcMenus.ListShown == MerchantListKind.Buy)
            MerchantWindow.ShowBuy(MerchantStock.Build(menu.Menu), keepPlace: panel.Visible);
        else
            MerchantWindow.ShowSell();

        if (!panel.Visible)
            NpcWindows.Open(HudWindows.Merchant);
    }

    /// <summary>
    ///     Shows <paramref name="hud" /> in place of the current HUD, and moves the camera and each popup that is placed in
    ///     the world area to its viewport.
    /// </summary>
    private void ActivateHud(IWorldHud hud)
    {
        WorldHud.Inventory.ForceHoverExit();

        //each hud has its own view of the boards, so a switch ends the board session (BRIG-155). The Mail window closes
        //also with no session, and a reply to its request is dropped (BoardReplyRoute)
        if (WorldState.Board.IsSessionOpen)
            WorldState.Board.CloseSession();

        MainHud.Windows.Close(HudWindows.Mail);
        MainHud.Windows.Close(HudWindows.Diary);

        //the panels and the movable inventory of the new hud stay open while it is hidden, so they end their hover and the
        //lists close here. A hidden hud does not update, so its toasts would wait: they go to the System tab, as a toast
        //does on a classic hud
        if (WorldHud == MainHud)
        {
            InventoryLists.Hide();

            //an NPC's list does not show on a classic hud, so the NPC windows close, and the menu state ends
            NpcWindows.CloseAll();

            foreach (var toast in MainHud.Toasts.TakeAll())
                ToastToChat(toast);
        }

        //a chat box that has the focus would keep its chat mode while its hud is hidden
        if (WorldHud.ChatInput.Mode != ChatMode.None)
            WorldHud.ChatInput.Unfocus();

        var activeTab = WorldHud.ActiveTab;

        ((UIPanel)WorldHud).Visible = false;
        WorldHud = hud;
        ((UIPanel)WorldHud).Visible = true;
        WorldHud.ShowTab(activeTab);

        //the new hud shows these messages in its chat tabs (BRIG-127 D10); the hidden pane does not fade, so it empties
        SystemMessagePane.Visible = WorldHud != MainHud;

        if (!SystemMessagePane.Visible)
            SystemMessagePane.Clear();

        //the chat tab menu and editor belong to the new hud's chat box
        if (WorldHud != MainHud)
        {
            ChatTabMenu.Hide();
            ChatTabEditor.Hide();
            EmoteMenu.Hide();
        } else
        {
            //the new hud has the Community window in place of the classic Aisling list; a Community window that stayed
            //open asks for the list again
            WorldList.Close();

            if (MainHud.Windows.PanelFor(HudWindows.Community).Visible)
                CommunityWindow.Opened();
        }

        //one window shows an open exchange: the Trade window shows with the new hud, the classic window on the others
        TradeWindows.HudChanged();

        PlaceForViewport();
    }

    /// <summary>
    ///     Moves the camera and each popup that is placed in the world area to the viewport of the HUD: at a change of the
    ///     HUD, and when focused chat of the new HUD starts or ends (BRIG-216), which makes the world shorter.
    /// </summary>
    private void PlaceForViewport()
    {
        var viewport = WorldHud.ViewportBounds;
        Camera.Resize(viewport.Width, viewport.Height);
        UpdateCameraOffset(viewport);
        SystemMessagePane.SetViewportBounds(viewport);

        PauseMenu.SetViewportBounds(viewport);
        WorldList.SetViewportBounds(viewport);

        foreach (var modal in SocialModals)
            modal.SetViewportBounds(viewport);
        MarkdownNotice.SetViewportBounds(viewport);
        TextPopup.SetViewportBounds(viewport);
        Notepad.SetViewportBounds(viewport);
        SelfProfileTextEditor.SetViewportBounds(viewport);
        Exchange.SetViewportBounds(viewport);
        DialogueWindow.SetViewportBounds(viewport);
        MoveNpcDialogue();

        //a prompt over the exchange moves with it; a prompt for a drop stays in the viewport
        GoldDrop.SetViewportBounds(GoldDrop.ForExchange ? ExchangeBounds : viewport);
        NpcGold.SetViewportBounds(viewport);
        ItemAmount.SetViewportBounds(ExchangeBounds);
        GroupPanel.SetViewportBounds(viewport);
        GroupBoxViewer.SetViewportBounds(viewport);

        FollowPlayerCamera();

        //rebuild darkness texture immediately so this frame's draw uses the new viewport size —
        //DarknessRenderer.Update runs earlier in the frame (before ProcessInput), so without this
        //the first frame after the swap would draw the old-sized texture over the new viewport
        if (DarknessRenderer.IsActive)
        {
            Lighting.Gather(MapFile, CurrentMapFlags, Camera);
            DarknessRenderer.Update(Camera, viewport, Lighting.Sources);
        }

        //weather uses fresh viewport each frame via WorldHud.ViewportBounds, but snow needs an
        //immediate respawn into the new bounds so particles don't clump at the old edges
        if (WeatherRenderer.IsActive)
            WeatherRenderer.Update(new GameTime(), viewport);
    }

    /// <summary>
    ///     Calls an action on all HUD instances so they stay in sync regardless of which is visible.
    /// </summary>
    private void UpdateHuds<T>(Action<IWorldHud, T> op, T arg)
    {
        op(SmallHud, arg);
        op(LargeHud, arg);
        op(MainHud, arg);
    }

    private void UpdateHuds<T1, T2>(Action<IWorldHud, T1, T2> op, T1 arg1, T2 arg2)
    {
        op(SmallHud, arg1, arg2);
        op(LargeHud, arg1, arg2);
        op(MainHud, arg1, arg2);
    }

    /// <summary>
    ///     Shows a completed round trip. Only while the panel is open — the probe is user-initiated, so
    ///     a reply with nothing on screen means the panel was closed mid-flight.
    /// </summary>
    private void HandleEchoReply(TimeSpan roundTrip)
    {
        if (ServerInfo.Visible)
            ServerInfo.SetLatency(roundTrip);
    }

    /// <summary>
    ///     Repopulates the connection panel from the live connection and the trust store.
    /// </summary>
    private void RefreshServerInfo()
        => ServerInfo.Describe(
            Game.Connection.ServerName,
            CertificateTrustStore.Accepted?.Server ?? GlobalSettings.LobbyHost,
            Game.Connection.Client.Negotiated,
            CertificateTrustStore.Accepted);

    /// <summary>
    ///     Sends an echo probe, or says why it cannot. The reply arrives on
    ///     <see cref="ConnectionManager.OnEchoReply" />, which the panel is subscribed to.
    /// </summary>
    private void SendEchoProbe()
    {
        if (Game.Connection.SendEchoProbe())
        {
            ServerInfo.SetLatencyUnavailable("measuring…", true);

            return;
        }

        //no dialect means no extension frame can be sent at all, so this is not a timeout to wait out.
        ServerInfo.SetLatencyUnavailable("unavailable on a retail connection", false);
    }

    private static class HudOps
    {
        public static readonly Action<IWorldHud, int, int> SetCoords =
            static (h, x, y) => h.SetCoords(x, y);

        public static readonly Action<IWorldHud, string> SetZoneName =
            static (h, name) => h.SetZoneName(name);

        public static readonly Action<IWorldHud, string> SetPlayerName =
            static (h, name) => h.SetPlayerName(name);

        public static readonly Action<IWorldHud, string> SetServerName =
            static (h, name) => h.SetServerName(name);

        public static readonly Action<IWorldHud, bool> SetTransportSecure =
            static (h, secure) => h.SetTransportSecure(secure);

        public static readonly Action<IWorldHud, bool> SetGroupOpen =
            static (h, groupOpen) => h.SetGroupOpen(groupOpen);

        public static readonly Action<IWorldHud, string> ShowPersistentMessage =
            static (h, msg) => h.ShowPersistentMessage(msg);

        //the legacy status icons are the first of each three frames of emot000.epf; read only when there is no new art
        public static readonly Action<IWorldHud, SocialStatus> SetEmoteStatus = static (h, status) =>
        {
            if (h.EmoteButton is null || h.EmoteStatusIcon is null)
                return;

            h.EmoteStatusIcon.ShowOn(h.EmoteButton, status, () => UiRenderer.Instance?.GetEpfTexture("emot000.epf", (byte)status * 3));
        };

        public static readonly Action<IWorldHud, ushort, EffectColor> SetEffect =
            static (h, icon, color) => h.SetEffect(icon, color);
    }
    #endregion

    #region Options Dialog Wiring
    private void WireOptionsDialog()
    {
        PauseMenu.OnSettings += () => OptionsModal.Show(OptionsModalControl.OptionsTab.Settings);

        PauseMenu.OnExitToMenu += () => BeginExit(false);
        PauseMenu.OnExitGame += () => BeginExit(true);

        PauseMenu.OnSoundVolumeChanged += volume =>
        {
            Game.SoundSystem.SetSoundVolume(volume);
            ClientSettings.SoundVolume = volume;
            ClientSettings.Save();
        };

        PauseMenu.OnMusicVolumeChanged += volume =>
        {
            Game.SoundSystem.SetMusicVolume(volume);
            ClientSettings.MusicVolume = volume;
            ClientSettings.Save();
        };

        PauseMenu.OnAmbienceVolumeChanged += volume =>
        {
            Game.SoundSystem.SetAmbienceVolume(volume);
            ClientSettings.AmbienceVolume = volume;
            ClientSettings.Save();
        };

        //apply saved volume settings
        PauseMenu.SetSoundVolume(ClientSettings.SoundVolume);
        PauseMenu.SetMusicVolume(ClientSettings.MusicVolume);
        PauseMenu.SetAmbienceVolume(ClientSettings.AmbienceVolume);
        Game.SoundSystem.SetSoundVolume(ClientSettings.SoundVolume);
        Game.SoundSystem.SetMusicVolume(ClientSettings.MusicVolume);
        Game.SoundSystem.SetAmbienceVolume(ClientSettings.AmbienceVolume);
    }
    #endregion
}