#region
using System.Reflection;
using Brigid.Controls.Components;
using Brigid.Controls.World.Hud;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Popups;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Systems.Keybinds;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>BRIG-216: the chat box that the player moves, focused chat, and the emotes of the emote keys.</summary>
[Collection("FontEngine")]
public sealed class FocusedChatTests : IDisposable
{
    private readonly List<UIElement> Owned = [];

    public FocusedChatTests() => FontEngine.Initialize(0);

    public void Dispose()
    {
        foreach (var owned in Owned)
            owned.Dispose();
    }

    private MainHudControl NewHud()
    {
        var classic = DispatchProxy.Create<IWorldHud, ButtonTooltipTests.NoHud>();
        var hud = new MainHudControl(classic, attributes: new PlayerAttributes(), chat: new Chat());
        Owned.Add(hud);

        return hud;
    }

    private ChatBoxControl NewBox(Point? place = null, Chat? log = null)
    {
        var box = new ChatBoxControl(log ?? new Chat(), place);
        Owned.Add(box);

        return box;
    }

    private static Rectangle BoundsOf(UIElement element) => new(element.X, element.Y, element.Width, element.Height);

    //drags the box by its tab row, from a point of the row to that point moved by the offset
    private static void DragRow(ChatBoxControl box, Point by)
    {
        var row = box.TabRow;
        var start = new Point(row.ScreenX + 1, row.ScreenY + 1);

        row.OnMouseDown(new MouseDownEvent { Button = MouseButton.Left, ScreenX = start.X, ScreenY = start.Y });
        row.OnMouseMove(new MouseMoveEvent { ScreenX = start.X + by.X, ScreenY = start.Y + by.Y });
        row.OnMouseUp(new MouseUpEvent { Button = MouseButton.Left, ScreenX = start.X + by.X, ScreenY = start.Y + by.Y });
    }

    //--- the layout ---

    //the parts of focused chat are where the layer "(X) Focused Chat" has them
    [Fact]
    public void FocusedChatHasThePlacesOfTheWireframe()
    {
        Assert.Equal(new Rectangle(4, 24, 632, 282), MainHudLayout.FocusedWorld);
        Assert.Equal(new Rectangle(0, 306, 640, 174), MainHudLayout.FocusedChat);
        Assert.Equal(new Rectangle(0, 306, 640, 14), MainHudLayout.FocusedChatInput);
        Assert.Equal(new Rectangle(4, 326, 632, 132), MainHudLayout.FocusedChatFrame);

        Assert.Equal(new Rectangle(2, 462, 16, 16), MainHudLayout.FocusedWindowButtonAt(0));
        Assert.Equal(new Rectangle(20, 462, 16, 16), MainHudLayout.FocusedWindowButtonAt(1));
        Assert.Equal([580, 600, 620], Enumerable.Range(0, 3).Select(i => MainHudLayout.FocusedButtonAt(i).X));
        Assert.All(Enumerable.Range(0, 3), i => Assert.Equal(new Point(18, 12), MainHudLayout.FocusedButtonAt(i).Size));

        //the window buttons end before the tabs, and the tabs before the buttons at the right
        Assert.True(MainHudLayout.FocusedWindowButtonAt(HudWindows.All.Length - 1).Right < MainHudLayout.FocusedChatRow.X);
        Assert.True(MainHudLayout.FocusedChatRow.Right <= MainHudLayout.FocusedButtonAt(0).X);

        //each part of the bottom row ends 2 px above the bottom of the screen
        Assert.Equal(478, MainHudLayout.FocusedWindowButtonAt(0).Bottom);
        Assert.Equal(478, MainHudLayout.FocusedButtonAt(0).Bottom);
        Assert.Equal(478, MainHudLayout.FocusedChatRow.Bottom - MainHudLayout.CHAT_ROW_PAD);
        Assert.Equal(638, MainHudLayout.FocusedButtonAt(2).Right);

        //the toasts rise from the bottom of the focused world
        Assert.Equal(MainHudLayout.FocusedWorld.Bottom, MainHudLayout.FocusedToastStack.Bottom);
    }

