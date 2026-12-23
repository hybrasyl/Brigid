#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Extensions;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>
///     The windows of the new HUD (BRIG-127 D3, D29, D30): the row of window buttons from <see cref="HudWindows" />, the
///     panels of the windows that open in the HUD (with the panels of <see cref="HudWindows.Unlisted" />, which have no
///     button), and the actions that the world screen binds to the other windows. A
///     button and a key reach a window through one call (<see cref="Toggle" />). Each button shows selected while its window
///     is open, by one rule (<see cref="RefreshSelection" />).
/// </summary>
/// <remarks>
///     A window card puts its content in its panel with <see cref="BindPanel" />. A window that opens on a server reply
///     (the mail, the Aisling list) calls <see cref="Open" /> from the reply. The HUD adds <see cref="Row" /> and
///     <see cref="Panels" /> as its children; the panels are not in the row, so the row does not clip them.
/// </remarks>
internal sealed class HudWindowHost
{
    private readonly HudPanelHost Host = new();
    private readonly Dictionary<HudWindow, IconButton> Buttons = [];
    private readonly Dictionary<HudWindow, HudPanel> PanelOf = [];
    private readonly Dictionary<HudWindow, WindowBinding> Bindings = [];
    private readonly Dictionary<HudWindow, PanelBinding> PanelBindings = [];

    //the panel windows that a button reaches, when they are not only its own window (ButtonOpens)
    private readonly Dictionary<HudWindow, HudWindow[]> ButtonWindows = [];

    //a window that the world screen owns: its click, how its button knows that it is open, its right click, its tooltip
    private sealed record WindowBinding(Action Toggle, Func<bool>? IsOpen, Action? RightClick, Func<IEnumerable<TooltipLine>>? Lines);

    //what a window card does when its panel opens and closes
    private sealed record PanelBinding(Action? Opened, Action? Closed);

    //shows the HUD when it is hidden, before a server reply opens a panel that is open already
    private readonly Action? ShowHud;

    /// <param name="showHud">Shows the HUD when it is hidden. <see cref="Open" /> calls it.</param>
    public HudWindowHost(Action? showHud = null)
    {
        ShowHud = showHud;
        Row = new UIPanel { Name = "window_buttons", IsPassThrough = true };
        Row.SetBounds(MainHudLayout.WindowButtons);

        for (var i = 0; i < HudWindows.All.Length; i++)
        {
            var window = HudWindows.All[i];
            var button = new IconButton(window.IconRole, ButtonBounds(i, focused: false)) { Name = window.Id };

            button.Clicked += () => Toggle(window);
            button.RightClicked += () => RightClick(window);
            button.TooltipLines = () => Lines(window);
            Buttons[window] = button;
            Row.AddChild(button);

            if (window.Panel is not null)
                AddPanel(window);
        }

        foreach (var window in HudWindows.Unlisted)
        {
            if ((window.Panel is null) || Buttons.ContainsKey(window))
                throw new InvalidOperationException($"{window.Id}: a window with no button must be a panel window, and not in the row");

            AddPanel(window);
        }

        foreach (var window in HudWindows.All.Concat(HudWindows.Unlisted))
            if ((window.TitleLink is { } link) && ((window.Panel is null) || !PanelOf.ContainsKey(link)))
                throw new InvalidOperationException($"{window.Id}: a title link must be on a panel window and open a panel window of the HUD");
    }

    private void AddPanel(HudWindow window)
    {
        var panel = new HudPanel(window);
        panel.CloseRequested += closed => Close(closed.Window);
        panel.SwapSidesRequested += SwapSides;
        panel.MaximizeRequested += maximized => ToggleMaximized(maximized.Window);
        PanelOf[window] = panel;

        //the link opens its window; its tooltip names that window, as a window button does
        if (panel.LinkButton is { } button)
        {
            var link = window.TitleLink!;
            button.Clicked += () => Open(link);
            button.TooltipLines = () => Lines(link);
        }
    }

    /// <summary>The row of window buttons.</summary>
    public UIPanel Row { get; }

    /// <summary>
    ///     Puts the row in the bottom row of focused chat, 16 × 16 buttons from the left, or back in the bottom area
    ///     (BRIG-216).
    /// </summary>
    public void SetFocusedRow(bool focused)
    {
        Row.SetBounds(focused ? MainHudLayout.FocusedWindowButtons : MainHudLayout.WindowButtons);

        for (var i = 0; i < HudWindows.All.Length; i++)
            Buttons[HudWindows.All[i]].SetBounds(ButtonBounds(i, focused));
    }

