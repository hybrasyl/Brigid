using Brigid.Controls.Components;
using Brigid.Definitions;
using Brigid.Screens;
using Brigid.Systems.Keybinds;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace Brigid.Tests;

// A held number key used its slot at each repeat of the OS: the buffer did not read the repeat flag, and the dispatcher
// forgets the keys that it dispatched at each frame. One long press on a potion drank several. The repeat flag reaches
// the key event now, and a slot key uses its slot once a press, on the new HUD and on the retail layouts (Sabrael,
// 2026-11-19). Spacebar assail still takes the repeats.
[Collection("UITextBoxFocus")]
public sealed class SlotKeyRepeatTests
{
    private sealed class Root : UIPanel
    {
        public readonly List<bool> Repeats = [];
        public readonly List<string> Used = [];
        public HudTab? RetailTab;

        public override void OnKeyDown(KeyDownEvent e)
        {
            Repeats.Add(e.IsRepeat);

            Assert.True(WorldScreen.HandleSlotKey(e, RetailTab, index => Used.Add($"hotbar {index}"), (kind, slot) => Used.Add($"{kind} {slot}")));
            Assert.True(e.Handled);
        }
    }

    private static BufferedInputEvent Down(Keys key, bool repeat) => BufferedInputEvent.ForKeyDown(key, KeyModifiers.None) with { IsRepeat = repeat };

    //on the new HUD and on a tab of a retail layout, through the handler of the world screen
    [Theory]
    [InlineData(null, "hotbar 0")]
    [InlineData(HudTab.Inventory, "Item 1")]
    [InlineData(HudTab.SpellsAlt, "Spell 37")]
    [InlineData(HudTab.Chat, "Macro 1")]
    public void AKeyHeldOverFiveFramesUsesItsSlotOnce(HudTab? tab, string used)
    {
        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        var root = new Root { RetailTab = tab };

        dispatcher.DispatchEvents(root, [Down(Keys.D1, false)], 0);

        for (var frame = 1; frame < 5; frame++)
            dispatcher.DispatchEvents(root, [Down(Keys.D1, true)], frame * 16);

        Assert.Equal([false, true, true, true, true], root.Repeats);
        Assert.Equal([used], root.Used);
    }

    //a press after a release is a new press
    [Fact]
    public void APressAfterAReleaseUsesTheSlotAgain()
    {
        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        var root = new Root();

        dispatcher.DispatchEvents(root, [Down(Keys.D1, false), BufferedInputEvent.ForKeyUp(Keys.D1, KeyModifiers.None), Down(Keys.D1, false)], 0);

        Assert.Equal(["hotbar 0", "hotbar 0"], root.Used);
    }

    //one table decides which tabs of a retail layout take the number keys, for the press and for its repeats
    [Theory]
    [InlineData(HudTab.Inventory, 3, WorldScreen.TabSlotKind.Item, 3)]
    [InlineData(HudTab.Skills, 3, WorldScreen.TabSlotKind.Skill, 3)]
    [InlineData(HudTab.SkillsAlt, 3, WorldScreen.TabSlotKind.Skill, 39)]
    [InlineData(HudTab.Spells, 12, WorldScreen.TabSlotKind.Spell, 12)]
    [InlineData(HudTab.SpellsAlt, 1, WorldScreen.TabSlotKind.Spell, 37)]
    [InlineData(HudTab.Chat, 2, WorldScreen.TabSlotKind.Macro, 2)]
    [InlineData(HudTab.MessageHistory, 2, WorldScreen.TabSlotKind.Macro, 2)]
    public void ATabGivesTheSlotOfANumberKey(HudTab tab, int slot, object kind, int bookSlot)
        => Assert.Equal(((WorldScreen.TabSlotKind)kind, (byte)bookSlot), WorldScreen.TabSlotUseOf(tab, slot));

    [Theory]
    [InlineData(HudTab.Stats)]
    [InlineData(HudTab.ExtendedStats)]
    [InlineData(HudTab.Tools)]
    public void ATabWithNoSlotsTakesNoNumberKey(HudTab tab)
    {
        var e = new KeyDownEvent { Key = Keys.D1 };

        Assert.Null(WorldScreen.TabSlotUseOf(tab, 1));
        Assert.False(WorldScreen.HandleSlotKey(e, tab, _ => Assert.Fail("the hotbar"), (_, _) => Assert.Fail("a slot")));
        Assert.False(e.Handled);
    }

    [Fact]
    public void AKeyEventForgetsTheRepeatAtAReset()
    {
        var e = new KeyDownEvent { Key = Keys.D1, IsRepeat = true };

        e.Reset();

        Assert.False(e.IsRepeat);
    }
}