    [Fact]
    public void TheMaxButtonIsBesideTheHideButtonAndTheTabsEndBeforeIt()
    {
        Assert.Equal(MainHudLayout.ChatHideButton.Y, MainHudLayout.ChatMaxButton.Y);
        Assert.True(MainHudLayout.ChatMaxButton.Right < MainHudLayout.ChatHideButton.X);
        Assert.True(MainHudLayout.CHAT_ROW_PAD + MainHudLayout.ChatTabRowWidth < MainHudLayout.ChatMaxButton.X);
    }

    //the parts of each state of the box, as data: the bounds on the screen, the rest in the box
    [Fact]
    public void EachStateOfTheBoxHasItsParts()
    {
        var place = new Point(100, 50);
        var shown = MainHudLayout.ChatBoxIn(focused: false, collapsed: false, inputFocused: false, place, MainHudLayout.ChatBar);
        var typing = MainHudLayout.ChatBoxIn(focused: false, collapsed: false, inputFocused: true, place, MainHudLayout.ChatBar);
        var hidden = MainHudLayout.ChatBoxIn(focused: false, collapsed: true, inputFocused: false, place, MainHudLayout.ChatBar);
        var focused = MainHudLayout.ChatBoxIn(focused: true, collapsed: true, inputFocused: false, place, MainHudLayout.ChatBar);

        Assert.Equal(new Rectangle(place, MainHudLayout.ChatBox.Size), shown.Bounds);
        Assert.Equal(MainHudLayout.ChatShownRow, shown.Row);
        Assert.True(typing.LineArea < shown.LineArea);
        Assert.Equal(MainHudLayout.ChatBar, hidden.Bounds);
        Assert.Equal(new Rectangle(0, 0, 632, 19), hidden.Frame);
        Assert.True(hidden.Frame.Contains(hidden.Input));
        Assert.True(hidden.Frame.Contains(hidden.Hide));
        Assert.True(hidden.Input.Right < hidden.Hide.X);

        Assert.Equal(MainHudLayout.FocusedChat, focused.Bounds);
        Assert.Equal(new Rectangle(0, 0, 640, 14), focused.Input);
        Assert.Equal(new Rectangle(4, 20, 632, 132), focused.Frame);
        Assert.Equal(focused.Log.Height, focused.LineArea);
        Assert.Equal(3, focused.Buttons.Count);
    }

    //--- the drag ---

    [Fact]
    public void AnElementStaysInItsArea()
    {
        var area = new Rectangle(4, 24, 632, 347);

        Assert.Equal(new Point(4, 24), PlaceDrag.Clamp(new Point(-50, -50), new Point(248, 118), area));
        Assert.Equal(new Point(636 - 248, 371 - 118), PlaceDrag.Clamp(new Point(900, 900), new Point(248, 118), area));
        Assert.Equal(new Point(100, 100), PlaceDrag.Clamp(new Point(100, 100), new Point(248, 118), area));
        Assert.Equal(new Point(4, 24), PlaceDrag.Clamp(new Point(100, 100), new Point(700, 500), area));
    }

    //a drag on the tab row moves the box, and its release says where; the box stays in the world
    [Fact]
    public void ADragOnTheTabRowMovesTheBoxInTheWorld()
    {
        var box = NewBox();
        var moves = new List<Point>();
        box.Moved += moves.Add;

        DragRow(box, new Point(40, -100));

        var expected = MainHudLayout.ChatBox.Location + new Point(40, -100);
        Assert.Equal(expected, box.Place);
        Assert.Equal(expected, new Point(box.X, box.Y));
        Assert.Equal([expected], moves);

        DragRow(box, new Point(-2000, 2000));
        Assert.Equal(new Point(MainHudLayout.World.X, ChaosGame.VIRTUAL_HEIGHT - MainHudLayout.ChatBox.Height), box.Place);
    }

