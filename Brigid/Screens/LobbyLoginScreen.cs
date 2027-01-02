#region
using System.IO.Compression;
using System.Text;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.LobbyLogin;
using Brigid.Data;
using Brigid.Data.AssetPacks;
using Brigid.Extensions;
using Brigid.Networking;
using Brigid.Networking.Definitions;
using Brigid.Rendering;
using Brigid.Systems;
using Brigid.Systems.Keybinds;
using Brigid.Utilities;
using Chaos.DarkAges.Definitions;
using DALib.Cryptography;
using DALib.Networking.Packets.Server;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Screens;

public sealed class LobbyLoginScreen : IScreen, ISaveNoticeHost
{
    private const string CONNECTION_LOST = "The connection to the server was lost.";
    private const string NOT_CONNECTED = "The client is not connected to the server.";
    private const string NO_ANSWER = "The server did not answer.";
    private const string CHOOSE_SERVER = "Close this form, then choose a server.";

    //the page that Homepage opens when the server sent none
    internal const string DEFAULT_HOMEPAGE = "https://www.hybrasyl.com/";

    //the longest time that a form waits for the server
    private const double WAIT_TIMEOUT_MS = 20_000;

    //the screen and its menu are made again on every return from the world, after a server change and after a theme change; an
    //alert shows on each menu until the player dismisses it, once per process
    private static bool NoSoundAlertDismissed;
    private static bool AssetsAlertDismissed;

    //the alerts of the saves that did not go through (SaveNotices), until the player dismisses each one: each lobby adds
    //them again, as it adds the other alerts
    private static readonly List<MenuAlert> NotSavedAlerts = [];

    //the legacy scan could not read a folder in this process, so the lobby does not scan again until the next start
    private static bool LegacyScanNotKnown;

    private readonly LobbyStart Start;
    private bool AwaitingCharFinalize;

    //the checksum of the greeting that shows now. A reconnect skips only a greeting that the player accepted
    //(ChaosGame.AcceptedGreetingCheckSum)
    private uint? ShownNoticeCheckSum;

    //flow state. Connecting is true while the lobby connection starts; a form that waits for the server is busy
    //(LobbyFormPanel.IsBusy), and the busy form is the one that a server answer is for
    private bool Connecting;
    private bool FollowingRedirect;

    //set on the thread that lost the connection; Update stops the waits of the forms on the game loop
    private volatile bool ConnectionLost;

    //true after the server greeting (or a greeting that the player accepted before). The connection buttons of the menu
    //are enabled while it is true and no form is open. A new lobby connection sets it to false
    private bool LobbyReady;

    private ChaosGame Game = null!;

    //a theme choice that the next frame saves and applies (BRIG-218); the rebuild switches the screen, which must not
    //happen inside the input dispatch
    private bool PendingThemeChange;

    //the theme that this lobby was made with. The active theme is not the test for a rebuild: an install or a remove
    //changes it at once (BRIG-133)
    private UiThemePack? MadeWith;
    private ThemeInstallFlow ThemeInstall = null!;
    private OkPopupMessageControl LobbyLoginPopupMessage = null!;
    private CertificateTrustPromptControl TrustPrompt = null!;
    private InsecureConnectionPromptControl InsecurePrompt = null!;

    private IList<ServerEntry> ServerList = [];
    private WorldSelectControl WorldList = null!;

    //the Servers window of the Servers icon, with its Add form and its remove prompt (BRIG-218)
    private SavedServersFlow SavedServers = null!;

    //a greeting that arrived while another panel was on the control stack (the Servers window, its form or its prompt,
    //the About text or the Story); it shows when they close, so that it is not under them and does not take their keys
    private string? PendingGreeting;

    //a saved server that the player picked; the next frame makes it the lobby server and connects to it
    private SavedServer? PendingServerChange;

    //a server table that arrived while a form was open; the server list shows when the form closes
    private bool ServerListPending;

    //the menu button that Enter clicks again: a text button or an icon (BRIG-218)
    private ButtonBase? LastClickedButton;

    //ui panels
    private MainMenuControl Menu = null!;
    private ServerGreetingControl Greeting = null!;
    private CharacterCreatorControl Creator = null!;
    private LoginFormControl LoginForm = null!;
    private PasswordFormControl PasswordForm = null!;

    /// <inheritdoc />
    public UIPanel? Root { get; private set; }

    //the Config panel opens at the start: the lobby is made again after a theme change from the panel
    private readonly bool OpenConfig;

    //the greeting of the kept connection could not be read, and its alert was still shown; the new lobby shows it again
    private readonly bool GreetingUnreadable;

    /// <param name="start">Why the lobby starts.</param>
    /// <param name="openConfig">Opens the Config panel at the start, as after a theme change from the panel (BRIG-218).</param>
    /// <param name="greetingUnreadable">The greeting of the kept connection could not be read, so the alert shows again.</param>
    public LobbyLoginScreen(LobbyStart start = LobbyStart.Fresh, bool openConfig = false, bool greetingUnreadable = false)
    {
        Start = start;
        OpenConfig = openConfig;
        GreetingUnreadable = greetingUnreadable && (start == LobbyStart.KeepConnection);
    }

    private bool ReturningFromWorld => Start == LobbyStart.ReturningFromWorld;

    /// <inheritdoc />
    public void Dispose() => Root?.Dispose();

    /// <inheritdoc />
    public void Draw(SpriteBatch spriteBatch, GameTime gameTime)
    {
        //the lobby/login screen has no world layer — its background and controls live in Root and render in the
        //native-resolution UI pass (DrawUi). Nothing is drawn into the world render target here.
    }

    /// <inheritdoc />
    public void DrawNative(SpriteBatch spriteBatch, float scaleX, float scaleY)
    {
        spriteBatch.Begin(samplerState: GlobalSettings.Sampler, transformMatrix: Matrix.CreateScale(scaleX, scaleY, 1f));
        Root!.Draw(spriteBatch);
        DebugOverlay.SnapshotDrawCount();
        spriteBatch.End();
    }

    /// <inheritdoc />
    public void Initialize(ChaosGame game)
    {
        Game = game;

        Game.Connection.StateChanged += OnConnectionStateChanged;
        Game.Connection.WorldEntering += OnWorldEntering;
        Game.Connection.OnError += OnConnectionError;
        Game.Connection.OnServerTableReceived += OnServerTableReceived;
        Game.Connection.OnRedirectReceived += OnRedirectReceived;
        Game.Connection.OnLoginMessage += OnLoginMessage;
        Game.Connection.OnLoginNotice += OnLoginNotice;
        Game.Connection.OnLoginControl += OnLoginControlReceived;
    }

