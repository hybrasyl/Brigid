#region
using Brigid.Controls.Components;
using Brigid.Controls.Scrolling;
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     A primitive, asset-free drop-down list: a box that shows the selected entry, and a list of the entries that opens
///     below it. A click on the box opens or closes the list. A click on an entry selects it and closes the list. The list
///     also closes when the mouse leaves the control, when the control is disabled or hidden, when the host calls
///     <see cref="Close" />, and on Escape: while the list is open, the control is on the control stack, as
///     <see cref="PopupMenu" /> is, so it gets Escape before its host (BRIG-135). The other keys go on to the host. A
///     focused text box in the host keeps its focus while the list is open, so the player can still type in it; a text
///     box lets Escape through, so the list still closes on Escape.
///     <para>
///         While the list is open, the control is taller, so the list can cover the rows below it. Give the control a
///         <see cref="UIElement.ZIndex" /> above the siblings that the open list covers, so the list draws above them and
///         gets their clicks. The parent must be tall enough to hold the open list, because the list is clipped to the
///         parent.
///     </para>
///     <para>
///         The box uses the theme's button parts and the list uses <see cref="ThemeRoles.DropDownList" />. With no theme
///         part, each has the flat <see cref="DialogPalette" /> look. The text and the arrow keep clear of the border art
///         of a sliced part.
///     </para>
///     <para>
///         A host with little space below the box sets <see cref="MaxVisibleRows" />. A longer list then shows that many
///         rows, scrolls with the wheel, opens with the selected entry in view, and shows a thin bar at its right.
///     </para>
///     <para>
///         An entry can be disabled with <see cref="SetEntryEnabled" />. A disabled entry shows in the list in the
///         disabled text colour and in italics, does not highlight under the mouse, and the player cannot select it. A
///         click on it leaves the list open.
///     </para>
/// </summary>
public sealed class DropDown : UIPanel
{
    private const int TEXT_INSET = 4;
    private const int ARROW_W = 7;

    //the space between the edge of a row and its icon
    private const int ICON_INSET = 2;

    //the width of the bar of a list that scrolls, inside the list border
    private const int SCROLL_BAR_W = 3;

    private string[] Items;
    private bool[] DisabledItems;
    private readonly int RowHeight;
    private readonly ScrollModel ListScroll = new();

    private bool BoxHovered;
    private int HoveredRow = -1;

    /// <summary>Raised when the player selects an entry, with its index. Not raised by <see cref="SetSelected" />.</summary>
    public event Action<int>? SelectionChanged;

    /// <summary>Raised when the list opens or closes, after <see cref="UIElement.Height" /> changes.</summary>
    public event Action? OpenChanged;

    /// <summary>The selected entry index, or -1 when there are no entries.</summary>
    public int SelectedIndex { get; private set; }

    /// <summary>The text of the selected entry, or an empty string when there are no entries.</summary>
    public string SelectedText => SelectedIndex >= 0 ? Items[SelectedIndex] : string.Empty;

    /// <summary>True while the list is open.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>The entries, in order.</summary>
    public IReadOnlyList<string> Entries => Items;

    /// <summary>
    ///     The most list rows that the open list shows, at least 1. A longer list scrolls. The default shows every entry.
    ///     A change applies at the next open.
    /// </summary>
    public int MaxVisibleRows { get; set; } = int.MaxValue;

    /// <summary>The index of the first entry that the open list shows. Internal for the tests.</summary>
    internal int FirstVisibleRow => ListScroll.Offset;

    //the rows that the open list shows
    private int VisibleRows => Math.Clamp(Items.Length, 1, Math.Max(1, MaxVisibleRows));

    /// <summary>
    ///     An icon role for each entry (<see cref="IconArt" />), drawn at the left of its text in the box and the list, or
    ///     null for text only. An entry with a null role has no icon.
    /// </summary>
    public IReadOnlyList<string?>? IconRoles { get; set; }