    //the box goes over the bottom area too, and draws over its parts (the hotbar and the meters), under the panels
    [Fact]
    public void TheBoxMovesOverTheBottomAreaAndDrawsOverIt()
    {
        var box = NewBox();

        DragRow(box, new Point(0, 100));

        Assert.Equal(MainHudLayout.ChatBox.Location + new Point(0, 100), box.Place);
        Assert.True(box.Place.Y + MainHudLayout.ChatBox.Height > MainHudLayout.World.Bottom);

        var hud = NewHud();
        var children = hud.Children.ToList();
        Assert.True(children.IndexOf(hud.ChatBox) > children.IndexOf(hud.HotbarStrip));
        Assert.True(children.IndexOf(hud.ChatBox) < children.IndexOf(hud.Windows.Panels.First()));
    }

    //a right click on the hide button or the max button puts the box back at its default place and saves it; at the
    //default place it saves nothing
    [Theory]
    [InlineData("hide_button")]
    [InlineData("max_button")]
    public void ARightClickOnHideOrMaxResetsThePlace(string button)
    {
        var box = NewBox(new Point(200, 300));
        var moves = new List<Point>();
        box.Moved += moves.Add;

        var control = box.FindChild<Brigid.Controls.Generic.IconButton>(button)!;
        Assert.Equal("Right click: reset place", control.TooltipLines!()[^1].Text);

        RightClick(control);

        Assert.Equal(MainHudLayout.ChatBox.Location, box.Place);
        Assert.Equal(MainHudLayout.ChatBox.Location, new Point(box.X, box.Y));
        Assert.Equal([MainHudLayout.ChatBox.Location], moves);

        RightClick(box.FindChild<Brigid.Controls.Generic.IconButton>(button)!);
        Assert.Single(moves);
    }

    //a drag that the dispatcher stops (the box hides mid-drag) keeps the place that it reached, and saves it
    [Fact]
    public void AStoppedDragSavesThePlaceThatItReached()
    {
        var box = NewBox();
        var moves = new List<Point>();
        box.Moved += moves.Add;
        var row = box.TabRow;
        var start = new Point(row.ScreenX + 1, row.ScreenY + 1);

        row.OnMouseDown(new MouseDownEvent { Button = MouseButton.Left, ScreenX = start.X, ScreenY = start.Y });
        row.OnMouseMove(new MouseMoveEvent { ScreenX = start.X + 20, ScreenY = start.Y - 20 });
        row.ResetInteractionState();

        Assert.Equal([MainHudLayout.ChatBox.Location + new Point(20, -20)], moves);
        Assert.False(box.IsDragging);
    }

    [Fact]
    public void AClickOnTheTabRowSavesNothing()
    {
        var box = NewBox();
        var moves = 0;
        box.Moved += _ => moves++;

        DragRow(box, Point.Zero);

        Assert.Equal(0, moves);
        Assert.Equal(MainHudLayout.ChatBox.Location, box.Place);
    }

    //the bar of a hidden box has one place; the box shows again at its own place, also after a reset of that place
    [Fact]
    public void AHiddenBoxKeepsItsPlaceAndItsBarDoesNotMove()
    {
        var box = NewBox(new Point(200, 60));
        box.SetCollapsed(true);
        Assert.Equal(MainHudLayout.ChatBar, BoundsOf(box));

        box.SetCollapsed(false);
        Assert.Equal(new Rectangle(new Point(200, 60), MainHudLayout.ChatBox.Size), BoundsOf(box));

        box.SetCollapsed(true);
        box.ResetPlace();
        Assert.Equal(MainHudLayout.ChatBar, BoundsOf(box));

        box.SetCollapsed(false);
        Assert.Equal(MainHudLayout.ChatBox, BoundsOf(box));
    }

