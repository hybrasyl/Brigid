#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Data.AssetPacks;
using Brigid.Definitions;
using Brigid.Networking;
using Brigid.Rendering;
using Brigid.Systems;
using Brigid.Utilities;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.LobbyLogin;

/// <summary>
///     The lobby main menu, made from asset-free primitives (BRIG-107). It fills the 640×480 layout: a full-window
///     background, a centred title, a column of buttons on the right, a row of icon buttons at the bottom right (Servers,
///     Config, Homepage and About, BRIG-218), the Config panel at the left (<see cref="ConfigPanelControl" />) and a status
///     line at the bottom left. It sets
///     <see cref="UIElement.UseTheme" />, so every part of it draws the <c>ui_theme</c> pack's art where the pack has it
///     and keeps the flat <see cref="DialogPalette" /> look where it does not.
///     <para>
///         The control raises no events of its own. The screen wires each button's <c>Clicked</c> and adds local alerts
///         to <see cref="Alerts" />. It replaces the legacy prefab start screen (<c>_nstart</c>). About opens its own
///         <see cref="MarkdownView" />, and Story opens its own <see cref="StoryView" />.
///     </para>
///     <para>
///         The menu is the tooltip host of its buttons: it draws the tooltip over the hovered button, over everything in it.
///     </para>
/// </summary>
public sealed class MainMenuControl : UIPanel, ITooltipHost
{
    private const string TITLE_TEXT = "Hybrasyl";
    private const int TITLE_SIZE = 56;

    private const int BUTTON_WIDTH = 132;
    private const int BUTTON_HEIGHT = ButtonTiers.LARGE;
    private const int BUTTON_GAP = 6;
    private const int BUTTON_COUNT = 5;
    private const int BUTTON_COLUMN_RIGHT_MARGIN = 36;
    private const int BUTTON_COLUMN_TOP = 150;

    //the icon row is at the right end of the status line: it ends where the status line ends, at its right margin
    private const int ICON_SIZE = 24;
    private const int ICON_GAP = 6;
    private const int ICON_COUNT = 4;

    private const int STATUS_MARGIN = 10;
    private const int STATUS_GAP = 10;

    //emoji ink is square and fills its em, so the padlock overruns a row built on the 12px text cell; the server label
    //is this much taller, centred on the row, as the legacy connection line is
    private const int PADLOCK_HEADROOM = 4;

    //the alerts grow up from just above the status line
    private const int ALERTS_LEFT = 36;
    private const int ALERTS_BOTTOM = 438;

    private static readonly Rectangle TitleBounds = new(100, 40, 440, 90);

    //the size of a centred title when the theme gives none; it stays clear of the buttons
    private const int CENTERED_TITLE_WIDTH = 280;
    private const int CENTERED_TITLE_HEIGHT = 166;

    //the Config panel is at the left, from below the title to above the status line, about the width of a compact panel
    //of the new HUD; the button column at the right stays clear
    private const int CONFIG_WIDTH = 310;
    private const int CONFIG_GAP = 6;

    private readonly DisplayTitle Title;
    private readonly UIPanel Buttons;
    private readonly UIPanel Icons;
    //over the hovered button, as the new HUD shows the tooltip of a button in the lower half of the screen
    private readonly OverlayTooltip Tooltip = new(aboveAnchor: true);
    private readonly UIPanel Status;
    private readonly UILabel VersionLabel;
    private readonly UILabel ServerLabel;
    private readonly LinkLabel UpdateNotice;

    //the buttons that need a lobby connection. Story, Exit and the icons work without one.
    private readonly TextButton[] ConnectionButtons;

    //the keyboard focus (BRIG-223): the column from the top, the icon row from the left, then the alert that shows, so a
    //player with only a keyboard can reconnect
    private readonly ButtonFocus Focus;

    //a mouse press anywhere, also in the Config panel or on an alert, hides the focus, so that a later Enter does not press
    //a button that the player left
    private readonly InputDispatcher? Dispatcher;

    //the last state that SetButtonsEnabled gave the connection buttons; null before the first call
    private bool? ConnectionButtonsEnabled;

    //the story that ships in the client; Story is disabled when it has no pages
    private readonly StoryScript Story;

    //made on the first click, so the menu needs no game data until About opens
    private MarkdownView? AboutView;
    private StoryView? StoryView;

    //the FontEngine generation the status line was measured at; a resize or a face change measures it again
    private int StatusLayoutGeneration = -1;

    //the ThemeArt generation the title was placed at; a theme.json that reads late places it again
    private int TitleGeneration;

    //while above zero, the menu waits for the server greeting with its buttons and alerts hidden
    private double GreetingWaitMs;

