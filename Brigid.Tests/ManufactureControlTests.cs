#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Popups;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Brigid.Systems;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using DALib.Networking.Packets.Client;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>BRIG-156 E4: the Manufacture window shows the list that the server opened, and asks for its steps and makes.</summary>
[Collection("FontEngine")]
public sealed class ManufactureControlTests : IDisposable
{
    private const byte RUBY = 7;

    private readonly Inventory Items = new();
    private readonly Manufacture List;
    private readonly ManufactureControl Window;
    private readonly List<int> Steps = [];
    private int Makes;

    public ManufactureControlTests()
    {
        FontEngine.Initialize(0);
        Items.SetSlot(4, 1, DisplayColor.Default, "Manual", false, 1, 100, 0);
        Items.SetSlot(RUBY, 9, DisplayColor.Black, "Ruby", false, 1, 100, 0);
        List = new Manufacture(Items);

        Window = new ManufactureControl(List, TestIcons.FakeIcon);
        Window.StepRequested += Steps.Add;
        Window.MakeRequested += () => Makes++;
    }

    public void Dispose() => Window.Dispose();

    private void OpenOn(byte index, byte count = 3, bool addItem = false)
    {
        List.Open(ManufactureTests.Opening(count), static _ => false);
        List.ShowPage(ManufactureTests.Page(index, addItem));
    }

    private T Part<T>(string name) where T : UIElement => Window.FindChild<T>(name)!;
    private ManufactureSlot AddSlot => Part<ManufactureSlot>("add_item");
    private string TextOf(string box) => Part<UIPanel>(box).FindChild<UIPanel>("text")!.FindChild<UILabel>("message")!.Text;
    private void Click(string button) => Part<TextButton>(button).OnClick(new ClickEvent { Button = MouseButton.Left });

    private TextButton PageButton(string name) => Part<Stepper>("page").FindChild<TextButton>(name)!;
    private void ClickPage(string name) => PageButton(name).OnClick(new ClickEvent { Button = MouseButton.Left });

    private DragDropEvent DropRuby()
    {
        var drop = new DragDropEvent { Payload = new ItemDragPayload(RUBY, null) };
        AddSlot.OnDragDrop(drop);

        return drop;
    }

    [Fact]
    public void TheWindowOpensAndClosesWithTheList()
    {
        Assert.False(Window.Visible);

        OpenOn(1);
        Assert.True(Window.Visible);

        List.Close();
        Assert.False(Window.Visible);
    }

    [Fact]
    public void ARecipeShowsItsTextsItsIconAndItsPlace()
    {
        OpenOn(1);

        Assert.Equal("Recipe 1", Part<UIPanel>("recipe_name_box").FindChild<UILabel>("recipe_name")!.Text);
        Assert.Equal("A blade.", TextOf("description_box"));
        Assert.Equal("Iron (2)", TextOf("ingredients_box"));
        Assert.Equal("2/3", Part<Stepper>("page").ValueText);
        Assert.Equal(TestIcons.FakeIcon(0x8123, DisplayColor.Default), Part<ManufactureSlot>("recipe").Icon);
        Assert.False(AddSlot.Visible);
    }

    [Fact]
    public void AListWithNoPageYetIsEmptyAndMakesNothing()
    {
        List.Open(ManufactureTests.Opening(3), static _ => false);

        Assert.True(Window.Visible);
        Assert.Equal("0/3", Part<Stepper>("page").ValueText);
        Assert.All([PageButton("previous"), PageButton("next"), Part<TextButton>("ok")], button => Assert.False(button.Enabled, button.Name));
    }

    [Theory]
    [InlineData(0, false, true)]
    [InlineData(1, true, true)]
    [InlineData(2, true, false)]
    public void TheArrowsStopAtTheEnds(byte index, bool previous, bool next)
    {
        OpenOn(index);

        Assert.Equal((previous, next), (PageButton("previous").Enabled, PageButton("next").Enabled));
    }

    [Fact]
    public void TheButtonsAskForAStepAndAMake()
    {
        OpenOn(1);
        ClickPage("previous");
        ClickPage("next");
        Click("ok");

        Assert.Equal([-1, 1], Steps);
        Assert.Equal(1, Makes);
    }

