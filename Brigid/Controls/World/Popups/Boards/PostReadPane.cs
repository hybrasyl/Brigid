#region
using Brigid.Controls.Components;
using Brigid.Controls.Scrolling;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.World.Popups.Boards;

/// <summary>
///     The read view for one post — the single pane replacing both <c>ArticleReadControl</c> (<c>_narti</c>) and
///     <c>MailReadControl</c> (<c>_nmailr</c>), which differed only by a Reply button the modal now owns. A header
///     line (author · date · subject) over a scrollable body. The subject and the body are both selectable.
///     <para>
///         With slots (the Mail window of the new HUD), the author, the date, the subject and the body each show in an input
///         slot, as the fields of the reply form do. The date takes a wider slot than the author, because it will also show
///         the deoch and the sun or the moon.
///     </para>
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

    //with slots: the widths of the author and the date slots, the space between the slots, and the text inset in a slot
    internal const int SLOT_AUTHOR_W = 128;
    internal const int SLOT_DATE_W = 96;
    internal const int SLOT_GAP = 4;
    internal const int SLOT_INSET = 3;

    private readonly UILabel AuthorLabel;
    private readonly UILabel DateLabel;
    private readonly UILabel SubjectLabel;
    private readonly SelectableTextView Body;
    private readonly bool Slots;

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

    public PostReadPane(Rectangle pane, bool slots = false)
    {
        Slots = slots;
        AuthorLabel = AddHeader("author", 0, slots ? SLOT_AUTHOR_W : AUTHOR_W, ThemeRoles.TextTitle, DialogPalette.Title);
        DateLabel = AddHeader("date", DateX, slots ? SLOT_DATE_W : DATE_W, ThemeRoles.TextTitle, DialogPalette.Title);
        SubjectLabel = AddHeader("subject", SubjectX, 0, ThemeRoles.Text, LegendColors.White);

        if (slots)
            DateLabel.HorizontalAlignment = HorizontalAlignment.Center;

        SubjectLabel.IsSelectable = true;
        SubjectLabel.IsHitTestVisible = true;
        SubjectLabel.SelectionPressed += OnSubjectPressed;

        Body = new SelectableTextView(BodyIn(pane.Width, pane.Height)) { Name = "body" };
        Body.SelectionPressed += OnBodyPressed;

        if (slots)
            Body.SetTextInset(SLOT_INSET);

        AddChild(Body);

        SetBounds(pane);
    }

    /// <summary>Places the pane; the subject and the body take the width, and the body the height under the header.</summary>
    public override void SetBounds(Rectangle bounds)
    {
        base.SetBounds(bounds);
        SubjectLabel.Width = Math.Max(0, bounds.Width - SubjectX);
        Body.SetBounds(BodyIn(bounds.Width, bounds.Height));
    }

    private int DateX => Slots ? SLOT_AUTHOR_W + SLOT_GAP : DATE_X;

    private int SubjectX => Slots ? DateX + SLOT_DATE_W + SLOT_GAP : SUBJECT_X;

    /// <summary>The slots that show, in this pane: the author, the date, the subject and the body (beside its bar). None without slots.</summary>
    internal IEnumerable<Rectangle> SlotsShown
        => Slots ? [AuthorLabel.Bounds, DateLabel.Bounds, SubjectLabel.Bounds, Body.TextBounds] : [];

    public override void Draw(SpriteBatch spriteBatch)
    {
        if (!Visible)
            return;

        //the slots draw behind the text, before base.Draw, which would refresh the clip only after them
        UpdateClipRect();

        foreach (var slot in SlotsShown)
            DrawSlotBox(spriteBatch, slot with { X = ScreenX + slot.X, Y = ScreenY + slot.Y }, ThemeRoles.InputSlot);

        base.Draw(spriteBatch);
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

    private UILabel AddHeader(string name, int x, int width, string role, Color fallback)
    {
        var label = new UILabel
        {
            Name = name,
            X = x,
            Y = 0,
            Width = width,
            Height = HEADER_H,
            PaddingLeft = Slots ? SLOT_INSET : 0,
            PaddingRight = Slots ? SLOT_INSET : 0,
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
