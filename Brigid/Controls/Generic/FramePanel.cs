#region
using Brigid.Controls.Components;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     A primitive framed box: the <see cref="DialogPalette" /> frame fill and border, or the theme's
///     <see cref="ThemeRoles.FramePanel" /> art when the panel is themed. A subclass draws another part through
///     <see cref="FrameRole" />, for example <see cref="ThemeRoles.FramePopup" />. Content goes in with <c>AddChild</c>.
///     <see cref="CenteredModalPanel" />, the menu alerts and the Story view are framed with it.
/// </summary>
public class FramePanel : UIPanel
{
    //the space between the border art and the content
    private const int FRAME_GAP = 3;

    //the flat frame is a 1 px border
    private const int FLAT_BORDER = 1;

    /// <summary>
    ///     The theme part of the frame: <see cref="ThemeRoles.FramePanel" />. A small floating frame, for example a
    ///     <see cref="PopupMenu" />, uses <see cref="ThemeRoles.FramePopup" />. With no part, the panel draws the flat frame.
    ///     An override returns a constant: <see cref="GrowAroundContent" /> can read it in the base constructor, before
    ///     the fields of the subclass are set.
    /// </summary>
    protected virtual string FrameRole => ThemeRoles.FramePanel;

    /// <summary>
    ///     The width of the frame border: 1 px for the flat frame, or the slice of the <see cref="FrameRole" /> art when the
    ///     panel is themed. The icy-steel frame, for example, has an 11 px border with its corner rivets.
    /// </summary>
    public int FrameBorder => TryGetThemeBorder(FrameRole, out var border) ? Math.Max(FLAT_BORDER, border) : FLAT_BORDER;

    /// <summary>
    ///     The distance from the panel edge to its content: <paramref name="padding" /> for the flat frame, or more when the
    ///     themed border art is wider, so the content keeps clear of it. It is the value now; a layout takes it through
    ///     <see cref="TakeInset" /> and then uses <see cref="LaidOutInset" />.
    /// </summary>
    public int InsetFor(int padding) => ComputeInset(padding, FrameBorder);

    /// <summary>The inset rule: the padding, or the border width and a small gap when the border is wider.</summary>
    internal static int ComputeInset(int padding, int border) => Math.Max(padding, border + FRAME_GAP);

    public FramePanel()
    {
        BackgroundColor = DialogPalette.FrameFill;
        BorderColor = DialogPalette.FrameBorder;
    }

    /// <summary>
    ///     For a panel that places its content <paramref name="padding" /> in from its edge, as the flat frame needs: when the
    ///     themed frame needs a wider inset, grows the panel by the difference on each side and moves every child in by it,
    ///     so the content keeps its size and clears the frame art. Call it once, in the constructor, after
    ///     <see cref="UIElement.UseTheme" /> is set: after the children are added, or before a layout that starts from
    ///     <see cref="LaidOutInset" />, as <see cref="CenteredModalPanel" /> does. The panel adds
    ///     <see cref="ContentOffset" /> to the positions that it draws itself. From then on the panel follows its frame: when
    ///     the theme changes, or a frame part reads late (BRIG-227), its next update moves the content again (BRIG-226).
    /// </summary>
    protected void GrowAroundContent(int padding)
    {
        if (LaidOutFor is not null)
            throw new InvalidOperationException("GrowAroundContent runs once, in the constructor.");

        GrowsWithFrame = true;
        LaidOutFor = (padding, padding);
        MoveContentToFrame();
    }

    /// <summary>
    ///     Lays the panel out again when its frame needs another inset (<see cref="NeedsNewInset" />). A panel of
    ///     <see cref="GrowAroundContent" /> grows or shrinks around its centre, and its children keep their size and state.
    ///     An update of a visible panel calls it, and a panel can call it before it shows.
    /// </summary>
    protected void FitFrame()
    {
        if (!NeedsNewInset)
            return;

        if (GrowsWithFrame)
            MoveContentToFrame();

        OnFrameFitted();
    }

    /// <summary>
    ///     The frame needs another inset. A panel of <see cref="GrowAroundContent" /> has its new size and places the parts
    ///     that follow its edge here, for example a bar at its right; a panel that lays itself out from
    ///     <see cref="TakeInset" /> does so again here, or at its next layout.
    /// </summary>
    protected virtual void OnFrameFitted() { }

    private void MoveContentToFrame()
    {
        var (padding, inset) = LaidOutFor!.Value;
        var distance = TakeInset(padding) - inset;

        Width += 2 * distance;
        Height += 2 * distance;
        X -= distance;
        Y -= distance;

        foreach (var child in Children)
        {
            child.X += distance;
            child.Y += distance;
        }
    }

    public override void Update(GameTime gameTime)
    {
        if (Visible)
            FitFrame();

        base.Update(gameTime);
    }

    /// <summary>
    ///     The <see cref="InsetFor" /> of <paramref name="padding" /> for a layout that starts now. The panel keeps it: it draws
    ///     the flat frame while its part needs a wider inset than this layout has (<see cref="DrawsThemeFrame" />). A layout
    ///     takes the inset one time, and the draw and the hit test of the panel use <see cref="LaidOutInset" />.
    /// </summary>
    internal int TakeInset(int padding)
    {
        var inset = InsetFor(padding);
        LaidOutFor = (padding, inset);

        return inset;
    }

    /// <summary>The inset of the last <see cref="TakeInset" />, or 0 before it.</summary>
    protected int LaidOutInset => LaidOutFor?.Inset ?? 0;

    /// <summary>How far the frame moved the content in from the place that the flat frame gives it.</summary>
    protected int ContentOffset => LaidOutFor is { } laidOut ? laidOut.Inset - laidOut.Padding : 0;

    /// <summary>
    ///     True when the frame needs another inset than the last layout took: the theme changed, or a frame part read late
    ///     (BRIG-227).
    /// </summary>
    protected bool NeedsNewInset => LaidOutFor is { } laidOut && (InsetFor(laidOut.Padding) != laidOut.Inset);

    //the padding and the inset of the last TakeInset, or null for a panel that does not use it
    private (int Padding, int Inset)? LaidOutFor;

    //true for a panel of GrowAroundContent
    private bool GrowsWithFrame;

    /// <summary>
    ///     True when the frame draws its theme part. A panel whose layout took its inset (<see cref="TakeInset" />,
    ///     <see cref="GrowAroundContent" />) keeps its flat look while the themed frame needs a wider inset than that layout
    ///     has: a frame part that reads after a read that could not reach its pack (BRIG-227) would draw its border art over
    ///     the content. The panel takes the part at its next layout. Internal for the tests.
    /// </summary>
    internal bool DrawsThemeFrame => LaidOutFor is not { } laidOut || (InsetFor(laidOut.Padding) <= laidOut.Inset);

    //the flat border is part of the look
    protected internal override Color? DrawnBorderColor => BorderColor is null ? null : ThemeColor(ThemeRoles.Border);

    protected override void DrawChrome(SpriteBatch spriteBatch, Rectangle bounds)
    {
        if (DrawsThemeFrame && TryDrawThemePart(spriteBatch, FrameRole, bounds))
            return;

        base.DrawChrome(spriteBatch, bounds);
    }
}
