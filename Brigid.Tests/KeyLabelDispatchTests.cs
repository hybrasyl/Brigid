using Brigid.Controls.Components;
using Brigid.Definitions;
using Brigid.Systems.Keybinds;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace Brigid.Tests;

// The dispatcher gives a control the label of each key with its place (BRIG-83), and its pooled key event does not keep
// the label of the key before.
[Collection("UITextBoxFocus")]
public sealed class KeyLabelDispatchTests
{
    private sealed class Root : UIPanel
    {
        public readonly List<(Keys Key, Keys Label)> Downs = [];
        public readonly List<(Keys Key, Keys Label)> Ups = [];

        public override void OnKeyDown(KeyDownEvent e) => Downs.Add((e.Key, e.LabelKey));

        public override void OnKeyUp(KeyUpEvent e) => Ups.Add((e.Key, e.LabelKey));
    }

    [Fact]
    public void AControlGetsThePlaceAndTheLabelOfAKey()
    {
        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        var root = new Root();

        dispatcher.DispatchEvents(
            root,
            [
                BufferedInputEvent.ForKeyDown(Keys.Y, KeyModifiers.None) with { LabelKey = Keys.Z },
                BufferedInputEvent.ForKeyUp(Keys.Y, KeyModifiers.None) with { LabelKey = Keys.Z },
                BufferedInputEvent.ForKeyDown(Keys.F5, KeyModifiers.None)
            ],
            0);

        Assert.Equal([(Keys.Y, Keys.Z), (Keys.F5, Keys.F5)], root.Downs);
        Assert.Equal([(Keys.Y, Keys.Z)], root.Ups);
    }

    //the repeats of a held cut come in later frames, when the selection is gone
    [Fact]
    public void ACommandWithNothingToDoDoesNotTypeItsLetter()
    {
        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        var root = new UIPanel { Name = "root", Width = 300, Height = 60 };
        var box = new UITextBox { Name = "box", Width = 200, Height = 14, MaxLength = 100, IsSelectable = true, Text = "hello" };
        root.AddChild(box);
        Keybinds.SetBinding(CommandId.Editor_Cut, new KeyChord(Keys.K));

        try
        {
            box.IsFocused = true;
            dispatcher.SetExplicitFocus(box);
            Assert.False(box.HasSelection);

            dispatcher.DispatchEvents(root, [BufferedInputEvent.ForKeyDown(Keys.K, KeyModifiers.None), BufferedInputEvent.ForTextInput("k")], 0);

            Assert.Equal("hello", box.Text);

            //a key that the box passes on does not keep the command of the key before it
            box.PassesKey = e => e.Key == Keys.J;
            dispatcher.DispatchEvents(root, [BufferedInputEvent.ForKeyDown(Keys.J, KeyModifiers.None), BufferedInputEvent.ForTextInput("j")], 0);

            Assert.Contains('j', box.Text);

            //the text after the release of the command key is not of that key: an IME sends it with no key
            box.ResetText();
            dispatcher.DispatchEvents(
                root,
                [BufferedInputEvent.ForKeyDown(Keys.K, KeyModifiers.None), BufferedInputEvent.ForKeyUp(Keys.K, KeyModifiers.None), BufferedInputEvent.ForTextInput("é")],
                0);

            Assert.Equal("é", box.Text);
        } finally
        {
            Keybinds.ResetAll();
            box.IsFocused = false;
        }
    }

    //a letter that runs a text command types nothing, also from the repeats of a held key
    [Fact]
    public void AKeyThatRunsATextCommandDoesNotTypeItsLetter()
    {
        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        var root = new UIPanel { Name = "root", Width = 300, Height = 60 };
        var box = new UITextBox { Name = "box", Width = 200, Height = 14, MaxLength = 100, IsSelectable = true, Text = "hello" };
        root.AddChild(box);

        Keybinds.SetBinding(CommandId.Editor_SelectAll, new KeyChord(Keys.K));

        try
        {
            box.IsFocused = true;
            dispatcher.SetExplicitFocus(box);

            dispatcher.DispatchEvents(
                root,
                [
                    BufferedInputEvent.ForKeyDown(Keys.K, KeyModifiers.None),
                    BufferedInputEvent.ForTextInput("k"),
                    BufferedInputEvent.ForKeyDown(Keys.K, KeyModifiers.None) with { IsRepeat = true },
                    BufferedInputEvent.ForTextInput("k")
                ],
                0);

            Assert.Equal("hello", box.Text);
            Assert.Equal(5, box.SelectionLength);

            //the next key types, in place of the selection
            dispatcher.DispatchEvents(
                root,
                [BufferedInputEvent.ForKeyDown(Keys.K, KeyModifiers.None), BufferedInputEvent.ForKeyDown(Keys.J, KeyModifiers.None), BufferedInputEvent.ForTextInput("j")],
                0);

            Assert.Equal("j", box.Text);
        } finally
        {
            Keybinds.ResetAll();
            box.IsFocused = false;
        }
    }

    private static void WithFocusedBox(string text, Action<InputDispatcher, UIPanel, UITextBox> test)
    {
        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        var root = new UIPanel { Name = "root", Width = 300, Height = 60 };
        var box = new UITextBox { Name = "box", Width = 200, Height = 14, MaxLength = 100, IsSelectable = true, Text = text };
        root.AddChild(box);

        try
        {
            box.IsFocused = true;
            dispatcher.SetExplicitFocus(box);
            test(dispatcher, root, box);
        } finally
        {
            Keybinds.ResetAll();
            box.IsFocused = false;
        }
    }

