#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Popups.Options;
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

/// <summary>
///     BRIG-42: the slot keys and the emote keys are commands. The defaults are the number row, as before; the player can
///     change each one, a conflict shows, and each display of a slot key or an emote key follows the change.
/// </summary>
[Collection("FontEngine")]
public sealed class NumberRowKeybindTests : IDisposable
{
    //1 to 9, 0, - and =
    private static readonly Keys[] Row =
        [Keys.D1, Keys.D2, Keys.D3, Keys.D4, Keys.D5, Keys.D6, Keys.D7, Keys.D8, Keys.D9, Keys.D0, Keys.OemMinus, Keys.OemPlus];

    //as InputBuffer reports Ctrl on Windows and Linux: it is also the primary modifier
    private const KeyModifiers Ctrl = KeyModifiers.Ctrl | KeyModifiers.Meta;

    private readonly string File = Path.Combine(Path.GetTempPath(), $"brigid-keybinds-{Guid.NewGuid():N}.json");

    public NumberRowKeybindTests()
    {
        FontEngine.Initialize(0);
        Keybinds.ResetAll();
    }

    public void Dispose()
    {
        Keybinds.ResetAll();
        System.IO.File.Delete(File);
    }

    private static KeyDownEvent Press(Keys key, KeyModifiers modifiers = KeyModifiers.None, bool repeat = false)
        => new() { Key = key, Modifiers = modifiers, IsRepeat = repeat };

    //--- the defaults ---

