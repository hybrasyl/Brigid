#region
using Brigid.Controls.Components;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.Scrolling;

/// <summary>
///     A scrollable block of read-only but selectable wrapped text: a <see cref="ScrollView" /> owning a
///     word-wrapped <see cref="UILabel" /> bound through a <see cref="LabelScrollSource" />. The shape every
///     from-scratch "body text" surface needs (a board post, an ability description), packaged so a consumer can't
///     forget the <c>Sync</c>/<c>ScrollToStart</c> pair on a fresh bind or the key forwarding a selectable label
///     needs when it sits under a modal that swallows keys.
/// </summary>
public sealed class SelectableTextView : UIPanel
{
    private readonly ScrollView Scroll;
    private readonly UILabel Label;

    public SelectableTextView(Rectangle bounds)
    {
        X = bounds.X;
        Y = bounds.Y;
        Width = bounds.Width;
        Height = bounds.Height;

        Scroll = new ScrollView
        {
            Name = "scroll",
            X = 0,
            Y = 0,
            Width = bounds.Width,
            Height = bounds.Height
        };

        Label = new UILabel
        {
            Name = "text",
            X = 0,
            Y = 0,
            Width = Scroll.ContentWidth,
            Height = Scroll.ContentHeight,
            PaddingLeft = 0,
            PaddingRight = 2,
            PaddingTop = 0,
            VerticalAlignment = VerticalAlignment.Top,
            WordWrap = true,
            ForegroundColor = TextColors.Default,
            IsSelectable = true
        };

        Scroll.AddChild(Label);
        Scroll.SetSource(new LabelScrollSource(Label));
        AddChild(Scroll);
    }

    /// <summary>
    ///     Repositions and resizes the view, propagating the new size to the scroll host and the wrapped label.
    ///     For a host whose rows above this one collapse when empty, so the text block takes whatever is left.
    /// </summary>
    public override void SetBounds(Rectangle bounds)
    {
        base.SetBounds(bounds);

        Scroll.Width = bounds.Width;
        Scroll.Height = bounds.Height;
        Label.Width = Scroll.ContentWidth;
        Label.Height = Scroll.ContentHeight;

        //the text wraps again at the new width; the same width changes nothing
        Label.Text = Label.Text;
        Scroll.Sync();
    }

    /// <summary>The text that shows.</summary>
    public string Text => Label.Text;

    /// <summary>The area of the text, in the coordinates of the parent: the view with no scroll bar.</summary>
    public Rectangle TextBounds => new(X, Y, Scroll.ContentWidth, Height);

    /// <summary>Keeps the text <paramref name="inset" /> pixels inside each edge of <see cref="TextBounds" />: a view in a slot.</summary>
    public void SetTextInset(int inset)
    {
        Label.PaddingLeft = inset;
        Label.PaddingRight = inset;
        Label.PaddingTop = inset;
        Label.PaddingBottom = inset;
        Label.Text = Label.Text;
        Scroll.Sync();
    }

    /// <summary>
    ///     Replaces the text, re-derives the scroll metrics, and returns to the top. With a <paramref name="role" />, the text
    ///     draws in the theme colour of that role from now on.
    /// </summary>
    public void SetText(string text, string? role = null)
    {
        Label.Text = text;

        if (role is not null)
            Label.SetForegroundRole(role);

        Scroll.Sync();
        Scroll.ScrollToStart();
    }

    /// <summary>
    ///     Routes a key to the label so Ctrl+C / select-all / caret navigation work. A host modal is the top
    ///     control, so keyboard events stop there instead of descending — it forwards them here.
    /// </summary>
    public void ForwardKey(KeyDownEvent e) => Label.OnKeyDown(e);

    /// <summary>Raised on each left press in the text. See <see cref="UILabel.SelectionPressed" />.</summary>
    public event Action? SelectionPressed
    {
        add => Label.SelectionPressed += value;
        remove => Label.SelectionPressed -= value;
    }

    /// <summary>Drops the selection, leaving the text and the scroll position unchanged.</summary>
    public void ClearSelection() => Label.ClearSelection();
}
