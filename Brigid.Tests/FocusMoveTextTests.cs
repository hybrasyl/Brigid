using Brigid.Controls.Components;
using Brigid.Definitions;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace Brigid.Tests;

// A key that moves the focus to another field does not type into it. The HUD key ('/') in the Gold prompt moves the
// prompt to the classic HUD, and its character then went into the classic field: 500 became 500/.
[Collection("UITextBoxFocus")]
public sealed class FocusMoveTextTests
{
    private sealed class Field : UIElement
    {
        public string Typed = string.Empty;

        public Field()
        {
            Width = 50;
            Height = 20;
        }

        public override void OnTextInput(TextInputEvent e)
        {
            Typed += e.Character;
            e.Handled = true;
        }
    }

    //the root takes the keys that the fields pass on; the slash and Tab move the focus to the second field
    private sealed class Root : UIPanel
    {
        private readonly InputDispatcher Dispatcher;
        public readonly Field First = new();
        public readonly Field Second = new();

        public Root(InputDispatcher dispatcher)
        {
            Dispatcher = dispatcher;
            Width = 200;
            Height = 100;
            AddChild(First);
            AddChild(Second);
            UpdateClipRect();
        }

        public override void OnKeyDown(KeyDownEvent e)
        {
            if (e.Key is not (Keys.OemQuestion or Keys.Tab))
                return;

            Dispatcher.SetExplicitFocus(Second);
            e.Handled = true;
        }
    }

    private static BufferedInputEvent[] Typing(Keys key, char character)
        => [BufferedInputEvent.ForKeyDown(key, KeyModifiers.None), BufferedInputEvent.ForTextInput(character.ToString())];

    [Fact]
    public void AKeyThatMovesTheFocusToAnotherFieldDoesNotTypeIntoIt()
    {
        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        var root = new Root(dispatcher);
        dispatcher.SetExplicitFocus(root.First);

        dispatcher.DispatchEvents(root, Typing(Keys.OemQuestion, '/'), 0);

        Assert.Same(root.Second, dispatcher.ExplicitFocus);
        Assert.Equal(string.Empty, root.First.Typed);
        Assert.Equal(string.Empty, root.Second.Typed);
    }

    //Tab has no text input: the next key in the same frame still types into the field that Tab gave the focus to
    [Fact]
    public void AKeyWithNoTextThatMovesTheFocusLetsTheNextKeyType()
    {
        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        var root = new Root(dispatcher);
        dispatcher.SetExplicitFocus(root.First);

        dispatcher.DispatchEvents(root, [BufferedInputEvent.ForKeyDown(Keys.Tab, KeyModifiers.None), ..Typing(Keys.P, 'p')], 0);

        Assert.Equal("p", root.Second.Typed);
    }

    [Fact]
    public void AKeyThatKeepsTheFocusTypes()
    {
        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        var root = new Root(dispatcher);
        dispatcher.SetExplicitFocus(root.First);

        dispatcher.DispatchEvents(root, Typing(Keys.D5, '5'), 0);

        Assert.Equal("5", root.First.Typed);
    }
}
