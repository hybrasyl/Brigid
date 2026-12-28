#region
using Brigid.Definitions;
using Brigid.Screens;
using Brigid.Systems.Keybinds;
using Microsoft.Xna.Framework.Input;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-156 Q1: while / hides the new HUD, a key that acts on the HUD shows it and does no more, so it closes no window,
///     changes no tab and cancels no trade that the player cannot see. A key that does not act on the HUD still works.
/// </summary>
[Collection("Keybinds")]
public sealed class HiddenHudKeyTests
{
    private static KeyDownEvent Key(Keys key, bool shift = false)
        => new() { Key = key, Modifiers = shift ? KeyModifiers.Shift : KeyModifiers.None };

    [Theory]
    [InlineData(Keys.A, false)]
    [InlineData(Keys.S, false)]
    [InlineData(Keys.F, false)]
    [InlineData(Keys.F, true)]
    [InlineData(Keys.G, false)]
    [InlineData(Keys.G, true)]
    [InlineData(Keys.W, false)]
    [InlineData(Keys.F7, false)]
    [InlineData(Keys.E, false)]
    [InlineData(Keys.R, false)]
    [InlineData(Keys.T, false)]
    [InlineData(Keys.Y, false)]
    [InlineData(Keys.Enter, false)]
    public void AKeyOfTheHudShowsIt(Keys key, bool shift)
    {
        Keybinds.ResetAll();

        Assert.True(WorldScreen.ShowsHiddenHud(Key(key, shift), stackCount: 0, targeting: false, HudLayout.New));
        Assert.True(WorldScreen.ShowsHiddenHud(Key(key, shift), stackCount: 1, targeting: false, HudLayout.New));
    }

    [Theory]
    [InlineData(Keys.Up)]
    [InlineData(Keys.Space)]
    [InlineData(Keys.D1)]
    [InlineData(Keys.Q)]
    [InlineData(Keys.F4)]
    [InlineData(Keys.Tab)]
    [InlineData(Keys.OemQuestion)]
    public void AKeyThatDoesNotActOnTheHudStillWorks(Keys key)
    {
        Keybinds.ResetAll();

        Assert.False(WorldScreen.ShowsHiddenHud(Key(key), stackCount: 0, targeting: false, HudLayout.New));
    }

    //the tab keys of the retail layouts do nothing on the new HUD, so the player can bind them to another action
    [Theory]
    [InlineData(Keys.A, true)]
    [InlineData(Keys.S, true)]
    [InlineData(Keys.D, false)]
    [InlineData(Keys.D, true)]
    [InlineData(Keys.H, false)]
    public void ATabKeyThatDoesNothingOnTheNewHudDoesNotShowIt(Keys key, bool shift)
    {
        Keybinds.ResetAll();

        Assert.False(WorldScreen.ShowsHiddenHud(Key(key, shift), stackCount: 0, targeting: false, HudLayout.New));
    }

    //on a retail layout each tab key selects a tab of the bottom area, so each one shows the hidden HUD
    [Theory]
    [InlineData(Keys.A, true, HudLayout.Regular)]
    [InlineData(Keys.S, true, HudLayout.Regular)]
    [InlineData(Keys.D, false, HudLayout.Mini)]
    [InlineData(Keys.D, true, HudLayout.Mini)]
    [InlineData(Keys.H, false, HudLayout.Regular)]
    [InlineData(Keys.G, true, HudLayout.Mini)]
    public void OnARetailLayoutEachTabKeyShowsTheHud(Keys key, bool shift, HudLayout layout)
    {
        Keybinds.ResetAll();

        Assert.True(WorldScreen.ShowsHiddenHud(Key(key, shift), stackCount: 0, targeting: false, layout));
        Assert.False(WorldScreen.ShowsHiddenHud(Key(Keys.Space), stackCount: 0, targeting: false, layout));
    }

    //a window key of a retail layout opens a popup, which / does not hide, so the first press opens it
    [Theory]
    [InlineData(Keys.W)]
    [InlineData(Keys.E)]
    [InlineData(Keys.R)]
    [InlineData(Keys.T)]
    [InlineData(Keys.Y)]
    [InlineData(Keys.F7)]
    public void OnARetailLayoutAPopupKeyStillWorks(Keys key)
    {
        Keybinds.ResetAll();

        Assert.False(WorldScreen.ShowsHiddenHud(Key(key), stackCount: 0, targeting: false, HudLayout.Regular));
        Assert.True(WorldScreen.ShowsHiddenHud(Key(Keys.Enter), stackCount: 0, targeting: false, HudLayout.Regular));
    }

    //a layout key that the player binds to a digit types the digit in the Gold prompt
    [Fact]
    public void TheGoldPromptPassesALayoutKeyThatTypesNoDigit()
    {
        Keybinds.ResetAll();

        try
        {
            Assert.True(WorldScreen.PassesGoldPrompt(Key(Keys.OemQuestion)));

            Keybinds.SetBinding(CommandId.World_SwapHudLayout, new KeyChord(Keys.NumPad5, ChordMods.None));
            Assert.False(WorldScreen.PassesGoldPrompt(Key(Keys.NumPad5)));
        } finally
        {
            Keybinds.ResetAll();
        }
    }

    //Escape goes to a popup first, so it shows the HUD only while no popup is open
    [Fact]
    public void EscapeShowsTheHudOnlyWithNoPopup()
    {
        Keybinds.ResetAll();

        Assert.True(WorldScreen.ShowsHiddenHud(Key(Keys.Escape), stackCount: 0, targeting: false, HudLayout.New));
        Assert.False(WorldScreen.ShowsHiddenHud(Key(Keys.Escape), stackCount: 1, targeting: false, HudLayout.New));
    }

    //Escape cancels a spell that waits for a target, also while / hides the HUD, so it does not show the HUD then
    [Fact]
    public void EscapeCancelsTheTargetAndDoesNotShowTheHud()
    {
        Assert.False(WorldScreen.ShowsHiddenHud(Key(Keys.Escape), stackCount: 0, targeting: true, HudLayout.New));
    }

    //a key that the player binds to a window of the HUD shows it too
    [Fact]
    public void ARebindingKeepsTheRule()
    {
        Keybinds.ResetAll();

        try
        {
            Keybinds.SetBinding(CommandId.World_TownMap, new KeyChord(Keys.K, ChordMods.None));

            Assert.True(WorldScreen.ShowsHiddenHud(Key(Keys.K), stackCount: 0, targeting: false, HudLayout.New));
            Assert.False(WorldScreen.ShowsHiddenHud(Key(Keys.T), stackCount: 0, targeting: false, HudLayout.New));
        } finally
        {
            Keybinds.ResetAll();
        }
    }
}