    //F in the middle of a drag: the place that the drag reached is saved, not the place of the bar
    [Fact]
    public void AHideDuringADragSavesThePlaceThatItReached()
    {
        var box = NewBox();
        var moves = new List<Point>();
        box.Moved += moves.Add;
        var row = box.TabRow;
        var start = new Point(row.ScreenX + 1, row.ScreenY + 1);

        row.OnMouseDown(new MouseDownEvent { Button = MouseButton.Left, ScreenX = start.X, ScreenY = start.Y });
        row.OnMouseMove(new MouseMoveEvent { ScreenX = start.X + 20, ScreenY = start.Y - 20 });
        box.SetCollapsed(true);
        row.OnMouseMove(new MouseMoveEvent { ScreenX = start.X + 90, ScreenY = start.Y - 90 });
        row.OnMouseUp(new MouseUpEvent { Button = MouseButton.Left, ScreenX = start.X + 90, ScreenY = start.Y - 90 });

        var expected = MainHudLayout.ChatBox.Location + new Point(20, -20);
        Assert.Equal([expected], moves);
        Assert.Equal(expected, box.Place);
        Assert.Equal(MainHudLayout.ChatBar, BoundsOf(box));
    }

    //a press on the row moves nothing, so a hide during it saves no place
    [Fact]
    public void AHideDuringAPressSavesNoPlace()
    {
        var box = NewBox();
        var moves = 0;
        box.Moved += _ => moves++;
        var row = box.TabRow;

        row.OnMouseDown(new MouseDownEvent { Button = MouseButton.Left, ScreenX = row.ScreenX + 1, ScreenY = row.ScreenY + 1 });
        box.SetCollapsed(true);

        Assert.Equal(0, moves);
    }

    //an open compact panel draws over the bar, so the bar takes the free part beside it, and the show button stays in reach
    [Fact]
    public void TheBarOfAHiddenBoxStaysClearOfOneCompactPanel()
    {
        var hud = NewHud();
        hud.ChatBox.SetCollapsed(true);
        var button = hud.ChatBox.Children.Single(child => child.Name == "hide_button");
        var middle = () => new Point(button.ScreenX + button.Width / 2, button.ScreenY + button.Height / 2);

        hud.Windows.Open(HudWindows.Inventory);
        Assert.False(MainHudLayout.CompactRight.Intersects(BoundsOf(hud.ChatBox)));
        Assert.True(BoundsOf(hud.ChatBox).Contains(middle()));
        Assert.Equal(MainHudLayout.ChatBar.X, hud.ChatBox.X);

        hud.Windows.SwapSides();
        Assert.False(MainHudLayout.CompactLeft.Intersects(BoundsOf(hud.ChatBox)));
        Assert.True(BoundsOf(hud.ChatBox).Contains(middle()));
        Assert.Equal(MainHudLayout.ChatBar.Right, BoundsOf(hud.ChatBox).Right);

        hud.Windows.Close(HudWindows.Inventory);
        Assert.Equal(MainHudLayout.ChatBar, BoundsOf(hud.ChatBox));
    }

    //a shown box does not change with the panels, and its bar has the free place when it hides
    [Fact]
    public void ABoxThatHidesBesideAPanelTakesTheFreePart()
    {
        var hud = NewHud();
        var shown = BoundsOf(hud.ChatBox);

        hud.Windows.Open(HudWindows.Inventory);
        Assert.Equal(shown, BoundsOf(hud.ChatBox));

        hud.ChatBox.SetCollapsed(true);
        Assert.Equal(MainHudLayout.ChatBarBeside(leftOpen: false, rightOpen: true), BoundsOf(hud.ChatBox));

        hud.ChatBox.SetCollapsed(false);
        Assert.Equal(shown, BoundsOf(hud.ChatBox));
    }

    //the toasts rise from the top of the bar, and from the bottom of the focused world also when the box is hidden
    [Fact]
    public void TheToastsClearTheBarOfAHiddenBox()
    {
        var hud = NewHud();

        hud.ChatBox.SetCollapsed(true);
        Assert.Equal(MainHudLayout.ChatBarToastStack, BoundsOf(hud.Toasts));

        hud.SetChatFocused(true);
        Assert.Equal(MainHudLayout.FocusedToastStack, BoundsOf(hud.Toasts));

        hud.SetChatFocused(false);
        Assert.Equal(MainHudLayout.ChatBarToastStack, BoundsOf(hud.Toasts));

        hud.ChatBox.SetCollapsed(false);
        Assert.Equal(MainHudLayout.ToastStack, BoundsOf(hud.Toasts));
    }

