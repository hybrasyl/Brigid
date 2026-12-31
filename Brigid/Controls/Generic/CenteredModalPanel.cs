#region
using Brigid.Controls.Components;
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>The frame of a <see cref="CenteredModalPanel" />.</summary>
public enum ModalFrame
{
    /// <summary>The title band and the bottom bar; the modal is flat, or takes the theme from a parent.</summary>
    Flat,

    /// <summary>The title band and the bottom bar; the modal takes the theme itself, and grows around a wider frame.</summary>
    Themed,

    /// <summary>The title row of the new HUD windows; the modal takes the theme, and has one size under any theme.</summary>
    TitleRow
}

/// <summary>
///     Base for from-scratch (asset-free) centered modals in the modernized-dialog family: a
///     <see cref="DialogPalette" />-framed panel, centered on the viewport (unless a subclass overrides <see cref="PositionIn" />), with a title band, a bottom
///     action bar (a <see cref="TextButton" /> Close plus any subclass buttons), Escape-to-dismiss,
///     control-stack participation, and click/wheel absorption so input never leaks to the world behind it.
///     Non-modal in the visual sense (no dimmed backdrop) — it matches the existing
///     <c>WorldListControl</c>/<c>BankShopPanel</c> look, absorbing input via the control stack rather than a
///     modal veil.
///     <para>
///         Subclasses lay their content out inside <see cref="ContentBounds" /> (add it with <c>AddChild</c>),
///         add bottom-bar actions with <see cref="AddBottomBarButton" />, and hang any pre-close teardown off
///         <see cref="OnClose" /> (which also covers the Escape path). A modal that fits its height to its content calls
///         <see cref="SetContentHeight" />. Override <see cref="Show" /> to accept
///         data (call <c>base.Show()</c> to push and reveal), <see cref="Hide" /> for teardown, and
///         <see cref="OnMouseScroll" /> to route the wheel to a scroll model.
///     </para>
///     <para>
///         <see cref="ModalFrame.TitleRow" /> (BRIG-203) is the look of the new HUD windows: no title band and no dividers,
///         but a title row inside the frame padding, as in <c>HudPanel</c>, with X at its left end, the title centred, and
///         the buttons of <see cref="AddTitleButton" /> at its right end. The bottom-bar buttons go in one row at the bottom
///         right. With no bottom-bar buttons, the panel keeps no space for that row. The panel has one size under any
///         theme: the theme fits the frame, so a frame border wider than <see cref="PADDING" /> lies over the content.
///     </para>
/// </summary>
public abstract class CenteredModalPanel : FramePanel
{
    //the padding of both looks; the title row of the new HUD has the same
    protected const int PADDING = TitleRowSizes.PADDING;

    /// <summary>Height of the title band.</summary>
    protected const int TITLE_H = 20;

    /// <summary>Height of the bottom action bar.</summary>
    protected const int BOTTOM_H = 24;

    protected const int BAR_BUTTON_H = ButtonTiers.NORMAL;

    /// <summary>The height of an <see cref="AddTextRow" />.</summary>
    protected const int TEXT_ROW_H = 14;

    private const int BUTTON_GAP = 6;
    private const int CLOSE_W = 52;

    private readonly UILabel TitleLabel;
    private readonly bool Themed;
    private readonly bool TitleRow;

    //bottom-bar buttons in creation order (Close first in the band look), so RelayoutBottomBar can re-pack them.
    private readonly List<TextButton> BottomBarButtons = [];

    //the buttons at the right end of the title row, from the right
    private readonly List<TextButton> TitleButtons = [];

    //the viewport the panel is placed within; defaults to the full virtual screen until SetViewportBounds runs.
    private Rectangle Viewport = new(0, 0, ChaosGame.VIRTUAL_WIDTH, ChaosGame.VIRTUAL_HEIGHT);

    /// <summary>
    ///     The distance from the panel edge to the content: <see cref="PADDING" />, or more inside a themed frame whose border
    ///     art is wider. The title band and the bottom bar move in by the same extra amount. A
    ///     <see cref="ModalFrame.Themed" /> modal keeps the inset of its last layout until <see cref="FramePanel.FitFrame" />
    ///     lays it out for a new frame.
    /// </summary>
    protected int Inset => TitleRow ? PADDING : Themed ? LaidOutInset : InsetFor(PADDING);

