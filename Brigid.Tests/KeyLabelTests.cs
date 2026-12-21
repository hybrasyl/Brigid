using Brigid.Definitions;
using Brigid.Systems.Keybinds;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace Brigid.Tests;

// The text shortcuts follow the label of a key, and the world keys its place (BRIG-83). A QWERTZ key event is the key at
// the place of QWERTY's Y with the label Z; an AZERTY one is the key at the place of A with the label Q.
[Collection("Keybinds")]
public sealed class KeyLabelTests : IDisposable
{
    public KeyLabelTests() => Keybinds.ResetAll();

    public void Dispose()
    {
        KeyLabels.SetLayoutForTests(null);
        Keybinds.ResetAll();
    }

    //the press of the primary modifier with a key: Ctrl sets Ctrl and Meta on Windows and Linux, Cmd sets Meta on macOS
    private static KeyDownEvent Press(Keys position, Keys label, bool primary = false, bool shift = false)
    {
        var mods = KeyModifiers.None;

        if (primary)
            mods |= OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Ctrl | KeyModifiers.Meta;

        if (shift)
            mods |= KeyModifiers.Shift;

        return new KeyDownEvent { Key = position, LabelKey = label, Modifiers = mods };
    }

    //AZERTY swaps A and Q, and Z and W, puts M at the place of QWERTY's semicolon and a comma at the place of its M, and
    //puts an apostrophe on the key of 4
    private static readonly Dictionary<Keys, int> Azerty = new()
    {
        [Keys.A] = 'q',
        [Keys.Q] = 'a',
        [Keys.Z] = 'w',
        [Keys.W] = 'z',
        [Keys.OemSemicolon] = 'm',
        [Keys.M] = ',',
        [Keys.D4] = '\''
    };

    //QWERTZ puts ß on the key of minus, a minus on the key of slash, Ä on the key of the apostrophe, and Ö at the place
    //of the semicolon
    private static readonly Dictionary<Keys, int> Qwertz = new()
    {
        [Keys.Y] = 'z',
        [Keys.Z] = 'y',
        [Keys.OemMinus] = 0xDF,
        [Keys.OemQuestion] = '-',
        [Keys.OemQuotes] = 0xE4,
        [Keys.OemSemicolon] = 0xF6
    };

    //Hungarian QWERTZ puts 0 on the key left of 1, and Ö at the place of QWERTY's 0
    private static readonly Dictionary<Keys, int> Hungarian = new()
    {
        [Keys.OemTilde] = '0',
        [Keys.D0] = 0xF6
    };

    //a layout that puts ö at the place of X and the letter x on the key of B
    private static readonly Dictionary<Keys, int> XElsewhere = new()
    {
        [Keys.X] = 0xF6,
        [Keys.B] = 'x'
    };

    private static Func<Keys, int> Layout(Dictionary<Keys, int> keycodes) => key => keycodes.TryGetValue(key, out var keycode) ? keycode : KeyLabels.UsKeycode(key);

    //a Cyrillic layout: no key gives a Latin letter
    private static int Cyrillic(Keys key) => key is >= Keys.A and <= Keys.Z ? 0x430 + (key - Keys.A) : KeyLabels.UsKeycode(key);

    [Theory]
    [InlineData('a', Keys.Q, Keys.A)]
    [InlineData('z', Keys.Y, Keys.Z)]
    [InlineData('7', Keys.D7, Keys.D7)]
    [InlineData(';', Keys.Z, Keys.OemSemicolon)]
    [InlineData('/', Keys.OemOpenBrackets, Keys.OemQuestion)]
    public void AKeycodeOfTheLabelSetNamesItsKey(int keycode, Keys position, Keys expected)
        => Assert.Equal(expected, KeyLabels.FromKeycode(keycode, position));

    [Theory]
    [InlineData(0xE9)]                //é, on the key of 2 on AZERTY
    [InlineData(0x444)]               //ф, on the key of A on a Russian layout
    [InlineData((1 << 30) | 79)]      //the right arrow, a key with no character
    [InlineData(0)]                   //no keycode: a key event that the test driver pushes
    public void AKeycodeOutsideTheLabelSetTakesThePositionOfItsKey(int keycode)
        => Assert.Equal(Keys.A, KeyLabels.FromKeycode(keycode, Keys.A));

    [Fact]
    public void OnQwertzUndoAndRedoAreOnTheKeyMarkedZ()
    {
        Assert.Equal(CommandId.Editor_Undo, Keybinds.Resolve(Press(Keys.Y, Keys.Z, primary: true), KeybindContext.TextEditing));
        Assert.Equal(CommandId.Editor_Redo, Keybinds.Resolve(Press(Keys.Y, Keys.Z, primary: true, shift: true), KeybindContext.TextEditing));
        Assert.NotEqual(CommandId.Editor_Undo, Keybinds.Resolve(Press(Keys.Z, Keys.Y, primary: true), KeybindContext.TextEditing));
    }

