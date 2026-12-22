#region
using System.Reflection;
using Brigid.Controls.World.Hud;
using Brigid.Controls.World.Hud.Main;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-144: the shell of the new HUD. Every child has a name, the world area passes the mouse to the world, the
///     parts that later cards add have their places, and the legacy members of <see cref="IWorldHud" /> come from the
///     classic HUD (BRIG-127 D41), so the code that uses them keeps working while nothing of them shows.
/// </summary>
[Collection("FontEngine")]
public class MainHudControlTests : IDisposable
{
    public MainHudControlTests() => FontEngine.Initialize(0);

    //a stand-in for the classic HUD that records each member the main HUD asks for
    public class RecordingHud : DispatchProxy
    {
        public List<string> Calls { get; } = [];

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Calls.Add(targetMethod!.Name);

            var type = targetMethod.ReturnType;

            return type.IsValueType && (type != typeof(void)) ? Activator.CreateInstance(type) : null;
        }
    }

    private readonly List<MainHudControl> Huds = [];

    public void Dispose()
    {
        foreach (var hud in Huds)
            hud.Dispose();
    }

    private (MainHudControl Hud, RecordingHud Classic) NewHud()
    {
        var classic = DispatchProxy.Create<IWorldHud, RecordingHud>();
        var hud = new MainHudControl(classic, attributes: new PlayerAttributes(), chat: new Chat());
        Huds.Add(hud);

        return (hud, (RecordingHud)(object)classic);
    }

    [Fact]
    public void EveryChildHasAUniqueName()
    {
        var (hud, _) = NewHud();

        Assert.Equal("main_hud", hud.Name);
        UiAssert.NamedTree(hud);
    }

    //the panels draw over the chat box (D30); with Mastery open, Enter focused an input that the player could not see
    [Fact]
    public void TheFocusedChatInputDrawsOverThePanels()
    {
        var (hud, _) = NewHud();

        Assert.False(hud.DrawsChatInputOnTop);

        hud.ChatBox.Input.Focus("Sabrael: ", Microsoft.Xna.Framework.Color.White);
        Assert.True(hud.DrawsChatInputOnTop);

        //the input draws once, after the panels, and the tooltip after it
        Assert.Equal([hud.ChatBox.Input, (Brigid.Controls.Components.UIElement)hud.Children.Single(child => child.Name == "hud_tooltip")], hud.HitTestFirst);

        hud.ChatBox.Input.Unfocus();
        Assert.False(hud.DrawsChatInputOnTop);
        Assert.Empty(hud.HitTestFirst);
    }

    //the focused input draws over the panels, but a click on it went to the panel under it
    [Fact]
    public void AClickOnTheFocusedChatInputGoesToTheInput()
    {
        var (hud, _) = NewHud();
        var input = hud.ChatBox.Input;
        hud.ChatBox.Input.Focus("Sabrael: ", Microsoft.Xna.Framework.Color.White);

        var cover = new Brigid.Controls.Components.UIPanel
        {
            Name = "cover",
            X = input.ScreenX - hud.ScreenX,
            Y = input.ScreenY - hud.ScreenY,
            Width = input.Width,
            Height = input.Height,
            ZIndex = 10
        };
        hud.AddChild(cover);
        UiClips.Lay(hud);

        var x = input.ScreenX + 2;
        var y = input.ScreenY + 2;
        Assert.True(InputDispatcher.HitTest(hud, x, y) is { } hit && IsIn(input, hit));

        input.Unfocus();
        Assert.Same(cover, InputDispatcher.HitTest(hud, x, y));
    }

    //after a character switch a packet with no primary or current block showed the level, health and mana of the character before
    [Fact]
    public void AfterAClearAPartialPacketShowsNothingOfTheCharacterBefore()
    {
        var attributes = new PlayerAttributes();
        var hud = new MainHudControl(DispatchProxy.Create<IWorldHud, RecordingHud>(), attributes: attributes, chat: new Chat());
        Huds.Add(hud);

        attributes.Update(new DALib.Networking.Packets.Server.AttributesPacket
        {
            Primary = new DALib.Networking.Packets.Server.PrimaryAttributes { Level = 41, MaxHp = 1500, MaxMp = 900 },
            Current = new DALib.Networking.Packets.Server.CurrentAttributes { Hp = 1240, Mp = 800 }
        });
        Assert.Contains("41", hud.Plate.Detail);

        attributes.Clear();
        var next = new MainHudControl(DispatchProxy.Create<IWorldHud, RecordingHud>(), attributes: attributes, chat: new Chat());
        Huds.Add(next);
        attributes.Update(new DALib.Networking.Packets.Server.AttributesPacket { Experience = new DALib.Networking.Packets.Server.ExperienceAttributes { Experience = 10 } });

        //the plate waits for the primary block of the next character
        Assert.Equal(string.Empty, next.Plate.Detail);
        Assert.DoesNotContain("1,240", next.HealthBar.Value);
        Assert.DoesNotContain("800", next.ManaBar.Value);
    }

    [Fact]
    public void TheWorldAreaIsTheViewportAndPassesTheMouseOn()
    {
        var (hud, _) = NewHud();

        Assert.Equal(MainHudLayout.World, hud.ViewportBounds);
        Assert.True(hud.IsPassThrough);
        Assert.True(hud.IsThemed);
    }

    [Fact]
    public void TheBarsTakeTheMouse()
    {
        var (hud, _) = NewHud();

        foreach (var name in new[] { "top_bar", "bottom_bar", "left_edge", "right_edge" })
            Assert.True(hud.Children.Single(child => child.Name == name).IsHitTestVisible, name);
    }

    //the four surfaces each draw a theme part, so a theme can draw one frame around the world
    [Fact]
    public void AFloatingWindowIsAboveThePanelsAndUnderTheTooltipAndTakesTheMouse()
    {
        var (hud, _) = NewHud();
        var window = new HudFloatingWindow("floating", "Floating", new Microsoft.Xna.Framework.Point(100, 60), docks: false, titleClear: 20);

        hud.AddFloatingWindow(window);
        window.MoveTo(new Microsoft.Xna.Framework.Point(200, 100));

        Assert.Same(hud, window.Parent);
        UiClips.Lay(hud);
        Assert.False(InputDispatcher.HitTest(hud, window.ScreenX + 10, window.ScreenY + 10) is { } hidden && IsIn(window, hidden));

        window.Visible = true;

        UiClips.Lay(hud);
        Assert.True(InputDispatcher.HitTest(hud, window.ScreenX + 10, window.ScreenY + 10) is { } shown && IsIn(window, shown));

        hud.EnsureChildOrder();
        var order = hud.Children.ToList();
        var lastPanel = order.FindLastIndex(child => child is HudPanel);

        Assert.True(order.IndexOf(window) > lastPanel, "a panel draws over the floating window");
        Assert.True(order.FindIndex(child => child is HudTooltip) > order.IndexOf(window), "the floating window draws over the tooltip");
    }

    [Fact]
    public void TheSurfacesAroundTheWorldAreThemeParts()
    {
        var (hud, _) = NewHud();

        string RoleOf(string name) => Assert.IsAssignableFrom<HudBarPanel>(hud.Children.Single(child => child.Name == name)).Role;

        Assert.Equal(ThemeRoles.HudTopBar, RoleOf("top_bar"));
        Assert.Equal(ThemeRoles.HudBottomBar, RoleOf("bottom_bar"));
        Assert.Equal(ThemeRoles.HudSideEdge, RoleOf("left_edge"));
        Assert.Equal(ThemeRoles.HudSideEdge, RoleOf("right_edge"));
        Assert.Equal(
            [
                ThemeRoles.HudTopBar, ThemeRoles.HudBottomBar, ThemeRoles.HudSideEdge, ThemeRoles.HudBox, ThemeRoles.HudChatBox,
                ThemeRoles.HudChatScrollTrack, ThemeRoles.HudChatScrollThumb, ThemeRoles.HudWindowScrollTrack, ThemeRoles.HudWindowScrollThumb
            ],
            ThemeRoles.HudSurfaces);
    }

    [Fact]
    public void TheLegacyMembersComeFromTheClassicHud()
    {
        var (hud, classic) = NewHud();

        _ = hud.Inventory;
        _ = hud.ChatInput;
        _ = hud.ActiveTab;
        hud.ShowTab(HudTab.Chat);
        _ = hud.CollapseExpanded();

        Assert.Equal(["get_Inventory", "get_ActiveTab", "ShowTab", "CollapseExpanded"], classic.Calls);
    }

    //BRIG-156 D-E5: one key for each window. No tab key reaches the classic HUD; A, S, G and Shift+G open their windows,
    //and Shift+A, Shift+S, D, Shift+D and H open nothing
    [Theory]
    [InlineData(HudTab.Inventory, false, "Inventory")]
    [InlineData(HudTab.Inventory, true, null)]
    [InlineData(HudTab.Skills, false, "Abilities")]
    [InlineData(HudTab.Skills, true, null)]
    [InlineData(HudTab.Spells, false, null)]
    [InlineData(HudTab.Spells, true, null)]
    [InlineData(HudTab.Stats, false, "Details")]
    [InlineData(HudTab.Stats, true, "Equipment")]
    [InlineData(HudTab.Tools, false, null)]
    public void EachTabKeyOpensItsWindowOnlyAndReachesNoClassicPanel(HudTab tab, bool shift, string? window)
    {
        var (hud, classic) = NewHud();

        hud.HandleTabActivation(tab, shift);

        Assert.Empty(classic.Calls);
        Assert.Equal(window is null ? [] : [window], hud.Windows.Panels.Where(panel => panel.Visible).Select(panel => panel.Window.Name));
    }

    //BRIG-145: a drop or a click on the chat box does not reach the world; while hidden, only its tab row takes the mouse
    [Fact]
    public void TheChatBoxCoversTheWorldWhereItTakesTheMouse()
    {
        var (hud, _) = NewHud();
        var box = MainHudLayout.ChatBox;
        var row = MainHudLayout.ChatCollapsedRow;

        UiClips.Lay(hud);
        Assert.True(InputDispatcher.HitTest(hud, box.X + 40, box.Y + 30) is { } shown && IsIn(hud.ChatBox, shown));
        Assert.False(InputDispatcher.HitTest(hud, box.Right + 5, box.Y + 30) is { } beside && IsIn(hud.ChatBox, beside));

        hud.ChatBox.SetCollapsed(true);

        UiClips.Lay(hud);
        Assert.False(InputDispatcher.HitTest(hud, box.X + 40, box.Y + 30) is { } above && IsIn(hud.ChatBox, above));
        Assert.True(InputDispatcher.HitTest(hud, box.X + 40, box.Y + row.Y + 2) is { } onRow && IsIn(hud.ChatBox, onRow));
    }

    //BRIG-145: the chat input is the new HUD's own, in its chat box, and F and Shift+F act on the box
    [Fact]
    public void TheChatInputAndTheChatKeysAreThisHudsOwn()
    {
        var (hud, classic) = NewHud();

        Assert.Same(hud.ChatBox.Input, hud.ChatInput);

        hud.HandleTabActivation(HudTab.Chat, false);
        Assert.True(hud.ChatBox.IsCollapsed);

        hud.HandleTabActivation(HudTab.Chat, true);
        Assert.False(hud.ChatBox.IsCollapsed);
        Assert.Equal("System", hud.ChatBox.SelectedTabName);
        Assert.Empty(classic.Calls);
    }

    [Fact]
    public void TheShellsOwnMembersDoNotReachTheClassicHud()
    {
        var (hud, classic) = NewHud();

        hud.SetPlayerName("Angelique");
        hud.SetZoneName("Mileth Village");
        hud.SetCoords(54, 37);
        hud.SetServerName("Hybrasyl");
        hud.SetTransportSecure(true);
        hud.SetWeight(42, 96);
        hud.SetGroupOpen(true);
        hud.SetDescription("an apple");
        hud.ShowPersistentMessage("Poisoned");
        hud.SetEffect(5, EffectColor.Blue);

        Assert.Empty(classic.Calls);
        Assert.Equal("Angelique", hud.PlayerName);
    }

    [Fact]
    public void TheLegacyButtonsAreAbsent()
    {
        var (hud, _) = NewHud();

        Assert.Null(hud.OptionButton);
        Assert.Null(hud.ChangeLayoutButton);
        Assert.Null(hud.EmoteButton);
        Assert.Null(hud.MailButton);
        Assert.Empty(hud.InventoryTabButtons);
    }

    //BRIG-156 Q1: / hides every part of the HUD, the open windows too, and the world takes the screen
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AHiddenHudGivesTheWorldTheScreen(bool chatFocused)
    {
        var (hud, _) = NewHud();
        hud.SetChatFocused(chatFocused);
        var shown = hud.ViewportBounds;
        var changes = 0;
        hud.WorldOnlyChanged += () => changes++;

        hud.SetWorldOnly(true);
        Assert.True(hud.IsWorldOnly);
        Assert.False(hud.Visible);
        Assert.Equal(MainHudLayout.Screen, hud.ViewportBounds);

        hud.SetWorldOnly(true);
        Assert.Equal(1, changes);

        hud.SetWorldOnly(false);
        Assert.False(hud.IsWorldOnly);
        Assert.True(hud.Visible);
        Assert.Equal(shown, hud.ViewportBounds);
        Assert.Equal(2, changes);
    }

    //the key of a window that is closed under a hidden HUD shows the HUD and opens the window
    [Fact]
    public void AWindowKeyWhileTheHudIsHiddenShowsTheHudAndTheWindow()
    {
        var (hud, _) = NewHud();
        var inventory = hud.Windows.PanelFor(HudWindows.Inventory);

        hud.SetWorldOnly(true);
        hud.HandleTabActivation(HudTab.Inventory, false);

        Assert.False(hud.IsWorldOnly);
        Assert.True(inventory.Visible);
    }

    //the key of a window that is open under a hidden HUD shows the HUD, and does not close the window that the player
    //could not see; the next press closes it
    [Fact]
    public void AWindowKeyWhileTheHudIsHiddenKeepsAnOpenWindow()
    {
        var (hud, _) = NewHud();
        var inventory = hud.Windows.PanelFor(HudWindows.Inventory);
        hud.HandleTabActivation(HudTab.Inventory, false);

        hud.SetWorldOnly(true);
        hud.HandleTabActivation(HudTab.Inventory, false);
        Assert.False(hud.IsWorldOnly);
        Assert.True(inventory.Visible);

        hud.HandleTabActivation(HudTab.Inventory, false);
        Assert.False(inventory.Visible);
    }

    //a server reply that opens a window that is open already (the Merchant of another NPC) shows the HUD
    [Fact]
    public void AnOpenOfAnOpenWindowShowsTheHud()
    {
        var (hud, _) = NewHud();
        hud.Windows.Open(HudWindows.Inventory);

        hud.SetWorldOnly(true);
        hud.Windows.Open(HudWindows.Inventory);

        Assert.False(hud.IsWorldOnly);
        Assert.True(hud.Windows.PanelFor(HudWindows.Inventory).Visible);
    }

    [Fact]
    public void AFloatingWindowThatOpensWhileTheHudIsHiddenShowsTheHud()
    {
        var (hud, _) = NewHud();
        var window = new HudFloatingWindow("floating", "Floating", new Microsoft.Xna.Framework.Point(100, 60), docks: false, titleClear: 20);
        hud.AddFloatingWindow(window);

        hud.SetWorldOnly(true);
        window.Visible = true;

        Assert.False(hud.IsWorldOnly);
    }

    //a window that the hide hides does not show the HUD again
    [Fact]
    public void TheHideDoesNotShowTheHudAgain()
    {
        var (hud, _) = NewHud();
        hud.HandleTabActivation(HudTab.Inventory, false);
        var window = new HudFloatingWindow("floating", "Floating", new Microsoft.Xna.Framework.Point(100, 60), docks: false, titleClear: 20);
        hud.AddFloatingWindow(window);
        window.Visible = true;

        hud.SetWorldOnly(true);

        Assert.True(hud.IsWorldOnly);
    }

    //the chat keys focus the input of a hidden HUD; the HUD shows, so the player sees what they type
    [Fact]
    public void AFocusedChatInputShowsTheHud()
    {
        var (hud, _) = NewHud();

        hud.SetWorldOnly(true);
        hud.ChatBox.Input.Focus("Sabrael: ", Microsoft.Xna.Framework.Color.White);

        try
        {
            Assert.False(hud.IsWorldOnly);
        } finally
        {
            hud.ChatBox.Input.Unfocus();
        }
    }

    //F and Shift+F show a hidden HUD and do not change the chat box, which the player could not see
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AChatKeyWhileTheHudIsHiddenShowsTheHudOnly(bool shift)
    {
        var (hud, _) = NewHud();
        var collapsed = hud.ChatBox.IsCollapsed;

        hud.SetWorldOnly(true);
        hud.HandleTabActivation(HudTab.Chat, shift);

        Assert.False(hud.IsWorldOnly);
        Assert.Equal(collapsed, hud.ChatBox.IsCollapsed);

        hud.HandleTabActivation(HudTab.Chat, false);
        Assert.NotEqual(collapsed, hud.ChatBox.IsCollapsed);
    }

    //true when the element is the panel or in it
    private static bool IsIn(Controls.Components.UIElement panel, Controls.Components.UIElement element)
    {
        for (var current = element; current is not null; current = current.Parent)
            if (current == panel)
                return true;

        return false;
    }
}
