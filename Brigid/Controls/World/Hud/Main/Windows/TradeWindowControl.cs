#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Brigid.ViewModel;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>
///     The inside of the Trade window of the new HUD (BRIG-199, the wireframe "(T) Trade"), in a fixed
///     <see cref="HudFloatingWindow" /> at the top of the world; it takes the place of the classic exchange window on the new
///     HUD. A view of an <see cref="Exchange" />: two <see cref="TradeColumn" />s, yours (<c>my</c>) at the left and the other
///     player's (<c>their</c>) at the right. Your column has Accept and Cancel under it and the Gold button on its gold line;
///     the other column shows a check when the other player accepted, else an X.
///     <list type="bullet">
///         <item>
///             An inventory item or the gold bag dropped on the window offers the item (<see cref="ItemOffered" />) or opens
///             the gold prompt (<see cref="GoldRequested" />), as the Gold button does. The window raises neither while the
///             exchange takes no offers: a cancel waits, or you accepted.
///         </item>
///         <item>
///             Accept and Cancel record the request in the exchange and raise <see cref="AcceptRequested" /> or
///             <see cref="CancelRequested" />; the screen sends the packet. A cancel waits for the server, as on retail
///             (BRIG-168): the buttons are disabled until the exchange closes.
///         </item>
///         <item>The item under the pointer raises <see cref="HoverChanged" /> with its name, for the tooltip.</item>
///     </list>
///     The window shows the state of the exchange at each change and at <see cref="Refresh" />, so it agrees with the classic
///     window after a HUD switch.
/// </summary>
internal sealed class TradeWindowControl : HudWindowContent
{
    private const string ACCEPT = "Accept";
    private const string ACCEPTED = "Accepted";
    private const string NOT_ACCEPTED = "Not accepted";

    private readonly Exchange State;
    private readonly Func<string> PlayerName;
    private readonly TradeColumn Mine;
    private readonly TradeColumn Theirs;
    private readonly TextButton GoldButton = new("Gold", MainHudLayout.TRADE_GOLD_BUTTON_WIDTH, MainHudLayout.TRADE_GOLD_BUTTON_HEIGHT) { Name = "gold_button" };
    private readonly TextButton AcceptButton = new(ACCEPT, MainHudLayout.TRADE_BUTTON_WIDTH, MainHudLayout.TRADE_BUTTON_HEIGHT) { Name = "accept" };
    private readonly TextButton CancelButton = new("Cancel", MainHudLayout.TRADE_BUTTON_WIDTH, MainHudLayout.TRADE_BUTTON_HEIGHT) { Name = "cancel" };
    private readonly RoleIcon TheirMark = new() { Name = "their_mark" };
    private readonly UILabel TheirText = HudText.Label("their_state", ThemeRoles.TextDisabled, HorizontalAlignment.Right);

    /// <param name="state">The exchange that the window shows.</param>
    /// <param name="playerName">The name of the player, for your column.</param>
    public TradeWindowControl(Exchange state, Func<string> playerName)
    {
        Name = "trade";
        State = state;
        PlayerName = playerName;

        Mine = new TradeColumn(state, rightSide: false) { Name = "my" };
        Theirs = new TradeColumn(state, rightSide: true) { Name = "their" };
        Mine.HoverChanged += item => HoverChanged?.Invoke(item?.Name);
        Theirs.HoverChanged += item => HoverChanged?.Invoke(item?.Name);
        AddChild(Mine);
        AddChild(Theirs);

        GoldButton.Clicked += RequestGold;
        AcceptButton.Clicked += Accept;
        CancelButton.Clicked += () => Cancel();
        AddChild(GoldButton);
        AddChild(AcceptButton);
        AddChild(CancelButton);
        AddChild(TheirMark);
        AddChild(TheirText);

        State.Started += OnStarted;
        State.ItemAdded += OnItemAdded;
        State.GoldSet += OnChanged;
        State.Accepted += OnChanged;
        State.Closed += OnClosed;
        Refresh();
    }