    /// <inheritdoc />
    public void LoadContent(GraphicsDevice graphicsDevice)
    {
        //each lobby applies the saved theme before it builds its controls, so a choice in the lobby shows after its
        //rebuild (BRIG-218)
        UiThemeChoices.Apply(ClientSettings.UiTheme);
        MadeWith = AssetPackRegistry.GetUiThemePack();

        //the display face of the theme too, before the first draw of the new controls
        ThemeArt.EnsureThemeFonts();

        WorldList = new WorldSelectControl();

        Menu = new MainMenuControl();
        Menu.ContinueButton.Clicked += OnContinueClicked;
        Menu.ExitButton.Clicked += OnExitClicked;
        Menu.CreateButton.Clicked += OnCreateClicked;
        Menu.PasswordButton.Clicked += OnPasswordClicked;
        Menu.HomepageButton.Clicked += OnHomepageClicked;
        WireConfig();

        //Enter clicks the last of these again; Config opens and closes a panel, so it is not one of them
        foreach (var button in (ButtonBase[]) [
                     Menu.CreateButton,
                     Menu.ContinueButton,
                     Menu.PasswordButton,
                     Menu.StoryButton,
                     Menu.ExitButton,
                     Menu.ServersButton,
                     Menu.HomepageButton,
                     Menu.AboutButton
                 ])
            button.Clicked += () => LastClickedButton = button;

        Greeting = new ServerGreetingControl();
        Greeting.Accepted += OnLoginAccepted;
        Greeting.Declined += OnGreetingDeclined;

        //the greeting covers the menu buttons and the alerts until the player answers it. Each lobby connection waits for
        //it with them hidden (BeginLobbyConnect); a return from the world in the Login state gets no greeting
        Greeting.VisibilityChanged += visible => Menu.SetCovered(visible);

        //the server list covers the menu too. When it closes before the greeting, the menu waits for the greeting again
        WorldList.VisibilityChanged += visible =>
        {
            if (visible)
                Menu.SetCovered(true);
            else if (LobbyReady)
                Menu.SetCovered(false);
            else
                Menu.CoverUntilGreeting();
        };

        Creator = new CharacterCreatorControl(Game.AislingRenderer, CharacterCreatorControl.DyeSwatchColor);
        Creator.OnOk += OnCharCreateOkClicked;
        Creator.OnCancel += OnCharCreateCancelClicked;

        LoginForm = new LoginFormControl();
        LoginForm.OnOk += OnLoginOkClicked;
        LoginForm.OnCancel += OnLoginCancelClicked;

        PasswordForm = new PasswordFormControl();
        PasswordForm.OnOk += OnPasswordChangeOkClicked;
        PasswordForm.OnCancel += OnPasswordChangeCancelClicked;

        WorldList.OnWorldSelected += OnWorldSelected;

        SavedServers = new SavedServersFlow(server => GlobalSettings.IsLobbyServer(server.Host, server.Port), () => LauncherConfig.Save());
        SavedServers.ServerChosen += server => PendingServerChange = server;
        Menu.ServersButton.Clicked += () => SavedServers.Show();

        //with no server the lobby cannot go on, so a cancel closes the connection, and the offline alert offers Reconnect
        WorldList.Cancelled += () => Game.Connection.Disconnect();

        LobbyLoginPopupMessage = new OkPopupMessageControl("Notification")
        {
            ZIndex = 1,
            Name = "LobbyLoginPopupMessage"
        };
        LobbyLoginPopupMessage.OnOk += OnLobbyLoginPopupMessageOk;

        //the connection prompts can open while a notice above is still up; keep them on top so the visible prompt
        //is the one the control stack routes Enter/Escape to
        TrustPrompt = new CertificateTrustPromptControl { Name = "TrustPrompt", ZIndex = 3 };
        TrustPrompt.OnTrusted += OnCertificateTrusted;
        TrustPrompt.OnDeclined += CertificateTrustStore.Decline;

        InsecurePrompt = new InsecureConnectionPromptControl { Name = "InsecurePrompt", ZIndex = 3 };
        InsecurePrompt.OnContinued += OnInsecureConnectionAccepted;
        InsecurePrompt.OnRefused += OnInsecureConnectionRefused;

        Root = new LobbyRootPanel
        {
            Name = "LobbyRoot",
            Width = ChaosGame.VIRTUAL_WIDTH,
            Height = ChaosGame.VIRTUAL_HEIGHT
        };
        Root.AddChild(Menu);
        Root.AddChild(Greeting);
        Root.AddChild(LoginForm);
        Root.AddChild(WorldList);
        SavedServers.AddTo(Root);
        ThemeInstall.AddTo(Root, 1);
        Root.AddChild(Creator);
        Root.AddChild(PasswordForm);
        Root.AddChild(LobbyLoginPopupMessage);
        Root.AddChild(TrustPrompt);
        Root.AddChild(InsecurePrompt);

        //build ui atlas after all login controls are constructed
        UiRenderer.Instance?.BuildAtlas();

        WireRootInputHandlers();

        //a lobby modal (a form, the greeting, a prompt) takes the mouse; ScreenManager.Switch resets this for the world
        Game.Dispatcher.EnforceModals = true;

        //the saved volumes apply in the lobby too, not only from the world
        ClientChoices.ApplySavedVolumes(Game.SoundSystem);

        if (OpenConfig)
            Menu.Config.Open();

        Menu.Alerts.Dismissed += OnAlertDismissed;
        MaybeAddLegacyImportAlert();
        MaybeAddNoSoundAlert();
        MaybeAddAssetsAlert();
        NotSavedAlerts.ForEach(Menu.Alerts.Add);

        //a logout redirect leaves the client connected to the login server. A server that closes the connection at
        //logout leaves no connection, and a login or a create would then wait for a reply that never comes, so start
        //again from the lobby
        if (ReturningFromWorld && (Game.Connection.State == ConnectionState.Login))
        {
            //already connected to login server via redirect — skip lobby handshake, show login directly. The greeting
            //was accepted before the world, so the menu is ready when the login form closes
            LobbyReady = true;
            LoginForm.Show();

            //the answer to the homepage request of the logout hop came while the world screen was shown
            Game.Connection.RequestHomepage();
        } else if ((Start == LobbyStart.KeepConnection) && (Game.Connection.State == ConnectionState.Login))
        {
            //a lobby made again on the same server after a theme change: the connection stays,
            //so the menu is ready at once. The homepage URL came to the screen before, so ask for it again
            LobbyReady = true;
            Game.Connection.RequestHomepage();

            if (GreetingUnreadable)
                Menu.Alerts.Add(MenuAlerts.GreetingUnreadable());
        } else if ((Start == LobbyStart.Offline) && (Game.Connection.State == ConnectionState.Disconnected))

            //a lobby made again with no connection stays offline: the player connects with Reconnect
            ShowOffline();
        else

            //fresh start, a new server, or the server closed the connection — connect to lobby
            BeginLobbyConnect();
    }

