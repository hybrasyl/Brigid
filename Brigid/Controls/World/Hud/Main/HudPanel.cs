#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Definitions;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>
///     The panel of a window of the new HUD (BRIG-127 D30): a framed box with a title and an X button, which
///     <see cref="HudPanelHost" /> places. A window that a later card makes shows its title and a line that says it is not
///     built yet; that card puts its content in the panel. A compact panel has a swap button beside the X, and a window with
///     a <see cref="HudWindow.TitleLink" /> has a button at the left end of the title row that opens that window (the host
///     binds it). A window can add buttons to the title row with <see cref="AddTitleButton" />; they go at the left of the
///     swap button, or at the left end of the row, and the title stays centred clear of them. The panel and its content have one size with or without a
///     theme: the theme fits the frame, and the frame does not fit the theme (Sabrael, 2026-11-18). The border of the
///     frame art of a theme must fit in <see cref="PADDING" />; a wider border lies over the content. A (H) panel has a
///     maximize button beside the X; when the host gives it the full screen, the buttons at the right end, the title and
///     the content follow the new size.
/// </summary>
internal sealed class HudPanel : FramePanel
{
    public const int PADDING = TitleRowSizes.PADDING;
    public const int TITLE_HEIGHT = TitleRowSizes.HEIGHT;
    public const int TITLE_BUTTON_SIZE = TitleRowSizes.BUTTON;
    public const int BUTTON_GAP = TitleRowSizes.GAP;

    //the title keeps the place of two buttons clear on both sides at least, so it stays centred on every panel
    private const int TITLE_CLEAR = TitleRowSizes.CLEAR;

    private readonly UILabel Title;

    //the buttons at the right end of the title row, which move with the right edge when the panel changes its size
    private readonly List<UIElement> RightButtons = [];
    private readonly TextButton? MaximizeButton;
    private UILabel? NotBuilt;

    //the left edge of the buttons at the right end of the title row; the next title button goes at its left
    private int RightButtonsLeft;

    //the right edge of the buttons at the left end of the title row; the next button at the left end goes at its right
    private int LeftButtonsRight = PADDING;

    public HudPanel(HudWindow window)
    {
        Name = $"{window.Id}_panel";
        Window = window;
        Visible = false;
        UseTheme = true;
        base.SetBounds(window.Panel == HudPanelSize.Compact ? MainHudLayout.CompactRight : MainHudLayout.LargePanel);

        const int inset = PADDING;

        Title = new UILabel
        {
            Name = "title",
            Text = window.Name,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };

        Title.SetForegroundRole(ThemeRoles.TextTitle);
        AddChild(Title);

        var close = new TextButton("X", TITLE_BUTTON_SIZE, TITLE_BUTTON_SIZE)
        {
            Name = "close",
            TooltipLines = ButtonTooltip.Text("Close"),
            X = Width - inset - TITLE_BUTTON_SIZE,
            Y = inset + (TITLE_HEIGHT - TITLE_BUTTON_SIZE) / 2
        };

        close.Clicked += () => CloseRequested?.Invoke(this);
        AddChild(close);
        RightButtons.Add(close);
        RightButtonsLeft = close.X;

        //a compact panel changes sides with the other compact panel (BRIG-150); a large panel has no sides
        if (window.Panel == HudPanelSize.Compact)
        {
            var swap = new IconButton(ThemeRoles.IconPanelSwapSides, new Rectangle(close.X - BUTTON_GAP - TITLE_BUTTON_SIZE, close.Y, TITLE_BUTTON_SIZE, TITLE_BUTTON_SIZE))
            {
                Name = "swap_sides",
                TooltipLines = ButtonTooltip.Text("Swap sides")
            };

            swap.Clicked += () => SwapSidesRequested?.Invoke();
            AddChild(swap);
            RightButtons.Add(swap);
            RightButtonsLeft = swap.X;
        }

        //a (H) panel changes to the full screen and back (D45)
        if (window.Panel == HudPanelSize.Help)
        {
            MaximizeButton = new TextButton(TitleRowSizes.MAXIMIZE_TEXT, TITLE_BUTTON_SIZE, TITLE_BUTTON_SIZE)
            {
                Name = "maximize",
                TooltipLines = ButtonTooltip.Text("Maximize"),
                X = close.X - BUTTON_GAP - TITLE_BUTTON_SIZE,
                Y = close.Y
            };

            MaximizeButton.Clicked += () => MaximizeRequested?.Invoke(this);
            AddChild(MaximizeButton);
            RightButtons.Add(MaximizeButton);
            RightButtonsLeft = MaximizeButton.X;
        }

        //the left end of the title row is clear as the right end is, so a link fits there and the title stays centred
        if (window.TitleLink is { } link)
        {
            LinkButton = new IconButton(link.LinkRole, new Rectangle(inset, close.Y, TITLE_BUTTON_SIZE, TITLE_BUTTON_SIZE))
            {
                Name = $"link_{link.Id}"
            };

            AddChild(LinkButton);
            LeftButtonsRight = LinkButton.X + LinkButton.Width;
        }

        LayOutTitle();

        ContentBounds = ContentFor(Width, Height);

        NotBuilt = new UILabel
        {
            Name = "not_built",
            Text = "This window is not built yet.",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };

        NotBuilt.SetBounds(ContentBounds);
        NotBuilt.SetForegroundRole(ThemeRoles.TextDisabled);
        AddChild(NotBuilt);
    }