    //a button in the coordinates of the row
    private static Rectangle ButtonBounds(int index, bool focused)
    {
        var row = focused ? MainHudLayout.FocusedWindowButtons : MainHudLayout.WindowButtons;
        var bounds = focused ? MainHudLayout.FocusedWindowButtonAt(index) : MainHudLayout.WindowButtonAt(index, HudWindows.All.Length);

        return bounds.RelativeTo(row.Location);
    }

    /// <summary>The panels of the windows that open in the HUD, hidden until they open.</summary>
    public IEnumerable<HudPanel> Panels => PanelOf.Values;

    /// <summary>Raised after the panels took their places: one opened, closed, or changed its side or size.</summary>
    public event Action? PanelsPlaced;

    /// <summary>True while a compact panel is open on the left.</summary>
    public bool IsLeftOpen => Host.Left is not null;

    /// <summary>True while a compact panel is open on the right.</summary>
    public bool IsRightOpen => Host.Right is not null;

    /// <summary>The panel of a panel window.</summary>
    public HudPanel PanelFor(HudWindow window) => PanelOf[window];

    /// <summary>The button of <paramref name="window" />.</summary>
    public IconButton ButtonOf(HudWindow window) => Buttons[window];

    /// <summary>
    ///     Binds a window that the world screen owns to its button: a click runs <paramref name="toggle" />, the button shows
    ///     selected while <paramref name="isOpen" /> is true, a right click runs <paramref name="rightClick" />, and the
    ///     tooltip adds <paramref name="lines" /> under the name.
    /// </summary>
    public void BindWindow(
        HudWindow window,
        Action toggle,
        Func<bool>? isOpen = null,
        Action? rightClick = null,
        Func<IEnumerable<TooltipLine>>? lines = null)
    {
        Require(window, panel: false);
        Bindings[window] = new WindowBinding(toggle, isOpen, rightClick, lines);
    }

    /// <summary>
    ///     Puts a window card's <paramref name="content" /> in the panel of <paramref name="window" />, in place of the line
    ///     that says the window is not built. <paramref name="opened" /> and <paramref name="closed" /> run when the panel
    ///     opens and closes (a request to the server, for example).
    /// </summary>
    public void BindPanel(HudWindow window, UIElement content, Action? opened = null, Action? closed = null)
    {
        Require(window, panel: true);
        PanelOf[window].SetContent(content);
        PanelBindings[window] = new PanelBinding(opened, closed);
    }

    /// <summary>
    ///     Makes the button of <paramref name="window" /> (and its key) reach the panel windows <paramref name="windows" />:
    ///     a click opens the first, the button shows selected while one of them is open, a click then closes the open ones,
    ///     and the tooltip names the first. <see cref="Open" /> and <see cref="Close" /> take the window that they are
    ///     given. On retail the Quests button reaches Events only (BRIG-211); <see cref="LinkPanels" /> gives a button its
    ///     own window and the linked one.
    /// </summary>
    public void ButtonOpens(HudWindow window, params HudWindow[] windows)
    {
        if (!Buttons.ContainsKey(window))
            throw new ArgumentException($"{window.Id} has no button", nameof(window));

        if (windows.Length == 0)
            throw new ArgumentException("a button must reach a window", nameof(windows));

        foreach (var reached in windows)
            Require(reached, panel: true);

        ButtonWindows[window] = windows;
    }

    //the windows that the button or the key of window reaches; the first is the one that a click opens
    private IReadOnlyList<HudWindow> WindowsOf(HudWindow window) => ButtonWindows.TryGetValue(window, out var windows) ? windows : [window];

    /// <summary>
    ///     Links the panel of <paramref name="window" /> (it has a button) and the panel of <paramref name="linked" /> (it has
    ///     none) in one place: a title button of each, with the name of the other, puts the other in its place, and the
    ///     button of <paramref name="window" /> reaches both (<see cref="ButtonOpens" />). The title buttons are
    ///     <see cref="MainHudLayout.TITLE_LINK_WIDTH" /> wide. The Quest Log and Events on a Hybrasyl server (BRIG-211).
    /// </summary>
    public void LinkPanels(HudWindow window, HudWindow linked)
    {
        Require(window, panel: true);
        Require(linked, panel: true);

        if (!Buttons.ContainsKey(window) || Buttons.ContainsKey(linked) || (window.Panel != linked.Panel))
            throw new ArgumentException($"{linked.Id} must be a panel with no button, of the size of {window.Id}", nameof(linked));

        ButtonOpens(window, window, linked);
        AddSwitchButton(window, linked);
        AddSwitchButton(linked, window);
    }

    private void AddSwitchButton(HudWindow from, HudWindow to)
        => PanelOf[from].AddTitleTextButton(to.Id, to.Name, () => Lines(to), width: MainHudLayout.TITLE_LINK_WIDTH).Clicked += () => Switch(from, to);