    //how far the title band and the bottom bar sit from the top and bottom edges: 0 for the flat frame
    private int ChromeOffset => Inset - PADDING;

    /// <summary>Top of the content area (below the title band and its divider, or below the title row).</summary>
    protected int ContentTop => TitleRow ? PADDING + TitleRowSizes.HEIGHT : ChromeOffset + TITLE_H + 1;

    /// <summary>
    ///     Top of the bottom action bar, or in the title-row look the bottom of the content. Internal for the layout tests.
    /// </summary>
    protected internal int BottomBarTop => TitleRow
        ? Height - PADDING - (BottomBarButtons.Count > 0 ? TitleRowSizes.GAP + BAR_BUTTON_H : 0)
        : Height - ChromeOffset - BOTTOM_H;

    /// <summary>The top of the bottom-bar buttons, for a subclass that puts its own buttons on that row.</summary>
    protected int BarButtonY => TitleRow ? Height - PADDING - BAR_BUTTON_H : BottomBarTop + (BOTTOM_H - BAR_BUTTON_H) / 2;

    /// <summary>
    ///     The content region between the title band and the bottom bar, in panel-local coordinates. Internal for the layout
    ///     tests.
    /// </summary>
    protected internal Rectangle ContentBounds => new(Inset, ContentTop, Width - 2 * Inset, BottomBarTop - ContentTop);

    /// <summary>
    ///     The Close button, or X in the title-row look. Hang teardown off <see cref="OnClose" /> (not this) so Escape is
    ///     covered too.
    /// </summary>
    protected TextButton CloseButton { get; }

    public event CloseHandler? OnClose;

    /// <param name="title">The text of the title band.</param>
    /// <param name="width">The panel width.</param>
    /// <param name="height">The panel height.</param>
    /// <param name="useTheme">
    ///     True for <see cref="ModalFrame.Themed" />: the title band, the bottom bar and <see cref="ContentBounds" /> are
    ///     then inside the themed frame from the start, so a subclass can lay out its content in its constructor. A themed
    ///     frame can be wider than the flat one; the panel then grows by the difference, so that
    ///     <see cref="ContentBounds" /> has the same size with and without the theme. Construct such a modal after the asset
    ///     packs load, or it lays out flat. False for <see cref="ModalFrame.Flat" />: a modal that is flat or that takes the
    ///     theme from a parent; it lays out again in <see cref="LayoutContent" />, and its content area becomes smaller.
    /// </param>
    protected CenteredModalPanel(string title, int width, int height, bool useTheme = false)
        : this(title, width, height, useTheme ? ModalFrame.Themed : ModalFrame.Flat) { }

    /// <param name="title">The text of the title.</param>
    /// <param name="width">The panel width; for <see cref="ModalFrame.TitleRow" />, the width under any theme.</param>
    /// <param name="height">The panel height; for <see cref="ModalFrame.TitleRow" />, the height under any theme.</param>
    /// <param name="frame">The frame of the modal.</param>
    protected CenteredModalPanel(string title, int width, int height, ModalFrame frame)
    {
        Visible = false;
        UsesControlStack = true;
        TitleRow = frame == ModalFrame.TitleRow;
        Themed = frame == ModalFrame.Themed;
        Width = width;
        Height = height;

        if (frame != ModalFrame.Flat)
            UseTheme = true;

        //the title-row look has one inset under any theme, and draws the theme part at each width of its border
        if (Themed)
            GrowAroundContent(PADDING);
        else if (!TitleRow)
            TakeInset(PADDING);

        PlaceInViewport();

        TitleLabel = new UILabel
        {
            Name = "title",
            HorizontalAlignment = HorizontalAlignment.Center,
            Text = title,
            IsHitTestVisible = false
        };
        TitleLabel.SetForegroundRole(ThemeRoles.TextTitle);
        PlaceTitle();
        AddChild(TitleLabel);

        if (TitleRow)
        {
            CloseButton = new TextButton("X", TitleRowSizes.BUTTON, ButtonTier.Small)
            {
                Name = "close",
                X = PADDING,
                Y = PADDING + (TitleRowSizes.HEIGHT - TitleRowSizes.BUTTON) / 2
            };
            CloseButton.Clicked += CloseByPlayer;
            AddChild(CloseButton);
        } else
            CloseButton = AddBottomBarButton("close", "Close", CLOSE_W, CloseByPlayer);
    }