    //the content is under the title, inside the frame
    private static Rectangle ContentFor(int width, int height)
        => new(PADDING, PADDING + TITLE_HEIGHT, width - 2 * PADDING, height - 2 * PADDING - TITLE_HEIGHT);

    /// <summary>
    ///     Places the panel. A new size (a (H) panel that the host maximizes or restores) moves the buttons at the right end
    ///     of the title row with the right edge, centres the title again, and gives the content its new bounds.
    /// </summary>
    public override void SetBounds(Rectangle bounds)
    {
        var widthChange = bounds.Width - Width;
        var resized = (widthChange != 0) || (bounds.Height != Height);
        base.SetBounds(bounds);

        if (!resized)
            return;

        foreach (var button in RightButtons)
            button.X += widthChange;

        RightButtonsLeft += widthChange;
        LayOutTitle();
        ContentBounds = ContentFor(Width, Height);
        NotBuilt?.SetBounds(ContentBounds);
        Content?.SetBounds(ContentBounds);
    }

    /// <summary>Shows whether the panel fills the screen: the maximize button says what it does next.</summary>
    public void ShowMaximized(bool maximized)
    {
        if (MaximizeButton is null)
            return;

        MaximizeButton.SetText(maximized ? TitleRowSizes.RESTORE_TEXT : TitleRowSizes.MAXIMIZE_TEXT);
        MaximizeButton.TooltipLines = ButtonTooltip.Text(maximized ? "Restore" : "Maximize");
    }

    public HudWindow Window { get; }

    /// <summary>The button that opens <see cref="HudWindow.TitleLink" />, or null; the host binds it.</summary>
    public IconButton? LinkButton { get; }

    /// <summary>The place of the content, in the panel: under the title, inside the frame.</summary>
    public Rectangle ContentBounds { get; private set; }

    /// <summary>Shows <paramref name="text" /> as the title, in place of the window's name (the Merchant window shows the NPC's name).</summary>
    public void SetTitle(string text) => Title.Text = text;

    /// <summary>
    ///     Adds a button with the icon <paramref name="role" /> to the title row: at the left of the buttons already at the
    ///     right end (X, then the swap button of a compact panel, then the buttons added before), or with
    ///     <paramref name="atLeft" /> at the right of the buttons already at the left end (the title link, then the buttons
    ///     added before). The title moves in to stay centred and clear of the buttons. The window binds the button. Each
    ///     title button has a tooltip (<paramref name="tooltip" />), because an icon alone does not say what it does.
    /// </summary>
    public IconButton AddTitleButton(string name, string role, Func<IReadOnlyList<TooltipLine>> tooltip, bool atLeft = false)
        => PlaceTitleButton(new IconButton(role, NextTitleButton(atLeft)) { Name = name }, tooltip, atLeft);

