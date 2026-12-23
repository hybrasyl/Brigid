#region
using Brigid.Collections;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Controls.World.Hud.Panel.Slots;
using Brigid.Controls.World.Popups;
using Brigid.Controls.World.Popups.Boards;
using Brigid.Controls.World.Popups.Dialog;
using Brigid.Controls.World.Popups.Exchange;
using Brigid.Controls.World.Popups.Options;
using Brigid.Controls.World.Popups.Profile;
using Brigid.Controls.World.Popups.WorldList;
using Brigid.Controls.World.ViewPort;
using Brigid.Data;
using Brigid.Data.Repositories;
using Brigid.Extensions;
using Brigid.Models;
using Brigid.Networking;
using Brigid.Rendering.Models;
using Brigid.Systems;
using Brigid.Systems.Keybinds;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using Chaos.Geometry.Abstractions;
using Chaos.Geometry.Abstractions.Definitions;
using DALib.Data;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Screens;

public sealed partial class WorldScreen : IScreen, ISaveNoticeHost
{
    //walk queue: when walk animation is >= 75% complete, one walk can be queued
    private const float WALK_QUEUE_THRESHOLD = 0.75f;

    //minimum interval between spacebar assail fires when held (os key-repeat rate varies)
    private const long SPACEBAR_INTERVAL_MS = 100;

    //stripe-pass alpha for transparent (invisible) aislings. 1/3 is chosen so that for the silhouetted
    //local player, the stripe draw compounds with the silhouette overdraw to produce the target visibility:
    //    TRANSPARENT_ALPHA + TRANSPARENT_SILHOUETTE_ALPHA * SILHOUETTE_ALPHA * (1 - TRANSPARENT_ALPHA) = 0.5
    //i.e., ~50% in the open and ~25% behind foregrounds (occlusion × transparency = 50% × 50%).
    private const float TRANSPARENT_ALPHA = 1f / 3f;

    //silhouette-RT alpha for transparent entities. 0.5 makes the overlay's effective contribution
    //TRANSPARENT_SILHOUETTE_ALPHA * SILHOUETTE_ALPHA = 0.25, matching the behind-foreground target.
    private const float TRANSPARENT_SILHOUETTE_ALPHA = 0.5f;

    //set true while the silhouette pre-render callback is drawing entities into the silhouette RT.
    //used by DrawAisling to route transparent players through the silhouette pass instead of the stripe pass.
    private bool DrawingForSilhouette;

    //entity hitbox dimensions (screen pixels)
    private const int HITBOX_WIDTH = 28;
    private const int HITBOX_HEIGHT = 60;

    //doubleclick entity cache expiry — slightly larger than the dispatcher's 300ms double-click window so the cache
    //remains valid through the full doubleclick detection window
    private const int DOUBLE_CLICK_CACHE_WINDOW_MS = 550;

    private const string SPOUSE_PREFIX = "Spouse: ";

    private const string GROUP_MEMBERS_PREFIX = "Group members";

    //ambient id of the rain bed on rain-flagged maps (amb_1 in an ambient_sounds pack). ambient beds have no
    //legacy data, so without a pack entry the bed is a silent no-op
    private const int RAIN_AMBIENT_ID = 1;

    private readonly CastingSystem CastingSystem = new(WorldState.SpellBook);

    private readonly WorldDebugRenderer DebugRenderer = new();

    //draw-pass hitbox list: rebuilt every frame during entity rendering, in draw order (back-to-front)
    private readonly List<EntityHitBox> EntityHitBoxes = new(256);

    //set of entity ids currently highlighted as group members (auto-expires after 1000ms)
    private readonly HashSet<uint> GroupHighlightedIds = [];

    //authoritative closed/open state for each door we've heard from the server about on the current map.
    //populated by HandleDoor from 0x32 Door packets and cleared on map change. The sprite-pair table in
    //Brigid.Definitions.DoorTable is an imperfect oracle — some entries have their (closed, open)
    //columns reversed relative to reality — so the server's explicit flag is the only reliable source for
    //the Alt+right-click context menu's Open/Close label.
    private readonly DoorStates Doors = new();
    private readonly EntityOverlayManager Overlays = new();
    private readonly PathfindingState Pathfinding = new();
    private ScreenPathWorld PathWorld => field ??= new ScreenPathWorld(this);
    //count of Walk packets we've sent that the server has not yet acknowledged via ClientWalkResponse.
    //the server emits one ack per Walk in FIFO order over the same TCP stream, and we never send a walk
    //the server would reject (the local walkability check in PredictAndWalk gates outbound traffic).
    //so each ack we receive while this counter is positive corresponds to a walk we predicted and is
    //treated as a no-op confirmation; only when the counter is zero does an unmatched ack mean a
    //genuine server-initiated walk (force-walk, push tile, knockback) that the rubberband path applies.
    //Location packets do not touch this counter — they snap position authoritatively and let the
    //pending acks drain naturally as no-ops on arrival.
    private int InFlightWalkAcks;

    private AbilityMetadataDetailsControl AbilityMetadataDetails = null!;
    private InventoryListModal InventoryLists = null!;
    private InventoryWindowControl InventoryWindow = null!;
    private InventoryWindowControl MovableInventoryContent = null!;
    private HudFloatingWindow MovableInventory = null!;
    private MovableInventorySwitch InventorySwitch = null!;

    //the Trade window of the new hud (BRIG-199), fixed at the top of the world, its inside, and its rules
    private TradeWindowControl TradeContent = null!;
    private HudFloatingWindow TradeWindow = null!;
    private TradeWindowSwitch TradeWindows = null!;