    //the title spans the panel in the band look. In the title row it is centred on the row, as in HudPanel, between the
    //places of the buttons
    private void PlaceTitle()
    {
        if (TitleRow)
        {
            TitleLabel.SetBounds(new Rectangle(PADDING + TitleRowSizes.CLEAR, PADDING, Math.Max(0, Width - 2 * (PADDING + TitleRowSizes.CLEAR)), TitleRowSizes.HEIGHT));
            TitleLabel.VerticalAlignment = VerticalAlignment.Center;
        } else
            TitleLabel.SetBounds(new Rectangle(0, ChromeOffset + (TITLE_H - TextRenderer.CHAR_HEIGHT) / 2, Width, TextRenderer.CHAR_HEIGHT));
    }

    /// <summary>
    ///     Adds a square button at the right end of the title row, at the left of the buttons that are there. For
    ///     <see cref="ModalFrame.TitleRow" /> only.
    /// </summary>
    protected TextButton AddTitleButton(string name, string text, ClickedHandler onClick)
    {
        if (!TitleRow)
            throw new InvalidOperationException("Only the title-row look has title buttons.");

        var button = new TextButton(text, TitleRowSizes.BUTTON, ButtonTier.Small)
        {
            Name = name,
            Y = CloseButton.Y
        };
        button.Clicked += onClick;
        TitleButtons.Add(button);
        AddChild(button);
        PlaceTitleButtons();

        return button;
    }

    private void PlaceTitleButtons()
    {
        var right = Width - PADDING;

        foreach (var button in TitleButtons)
        {
            button.X = right - button.Width;
            right = button.X - TitleRowSizes.GAP;
        }
    }

    /// <summary>
    ///     Gives the panel a new size, for a modal whose size comes from its data (the paper). The title, the buttons and
    ///     the place in the viewport follow; the subclass places its content again after this call.
    /// </summary>
    protected void Resize(int width, int height)
    {
        Width = width;
        Height = height;
        PlaceChrome();
        PlaceInViewport();
    }

    //the title and the buttons, which follow the edges of the panel
    private void PlaceChrome()
    {
        PlaceTitle();
        PlaceTitleButtons();
        PlaceBottomBarRow();
        RelayoutBottomBar();
    }

    //a themed modal keeps the size of its content. A flat one keeps its own size, and gets another inset when it is added
    //under a themed parent after its constructor laid it out
    protected override void OnFrameFitted()
    {
        if (!Themed)
            TakeInset(PADDING);

        PlaceChrome();

        if (!Themed)
            LayoutContent();

        PlaceInViewport();
    }

    /// <summary>The viewport the panel is placed within.</summary>
    protected Rectangle ViewportBounds => Viewport;

    /// <summary>
    ///     Adds a button to the bottom action bar, stacked right-to-left after Close. Returns it so subclasses
    ///     can keep a reference (e.g. to enable/disable per tab).
    /// </summary>
    protected TextButton AddBottomBarButton(string name, string text, int width, ClickedHandler onClick)
    {
        var button = new TextButton(text, width, ButtonTier.Normal)
        {
            Name = name
        };
        button.Clicked += onClick;
        BottomBarButtons.Add(button);
        AddChild(button);
        PlaceBottomBarRow();
        RelayoutBottomBar();

        return button;
    }

