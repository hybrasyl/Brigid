#region
using System.Reflection;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-186: the movable inventory window. The window drags by its title row and stays on the screen; the content in
///     its window form shows 4 of the 8 rows with a scroll bar, the wheel, H and E; the switch keeps one of the panel and the
///     window open, places the window, and remembers it open and where; the window hides with the new HUD and comes back.
/// </summary>
[Collection("FontEngine")]
public class MovableInventoryTests : IDisposable
{
    private readonly List<IDisposable> Owned = [];

    public MovableInventoryTests() => FontEngine.Initialize(0);

    public void Dispose()
    {
        foreach (var owned in Owned)
            owned.Dispose();
    }

    private static IconTexture? FakeIcon(ushort sprite, DisplayColor color) => new IconTexture(null!, sprite, (int)color);

    //the world screen root: the area that the window stays inside
    private UIPanel NewScreen()
    {
        var screen = new UIPanel { Name = "screen" };
        screen.SetBounds(new Rectangle(0, 0, 640, 480));
        Owned.Add(screen);

        return screen;
    }

    private static HudFloatingWindow NewWindow(bool docks = true)
        => new("movable_inventory_window", "Inventory", MainHudLayout.MovableInventorySize, docks, MainHudLayout.MovableInventoryTitleClear);

    private InventoryWindowControl NewContent(InventoryForm form = InventoryForm.Window)
    {
        var items = new Inventory();
        items.SetSlot(1, 100, DisplayColor.Default, "Apple", true, 3, 0, 0);
        items.SetSlot(40, 200, DisplayColor.Default, "Sword", false, 1, 1000, 900);
        var content = new InventoryWindowControl(items, new PlayerAttributes(), FakeIcon, form: form);
        content.SetBounds(form == InventoryForm.Window
            ? new Rectangle(0, 0, MainHudLayout.MovableInventorySize.X, MainHudLayout.MovableInventorySize.Y)
            : new Rectangle(0, 0, 298, 311));
        Owned.Add(content);

        return content;
    }

    private (HudFloatingWindow Window, InventoryWindowControl Content) NewOpenWindow(UIPanel screen)
    {
        var window = NewWindow();
        var content = NewContent();
        window.SetContent(content);
        screen.AddChild(window);
        window.MoveTo(new Point(100, 100));
        window.Visible = true;

        return (window, content);
    }

    private static T Child<T>(UIPanel panel, string name) where T : UIElement => (T)panel.Children.Single(child => child.Name == name);