    [Fact]
    public void TheNumberRowIsTheSlots()
    {
        Assert.Equal(Hotbar.SLOTS, Keybinds.SlotCommands.Length);
        Assert.Equal(Enumerable.Range(0, Hotbar.SLOTS), Row.Select(key => Keybinds.SlotOf(Press(key))!.Value));
        Assert.Equal(["1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "-", "="], Keybinds.SlotCommands.Select(KeybindCatalog.ShortKeyText));
    }

    //the values of the body animations go on the wire: Ctrl is 9-17 and 21-22, Ctrl+Alt 23-33, Alt 34-44
    [Fact]
    public void TheNumberRowWithCtrlAndAltIsTheEmotes()
    {
        Assert.Equal([9, 10, 11, 12, 13, 14, 15, 16, 17, 21, 22], EmotesWith(Ctrl));
        Assert.Equal(Enumerable.Range(23, 11), EmotesWith(Ctrl | KeyModifiers.Alt));
        Assert.Equal(Enumerable.Range(34, 11), EmotesWith(KeyModifiers.Alt));

        static IEnumerable<int> EmotesWith(KeyModifiers modifiers) => Row.Take(11).Select(key => (int)EmoteKeys.Of(Press(key, modifiers))!.Value);
    }

    //the name of a command is in the saved key files, so it names the emote and not its place
    [Fact]
    public void AnEmoteCommandHasTheNameOfItsEmote()
        => Assert.All(EmoteKeys.All, emote => Assert.Equal($"Emote_{emote.Emote}", emote.Id.ToString()));

    //an emote chord is no slot, so an emote that cannot play now uses no slot
    [Fact]
    public void AnEmoteKeyIsNeverASlotKey()
    {
        foreach (var modifiers in new[] { Ctrl, KeyModifiers.Alt, Ctrl | KeyModifiers.Alt, KeyModifiers.Shift, KeyModifiers.Meta })
            Assert.All(Row, key => Assert.Null(Keybinds.SlotOf(Press(key, modifiers))));

        Assert.Null(Keybinds.SlotOf(Press(Keys.Q)));
        Assert.Null(Keybinds.SlotOf(Press(Keys.NumPad1)));
    }

    //the repeat of a slot key stays a slot key, also when a step has the same key: the world screen consumes it, so a held
    //slot key does not walk the player
    [Fact]
    public void ARepeatOfAHeldKeyIsStillItsSlotOrItsEmote()
    {
        Keybinds.SetBinding(CommandId.World_Slot1, new KeyChord(Keys.C));

        Assert.True(Keybinds.Matches(Press(Keys.C, repeat: true), CommandId.Move_Up));
        Assert.Equal(0, Keybinds.SlotOf(Press(Keys.C, repeat: true)));
        Assert.Equal(BodyAnimation.Smile, EmoteKeys.Of(Press(Keys.D1, Ctrl, repeat: true)));
    }

    //--- a change of a key ---

    [Fact]
    public void AChangedKeyTakesEffectAtOnce_AndIsInTheFile()
    {
        Keybinds.SetChord(CommandId.World_Slot3, ChordSlot.Primary, new KeyChord(Keys.NumPad3));
        Keybinds.SetChord(CommandId.Emote_Wave, ChordSlot.Primary, new KeyChord(Keys.U));
        Check();

        Keybinds.Save(File);
        Keybinds.ResetAll();
        Assert.Equal(2, Keybinds.SlotOf(Press(Keys.D3)));

        //a label that holds a key name reads it again after a load
        var generation = Keybinds.Generation;
        Keybinds.Load(File);
        Assert.NotEqual(generation, Keybinds.Generation);
        Check();
        Assert.Contains("\"World_Slot3\"", System.IO.File.ReadAllText(File));

        static void Check()
        {
            Assert.Equal(2, Keybinds.SlotOf(Press(Keys.NumPad3)));
            Assert.Null(Keybinds.SlotOf(Press(Keys.D3)));
            Assert.Equal(BodyAnimation.Wave, EmoteKeys.Of(Press(Keys.U)));
            Assert.Null(EmoteKeys.Of(Press(Keys.OemMinus, Ctrl)));
        }
    }

    [Fact]
    public void AnotherCommandOnTheNumberRowIsAConflict()
    {
        Assert.Equal([CommandId.World_Slot5], Conflicts(CommandId.World_TownMap, new KeyChord(Keys.D5)));
        Assert.Equal([CommandId.Emote_Yelling], Conflicts(CommandId.World_TownMap, new KeyChord(Keys.D3, ChordMods.Alt)));
        Assert.Equal([CommandId.World_Shout], Conflicts(CommandId.World_Slot2, new KeyChord(Keys.D1, ChordMods.Shift)));

        //a free chord of the number row has no warning now
        Assert.Empty(Conflicts(CommandId.World_TownMap, new KeyChord(Keys.D2, ChordMods.Shift)));

        static IReadOnlyList<CommandId> Conflicts(CommandId id, KeyChord chord) => Keybinds.FindConflicts(id, chord, KeybindContext.WorldHud);
    }

    [Fact]
    public void TheCaptureNamesTheSlotThatHasTheKey()
    {
        using var capture = new KeybindCaptureControl();
        capture.Show(CommandId.World_TownMap, ChordSlot.Primary);

        capture.OnKeyDown(Press(Keys.D5));
        Assert.Contains("Also used by: Slot 5", TextsOf(capture));

        capture.OnKeyDown(Press(Keys.D5, KeyModifiers.Shift));
        Assert.Contains("OK", TextsOf(capture));
        capture.Hide();
    }

    //F11 and F12 act before the keybinds, so a command on them would also open the overlay or take a screenshot
    [Theory]
    [InlineData(Keys.F11)]
    [InlineData(Keys.F12)]
    public void TheCaptureRefusesAKeyOfTheClient(Keys key)
    {
        using var capture = new KeybindCaptureControl();
        var set = capture.Children.OfType<TextButton>().Single(static button => button.Name == "set");
        capture.Show(CommandId.World_TownMap, ChordSlot.Primary);

        capture.OnKeyDown(Press(Keys.U));
        Assert.True(set.Enabled);

        capture.OnKeyDown(Press(key, KeyModifiers.Shift));
        Assert.Contains("The client uses this key", TextsOf(capture));
        Assert.False(set.Enabled);
        capture.Hide();
    }

    //--- alt and enter ---

    private sealed class KeyPanel : UIPanel
    {
        public readonly List<bool> Keys = [];

        public override void OnKeyDown(KeyDownEvent e)
        {
            Keys.Add(e.IsRepeat);
            e.Handled = true;
        }
    }

    //the window size key acts while the player types; a slot on another chord of alt and enter does not
    [Fact]
    public void OnlyTheWindowSizeKeyPassesTheFocusedField()
    {
        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        using var root = new KeyPanel { Width = 100, Height = 100 };
        var form = new KeyPanel { Width = 50, Height = 50 };
        root.AddChild(form);
        dispatcher.SetExplicitFocus(form);
        Keybinds.SetBinding(CommandId.World_Slot1, new KeyChord(Keys.Enter, ChordMods.Shift | ChordMods.Alt));

        dispatcher.DispatchKeyboardEvent(root, Press(Keys.Enter, KeyModifiers.Alt));
        dispatcher.DispatchKeyboardEvent(root, Press(Keys.Enter, KeyModifiers.Alt, repeat: true));
        Assert.Equal([false], root.Keys);
        Assert.Empty(form.Keys);

        dispatcher.DispatchKeyboardEvent(root, Press(Keys.Enter, KeyModifiers.Shift | KeyModifiers.Alt));
        Assert.Single(root.Keys);
        Assert.Single(form.Keys);

        //with the window size on another key, a slot on alt+enter does not act in the field
        Keybinds.SetBinding(CommandId.World_CycleWindowSize, new KeyChord(Keys.F6));
        dispatcher.DispatchKeyboardEvent(root, Press(Keys.Enter, KeyModifiers.Alt));
        Assert.Single(root.Keys);
        Assert.Equal(2, form.Keys.Count);
    }

    //--- the displays ---

    //Ctrl and Cmd are two keys on macOS, so their labels differ
    [Fact]
    public void ASlotLabelTellsCmdFromCtrl()
    {
        Keybinds.SetBinding(CommandId.World_Slot1, new KeyChord(Keys.U, ChordMods.Meta));
        Keybinds.SetBinding(CommandId.World_Slot2, new KeyChord(Keys.U, ChordMods.Ctrl));

        Assert.Equal(["M-U", "C-U"], new[] { CommandId.World_Slot1, CommandId.World_Slot2 }.Select(static id => KeybindCatalog.ShortKeyText(id, KeybindCatalog.CMD)));
        Assert.Equal("C-U", KeybindCatalog.ShortKeyText(CommandId.World_Slot1, "Ctrl"));
    }

    [Theory]
    [InlineData(Keys.NumPad3, ChordMods.None, "N3")]
    [InlineData(Keys.PageUp, ChordMods.Shift, "S-PgU")]
    [InlineData(Keys.D1, ChordMods.Ctrl, "C-1")]
    [InlineData(Keys.F, ChordMods.Shift | ChordMods.Alt, "SA-F")]
    public void ASlotLabelIsShort(Keys key, ChordMods mods, string label)
    {
        Keybinds.SetBinding(CommandId.World_Slot1, new KeyChord(key, mods));

        Assert.Equal(label, KeybindCatalog.ShortKeyText(CommandId.World_Slot1));
    }

    [Fact]
    public void ASlotLabelShowsTheAlternateKey_OrNothing()
    {
        Keybinds.SetBinding(CommandId.World_Slot1, new KeyBinding(new KeyChord(Keys.None), new KeyChord(Keys.U)));
        Assert.Equal("U", KeybindCatalog.ShortKeyText(CommandId.World_Slot1));

        Keybinds.SetBinding(CommandId.World_Slot1, new KeyChord(Keys.None));
        Assert.Equal(string.Empty, KeybindCatalog.ShortKeyText(CommandId.World_Slot1));
    }

    [Fact]
    public void TheHotbarShowsAChangedKeyAtItsNextUpdate()
    {
        using var tooltip = new HudTooltip();
        using var hotbar = new HotbarControl(new Hotbar(new SkillBook(), new SpellBook(), new Inventory(), new Equipment()), tooltip);
        hotbar.Update(new GameTime());
        Assert.Equal("3", hotbar.SlotAt(2).KeyShown);

        Keybinds.SetChord(CommandId.World_Slot3, ChordSlot.Primary, new KeyChord(Keys.U));
        hotbar.Update(new GameTime());
        Assert.Equal("U", hotbar.SlotAt(2).KeyShown);

        Keybinds.ResetToDefault(CommandId.World_Slot3);
        hotbar.Update(new GameTime());
        Assert.Equal("3", hotbar.SlotAt(2).KeyShown);
    }

    //two modifiers with a key of three letters can be 3 px too wide in one face, and the label then sets its letters closer
    [Theory]
    [InlineData(ChordMods.None, Keys.W, Keys.NumPad2, Keys.PageDown, Keys.F12)]
    [InlineData(ChordMods.Alt, Keys.W, Keys.NumPad2, Keys.PageDown, Keys.F12)]
    [InlineData(ChordMods.Shift | ChordMods.Alt, Keys.W, Keys.NumPad2, Keys.F6)]
    public void AChangedKeyFitsItsHotbarSlotInEachFace(ChordMods mods, params Keys[] keys)
    {
        using var tooltip = new HudTooltip();
        using var hotbar = new HotbarControl(new Hotbar(new SkillBook(), new SpellBook(), new Inventory(), new Equipment()), tooltip);

        try
        {
            for (var face = 0; face < FontEngine.Instance.FontCount; face++)
            {
                FontEngine.Instance.SetActiveFont(face);

                foreach (var key in keys)
                {
                    Keybinds.SetBinding(CommandId.World_Slot3, new KeyChord(key, mods));
                    hotbar.Update(new GameTime());

                    var label = hotbar.SlotAt(2).Children.OfType<UILabel>().Single(static child => child.Name == "key");
                    var size = label.TextSize == TextSize.Small ? FontEngine.Instance.SmallSize : FontEngine.Instance.UiSize;
                    var width = TextRenderer.MeasureWidth(label.Text, size);
                    Assert.True(width <= label.Width, $"face {face}: {label.Text} is {width} px in {label.Width}");
                }
            }
        } finally
        {
            FontEngine.Instance.SetActiveFont(0);
        }
    }

    private static List<string> TextsOf(UIElement element)
        => element is UIPanel panel
            ? [.. panel.Children.Where(static child => child.Visible).SelectMany(TextsOf)]
            : element is UILabel label ? [label.Text] : [];
}