    /// <summary>
    ///     Adds a line of text over the width of the content at <paramref name="y" />, and moves <paramref name="y" /> below
    ///     it. A <paramref name="color" /> carries a meaning, so it replaces the theme colour.
    /// </summary>
    protected UILabel AddTextRow(string name, ref int y, Color? color = null)
    {
        var content = ContentBounds;

        var label = new UILabel
        {
            Name = name,
            X = content.X,
            Y = y,
            Width = content.Width,
            Height = TEXT_ROW_H,
            IsHitTestVisible = false,
            ShrinkToFit = false
        };

        if (color is { } literal)
            label.ForegroundColor = literal;
        else
            label.SetForegroundRole(ThemeRoles.Text);

        AddChild(label);
        y += TEXT_ROW_H;

        return label;
    }

    /// <summary>
    ///     Declares which optional actions the bar shows right now: every button in <paramref name="visible" /> is
    ///     shown, every other subclass-added button is hidden, and the bar is re-packed. Close is always kept.
    ///     Subclasses whose action set varies per view call this on each view change, so the bar can never end up
    ///     with a hole where a hidden button used to sit.
    /// </summary>
    protected void SetBottomBarActions(params TextButton[] visible)
    {
        foreach (var button in BottomBarButtons)
            if (!ReferenceEquals(button, CloseButton))
                button.Visible = Array.IndexOf(visible, button) >= 0;

        RelayoutBottomBar();
    }

    /// <summary>
    ///     Re-packs the <b>visible</b> bottom-bar buttons right-to-left in creation order (Close rightmost). Called
    ///     for you by <see cref="SetBottomBarActions" /> and <see cref="AddBottomBarButton" />; call it directly
    ///     only after changing a button's <c>Width</c>.
    /// </summary>
    protected void RelayoutBottomBar()
    {
        //the bar shares the bottom row with the frame's corner art, which is wider than its edge, so it moves in by the
        //same extra amount as the title band moves down (nothing for the flat frame)
        var right = Width - Inset - ChromeOffset;

        foreach (var button in BottomBarButtons)
        {
            if (!button.Visible)
                continue;

            button.X = right - button.Width;
            right = button.X - BUTTON_GAP;
        }
    }

    protected void SetTitle(string title) => TitleLabel.Text = title;

    /// <summary>The text of the title. Internal for the tests.</summary>
    internal string TitleText => TitleLabel.Text;

    /// <summary>Places the panel again within an arbitrary viewport rect (typically the HUD's play area).</summary>
    public void SetViewportBounds(Rectangle viewport)
    {
        Viewport = viewport;
        OnViewportChanged();
        PlaceInViewport();
    }

    /// <summary>
    ///     Called when the viewport changed, before the panel is placed in it. A modal whose size comes from the viewport
    ///     sizes itself again here.
    /// </summary>
    protected virtual void OnViewportChanged() { }

    /// <summary>
    ///     The position of the panel in <paramref name="viewport" />. The default centers the panel, but a panel larger
    ///     than its viewport (focused chat) keeps its top left corner, with the title row, on the screen. A subclass that sits
    ///     at a different place overrides it; for example, the group window returns the top left of the viewport.
    /// </summary>
    protected virtual Point PositionIn(Rectangle viewport)
        => new(Math.Max(0, viewport.X + (viewport.Width - Width) / 2), Math.Max(0, viewport.Y + (viewport.Height - Height) / 2));

    /// <summary>
    ///     Puts the panel at its <see cref="PositionIn" /> place in its viewport again, for a subclass that changes its size
    ///     while it is open.
    /// </summary>
    protected void PlaceInViewport()
    {
        var position = PositionIn(Viewport);
        X = position.X;
        Y = position.Y;
    }

    //puts the bottom-bar buttons on the bar's row
    private void PlaceBottomBarRow()
    {
        foreach (var button in BottomBarButtons)
            button.Y = BarButtonY;
    }

    /// <summary>
    ///     Sets the panel height so that <see cref="ContentBounds" /> is <paramref name="contentHeight" /> px tall, for a
    ///     modal that fits its height to its content; such a modal can give 0 as the constructor height. The bottom bar moves
    ///     with the bottom edge, and the panel is placed in its viewport again. The top of <see cref="ContentBounds" /> does not move, but
    ///     its bottom does, so place the content again after this call.
    /// </summary>
    protected void SetContentHeight(int contentHeight)
    {
        Height = ContentTop + contentHeight + (Height - BottomBarTop);
        PlaceBottomBarRow();
        PlaceInViewport();
    }