    //OK would make the recipe that still shows
    [Fact]
    public void OkWaitsForThePageOfAStep()
    {
        OpenOn(0);
        List.Step(1, static _ => false);
        Assert.False(Part<TextButton>("ok").Enabled);

        List.ShowPage(ManufactureTests.Page(1));
        Assert.True(Part<TextButton>("ok").Enabled);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("close")]
    public void CancelAndXCloseTheList(string button)
    {
        OpenOn(1);
        Click(button);

        Assert.False(List.IsOpen);
        Assert.False(Window.Visible);
    }

    [Fact]
    public void EscapeClosesTheListAndAnotherKeyGoesOn()
    {
        OpenOn(1);
        var other = new KeyDownEvent { Key = Keys.Q };
        Window.OnKeyDown(other);
        Assert.False(other.Handled);

        Window.OnKeyDown(new KeyDownEvent { Key = Keys.Escape });
        Assert.False(List.IsOpen);
    }

    [Fact]
    public void ADroppedItemIsAddedAndADoubleClickTakesItOff()
    {
        OpenOn(1, addItem: true);
        Assert.True(AddSlot.Visible);
        Assert.Null(AddSlot.Icon);

        Assert.True(DropRuby().Handled);
        Assert.Equal(RUBY, List.AddItemSlot);
        Assert.Equal(TestIcons.FakeIcon(9, DisplayColor.Black), AddSlot.Icon);
        Assert.Equal("Ruby", AddSlot.TooltipLines()[0].Text);

        AddSlot.OnDoubleClick(new DoubleClickEvent { Button = MouseButton.Left });
        Assert.Equal(0, List.AddItemSlot);
        Assert.Null(AddSlot.Icon);
    }

    //the slot of the recipe is art only
    [Fact]
    public void TheSlotOfTheRecipeTakesNoItem()
    {
        OpenOn(1, addItem: true);
        var drop = new DragDropEvent { Payload = new ItemDragPayload(RUBY, null) };
        Part<ManufactureSlot>("recipe").OnDragDrop(drop);

        Assert.False(drop.Handled);
        Assert.Equal(0, List.AddItemSlot);
    }

    [Fact]
    public void AnAddedItemDoesNotScrollTheMaterialsBack()
    {
        List.Open(ManufactureTests.Opening(3), static _ => false);
        List.ShowPage(ManufactureTests.Page(1, addItem: true) with { Ingredients = string.Join('\n', Enumerable.Range(1, 30)) });
        var scroll = Part<UIPanel>("ingredients_box").FindChild<UIPanel>("text")!;
        scroll.OnMouseScroll(new MouseScrollEvent { Delta = -1 });
        var top = scroll.FindChild<UILabel>("message")!.ScrollOffset;
        Assert.NotEqual(0, top);

        DropRuby();
        Assert.Equal(top, scroll.FindChild<UILabel>("message")!.ScrollOffset);
    }

    [Fact]
    public void TheWindowOfTheNewHudLeavesTheInventoryPanelFree()
    {
        Window.SetViewportBounds(MainHudLayout.BesideRightPanel(MainHudLayout.World));

        Assert.True(MainHudLayout.World.Contains(Window.Bounds), Window.Bounds.ToString());
        Assert.False(Window.Bounds.Intersects(MainHudLayout.CompactRight), Window.Bounds.ToString());
    }

    [Fact]
    public void ADisposedWindowDoesNotFollowTheList()
    {
        Window.Dispose();
        OpenOn(1);

        Assert.False(Window.Visible);
    }

    [Fact]
    public void TheTestListAnswersItsOwnRequests()
    {
        ManufactureTestList.Open(List);
        Assert.Equal((0, 3), (List.Recipe!.Index, List.RecipeCount));

        var step = List.Step(1, static _ => false)!;
        Assert.True(ManufactureTestList.Answers(step));
        ManufactureTestList.Answer(List, step);
        Assert.Equal(1, List.Recipe!.Index);

        ManufactureTestList.Answer(List, List.Make(static _ => false)!);
        Assert.Equal(1, List.Recipe!.Index);
        Assert.False(ManufactureTestList.Answers(new RequestManufacturePagePacket { ManufactureType = 0, Slot = 60, PageIndex = 0 }));
    }

    /// <summary>The window with a recipe that takes an item, for the tests of each window.</summary>
    internal static ManufactureControl Shown()
    {
        var list = new Manufacture(new Inventory());
        var window = new ManufactureControl(list, (_, _) => null);
        ManufactureTestList.Open(list);
        ManufactureTestList.Answer(list, list.Step(1, static _ => false)!);

        return window;
    }
}