    /// <inheritdoc />
    public void UnloadContent()
    {
        Game.Connection.StateChanged -= OnConnectionStateChanged;
        Game.Connection.WorldEntering -= OnWorldEntering;
        Game.Connection.OnError -= OnConnectionError;
        Game.Connection.OnServerTableReceived -= OnServerTableReceived;
        Game.Connection.OnRedirectReceived -= OnRedirectReceived;
        Game.Connection.OnLoginMessage -= OnLoginMessage;
        Game.Connection.OnLoginNotice -= OnLoginNotice;
        Game.Connection.OnLoginControl -= OnLoginControlReceived;
    }

    /// <inheritdoc />
    public void Update(GameTime gameTime)
    {
        RefreshWindowSizeLimit(gameTime);

        //a saved server from the Servers window becomes the lobby server, and a new lobby connects to it. This is first: a
        //theme makes the lobby again too, and the choice of the server would go with the old lobby. The game holds a theme
        //file that is ready, and the new lobby takes it
        if (PendingServerChange is { } chosen)
        {
            PendingServerChange = null;

            if (SwitchToServer(chosen, Game.UseLobbyServer))
            {
                Game.Screens.Switch(new LobbyLoginScreen(LobbyStart.Fresh));

                return;
            }
        }

        //a theme file that is ready waits for the open form or message, and then the change of theme does not
        if (Game.Dispatcher.TopControl is not { Visible: true })
            ThemeInstall.Update();

        //a theme change makes the lobby again, also at the top of a frame (BRIG-218). The themed controls size themselves
        //for the theme when they are made. The change waits while the lobby waits for its greeting or a panel is on the
        //control stack (a form, a message, the Servers window), so that the rebuild does not drop them
        if (PendingThemeChange
            && !ThemeChangeWaits(
                LobbyReady,
                Game.Connection.State,
                Game.Dispatcher.TopControl is { Visible: true },
                Menu.IsWaitingForGreeting))
        {
            PendingThemeChange = false;

            if (!ReferenceEquals(AssetPackRegistry.ResolveUiTheme(ClientSettings.UiTheme), MadeWith))
            {
                Game.Screens.Switch(
                    new LobbyLoginScreen(
                        RebuildStart(LobbyReady, Game.Connection.State),
                        Menu.IsConfigOpen,
                        Menu.Alerts.Contains(MenuAlerts.GREETING_UNREADABLE_ID)));

                return;
            }
        }

        MaybeShowTrustPrompt();
        MaybeShowInsecurePrompt();

        if (ConnectionLost && !DecidesLaterForQueuedPackets(FollowingRedirect, Game.Connection.Client.HasQueuedPackets))
        {
            ConnectionLost = false;

            if (IsLostConnection(FollowingRedirect, Game.Connection.State))
            {
                StopWaitsOnConnectionLoss();
                ShowOffline();
            }
        }

        StopWaitsThatTimedOut();

        //a cover or a modal (the greeting, a form, a prompt, the Servers window) over the middle of the menu holds the
        //Config panel: it hides, and opens again when the menu is clear
        Menu.HoldConfig(Menu.IsCovered || (Game.Dispatcher.TopModal is not null));

        if ((PendingGreeting is { } greeting) && !MustWaitFor(Greeting))
        {
            PendingGreeting = null;
            Greeting.Show(greeting);
        }

        if (ServerListPending && !ListMustWait)
        {
            ServerListPending = false;
            WorldList.Show();
        }

        Game.Dispatcher.ProcessInput(Root!, gameTime);

        //polled after the input, so that a form that the input opens or closes disables or enables the buttons in the
        //same frame. The transport changes on the connect task, and this loop is the thread that can touch the control
        //tree. The lobby learns the server name after the connection. The menu changes nothing when the state is the
        //same
        Menu.SetButtonsEnabled(LobbyReady && !AnyFormOpen);
        Menu.SetConnection(
            GlobalSettings.LobbyHost,
            Game.Connection.Client.Negotiated is not null,
            Game.Connection.ServerName);

        Root!.Update(gameTime);
    }

    /// <summary>
    ///     Raises the certificate prompt from the game loop rather than from the connect failure that
    ///     produced it: that failure surfaces on the connect task's thread, and building a modal there
    ///     would mutate the control tree while this loop is drawing it.
    /// </summary>
    private void MaybeShowTrustPrompt()
    {
        if (TrustPrompt.Visible || CertificateTrustStore.Pending is not { } pending)
            return;

        Connecting = false;
        TrustPrompt.Show(pending);
    }

    /// <summary>
    ///     Raises the downgrade warning, from the game loop for the same reason as the trust prompt. The
    ///     trust prompt wins a tie: it is about a connection that has already been refused, while this
    ///     one is about a connection that is live and about to be given a password.
    /// </summary>
    private void MaybeShowInsecurePrompt()
    {
        if (TrustPrompt.Visible || InsecurePrompt.Visible || CertificateTrustStore.PendingDowngrade is not { } server)
            return;

        Connecting = false;
        InsecurePrompt.Show(server);
    }

    private void OnCertificateTrusted(string server, string fingerprint, CertificateTrustPath path)
    {
        CertificateTrustStore.Trust(server, fingerprint, path);

        //the refusal that raised the prompt already dropped the connection, so accepting means
        //reconnecting. A hop reached by redirect is retried as that hop — restarting at the lobby would
        //throw away a login the user has already completed.
        if (Game.Connection.RetryLastRedirect())
        {
            Menu.Alerts.Remove(MenuAlerts.OFFLINE_ID);
            Menu.Alerts.Remove(MenuAlerts.GREETING_UNREADABLE_ID);

            return;
        }

        BeginLobbyConnect();
    }

    private void OnInsecureConnectionAccepted(string server)
    {
        CertificateTrustStore.ClearDowngrade(server, true);
        NoticeDebugLog.Write($"user accepted an unencrypted connection to {server}");
    }

    private void OnInsecureConnectionRefused(string server)
    {
        CertificateTrustStore.ClearDowngrade(server, false);
        NoticeDebugLog.Write($"user refused an unencrypted connection to {server}");

        Game.Connection.Disconnect();
        LobbyLoginPopupMessage.Show("Disconnected. The server did not offer an encrypted connection.");
    }

    private void WireRootInputHandlers() => ((LobbyRootPanel)Root!).Screen = this;

    #region Button Handlers
    private bool AnyFormOpen => LoginForm.Visible || PasswordForm.Visible || Creator.Visible;

    //a panel that goes on the control stack (the world list, the greeting) waits for every other visible panel on it: a
    //form (a form that timed out stays open while the lobby connects again), a prompt, a message, the Servers window, the
    //About text (which is not modal) or the Story. Over such a panel it would take the keys and the clicks that the panel
    //waits for. The insecure connection prompt opens at the connection, before the server table comes
    private bool MustWaitFor(UIPanel panel) => MustWait(Game.Dispatcher.TopControl, panel);

    private bool ListMustWait => MustWaitFor(WorldList);