    /// <summary>
    ///     Places the content from <see cref="ContentBounds" />. The base calls it when the frame border of a flat modal
    ///     changed; a themed modal moves its content with its frame (<see cref="FramePanel.FitFrame" />).
    /// </summary>
    protected virtual void LayoutContent() { }

    /// <summary>Pushes the panel onto the control stack and reveals it. Idempotent.</summary>
    public virtual void Show()
    {
        if (Visible)
            return;

        FitFrame();
        PlaceInViewport();
        InputDispatcher.Instance?.PushControl(this);
        Visible = true;
    }

    /// <summary>
    ///     Shows the panel, or, when it shows, brings it back to the top of the control stack, so that the keys come to it
    ///     again. A panel that shows new content in place of its old content uses it.
    /// </summary>
    protected void ShowOrRaise()
    {
        if (Visible)
            InputDispatcher.Instance?.PushControl(this);
        else
            Show();
    }

    /// <summary>
    ///     The player closes the panel: X (or Close) and Escape. It hides the panel. A subclass whose close by the player
    ///     means more than a hide (a cancel) overrides it; <see cref="Hide" /> stays the quiet close for the caller.
    /// </summary>
    protected virtual void CloseByPlayer() => Hide();

    //the quiet close, as a hide by the caller: a press outside is not a cancel
    protected internal override void DismissForPressOutside() => Hide();

    /// <summary>Removes the panel from the control stack, hides it, and raises <see cref="OnClose" />. Idempotent.</summary>
    public virtual void Hide()
    {
        if (!Visible)
            return;

        Visible = false;
        InputDispatcher.Instance?.RemoveControl(this);
        OnClose?.Invoke();
    }

    public override void Draw(SpriteBatch spriteBatch)
    {
        base.Draw(spriteBatch);

        if (!Visible || TitleRow)
            return;

        //dividers framing the title band and the bottom action bar (drawn over the fill, inset by PADDING like
        //the sibling modals).
        DrawDivider(spriteBatch, ChromeOffset + TITLE_H);
        DrawDivider(spriteBatch, BottomBarTop);
    }

    private void DrawDivider(SpriteBatch spriteBatch, int localY)
        => DrawRectClipped(
            spriteBatch,
            new Rectangle(ScreenX + Inset, ScreenY + localY, Width - 2 * Inset, 1),
            ThemeColor(ThemeRoles.Divider));

    public override void OnKeyDown(KeyDownEvent e)
    {
        if (e.Key == Keys.Escape)
        {
            CloseByPlayer();
            e.Handled = true;

            return;
        }

        //Tab traverses child textboxes (Macros/Friends tabs).
        base.OnKeyDown(e);

        //a modal captures input: unless it lets keys through, swallow every remaining key so world hotkeys that
        //sit above the control-stack guard (Q/W/E/R panel toggles, Enter chat focus, …) don't fire underneath
        //while it's open. Focused textboxes still receive their keys — explicit-focus (phase 1) dispatch runs
        //before this phase-2 handler. Matches retail, where the options popups blocked other actions. Alt+Enter changes
        //the window size on every screen, so it always goes on.
        if (!LetsKeysThrough && !((e.Key == Keys.Enter) && e.Alt))
            e.Handled = true;
    }

    /// <summary>
    ///     False (the default) for a panel that takes every key while it is open. True for a panel that the player uses
    ///     beside the world, for example the exchange: a key that the panel does not use goes on to the screen. While the
    ///     panel is on the control stack, the screen's stack guard still blocks the hotkeys below the guard (A, S, D and
    ///     the others); the keys above it (Enter for chat, Q, W, E, R, Alt+Enter) work.
    /// </summary>
    protected virtual bool LetsKeysThrough => false;

    //absorb the wheel so it never scrolls the world behind the modal; subclasses with a scroll list override
    //to forward e.Delta to their scroll model before (or instead of) absorbing.
    public override void OnMouseScroll(MouseScrollEvent e) => e.Handled = true;
}