    //a popup covers the menu (SetCovered)
    private bool Covered;

    //the Config panel was open when a hold began, and opens again when the hold ends (HoldConfig)
    private bool ConfigHeld;

    /// <summary>True while a popup covers the menu (<see cref="SetCovered" />).</summary>
    public bool IsCovered => Covered;

    /// <summary>True when the Config panel shows, or when a hold hides it and it opens again after.</summary>
    public bool IsConfigOpen => Config.Visible || ConfigHeld;

    public TextButton CreateButton { get; }
    public TextButton ContinueButton { get; }
    public TextButton PasswordButton { get; }
    public TextButton StoryButton { get; }
    public TextButton ExitButton { get; }
    public IconButton ServersButton { get; }
    public IconButton ConfigButton { get; }
    public IconButton HomepageButton { get; }
    public IconButton AboutButton { get; }

    /// <summary>The local alerts. The panel shows while it has an alert.</summary>
    public AlertsPanel Alerts { get; }

    /// <summary>The Config panel, which the Config icon opens and closes (BRIG-218). The screen wires its events.</summary>
    public ConfigPanelControl Config { get; }

    /// <summary>
    ///     The area of the title: the band at the top, or an area of the size that the theme gives, at its offset from the
    ///     centre of the screen and held inside the screen.
    /// </summary>
    internal static Rectangle TitleBoundsFor(UiThemeMenuTitle title)
    {
        if (title.Place != UiThemeTitlePlace.Center)
            return TitleBounds;

        var width = title.Size?.Width ?? CENTERED_TITLE_WIDTH;
        var height = title.Size?.Height ?? CENTERED_TITLE_HEIGHT;

        var maxX = ChaosGame.VIRTUAL_WIDTH - width;
        var maxY = ChaosGame.VIRTUAL_HEIGHT - height;

        return new Rectangle(
            Math.Clamp(maxX / 2 + title.Offset.X, 0, maxX),
            Math.Clamp(maxY / 2 + title.Offset.Y, 0, maxY),
            width,
            height);
    }

