#region
using Brigid.Controls.Components;
using Brigid.Controls.World.Hud;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Retail;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using DALib.Networking.Packets.Server;
using Microsoft.Xna.Framework;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>BRIG-156 D-E10: the HUD shows the parts of its layout, and the parts of the other layouts hide.</summary>
[Collection("FontEngine")]
public sealed class MainHudLayoutSwitchTests : IDisposable
{
    private readonly Chat Log = new();
    private readonly MainHudControl Hud;

    public MainHudLayoutSwitchTests()
    {
        FontEngine.Initialize(0);
        Hud = new MainHudControl(chat: Log);
    }

    public void Dispose() => Hud.Dispose();

    private UIElement Part(string name) => Hud.FindChild<UIElement>(name) ?? throw new InvalidOperationException(name);

    //an element shows only while each panel that holds it shows
    private bool Shows(UIElement element)
    {
        for (var at = element; at is not null; at = at.Parent)
            if (!at.Visible)
                return false;

        return true;
    }

    [Theory]
    [InlineData(HudLayout.Regular, 311)]
    [InlineData(HudLayout.Mini, 406)]
    public void ARetailLayoutShowsItsFrameAndNoPartOfNew(HudLayout layout, int bottom)
    {
        Hud.SetLayout(layout);

        Assert.Equal(new Rectangle(3, 3, 616, bottom - 3), Hud.ViewportBounds);
        Assert.Equal(bottom, Part("retail_bottom_bar").Y);
        Assert.True(Shows(Part("retail_bottom_bar")));
        Assert.True(Shows(Part("retail_right_edge")));

        foreach (var name in new[] { "top_bar", "bottom_bar", "right_edge", "effect_divider" })
            Assert.False(Shows(Part(name)), name);

        Assert.False(Shows(Hud.ChatBox));
        Assert.False(Shows(Hud.HotbarStrip));
    }

    [Fact]
    public void AnOpenWindowHidesOnARetailLayoutAndShowsAgainOnNew()
    {
        Hud.Windows.Open(HudWindows.Details);
        var panel = Hud.Windows.PanelFor(HudWindows.Details);
        Assert.True(Shows(panel));

        Hud.SetLayout(HudLayout.Mini);
        Assert.False(Shows(panel));

        Hud.SetLayout(HudLayout.New);
        Assert.True(Shows(panel));
        Assert.False(Shows(Part("retail_bottom_bar")));
        Assert.Equal(MainHudLayout.World, Hud.ViewportBounds);
    }

    //focused chat is a state of New: a retail layout keeps its own world, and New comes back with the focused chat
    [Fact]
    public void FocusedChatStaysForNew()
    {
        Hud.SetChatFocused(true);

        Hud.SetLayout(HudLayout.Regular);
        Assert.Equal(RetailHudRects.Regular.World, Hud.ViewportBounds);

        Hud.SetLayout(HudLayout.New);
        Assert.Equal(MainHudLayout.FocusedWorld, Hud.ViewportBounds);
    }

    [Theory]
    [InlineData(HudLayout.Regular)]
    [InlineData(HudLayout.Mini)]
    public void SlashHidesARetailLayoutToo(HudLayout layout)
    {
        Hud.SetLayout(layout);

        Hud.SetWorldOnly(true);
        Assert.Equal(MainHudLayout.Screen, Hud.ViewportBounds);
        Assert.False(Shows(Part("retail_bottom_bar")));

        Hud.SetWorldOnly(false);
        Assert.Equal(RetailHudRects.Of(layout)!.World, Hud.ViewportBounds);
        Assert.True(Shows(Part("retail_bottom_bar")));
    }

    //the tab keys select the tabs of a retail layout, and open no window of New
    [Fact]
    public void ATabKeyOnARetailLayoutOpensNoWindow()
    {
        Hud.SetLayout(HudLayout.Regular);

        Hud.HandleTabActivation(HudTab.Stats, shift: false);

        Assert.Equal(HudTab.Stats, Hud.ActiveTab);
        Assert.False(Hud.Windows.PanelFor(HudWindows.Details).Visible);
    }

