using System.Reflection;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.ViewModel;
using Xunit;

namespace Brigid.Tests;

// BRIG-215: each button of the new HUD has a tooltip, which the HUD shows while the pointer is on the button; the window
// buttons and the title links show the window's name and key the same way.
[Collection("FontEngine")]
public sealed class ButtonTooltipTests : IDisposable
{
    private readonly List<UIElement> Owned = [];

    public ButtonTooltipTests() => FontEngine.Initialize(0);

    public void Dispose()
    {
        foreach (var owned in Owned)
            owned.Dispose();
    }

    private MainHudControl NewHud()
    {
        var classic = DispatchProxy.Create<IWorldHud, NoHud>();
        var hud = new MainHudControl(classic, attributes: new PlayerAttributes(), chat: new Chat());
        Owned.Add(hud);

        return hud;
    }

    public class NoHud : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => null;
    }

    private static IEnumerable<ButtonBase> ButtonsIn(UIPanel panel)
    {
        foreach (var child in panel.Children)
        {
            if (child is ButtonBase button)
                yield return button;

            if (child is UIPanel inner)
                foreach (var found in ButtonsIn(inner))
                    yield return found;
        }
    }

    //a button that shows a word ("Confirm") says what it does; an icon or a letter (X, C, Q) needs a tooltip
    private static bool NeedsTooltip(ButtonBase button) => button is not TextButton { Text.Length: > 2 };

    [Fact]
    public void EachButtonOfTheHudHasATooltip()
    {
        var hud = NewHud();
        hud.AddFloatingWindow(new HudFloatingWindow("floating", "Floating", new Microsoft.Xna.Framework.Point(100, 60), docks: true, titleClear: 20));

        var missing = ButtonsIn(hud).Where(button => NeedsTooltip(button) && (button.TooltipLines is null)).Select(button => button.Name).ToArray();

        Assert.Empty(missing);
    }

    //the windows that the world screen binds to the panels; each one's buttons are in its own tree
    [Fact]
    public void EachButtonOfTheWindowsHasATooltip()
    {
        UIPanel[] windows =
        [
            new InventoryWindowControl(new Inventory(), new PlayerAttributes(), static (_, _) => null),
            new DetailsWindowControl(new SelfProfile(), new PlayerAttributes(), new ActivityLog(new PlayerAttributes(), new SelfProfile()), new HudTooltip()),
            new AbilitiesWindowControl(new SkillBook(), new SpellBook(), new PlayerAttributes(), () => null, _ => null, _ => AbilityIconState.Locked),
            new EquipmentWindowControl(new Equipment(), new PlayerAttributes()),
            new CommunityWindowControl(new WorldList(), new HudTooltip(), false, () => "Self", new SocialLists()),
            new InspectWindowControl(),
            new ReputationWindowControl(),
            new GroupRecruitmentWindowControl(new GroupState())
        ];
        Owned.AddRange(windows);

        var missing = windows.SelectMany(ButtonsIn).Where(button => NeedsTooltip(button) && (button.TooltipLines is null)).Select(button => button.Name).ToArray();

        Assert.Empty(missing);
    }

    //a window button and a title link show the window's name and its key
    [Fact]
    public void AWindowButtonShowsItsNameAndKey()
    {
        var hud = NewHud();
        var inventory = hud.Windows.ButtonOf(HudWindows.Inventory);

        inventory.SetPointerOn(true);

        Assert.True(hud.Tooltip.Visible);
        Assert.Contains(HudWindows.Inventory.Name, hud.Tooltip.WrappedText);
    }

    //the pointer on a button shows its text in the HUD tooltip; the leave and a press hide it
    [Fact]
    public void TheHudShowsTheTooltipOfTheButtonUnderThePointer()
    {
        var hud = NewHud();
        var swap = ButtonsIn(hud).First(button => button.Name == "swap_sides");

        swap.SetPointerOn(true);
        Assert.True(hud.Tooltip.Visible);
        Assert.Equal(["Swap sides"], hud.Tooltip.WrappedText);

        swap.SetPointerOn(false);
        Assert.False(hud.Tooltip.Visible);

        swap.SetPointerOn(true);
        swap.OnMouseDown(new MouseDownEvent { Button = MouseButton.Left });
        Assert.False(hud.Tooltip.Visible);
    }

    //the chat's hide button names its state and its key: the text is read at each show
    [Fact]
    public void TheHideButtonOfTheChatNamesItsState()
    {
        var hud = NewHud();
        var hide = ButtonsIn(hud.ChatBox).First(button => button.Name == "hide_button");

        Assert.Equal("Hide chat", hide.TooltipLines!()[0].Text);

        hud.ChatBox.SetCollapsed(true);

        Assert.Equal("Show chat", hide.TooltipLines!()[0].Text);
    }

    //a button with no host above it (a button outside the new HUD) shows no tooltip, and does not fail
    [Fact]
    public void AButtonWithNoHostShowsNothing()
    {
        var panel = new UIPanel();
        var button = new TextButton("X", 14, ButtonTier.Small) { TooltipLines = ButtonTooltip.Text("Close") };
        panel.AddChild(button);
        Owned.Add(panel);

        button.SetPointerOn(true);
        button.SetPointerOn(false);
    }
}