    public MainMenuControl()
    {
        Name = "mainmenu";
        X = 0;
        Y = 0;
        Width = ChaosGame.VIRTUAL_WIDTH;
        Height = ChaosGame.VIRTUAL_HEIGHT;
        UseTheme = true;

        Title = new DisplayTitle
        {
            Name = "title",
            Text = TITLE_TEXT,
            Size = TITLE_SIZE,
            ArtRole = ThemeRoles.MainMenuTitle,
            IsHitTestVisible = false
        };

        PlaceTitle();
        AddChild(Title);

        Buttons = new UIPanel
        {
            Name = "buttons",
            X = Width - BUTTON_COLUMN_RIGHT_MARGIN - BUTTON_WIDTH,
            Y = BUTTON_COLUMN_TOP,
            Width = BUTTON_WIDTH,
            Height = BUTTON_COUNT * BUTTON_HEIGHT + (BUTTON_COUNT - 1) * BUTTON_GAP,
            IsPassThrough = true
        };

        AddChild(Buttons);

        CreateButton = AddMenuButton(Buttons, "create", "Create", 0);
        ContinueButton = AddMenuButton(Buttons, "continue", "Continue", 1);
        PasswordButton = AddMenuButton(Buttons, "password", "Password", 2);
        StoryButton = AddMenuButton(Buttons, "story", "Story", 3);
        ExitButton = AddMenuButton(Buttons, "exit", "Exit", 4);

        var iconRowWidth = ICON_COUNT * ICON_SIZE + (ICON_COUNT - 1) * ICON_GAP;

        Icons = new UIPanel
        {
            Name = "icons",
            X = Width - STATUS_MARGIN - iconRowWidth,
            Y = StatusY + StatusHeight - ICON_SIZE,
            Width = iconRowWidth,
            Height = ICON_SIZE,
            IsPassThrough = true
        };

        AddChild(Icons);

        ServersButton = AddIconButton(Icons, "servers", ThemeRoles.IconMenuServers, "Servers", 0);
        ConfigButton = AddIconButton(Icons, "config", ThemeRoles.IconMenuConfig, "Config", 1);
        HomepageButton = AddIconButton(Icons, "homepage", ThemeRoles.IconMenuHomepage, "Homepage", 2);
        AboutButton = AddIconButton(Icons, "about", ThemeRoles.IconMenuAbout, "About", 3);

        ConnectionButtons = [CreateButton, ContinueButton, PasswordButton];

        Story = StoryScript.Parse(ReadText("story.json"), warning => NoticeDebugLog.Write($"[menu] {warning}"));
        StoryButton.SetEnabled(Story.Pages.Count > 0);

        Alerts = new AlertsPanel
        {
            X = ALERTS_LEFT,
            Bottom = ALERTS_BOTTOM
        };

        AddChild(Alerts);

        Focus = new ButtonFocus(
        [
            CreateButton, ContinueButton, PasswordButton, StoryButton, ExitButton, ServersButton, ConfigButton, HomepageButton, AboutButton,
            Alerts.NextButton
        ]);

        Alerts.ActionsChanged += FocusAlertActions;

        if (InputDispatcher.Instance is { } dispatcher)
        {
            Dispatcher = dispatcher;
            dispatcher.MousePressed += Focus.Hide;
        }

        //over the alerts, which hide while it is open
        Config = new ConfigPanelControl(
            new Rectangle(STATUS_MARGIN, TitleBounds.Bottom + CONFIG_GAP, CONFIG_WIDTH, StatusY - CONFIG_GAP - TitleBounds.Bottom - CONFIG_GAP),
            UiThemeChoices.Installed());

        Config.VisibilityChanged += _ => UpdateAlertsCover();
        ConfigButton.Clicked += Config.Toggle;
        AddChild(Config);

        //one row at the bottom left; LayoutStatusLine places the three labels inside it
        Status = new UIPanel
        {
            Name = "status",
            X = STATUS_MARGIN,
            Y = StatusY,
            //the status line ends before the icon row
            Width = Icons.X - STATUS_GAP - STATUS_MARGIN,
            Height = StatusHeight,
            IsPassThrough = true
        };

        VersionLabel = new UILabel
        {
            Name = "version",
            Y = PADLOCK_HEADROOM / 2,
            Height = TextRenderer.CHAR_HEIGHT,
            Text = $"Brigid v{VersionInfo.Display}",
            ShrinkToFit = false,
            IsHitTestVisible = false
        };

        ServerLabel = new UILabel
        {
            Name = "server",
            Y = 0,
            Height = TextRenderer.CHAR_HEIGHT + PADLOCK_HEADROOM,
            VerticalAlignment = VerticalAlignment.Center,
            ShrinkToFit = false,
            IsHitTestVisible = false
        };

        UpdateNotice = new LinkLabel
        {
            Name = "update",
            Y = PADLOCK_HEADROOM / 2,
            Height = TextRenderer.CHAR_HEIGHT,
            ForegroundColor = DialogPalette.UpdateLink,
            HoverColor = DialogPalette.UpdateLinkHover,
            TextStyle = FontStyle.Bold,
            Visible = false
        };

        UpdateNotice.Clicked += () => Browser.Open(UpdateChecker.Available?.Url ?? string.Empty);

        Status.AddChild(VersionLabel);
        Status.AddChild(ServerLabel);
        Status.AddChild(UpdateNotice);
        AddChild(Status);

        AboutButton.Clicked += ShowAbout;
        StoryButton.Clicked += ShowStory;

        SetButtonsEnabled(false);
    }

    /// <summary>
    ///     Hides the button column, the icon row and the alerts while a popup covers the menu, so that the server greeting
    ///     is the only thing to answer. The title, the background and the status line stay. Call it again with false when
    ///     the popup closes. A cover holds an open Config panel (<see cref="HoldConfig" />), so it does not float over a
    ///     menu that waits (a lobby that a theme change made again, and that connects again).
    /// </summary>
    public void SetCovered(bool covered)
    {
        GreetingWaitMs = 0;
        Covered = covered;
        Buttons.Visible = !covered;
        Icons.Visible = !covered;

        if (covered)
            HoldConfig(true);

        UpdateAlertsCover();

        //the dispatcher gives the hidden button its leave at the next frame; the tooltip goes now, so it does not draw for
        //that frame
        if (covered)
            Tooltip.Clear();
    }

    /// <summary>
    ///     Hides the buttons and the alerts while the lobby waits for the server greeting, so that they do not show
    ///     and then go away when the greeting opens. The wait ends when the screen calls <see cref="SetCovered" />, when the
    ///     connection buttons are enabled (a server that sends no greeting), or after <paramref name="timeoutMs" />, so that
    ///     Config and Exit come back when the server does not answer.
    /// </summary>
    public void CoverUntilGreeting(double timeoutMs = 5000)
    {
        SetCovered(true);
        GreetingWaitMs = timeoutMs;
    }