    /// <summary>Accept: the screen sends it.</summary>
    public event Action? AcceptRequested;

    /// <summary>Cancel or Escape: the screen sends it, and the window stays until the exchange closes.</summary>
    public event Action? CancelRequested;

    /// <summary>The Gold button, or the gold bag dropped on the window: the screen opens the gold prompt over the window.</summary>
    public event Action? GoldRequested;

    /// <summary>An inventory item dropped on the window: the screen offers the slot.</summary>
    public event Action<byte>? ItemOffered;

    /// <summary>The item under the pointer changed: its name, or null for none.</summary>
    public event Action<string?>? HoverChanged;

    internal TradeColumn MyColumn => Mine;

    internal TradeColumn TheirColumn => Theirs;

    internal bool AcceptEnabled => AcceptButton.Enabled;

    internal string AcceptShown => AcceptButton.Text;

    internal bool CancelEnabled => CancelButton.Enabled;

    internal bool GoldEnabled => GoldButton.Enabled;

    internal string? TheirMarkRole => TheirMark.Role;

    internal string TheirStateShown => TheirText.Text;

    /// <summary>Cancel, from the button or from Escape: false when the exchange takes no cancel (none is open, or one waits).</summary>
    public bool Cancel()
    {
        if (!State.RequestCancel())
            return false;

        Refresh();
        CancelRequested?.Invoke();

        return true;
    }

    /// <summary>
    ///     Shows the whole exchange from its state: the names, the items, the gold, the accepts and the buttons. The
    ///     exchange raises no event for a request that the classic window made, so a switch to the new HUD calls it.
    /// </summary>
    public void Refresh()
    {
        Mine.Show(State.IsActive ? PlayerName() : string.Empty, State.MyGold);
        Theirs.Show(State.OtherUserName, State.OtherGold);

        AcceptButton.SetEnabled(State.TakesOffers);
        AcceptButton.SetText(State.IsAcceptSent || State.IsMyAccepted ? ACCEPTED : ACCEPT);
        GoldButton.SetEnabled(State.TakesOffers);
        CancelButton.SetEnabled(State.TakesCancel);

        TheirMark.Role = State.IsOtherAccepted ? ThemeRoles.IconTradeAccepted : ThemeRoles.IconTradeNotAccepted;
        TheirText.Text = State.IsOtherAccepted ? ACCEPTED : NOT_ACCEPTED;
        TheirText.SetForegroundRole(State.IsOtherAccepted ? ThemeRoles.TextSelected : ThemeRoles.TextDisabled);
    }

    /// <summary>The pointer is no longer on a slot: the window closed under it.</summary>
    public void ClearHover()
    {
        Mine.ClearHover();
        Theirs.ClearHover();
    }

    public override void Dispose()
    {
        State.Started -= OnStarted;
        State.ItemAdded -= OnItemAdded;
        State.GoldSet -= OnChanged;
        State.Accepted -= OnChanged;
        State.Closed -= OnClosed;

        base.Dispose();
    }

    public override void OnDragDrop(DragDropEvent e)
    {
        switch (e.Payload)
        {
            case ItemDragPayload item:
                if (State.TakesOffers)
                    ItemOffered?.Invoke(item.Slot);

                break;
            case GoldDragPayload:
                RequestGold();

                break;
            default:
                return;
        }

        e.Handled = true;
    }

    //the window gives a wheel turn that reaches it (the window frame forwards a turn on its frame or title) to the column
    //under the pointer
    public override void OnMouseScroll(MouseScrollEvent e)
    {
        foreach (var column in (TradeColumn[]) [Mine, Theirs])
            if (!e.Handled && column.ScreenBounds.Contains(e.ScreenX, e.ScreenY))
                column.OnMouseScroll(e);
    }