    //the place that the player left the box at comes back, kept in the world and the bottom area; no place is the default place
    [Fact]
    public void TheBoxOpensAtItsPlaceInTheWorld()
    {
        Assert.Equal(MainHudLayout.ChatBox.Location, NewBox().Place);
        Assert.Equal(new Point(200, 60), NewBox(new Point(200, 60)).Place);
        Assert.Equal(new Point(MainHudLayout.World.Right - MainHudLayout.ChatBox.Width, MainHudLayout.World.Y), NewBox(new Point(5000, -5000)).Place);
        Assert.Equal(new Point(MainHudLayout.World.X, ChaosGame.VIRTUAL_HEIGHT - MainHudLayout.ChatBox.Height), NewBox(new Point(-5000, 5000)).Place);
    }

    //--- focused chat ---

    //max shows focused chat: the world ends above the input, the box takes the bottom area, and the parts of the bottom
    //area hide; Windowed puts each part back
    [Fact]
    public void MaxShowsFocusedChatAndWindowedTheNormalHud()
    {
        var hud = NewHud();
        var changes = new List<bool>();
        hud.ChatFocusChanged += changes.Add;
        UIElement[] parts = [hud.EffectBar, hud.HotbarStrip, hud.HealthBar, hud.ManaBar, hud.ExperienceBar, hud.Plate];

        Click(hud.ChatBox.MaximizeButton);

        Assert.True(hud.IsChatFocused);
        Assert.Equal(MainHudLayout.FocusedWorld, hud.ViewportBounds);
        Assert.Equal(MainHudLayout.FocusedChat, BoundsOf(hud.ChatBox));
        Assert.Equal(new Rectangle(0, 0, 640, 14), BoundsOf(hud.ChatBox.Input));
        Assert.Equal(MainHudLayout.FocusedChatLog with { Y = MainHudLayout.FocusedChatLog.Y - MainHudLayout.FocusedChat.Y }, BoundsOf(hud.ChatBox.View));
        Assert.All(parts, part => Assert.False(part.Visible));
        Assert.All(hud.ChatBox.FocusedChatButtons, button => Assert.True(button.Visible));
        Assert.Equal(MainHudLayout.FocusedButtonAt(0).Location, new Point(hud.ChatBox.FocusedChatButtons[0].ScreenX, hud.ChatBox.FocusedChatButtons[0].ScreenY));
        Assert.False(hud.ChatBox.MaximizeButton.Visible);
        Assert.Equal(MainHudLayout.FocusedWindowButtons, BoundsOf(hud.Windows.Row));
        Assert.Equal(new Point(16, 16), new Point(hud.Windows.ButtonOf(HudWindows.Inventory).Width, hud.Windows.ButtonOf(HudWindows.Inventory).Height));
        Assert.Equal(MainHudLayout.FocusedToastStack, BoundsOf(hud.Toasts));

        Click(hud.ChatBox.FocusedChatButtons[2]);

        Assert.False(hud.IsChatFocused);
        Assert.Equal(MainHudLayout.World, hud.ViewportBounds);
        Assert.Equal(MainHudLayout.ChatBox, BoundsOf(hud.ChatBox));
        Assert.Equal(MainHudLayout.ChatInput, BoundsOf(hud.ChatBox.Input));
        Assert.Equal(MainHudLayout.ChatLog, BoundsOf(hud.ChatBox.View));
        Assert.All(parts, part => Assert.True(part.Visible));
        Assert.All(hud.ChatBox.FocusedChatButtons, button => Assert.False(button.Visible));
        Assert.Equal(MainHudLayout.WindowButtons, BoundsOf(hud.Windows.Row));
        Assert.Equal(MainHudLayout.ToastStack, BoundsOf(hud.Toasts));
        Assert.Equal([true, false], changes);
        UiAssert.NamedTree(hud);
    }