    /// <param name="items">The entries, in order. The first entry is selected.</param>
    /// <param name="width">Width of the box and of the list.</param>
    /// <param name="rowHeight">Height of the box and of each list row. Must be more than 0.</param>
    public DropDown(IReadOnlyList<string> items, int width, int rowHeight)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rowHeight);

        Items = [.. items];
        DisabledItems = new bool[Items.Length];
        RowHeight = rowHeight;
        Width = width;
        Height = rowHeight;
        SelectedIndex = Items.Length > 0 ? 0 : -1;
    }

    /// <summary>
    ///     Replaces the entries: the list closes, every entry is enabled, and the first one is selected. Raises no
    ///     <see cref="SelectionChanged" />.
    /// </summary>
    public void SetItems(IReadOnlyList<string> items)
    {
        Close();
        Items = [.. items];
        DisabledItems = new bool[Items.Length];
        SelectedIndex = Items.Length > 0 ? 0 : -1;
    }

    /// <summary>
    ///     Moves the selection without raising <see cref="SelectionChanged" />. An index out of range is ignored. The host can
    ///     select a disabled entry, for example a value that the server set; only the player cannot.
    /// </summary>
    public void SetSelected(int index)
    {
        if ((index >= 0) && (index < Items.Length))
            SelectedIndex = index;
    }

    /// <summary>Enables or disables the entry at <paramref name="index" />. An index out of range is ignored.</summary>
    public void SetEntryEnabled(int index, bool enabled)
    {
        if ((index >= 0) && (index < Items.Length))
            DisabledItems[index] = !enabled;
    }

    /// <summary>False when the entry at <paramref name="index" /> is disabled or out of range.</summary>
    public bool IsEntryEnabled(int index) => (index >= 0) && (index < Items.Length) && !DisabledItems[index];

    /// <summary>Opens the list. A control that has no entries or is disabled does not open.</summary>
    public void Open()
    {
        if (IsOpen || (Items.Length == 0) || !Enabled)
            return;

        IsOpen = true;
        HoveredRow = -1;
        ListScroll.SetMetrics(Items.Length, VisibleRows);
        ListScroll.ScrollTo(SelectedIndex - VisibleRows + 1);
        Height = RowHeight * (VisibleRows + 1);
        InputDispatcher.Instance?.PushControl(this, keepTextFocus: true);
        OpenChanged?.Invoke();
    }

    /// <summary>Closes the list. Does nothing when it is closed.</summary>
    public void Close()
    {
        if (!IsOpen)
            return;

        IsOpen = false;
        HoveredRow = -1;
        Height = RowHeight;
        InputDispatcher.Instance?.RemoveControl(this);
        OpenChanged?.Invoke();
    }

    //Escape closes the open list and goes no further; the other keys go on to the host
    public override void OnKeyDown(KeyDownEvent e)
    {
        if (IsOpen && (e.Key == Keys.Escape))
        {
            Close();
            e.Handled = true;

            return;
        }

        base.OnKeyDown(e);
    }

    public override void ResetInteractionState()
    {
        BoxHovered = false;
        Close();
    }

    public override void Update(GameTime gameTime)
    {
        if (IsOpen && !Enabled)
            Close();

        base.Update(gameTime);
    }

    protected override void DrawChrome(SpriteBatch spriteBatch, Rectangle bounds)
    {
        DrawBox(spriteBatch, new Rectangle(bounds.X, bounds.Y, bounds.Width, RowHeight));

        if (IsOpen)
            DrawList(spriteBatch, new Rectangle(bounds.X, bounds.Y + RowHeight, bounds.Width, RowHeight * VisibleRows));
    }

    private void DrawBox(SpriteBatch spriteBatch, Rectangle box)
    {
        var state = ButtonFaceStates.Of(Enabled, IsOpen, BoxHovered);

        if (!TryDrawThemePart(spriteBatch, state.PartRole, box, ThemeRoles.ButtonNormal))
        {
            DrawRectClipped(spriteBatch, box, DialogPalette.ButtonFill(Enabled && IsOpen, Enabled && BoxHovered));
            DrawBorderClipped(
                spriteBatch,
                box,
                Enabled ? ThemeColor(ThemeRoles.Border) : ThemeColor(ThemeRoles.Divider));
        }

        var role = Enabled ? ThemeRoles.Text : ThemeRoles.TextDisabled;
        var textColor = ThemeColor(ButtonLook.TextRole(this, state, role), DialogPalette.ForRole(role));
        var inset = ContentInset(ThemeRoles.ButtonNormal);
        var press = ButtonLook.PressOffset(this, state);
        box.Offset(press, press);
        DrawRow(spriteBatch, box, SelectedText, IconOf(SelectedIndex), textColor, inset, FontStyle.Regular, state);
        DrawArrow(spriteBatch, box, textColor, inset);
    }

    private void DrawList(SpriteBatch spriteBatch, Rectangle list)
    {
        if (!TryDrawThemePart(spriteBatch, ThemeRoles.DropDownList, list))
        {
            DrawRectClipped(spriteBatch, list, DialogPalette.FrameFill);
            DrawBorderClipped(spriteBatch, list, ThemeColor(ThemeRoles.Border));
        }

        var inset = ContentInset(ThemeRoles.DropDownList);
        var track = ScrollTrack(list, inset);

        //the rows end before the scroll bar, so a row highlight does not cover it
        var rowWidth = RowWidth(list, track, ListScroll.CanScroll);

        for (var shown = 0; shown < VisibleRows; shown++)
        {
            var i = ListScroll.Offset + shown;
            var row = new Rectangle(list.X, list.Y + shown * RowHeight, rowWidth, RowHeight);
            var selected = i == SelectedIndex;

            if (i == HoveredRow)
                DrawRectClipped(spriteBatch, Inner(row), ThemeColor(ThemeRoles.RowHover));
            else if (selected)
                DrawRectClipped(spriteBatch, Inner(row), ThemeColor(ThemeRoles.RowSelected));

            if (DisabledItems[i])
            {
                DrawRow(spriteBatch, row, Items[i], IconOf(i), ThemeColor(ThemeRoles.TextDisabled), inset, FontStyle.Italic);

                continue;
            }

            var color = selected
                ? ThemeColor(ThemeRoles.TextSelected)
                : ThemeColor(ThemeRoles.Text);

            DrawRow(spriteBatch, row, Items[i], IconOf(i), color, inset, FontStyle.Regular);
        }

        if (ListScroll.CanScroll)
            DrawScrollBar(spriteBatch, track);
    }

    /// <summary>The track of the scroll bar of an open list, inside its right inset. Internal for the tests.</summary>
    internal static Rectangle ScrollTrack(Rectangle list, int inset)
        => new(list.Right - inset + 1 - SCROLL_BAR_W, list.Y + 1, SCROLL_BAR_W, list.Height - 2);

    /// <summary>The width of the rows of an open list: the full width, or up to 1 px before the scroll bar. Internal for the tests.</summary>
    internal static int RowWidth(Rectangle list, Rectangle track, bool scrolls) => scrolls ? track.X - 1 - list.X : list.Width;

    //the thumb of a list that scrolls: its length and place show the part of the list that shows
    private void DrawScrollBar(SpriteBatch spriteBatch, Rectangle track)
    {
        var thumbHeight = Math.Max(RowHeight / 2, track.Height * ListScroll.Viewport / ListScroll.Extent);
        var thumbY = track.Y + (track.Height - thumbHeight) * ListScroll.Offset / Math.Max(1, ListScroll.Max);
        DrawRectClipped(spriteBatch, new Rectangle(track.X, thumbY, track.Width, thumbHeight), ThemeColor(ThemeRoles.Border));
    }

    //a row highlight keeps clear of the 1 px border
    private static Rectangle Inner(Rectangle row) => new(row.X + 1, row.Y, row.Width - 2, row.Height);

    //the text and the arrow keep clear of the border art of a sliced theme part
    private int ContentInset(string role) => TryGetThemeBorder(role, out var border) ? Math.Max(TEXT_INSET, border) : TEXT_INSET;

    private string? IconOf(int index) => (IconRoles is { } roles) && (index >= 0) && (index < roles.Count) ? roles[index] : null;

    //an entry with an icon draws it in a square at the left, 2 px inside the row, and its text after it
    private void DrawRow(SpriteBatch spriteBatch, Rectangle row, string text, string? iconRole, Color color, int inset, FontStyle style, ButtonFaceState? onButton = null)
    {
        var textX = row.X + inset;

        if (iconRole is not null)
        {
            var size = Math.Max(0, row.Height - 2 * ICON_INSET);
            var icon = new Rectangle(textX, row.Y + ICON_INSET, size, size);

            //the box moved with its press already
            if (onButton is { } state)
                IconArt.TryDraw(spriteBatch, iconRole, icon, ClipRect, ButtonLook.PaintOf(this, iconRole, state));
            else
                IconArt.TryDraw(spriteBatch, iconRole, icon, ClipRect);

            textX += size + TEXT_INSET;
        }

        var position = new Vector2(textX, row.Y + (row.Height - TextRenderer.CHAR_HEIGHT) / 2);

        if (onButton is { } face && ButtonLook.TextEdge(this, face, null) is { } edge)
            TextRenderer.DrawInsetEdge(spriteBatch, position, text, edge, ClipRect, false, 1f, 0f, FontEngine.Instance.UiSize, style);

        FontEngine.Instance.DrawLine(
            spriteBatch,
            text,
            position,
            color,
            ClipRect,
            style: style);
    }

    //a small down-pointing triangle at the right of the box, drawn as rows of pixels so it needs no glyph
    private void DrawArrow(SpriteBatch spriteBatch, Rectangle box, Color color, int inset)
        => DrawArrowClipped(
            spriteBatch,
            new Rectangle(box.Right - inset - ARROW_W, box.Y, ARROW_W, box.Height),
            ArrowDirection.Down,
            ARROW_W,
            color);

    //the entry under a point of the open list, or -1 for the box or outside the list
    private int RowAt(int screenY)
    {
        var shown = (screenY - ScreenY) / RowHeight - 1;

        return (shown >= 0) && (shown < VisibleRows) ? ListScroll.Offset + shown : -1;
    }

    public override void OnMouseMove(MouseMoveEvent e)
    {
        BoxHovered = e.ScreenY < ScreenY + RowHeight;

        var row = IsOpen ? RowAt(e.ScreenY) : -1;
        HoveredRow = IsEntryEnabled(row) ? row : -1;
    }

    //the wheel scrolls a list that is longer than its rows, and stops at the list, also at an end
    public override void OnMouseScroll(MouseScrollEvent e)
    {
        if (!IsOpen || !ListScroll.WheelNotch(e.Delta))
            return;

        e.Handled = true;
        var row = RowAt(e.ScreenY);
        HoveredRow = IsEntryEnabled(row) ? row : -1;
    }

    public override void OnMouseLeave()
    {
        BoxHovered = false;
        Close();
    }

    public override void OnMouseDown(MouseDownEvent e)
    {
        if (e.Button == MouseButton.Left)
            e.Handled = true;
    }

    public override void OnClick(ClickEvent e)
    {
        if (e.Button != MouseButton.Left)
            return;

        e.Handled = true;

        if (!Enabled)
            return;

        if (!IsOpen)
        {
            Open();

            return;
        }

        var row = RowAt(e.ScreenY);

        if ((row >= 0) && DisabledItems[row])
            return;

        Close();

        if ((row < 0) || (row == SelectedIndex))
            return;

        SelectedIndex = row;
        SelectionChanged?.Invoke(row);
    }
}
