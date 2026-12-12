#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Popups.Dialog;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Brigid.Systems;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>
///     The content of the Vault window of the new HUD (BRIG-198, the Bank list and icon views), a compact panel beside the
///     Inventory panel. The first line has the filter field and the gold in the vault; under it a <see cref="StockBrowser" />
///     shows the items of the withdraw list with the stored count, as rows or as a grid of item slots. A double click on an
///     item, or a drag of it to the Inventory window, withdraws it (<see cref="WithdrawRequested" />); an item of the
///     inventory dropped on the window deposits it (<see cref="DepositRequested" />). The title row has W, D and I from the
///     right (<see cref="AddTitleButtons" />): I changes the view, and D and W ask for the gold deposit and withdraw, each
///     greyed out while the NPC does not offer it. The filter ends the typing on Enter, on Escape, and on a press outside it
///     (<see cref="EndFilterOnPressOutside" />), so a focused filter does not hold the mouse. No packet sends the gold in the
///     vault (HS-1737), so the gold line is empty until one does.
/// </summary>
internal sealed class VaultWindowControl : HudWindowContent
{
    private const int FILTER_LENGTH = 24;

    private readonly Func<MerchantOption, bool> CanRequest;
    private readonly StockBrowser Browser = new("Items", "items", draggable: true, iconView: true);
    private readonly InputSlotPane FilterPane;
    private readonly UITextBox FilterBox;
    private readonly UILabel GoldText;
    private readonly UILabel EmptyHint;
    private IconButton? ViewButton;
    private IconButton? DepositButton;
    private IconButton? WithdrawButton;
    private string FilterShown = string.Empty;

    //the count of the withdraw list, or null before it came
    private int? EntryCount;

    /// <param name="canRequest">True when the NPC offers a gold option now (<see cref="MerchantFlow.CanRequestOption" />).</param>
    public VaultWindowControl(Func<MerchantOption, bool> canRequest)
    {
        Name = "vault_window";
        CanRequest = canRequest;

        FilterBox = new UITextBox
        {
            Name = "filter",
            MaxLength = FILTER_LENGTH
        };
        FilterBox.SetForegroundRole(ThemeRoles.InputText);
        FilterPane = new InputSlotPane
        {
            Name = "filter_pane",
            EndsTypingOnEnterOrEscape = true
        };
        FilterPane.AddChild(FilterBox);
        AddChild(FilterPane);

        GoldText = HudText.Label("gold", ThemeRoles.Text, HorizontalAlignment.Right);
        AddChild(GoldText);

        Browser.Picked += entry => WithdrawRequested?.Invoke(entry.Name);
        Browser.HoverChanged += entry => HoverChanged?.Invoke(entry);
        AddChild(Browser);

        EmptyHint = HudText.Label("empty_hint", ThemeRoles.TextDisabled, HorizontalAlignment.Center);
        AddChild(EmptyHint);
    }

    /// <summary>A double click on an item, or a drag of it to the inventory: the world screen withdraws the item of that name.</summary>
    public event Action<string>? WithdrawRequested;

    /// <summary>An item of the inventory dropped on the window: the world screen deposits the item of that slot.</summary>
    public event Action<byte>? DepositRequested;

    /// <summary>The D or W button: the world screen asks the NPC for the gold deposit or withdraw.</summary>
    public event Action<MerchantOption>? GoldRequested;

    /// <summary>The I button changed the view: the world screen keeps it in the settings.</summary>
    public event Action<bool>? ViewChanged;

    /// <summary>The pointer is on an item, or on none (null): the world screen shows or hides the item tooltip.</summary>
    public event Action<MerchantStockEntry?>? HoverChanged;

    /// <summary>True while the items show as a grid of item slots.</summary>
    public bool IconView => Browser.IconView;

    internal StockBrowser Items => Browser;

    internal string GoldShown => GoldText.Text;

    internal string EmptyHintShown => EmptyHint.Visible ? EmptyHint.Text : string.Empty;

    internal UITextBox Filter => FilterBox;

    internal IconButton? ViewTitleButton => ViewButton;

    internal IconButton? DepositTitleButton => DepositButton;

    internal IconButton? WithdrawTitleButton => WithdrawButton;

    /// <summary>
    ///     Adds W, D and I to the title row of <paramref name="panel" />, from the right, as the wireframe: I changes the
    ///     view, and D and W raise <see cref="GoldRequested" />.
    /// </summary>
    public void AddTitleButtons(HudPanel panel)
    {
        WithdrawButton = panel.AddTitleButton("withdraw_gold", ThemeRoles.IconPanelWithdrawGold);
        DepositButton = panel.AddTitleButton("deposit_gold", ThemeRoles.IconPanelDepositGold);
        ViewButton = panel.AddTitleButton("view", ThemeRoles.IconPanelViewIcons);

        ViewButton.Clicked += () =>
        {
            SetIconView(!IconView);
            ViewChanged?.Invoke(IconView);
        };
        DepositButton.Clicked += () => GoldRequested?.Invoke(MerchantOption.DepositGold);
        WithdrawButton.Clicked += () => GoldRequested?.Invoke(MerchantOption.WithdrawGold);
        ShowViewButton();
    }

