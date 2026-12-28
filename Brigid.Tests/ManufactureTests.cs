#region
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using DALib.Networking.Packets.Client;
using DALib.Networking.Packets.Server;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>BRIG-237: the Manufacture list and its requests, by the rules of the retail client.</summary>
public sealed class ManufactureTests
{
    private const byte KIND = 9;
    private const byte SOURCE = 4;
    private const byte HYBRASYL_NO_SOURCE = 60;

    private readonly Inventory Items = new();
    private readonly Manufacture List;
    private int Changes;

    public ManufactureTests()
    {
        Put(SOURCE, "Manual");
        Put(7, "Ruby");
        List = new Manufacture(Items);
        List.Changed += () => Changes++;
    }

    private void Put(byte slot, string name, uint count = 1, int durability = 0)
        => Items.SetSlot(slot, 1, DisplayColor.Default, name, true, count, 100, durability);

    internal static OpenManufacturePacket Opening(byte count, byte slot = SOURCE, byte kind = KIND)
        => new() { ManufactureType = kind, Slot = slot, RecipeCount = count };

    internal static ManufacturePagePacket Page(byte index, bool addItem = false, byte slot = SOURCE, byte kind = KIND)
        => new()
        {
            ManufactureType = kind,
            Slot = slot,
            PageIndex = index,
            Sprite = 0x8123,
            RecipeName = $"Recipe {index}",
            Description = "A blade.",
            Ingredients = "Iron (2)",
            HasAddItem = addItem
        };

    private ManufacturePacket? Open(OpenManufacturePacket packet, params byte[] held) => List.Open(packet, held.Contains);

    private void OpenOn(byte index, byte count = 3, bool addItem = false)
    {
        Open(Opening(count));
        List.ShowPage(Page(index, addItem));
    }

    private MakeManufacturePacket? Make(params byte[] held) => (MakeManufacturePacket?)List.Make(held.Contains);

    private RequestManufacturePagePacket? Step(int delta, params byte[] held) => (RequestManufacturePagePacket?)List.Step(delta, held.Contains);

    [Fact]
    public void AnOpenAsksForTheFirstRecipeWithTheBytesOfTheList()
    {
        var request = Open(Opening(3));

        Assert.Equal(new RequestManufacturePagePacket { ManufactureType = KIND, Slot = SOURCE, PageIndex = 0 }, request);
        Assert.True(List.IsOpen);
        Assert.Equal(3, List.RecipeCount);
        Assert.Null(List.Recipe);
        Assert.Equal(1, Changes);
    }

    [Fact]
    public void AnEmptyListOpensWithNoRequest()
    {
        Assert.Null(Open(Opening(0)));
        Assert.True(List.IsOpen);
        Assert.Null(Step(1));
        Assert.Null(Make());
    }

    [Fact]
    public void AListWithNoSourceItemInItsSlotDoesNotOpen()
    {
        Assert.Null(Open(Opening(3, slot: 5)));
        Assert.False(List.IsOpen);
    }

    //Hybrasyl names slot 60, which no inventory has, for a list that no item opened
    [Fact]
    public void AListWithASlotOutsideTheInventoryOpens()
    {
        Assert.NotNull(Open(Opening(3, slot: HYBRASYL_NO_SOURCE)));
        Assert.True(List.IsOpen);
    }

    [Fact]
    public void APageShowsItsRecipe()
    {
        OpenOn(1, addItem: true);

        Assert.Equal(new ManufactureRecipe(1, 0x8123, "Recipe 1", "A blade.", "Iron (2)", true), List.Recipe);
        Assert.Equal(2, Changes);
    }

    [Theory]
    [InlineData(KIND + 1, SOURCE)]
    [InlineData(KIND, SOURCE + 1)]
    public void APageOfAnotherListIsDropped(byte kind, byte slot)
    {
        OpenOn(0);
        List.ShowPage(Page(1, kind: kind, slot: slot));

        Assert.Equal(0, List.Recipe!.Index);
    }

    //the page has the bytes that the list has after a close
    [Fact]
    public void APageWithNoOpenListIsDropped()
    {
        OpenOn(1);
        List.Close();
        var changes = Changes;
        List.ShowPage(Page(0));

        Assert.False(List.IsOpen);
        Assert.Null(List.Recipe);
        Assert.Equal(changes, Changes);
    }

    [Fact]
    public void APagePastTheEndIsDropped()
    {
        OpenOn(1);
        List.ShowPage(Page(3));

        Assert.Equal(1, List.Recipe!.Index);
    }

    [Fact]
    public void AListWhoseSourceItemMovesDoesNotOpen()
    {
        Assert.Null(Open(Opening(3), held: SOURCE));
        Assert.False(List.IsOpen);

        Assert.NotNull(Open(Opening(3), held: 7));
        Assert.NotNull(Open(Opening(3, slot: HYBRASYL_NO_SOURCE), held: HYBRASYL_NO_SOURCE));
    }

    //the recipe that shows is the old one until the page comes; a page that does not come leaves the step free to go again
    [Fact]
    public void AMakeWaitsForThePageOfAStep()
    {
        OpenOn(0);
        Assert.NotNull(Step(1));

        Assert.False(List.CanMake);
        Assert.Null(Make());
        Assert.Equal(1, Step(1)!.PageIndex);

        List.ShowPage(Page(1));
        Assert.True(List.CanMake);
        Assert.Equal("Recipe 1", Make()!.RecipeName);
    }

    [Fact]
    public void AStepThatWaitedDoesNotHoldTheNextList()
    {
        OpenOn(0);
        Step(1);
        OpenOn(0);

        Assert.True(List.CanMake);
    }