    /// <summary>Puts the panel of <paramref name="to" /> in the place of the panel of <paramref name="from" />.</summary>
    public void Switch(HudWindow from, HudWindow to)
    {
        Require(from, panel: true);
        Require(to, panel: true);
        Host.Replace(from.Id, to.Id, to.Panel!.Value);
        PlacePanels();
    }

    /// <summary>A click on the button of <paramref name="window" />, or its key: opens or closes the window.</summary>
    public void Toggle(HudWindow window)
    {
        var windows = WindowsOf(window);
        var first = windows[0];

        if (first.Panel is not { } size)
        {
            if (Bindings.TryGetValue(first, out var binding))
                binding.Toggle();

            return;
        }

        var open = windows.Where(reached => Host.IsOpen(reached.Id)).ToList();

        if (open.Count == 0)
            Host.Open(first.Id, size);

        foreach (var reached in open)
            Host.Close(reached.Id);

        PlacePanels();
    }

    /// <summary>Opens the panel of <paramref name="window" />, or keeps it open (for a window that opens on a server reply).</summary>
    public void Open(HudWindow window)
    {
        Require(window, panel: true);
        ShowHud?.Invoke();
        Host.Open(window.Id, window.Panel!.Value);
        PlacePanels();
    }

    public void Close(HudWindow window)
    {
        Require(window, panel: true);
        Host.Close(window.Id);
        PlacePanels();
    }

    /// <summary>The swap button of a compact panel: the compact panels change sides.</summary>
    public void SwapSides()
    {
        if (Host.SwapSides())
            PlacePanels();
    }

    /// <summary>The maximize button of a (H) panel: the open panel changes to the full screen, or back (D45).</summary>
    public void ToggleMaximized(HudWindow window)
    {
        Require(window, panel: true);

        if (Host.ToggleMaximized(window.Id))
            PlacePanels();
    }

    /// <summary>True while the panel of <paramref name="window" /> fills the screen.</summary>
    public bool IsMaximized(HudWindow window) => Host.Maximized && (Host.Large == window.Id);

    /// <summary>Closes every panel. Returns true when a panel was open, so that Escape closes the panels first.</summary>
    public bool CloseAll()
    {
        if (!Host.CloseAll())
            return false;

        PlacePanels();

        return true;
    }

    /// <summary>
    ///     Each button shows selected while its window is open: a panel while the host has it open, a bound window while its
    ///     binding says so. The HUD calls it at each update, because a bound window can open or close elsewhere.
    /// </summary>
    public void RefreshSelection()
    {
        foreach (var (owner, button) in Buttons)
        {
            var windows = WindowsOf(owner);
            button.IsSelected = windows[0].Panel is not null
                ? windows.Any(reached => Host.IsOpen(reached.Id))
                : Bindings.TryGetValue(owner, out var binding) && (binding.IsOpen?.Invoke() ?? false);
        }
    }

    private void RightClick(HudWindow window)
    {
        if (Bindings.TryGetValue(window, out var binding))
            binding.RightClick?.Invoke();
    }

    //each panel shows at its place, or hides; a panel that opens or closes runs its binding
    private void PlacePanels()
    {
        foreach (var (window, panel) in PanelOf)
        {
            var place = Host.PlaceOf(window.Id);
            var wasOpen = panel.Visible;

            if (place is { } bounds)
                panel.SetBounds(bounds);

            panel.ShowMaximized(IsMaximized(window));

            panel.Visible = place is not null;

            if ((panel.Visible != wasOpen) && PanelBindings.TryGetValue(window, out var binding))
                (panel.Visible ? binding.Opened : binding.Closed)?.Invoke();
        }

        RefreshSelection();
        PanelsPlaced?.Invoke();
    }

    //the name, the lines of the binding, and the key as the keybinds resolve it now
    private IReadOnlyList<TooltipLine> Lines(HudWindow window)
    {
        List<TooltipLine> lines = [TooltipLine.Themed(WindowsOf(window)[0].TooltipName, ThemeRoles.Text)];

        if (Bindings.TryGetValue(window, out var binding) && binding.Lines is { } extra)
            lines.AddRange(extra());

        if (HudTooltip.KeyLine(window.Key, window.FixedKey) is { } key)
            lines.Add(key);

        return lines;
    }

    //a window must be in the row or in the unlisted panel windows, and of the kind that the call is for
    private void Require(HudWindow window, bool panel)
    {
        if (!Buttons.ContainsKey(window) && !PanelOf.ContainsKey(window))
            throw new ArgumentException($"{window.Id} is not a window of the HUD", nameof(window));

        if ((window.Panel is not null) != panel)
            throw new ArgumentException(
                panel ? $"{window.Id} is not a panel window" : $"{window.Id} is a panel window; bind its content with BindPanel",
                nameof(window));
    }
}