    protected override void LayOut(int width, int height)
    {
        var layout = MainHudLayout.TradeIn(width, height);

        Mine.LayOut(layout.Mine);
        Theirs.LayOut(layout.Theirs);
        GoldButton.SetBounds(layout.GoldButton);
        AcceptButton.SetBounds(layout.Accept);
        CancelButton.SetBounds(layout.Cancel);
        TheirMark.SetBounds(layout.TheirMark);
        TheirText.SetBounds(layout.TheirText);
    }

    private void RequestGold()
    {
        if (State.TakesOffers)
            GoldRequested?.Invoke();
    }

    //your accept shows at once, because Hybrasyl confirms your side only when the exchange completes
    private void Accept()
    {
        if (!State.RequestAccept())
            return;

        Refresh();
        AcceptRequested?.Invoke();
    }

    private void OnStarted()
    {
        Mine.ScrollToStart();
        Theirs.ScrollToStart();
        Refresh();
    }

    private void OnItemAdded(bool rightSide, byte index)
    {
        Refresh();
        (rightSide ? Theirs : Mine).ScrollToEnd();
    }

    private void OnChanged(bool rightSide) => Refresh();

    private void OnClosed(string? message)
    {
        ClearHover();
        Mine.ScrollToStart();
        Theirs.ScrollToStart();
        Refresh();
    }
}

/// <summary>
///     One column of the Trade window, a pass-through panel at its place of <see cref="TradeColumnLayout" />: the name, a
///     grid of 5 by 4 <see cref="TradeSlot" />s with a slim scroll bar (an exchange can hold more than 20 items; a Hybrasyl
///     exchange holds 60), the coin icon and the gold. A new item scrolls the column to the end, so it shows, and the wheel
///     on the column scrolls it. When the rows move, the hover ends until the pointer comes onto a slot again, as in the icon
///     view of <see cref="StockBrowser" />.
/// </summary>
internal sealed class TradeColumn : UIPanel
{
    private readonly Exchange State;
    private readonly bool RightSide;
    private readonly UILabel NameText = HudText.Label("name", ThemeRoles.TextTitle, HorizontalAlignment.Center);
    private readonly UILabel GoldText = HudText.Label("gold", ThemeRoles.Text);
    private readonly RoleIcon GoldIcon = new() { Name = "gold_icon", Role = ThemeRoles.IconHudGold };
    private readonly ScrollModel Scroll = new();
    private readonly HudScrollBar Bar;
    private readonly TradeSlot[] Slots = new TradeSlot[MainHudLayout.TRADE_COLUMNS * MainHudLayout.TRADE_ROWS_SHOWN];
    private TradeItem? Hovered;

    /// <param name="state">The exchange that the column shows.</param>
    /// <param name="rightSide">True for the other player's column.</param>
    public TradeColumn(Exchange state, bool rightSide)
    {
        State = state;
        RightSide = rightSide;
        IsPassThrough = true;

        Bar = new HudScrollBar(Scroll, Rectangle.Empty, ThemeRoles.HudWindowScrollTrack, ThemeRoles.HudWindowScrollThumb) { Name = "bar" };
        Scroll.Changed += _ => ShowItems();

        AddChild(NameText);
        AddChild(GoldIcon);
        AddChild(GoldText);
        AddChild(Bar);

        for (var i = 0; i < Slots.Length; i++)
        {
            var slot = new TradeSlot { Name = $"slot_{i}" };
            slot.PointerChanged += OnSlotPointer;
            Slots[i] = slot;
            AddChild(slot);
        }
    }

    /// <summary>The item under the pointer changed: the item, or null for none.</summary>
    public event Action<TradeItem?>? HoverChanged;

    internal string NameShown => NameText.Text;

    internal string GoldShown => GoldText.Text;

    internal IReadOnlyList<TradeSlot> SlotsShown => Slots;

    internal int FirstRow => Scroll.Offset;

    internal bool CanScroll => Scroll.CanScroll;