    [Fact]
    public void ANewOpenReplacesTheList()
    {
        OpenOn(2);
        var request = (RequestManufacturePagePacket?)Open(Opening(5, kind: 1));

        Assert.Equal(1, request!.ManufactureType);
        Assert.Equal(5, List.RecipeCount);
        Assert.Null(List.Recipe);
    }

    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(1, -1, 0)]
    [InlineData(1, 10, 2)]
    [InlineData(2, -10, 0)]
    [InlineData(0, -1, null)]
    [InlineData(2, 1, null)]
    public void AStepAsksForTheRecipeInsideTheList(byte from, int delta, int? expected)
    {
        OpenOn(from);

        Assert.Equal(expected, Step(delta)?.PageIndex);
        Assert.Equal((from > 0, from < 2), (List.HasPrevious, List.HasNext));
    }

    [Fact]
    public void AMakeNamesTheRecipeThatShows()
    {
        OpenOn(1);

        Assert.Equal(new MakeManufacturePacket { ManufactureType = KIND, Slot = SOURCE, RecipeName = "Recipe 1", AddSlotIndex = 0 }, Make());
        Assert.True(List.IsOpen);
    }

    [Fact]
    public void AMakeNamesTheSlotOfTheAddedItem()
    {
        OpenOn(1, addItem: true);

        Assert.True(List.AddItem(7));
        Assert.Equal(7, Make()!.AddSlotIndex);

        List.RemoveAddItem();
        Assert.Equal(0, Make()!.AddSlotIndex);
    }

    [Fact]
    public void OnlyARecipeThatTakesAnItemAndASlotWithOneAddIt()
    {
        OpenOn(0);
        Assert.False(List.AddItem(7));

        OpenOn(0, addItem: true);
        Assert.False(List.AddItem(8));
        Assert.Equal(0, List.AddItemSlot);
    }

    [Fact]
    public void AMakeSendsNothingWhileAMoveOfTheAddedItemWaits()
    {
        OpenOn(1, addItem: true);
        List.AddItem(7);

        Assert.Null(Make(held: 7));
        Assert.NotNull(Make(held: 8));
    }

    [Fact]
    public void NoRequestGoesWhileAMoveOfTheSourceItemWaits()
    {
        OpenOn(1);

        Assert.Null(Make(held: SOURCE));
        Assert.Null(Step(1, held: SOURCE));
    }

    //a compact holds each slot number, also one that no inventory has
    [Fact]
    public void AListWithNoSourceItemWaitsForNoMove()
    {
        Open(Opening(3, slot: HYBRASYL_NO_SOURCE));
        List.ShowPage(Page(0, slot: HYBRASYL_NO_SOURCE));

        Assert.NotNull(List.Make(static _ => true));
        Assert.NotNull(List.Step(1, static _ => true));
    }

    [Fact]
    public void AnAddedItemThatMovedComesOff()
    {
        OpenOn(1, addItem: true);
        List.AddItem(7);
        Put(7, "Ruby", 2);
        Assert.Equal(7, List.AddItemSlot);

        Put(7, "Emerald");
        Assert.Equal(0, List.AddItemSlot);

        List.AddItem(7);
        Items.ClearSlot(7);
        Assert.Equal(0, List.AddItemSlot);
    }

    [Fact]
    public void ASecondItemOfTheSameNameIsNotTheAddedItem()
    {
        OpenOn(1, addItem: true);
        List.AddItem(7);
        Put(7, "Ruby", durability: 50);

        Assert.Equal(0, List.AddItemSlot);
    }

    [Fact]
    public void AnotherItemInTheSourceSlotClosesTheList()
    {
        OpenOn(1);
        Put(SOURCE, "Ruby");

        Assert.False(List.IsOpen);
    }

    //a second manual of the same name is another item
    [Theory]
    [InlineData(2, DisplayColor.Default, 0)]
    [InlineData(1, DisplayColor.Black, 0)]
    [InlineData(1, DisplayColor.Default, 50)]
    public void AnotherItemOfTheSameNameInTheSourceSlotClosesTheList(ushort sprite, DisplayColor color, int durability)
    {
        OpenOn(1);
        Items.SetSlot(SOURCE, sprite, color, "Manual", true, 1, 100, durability);

        Assert.False(List.IsOpen);
    }

    [Fact]
    public void ASourceItemThatWearsKeepsTheListAndTheAddedItem()
    {
        Put(SOURCE, "Manual", durability: 50);
        OpenOn(1, addItem: true);
        List.AddItem(7);
        Put(SOURCE, "Manual", durability: 49);

        Assert.True(List.IsOpen);
        Assert.Equal(7, List.AddItemSlot);

        //the item with more durability is another one, also when it has no more than the item had at the start
        Put(SOURCE, "Manual", durability: 50);
        Assert.False(List.IsOpen);
    }

    //the server gives the page again after a make
    [Fact]
    public void ANewPageForgetsTheAddedItem()
    {
        OpenOn(1, addItem: true);
        List.AddItem(7);
        List.ShowPage(Page(1, addItem: true));

        Assert.Equal(0, List.AddItemSlot);
    }

    [Fact]
    public void TheListClosesWhenItsSourceItemGoes()
    {
        OpenOn(1);
        Put(SOURCE, "Manual", 2);
        Assert.True(List.IsOpen);

        Items.ClearSlot(SOURCE);
        Assert.False(List.IsOpen);
        Assert.Null(List.Recipe);
    }

    [Fact]
    public void AClosedListSendsNothingAndClosesOnce()
    {
        OpenOn(1);
        List.Close();
        var changes = Changes;
        List.Close();

        Assert.Equal(changes, Changes);
        Assert.Null(Step(1));
        Assert.Null(Make());
    }
}