    /// <summary>True when <paramref name="top" />, the top of the control stack, is another panel that shows. Internal for the tests.</summary>
    internal static bool MustWait(UIPanel? top, UIPanel panel) => top is { Visible: true } && (top != panel);

    /// <summary>True for Ctrl+L while the debug overlay is up: the test world list. Internal for the tests.</summary>
    internal static bool OpensTestWorldList(KeyDownEvent e, bool debugOverlay) => debugOverlay && e is { Key: Keys.L, Ctrl: true };

    //a form that timed out stays open while the lobby connects again; with several servers, the list waits for it to close
    private string NotConnectedMessage => ServerListPending ? CHOOSE_SERVER : NOT_CONNECTED;

    private void OnContinueClicked()
    {
        if (Connecting || AnyFormOpen)
            return;

        LoginForm.Show();
    }

    private void OnExitClicked() => Game.Exit();

    //the Config panel changes each setting through ClientChoices, as the world's Options and pause menu do (BRIG-218)
    private void WireConfig()
    {
        var config = Menu.Config;

        config.ThemeChosen += ChangeTheme;
        config.ButtonFontChosen += ClientChoices.SetButtonFont;

        ThemeInstall = new ThemeInstallFlow(Game.ThemeInstalls, config.Theme, ChangeTheme);

        config.FontRequested += () => config.SetFont(ClientChoices.CycleFont());
        config.ShowToastsChanged += ClientChoices.SetShowToasts;
        config.SoundVolumeChanged += volume => ClientChoices.SetSoundVolume(Game.SoundSystem, volume);
        config.MusicVolumeChanged += volume => ClientChoices.SetMusicVolume(Game.SoundSystem, volume);
        config.AmbienceVolumeChanged += volume => ClientChoices.SetAmbienceVolume(Game.SoundSystem, volume);
        config.WindowSizeStepped += step => ShowWindowSize(ClientChoices.StepWindowSize(Game, step));
        config.ShowLauncherAtStartChanged += ClientChoices.SetShowLauncherAtStart;

        //the settings can change while the panel is closed (Alt+Enter), so the panel reads them at each open
        config.VisibilityChanged += visible =>
        {
            if (!visible)
                return;

            config.SetTheme(ClientSettings.UiTheme);
            config.SetButtonFont(ClientSettings.ButtonFont);
            config.SetFont(FontEngine.Instance.ActiveFontName);
            config.SetShowToasts(ClientSettings.ShowToasts);
            config.SetVolumes(ClientSettings.SoundVolume, ClientSettings.MusicVolume, ClientSettings.AmbienceVolume);
            ShowWindowSize(Game.CurrentWindowMultiplier);
            config.SetShowLauncherAtStart(LauncherConfig.ShowLauncherAtStart);
        };
    }

    private void ShowWindowSize(int multiplier)
    {
        ShownWindowLimit = Game.MaxWindowMultiplierForDisplay();
        Menu.Config.SetWindowSize(multiplier, ShownWindowLimit);
    }

    //the largest window size that the Config panel shows. A move of the window to another display changes the limit, and
    //no event tells of the move, so the open panel checks it two times a second
    private int ShownWindowLimit;
    private double WindowLimitCheckMs;
    private const double WINDOW_LIMIT_CHECK_MS = 500;

    private void RefreshWindowSizeLimit(GameTime gameTime)
    {
        if (!Menu.Config.Visible)
            return;

        WindowLimitCheckMs += gameTime.ElapsedGameTime.TotalMilliseconds;

        if (WindowLimitCheckMs < WINDOW_LIMIT_CHECK_MS)
            return;

        WindowLimitCheckMs = 0;

        if (Game.MaxWindowMultiplierForDisplay() != ShownWindowLimit)
            ShowWindowSize(Game.CurrentWindowMultiplier);
    }

    private void OnCreateClicked()
    {
        if (Connecting || AnyFormOpen)
            return;

        Creator.Show();
    }

    private void OnCharCreateOkClicked()
    {
        if (Game.Connection.State != ConnectionState.Login)
        {
            Creator.ShowError(NotConnectedMessage);

            return;
        }

        var name = Creator.NameField.Text;
        var password = Creator.PasswordField.Text;

        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(password))
        {
            Creator.ShowError("Name and password are required.");

            return;
        }

        if (password != Creator.PasswordConfirmField.Text)
        {
            Creator.ShowError("Passwords do not match.");
            Creator.ClearPasswords();

            return;
        }