    //the Merchant, Vault and NPC list windows of the new hud (BRIG-198), their rules and the menu state of the NPC that their
    //requests go to, the NPC of the last menu, and the tooltip of their items and of the Trade window's items, a popup so
    //that the Inventory panel beside them does not cover it
    private MerchantWindowControl MerchantWindow = null!;
    private VaultWindowControl VaultWindow = null!;
    private NpcListWindowControl NpcListWindow = null!;
    private NpcWindowSwitch NpcWindows = null!;
    private readonly MerchantFlow NpcMenus = new();
    private byte NpcMenuSourceType;
    private uint NpcMenuSourceId;
    private EquipmentWindowControl EquipmentWindow = null!;
    private PlayerMenu PlayerMenuPopup = null!;

    //the Emotes menu of focused chat (BRIG-216)
    private EmoteMenu EmoteMenu = null!;
    private DoorContextMenu DoorContext = null!;
    private ChatTabMenu ChatTabMenu = null!;
    private ChatTabEditorControl ChatTabEditor = null!;

    private int AnimationTick;
    private float MapDataIdleMs;
    private bool MapDataIncomplete;

    //the rows of the map that the server streams; null when no map-data wait is active
    private MapRowTracker? MapRows;

    //one modal for the whole board/mail flow (index -> list -> read/compose, Boards and Mail tabs)
    private BoardsModalControl BoardsModal = null!;
    private OkPopupMessageControl BoardResponsePopup = null!;
    private Camera Camera = null!;
    private CastablePopupControl CastablePopup = null!;

    private ushort CurrentMapCheckSum;
    private MapFlags CurrentMapFlags;
    private short CurrentMapId;
    private string CurrentMapName = string.Empty;

    /// <summary>The map that the screen shows, for the BRIG-184 test driver: its id, and true once its tiles are loaded.</summary>
    internal (short Id, bool Loaded) MapState => (CurrentMapId, MapFile is not null);

    private DarknessRenderer DarknessRenderer = null!;
    private WeatherRenderer WeatherRenderer = null!;
    private OkPopupMessageControl DeleteConfirm = null!;
    private GraphicsDevice Device = null!;
    private OkPopupMessageControl DisconnectPopup = null!;
    private OkPopupMessageControl ExitConfirmPopup = null!;
    private readonly ExitFlow ExitFlow = new();
    //the countdown that the exit confirmation shows; its text changes only when the whole seconds change
    private int ShownExitSeconds;

    //event detail popup (from events tab)
    private EventMetadataDetailsControl EventMetadataDetails = null!;

    private ExchangeControl Exchange = null!;
    private OkPopupMessageControl ExchangeResultPopup = null!;

    //shown when a merchant/bank ShowItems list arrives empty (e.g. withdrawing from an empty bank) instead of a blank pane
    private OkPopupMessageControl EmptyMerchantPopup = null!;
    private ItemAmountControl ItemAmount = null!;

    private ChaosGame Game = null!;
    private GoldAmountControl GoldDrop = null!;

    //the Gold modal of an NPC's gold text entry (BRIG-203), apart from the drop and trade prompt
    private GoldAmountControl NpcGold = null!;

    private GroupBoxViewerControl GroupBoxViewer = null!;

    //true when j was pressed — the next selfprofile response triggers group highlighting instead of opening the panel
    private bool GroupHighlightRequested;
    private float GroupHighlightTimer;
    private GroupTabControl GroupPanel = null!;
    private HotkeyHelpControl HotkeyHelp = null!;
    private bool IsGameMaster => WorldState.Attributes.IsGameMaster;
    private ItemTooltipControl ItemTooltip = null!;

    //the window of the new hud whose item tooltip shows, and whether the item is the player's (ShowWindowTooltip)
    private (UIElement Window, bool PlayerItem)? WindowTooltipOf;
    //the user option of the group open state (the server's group toggle)
    private const int GROUP_OPEN_OPTION = 12;

    //the classic and the large hud show on a retail server only (BRIG-156 D-E9); the lobby host does not change in a world
    private readonly HudLayoutSwitch HudSwitch = new(GlobalSettings.IsCursed);
    private LargeWorldHudControl LargeHud = null!;
    private TileClickTracker LeftClickTracker;
    private readonly LightingSystem Lighting = new();
    private PauseMenuControl PauseMenu = null!;
    private ReportWindowControl ReportWindow = null!;
    private MapFile? MapFile;
    private MapLoadingBar MapLoading = null!;
    private bool MapPreloaded;
    private MapRenderer MapRenderer = null!;
    private readonly RouteGrid Routes = new(BuildRouteGrid);

    //overlay panels (rendered on top of hud)
    private PaperControl Notepad = null!;
    private NpcSessionControl NpcSession = null!;

    //the NPC dialogue or menu that shows, and the replies of each step (BRIG-201); the new hud shows it in its window
    private readonly NpcDialogue Dialogue = new();

    //the steps of the player in the dialogue, which send its replies
    private NpcDialogueSteps NpcSteps = null!;
    private DialogueWindowControl DialogueWindow = null!;
    private OtherProfileTabControl OtherProfile = null!;
    //the board requests that wait for their replies, and the view that each reply goes to (BRIG-155)
    private BoardSession BoardRequests = null!;

    //entity captured on first right-click so a follow-up double-click can still target it even if pathfinding has shifted the camera between clicks
    private uint? PendingDoubleClickEntityId;
    private int PendingDoubleClickTick;
    //what the connection did, for Update to act on (a ConnectionEvent). HandleStateChanged writes it on the network
    //thread, so that ExitFlow and the popups change only on the game thread
    private int PendingConnectionEvent;