    /// <summary>Places the column and its parts, which are given in the content of the window.</summary>
    public void LayOut(TradeColumnLayout layout)
    {
        var bounds = layout.Bounds;
        SetBounds(bounds);

        Rectangle Local(Rectangle part) => part with { X = part.X - bounds.X, Y = part.Y - bounds.Y };

        NameText.SetBounds(Local(layout.Name));
        GoldIcon.SetBounds(Local(layout.GoldIcon));
        GoldText.SetBounds(Local(layout.Gold));
        Bar.SetBounds(Local(layout.Bar));

        for (var i = 0; i < Slots.Length; i++)
            Slots[i].SetBounds(Local(layout.SlotAt(i)));
    }

    /// <summary>Shows the name, the gold and the items of the side.</summary>
    public void Show(string name, int gold)
    {
        NameText.Text = name;
        GoldText.Text = HudFormat.Number((ulong)Math.Max(0, gold));

        var rows = (State.GetItemCount(RightSide) + MainHudLayout.TRADE_COLUMNS - 1) / MainHudLayout.TRADE_COLUMNS;
        Scroll.SetMetrics(rows, MainHudLayout.TRADE_ROWS_SHOWN);
        ShowItems();
    }

    public void ScrollToStart() => Scroll.ScrollToStart();

    public void ScrollToEnd() => Scroll.ScrollToEnd();

    /// <summary>The pointer is no longer on a slot: the window closed under it.</summary>
    public void ClearHover() => SetHover(null);

    public override void OnMouseScroll(MouseScrollEvent e)
    {
        if (Scroll.CanScroll && (e.Delta != 0) && Scroll.WheelBy(Math.Sign(e.Delta)))
            e.Handled = true;
    }

    //the items of the rows that show, from the first row of the scroll
    private void ShowItems()
    {
        var first = Scroll.Offset * MainHudLayout.TRADE_COLUMNS;
        var count = State.GetItemCount(RightSide);
        var moved = false;

        for (var i = 0; i < Slots.Length; i++)
        {
            var index = first + i;
            var item = (index < count) && State.GetItem(RightSide, (byte)index) is { } data
                ? new TradeItem(data.Name ?? string.Empty, HudItemSlotControl.ItemIcon(data.Sprite, data.Color))
                : null;

            moved |= Slots[i].Item != item;
            Slots[i].Show(item);
        }

        //the items moved under the pointer, so the item under it is another one: the hover ends until the pointer moves on
        if (moved)
            SetHover(null);
    }

    private void OnSlotPointer(TradeItem? item, bool entered)
    {
        if (entered)
            SetHover(item);
        else if (Hovered == item)
            SetHover(null);
    }

    private void SetHover(TradeItem? item)
    {
        if (Hovered == item)
            return;

        Hovered = item;
        HoverChanged?.Invoke(item);
    }
}

/// <summary>An item of the Trade window: its name and its icon (null before the renderer exists).</summary>
internal sealed record TradeItem(string Name, IconTexture? Icon);

/// <summary>
///     One item slot of the Trade window: the icon of an item in the exchange. It takes no drop and starts no drag; a drop on
///     it passes on to the window. The pointer on it raises <see cref="PointerChanged" />, for the tooltip.
/// </summary>
internal sealed class TradeSlot : HudItemSlotControl
{
    public TradeSlot() : base(usable: true) { }

    /// <summary>The item of the slot, or null for an empty slot.</summary>
    public TradeItem? Item { get; private set; }

    protected override string SlotRole => ThemeRoles.HudInventorySlot;

    /// <summary>The pointer came onto the slot (true) or left it.</summary>
    public event Action<TradeItem?, bool>? PointerChanged;

    public void Show(TradeItem? item)
    {
        Item = item;
        SetIcon(item?.Icon);
    }

    protected override bool TakesDrop(object? payload) => false;

    protected override void HandleDrop(DragDropEvent e) { }

    protected override void OnPointer(bool entered) => PointerChanged?.Invoke(Item, entered);
}