        AwaitingCharFinalize = false;
        Creator.SetBusy(true);
        Game.Connection.CreateCharInitial(name, password);
    }

    private void OnCharCreateCancelClicked() => CloseForm(Creator);

    private void OnPasswordClicked()
    {
        if (Connecting || AnyFormOpen)
            return;

        PasswordForm.Show();
    }

    private void OnPasswordChangeOkClicked()
    {
        var name = PasswordForm.NameField.Text;
        var currentPassword = PasswordForm.CurrentPasswordField.Text;
        var newPassword = PasswordForm.NewPasswordField.Text;

        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(currentPassword) || string.IsNullOrWhiteSpace(newPassword))
        {
            PasswordForm.ShowError("All fields are required.");

            return;
        }

        if (newPassword != PasswordForm.ConfirmPasswordField.Text)
        {
            PasswordForm.ShowError("New passwords do not match.");
            PasswordForm.ClearNewPasswords();

            return;
        }

        //a change sent with no connection gets no answer, so the form would wait with no way out
        if (Game.Connection.State != ConnectionState.Login)
        {
            PasswordForm.ShowError(NotConnectedMessage);

            return;
        }

        PasswordForm.SetBusy(true);
        Game.Connection.ChangePassword(name, currentPassword, newPassword);
    }

    private void OnPasswordChangeCancelClicked() => CloseForm(PasswordForm);

    private void OnHomepageClicked() => Browser.Open(HomepageFor(Game.LobbyHomepage?.Url));

    /// <summary>
    ///     The page that Homepage opens: the URL that the server sent for its homepage request (0x68), else the Hybrasyl
    ///     homepage, so the button works offline and on a server that does not answer the request (BRIG-218).
    /// </summary>
    internal static string HomepageFor(string? serverUrl) => Browser.TryGetWebUri(serverUrl, out var uri) ? uri.AbsoluteUri : DEFAULT_HOMEPAGE;

    private void OnLoginOkClicked()
    {
        var username = LoginForm.NameField.Text;
        var password = LoginForm.PasswordField.Text;

        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            LoginForm.ShowError("Name and password are required.");

            return;
        }

        //a login sent with no connection gets no answer, so the form would wait with no way out
        if (Game.Connection.State != ConnectionState.Login)
        {
            LoginForm.ShowError(NotConnectedMessage);

            return;
        }

        LoginForm.SetBusy(true);

        Game.Connection.Login(username, password);
    }

    private void OnLoginCancelClicked() => CloseForm(LoginForm);

    //closes a form. A form that waits for the server also ends its wait
    private void CloseForm(LobbyFormPanel form)
    {
        var waited = form.IsBusy;
        form.Hide();

        if (waited)
            AbandonWait();
    }

    //a form that waits longer than WAIT_TIMEOUT_MS stays open with an error, and its wait ends
    private void StopWaitsThatTimedOut()
    {
        foreach (var form in (LobbyFormPanel[]) [Creator, PasswordForm, LoginForm])
            if (form.IsBusy && (form.BusyMs >= WAIT_TIMEOUT_MS))
            {
                NoticeDebugLog.Write($"lobby: {form.Name} waited {form.BusyMs:F0} ms with no answer");
                form.SetBusy(false);
                form.ShowError(NO_ANSWER);
                AbandonWait();
            }
    }

    //ends a wait for the server. The server does not see a cancel, so its answer would still arrive and go to the next
    //form that waits (BRIG-117). The screen closes the connection and connects to the lobby again, so that the answer
    //does not arrive. A login that reached the world keeps its connection: the screen switches to the world
    private void AbandonWait()
    {
        AwaitingCharFinalize = false;

        if (Game.Connection.State == ConnectionState.World)
            return;

        Game.Connection.Disconnect();
        BeginLobbyConnect();
    }

    private void OnLobbyLoginPopupMessageOk() => LobbyLoginPopupMessage.Hide();

    /// <summary>
    ///     Shows a save that did not go through as a main-menu alert (<see cref="SaveNotices" />), at this lobby and at each
    ///     later one until the player dismisses it.
    /// </summary>
    public void ShowSaveNotice(GuardedFile file, SaveResult result)
    {
        var alert = MenuAlerts.NotSaved(file, result);
        NotSavedAlerts.RemoveAll(shown => shown.Id == alert.Id);
        NotSavedAlerts.Add(alert);
        Menu.Alerts.Add(alert);
    }

    //── alert that the audio libraries are missing, until the player dismisses it ──
    private void MaybeAddNoSoundAlert()
    {
        if (NoSoundAlertDismissed || !Game.SoundSystem.MixerLibraryMissing)
            return;

        Menu.Alerts.Add(MenuAlerts.NoSound(OperatingSystem.IsLinux()));
    }

    //── alert that the assets folder could not be listed, until the player dismisses it ──
    private void MaybeAddAssetsAlert()
    {
        if (AssetsAlertDismissed || AssetPackRegistry.UnlistableFolder is not { } folder)
            return;

        Menu.Alerts.Add(MenuAlerts.AssetsUnlistable(folder));
    }

    private static void OnAlertDismissed(string id)
    {
        if (id == MenuAlerts.NO_SOUND_ID)
            NoSoundAlertDismissed = true;
        else if (id == MenuAlerts.ASSETS_UNLISTABLE_ID)
            AssetsAlertDismissed = true;
        else
            NotSavedAlerts.RemoveAll(alert => alert.Id == id);
    }

    //── legacy character-data import offer, until the player decides ──

    private void MaybeAddLegacyImportAlert()
    {
        //ask only until the player decides, and only when there is legacy per-character config to import; a temporary app
        //folder (BRIGID_APP_ROOT) finds none (AppPaths.LegacySource)
        if (!ScansForLegacyImport(ClientSettings.LegacyCharacterImport, LegacyScanNotKnown, GlobalSettings.IsCursed))
            return;

        switch (LegacyImportStepFor(DataContext.LocalPlayerSettings.HasLegacyCharacterData()))
        {
            case LegacyImportStep.Wait:
                LegacyScanNotKnown = true;

                break;

            case LegacyImportStep.Skip:
                //nothing to import — record the decision, so that the next start does not look or ask again
                SetMigrationDecision(ClientSettings.MigrationSkip);

                break;

            case LegacyImportStep.Ask:
                //the alert removes itself when the player picks an action; with no answer it shows again at the next start
                Menu.Alerts.Add(
                    MenuAlerts.LegacyImport(
                        static () => SetMigrationDecision(ClientSettings.MigrationImport),
                        static () => SetMigrationDecision(ClientSettings.MigrationSkip)));

                break;
        }
    }

    /// <summary>What the lobby does with the legacy import offer for a result of the legacy scan.</summary>
    public enum LegacyImportStep
    {
        /// <summary>No legacy data: record the decision, so that the next start does not look again.</summary>
        Skip,

        /// <summary>Legacy data to import: show the offer.</summary>
        Ask,

        /// <summary>A folder could not be read, so it is not known: record no decision, and look again at the next start.</summary>
        Wait
    }

    /// <summary>
    ///     True when the lobby scans for legacy character data to offer the import: until the player decides, not again in
    ///     a session after a scan that could not read a folder (a folder that is always denied, a <c>lost+found</c>, would
    ///     scan and log at each lobby), and only on a retail lobby, because only the retail profile imports
    ///     (<c>LocalPlayerSettingsRepository.ImportsLegacyInto</c>). Internal for the tests.
    /// </summary>
    internal static bool ScansForLegacyImport(int decision, bool scanNotKnown, bool retailLobby)
        => (decision == ClientSettings.MigrationUndecided) && !scanNotKnown && retailLobby;

    /// <summary>The step for a result of <c>HasLegacyCharacterData</c>. Internal for the tests.</summary>
    internal static LegacyImportStep LegacyImportStepFor(bool? hasLegacyData)
        => hasLegacyData switch
        {
            true  => LegacyImportStep.Ask,
            false => LegacyImportStep.Skip,
            null  => LegacyImportStep.Wait
        };

    private static void SetMigrationDecision(int decision)
    {
        ClientSettings.LegacyCharacterImport = decision;
        ClientSettings.Save();
    }

    /// <summary>
    ///     Saves <paramref name="theme" /> as the player's theme at once and applies it in the lobby (BRIG-218): at the
    ///     start of a frame, the lobby is made again under the new theme, and the lobby connection stays when it is ready.
    ///     The save comes first, so a lobby that a server change makes before the rebuild also applies the theme. A theme
    ///     that is already active is only saved.
    /// </summary>
    internal void ChangeTheme(string? theme)
    {
        UiThemeChoices.Save(theme);
        PendingThemeChange = true;
    }

    /// <summary>
    ///     How a lobby that is made again starts (after a theme change): the connection stays when the lobby is ready and on
    ///     the login server; a lobby with no connection stays offline; else the new lobby connects again. Internal for the
    ///     tests.
    /// </summary>
    internal static LobbyStart RebuildStart(bool lobbyReady, ConnectionState state)
        => state switch
        {
            ConnectionState.Login when lobbyReady => LobbyStart.KeepConnection,
            ConnectionState.Disconnected => LobbyStart.Offline,
            _ => LobbyStart.Fresh
        };

    /// <summary>
    ///     Saves <paramref name="chosen" /> as the selected server and makes it the lobby server through
    ///     <paramref name="useLobbyServer" /> (<c>ChaosGame.UseLobbyServer</c>). True when the lobby server changed, so a
    ///     new lobby connects to it. Internal for the tests.
    /// </summary>
    internal static bool SwitchToServer(SavedServer chosen, Func<string, int, bool> useLobbyServer)
    {
        LauncherConfig.SelectedServer = chosen.Key;
        LauncherConfig.Save();

        return useLobbyServer(chosen.Host, chosen.Port);
    }

    /// <summary>
    ///     True when Enter presses the last button that the player clicked again: no panel is on the control stack, the
    ///     menu does not wait for the greeting, and the Config panel is closed. A held Enter presses it once, not at each
    ///     key repeat, and Enter with Ctrl, Alt or Cmd does not press it. Internal for the tests.
    /// </summary>
    internal static bool RepeatsLastButton(KeyDownEvent e, int controlStackCount, bool waitingForGreeting, bool configOpen)
        => e is { Key: Keys.Enter, IsRepeat: false, Ctrl: false, Alt: false, Meta: false } && (controlStackCount == 0) && !waitingForGreeting && !configOpen;

    /// <summary>
    ///     True while a theme change must wait: a panel is on the control stack (<paramref name="busy" />), or the lobby is
    ///     connecting, is not ready and still waits for the greeting, so that a rebuild would drop the connection and show
    ///     the greeting again. When the greeting wait ends with no greeting, the change does not wait: the new lobby connects
    ///     again. Internal for the tests.
    /// </summary>
    internal static bool ThemeChangeWaits(bool lobbyReady, ConnectionState state, bool busy, bool waitingForGreeting)
        => busy
           || (!lobbyReady
               && waitingForGreeting
               && state is ConnectionState.Connecting or ConnectionState.Lobby or ConnectionState.Login);

    //Ctrl+T while the debug overlay is up: the next installed theme, then the flat look, so that a test steps through the
    //themes with no panel open
    private void ChangeToNextTheme() => ChangeTheme(UiThemeChoices.NextAfter(UiThemeChoices.Installed(), ClientSettings.UiTheme));

    //the name of the test world list, which is not the list of the lobby
    private const string TEST_WORLD_LIST = "worldselect_test";

    //the title of the test world list, so that it is not taken for the server's list
    private const string TEST_WORLD_LIST_TITLE = "Worlds (test)";

    /// <summary>
    ///     Ctrl+L while the debug overlay is up: the world list with sample worlds (BRIG-217). No server sends more than one
    ///     world now, so the list has no other way to show. A pick or a cancel writes a log line, and sends nothing.
    /// </summary>
    private void ShowTestWorldList()
    {
        if (Root!.FindChild<WorldSelectControl>(TEST_WORLD_LIST) is not { } list)
        {
            list = NewTestWorldList();
            Root.AddChild(list);
        }

        list.SetWorlds(TestWorlds());
        list.Show();
    }

    /// <summary>The test world list: its own name and title, and a log line in place of a send. Internal for the tests.</summary>
    internal static WorldSelectControl NewTestWorldList()
    {
        var list = new WorldSelectControl(TEST_WORLD_LIST_TITLE) { Name = TEST_WORLD_LIST, ZIndex = 2 };
        list.OnWorldSelected += id => NoticeDebugLog.Write($"[test world list] picked world {id}; nothing is sent");
        list.Cancelled += () => NoticeDebugLog.Write("[test world list] cancelled; the connection stays");

        return list;
    }

    //three named worlds, then enough more that the list scrolls
    internal static IList<ServerEntry> TestWorlds()
    {
        string[] named = ["Temuair;The main world", "Medenia;A second world", "Test;A world for tests"];

        return Enumerable.Range(1, ServerListModal.MAX_ROWS + 4)
                         .Select(i => new ServerEntry
                         {
                             Id = (byte)i,
                             Name = i <= named.Length ? named[i - 1] : $"Sample {i};A sample world",
                             IpAddress = System.Net.IPAddress.Loopback,
                             Port = 2610
                         })
                         .ToList();
    }

    private void OnWorldSelected(byte serverId) => SelectWorld(serverId, ServerList.FirstOrDefault(s => s.Id == serverId)?.SplitNameDescription().Name);

    //the kept homepage belongs to the world that sent it, so a pick of another world forgets it: Homepage does not open the
    //page of the last world while the new one has not answered. Assigning ServerName raises ServerNameChanged, and the window
    //title refreshes itself (see the ChaosGame constructor)
    private void SelectWorld(byte id, string? name)
    {
        if (!KeepsHomepage(Game.LobbyHomepage?.World, name))
            Game.LobbyHomepage = null;

        if (name is not null)
            Game.Connection.ServerName = name;

        Game.Connection.SelectServer(id);
    }

    /// <summary>True when the homepage of <paramref name="homepageWorld" /> stays at a pick of <paramref name="pickedWorld" />: the same world. Internal for the tests.</summary>
    internal static bool KeepsHomepage(string? homepageWorld, string? pickedWorld) => pickedWorld is not null && string.Equals(homepageWorld, pickedWorld, StringComparison.Ordinal);
    #endregion

    #region Connection Flow
    private async void BeginLobbyConnect()
    {
        Connecting = true;
        Menu.Alerts.Remove(MenuAlerts.OFFLINE_ID);
        Menu.Alerts.Remove(MenuAlerts.GREETING_UNREADABLE_ID);
        Menu.CoverUntilGreeting();

        //a new connection needs the greeting, or the cached greeting, again before the connection buttons are enabled
        LobbyReady = false;

        await Game.Connection.ConnectToLobbyAsync(
            GlobalSettings.LobbyHost,
            GlobalSettings.LobbyPort,
            DataContext.ClientVersion);
    }

    //the world connection is up and its first packets are in: switch now, on the game thread, before ProcessPackets
    //dispatches them (no UI walk runs at this point). A connection that closed before this never raises it, and the
    //lobby handles that as a lost connection.
    private void OnWorldEntering() => Game.Screens.Switch(new WorldScreen());

    private void OnConnectionStateChanged(ConnectionState oldState, ConnectionState newState)
    {
        switch (newState)
        {
            case ConnectionState.Lobby:
                FollowingRedirect = false;

                break;

            case ConnectionState.Login:
                FollowingRedirect = false;
                Connecting = false;

                //the greeting (OnLoginNotice) makes the lobby ready
                break;

            //the switch to the world screen is OnWorldEntering, on the game thread before the first world packet
            case ConnectionState.World:
                FollowingRedirect = false;

                break;

            //a redirect closes the old connection (from Lobby or Login) before it connects to the next server: that is not a
            //lost connection, so a form that waits keeps waiting. A redirect that cannot connect goes from Connecting
            case ConnectionState.Disconnected when FollowingRedirect:
                Connecting = false;

                if (oldState != ConnectionState.Connecting)
                    break;

                FollowingRedirect = false;
                ConnectionLost = true;

                break;

            case ConnectionState.Disconnected:
                Connecting = false;
                ConnectionLost = true;

                break;
        }
    }

    /// <summary>
    ///     Whether a close that the network thread reported is a lost connection, decided on the game loop. A server can
    ///     send a Redirect and close in one read: the close then comes before the game loop handles the Redirect, and the
    ///     redirect goes on to the next server, so a form that waits keeps waiting (BRIG-180). A redirect that cannot
    ///     connect goes to Disconnected, which is a lost connection.
    /// </summary>
    internal static bool IsLostConnection(bool followingRedirect, ConnectionState state)
        => !followingRedirect || (state == ConnectionState.Disconnected);

    /// <summary>
    ///     Whether a close waits for the next drain before <see cref="IsLostConnection" /> decides. A server close keeps
    ///     the packets that came before it, and a Redirect and a close can come between the drain and this update. While
    ///     no redirect is under way and packets wait, the screen decides after the game loop handles them.
    /// </summary>
    internal static bool DecidesLaterForQueuedPackets(bool followingRedirect, bool packetsWait) => packetsWait && !followingRedirect;

    private void OnConnectionError(string error)
    {
        FollowingRedirect = false;
        Connecting = false;
        ConnectionLost = true;
    }

    //with no connection, the menu disables the connection buttons and shows the offline alert with Reconnect. The
    //greeting and the server list need the connection, so they close. Runs on the game loop, from Update
    private void ShowOffline()
    {
        if (Game.Connection.State != ConnectionState.Disconnected)
            return;

        LobbyReady = false;
        PendingGreeting = null;
        Greeting.Hide();
        ServerListPending = false;
        WorldList.Hide();
        Menu.SetCovered(false);
        Menu.Alerts.Add(MenuAlerts.Offline(BeginLobbyConnect));
    }

    //a form that waits for the server cannot get its answer without the connection. Runs on the game loop, from Update
    private void StopWaitsOnConnectionLoss()
    {
        AwaitingCharFinalize = false;

        foreach (var form in (LobbyFormPanel[]) [Creator, PasswordForm, LoginForm])
            if (form.IsBusy)
            {
                form.SetBusy(false);
                form.ShowError(CONNECTION_LOST);
            }
    }

    private void OnServerTableReceived(IList<ServerEntry> servers)
    {
        ServerList = servers;

        //the 0x56 wire is [count][entries] with no server-list flag (retail-verified); show the picker
        //whenever more than one server is advertised, else auto-select the only one
        if (servers.Count > 1)
        {
            WorldList.SetWorlds(servers);

            //the list does not show over a form or a prompt (ListMustWait)
            if (ListMustWait)
                ServerListPending = true;
            else
                WorldList.Show();
        } else if (servers.Count > 0)
            //auto-select the first (or only) server
            SelectWorld(servers[0].Id, servers[0].SplitNameDescription().Name);
    }

    //raised before the old connection closes, so the Disconnected that the close causes sees the flag
    private void OnRedirectReceived(RedirectInfo _) => FollowingRedirect = true;

    //the answer is for the form that waits; only one form is open at a time
    private void OnLoginMessage(LoginMessagePacket pkt)
    {
        if (Creator.IsBusy)
        {
            HandleCharCreateMessage(pkt);

            return;
        }

        if (PasswordForm.IsBusy)
        {
            HandlePasswordChangeMessage(pkt);

            return;
        }

        if (!LoginForm.IsBusy)
        {
            NoticeDebugLog.Write($"login message 0x{pkt.Type:X2} with no form that waits — \"{pkt.Message}\"");

            return;
        }

        if ((LoginMessageType)pkt.Type == LoginMessageType.Confirm)

            //login accepted. waiting for redirect...
            return;

        //login failed — the form stays open for a retry, with the password cleared
        LoginForm.SetBusy(false);
        LoginForm.ClearPassword();
        LoginForm.ShowError(pkt.Message ?? "Login failed.");
    }

    private void HandleCharCreateMessage(LoginMessagePacket pkt)
    {
        var messageType = (LoginMessageType)pkt.Type;

        if (messageType == LoginMessageType.Confirm)
        {
            if (!AwaitingCharFinalize)
            {
                //initial step confirmed — send finalize with appearance (setting appearance...)
                AwaitingCharFinalize = true;

                Game.Connection.CreateCharFinalize(Creator.SelectedHairStyle, Creator.SelectedGender, Creator.SelectedHairColor);
            } else
            {
                //finalize confirmed — character created, show popup
                AwaitingCharFinalize = false;
                Creator.Hide();
                LobbyLoginPopupMessage.Show("Character has been created. Choose \"CONTINUE\".");
            }

            return;
        }

        //creation failed — the status line shows the error, and the relevant field clears
        AwaitingCharFinalize = false;

        if (!CharCreateFailure.IsDocumented(pkt.Type))
            NoticeDebugLog.Write($"char-create: undocumented 0x02 result code 0x{pkt.Type:X2} — \"{pkt.Message}\"");

        Creator.SetBusy(false);
        ClearCreatorField(CharCreateFailure.FieldFor(pkt.Type));
        Creator.ShowError(pkt.Message ?? "Character creation failed.");
    }

    private void ClearCreatorField(CharCreateFailureField field)
    {
        switch (field)
        {
            case CharCreateFailureField.Name:
                Creator.ClearName();

                break;
            case CharCreateFailureField.Password:
                Creator.ClearPasswords();

                break;
            case CharCreateFailureField.None:
                break;
        }
    }

    private void HandlePasswordChangeMessage(LoginMessagePacket pkt)
    {
        if ((LoginMessageType)pkt.Type == LoginMessageType.Confirm)
        {
            PasswordForm.Hide();
            LobbyLoginPopupMessage.Show("Password has been changed.");

            return;
        }

        PasswordForm.SetBusy(false);
        PasswordForm.ShowError(pkt.Message ?? "Password change failed.");
    }

    private void OnLoginNotice(LoginNotificationPacket pkt)
    {
        var checkSum = (pkt.Form as NotificationChecksumForm)?.Checksum;
        var data = (pkt.Form as NotificationDataForm)?.Data;
        var isFullResponse = pkt.Form is NotificationDataForm;

        NoticeDebugLog.Write($"OnLoginNotice IsFull={isFullResponse} CRC={checkSum:X8} DataLen={data?.Length} Returning={ReturningFromWorld}");

        //returning from world — already accepted the eula this session, skip entirely
        if (ReturningFromWorld)
        {
            LobbyReady = true;

            return;
        }

        if (!isFullResponse)
        {
            //checksum-only probe — request full notice if we don't have a cached match
            if (Game.AcceptedGreetingCheckSum == checkSum)
            {
                //already accepted this notice, skip display and enable buttons
                NoticeDebugLog.Write("  checksum cache hit, enabling buttons");
                LobbyReady = true;

                return;
            }

            NoticeDebugLog.Write("  probe received, calling RequestNotice()");
            Game.Connection.RequestNotice();

            return;
        }

        //full response — decompress and display. A greeting with no text, or one that does not decompress, has nothing to
        //accept, so the lobby is ready without it. A zlib stream is at least 7 bytes: a 2-byte header, a deflate body and
        //a 4-byte checksum
        if (data is null || (data.Length < 7))
        {
            NoticeDebugLog.Write($"  full response with {data?.Length ?? 0} bytes, so no greeting to show");
            LobbyReady = true;

            return;
        }

        string noticeText;
        try
        {
            noticeText = DecompressNotice(data);
            NoticeDebugLog.Write($"  decompressed ok, text length={noticeText.Length}");
        }
        catch (InvalidDataException ex)
        {
            NoticeDebugLog.Write($"  !!! the greeting does not decompress, so no greeting to show: {ex.Message}");
            Menu.Alerts.Add(MenuAlerts.GreetingUnreadable());
            LobbyReady = true;

            return;
        }

        if (MustWaitFor(Greeting))
        {
            NoticeDebugLog.Write("  a panel is open, so the greeting waits for it to close");
            PendingGreeting = noticeText;

            return;
        }

        NoticeDebugLog.Write($"  showing the greeting, prior Visible={Greeting.Visible}");
        Greeting.Show(noticeText);
        NoticeDebugLog.Write($"  after Show, Visible={Greeting.Visible}");
    }

    //the greeting hides itself before it raises Accepted
    private void OnLoginAccepted()
    {
        Game.AcceptedGreetingCheckSum = ShownNoticeCheckSum;
        LobbyReady = true;
    }

    //a decline closes the connection and leaves the offline menu, not the client, so a new player can still add a private
    //server from Servers; Exit closes the client
    private void OnGreetingDeclined()
    {
        Game.Connection.Disconnect();
        ConnectionLost = true;
    }

    private string DecompressNotice(byte[] compressedData)
    {
        // Hybrasyl-compatible path: skip 2-byte zlib header and 4-byte Adler32 trailer,
        // decompress the raw deflate body.
        var deflateLength = compressedData.Length - 6;
        using var compressed = new MemoryStream(compressedData, 2, deflateLength);
        using var decompressor = new DeflateStream(compressed, CompressionMode.Decompress);
        using var decompressed = new MemoryStream();
        decompressor.CopyTo(decompressed);

        var rawBytes = decompressed.ToArray();
        //retail + Hybrasyl both send standard (inverted) CRC-32 — verified against the retail checksum routine
        ShownNoticeCheckSum = CRC32.Calculate(rawBytes);

        var text = Encoding.GetEncoding(949)
                           .GetString(rawBytes);

        //only Kru's retail Dark Ages sends the legacy fixed-width notice; Hybrasyl and other modern
        //hosts send clean newline-delimited text that should be displayed verbatim.
        return GlobalSettings.IsCursed ? NormalizeNoticeText(text) : text;
    }

    // Kru's retail login notice uses the legacy fixed-width server.msg layout: logical lines are
    // separated by TAB and each is right-padded with spaces to a fixed column width. Blank lines are
    // encoded as literal "." lines, and a RUN of consecutive TABs is a single hard break (not one per
    // tab). Brigid word-wraps the agreement text, so without normalization the trailing space padding
    // overflows into blank lines and each tab in a run becomes its own blank line. Collapse tab runs
    // to a single break, convert to newlines, strip each line's trailing padding, and (per Kedian)
    // turn the "." spacer lines into real blank lines so wrapping reproduces a clean retail layout.
    private static string NormalizeNoticeText(string text)
    {
        text = text.Replace("\r\n", "\n");

        //a run of consecutive TABs is one line break, mirroring the legacy renderer
        while (text.Contains("\t\t"))
            text = text.Replace("\t\t", "\t");

        var lines = text.Replace('\t', '\n')
                        .Split('\n');

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd(' ');

            //a line whose only content is "." is a blank-line spacer in this format
            lines[i] = line == "." ? string.Empty : line;
        }

        return string.Join('\n', lines);
    }

    private void OnLoginControlReceived(UrlPacket pkt)
    {
        //subtype 3 (SetUrlForm) carries the homepage / account URL.
        if (pkt.Form is SetUrlForm setUrl)
            Game.LobbyHomepage = new LobbyHomepage(Game.Connection.ServerName, setUrl.Url);
    }
    #endregion

    /// <summary>
    ///     Root panel for LobbyLoginScreen. Handles Alt+Enter, the menu keys and Enter-to-repeat at the root level when no focused
    ///     sub-panel claims keyboard input. A key that a panel on the control stack
    ///     does not handle bubbles up to here, so Enter repeats only while the stack is empty: no form, greeting,
    ///     prompt, About or Story is open.
    /// </summary>
    private sealed class LobbyRootPanel : UIPanel
    {
        public LobbyLoginScreen? Screen { get; set; }

        public override void OnKeyDown(KeyDownEvent e)
        {
            if (Screen is null)
                return;

            //alt+enter — cycle window size
            if (Keybinds.Matches(e, CommandId.World_CycleWindowSize))
            {
                Screen.ShowWindowSize(ClientChoices.CycleWindowSize(Screen.Game));
                e.Handled = true;

                return;
            }

            //escape closes the Config panel, which is not on the control stack: a key reaches the root only when no panel
            //on the stack handles it
            if ((e.Key == Keys.Escape) && Screen.Menu.Config.Visible)
            {
                Screen.Menu.Config.Close();
                e.Handled = true;

                return;
            }

            //ctrl+l while the debug overlay is up — the world list with sample worlds (BRIG-217)
            if (OpensTestWorldList(e, DebugOverlay.IsActive))
            {
                Screen.ShowTestWorldList();
                e.Handled = true;

                return;
            }

            //ctrl+t while the debug overlay is up — the next theme, applied at once (BRIG-218)
            if (DebugOverlay.IsActive && e is { Key: Keys.T, Ctrl: true })
            {
                Screen.ChangeToNextTheme();
                e.Handled = true;

                return;
            }

            //the keys of the menu, while no panel is open over it (BRIG-223)
            if (Screen.Menu.TakeKey(e))
            {
                e.Handled = true;

                return;
            }

            //enter — repeat last-clicked button when no sub-control is open
            if (Screen.LastClickedButton is { } button
                && RepeatsLastButton(
                    e,
                    Screen.Game.Dispatcher.ControlStackCount,
                    Screen.Menu.IsWaitingForGreeting,
                    Screen.Menu.IsConfigOpen))
            {
                button.PerformClick();
                e.Handled = true;
            }
        }
    }
}