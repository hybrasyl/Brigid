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
}