    /// <summary>
    ///     Hides an open Config panel while <paramref name="hold" /> is true, and opens it again when a later call gives
    ///     false. The screen calls it at each update with true while the menu is covered or a modal shows over it, so the
    ///     panel never shows under the greeting, a form, a prompt or the Servers window.
    /// </summary>
    public void HoldConfig(bool hold)
    {
        if (hold && Config.Visible)
        {
            Config.Close();
            ConfigHeld = true;
        } else if (!hold && ConfigHeld)
        {
            ConfigHeld = false;
            Config.Open();
        }
    }

    //the alerts are under the Config panel, so they hide while it is open, as they hide while a popup covers the menu
    private void UpdateAlertsCover() => Alerts.Covered = Covered || Config.Visible;

    /// <summary>A press on the background of the menu, not on a control, closes the Config panel.</summary>
    public override void OnMouseDown(MouseDownEvent e)
    {
        if ((e.Target == this) && Config.Visible)
        {
            Config.Close();
            e.Handled = true;

            return;
        }

        base.OnMouseDown(e);
    }

    /// <summary>
    ///     Takes a key of the menu (BRIG-223): the move keys of <see cref="ButtonFocus" />, and Enter or Space on the button
    ///     with the focus. False when the menu does not use the key: a covered menu, or one under a panel of the control
    ///     stack (a form), uses none, and Enter with no focus is the screen's.
    /// </summary>
    public bool TakeKey(KeyDownEvent e)
    {
        if (Covered || (Dispatcher?.ControlStackCount > 0))
            return false;

        if (Focus.TakeMoveKey(e))
            return true;

        if (e.Key is not (Keys.Enter or Keys.Space) || e.Ctrl || e.Alt || e.Meta || !Focus.Shows)
            return false;

        //a held key presses the button once, and a button that is disabled now takes the key with no action
        if (!e.IsRepeat)
            Focus.Press();

        return true;
    }

    private void FocusAlertActions() => Focus.SetLast(Alerts.ActionButtons);

    /// <summary>True while the menu waits for the server greeting.</summary>
    public bool IsWaitingForGreeting => GreetingWaitMs > 0;

    /// <summary>Enables the buttons that need a lobby connection, after the server greeting.</summary>
    public void EnableButtons() => SetButtonsEnabled(true);

    /// <summary>
    ///     Enables or disables the buttons that need a lobby connection: Create, Continue and Password. Story, Exit and the
    ///     icons do not change.
    /// </summary>
    public void SetButtonsEnabled(bool enabled)
    {
        //the screen calls this on every update, so a call with the same state does not refresh the buttons
        if (ConnectionButtonsEnabled != enabled)
        {
            foreach (var button in ConnectionButtons)
                button.SetEnabled(enabled);

            ConnectionButtonsEnabled = enabled;
        }

        //the lobby is ready without a greeting, for example when the player accepted this notice before
        if (enabled && IsWaitingForGreeting)
            SetCovered(false);
    }

    /// <summary>
    ///     Sets the server on the status line: the server name when the lobby knows it, else the host, after a padlock
    ///     while the connection is encrypted. A call with the same text changes nothing, so the screen can call it on
    ///     every update.
    /// </summary>
    public void SetConnection(string host, bool secure, string? serverName = null)
    {
        var shown = string.IsNullOrWhiteSpace(serverName) ? host : serverName;
        var text = secure ? $"{Glyphs.PADLOCK}{shown}" : shown;

        if (text == ServerLabel.Text)
            return;

        ServerLabel.Text = text;
        StatusLayoutGeneration = -1;
    }

    public override void Update(GameTime gameTime)
    {
        if (IsWaitingForGreeting)
        {
            GreetingWaitMs -= gameTime.ElapsedGameTime.TotalMilliseconds;

            if (GreetingWaitMs <= 0)
                SetCovered(false);
        }

        base.Update(gameTime);

        //show the update notice when the background release check finds a newer release
        if (!UpdateNotice.Visible && UpdateChecker.Available is { } update)
        {
            UpdateNotice.Text = $"{update.Tag} available!";
            UpdateNotice.Visible = true;
            StatusLayoutGeneration = -1;
        }

        if (StatusLayoutGeneration != FontEngine.Instance.Generation)
            LayoutStatusLine();

        if (TitleGeneration != ThemeArt.Generation)
            PlaceTitle();
    }

    private void PlaceTitle()
    {
        var bounds = TitleBoundsFor(AssetPackRegistry.GetUiThemePack()?.Theme.MenuTitle ?? UiThemeMenuTitle.Default);

        Title.X = bounds.X;
        Title.Y = bounds.Y;
        Title.Width = bounds.Width;
        Title.Height = bounds.Height;
        TitleGeneration = ThemeArt.Generation;
    }