    //review of #97: Ctrl+C has no text input, so the text that an IME sends while it is held is all of the player's
    [Fact]
    public void ATextThatComesWhileAShortcutIsHeldKeepsItsFirstCharacter()
        => WithFocusedBox(string.Empty, (dispatcher, root, box) =>
        {
            dispatcher.DispatchEvents(
                root,
                [
                    BufferedInputEvent.ForKeyDown(Keys.C, KeyModifiers.Ctrl | KeyModifiers.Meta),
                    BufferedInputEvent.ForTextInput("東"),
                    BufferedInputEvent.ForTextInput("京"),
                    BufferedInputEvent.ForKeyUp(Keys.C, KeyModifiers.Ctrl | KeyModifiers.Meta)
                ],
                0);

            Assert.Equal("東京", box.Text);
        });

    //review of #97: the text of a key can come in the frame after its press
    [Fact]
    public void TheLetterOfATextCommandInTheNextFrameIsNotTyped()
        => WithFocusedBox("hello", (dispatcher, root, box) =>
        {
            Keybinds.SetBinding(CommandId.Editor_SelectAll, new KeyChord(Keys.K));

            dispatcher.DispatchEvents(root, [BufferedInputEvent.ForKeyDown(Keys.K, KeyModifiers.None)], 0);
            dispatcher.DispatchEvents(root, [BufferedInputEvent.ForTextInput("k"), BufferedInputEvent.ForKeyUp(Keys.K, KeyModifiers.None)], 0);

            Assert.Equal("hello", box.Text);
            Assert.Equal(5, box.SelectionLength);

            //after the release the next text is of another key
            dispatcher.DispatchEvents(root, [BufferedInputEvent.ForTextInput("é")], 0);
            Assert.Equal("é", box.Text);
        });

    //a command key whose text did not come does not take the text of a later frame, once it is released
    [Fact]
    public void AReleaseInALaterFrameEndsTheWaitForTheText()
        => WithFocusedBox("hello", (dispatcher, root, box) =>
        {
            Keybinds.SetBinding(CommandId.Editor_SelectAll, new KeyChord(Keys.K));

            dispatcher.DispatchEvents(root, [BufferedInputEvent.ForKeyDown(Keys.K, KeyModifiers.None)], 0);
            dispatcher.DispatchEvents(root, [BufferedInputEvent.ForKeyUp(Keys.K, KeyModifiers.None)], 0);
            dispatcher.DispatchEvents(root, [BufferedInputEvent.ForTextInput("é")], 0);

            Assert.Equal("é", box.Text);
        });

    //SDL gives a space for Ctrl+Space, so a text command on it does not type the space over its selection
    [Fact]
    public void ATextCommandOnCtrlSpaceDoesNotTypeASpace()
        => WithFocusedBox("hello", (dispatcher, root, box) =>
        {
            Keybinds.SetBinding(CommandId.Editor_SelectAll, new KeyChord(Keys.Space, ChordMods.Meta));

            dispatcher.DispatchEvents(
                root,
                [BufferedInputEvent.ForKeyDown(Keys.Space, KeyModifiers.Ctrl | KeyModifiers.Meta), BufferedInputEvent.ForTextInput(" ")],
                0);

            Assert.Equal("hello", box.Text);
            Assert.Equal(5, box.SelectionLength);
        });

    private sealed class FocusOnKeyPanel(InputDispatcher dispatcher, UITextBox box) : UIPanel
    {
        public override void OnKeyDown(KeyDownEvent e)
        {
            box.IsFocused = true;
            dispatcher.SetExplicitFocus(box);
        }
    }

    //the key of a prompt (Whisper, Shout) that the player holds filled the prompt with its character, from the first repeat
    //in a later frame
    [Fact]
    public void TheRepeatsOfAKeyThatOpensAFieldTypeNothing()
    {
        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        var box = new UITextBox { Name = "box", Width = 200, Height = 14, MaxLength = 100 };
        var root = new FocusOnKeyPanel(dispatcher, box) { Name = "root", Width = 300, Height = 60 };
        root.AddChild(box);
        var press = BufferedInputEvent.ForKeyDown(Keys.D1, KeyModifiers.Shift);

        try
        {
            dispatcher.DispatchEvents(root, [press, BufferedInputEvent.ForTextInput("!")], 0);

            for (var i = 0; i < 3; i++)
                dispatcher.DispatchEvents(root, [press with { IsRepeat = true }, BufferedInputEvent.ForTextInput("!")], 0);

            Assert.Equal(string.Empty, box.Text);

            dispatcher.DispatchEvents(root, [BufferedInputEvent.ForKeyUp(Keys.D1, KeyModifiers.Shift), press, BufferedInputEvent.ForTextInput("!")], 0);
            Assert.Equal("!", box.Text);
        } finally
        {
            box.IsFocused = false;
        }
    }

    //AltGr is Ctrl+Alt, and it types: a text command on it does not type its character too
    [Fact]
    public void ATextCommandOnAltGrDoesNotTypeItsCharacter()
        => WithFocusedBox("hello", (dispatcher, root, box) =>
        {
            Keybinds.SetBinding(CommandId.Editor_SelectAll, new KeyChord(Keys.E, ChordMods.Meta | ChordMods.Alt));

            dispatcher.DispatchEvents(
                root,
                [BufferedInputEvent.ForKeyDown(Keys.E, KeyModifiers.Ctrl | KeyModifiers.Meta | KeyModifiers.Alt), BufferedInputEvent.ForTextInput("€")],
                0);

            Assert.Equal("hello", box.Text);
            Assert.Equal(5, box.SelectionLength);
        });
}