    /// <summary>
    ///     The withdraw list came: its items show. With <paramref name="keepPlace" /> (the list again, after a deposit or a
    ///     withdraw) the category and the scroll stay, when the new list still has that category.
    /// </summary>
    public void ShowItems(IReadOnlyList<MerchantStockEntry> entries, bool keepPlace = false)
    {
        EntryCount = entries.Count;
        Browser.Show(entries, keepPlace);
        ShowEmptyHint();
    }

    /// <summary>
    ///     A withdraw of <paramref name="name" /> went: the row of its last item goes at once, so it does not show until the
    ///     list comes again with the counts of the server. A refusal brings it back with that list.
    /// </summary>
    public void TakeLast(string name)
    {
        if (!Browser.RemoveLast(name))
            return;

        EntryCount--;
        ShowEmptyHint();
    }

    /// <summary>True when the withdraw list that shows has an item named <paramref name="name" />.</summary>
    public bool HasItem(string name) => Browser.Has(name);

    /// <summary>A vault whose withdraw list has not come yet: no items show, and no line says that it is empty.</summary>
    public void ForgetItems()
    {
        EntryCount = null;
        Browser.Show([]);
        ShowEmptyHint();
    }

    /// <summary>Shows the gold in the vault, or nothing for null (no server sends it yet, HS-1737).</summary>
    public void ShowGold(ulong? gold) => GoldText.Text = gold is { } amount ? $"{HudFormat.Number(amount)} G" : string.Empty;

    /// <summary>Shows the items as a grid of item slots (true) or as rows (false).</summary>
    public void SetIconView(bool iconView)
    {
        Browser.SetIconView(iconView);
        ShowViewButton();
    }

    /// <summary>Another NPC's vault: the filter empties.</summary>
    public void ClearFilter()
    {
        FilterBox.Text = string.Empty;
        ApplyFilter();
    }

    /// <summary>
    ///     A press at the screen point (<paramref name="screenX" />, <paramref name="screenY" />), before the dispatch: a press
    ///     outside the focused filter ends the typing, so the press goes to what is under it. A focused text box otherwise
    ///     takes no press outside its pane.
    /// </summary>
    public void EndFilterOnPressOutside(int screenX, int screenY)
    {
        if (FilterBox.IsFocused && !FilterBox.ContainsPoint(screenX, screenY))
            FilterBox.IsFocused = false;
    }

    /// <summary>The pointer is no longer on an item, and the filter gives up the keys: the window closed.</summary>
    public void ClearHover()
    {
        Browser.ClearHover();

        if (FilterBox.IsFocused)
            FilterBox.IsFocused = false;
    }

    //an item of the inventory dropped on the window, on its background or on an item, deposits it
    public override void OnDragDrop(DragDropEvent e)
    {
        if (e.Payload is not ItemDragPayload item)
            return;

        DepositRequested?.Invoke(item.Slot);
        e.Handled = true;
    }

    //the wheel moves the list under the pointer: the categories or the items
    public override void OnMouseScroll(MouseScrollEvent e)
    {
        if (!e.Handled && Browser.Wheel(e.ScreenX, e.Delta))
            e.Handled = true;

        base.OnMouseScroll(e);
    }

    public override void Update(GameTime gameTime)
    {
        if (!string.Equals(FilterShown, FilterBox.Text, StringComparison.Ordinal))
            ApplyFilter();

        if (DepositButton is not null)
            DepositButton.Enabled = CanRequest(MerchantOption.DepositGold);

        if (WithdrawButton is not null)
            WithdrawButton.Enabled = CanRequest(MerchantOption.WithdrawGold);

        base.Update(gameTime);
    }

    protected override void LayOut(int width, int height)
    {
        var layout = MainHudLayout.VaultIn(width, height);

        FilterPane.SetBounds(layout.Filter);
        FilterBox.SetBounds(new Rectangle(0, 0, layout.Filter.Width, layout.Filter.Height));
        GoldText.SetBounds(layout.Gold);
        Browser.Place(layout.Browser);

        var items = layout.Browser.ItemList;
        EmptyHint.SetBounds(MainHudLayout.HintIn(items));
    }

    private void ApplyFilter()
    {
        FilterShown = FilterBox.Text;
        Browser.SetFilter(FilterShown);
        ShowEmptyHint();
    }

    //an empty vault and a filter that matches nothing each say so in the place of the items, once the items are known
    private void ShowEmptyHint()
    {
        EmptyHint.Visible = EntryCount is not null && !Browser.ShownEntries.Any();
        EmptyHint.Text = EntryCount == 0 ? "The vault is empty." : "No item matches.";
    }

    //the I button shows the view that a click changes to
    private void ShowViewButton()
    {
        if (ViewButton is not null)
            ViewButton.Role = IconView ? ThemeRoles.IconPanelViewList : ThemeRoles.IconPanelViewIcons;
    }
}