    internal enum ConnectionEvent
    {
        None,

        //the state went to Login: a logout redirect
        LoggedOut,

        //the connection closed outside a redirect, or the connect of a redirect failed: the logout in the grace time,
        //else a lost connection
        Closed
    }

    //what Update does with a ConnectionEvent (ConnectionOutcomeFor)
    internal enum ConnectionOutcome
    {
        None,
        EndLogout,
        ConnectionLost,

        /// <summary>A close came while packets of the connection still wait: decide after the next drain.</summary>
        DecideNextFrame
    }

    //last transport state pushed to the HUDs, so the per-frame poll only writes on a change.
    private bool TransportSecure;
    //the server and character whose local files this screen loaded. The files load once at world entry, not at each
    //map change, so unsaved typing in Options stays. The client does not support a hand edit of these files while it
    //runs: the next save writes over it
    private string? LocalFilesKey;
    private SelfProfileTextEditorControl SelfProfileTextEditor = null!;
    private Direction? QueuedWalkDirection;
    //set on the game thread when a redirect arrives; HandleStateChanged, which can run on the network thread, reads and
    //clears it
    private volatile bool RedirectInProgress;
    private TileClickTracker RightClickTracker;
    private RasterizerState ScissorRasterizerState = null!;

    //true when the client explicitly requested its own profile — prevents unsolicited selfprofile packets from opening the panel
    private OptionsModalControl OptionsModal = null!;
    private KeybindCaptureControl KeybindCapture = null!;
    private bool SelfProfileRequested;
    private StatusBookTab SelfProfileRequestedTab = StatusBookTab.Equipment;
    private SilhouetteRenderer SilhouetteRenderer = null!;
    private MainHudControl MainHud = null!;
    private WorldHudControl SmallHud = null!;
    private SystemMessagePaneControl SystemMessagePane = null!;
    private SocialStatusControl SocialStatusPicker = null!;
    private long LastSpacebarMs;
    private SelfProfileTabControl StatusBook = null!;
    private TabMapEntity[] TabMapEntities = [];
    private TabMapRenderer TabMapRenderer = null!;
    private bool TabMapVisible;
    private TextPopupControl TextPopup = null!;
    private MarkdownView MarkdownNotice = null!;
    private Texture2D? TileCursorDragTexture;

    //tile cursor: dashed ellipse drawn on the hovered tile
    private Texture2D? TileCursorTexture;
    private IWorldHud WorldHud = null!;
    private WorldListControl WorldList = null!;
    private CommunityWindowControl CommunityWindow = null!;
    private EventsWindowControl EventsWindow = null!;
    private MapWindowControl MapWindow = null!;
    private HelpWindowControl HelpWindow = null!;
    private MailWindowControl MailWindow = null!;
    private DiaryWindowControl DiaryWindow = null!;
    private JournalRecorder Recorder = null!;
    private OkPopupMessageControl DiaryConfirm = null!;
    private OkPopupMessageControl DiaryNotice = null!;
    private Action? PendingDiaryAction;

    /// <summary>The message of an exit that a changed Diary note stopped: its save failed.</summary>
    internal const string NOTE_NOT_SAVED_EXIT
        = "The changed Diary note was not saved, so the exit stopped. Save the note again, or discard the change with C, then exit.";

    /// <summary>The message of an M of the Diary while the Mail window has a form that is not sent.</summary>
    internal const string MAIL_FORM_NOT_SENT
        = "The Mail window has a mail that is not sent. Send it or discard it with D in the Inbox, or wait for the answer to its send. Then send the text by mail.";

    //the view of the boards and the mail: the Mail window on the new HUD, the boards modal on the classic HUDs (BRIG-155)
    private IBoardView BoardView => WorldHud == MainHud ? MailWindow : BoardsModal;

    //the one rule for a Hybrasyl server in the world screen: the host or the server name says so (ServerProfileKey)
    private bool OnHybrasyl => ServerProfileKey.IsHybrasyl(GlobalSettings.LobbyHost, Game.Connection.ServerName);

    //the world server of the connection, which a world transfer changes: the Mail window keeps a post for its board ids.
    //The server name does not change at a transfer, and the lobby makes a new world screen for each login. A redirect
    //can come after the server closed the socket, so the last known server stays until the next connection
    private string WorldServer => KnownWorldServer = WorldServerOf(Game.Connection.Client.RemoteEndPoint, KnownWorldServer);

    private string KnownWorldServer = string.Empty;

    /// <summary>The world server of a connection to <paramref name="endPoint" />, or <paramref name="known" /> with no connection.</summary>
    internal static string WorldServerOf(System.Net.IPEndPoint? endPoint, string known) => endPoint?.ToString() ?? known;

    private InspectWindowControl InspectWindow = null!;
    private LegendWindowControl LegendWindow = null!;
    private GroupRecruitmentWindowControl GroupRecruitment = null!;

    //true after the close of a Legend window that showed another player's marks: its X opens Inspect again
    private bool LegendReturnsToInspect;
    private TownMapControl TownMapControl = null!;
    private ServerInfoControl ServerInfo = null!;
    private WorldMap WorldMap = null!;

    /// <inheritdoc />
    public UIPanel? Root { get; private set; }

    /// <inheritdoc />
    public void Dispose() { }

    /// <inheritdoc />
    public void Initialize(ChaosGame game)
    {
        Game = game;
        WireServerEvents();
    }



