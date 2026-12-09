#region
using Brigid.Controls.Components;
using Brigid.Controls.Scrolling;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Popups.Boards;

/// <summary>
///     The read view for one post — the single pane replacing both <c>ArticleReadControl</c> (<c>_narti</c>) and
///     <c>MailReadControl</c> (<c>_nmailr</c>), which differed only by a Reply button the modal now owns. A header
///     line (author · date · subject) over a scrollable body. The subject and the body are both selectable.
/// </summary>
internal sealed class PostReadPane : UIPanel
{
    private const int HEADER_H = 16;
    private const int HEADER_GAP = 4;
    private const int AUTHOR_W = 140;
    private const int DATE_W = 60;
    private const int COLUMN_GAP = 6;
    private const int DATE_X = AUTHOR_W + COLUMN_GAP;
    private const int SUBJECT_X = DATE_X + DATE_W + COLUMN_GAP;
    private const int BODY_TOP = HEADER_H + HEADER_GAP;

    private readonly UILabel AuthorLabel;
    private readonly UILabel DateLabel;
    private readonly UILabel SubjectLabel;
    private readonly SelectableTextView Body;

    //the subject and the body are each selectable; keys go to the one pressed last, and only that one keeps a selection
    private bool SubjectHasKeys;

    /// <summary>The post that shows, or null before the first.</summary>
    public BoardPost? Current { get; private set; }

    /// <summary>The post being read — the cursor for the modal's Prev/Next/Delete/Reply actions.</summary>
    public short CurrentPostId => Current?.PostId ?? 0;

    /// <summary>The post's author, for pre-filling a mail reply.</summary>
    public string CurrentAuthor => Current?.Author ?? string.Empty;

    /// <summary>Whether a previous (newer) post exists — gates the modal's Prev action.</summary>
    public bool EnablePrev => Current?.EnablePrev ?? false;

    public PostReadPane(Rectangle pane)
    {
        AuthorLabel = AddHeader(0, AUTHOR_W, ThemeRoles.TextTitle, DialogPalette.Title);
        DateLabel = AddHeader(DATE_X, DATE_W, ThemeRoles.TextTitle, DialogPalette.Title);
        SubjectLabel = AddHeader(SUBJECT_X, 0, ThemeRoles.Text, LegendColors.White);
        SubjectLabel.IsSelectable = true;
        SubjectLabel.IsHitTestVisible = true;
        SubjectLabel.SelectionPressed += OnSubjectPressed;

        Body = new SelectableTextView(BodyIn(pane.Width, pane.Height));
        Body.SelectionPressed += OnBodyPressed;
        AddChild(Body);

        SetBounds(pane);
    }

    /// <summary>Places the pane; the subject and the body take the width, and the body the height under the header.</summary>
    public override void SetBounds(Rectangle bounds)
    {
        base.SetBounds(bounds);
        SubjectLabel.Width = Math.Max(0, bounds.Width - SUBJECT_X);
        Body.SetBounds(BodyIn(bounds.Width, bounds.Height));
    }

    private static Rectangle BodyIn(int width, int height) => new(0, BODY_TOP, width, Math.Max(0, height - BODY_TOP));

    private void OnSubjectPressed()
    {
        SubjectHasKeys = true;
        Body.ClearSelection();
    }

    private void OnBodyPressed()
    {
        SubjectHasKeys = false;
        SubjectLabel.ClearSelection();
    }

    private UILabel AddHeader(int x, int width, string role, Color fallback)
    {
        var label = new UILabel
        {
            X = x,
            Y = 0,
            Width = width,
            Height = HEADER_H,
            PaddingLeft = 0,
            PaddingRight = 0,
            PaddingTop = 0,
            VerticalAlignment = VerticalAlignment.Center,
            ShrinkToFit = false,
            IsHitTestVisible = false
        };

        label.SetForegroundRole(role, fallback);
        AddChild(label);

        return label;
    }

    /// <summary>Populates the pane with a post and scrolls the body back to the top.</summary>
    public void SetPost(BoardPost post)
    {
        Current = post;

        SubjectHasKeys = false;
        AuthorLabel.Text = post.Author;
        DateLabel.Text = BoardText.Date(post.Month, post.Day);
        SubjectLabel.Text = post.Subject;

        Body.SetText(post.Message);

        //a label resets its selection only when its text changes; a reply often keeps the subject, and a step to it
        //must not keep the old highlight
        SubjectLabel.ClearSelection();
        Body.ClearSelection();
    }

    /// <summary>
    ///     Routes a key to the subject or the body, whichever was pressed last, so Ctrl+C / select-all / caret
    ///     navigation work. The modal is the top control, so keyboard events stop there instead of descending to the
    ///     labels.
    /// </summary>
    public void ForwardKey(KeyDownEvent e)
    {
        if (SubjectHasKeys)
            SubjectLabel.OnKeyDown(e);
        else
            Body.ForwardKey(e);
    }
}