    [Fact]
    public void OnAzertySelectAllIsOnTheKeyMarkedA()
    {
        Assert.Equal(CommandId.Editor_SelectAll, Keybinds.Resolve(Press(Keys.Q, Keys.A, primary: true), KeybindContext.TextEditing));
        Assert.Equal(CommandId.Read_SelectAll, Keybinds.Resolve(Press(Keys.Q, Keys.A, primary: true), KeybindContext.ReadView));
        Assert.Null(Keybinds.Resolve(Press(Keys.A, Keys.Q, primary: true), KeybindContext.TextEditing));
    }

    [Fact]
    public void TheWorldKeysStayAtTheirPlace()
    {
        //the inventory tab is the key at the place of QWERTY's A, marked Q on AZERTY
        Assert.True(Keybinds.Matches(Press(Keys.A, Keys.Q), CommandId.World_TabInventory));
        Assert.False(Keybinds.Matches(Press(Keys.Q, Keys.A), CommandId.World_TabInventory));
        Assert.True(Keybinds.Matches(Press(Keys.Q, Keys.A), CommandId.World_TogglePauseMenu));

        //movement's Z is the key at the place of QWERTY's Z, marked Y on QWERTZ
        Assert.True(Keybinds.Matches(Press(Keys.Z, Keys.Y), CommandId.Move_Left));
    }

    [Theory]
    [InlineData(KeyMatch.Label, Keys.Z)]
    [InlineData(KeyMatch.Position, Keys.Y)]
    public void ACapturedChordTakesTheKeyOfItsMatch(KeyMatch match, Keys expected)
        => Assert.Equal(expected, Keybinds.ChordFromEvent(Press(Keys.Y, Keys.Z, primary: true), match)?.Key);

    [Fact]
    public void AChordCapturedForATextCommandMatchesTheSameKeyAgain()
    {
        var press = Press(Keys.Y, Keys.Z, primary: true);
        Keybinds.SetBinding(CommandId.Editor_Paste, Keybinds.ChordFromEvent(press, Keybinds.MatchOf(CommandId.Editor_Paste))!.Value);

        Assert.True(Keybinds.Matches(press, CommandId.Editor_Paste));
    }