    /// <inheritdoc />
    public void LoadContent(GraphicsDevice graphicsDevice)
    {
        Device = graphicsDevice;

        //create the hud layouts. On retail '/' swaps the classic and the large hud, and shift+/ changes to the new hud and
        //back; on any other server only the new hud shows (HudSwitch). zindex=-1 so hud frames render behind all popup panels
        SmallHud = new WorldHudControl
        {
            ZIndex = -1
        };

        LargeHud = new LargeWorldHudControl
        {
            Visible = false,
            ZIndex = -1
        };
        //the new hud shows the classic hud's panels while its own parts are built (BRIG-127 D41)
        MainHud = new MainHudControl(SmallHud)
        {
            Visible = false,
            ZIndex = MainHudControl.LAYER
        };
        WorldHud = SmallHud;

        var viewport = WorldHud.ViewportBounds;

        //shared floating system-message pane at Root: the classic and the large hud show it, and its fade timer keeps
        //ticking across their swaps. ActivateHud moves it to the viewport, and hides and empties it on the new hud.
        SystemMessagePane = new SystemMessagePaneControl(viewport)
        {
            ZIndex = -1
        };

        Camera = new Camera(viewport.Width, viewport.Height)
        {
            Offset = CameraPlacement.OffsetFor(viewport)
        };
        MapRenderer = new MapRenderer();
        TabMapRenderer = new TabMapRenderer();
        SilhouetteRenderer = new SilhouetteRenderer(graphicsDevice);
        DarknessRenderer = new DarknessRenderer(graphicsDevice);
        WeatherRenderer = new WeatherRenderer();

        ScissorRasterizerState = new RasterizerState
        {
            ScissorTestEnable = true
        };

        TileCursorTexture = CreateTileCursorTexture(graphicsDevice, new Color(247, 142, 24));
        TileCursorDragTexture = CreateTileCursorTexture(graphicsDevice, new Color(100, 149, 237));

        NpcSteps = new NpcDialogueSteps(Dialogue, new NpcConnection(Game.Connection), id => NpcWindows.OnEntityClicked(id));

        //overlay panels — zindex: -2 sub-panels, -1 slide panels, 0 standard (default), 1 popups, 2 context menu
        NpcSession = new NpcSessionControl();
        WireNpcSession();

        DialogueWindow = new DialogueWindowControl(Dialogue);
        DialogueWindow.SetViewportBounds(viewport);
        WireDialogueWindow();

        PauseMenu = new PauseMenuControl
        {
            ZIndex = -2
        };
        PauseMenu.SetViewportBounds(WorldHud.ViewportBounds);
        CreateReportWindow();
        WireOptionsDialog();

        //initialize client-local settings into useroptions from persisted config
        var userOptions = WorldState.UserOptions;
        userOptions.SetValue(6, ClientSettings.UseGroupWindow);
        userOptions.SetValue(8, ClientSettings.ScrollLevel > 0);
        userOptions.SetValue(9, ClientSettings.UseShiftKeyForAltPanels);
        userOptions.SetValue(10, ClientSettings.EnableProfileClick);
        userOptions.SetValue(11, ClientSettings.RecordNpcChat);
        userOptions.SetValue(GROUP_OPEN_OPTION, ClientSettings.GroupOpen);

        //route user-initiated toggles to server or local persistence (named so UnloadContent can detach it
        //from the static WorldState.UserOptions — otherwise a handler leaks per world re-entry)
        userOptions.SettingToggled += HandleSettingToggled;

        //the hotbar saves for the character at each change; UnloadContent detaches it from the static WorldState (BRIG-146)
        WorldState.Hotbar.Changed += SaveHotbar;

        //ZIndex 10 = the top modal tier (matches the exit/disconnect popups), so it renders above the HUD
        //(-1). No SetViewportBounds call: it keeps the default full-window viewport and centers on the window
        //rather than the play-area viewport.
        OptionsModal = new OptionsModalControl(retailTabs: GlobalSettings.IsCursed)
        {
            Name = "options",
            ZIndex = 10
        };
        OptionsModal.SettingsRequested += () => Game.Connection.SendOptionToggle(UserOption.Request);
        OptionsModal.FriendsCommitted += SavePlayerFriendList;
        OptionsModal.MacrosCommitted += SavePlayerMacros;

        //the keybind capture modal rides above the Options modal (ZIndex 11 > 10). The tab requests a rebind
        //for a command/slot; on commit we persist the override and repaint the tab underneath. Reset routes
        //through here too, so mutate-then-persist-then-repaint lives in one keybind seam.
        KeybindCapture = new KeybindCaptureControl
        {
            ZIndex = 11
        };
        OptionsModal.KeybindRebindRequested += KeybindCapture.Show;
        KeybindCapture.Committed += (id, slot, chord) => ApplyKeybind(() => Keybinds.SetChord(id, slot, chord));
        OptionsModal.KeybindResetRequested += id => ApplyKeybind(() => Keybinds.ResetToDefault(id));
        OptionsModal.KeybindResetAllRequested += () => ApplyKeybind(Keybinds.ResetAll);

        HotkeyHelp = new HotkeyHelpControl();

        GroupPanel = new GroupTabControl();
        GroupPanel.SetViewportBounds(WorldHud.ViewportBounds);

        GroupPanel.MembersPanel.OnKick += KickGroupMember;

        GroupPanel.RecruitPanel.OnCreateGroupBox += (
            name,
            note,
            minLvl,
            maxLvl,
            maxW,
            maxWiz,
            maxR,
            maxP,
            maxM) => SendGroupBox(new GroupBoxRequest(name, note, minLvl, maxLvl, [maxW, maxWiz, maxR, maxP, maxM]));

        GroupPanel.RecruitPanel.OnRemoveGroupBox += RemoveGroupBox;

        GroupPanel.RecruitPanel.OnRequestJoin += name => Game.Connection.SendGroupInvite(ClientGroupSwitch.RequestToJoin, name);

        // When the user clicks TAB1, query the server for our own box if we have one active.
        // The server's ShowGroupBox(self) response routes to GroupPanel.ShowRecruitOwnerEdit
        // via HandleGroupInviteReceived, populating OwnerEdit mode. Otherwise RecruitPanel
        // stays in its default OwnerNew (blank) state.
        GroupPanel.OnRecruitTabOpened += () =>
        {
            if (WorldState.Group.HasActiveGroupBox)
                Game.Connection.SendGroupInvite(ClientGroupSwitch.ViewGroupBox, WorldState.PlayerName);
            //else: no action. GroupTabControl.ShowMembers already primed RecruitPanel to
            //OwnerNew mode with defaults once per panel-open, so tab toggles preserve any
            //in-progress typing in the recruit fields.
        };

        GroupBoxViewer = new GroupBoxViewerControl();
        GroupBoxViewer.SetViewportBounds(WorldHud.ViewportBounds);

        GroupBoxViewer.OnRequestJoin += name => Game.Connection.SendGroupInvite(ClientGroupSwitch.RequestToJoin, name);

        WorldList = new WorldListControl(Game.Connection.ServerName)
        {
            ZIndex = -2
        };
        WorldList.SetViewportBounds(WorldHud.ViewportBounds);

        //on the new hud the Trade window shows an exchange; on the classic huds TradeWindowSwitch shows this window
        Exchange = new ExchangeControl(WorldHud.ViewportBounds, showsOnStart: false);

        GoldDrop = new GoldAmountControl
        {
            ZIndex = 2
        };

        GoldDrop.OnConfirm += confirmed =>
        {
            //the packets carry the gold as an int
            var amount = (int)Math.Min(confirmed, int.MaxValue);

            if (GoldDrop.ForExchange)
            {
                if (WorldState.Exchange.TakesOffers)
                    Game.Connection.SendExchangeInteraction(ExchangeRequestType.SetGold, WorldState.Exchange.OtherUserId, goldAmount: amount);
            } else if (GoldDrop.TargetEntityId.HasValue)
                Game.Connection.DropGoldOnCreature(amount, GoldDrop.TargetEntityId.Value);
            else
                Game.Connection.DropGold(amount, GoldDrop.TargetTileX, GoldDrop.TargetTileY);
        };

        //match retail: while the gold amount popup is open, the HUD description bar shows what's
        //being operated on even though nothing is hovered. clear it when the popup closes.
        GoldDrop.OnClose += () => WorldHud.SetDescription(null);

        //OK sends the amount as the text of the NPC's entry; a cancel closes the entry, as the dialogue's Close does
        NpcGold = new GoldAmountControl
        {
            ZIndex = 2
        };
        NpcGold.OnConfirm += amount => NpcSteps.SubmitText(amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
        NpcGold.OnCancel += CloseNpcDialogue;
        NpcGold.PassesKey = e => Keybinds.Matches(e, CommandId.World_SwapHudLayout) || Keybinds.Matches(e, CommandId.World_ToggleMainHud);

        ItemAmount = new ItemAmountControl
        {
            ZIndex = 2
        };

        ItemAmount.OnConfirm += amount =>
        {
            if (!WorldState.Exchange.TakesOffers)
                return;

            Game.Connection.SendExchangeInteraction(
                ExchangeRequestType.AddStackableItem,
                WorldState.Exchange.OtherUserId,
                ItemAmount.ItemSlot,
                (byte)amount);
        };

        ItemAmount.OnClose += () => WorldHud.SetDescription(null);

        //ZIndex 10 = the top modal tier, and no SetViewportBounds — like the Options modal it centers on the
        //window rather than the play area, which is smaller than the modal.
        BoardsModal = new BoardsModalControl
        {
            ZIndex = 10
        };
        //above the modal tier (10): both popups are centered inside the boards modal's footprint, so at a lower
        //ZIndex they would draw under it and every click would be claimed by the modal behind them.
        DeleteConfirm = new OkPopupMessageControl("Delete Post", showCancel: true)
        {
            ZIndex = 11,
            Name = "DeleteConfirm"
        };
        DiaryConfirm = new OkPopupMessageControl("Delete", showCancel: true)
        {
            ZIndex = 11,
            Name = "DiaryConfirm"
        };
        DiaryNotice = new OkPopupMessageControl("Diary")
        {
            ZIndex = 11,
            Name = "DiaryNotice"
        };
        DiaryNotice.OnOk += () => DiaryNotice.Hide();
        BoardResponsePopup = new OkPopupMessageControl("Boards")
        {
            ZIndex = 11,
            Name = "BoardResponsePopup"
        };

        BoardResponsePopup.OnOk += () => BoardResponsePopup.Hide();

        ExchangeResultPopup = new OkPopupMessageControl("Exchange")
        {
            ZIndex = 3,
            Name = "ExchangeResultPopup"
        };
        ExchangeResultPopup.OnOk += () => ExchangeResultPopup.Hide();

        EmptyMerchantPopup = new OkPopupMessageControl("Bank")
        {
            ZIndex = 3,
            Name = "EmptyMerchantPopup"
        };
        EmptyMerchantPopup.OnOk += () => EmptyMerchantPopup.Hide();

        DisconnectPopup = new OkPopupMessageControl("Disconnected", showCancel: true)
        {
            ZIndex = 10,
            Name = "DisconnectPopup"
        };

        DisconnectPopup.OnOk += () =>
        {
            DisconnectPopup.Hide();
            Game.Screens.Switch(new LobbyLoginScreen());
        };
        DisconnectPopup.OnCancel += () => Game.Exit();

        ExitConfirmPopup = new OkPopupMessageControl("Log Out", showCancel: true)
        {
            ZIndex = 10,
            Name = "ExitConfirmPopup"
        };
        ExitConfirmPopup.OnOk += ConfirmExit;
        ExitConfirmPopup.OnCancel += CancelExit;

        WireExchange();
        WireBoardControls();

        StatusBook = new SelfProfileTabControl
        {
            ZIndex = 2
        };

        StatusBook.OnUnequip += slot => Game.Connection.Unequip(slot);
        StatusBook.OnClose += SavePlayerFamilyList;

        //route through UserOptions.Toggle so the F4 settings panel and HUD indicator stay in sync
        StatusBook.OnGroupToggled += () => WorldState.UserOptions.Toggle(12);

        StatusBook.OnProfileTextClicked += () =>
        {
            SelfProfileTextEditor.Show(WorldState.SelfProfile.ProfileText);
        };

        StatusBook.OnAbilityDetailRequested += entry =>
        {
            AbilityMetadataDetails.ShowEntry(entry, WorldHud.ViewportBounds);
        };
        StatusBook.OnEventDetailRequested += (entry, state) => EventMetadataDetails.ShowEntry(entry, state, WorldHud.ViewportBounds);

        SelfProfileTextEditor = new SelfProfileTextEditorControl
        {
            ZIndex = 3
        };
        SelfProfileTextEditor.SetViewportBounds(WorldHud.ViewportBounds);

        SelfProfileTextEditor.OnSave += text =>
        {
            SetOwnProfileText(text);

            if (LocalFilesOpen)
                DataContext.LocalPlayerSettings.SaveProfileText(text);
        };

        AbilityMetadataDetails = new AbilityMetadataDetailsControl
        {
            ZIndex = 3
        };

        EventMetadataDetails = new EventMetadataDetailsControl
        {
            ZIndex = 3
        };

        //the Currency and Quest Items lists of the Inventory window of the new hud (BRIG-150)
        InventoryLists = new InventoryListModal
        {
            ZIndex = 3
        };

        SocialStatusPicker = new SocialStatusControl();

        SocialStatusPicker.OnStatusSelected += SetSocialStatus;

        TextPopup = new TextPopupControl
        {
            ZIndex = 2
        };
        TextPopup.SetViewportBounds(viewport);

        MarkdownNotice = new MarkdownView(viewport)
        {
            ZIndex = 4
        };

        //the server's papers have their own modal, so a text window or its close does not take the place of a paper
        Notepad = new PaperControl
        {
            ZIndex = 2
        };
        Notepad.SetViewportBounds(viewport);
        Notepad.OnSave += (slot, text) => Game.Connection.SendSetNotepad(slot, text);

        OtherProfile = new OtherProfileTabControl
        {
            ZIndex = 2
        };
        OtherProfile.OnGroupInviteRequested += AskToGroup;

        //no SetViewportBounds: like the Options modal it centers on the window, matching where the legacy chant
        //popup put itself (CenterOnScreen). ZIndex 12 keeps it above the modal tier (10) and the confirm popups
        //(11) — it is opened by right-clicking a HUD slot, which stays reachable while a modal is up.
        CastablePopup = new CastablePopupControl
        {
            ZIndex = 12
        };
        CastablePopup.OnChantSet += HandleChantSet;

        WorldMap = new WorldMap(Game.Connection)
        {
            ZIndex = 2
        };

        TownMapControl = new TownMapControl();
        ServerInfo = new ServerInfoControl();
        ServerInfo.PingRequested += SendEchoProbe;

        MapLoading = new MapLoadingBar
        {
            ZIndex = 5
        };
        MapLoading.CenterIn(viewport);

        PlayerMenuPopup = new PlayerMenu
        {
            ZIndex = 3
        };

        EmoteMenu = new EmoteMenu
        {
            ZIndex = 3
        };

        DoorContext = new DoorContextMenu
        {
            ZIndex = 3
        };

        ChatTabMenu = new ChatTabMenu
        {
            ZIndex = 3
        };

        //the layer of the other text editors, above the text popups
        ChatTabEditor = new ChatTabEditorControl((name, except) => MainHud.ChatBox.IsNameFree(name, except))
        {
            ZIndex = 3
        };
        ChatTabEditor.SetViewportBounds(viewport);

        ItemTooltip = new ItemTooltipControl
        {
            ZIndex = 3
        };

        Root = new WorldRootPanel(this)
        {
            Name = "WorldRoot",
            Width = ChaosGame.VIRTUAL_WIDTH,
            Height = ChaosGame.VIRTUAL_HEIGHT
        };
        Root.AddChild(SmallHud);
        Root.AddChild(LargeHud);
        Root.AddChild(MainHud);
        Root.AddChild(SystemMessagePane);
        Root.AddChild(NpcSession);
        Root.AddChild(DialogueWindow);
        Root.AddChild(ItemTooltip);
        Root.AddChild(ReportWindow);
        Root.AddChild(PauseMenu);
        Root.AddChild(OptionsModal);
        Root.AddChild(KeybindCapture);
        Root.AddChild(HotkeyHelp);
        Root.AddChild(GroupPanel);
        Root.AddChild(GroupBoxViewer);
        Root.AddChild(WorldList);
        Root.AddChild(Exchange);
        Root.AddChild(GoldDrop);
        Root.AddChild(NpcGold);
        Root.AddChild(ItemAmount);
        Root.AddChild(BoardsModal);
        Root.AddChild(DeleteConfirm);
        Root.AddChild(DiaryConfirm);
        Root.AddChild(DiaryNotice);
        Root.AddChild(BoardResponsePopup);
        Root.AddChild(ExchangeResultPopup);
        Root.AddChild(EmptyMerchantPopup);
        Root.AddChild(StatusBook);
        Root.AddChild(SelfProfileTextEditor);
        Root.AddChild(AbilityMetadataDetails);
        Root.AddChild(EventMetadataDetails);
        Root.AddChild(InventoryLists);
        Root.AddChild(OtherProfile);
        Root.AddChild(TextPopup);
        Root.AddChild(MarkdownNotice);
        Root.AddChild(Notepad);
        Root.AddChild(CastablePopup);
        Root.AddChild(WorldMap);
        Root.AddChild(SocialStatusPicker);
        Root.AddChild(PlayerMenuPopup);
        Root.AddChild(EmoteMenu);
        Root.AddChild(DoorContext);
        Root.AddChild(ChatTabMenu);
        Root.AddChild(ChatTabEditor);

        //a press outside a details popup closes it, as a press outside a menu closes the menu: the dispatcher's rule
        //(BRIG-141, BRIG-193)
        foreach (var popup in (UIPanel[])[AbilityMetadataDetails, EventMetadataDetails, InventoryLists])
            popup.DismissesOnPressOutside = true;

        CreateSocialModals();

        Root.AddChild(TownMapControl);
        Root.AddChild(ServerInfo);
        Root.AddChild(MapLoading);
        Root.AddChild(DisconnectPopup);
        Root.AddChild(ExitConfirmPopup);

        WireHudPanels(SmallHud);
        WireHudPanels(LargeHud);
        WireMainHud();

        //off retail the world starts on the new hud. The switch goes through ActivateHud, after the wiring, so the start
        //places the camera and the popups and shows the state of each window as a later switch does
        if (HudFor(HudSwitch.Active) != WorldHud)
            ActivateHud(HudFor(HudSwitch.Active));

        //once, not for each hud: each reset clears both legacy huds, and UnloadContent removes each one once
        WorldState.Board.SessionClosed += ResetBulletinButtonSelection;
        WorldState.Board.SessionClosed += ResetMailButtonSelection;

        //with new status art, the HUDs show the status at once; with none, they keep the prefab frame until a pick
        if (StatusIcon.HasArt(SocialStatusPicker.CurrentStatus))
            UpdateHuds(HudOps.SetEmoteStatus, SocialStatusPicker.CurrentStatus);

        //build ui atlas after all hud controls are constructed
        UiRenderer.Instance?.BuildAtlas();
    }

    //single keybind-persistence seam: mutate the registry, persist, then repaint the Options tab. Both the
    //capture-commit and the per-command reset route through here so the mutate→save→refresh order lives once.
    private void ApplyKeybind(Action mutate)
    {
        mutate();
        Keybinds.Save();
        OptionsModal.RefreshKeybinds();

        //an open Help window shows its topic again, so the keys topic shows the new key
        if (MainHud.Windows.PanelFor(HudWindows.Help).Visible)
            HelpWindow.ShowAgain();
    }

    /// <inheritdoc />
    //user-initiated settings toggle: server settings route to the server, client settings persist locally.
    private void HandleSettingToggled(int index, bool value)
    {
        if (UserOptions.IsServerSetting(index))
        {
            var option = (UserOption)(index + 1);
            Game.Connection.SendOptionToggle(option);

            return;
        }

        switch (index)
        {
            case 6:
                ClientSettings.UseGroupWindow = value;

                break;
            case 8:
                ClientSettings.ScrollLevel = value ? 1 : 0;

                break;
            case 9:
                ClientSettings.UseShiftKeyForAltPanels = value;

                break;
            case 10:
                ClientSettings.EnableProfileClick = value;

                break;
            case 11:
                ClientSettings.RecordNpcChat = value;

                break;
            case 12:
                //optimistic local repaint — Hybrasyl's 0x2F handler doesn't push a profile back unless the
                //toggle actually leaves a group, and retail's response shape is unverified. Legacy clients flip
                //the indicator on click; we match that. Subsequent SelfProfile updates (e.g., on next /stats)
                //will reconcile if server state diverges.
                UpdateHuds(HudOps.SetGroupOpen, value);
                StatusBook.SetGroupOpen(value);
                Game.Connection.ToggleGroup();

                return;
        }

        ClientSettings.Save();
    }

    public void UnloadContent()
    {
        WorldState.UserOptions.SettingToggled -= HandleSettingToggled;
        Game.Connection.OnEchoReply -= HandleEchoReply;
        Game.Connection.OnMapInfo -= HandleMapInfo;
        Game.Connection.OnMapData -= HandleMapData;
        Game.Connection.OnMapLoadComplete -= HandleMapLoadComplete;
        Game.Connection.OnLocationChanged -= HandleLocationChanged;
        Game.Connection.OnDisplayAisling -= HandleDisplayAisling;
        Game.Connection.OnRemoveEntity -= HandleRemoveEntity;
        Game.Connection.OnClientWalkResponse -= HandleClientWalkResponse;
        Game.Connection.OnDisplayPublicMessage -= HandleDisplayPublicMessage;
        Game.Connection.OnServerMessage -= HandleServerMessage;
        WorldState.NpcInteraction.DialogChanged -= HandleDialogChanged;
        WorldState.NpcInteraction.MenuChanged -= HandleMenuChanged;
        Game.Connection.OnRefreshResponse -= HandleRefreshResponse;
        WorldState.Exchange.AmountRequested -= HandleExchangeAmountRequested;
        TradeWindows.Dispose();
        WorldState.Exchange.Closed -= HandleExchangeClosed;
        WorldState.Attributes.SpanLearned -= SavePlayerExperience;
        WorldState.Board.PostListChanged -= HandleBoardPostListChanged;
        WorldState.Board.PostViewed -= HandleBoardPostViewed;
        WorldState.Board.BoardListReceived -= HandleBoardListReceived;
        WorldState.Board.SessionClosed -= HideAllBoardControls;
        WorldState.Board.SessionOpened -= OnBoardSessionOpened;
        WorldState.Board.ResponseReceived -= HandleBoardResponse;
        WorldState.Board.SessionClosed -= ResetBulletinButtonSelection;
        WorldState.Board.SessionClosed -= ResetMailButtonSelection;
        WorldState.GroupInvite.Received -= HandleGroupInviteReceived;
        Game.Connection.OnEditableProfileRequest -= HandleEditableProfileRequest;
        Game.Connection.OnSelfProfile -= HandleSelfProfile;
        Game.Connection.OnOtherProfile -= HandleOtherProfile;
        Game.Connection.OnBodyAnimation -= HandleBodyAnimation;
        Game.Connection.OnAnimation -= HandleAnimation;
        Game.Connection.OnSound -= HandleSound;
        Game.Connection.OnCancelCasting -= CastingSystem.CancelChant;
        Game.Connection.OnMapChangePending -= HandleMapChangePending;
        Game.Connection.OnExitResponse -= HandleExitResponse;
        Game.Connection.OnRedirectReceived -= HandleRedirectReceived;
        Game.Connection.StateChanged -= HandleStateChanged;
        Game.Connection.OnHealthBar -= HandleHealthBar;
        Game.Connection.OnEffect -= HandleEffect;
        Game.Connection.OnLightLevel -= HandleLightLevel;
        Game.OnMetaDataSyncComplete -= HandleMetaDataSyncComplete;
        Game.Connection.OnDisplayReadonlyNotepad -= HandleDisplayReadonlyNotepad;
        Game.Connection.OnDisplayEditableNotepad -= HandleDisplayEditableNotepad;
        Game.Connection.OnWorldMap -= HandleWorldMap;
        Game.Connection.OnDoor -= HandleDoor;

        //unwire panel click-to-use events, on both legacy huds: WireHudPanels wired both
        foreach (var hud in new IWorldHud[] { SmallHud, LargeHud })
        {
            hud.Inventory.OnSlotClicked -= HandleInventorySlotClicked;
            hud.SkillBook.OnSlotClicked -= HandleSkillSlotClicked;
            hud.SkillBookAlt.OnSlotClicked -= HandleSkillSlotClicked;
            hud.SpellBook.OnSlotClicked -= HandleSpellSlotClicked;
            hud.SpellBookAlt.OnSlotClicked -= HandleSpellSlotClicked;
            hud.Tools.WorldSkills.OnSlotClicked -= HandleSkillSlotClicked;
            hud.Tools.WorldSpells.OnSlotClicked -= HandleSpellSlotClicked;
        }

        //stop the bed before the disposals below. a stop that does not occur is audible (the bed plays on over
        //the lobby), and StopAmbient cannot throw
        Game.SoundSystem.StopAmbient();

        //the end of the session: after a logout, an item or an ability that is gone leaves the hotbar (an item's slot
        //showed dimmed until now). A lost connection can end between the removal and the add of an equip, so the screen
        //does not know what is gone. The save goes before the reset, which empties the hotbar (BRIG-146)
        if (LoggedOut)
            WorldState.Hotbar.DropGoneEntries();

        if (HotbarUnsaved)
            SaveHotbar();

        SaveUnsavedChants();

        //a changed Diary note saves (nothing can ask at the end of the session), and the chat recording stops. A confirmed
        //exit saved the note (ConfirmExit), so a failure here comes from a session that ended with no exit: a lost
        //connection, or the window's X, which does not stop. The log has it
        if (!DiaryWindow.SaveEdit())
            NoticeDebugLog.Write("[diary] a changed note was not saved at the end of the session");

        Recorder.Stop();

        SocialFiles.EndSession();
        DataContext.LocalPlayerSettings.CloseCharacter();

        WorldState.Hotbar.Changed -= SaveHotbar;
        WorldState.Social.Changed -= OnSocialChanged;
        WorldState.ResetAll();

        MapRenderer.Dispose();
        TabMapRenderer.Dispose();
        ScissorRasterizerState.Dispose();
        DarknessRenderer.Dispose();
        WeatherRenderer.Dispose();
        SilhouetteRenderer.Dispose();
        TileCursorTexture?.Dispose();
        TileCursorDragTexture?.Dispose();
        Root?.Dispose();
        Game.AislingRenderer.ClearCompositeCache();
        Game.AislingRenderer.ClearGroupTintCache();
        Game.AislingRenderer.ClearLayerImageCache();
        Game.CreatureRenderer.Clear();
        Game.ItemRenderer.Clear();
        Game.EffectRenderer.Clear();
        Overlays.Clear();
        DebugRenderer.Clear();
    }
}