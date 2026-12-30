#region
using Brigid.Controls.Components;
using Brigid.Rendering;
using Brigid.Rendering.Markdown;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     Large markdown-rendered notice window (HybrasylMessageType.MarkdownNotice = 0x20, a Hybrasyl extension
///     to the retail SystemMessageType channel byte).
///     Covers the world viewport by default; the title-bar maximize button toggles a full-window (640x480) mode,
///     and that choice is deliberately sticky across notices for the session (a new Show() keeps the current mode).
///     Non-modal: the HUD stays interactive, but the panel consumes clicks over itself so nothing reaches the
///     world beneath it. Escape or the close button dismisses. The title is the document's leading level-1
///     heading (extracted, not rendered in the body); a new Show() replaces the current content (latest wins).
///     The frame is a <see cref="FramePanel" /> (BRIG-217): the theme's <see cref="ThemeRoles.FramePanel" /> part, else
///     the flat frame. It reads no legacy art.
/// </summary>
public sealed class MarkdownView : FramePanel
{
    private const int CONTENT_PAD = 6;

    //the distance from the panel edge to the title bar and the text in the flat frame; a wider themed border takes more
    //(InsetFor)
    internal const int PADDING = 4;
    private const string DEFAULT_TITLE = "Notice";

    //the title bar buttons: square text buttons, so that a theme gives them its button art
    private const int TITLE_BUTTON_SIZE = TitleRowSizes.BUTTON;
    private const int TITLE_BAR_HEIGHT = 18;
    private const string MAXIMIZE_TEXT = TitleRowSizes.MAXIMIZE_TEXT;
    private const string RESTORE_TEXT = TitleRowSizes.RESTORE_TEXT;

    private readonly TextButton CloseButton;
    private readonly MarkdownScrollView Content;
    private readonly TextButton MaximizeButton;
    private readonly UILabel TitleLabel;

    private bool IsMaximized;
    private Rectangle ViewportBounds;

    public MarkdownView(Rectangle viewportBounds)
    {
        Name = "markdownview";

        //the world adds the notice to its root, which does not take the theme, so the notice sets it itself
        UseTheme = true;
        Visible = false;
        UsesControlStack = true;
        ViewportBounds = viewportBounds;

        TitleLabel = new UILabel
        {
            Name = "title",
            Height = TextRenderer.CHAR_HEIGHT,
            ShadowStyle = ShadowStyle.BottomRight,
            IsHitTestVisible = false
        };
        TitleLabel.SetForegroundRole(ThemeRoles.TextTitle);
        AddChild(TitleLabel);

        CloseButton = new TextButton("×", TITLE_BUTTON_SIZE, ButtonTier.Small) { Name = "close" };
        CloseButton.Clicked += Hide;
        AddChild(CloseButton);

        MaximizeButton = new TextButton(MAXIMIZE_TEXT, TITLE_BUTTON_SIZE, ButtonTier.Small) { Name = "maximize" };
        MaximizeButton.Clicked += ToggleMaximize;
        AddChild(MaximizeButton);

        Content = new MarkdownScrollView(extractTitle: true) { Name = "content" };
        Content.LaidOut += OnContentLaidOut;
        AddChild(Content);

        UpdateBounds();
    }

    public event CloseHandler? OnClose;

    /// <summary>Shows the window with new markdown content, replacing whatever is currently displayed.</summary>
    public void Show(string markdown)
    {
        UpdateBounds();
        Content.SetMarkdown(markdown);
        Visible = true;
        InputDispatcher.Instance?.PushControl(this);
    }

    public void Hide()
    {
        if (!Visible)
            return;

        InputDispatcher.Instance?.RemoveControl(this);
        Visible = false;
        OnClose?.Invoke();
    }

    /// <summary>Tracks the active HUD's viewport rect (the non-maximized window bounds).</summary>
    public void SetViewportBounds(Rectangle viewportBounds)
    {
        if (ViewportBounds == viewportBounds)
            return;

        ViewportBounds = viewportBounds;

        if (Visible && !IsMaximized)
            UpdateBounds();
    }

    private void ToggleMaximize()
    {
        IsMaximized = !IsMaximized;
        MaximizeButton.SetText(IsMaximized ? RESTORE_TEXT : MAXIMIZE_TEXT);
        UpdateBounds();
    }

    /// <summary>Applies the current mode's bounds and repositions children.</summary>
    private void UpdateBounds()
    {
        var bounds = IsMaximized
            ? new Rectangle(0, 0, ChaosGame.VIRTUAL_WIDTH, ChaosGame.VIRTUAL_HEIGHT)
            : ViewportBounds;

        X = bounds.X;
        Y = bounds.Y;
        Width = bounds.Width;
        Height = bounds.Height;

        //title bar row, inset past the frame border
        var inset = TakeInset(PADDING);
        TitleLabel.X = inset;
        TitleLabel.Y = inset + (TITLE_BAR_HEIGHT - TitleLabel.Height) / 2;

        CloseButton.X = Width - inset - CloseButton.Width;
        CloseButton.Y = inset + (TITLE_BAR_HEIGHT - CloseButton.Height) / 2;

        MaximizeButton.X = CloseButton.X - MaximizeButton.Width - 4;
        MaximizeButton.Y = inset + (TITLE_BAR_HEIGHT - MaximizeButton.Height) / 2;

        TitleLabel.Width = MaximizeButton.X - TitleLabel.X - 4;

        //content region below the title bar; the scroll bar is at its right, against the frame
        var contentY = inset + TITLE_BAR_HEIGHT + CONTENT_PAD;

        Content.SetBounds(
            new Rectangle(
                inset + CONTENT_PAD,
                contentY,
                Width - inset * 2 - CONTENT_PAD,
                Height - contentY - inset - CONTENT_PAD));
    }

    public override void Update(GameTime gameTime)
    {
        //a new theme can have a wider or a narrower frame (BRIG-226)
        if (Visible && NeedsNewInset)
            UpdateBounds();

        base.Update(gameTime);
    }

    //each new layout (new text, a new width, a font or window-scale change) refreshes the title
    private void OnContentLaidOut() => TitleLabel.Text = Content.Block.Layout?.Title ?? DEFAULT_TITLE;

    public override void OnKeyDown(KeyDownEvent e)
    {
        if (e.Key == Keys.Escape)
            Hide();
        else if (!Content.ScrollByKey(e.Key))
            return;

        e.Handled = true;
    }

    public override void OnClick(ClickEvent e)
    {
        //consume clicks so they don't pass through to the world; HUD outside the panel stays interactive
        e.Handled = true;
    }

    //a notch over the title bar or the frame scrolls the content too, and stops here, so it does not scroll the chat box
    //under the view
    public override void OnMouseScroll(MouseScrollEvent e)
    {
        if (!e.Handled)
            Content.OnMouseScroll(e);

        e.Handled = true;
    }
}