    public override void Draw(SpriteBatch spriteBatch)
    {
        //the status colours come from the theme, which can change after construction
        VersionLabel.ForegroundColor = ThemeColor(ThemeRoles.Text, DialogPalette.StatusText);
        ServerLabel.ForegroundColor = ThemeColor(ThemeRoles.Text, DialogPalette.StatusText);

        base.Draw(spriteBatch);

        if (Visible)
            Tooltip.Draw(spriteBatch);
    }

    /// <summary>The lines of the tooltip that shows, or none. Internal for the tests.</summary>
    internal IReadOnlyList<TooltipLine> TooltipLinesShown => Tooltip.LinesShown;

    /// <summary>The tooltip frame as the next draw places it, or null. Internal for the tests.</summary>
    internal TooltipFrame? PlaceTooltipForTests() => Tooltip.Place();

    public void ShowTooltip(UIElement anchor, Func<IReadOnlyList<TooltipLine>> lines) => Tooltip.Show(anchor, lines);

    //the tooltip of the button with the focus comes back when the pointer leaves another button
    public void HideTooltip(UIElement anchor)
    {
        if (Tooltip.Hide(anchor) && Focus.Focused is { } focused && (focused != anchor))
            focused.ShowTooltip();
    }

    public override void Dispose()
    {
        Dispatcher?.MousePressed -= Focus.Hide;
        Tooltip.Dispose();
        base.Dispose();
    }

    //the full-window background. The menu covers the whole 640×480 layout, so its native rectangle is the whole back
    //buffer, and a cover fit crops the art to the window's real aspect ratio, also in a maximized window that is not 4:3
    protected override void DrawChrome(SpriteBatch spriteBatch, Rectangle bounds)
    {
        if (TryDrawThemePart(spriteBatch, ThemeRoles.MainMenuBackground, bounds))
            return;

        DrawRectClipped(spriteBatch, bounds, DialogPalette.Backdrop);
    }

    //the status line's top: the one row of text and the padlock headroom, above the bottom margin
    private static int StatusY => ChaosGame.VIRTUAL_HEIGHT - STATUS_MARGIN - TextRenderer.CHAR_HEIGHT - PADLOCK_HEADROOM / 2;

    private static int StatusHeight => TextRenderer.CHAR_HEIGHT + PADLOCK_HEADROOM;

    private void ShowAbout()
    {
        //Enter can open the view under a still pointer, and the hover changes only at the next frame
        Tooltip.Clear();

        if (AboutView is null)
        {
            AboutView = new MarkdownView(new Rectangle(0, 0, Width, Height)) { Name = "aboutview", ZIndex = 1 };
            AddChild(AboutView);
        }

        AboutView.Show(ReadText("about.md"));
    }

    private void ShowStory()
    {
        Tooltip.Clear();

        if (StoryView is null)
        {
            StoryView = new StoryView { ZIndex = 1 };
            AddChild(StoryView);
        }

        StoryView.Show(Story);
    }

    private static TextButton AddMenuButton(UIPanel column, string name, string text, int index)
    {
        var button = new TextButton(text, BUTTON_WIDTH, ButtonTier.Large)
        {
            Name = name,
            X = 0,
            Y = index * (BUTTON_HEIGHT + BUTTON_GAP)
        };

        column.AddChild(button);

        return button;
    }

    private static IconButton AddIconButton(UIPanel row, string name, string role, string tooltip, int index)
    {
        var button = new IconButton(role, new Rectangle(index * (ICON_SIZE + ICON_GAP), 0, ICON_SIZE, ICON_SIZE))
        {
            Name = name,
            TooltipLines = ButtonTooltip.Text(tooltip)
        };

        row.AddChild(button);

        return button;
    }

    //version, server and update notice sit in one row, each after the measured width of the one before it. The widths
    //depend on the window scale and the face, so this runs again when FontEngine.Generation changes.
    private void LayoutStatusLine()
    {
        var x = 0;

        foreach (var label in (UILabel[])[VersionLabel, ServerLabel, UpdateNotice])
        {
            if (!label.Visible || string.IsNullOrEmpty(label.Text))
                continue;

            var width = label is LinkLabel link ? link.MeasureTextWidth() + 2 : TextRenderer.MeasureWidth(label.Text) + 2;

            label.X = x;
            label.Width = width;
            x += width + STATUS_GAP;
        }

        StatusLayoutGeneration = FontEngine.Instance.Generation;
    }

    /// <summary>Reads a text file that ships in the client under <c>Resources/MainMenu</c>. Empty, and logged, when it is absent.</summary>
    internal static string ReadText(string fileName) => EmbeddedText.Read($"Brigid.MainMenu.{fileName}");
}
