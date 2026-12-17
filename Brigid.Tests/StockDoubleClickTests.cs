#region
using Brigid.Controls.Components;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Controls.World.Popups.Dialog;
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     The double click on a row or a slot of the bank and shop stock (<see cref="StockBrowser" />) through the dispatcher: a
///     row or a slot that shows another item between the two clicks ends the pair. The tests make an
///     <see cref="InputDispatcher" />, which sets the static <see cref="InputDispatcher.Instance" />, so they join its collection.
/// </summary>
[Collection("UITextBoxFocus")]
public sealed class StockDoubleClickTests : IDisposable
{
    private readonly List<IDisposable> Owned = [];
    private readonly InputDispatcher Dispatcher = new();
    private readonly UIPanel Root = new() { Width = 640, Height = 480 };

    public StockDoubleClickTests() => FontEngine.Initialize(0);

    public void Dispose()
    {
        foreach (var owned in Owned)
            owned.Dispose();

        Dispatcher.Dispose();
    }

    private static MerchantStockEntry Entry(string name, uint count, string category) => new(name, null, count, category);

    private static readonly MerchantStockEntry[] Items =
    [
        Entry("Apple", 40, "Food"),
        Entry("Bread", 3, "Food"),
        Entry("Sword", 1, "Weapons")
    ];

    private VaultWindowControl NewVault()
    {
        var window = new VaultWindowControl(_ => true);
        window.SetBounds(new Rectangle(6, 22, 298, 311));
        Owned.Add(window);
        Root.AddChild(window);

        return window;
    }

    private MerchantWindowControl NewShop()
    {
        var window = new MerchantWindowControl(_ => true);
        window.SetBounds(new Rectangle(6, 22, 298, 311));
        Owned.Add(window);
        Root.AddChild(window);

        return window;
    }

    private void Click(UIElement target, float ms)
    {
        Press(target, ms);
        Release(target, ms);
    }

    private void Press(UIElement target, float ms)
        => Dispatcher.DispatchMouseButton(Root, target.ScreenX + 10, target.ScreenY + 5, ms, KeyModifiers.None, MouseButton.Left, isPress: true);

    private void Release(UIElement target, float ms)
        => Dispatcher.DispatchMouseButton(Root, target.ScreenX + 10, target.ScreenY + 5, ms, KeyModifiers.None, MouseButton.Left, isPress: false);

    private static UIElement EntryAt(VaultWindowControl window, bool iconView, int index)
        => iconView ? window.Items.Slots[index] : window.Items.Rows[index];

    //the list comes again between the two clicks of a double click (the refresh after the last withdraw): the same item
    //with a new count keeps the first click, also in a scrolled list; another item under the pointer does not
    [Theory]
    [InlineData(false, false, 1)]
    [InlineData(true, false, 0)]
    [InlineData(false, true, 1)]
    [InlineData(true, true, 0)]
    public void AListAgainBetweenTheClicksKeepsTheClickOnTheSameItem(bool otherItem, bool iconView, int doubleClicks)
    {
        var window = NewVault();
        var entries = Enumerable.Range(1, 40).Select(i => Entry($"Item {i:D2}", (uint)i + 1, "Tools")).ToArray();
        var withdrawn = new List<string>();
        window.WithdrawRequested += withdrawn.Add;
        window.ShowItems(entries);
        window.SetIconView(iconView);
        window.OnMouseScroll(new MouseScrollEvent { Delta = -1, ScreenX = window.ScreenX + 200 });
        VaultWindowTests.SetClipRects(Root);
        var target = EntryAt(window, iconView, 2);
        var name = iconView ? window.Items.Slots[2].Entry!.Name : window.Items.Rows[2].Entry!.Name;

        Click(target, 0);

        var again = entries.Select(entry => entry with { Count = entry.Count - 1 }).ToList();

        if (otherItem)
            again.RemoveAt(0);

        window.ShowItems(again, keepPlace: true);
        Click(target, 100);

        Assert.Equal(doubleClicks, withdrawn.Count);

        if (doubleClicks > 0)
            Assert.Equal([name], withdrawn);
    }

    //the list comes again while the button is down (the reply to the last withdraw): another item under the pointer at the
    //release is not the first click of a pair, so the next click withdraws nothing; the same item with a new count is
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AListAgainDuringAPressKeepsOnlyTheSameItem(bool otherItem)
    {
        var window = NewVault();
        var entries = Enumerable.Range(1, 10).Select(i => Entry($"Item {i:D2}", (uint)i + 1, "Tools")).ToArray();
        var withdrawn = new List<string>();
        window.WithdrawRequested += withdrawn.Add;
        window.ShowItems(entries);
        VaultWindowTests.SetClipRects(Root);
        var target = window.Items.Rows[0];

        Press(target, 0);

        var again = entries.Select(entry => entry with { Count = entry.Count - 1 }).ToList();

        if (otherItem)
            again.RemoveAt(0);

        window.ShowItems(again, keepPlace: true);
        Release(target, 0);
        Click(target, 100);

        Assert.Equal(otherItem ? [] : new[] { "Item 01" }, withdrawn);
    }

    //the category changes between the two clicks with no click of its own (a key or a server reply could change it): the
    //row or the slot under the pointer shows another item, so the second click is a first click and withdraws nothing
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACategoryChangeBetweenTheClicksEndsTheDoubleClick(bool iconView)
    {
        var window = NewVault();
        var withdrawn = new List<string>();
        window.WithdrawRequested += withdrawn.Add;
        window.ShowItems(Items);
        window.SetIconView(iconView);
        VaultWindowTests.SetClipRects(Root);
        var target = EntryAt(window, iconView, 0);

        Click(target, 0);
        window.Items.SelectCategory(1);
        Click(target, 100);

        Assert.Equal("Sword", iconView ? window.Items.Slots[0].Entry?.Name : window.Items.Rows[0].NameShown);
        Assert.Empty(withdrawn);
    }

    //the count of a shop row is the price: a new price between the two clicks ends the pair, so the player does not buy at
    //a price that the first click did not see; the same price keeps the pair
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public void ANewPriceBetweenTheClicksEndsTheDoubleClick(bool newPrice, int bought)
    {
        var window = NewShop();
        var buys = new List<string>();
        window.BuyRequested += buys.Add;
        window.ShowBuy(Items);
        VaultWindowTests.SetClipRects(Root);
        var row = window.Items.Rows[0];

        Click(row, 0);
        window.ShowBuy(Items.Select(entry => newPrice ? entry with { Count = entry.Count * 2 } : entry).ToList(), keepPlace: true);
        Click(row, 100);

        Assert.Equal(bought, buys.Count);
    }
}
