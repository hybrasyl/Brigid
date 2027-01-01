#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.Scrolling;

/// <summary>
///     What a windowed row slot should display: a real <see cref="VirtualRowKind.Item" />, or nothing
///     (<see cref="VirtualRowKind.Empty" />).
/// </summary>
public enum VirtualRowKind
{
    Item,
    Empty
}

/// <summary>
///     The windowed slot descriptor handed to a list's row-bind callback. <see cref="Item" />/<see cref="Index" />/
///     <see cref="Selected" /> are only meaningful when <see cref="Kind" /> is <see cref="VirtualRowKind.Item" />.
/// </summary>
public readonly struct VirtualRow<TItem>
{
    public required VirtualRowKind Kind { get; init; }
    public TItem Item { get; init; }
    public int Index { get; init; }
    public bool Selected { get; init; }
}

/// <summary>
///     A scrolling, row-pooled list: owns a fixed pool of <typeparamref name="TRow" /> controls, a
///     <see cref="ScrollModel" /> + <see cref="ScrollBarControl" />, and the wheel handling — the shared machinery the
///     board/mail/article/world-list panels each used to hand-roll. The consumer supplies a row factory and a bind
///     callback; selection + click/double-click activation are opt-in (<see cref="Selectable" />) for list panels whose
///     rows are passive labels, and left off for panels whose rows handle their own input (e.g. world-list whisper).
///     Reaching the last item (by wheel, bar, or keyboard) raises <see cref="ReachedEnd" /> — the retail-style
///     scroll-back paging hook that replaces any client-invented "Load More" affordance.
///     <para>
///         Rows are held directly (not inside a <see cref="ScrollView" />) so clicks on passive rows bubble to this
///         panel's hit-test rather than being absorbed by an intermediate container. The bar is kept always-visible
///         (rendering disabled when the content fits), matching the legacy list panels — no auto-hide.
///     </para>
///     <para>
///         <see cref="SetBounds" /> resizes the list in place: a new height adds or removes pooled rows, and a new width
///         makes the rows again at the new content width. The items, the scroll offset and the selection stay.
///     </para>
/// </summary>
public sealed class VirtualizedListView<TItem, TRow> : UIPanel
    where TRow : UIElement
{
    private readonly ScrollBarControl Bar;
    private readonly ScrollBarBinder Binder;
    private readonly Action<TRow, VirtualRow<TItem>> BindRow;
    private readonly ScrollModel Model = new();
    private readonly Func<int, int, TRow> RowFactory;
    private readonly int RowHeight;
    private readonly int RowInsetRight;
    private readonly int RowInsetX;
    private readonly List<TRow> Rows = [];

    //the entry that each row shows on the screen (index -1 for an empty row), from the last bind. A row that shows another
    //entry marks itself rebound; the other rows keep their clicks
    private readonly List<(int Index, TItem? Item)> Shown = [];

    private bool Dirty;
    private IReadOnlyList<TItem> Items = [];

    /// <summary>
    ///     Optional predicate gating click/double-click selection — returns false to suppress it (e.g. while the host
    ///     panel is mid-slide). Wheel is never gated. When unset, selection is always live.
    /// </summary>
    public Func<bool>? InteractionGate { get; init; }

    /// <summary>Content width available to a row — list width minus the bar strip and any insets.</summary>
    public int ContentWidth { get; private set; }

    /// <summary>Rows that fit in the viewport — the pool size.</summary>
    public int VisibleRows => Rows.Count;

    /// <summary>When true, the list tracks selection and raises the click/activate events on passive rows.</summary>
    public bool Selectable { get; init; }

    public int SelectedIndex { get; private set; } = -1;

    public int ItemCount => Items.Count;

    public event ListRowHandler? SelectionChanged;
    public event ListRowHandler? ItemActivated;

    /// <summary>
    ///     Raised whenever the scroll position reaches the last item (the content is scrolled to the bottom). Boards/mail
    ///     use this to request the next older page, mirroring retail's continuous scroll-back paging. Not raised when the
    ///     content fits (nothing to scroll) or on a no-op scroll at the bottom — a consumer re-arms it by growing the item
    ///     list, which moves the bottom past the current offset.
    /// </summary>
    public event Action? ReachedEnd;

    /// <param name="bounds">List bounds within the parent, including the bar strip.</param>
    /// <param name="rowFactory">Builds one pooled row, given the content width it should size to and its pool index (for
    ///     naming — <c>Name</c> is init-only so a row can only be named in its factory initializer).</param>
    /// <param name="bindRow">Configures a pooled row for a windowed slot (text/colour/visibility live here).</param>
    /// <param name="rowInsetX">Left inset for rows inside the content area.</param>
    /// <param name="rowInsetRight">Extra right inset between the rows and the bar.</param>
    public VirtualizedListView(
        Rectangle bounds,
        int rowHeight,
        Func<int, int, TRow> rowFactory,
        Action<TRow, VirtualRow<TItem>> bindRow,
        int rowInsetX = 0,
        int rowInsetRight = 0)
    {
        RowHeight = rowHeight;
        RowFactory = rowFactory;
        BindRow = bindRow;
        RowInsetX = rowInsetX;
        RowInsetRight = rowInsetRight;

        Bar = new ScrollBarControl
        {
            Name = "scrollbar",
            ZIndex = int.MaxValue
        };

        Binder = new ScrollBarBinder(Model, Bar);

        Model.Changed += _ =>
        {
            Dirty = true;
            MarkMovedRows();

            if ((Model.Max > 0) && (Model.Offset >= Model.Max))
                ReachedEnd?.Invoke();
        };

        AddChild(Bar);
        SetBounds(bounds);
    }

    /// <summary>
    ///     Moves and resizes the list. A new height adds or removes pooled rows; a new width makes every row again at the
    ///     new <see cref="ContentWidth" />. The items, the scroll offset (clamped to the new range) and the selection stay.
    /// </summary>
    public override void SetBounds(Rectangle bounds)
    {
        var widthChanged = (bounds.Width != Width) || (Rows.Count == 0);
        base.SetBounds(bounds);

        Bar.X = bounds.Width - ScrollBarControl.DEFAULT_WIDTH;
        Bar.Y = 0;
        Bar.Height = bounds.Height;
        ContentWidth = Math.Max(0, bounds.Width - ScrollBarControl.DEFAULT_WIDTH - RowInsetX - RowInsetRight);

        var count = RowHeight > 0 ? Math.Max(0, bounds.Height / RowHeight) : 0;

        if (widthChanged)
            TrimRows(0);
        else
            TrimRows(count);

        for (var i = Rows.Count; i < count; i++)
        {
            var row = RowFactory(ContentWidth, i);
            row.X = RowInsetX;
            row.Y = i * RowHeight;
            Rows.Add(row);
            AddChild(row);
        }

        SyncMetrics();
    }

    private void TrimRows(int count)
    {
        for (var i = Rows.Count - 1; i >= count; i--)
        {
            RemoveChild(Rows[i]);
            Rows.RemoveAt(i);
        }

        if (Shown.Count > count)
            Shown.RemoveRange(count, Shown.Count - count);
    }

    /// <summary>
    ///     Replaces the backing items, re-derives scroll metrics, and (by default) resets the scroll position to the
    ///     top. Selection is left untouched — callers reset it explicitly when the semantics call for it. A reset says that
    ///     this is new content, so a click or a double click that started on the last content picks nothing, also on a row
    ///     with an equal item (the "Yes" of the next question).
    /// </summary>
    public void SetItems(IReadOnlyList<TItem> items, bool resetScroll = true)
    {
        Items = items;

        if (resetScroll)
        {
            Model.ScrollToStart();
            MarkRebound();
        }

        SyncMetrics();
    }

    /// <summary>
    ///     Re-derives scroll metrics and repaints after an in-place edit that kept the same items reference (e.g. a
    ///     removed or appended entry, or a page appended).
    /// </summary>
    public void Refresh() => SyncMetrics();

    /// <summary>Sets the selected item index (clamped to a valid item, or cleared to -1).</summary>
    public void SetSelectedIndex(int index)
    {
        SelectedIndex = (index >= 0) && (index < Items.Count) ? index : -1;
        Dirty = true;
    }

    /// <summary>
    ///     Keyboard row navigation: moves the selection by <paramref name="delta" /> rows (from either end when
    ///     nothing is selected), keeps it on screen, and raises <see cref="SelectionChanged" />. Unlike
    ///     <see cref="SetSelectedIndex" /> — which is a silent programmatic set — this is a user action, so it
    ///     notifies. Driving the selection to the last row scrolls to the bottom, which re-arms
    ///     <see cref="ReachedEnd" />, so arrow keys and the wheel share one paging trigger.
    /// </summary>
    public void MoveSelection(int delta)
    {
        if (Items.Count == 0)
            return;

        var next = SelectedIndex < 0
            ? delta > 0 ? 0 : Items.Count - 1
            : Math.Clamp(SelectedIndex + delta, 0, Items.Count - 1);

        SetSelectedIndex(next);
        EnsureVisible(next);
        SelectionChanged?.Invoke(next);
    }

    /// <summary>Scrolls to an absolute item offset (used e.g. to centre the local player in the world list).</summary>
    public void ScrollTo(int offset) => Model.ScrollTo(offset);

    /// <summary>
    ///     Scrolls one page down (1) or up (-1): the rows that show, less one, so a page overlaps the last by a row. Returns
    ///     false when the list did not move (it is at that end).
    /// </summary>
    public bool PageBy(int direction) => Model.PageBy(direction);

    /// <summary>
    ///     Scrolls the minimum amount needed to bring <paramref name="index" /> into the visible window. Driving the
    ///     selection to the last item scrolls to the bottom, which raises <see cref="ReachedEnd" /> — so keyboard
    ///     navigation and the mouse wheel share one paging trigger.
    /// </summary>
    public void EnsureVisible(int index)
    {
        if ((index < 0) || (index >= Items.Count))
            return;

        if (index < Model.Offset)
            Model.ScrollTo(index);
        else if (index >= Model.Offset + Rows.Count)
            Model.ScrollTo(index - Rows.Count + 1);
    }

    private void SyncMetrics()
    {
        Model.SetMetrics(Items.Count, Rows.Count); //fires MetricsChanged → the binder refreshes the bar
        Dirty = true;
        MarkMovedRows();
    }

    //marks each row whose entry is not the one that it shows. The rows bind at the next draw, so a change marks now (a click
    //in the same frame is on the new entry already), and the bind marks again (a press before the draw was on the old entry,
    //which the screen still showed)
    private void MarkMovedRows()
    {
        for (var row = 0; row < Shown.Count; row++)
            if (!IsSameEntry(Shown[row], EntryAt(row)))
                Rows[row].MarkRebound();
    }

    internal override UIElement ClickedAt(int screenX, int screenY) => RowAt(screenX, screenY) is { } row ? Rows[row] : this;

    //the entry that row shows at the current offset: its index and item, or (-1, default) past the last item
    private (int Index, TItem? Item) EntryAt(int row)
    {
        var entryIndex = Model.Offset + row;

        return entryIndex < Items.Count ? (entryIndex, Items[entryIndex]) : (-1, default);
    }

    private static bool IsSameEntry((int Index, TItem? Item) a, (int Index, TItem? Item) b)
        => (a.Index == b.Index) && EqualityComparer<TItem?>.Default.Equals(a.Item, b.Item);

    public override void Draw(SpriteBatch spriteBatch)
    {
        if (!Visible)
            return;

        BindRowsNow();
        base.Draw(spriteBatch);
    }

    /// <summary>
    ///     Binds the rows when something changed since the last bind. The draw calls it; internal for the tests, which do
    ///     not draw.
    /// </summary>
    internal void BindRowsNow()
    {
        if (!Dirty)
            return;

        RebindRows();
        Dirty = false;
    }

    private void RebindRows()
    {
        MarkMovedRows();
        Shown.Clear();

        for (var i = 0; i < Rows.Count; i++)
        {
            var entry = EntryAt(i);

            var slot = entry.Index >= 0
                ? new VirtualRow<TItem>
                {
                    Kind = VirtualRowKind.Item,
                    Item = Items[entry.Index],
                    Index = entry.Index,
                    Selected = Selectable && (entry.Index == SelectedIndex)
                }
                : new VirtualRow<TItem> { Kind = VirtualRowKind.Empty };

            Shown.Add(entry);
            BindRow(Rows[i], slot);
        }
    }

    // ── scroll ──

    public override void OnMouseScroll(MouseScrollEvent e)
    {
        if (!Model.CanScroll)
            return;

        Model.WheelBy(e.Delta);
        e.Handled = true;
    }

    // ── selection / activation (opt-in) ──

    private bool InteractionSuppressed => InteractionGate is not null && !InteractionGate();

    public override void OnClick(ClickEvent e)
    {
        if (!Selectable || InteractionSuppressed || (e.Button != MouseButton.Left))
        {
            base.OnClick(e);

            return;
        }

        //a row that has another entry than at the press picks nothing, because the player pressed another item
        var index = e.IsRebound ? -1 : HitRow(e.ScreenX, e.ScreenY);

        if (index >= 0)
        {
            SelectedIndex = index;
            Dirty = true;
            SelectionChanged?.Invoke(index);
        }

        e.Handled = true;
    }

    public override void OnDoubleClick(DoubleClickEvent e)
    {
        if (!Selectable || InteractionSuppressed || (e.Button != MouseButton.Left))
        {
            base.OnDoubleClick(e);

            return;
        }

        var index = HitRow(e.ScreenX, e.ScreenY);

        if (index >= 0)
        {
            SelectedIndex = index;
            Dirty = true;
            SelectionChanged?.Invoke(index);
            ItemActivated?.Invoke(index);
        }

        e.Handled = true;
    }

    //real item index, or -1 for no row
    private int HitRow(int screenX, int screenY) => RowAt(screenX, screenY) is { } row ? EntryAt(row).Index : -1;

    //the row at a point, or null. Bounds match the legacy panels (full rect width, though the bar child intercepts strip
    //clicks before they reach here)
    private int? RowAt(int screenX, int screenY)
    {
        var localX = screenX - ScreenX;
        var localY = screenY - ScreenY;

        if ((localX < 0) || (localX >= Width) || (localY < 0) || (localY >= Height))
            return null;

        var row = localY / RowHeight;

        return row < Rows.Count ? row : null;
    }
}