    [Fact]
    public void AKeybindsFileFromBeforeTheLabelsLoadsAndSavesWithNoChange()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "brigid-keylabels-test-" + Guid.NewGuid().ToString("N"));
        var file = Path.Combine(tempDir, Keybinds.FILE_NAME);
        var before = """
                     {
                       "Editor_Paste": {
                         "Primary": {
                           "Key": "B",
                           "Mods": "Meta"
                         },
                         "Secondary": null
                       }
                     }
                     """;

        try
        {
            Directory.CreateDirectory(tempDir);
            File.WriteAllText(file, before);

            Keybinds.Load(file);

            Assert.Equal(new KeyChord(Keys.B, ChordMods.Meta), Keybinds.Effective(CommandId.Editor_Paste).Primary);
            Assert.True(Keybinds.Matches(Press(Keys.N, Keys.B, primary: true), CommandId.Editor_Paste));

            Keybinds.Save(file);
            Assert.Equal(before.ReplaceLineEndings(), File.ReadAllText(file).ReplaceLineEndings());
        } finally
        {
                if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void AWorldKeyShowsTheLabelOfItsPlaceOnTheLayout()
    {
        KeyLabels.SetLayoutForTests(Layout(Azerty));

        Assert.Equal("Q", KeybindCatalog.KeyText(CommandId.World_TabInventory));
        Assert.Equal("Z", KeybindCatalog.KeyText(CommandId.World_ToggleBoard));
        Assert.Equal(",", KeybindCatalog.Format(new KeyChord(Keys.M), KeyMatch.Position));
        Assert.Equal("M", KeybindCatalog.Format(new KeyChord(Keys.OemSemicolon), KeyMatch.Position));
    }

    [Fact]
    public void ATextShortcutShowsItsLabelAndTheNumberRowItsDigit()
    {
        KeyLabels.SetLayoutForTests(Layout(Azerty));

        Assert.EndsWith("+Z", KeybindCatalog.KeyText(CommandId.Editor_Undo));
        Assert.EndsWith("+A", KeybindCatalog.KeyText(CommandId.Editor_SelectAll));
        Assert.Equal("Shift+4", KeybindCatalog.Format(new KeyChord(Keys.D4, ChordMods.Shift), KeyMatch.Position));
    }

    //0 names one key: the key that the layout marks 0
    [Fact]
    public void ADigitOnAnotherKeyDoesNotNameTheNumberRow()
    {
        KeyLabels.SetLayoutForTests(Layout(Hungarian));

        Assert.Equal("Ö", KeybindCatalog.Format(new KeyChord(Keys.D0), KeyMatch.Position));
        Assert.Equal("0", KeybindCatalog.KeyText(CommandId.World_UnequipWeaponShield));
        Assert.Equal("9", KeybindCatalog.Format(new KeyChord(Keys.D9), KeyMatch.Position));

        //a text shortcut on 0 is on the key marked 0
        Assert.Equal("0", KeybindCatalog.Format(new KeyChord(Keys.D0), KeyMatch.Label));
    }

    //the keypad's minus has the keycode of its scancode (86), and the main minus of QWERTZ is on the key of slash
    [Fact]
    public void AKeypadKeyKeepsItsKeyOnEachLayout()
    {
        KeyLabels.SetLayoutForTests(Layout(Qwertz));

        Assert.Equal(Keys.OemMinus, KeyLabels.FromKeycode((1 << 30) | 86, Keys.OemMinus));
        Assert.Equal(Keys.None, KeyLabels.FromKeycode(0xDF, Keys.OemMinus));
    }

    //Portuguese on X11 has a dead tilde, a key with no character, at the place of the backslash, and the backslash at the
    //left of 1
    [Fact]
    public void ADeadKeyWhoseLabelIsOnAnotherKeyHasNoLabel()
    {
        KeyLabels.SetLayoutForTests(key => key == Keys.OemTilde ? '\\' : key == Keys.OemPipe ? (1 << 30) | 49 : KeyLabels.UsKeycode(key));

        Assert.Equal(Keys.None, KeyLabels.FromKeycode((1 << 30) | 49, Keys.OemPipe));
        Assert.Equal(Keys.OemPipe, KeyLabels.FromKeycode('\\', Keys.OemTilde));
        Assert.Equal(Keys.Right, KeyLabels.FromKeycode((1 << 30) | 79, Keys.Right));
    }

    //UK has # at the US place of the backslash, and the backslash on the ISO key: a text shortcut can be on each of the two
    [Fact]
    public void OnUkTheHashKeyAndTheIsoKeyAreTwoKeys()
    {
        KeyLabels.SetLayoutForTests(key => key == Keys.OemPipe ? '#' : key == Keys.OemBackslash ? '\\' : KeyLabels.UsKeycode(key));

        Assert.Equal(Keys.OemPipe, KeyLabels.FromKeycode('#', Keys.OemPipe));
        Assert.Equal(Keys.OemBackslash, KeyLabels.FromKeycode('\\', Keys.OemBackslash));
        Assert.Equal("#", KeybindCatalog.Format(new KeyChord(Keys.OemPipe), KeyMatch.Label));
        Assert.Equal("\\", KeybindCatalog.Format(new KeyChord(Keys.OemBackslash), KeyMatch.Label));
    }

    //the Brazilian ABNT2 has the backslash on the ISO key only, and ] at the US place of the backslash
    [Fact]
    public void TheIsoKeyHasTheLabelOfItsCharacterWhenTheUsPlaceHasAnother()
    {
        KeyLabels.SetLayoutForTests(key => key == Keys.OemPipe ? ']' : key == Keys.OemBackslash ? '\\' : KeyLabels.UsKeycode(key));

        Assert.Equal(Keys.OemPipe, KeyLabels.FromKeycode('\\', Keys.OemBackslash));
        Assert.Equal(Keys.OemCloseBrackets, KeyLabels.FromKeycode(']', Keys.OemPipe));
        Assert.Equal("\\", KeybindCatalog.Format(new KeyChord(Keys.OemPipe), KeyMatch.Label));
    }

    //a Colemak for ISO keyboards has Z on the ISO key, and another letter at the place of QWERTY's Z
    [Fact]
    public void ALetterOnTheIsoKeyIsItsLabel()
    {
        KeyLabels.SetLayoutForTests(key => key == Keys.OemBackslash ? 'z' : key == Keys.Z ? 'x' : KeyLabels.UsKeycode(key));

        Assert.Equal(Keys.Z, KeyLabels.FromKeycode('z', Keys.OemBackslash));
        Assert.Equal("Z", KeybindCatalog.Format(new KeyChord(Keys.OemBackslash), KeyMatch.Position));
    }

    //QWERTZ has no key with a slash, and the minus at its place: a shortcut on the slash does not run from the minus
    [Fact]
    public void ATextShortcutDoesNotTakeTheNameOfAnotherLabel()
    {
        KeyLabels.SetLayoutForTests(Layout(Qwertz));

        Assert.Equal("/", KeybindCatalog.Format(new KeyChord(Keys.OemQuestion), KeyMatch.Label));
    }

    //a label that no key of the layout has shows the character of its place
    [Fact]
    public void ATextShortcutOnAKeyWithNoLabelShowsTheCharacterOfItsPlace()
    {
        KeyLabels.SetLayoutForTests(Layout(Qwertz));

        Assert.Equal("Ö", KeybindCatalog.Format(new KeyChord(KeyLabels.FromKeycode(0xF6, Keys.OemSemicolon)), KeyMatch.Label));
        Assert.Equal("-", KeybindCatalog.Format(new KeyChord(Keys.OemMinus), KeyMatch.Label));
        Assert.Equal("Up", KeybindCatalog.Format(new KeyChord(Keys.Up), KeyMatch.Label));

        //a Cyrillic keyboard has the Latin letters on its keys too
        KeyLabels.SetLayoutForTests(Cyrillic);
        Assert.Equal("Z", KeybindCatalog.Format(new KeyChord(Keys.Z), KeyMatch.Label));
    }

    //the ISO key is between the left Shift and Z
    [Fact]
    public void TheIsoKeyHasAKeyAndAName()
    {
        const int SCANCODE_ISO = 100;
        Assert.Equal(Keys.OemBackslash, InputBuffer.TranslateScancode(SCANCODE_ISO));
        Assert.Equal(Keys.OemBackslash, KeyLabels.FromKeycode('<', Keys.OemBackslash));
        Assert.Equal("<", KeybindCatalog.Format(new KeyChord(Keys.OemBackslash), KeyMatch.Label));

        KeyLabels.SetLayoutForTests(key => key == Keys.OemBackslash ? '>' : KeyLabels.UsKeycode(key));

        Assert.Equal(">", KeybindCatalog.Format(new KeyChord(Keys.OemBackslash), KeyMatch.Position));
    }

    [Fact]
    public void ACommandWithOnlyAnAlternateChordShowsThatChord()
    {
        Assert.Null(KeybindCatalog.KeyText(CommandId.World_ToggleHelp));

        Keybinds.SetBinding(CommandId.World_ToggleHelp, new KeyBinding(new KeyChord(Keys.None), new KeyChord(Keys.K)));

        Assert.Equal("K", KeybindCatalog.KeyText(CommandId.World_ToggleHelp));
    }

    [Fact]
    public void AKeyWhoseLetterIsOnAnotherKeyHasNoLabel()
    {
        KeyLabels.SetLayoutForTests(Layout(XElsewhere));

        Assert.Equal(Keys.None, KeyLabels.FromKeycode(0xF6, Keys.X));
        Assert.Equal(Keys.X, KeyLabels.FromKeycode('x', Keys.B));

        //Ctrl and the key marked ö cut nothing; Ctrl and the key marked x cut
        Assert.Null(Keybinds.Resolve(Press(Keys.X, Keys.None, primary: true), KeybindContext.TextEditing));
        Assert.Equal(CommandId.Editor_Cut, Keybinds.Resolve(Press(Keys.B, Keys.X, primary: true), KeybindContext.TextEditing));

        //the capture of a text shortcut waits for a key that has a label
        Assert.Null(Keybinds.ChordFromEvent(Press(Keys.X, Keys.None, primary: true), KeyMatch.Label));
    }

    [Fact]
    public void OnACyrillicLayoutAKeyTakesItsPlace()
    {
        KeyLabels.SetLayoutForTests(Cyrillic);

        Assert.Equal(Keys.A, KeyLabels.FromKeycode(0x444, Keys.A));
    }

    [Fact]
    public void AWorldKeyShowsTheCharacterThatTheLayoutPutsOnIt()
    {
        KeyLabels.SetLayoutForTests(Layout(Qwertz));

        Assert.Equal("ß", KeybindCatalog.Format(new KeyChord(Keys.OemMinus), KeyMatch.Position));
        Assert.Equal("-", KeybindCatalog.Format(new KeyChord(Keys.OemQuestion), KeyMatch.Position));
        Assert.Equal("Ä", KeybindCatalog.Format(new KeyChord(Keys.OemQuotes), KeyMatch.Position));
        Assert.Equal("Z", KeybindCatalog.Format(new KeyChord(Keys.Y), KeyMatch.Position));
        Assert.Equal("Up", KeybindCatalog.Format(new KeyChord(Keys.Up), KeyMatch.Position));
    }
}