    //the tab, the scroll position and the lines stay across the change; the windowed box keeps its place
    [Fact]
    public void TheTabTheScrollAndThePlaceStay()
    {
        var log = new Chat();

        for (var i = 0; i < 60; i++)
            log.Add(ChatChannel.System, $"line {i}", Color.White);

        var box = NewBox(new Point(120, 80), log);
        box.Select(ChatTab.System.Name);
        box.View.Refresh();
        box.Scroll(5);
        var below = box.View.Window.EntriesBelow;

        box.SetFocused(true);
        box.View.Refresh();

        Assert.Equal(ChatTab.System.Name, box.SelectedTabName);
        Assert.Equal(below, box.View.Window.EntriesBelow);
        Assert.True(box.View.ShownText.Count() > MainHudLayout.ChatLog.Height / TextRenderer.CHAR_HEIGHT);

        box.SetFocused(false);

        Assert.Equal(new Point(120, 80), new Point(box.X, box.Y));
        Assert.Equal(ChatTab.System.Name, box.SelectedTabName);
        Assert.Equal(below, box.View.Window.EntriesBelow);
    }

    //F does not hide the focused box, and Shift+F only selects System; a hidden windowed box shows its lines in focused
    //chat, and is hidden again after
    [Fact]
    public void FocusedChatDoesNotHideTheBox()
    {
        var hud = NewHud();
        hud.ChatBox.SetCollapsed(true);

        hud.SetChatFocused(true);
        Assert.True(hud.ChatBox.View.Visible);

        hud.HandleTabActivation(HudTab.Chat, shift: false);
        hud.HandleTabActivation(HudTab.Chat, shift: true);
        Assert.True(hud.ChatBox.View.Visible);
        Assert.True(hud.ChatBox.IsCollapsed);
        Assert.Equal(ChatTab.System.Name, hud.ChatBox.SelectedTabName);

        hud.SetChatFocused(false);
        Assert.False(hud.ChatBox.View.Visible);
    }

    [Fact]
    public void TheFocusedBoxDoesNotMove()
    {
        var box = NewBox();
        box.SetFocused(true);

        DragRow(box, new Point(40, -40));

        Assert.Equal(MainHudLayout.FocusedChat, BoundsOf(box));
        Assert.Equal(MainHudLayout.ChatBox.Location, box.Place);
    }

    [Fact]
    public void TheFocusedChatButtonsAreEnabled()
    {
        var hud = NewHud();
        hud.SetChatFocused(true);

        var buttons = hud.ChatBox.FocusedChatButtons;
        Assert.Equal(["emotes", "start_journal", "windowed"], buttons.Select(button => button.Name));
        Assert.All(buttons, button => Assert.True(button.Enabled));
    }

    [Fact]
    public void TheEmotesButtonAsksForTheMenu()
    {
        var hud = NewHud();
        hud.SetChatFocused(true);
        UIElement? anchor = null;
        hud.ChatBox.EmotesRequested += element => anchor = element;

        Click(hud.ChatBox.FocusedChatButtons[0]);

        Assert.Same(hud.ChatBox.FocusedChatButtons[0], anchor);
    }

    //the key of focused chat has no default, so it takes no key from the player's bindings, conflicts with none and shows
    //as unbound
    [Fact]
    public void FocusedChatHasNoDefaultKey()
    {
        Keybinds.ResetAll();

        Assert.Equal(Keys.None, Keybinds.Effective(CommandId.World_FocusedChat).Primary.Key);
        Assert.Null(KeybindCatalog.KeyText(CommandId.World_FocusedChat));
        Assert.Empty(Keybinds.FindConflicts(CommandId.World_TabChat, new KeyChord(Keys.None), KeybindContext.WorldHud));
        Assert.Equal("—", KeybindCatalog.KeyName(Keys.None));

        foreach (var key in Enum.GetValues<Keys>())
            Assert.NotEqual(CommandId.World_FocusedChat, Keybinds.Resolve(new KeyDownEvent { Key = key }, KeybindContext.WorldHud));
    }

