#region
using Brigid.Controls.Components;
using Brigid.Rendering;
using Brigid.Rendering.Markdown;
using Brigid.Utilities;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using SkiaSharp;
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
/// </summary>
public sealed class MarkdownView : UIPanel
{
    private const int CONTENT_PAD = 6;
    private const int FRAME_INSET = DialogFrame.BORDER_SIZE;
    private const string DEFAULT_TITLE = "Notice";

    //the title bar buttons: square text buttons, so that a theme gives them its button art
    private const int TITLE_BUTTON_SIZE = 16;
    private const string MAXIMIZE_TEXT = TitleRowSizes.MAXIMIZE_TEXT;
    private const string RESTORE_TEXT = TitleRowSizes.RESTORE_TEXT;

    private static readonly SKColor FrameBackgroundColor = new(10, 10, 14, 235);

    private readonly TextButton CloseButton;
    private readonly MarkdownScrollView Content;
    private readonly TextButton MaximizeButton;
    private readonly UILabel TitleLabel;

    private bool IsMaximized;
    private readonly int TitleBarHeight = Math.Max(TextRenderer.CHAR_HEIGHT, TITLE_BUTTON_SIZE) + 2;
    private Rectangle ViewportBounds;

    public MarkdownView(Rectangle viewportBounds)
    {
        Name = "MarkdownView";
        Visible = false;
        UsesControlStack = true;
        ViewportBounds = viewportBounds;

        TitleLabel = new UILabel
        {
            Name = "Title",
            Height = TextRenderer.CHAR_HEIGHT,
            ShadowStyle = ShadowStyle.BottomRight,
            IsHitTestVisible = false
        };
        TitleLabel.SetForegroundRole(ThemeRoles.TextTitle);
        AddChild(TitleLabel);

        CloseButton = new TextButton("×", TITLE_BUTTON_SIZE, TITLE_BUTTON_SIZE) { Name = "close" };
        CloseButton.Clicked += Hide;
        AddChild(CloseButton);

        MaximizeButton = new TextButton(MAXIMIZE_TEXT, TITLE_BUTTON_SIZE, TITLE_BUTTON_SIZE) { Name = "maximize" };
        MaximizeButton.Clicked += ToggleMaximize;
        AddChild(MaximizeButton);

        Content = new MarkdownScrollView(extractTitle: true) { Name = "MarkdownContent" };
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

    /// <summary>Applies the current mode's bounds, rebuilds the frame background, and repositions children.</summary>
    private void UpdateBounds()
    {
        var bounds = IsMaximized
            ? new Rectangle(0, 0, ChaosGame.VIRTUAL_WIDTH, ChaosGame.VIRTUAL_HEIGHT)
            : ViewportBounds;

        var sizeChanged = (Width != bounds.Width) || (Height != bounds.Height);
        X = bounds.X;
        Y = bounds.Y;
        Width = bounds.Width;
        Height = bounds.Height;

        if (sizeChanged || (Background is null))
            RebuildFrameBackground();

        //title bar row, inset past the frame border
        var inset = FrameInset;
        TitleLabel.X = inset;
        TitleLabel.Y = inset + (TitleBarHeight - TitleLabel.Height) / 2;

        CloseButton.X = Width - inset - CloseButton.Width;
        CloseButton.Y = inset + (TitleBarHeight - CloseButton.Height) / 2;

        MaximizeButton.X = CloseButton.X - MaximizeButton.Width - 4;
        MaximizeButton.Y = inset + (TitleBarHeight - MaximizeButton.Height) / 2;

        TitleLabel.Width = MaximizeButton.X - TitleLabel.X - 4;

        //content region below the title bar; the scroll bar is at its right, against the frame
        var contentY = inset + TitleBarHeight + CONTENT_PAD;

        Content.SetBounds(
            new Rectangle(
                inset + CONTENT_PAD,
                contentY,
                Width - inset * 2 - CONTENT_PAD,
                Height - contentY - inset - CONTENT_PAD));
    }

    //the legacy frame border, or the border of the theme's frame art when that is wider
    private int FrameInset
        => TryGetThemeBorder(ThemeRoles.FramePanel, out var border)
            ? Math.Max(FRAME_INSET, border)
            : FRAME_INSET;

    //a themed view draws the theme's frame art in place of the legacy frame
    protected override void DrawChrome(SpriteBatch spriteBatch, Rectangle bounds)
    {
        if (TryDrawThemePart(spriteBatch, ThemeRoles.FramePanel, bounds))
            return;

        base.DrawChrome(spriteBatch, bounds);
    }

    private void RebuildFrameBackground()
    {
        var old = Background;
        Background = null;
        old?.Dispose();

        using var composite = DialogFrame.Composite(FrameBackgroundColor, Width, Height);

        if (composite is not null)
            Background = TextureConverter.ToTexture2D(composite);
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
