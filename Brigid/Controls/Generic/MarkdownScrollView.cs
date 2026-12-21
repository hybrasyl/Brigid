#region
using Brigid.Controls.Components;
using Brigid.Controls.Scrolling;
using Brigid.Rendering.Markdown;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     A <see cref="MarkdownBlock" /> with a vertical scroll bar at its right, which shows only when the text is taller than
///     the view. It has no frame, so a host puts it in its own frame. <see cref="MarkdownView" /> and the Help window of the
///     new HUD use it. The wheel, the bar and <see cref="ScrollByKey" /> move the text in steps of
///     <see cref="SCROLL_STEP" /> pixels, so one wheel notch or one arrow click moves one step, not one pixel.
/// </summary>
public sealed class MarkdownScrollView : UIPanel
{
    public const int SCROLL_STEP = 36;

    //the space between the text and the bar
    private const int BAR_GAP = 6;

    private readonly ScrollModel Scroll = new();
    private readonly ScrollBarControl Scrollbar;

    //the binder keeps the bar and the model in step; the view holds it so that it lives as long as the view
    private readonly ScrollBarBinder ScrollBinder;

    public MarkdownScrollView(bool extractTitle = false, int textSize = MarkdownLayoutEngine.BODY_SIZE)
    {
        Name = "markdown_scroll";

        Block = new MarkdownBlock
        {
            Name = "markdown",
            ExtractTitle = extractTitle,
            TextSize = textSize,
            IsHitTestVisible = false
        };

        Block.LaidOut += OnLaidOut;
        AddChild(Block);

        Scrollbar = new ScrollBarControl { Name = "scrollbar", Visible = false };
        AddChild(Scrollbar);

        ScrollBinder = new ScrollBarBinder(Scroll, Scrollbar);
        Scroll.Changed += _ => Block.ScrollY = ScrollY;
    }

    /// <summary>The text. A host reads its <see cref="MarkdownBlock.Layout" /> (the title, for example).</summary>
    public MarkdownBlock Block { get; }

    /// <summary>Raised after each new layout of the text, when the scroll range is current.</summary>
    public event Action? LaidOut;

    /// <summary>
    ///     Shows <paramref name="markdown" /> from its top, or at the place where the reader is when
    ///     <paramref name="toTop" /> is false (a change in the same text).
    /// </summary>
    public void SetMarkdown(string markdown, bool toTop = true)
    {
        if (toTop)
            Scroll.ScrollToStart();

        Block.SetMarkdown(markdown);
    }

    /// <summary>
    ///     The text keeps the full height. The bar and a gap keep their width at the right whether the bar shows or not, so
    ///     the text does not wrap again when the bar shows.
    /// </summary>
    public override void SetBounds(Rectangle bounds)
    {
        base.SetBounds(bounds);
        Block.SetBounds(new Rectangle(0, 0, Math.Max(0, Width - BAR_GAP - ScrollBarControl.DEFAULT_WIDTH), Height));
        Scrollbar.SetBounds(new Rectangle(Width - ScrollBarControl.DEFAULT_WIDTH, 0, ScrollBarControl.DEFAULT_WIDTH, Height));
        Block.EnsureLayout();
        SyncScroll();
    }

    /// <summary>Page Up, Page Down, Home and End move the text. Returns true when the key is one of them.</summary>
    public bool ScrollByKey(Keys key)
    {
        switch (key)
        {
            case Keys.PageDown:
                Scroll.PageBy(1);

                return true;
            case Keys.PageUp:
                Scroll.PageBy(-1);

                return true;
            case Keys.Home:
                Scroll.ScrollToStart();

                return true;
            case Keys.End:
                Scroll.ScrollToEnd();

                return true;
            default:
                return false;
        }
    }

    /// <summary>The pixel distance that the text is moved up.</summary>
    public int ScrollY => Math.Min(Scroll.Offset * SCROLL_STEP, MaxScroll);

    private int MaxScroll => Math.Max(0, Block.ContentHeight - Block.Height);

    private void OnLaidOut()
    {
        SyncScroll();
        LaidOut?.Invoke();
    }

    //the model counts steps: the extent is the view and the steps past it, so the last offset shows the end of the text,
    //and the text scrolls only when it is taller than the view. Each change of the range comes through a new layout
    private void SyncScroll()
    {
        var viewportSteps = Math.Max(1, Block.Height / SCROLL_STEP);
        var maxSteps = (MaxScroll + SCROLL_STEP - 1) / SCROLL_STEP;

        Scroll.SetMetrics(viewportSteps + maxSteps, viewportSteps);
        Scrollbar.Visible = Scroll.CanScroll;
        Block.ScrollY = ScrollY;
    }

    //the wheel stops here also when the text fits: at the root it would scroll the chat box under the view
    public override void OnMouseScroll(MouseScrollEvent e)
    {
        if (MaxScroll > 0)
            Scroll.WheelBy(e.Delta);

        e.Handled = true;
    }
}