    //the clip rectangles that a draw computes, which a hit test reads; the tests draw nothing
    private static void ComputeClips(UIElement element)
    {
        typeof(UIElement).GetMethod("UpdateClipRect", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(element, null);

        if (element is UIPanel panel)
            foreach (var child in panel.Children)
                ComputeClips(child);
    }

    private static void Press(UIElement target, int x, int y) => target.OnMouseDown(new MouseDownEvent { ScreenX = x, ScreenY = y, Button = MouseButton.Left });

    // the window

    [Theory]
    [InlineData(100, 100, 100, 100)]
    [InlineData(-20, 50, 0, 50)]
    [InlineData(600, 450, 354, 301)]
    [InlineData(-5, -5, 0, 0)]
    public void ThePlaceIsKeptInsideTheArea(int x, int y, int expectedX, int expectedY)
        => Assert.Equal(new Point(expectedX, expectedY), HudFloatingWindow.Clamp(new Point(x, y), new Point(286, 179), new Point(640, 480)));

    [Fact]
    public void AWindowLargerThanTheAreaGoesToItsTopLeft()
        => Assert.Equal(Point.Zero, HudFloatingWindow.Clamp(new Point(50, 50), new Point(700, 500), new Point(640, 480)));

    [Fact]
    public void TheWindowIsTheContentAndTheFramePaddingAndHasADockButtonWhenItDocks()
    {
        var window = NewWindow();
        Owned.Add(window);

        Assert.Equal(MainHudLayout.MovableInventorySize.X + 2 * HudFloatingWindow.PADDING, window.Width);
        Assert.Equal(MainHudLayout.MovableInventorySize.Y + 2 * HudFloatingWindow.PADDING, window.Height);
        Assert.NotNull(window.DockButton);
        Assert.Equal(ThemeRoles.IconPanelDock, window.DockButton!.Role);

        var fixedWindow = NewWindow(docks: false);
        Owned.Add(fixedWindow);

        Assert.Null(fixedWindow.DockButton);
    }

    [Fact]
    public void ADragOfTheTitleRowMovesTheWindowAndReportsTheNewPlace()
    {
        var screen = NewScreen();
        var (window, _) = NewOpenWindow(screen);
        var moved = new List<Point>();
        window.Moved += moved.Add;

        Press(window, window.ScreenX + 150, window.ScreenY + HudFloatingWindow.PADDING + 5);
        window.OnMouseMove(new MouseMoveEvent { ScreenX = window.ScreenX + 180, ScreenY = window.ScreenY + HudFloatingWindow.PADDING + 25 });

        Assert.True(window.IsDragging);
        Assert.Equal(new Point(130, 120), new Point(window.X, window.Y));
        Assert.Empty(moved);

        window.OnMouseUp(new MouseUpEvent());

        Assert.False(window.IsDragging);
        Assert.Equal([new Point(130, 120)], moved);
    }

    [Fact]
    public void ADragPastTheEdgeStopsAtTheEdge()
    {
        var screen = NewScreen();
        var (window, _) = NewOpenWindow(screen);

        Press(window, window.ScreenX + 150, window.ScreenY + HudFloatingWindow.PADDING + 5);
        window.OnMouseMove(new MouseMoveEvent { ScreenX = 2000, ScreenY = -500 });

        Assert.Equal(new Point(640 - window.Width, 0), new Point(window.X, window.Y));
    }

    [Fact]
    public void APressUnderTheTitleRowDoesNotMoveTheWindow()
    {
        var screen = NewScreen();
        var (window, _) = NewOpenWindow(screen);

        Press(window, window.ScreenX + 150, window.ScreenY + HudFloatingWindow.PADDING + HudFloatingWindow.TITLE_HEIGHT + 4);
        window.OnMouseMove(new MouseMoveEvent { ScreenX = window.ScreenX + 200, ScreenY = window.ScreenY + 200 });

        Assert.False(window.IsDragging);
        Assert.Equal(new Point(100, 100), new Point(window.X, window.Y));
    }

    //the content lets a press on its background through, so the title row reaches the window, and a button stays a button
    [Fact]
    public void APressOnTheTitleRowReachesTheWindowAndAButtonStaysAButton()
    {
        var screen = NewScreen();
        var (window, content) = NewOpenWindow(screen);
        var titleY = window.ScreenY + HudFloatingWindow.PADDING + 8;
        ComputeClips(screen);

        Assert.True(content.IsPassThrough);
        Assert.Same(window, InputDispatcher.HitTest(screen, window.ScreenX + window.Width / 2, titleY));
        Assert.Same(content.CompactButton, InputDispatcher.HitTest(screen, content.CompactButton.ScreenX + 2, content.CompactButton.ScreenY + 2));
        Assert.Same(window.DockButton, InputDispatcher.HitTest(screen, window.DockButton!.ScreenX + 2, window.DockButton.ScreenY + 2));
    }

    [Fact]
    public void AWheelTurnOnTheWindowMovesTheRowsAndStopsThere()
    {
        var screen = NewScreen();
        var (window, content) = NewOpenWindow(screen);
        var turn = new MouseScrollEvent { Delta = -1 };

        window.OnMouseScroll(turn);

        Assert.Equal(1, content.FirstRowShown);
        Assert.True(turn.Handled);
    }

    [Fact]
    public void XAndTheDockButtonRaiseTheirEvents()
    {
        var window = NewWindow();
        Owned.Add(window);
        var events = new List<string>();
        window.CloseRequested += () => events.Add("close");
        window.DockRequested += () => events.Add("dock");

        Child<TextButton>(window, "close").OnClick(new ClickEvent { Button = MouseButton.Left });
        window.DockButton!.OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.Equal(["close", "dock"], events);
    }

    // the window form of the content

    [Fact]
    public void TheWindowLayoutFitsItsInsideWithNoOverlap()
    {
        var size = MainHudLayout.MovableInventorySize;
        var layout = MainHudLayout.MovableInventoryIn(size.X, size.Y);
        Rectangle[] titleRow = [layout.QuestItems, layout.Currency, layout.Compact, layout.Home, layout.End];
        Rectangle[] bottomLine = [layout.WeightIcon, layout.Weight, layout.Gold, layout.GoldBag];

        Assert.True(layout.QuestItems.X >= 2 * HudFloatingWindow.TITLE_BUTTON_SIZE, "Q is over the window's X or dock button");
        Assert.Equal(size.X, layout.End.Right);

        for (var i = 1; i < titleRow.Length; i++)
            Assert.True(titleRow[i - 1].Right <= titleRow[i].X);

        for (var i = 1; i < bottomLine.Length; i++)
            Assert.True(bottomLine[i - 1].Right <= bottomLine[i].X);

        var lastShown = layout.SlotAt(MainHudLayout.MOVABLE_INVENTORY_ROWS_SHOWN * MainHudLayout.INVENTORY_COLUMNS - 1);
        Assert.True(lastShown.Right < layout.ScrollBar.X);
        Assert.True(layout.ScrollBar.Right <= size.X);
        Assert.True(lastShown.Bottom <= layout.Weight.Y);
        Assert.Equal(size.Y, layout.Weight.Bottom);
        Assert.Equal(MainHudLayout.MOVABLE_INVENTORY_ROWS_SHOWN, layout.RowsShown);
    }

    [Fact]
    public void TheTitleOfTheWindowIsClearOfTheButtonsOfTheContent()
    {
        var window = NewWindow();
        var content = NewContent();
        window.SetContent(content);
        Owned.Add(window);
        var title = Child<UILabel>(window, "title");
        var left = window.ContentBounds.X + content.CurrencyButton.X + content.CurrencyButton.Width;
        var right = window.ContentBounds.X + content.CompactButton.X;

        Assert.True(title.X >= left, "the title reaches the coin button");
        Assert.True(title.X + title.Width <= right, "the title reaches C");
        Assert.Equal(window.Width - title.X - title.Width, title.X);
    }

    [Fact]
    public void TheWindowFormShowsTheFirstFourRows()
    {
        var content = NewContent();

        Assert.All(content.SlotControls.Take(32), slot => Assert.True(slot.Visible));
        Assert.All(content.SlotControls.Skip(32), slot => Assert.False(slot.Visible));
        Assert.Equal(new Rectangle(0, 18, 32, 32), new Rectangle(content.SlotControls[0].X, content.SlotControls[0].Y, 32, 32));
        Assert.NotNull(content.RowScrollBar);
    }

    [Fact]
    public void TheWheelMovesTheRowsOneAtATimeAndTheSlotsMoveUp()
    {
        var content = NewContent();

        content.OnMouseScroll(new MouseScrollEvent { Delta = -1 });

        Assert.Equal(1, content.FirstRowShown);
        Assert.False(content.SlotControls[0].Visible);
        Assert.True(content.SlotControls[32].Visible);
        Assert.Equal(0, content.SlotControls[8].X);
        Assert.Equal(18, content.SlotControls[8].Y);

        content.OnMouseScroll(new MouseScrollEvent { Delta = 1 });

        Assert.Equal(0, content.FirstRowShown);
    }

    [Fact]
    public void HAndEGoToTheFirstAndTheLastRowsAndAreEnabledOnlyWhenTheyMove()
    {
        var content = NewContent();

        Assert.False(content.HomeButton.Enabled);
        Assert.True(content.EndButton.Enabled);

        content.EndButton.OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.Equal(MainHudLayout.INVENTORY_ROWS - MainHudLayout.MOVABLE_INVENTORY_ROWS_SHOWN, content.FirstRowShown);
        Assert.True(content.HomeButton.Enabled);
        Assert.False(content.EndButton.Enabled);

        content.HomeButton.OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.Equal(0, content.FirstRowShown);
    }

    [Fact]
    public void AHoveredSlotThatScrollsAwayEndsTheHover()
    {
        var content = NewContent();
        var hovers = new List<byte?>();
        content.HoverChanged += hovers.Add;

        content.SlotControls[0].OnMouseEnter();
        content.OnMouseScroll(new MouseScrollEvent { Delta = -1 });

        Assert.Null(content.HoveredSlot);
        Assert.Equal([(byte?)1, null], hovers);
    }

    [Fact]
    public void ThePanelFormShowsEveryRowAndDoesNotScroll()
    {
        var content = NewContent(InventoryForm.Panel);
        var turn = new MouseScrollEvent { Delta = -1 };

        content.OnMouseScroll(turn);

        Assert.All(content.SlotControls, slot => Assert.True(slot.Visible));
        Assert.Equal(0, content.FirstRowShown);
        Assert.False(turn.Handled);
        Assert.False(content.HomeButton.Enabled);
        Assert.False(content.EndButton.Enabled);
        Assert.Null(content.RowScrollBar);
    }

    // the slim scroll bar

    //the window bar counts from the top: offset 0 puts the thumb at the top, the last offset at the bottom
    [Fact]
    public void AWindowBarPutsTheThumbAtTheTopAtOffsetZero()
    {
        var model = new Brigid.Controls.Scrolling.ScrollModel();
        var bar = new HudScrollBar(model, new Rectangle(0, 0, 8, 100), ThemeRoles.HudWindowScrollTrack, ThemeRoles.HudWindowScrollThumb);
        Owned.Add(bar);

        model.SetMetrics(8, 4);

        Assert.Equal((0, 50), bar.ThumbPlace);

        model.ScrollToEnd();

        Assert.Equal((50, 50), bar.ThumbPlace);
    }

    //the chat box bar counts from the bottom: offset 0 (the newest entry) puts the thumb at the bottom
    [Fact]
    public void AnInvertedBarPutsTheThumbAtTheBottomAtOffsetZero()
    {
        var model = new Brigid.Controls.Scrolling.ScrollModel { Inverted = true };
        var bar = new HudScrollBar(model, new Rectangle(0, 0, 8, 100), ThemeRoles.HudChatScrollTrack, ThemeRoles.HudChatScrollThumb);
        Owned.Add(bar);

        model.SetMetrics(8, 4);

        Assert.Equal((50, 50), bar.ThumbPlace);
    }

    //a bar shorter than the least thumb threw: the clamp had its least size above its largest
    [Fact]
    public void ABarShorterThanTheLeastThumbIsAllThumb()
    {
        var model = new Brigid.Controls.Scrolling.ScrollModel();
        var bar = new HudScrollBar(model, new Rectangle(0, 0, 8, 4), ThemeRoles.HudWindowScrollTrack, ThemeRoles.HudWindowScrollThumb);
        Owned.Add(bar);

        model.SetMetrics(8, 4);

        Assert.Equal((0, 4), bar.ThumbPlace);
    }

    // the switch

    private (MovableInventorySwitch Switch, HudWindowHost Windows, HudFloatingWindow Window, List<string> Saves) NewSwitch(
        bool open = false,
        (int X, int Y)? place = null)
    {
        var screen = NewScreen();
        var windows = new HudWindowHost(new HudTooltip());
        var window = NewWindow();
        window.SetContent(NewContent());
        screen.AddChild(window);
        var inventorySwitch = new MovableInventorySwitch(windows, window, open, place);
        var saves = new List<string>();
        inventorySwitch.SettingsChanged += () => saves.Add($"{inventorySwitch.RemembersOpen} {inventorySwitch.Place}");

        return (inventorySwitch, windows, window, saves);
    }

    private static bool PanelOpen(HudWindowHost windows) => windows.PanelFor(HudWindows.Inventory).Visible;

    [Fact]
    public void FloatClosesThePanelAndOpensTheWindowAtTheCentreOfTheWorld()
    {
        var (inventorySwitch, windows, window, saves) = NewSwitch();
        windows.Open(HudWindows.Inventory);

        inventorySwitch.Float();

        Assert.False(PanelOpen(windows));
        Assert.True(window.Visible);
        Assert.Equal(MovableInventorySwitch.PlaceFor(null, new Point(window.Width, window.Height)), new Point(window.X, window.Y));
        Assert.True(inventorySwitch.RemembersOpen);
        Assert.Equal(["True "], saves);
    }

    [Fact]
    public void TheCentreOfTheWorldCentresTheWindowInTheWorldArea()
    {
        var place = MovableInventorySwitch.PlaceFor(null, new Point(286, 179));

        Assert.Equal(MainHudLayout.World.Center.X, place.X + 286 / 2);
        Assert.Equal(MainHudLayout.World.Center.Y, place.Y + 179 / 2);
    }

    [Fact]
    public void TheWindowOpensAtItsSavedPlaceKeptOnTheScreen()
    {
        var (inventorySwitch, _, window, _) = NewSwitch(place: (900, 40));

        inventorySwitch.Float();

        Assert.Equal(new Point(640 - window.Width, 40), new Point(window.X, window.Y));
    }

    [Fact]
    public void DockClosesTheWindowAndOpensThePanel()
    {
        var (inventorySwitch, windows, window, saves) = NewSwitch();
        inventorySwitch.Float();

        inventorySwitch.Dock();

        Assert.False(window.Visible);
        Assert.True(PanelOpen(windows));
        Assert.False(inventorySwitch.RemembersOpen);
        Assert.Equal(["True ", "False "], saves);
    }

    [Fact]
    public void CloseClosesTheWindowAndLeavesThePanelClosed()
    {
        var (inventorySwitch, windows, window, _) = NewSwitch();
        var hidden = 0;
        inventorySwitch.WindowHidden += () => hidden++;
        inventorySwitch.Float();

        Assert.True(inventorySwitch.Close());
        Assert.False(window.Visible);
        Assert.False(PanelOpen(windows));
        Assert.Equal(1, hidden);
        Assert.False(inventorySwitch.Close());
    }

    [Fact]
    public void AMoveOfTheWindowIsRemembered()
    {
        var (inventorySwitch, _, window, saves) = NewSwitch();
        inventorySwitch.Float();

        Press(window, window.ScreenX + 150, window.ScreenY + HudFloatingWindow.PADDING + 5);
        window.OnMouseMove(new MouseMoveEvent { ScreenX = window.ScreenX + 160, ScreenY = window.ScreenY + HudFloatingWindow.PADDING + 15 });
        window.OnMouseUp(new MouseUpEvent());

        Assert.Equal((window.X, window.Y), inventorySwitch.Place);
        Assert.Equal($"True ({window.X}, {window.Y})", saves[^1]);
    }

    //at the start the window opens when the settings have it open, with no shown event: the new hud may not show yet
    [Fact]
    public void ARememberedWindowOpensAtTheStartAtItsPlace()
    {
        var (inventorySwitch, _, window, saves) = NewSwitch(open: true, place: (40, 60));
        var shown = 0;
        inventorySwitch.WindowShown += () => shown++;

        inventorySwitch.Restore();

        Assert.True(window.Visible);
        Assert.Equal(new Point(40, 60), new Point(window.X, window.Y));
        Assert.Equal(0, shown);
        Assert.Empty(saves);
    }

    [Fact]
    public void AWindowThatIsNotRememberedOpenStaysClosedAtTheStart()
    {
        var (inventorySwitch, _, window, _) = NewSwitch(open: false);

        inventorySwitch.Restore();

        Assert.False(window.Visible);
    }

    [Fact]
    public void ARememberedWindowDoesNotOpenOverTheOpenPanel()
    {
        var (inventorySwitch, windows, window, _) = NewSwitch(open: true);
        windows.Open(HudWindows.Inventory);

        inventorySwitch.Restore();

        Assert.False(window.Visible);
    }

    //a click on the title row with no move saves nothing
    [Fact]
    public void AClickOnTheTitleRowWithNoMoveReportsNoMove()
    {
        var screen = NewScreen();
        var (window, _) = NewOpenWindow(screen);
        var moved = 0;
        window.Moved += _ => moved++;

        Press(window, window.ScreenX + 150, window.ScreenY + HudFloatingWindow.PADDING + 5);
        window.OnMouseUp(new MouseUpEvent());

        Assert.Equal(0, moved);
    }

    //one notch moves a slot that still shows under the pointer: the slot under it is another one, so the hover ends
    [Fact]
    public void AWheelTurnEndsTheHoverOfASlotThatStillShows()
    {
        var content = NewContent();
        var hovers = new List<byte?>();
        content.HoverChanged += hovers.Add;

        content.SlotControls[8].OnMouseEnter();
        content.OnMouseScroll(new MouseScrollEvent { Delta = -1 });

        Assert.True(content.SlotControls[8].Visible);
        Assert.Null(content.HoveredSlot);
        Assert.Equal(2, hovers.Count);
        Assert.Null(hovers[^1]);
    }

    //the list is centred over its window and moved in when that puts it off the screen: the window can be at an edge
    [Theory]
    [InlineData(0)]
    [InlineData(301)]
    public void TheListsOverTheWindowStayOnTheScreen(int windowY)
    {
        var modal = new InventoryListModal();
        Owned.Add(modal);

        modal.Open(InventoryListKind.Currency, [], new Rectangle(100, windowY, 286, 179));

        Assert.True(modal.Y >= 0, $"the list is {-modal.Y} px above the screen");
        Assert.True(modal.Y + modal.Height <= ChaosGame.VIRTUAL_HEIGHT, "the list is under the screen");
    }

    //a window bar counts from the top: a click on the track under the thumb moves one page down, and a drag of the thumb
    //to the bottom moves to the last offset
    [Fact]
    public void AWindowBarPagesDownAndDragsToTheEnd()
    {
        var model = new Brigid.Controls.Scrolling.ScrollModel();
        var bar = new HudScrollBar(model, new Rectangle(0, 0, 8, 100), ThemeRoles.HudWindowScrollTrack, ThemeRoles.HudWindowScrollThumb);
        Owned.Add(bar);
        model.SetMetrics(12, 4);

        bar.OnMouseDown(new MouseDownEvent { ScreenX = 2, ScreenY = 90, Button = MouseButton.Left });

        Assert.Equal(4, model.Offset);

        var thumb = Child<UIPanel>(bar, "thumb");
        thumb.OnMouseDown(new MouseDownEvent { ScreenX = 2, ScreenY = thumb.ScreenY + 1, Button = MouseButton.Left });
        thumb.OnMouseMove(new MouseMoveEvent { ScreenX = 2, ScreenY = 200 });
        thumb.OnMouseUp(new MouseUpEvent());

        Assert.Equal(model.Max, model.Offset);
    }
}