    //one message on each layout, at the right of its world
    [Fact]
    public void ThePersistentMessageStaysInTheWorldOfTheLayout()
    {
        Hud.ShowPersistentMessage("The gate is open");
        var message = Part("persistent_message");

        foreach (var layout in new[] { HudLayout.Mini, HudLayout.New })
        {
            Hud.SetLayout(layout);

            Assert.True(Shows(message));
            Assert.Equal(Hud.ViewportBounds.Right - 2, message.X + message.Width);
            Assert.Equal(Hud.ViewportBounds.Top + 10, message.Y);
        }
    }

    //the frame takes the mouse, and the world area passes it on
    [Theory]
    [InlineData(HudLayout.Regular)]
    [InlineData(HudLayout.Mini)]
    public void TheFrameTakesTheMouseAndTheWorldPassesItOn(HudLayout layout)
    {
        Hud.SetLayout(layout);
        UiClips.Lay(Hud);
        var rects = RetailHudRects.Of(layout)!;

        foreach (var strip in new[] { rects.TopEdge, rects.LeftEdge, rects.RightEdge, rects.BottomArea })
            Assert.NotNull(InputDispatcher.HitTest(Hud, strip.Center.X, strip.Center.Y));

        Assert.Null(InputDispatcher.HitTest(Hud, rects.World.Center.X, rects.World.Center.Y));
        Assert.Null(InputDispatcher.HitTest(Hud, rects.World.Left + 10, rects.World.Bottom - 10));
    }

    //the chat box of New is hidden on a retail layout, so the wheel does not scroll it and its input does not draw on top
    [Fact]
    public void TheHiddenChatBoxTakesNoWheelAndDrawsNoInput()
    {
        Hud.ChatBox.Input.Focus("Sabrael: ", Color.White);
        Assert.True(Hud.DrawsChatInputOnTop);

        for (var line = 0; line < 100; line++)
            Log.Add(ChatChannel.Say, $"line {line}", Color.White);

        Hud.ChatBox.Update(new GameTime());

        Hud.SetLayout(HudLayout.Regular);
        Assert.False(Hud.DrawsChatInputOnTop);
        Assert.Same(Hud.Retail.ChatInput, Hud.ChatInput);
        Assert.False(Hud.ScrollChat(1));

        Hud.Retail.Tabs.Show(HudTab.Chat);
        Hud.Retail.Area.ChatView.Update(new GameTime());
        Assert.True(Hud.ScrollChat(1));

        Hud.SetLayout(HudLayout.New);
        Assert.Same(Hud.ChatBox.Input, Hud.ChatInput);
        Assert.True(Hud.ScrollChat(1));
        Hud.ChatBox.Input.Unfocus();
    }

    //a value that comes on one layout shows on the others after a change
    [Fact]
    public void AValueGoesToThePartsOfEachLayout()
    {
        Hud.SetPlayerName("Sabrael");
        Hud.SetZoneName("Mileth");
        Hud.SetCoords(4, 3);
        var attributes = new PlayerAttributes();
        attributes.Update(new AttributesPacket { Primary = new PrimaryAttributes { CurrentWeight = 42, MaxWeight = 120 } });
        Hud.ShowAttributes(attributes);
        Hud.SetServerName("Temuair");
        Hud.SetGroupOpen(true);
        Hud.SetEffect(7, EffectColor.White);

        string TextOf(string name) => Hud.Retail.FindChild<UILabel>(name)!.Text;
        Assert.Equal(("Sabrael", "Mileth", "4, 3", HudFormat.Weight(42, 120)), (TextOf("name"), TextOf("zone"), TextOf("tile"), TextOf("weight")));
        Assert.Equal("Temuair", Hud.Retail.FindChild<HudBox>("server")!.FindChild<UILabel>("server_name")!.Text);
        Assert.True(Hud.Retail.ButtonOf(RetailButton.GroupOpen).IsSelected);
        Assert.Equal(7, Hud.Retail.EffectStrip.SlotList[0].Icon!.Value);
    }

    //the expand belongs to the retail layouts: Escape on New does not take it
    [Fact]
    public void EscapeTakesTheExpandOnARetailLayoutOnly()
    {
        Hud.Retail.Tabs.ToggleExpand();
        Assert.False(Hud.CollapseExpanded());

        Hud.SetLayout(HudLayout.Mini);
        Hud.Retail.Tabs.ToggleExpand();
        Assert.True(Hud.CollapseExpanded());
        Assert.False(Hud.CollapseExpanded());
    }
}