    //the menu shows the groups above its button, a group its emotes, and a pick plays the emote
    [Fact]
    public void TheEmoteMenuShowsAGroupThenPlaysAnEmote()
    {
        var root = new UIPanel { Name = "root", Width = 640, Height = 480 };
        Owned.Add(root);
        var anchor = new UIPanel { Name = "anchor", X = 580, Y = 466, Width = 18, Height = 12 };
        var menu = new EmoteMenu();
        root.AddChild(anchor);
        root.AddChild(menu);
        BodyAnimation? played = null;

        menu.ShowGroups(anchor, emote => played = emote);

        Assert.Equal(3, menu.Count);
        Assert.True(menu.Y + menu.Height <= anchor.Y);

        menu.OnKeyDown(new KeyDownEvent { Key = Keys.Down });
        menu.OnKeyDown(new KeyDownEvent { Key = Keys.Enter });

        Assert.True(menu.Visible);
        Assert.Equal(11, menu.Count);
        Assert.True(menu.Y + menu.Height <= anchor.Y);

        menu.OnKeyDown(new KeyDownEvent { Key = Keys.Down });
        menu.OnKeyDown(new KeyDownEvent { Key = Keys.Enter });

        Assert.Equal(BodyAnimation.Smile, played);
        Assert.False(menu.Visible);
    }

    //--- the emotes ---

    [Theory]
    [InlineData(Keys.D1, true, false, BodyAnimation.Smile)]
    [InlineData(Keys.OemMinus, true, false, BodyAnimation.Wave)]
    [InlineData(Keys.D1, true, true, BodyAnimation.RockOn)]
    [InlineData(Keys.OemMinus, true, true, BodyAnimation.Irritation)]
    [InlineData(Keys.D1, false, true, BodyAnimation.Silly)]
    [InlineData(Keys.OemMinus, false, true, BodyAnimation.Confused)]
    public void AnEmoteKeyPlaysItsEmote(Keys key, bool ctrl, bool alt, BodyAnimation emote)
        => Assert.Equal(emote, EmoteKeys.Of(key, ctrl, alt));

    [Theory]
    [InlineData(Keys.D1, false, false)]
    [InlineData(Keys.OemPlus, true, false)]
    [InlineData(Keys.A, true, false)]
    public void AKeyThatIsNotAnEmoteKeyHasNoEmote(Keys key, bool ctrl, bool alt) => Assert.Null(EmoteKeys.Of(key, ctrl, alt));

    //the menu lists 11 emotes in each of the three groups, with the name and the key of each
    [Fact]
    public void TheMenuNamesEachEmoteAndItsKey()
    {
        Assert.Equal(["Ctrl", "Ctrl+Alt", "Alt"], EmoteKeys.Groups.Select(group => group.Name));
        Assert.Equal(11, EmoteKeys.NumberKeys.Length);
        Assert.All(EmoteKeys.Groups, group => Assert.Equal(11, group.Emotes.Count));
        Assert.Equal("Blow Kiss", EmoteKeys.NameOf(BodyAnimation.BlowKiss));
        Assert.EndsWith("+Alt+3", EmoteKeys.KeyTextOf(EmoteKeys.Groups[1], 2));
        Assert.Equal(33, EmoteKeys.Groups.SelectMany(group => group.Emotes).Distinct().Count());
    }

    private static void Click(Brigid.Controls.Generic.ButtonBase button)
    {
        button.OnMouseDown(new MouseDownEvent { Button = MouseButton.Left });
        button.OnClick(new ClickEvent { Button = MouseButton.Left });
    }

    private static void RightClick(Brigid.Controls.Generic.ButtonBase button)
    {
        button.OnMouseDown(new MouseDownEvent { Button = MouseButton.Right });
        button.OnClick(new ClickEvent { Button = MouseButton.Right });
    }
}