    /// <summary>
    ///     A text button in the title row, at the place that <see cref="AddTitleButton" /> gives: a letter (the G of the
    ///     Inspect window), or a word in a button of <paramref name="width" /> (the Events button of the Quest Log).
    /// </summary>
    public TextButton AddTitleTextButton(
        string name,
        string text,
        Func<IReadOnlyList<TooltipLine>> tooltip,
        bool atLeft = false,
        int width = TITLE_BUTTON_SIZE)
    {
        var place = NextTitleButton(atLeft, width);
        var button = new TextButton(text, place.Width, place.Height)
        {
            Name = name,
            X = place.X,
            Y = place.Y
        };

        return PlaceTitleButton(button, tooltip, atLeft);
    }

    //the place of the next title button: at the left of the buttons at the right end of the title row, or at the right of
    //the buttons at its left end
    private Rectangle NextTitleButton(bool atLeft, int width = TITLE_BUTTON_SIZE)
        => new(
            atLeft ? LeftButtonsRight + (LeftButtonsRight > PADDING ? BUTTON_GAP : 0) : RightButtonsLeft - BUTTON_GAP - width,
            PADDING + (TITLE_HEIGHT - TITLE_BUTTON_SIZE) / 2,
            width,
            TITLE_BUTTON_SIZE);

    private T PlaceTitleButton<T>(T button, Func<IReadOnlyList<TooltipLine>> tooltip, bool atLeft) where T : ButtonBase
    {
        button.TooltipLines = tooltip;
        AddChild(button);

        if (atLeft)
            LeftButtonsRight = button.X + button.Width;
        else
        {
            RightButtons.Add(button);
            RightButtonsLeft = button.X;
        }

        LayOutTitle();

        return button;
    }

    //the title is centred on the panel, as in the wireframe, with the same clear space at both ends: the place of the
    //buttons at the wider end, and two buttons at least
    private void LayOutTitle()
    {
        var clear = Math.Max(TITLE_CLEAR, Math.Max(Width - PADDING - RightButtonsLeft, LeftButtonsRight - PADDING));
        Title.SetBounds(new Rectangle(PADDING + clear, PADDING, Math.Max(0, Width - 2 * (PADDING + clear)), TITLE_HEIGHT));
    }

    /// <summary>Puts a window card's content in the panel at <see cref="ContentBounds" />, in place of the not-built line.</summary>
    public void SetContent(UIElement content)
    {
        RemoveChild("not_built");
        NotBuilt = null;
        content.SetBounds(ContentBounds);
        AddChild(content);
        Content = content;
    }

    /// <summary>The window card's content, or null while the window is not built.</summary>
    public UIElement? Content { get; private set; }

    //a drop on the frame or the title goes to the content, as a drop on the content does: the window takes it, not the
    //world under the panel. A drop on the content reaches the content first and does not come here again
    public override void OnDragDrop(DragDropEvent e)
    {
        if (Content is { } content && !content.ScreenBounds.Contains(e.ScreenX, e.ScreenY))
            content.OnDragDrop(e);
    }

    //a wheel turn over the panel that its content does not use stops here: at the root it would scroll the chat box under
    //the panel
    public override void OnMouseScroll(MouseScrollEvent e)
    {
        base.OnMouseScroll(e);
        e.Handled = true;
    }

    /// <summary>The X button: the host closes the panel.</summary>
    public event Action<HudPanel>? CloseRequested;

    /// <summary>The swap button of a compact panel: the host changes the sides of the compact panels.</summary>
    public event Action? SwapSidesRequested;

    /// <summary>The maximize button of a (H) panel: the host changes it to the full screen, or back.</summary>
    public event Action<HudPanel>? MaximizeRequested;
}
