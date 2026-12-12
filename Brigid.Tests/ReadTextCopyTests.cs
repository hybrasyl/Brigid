using System.Reflection;
using Brigid.Controls.Components;
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace Brigid.Tests;

// BRIG-155: the copy key copies the selection of the text that the last left press went to, also in a window of the new
// HUD, which is not on the control stack and so gets no keys (the journal, a mail). A text box takes new content with no
// selection of the last content.
[Collection("FontEngine")]
public sealed class ReadTextCopyTests
{
    public ReadTextCopyTests() => FontEngine.Initialize(0);

    //Ctrl is the primary modifier, as InputBuffer reports it on Windows; Meta on macOS
    private static KeyDownEvent Chord(Keys key) => new() { Key = key, Modifiers = KeyModifiers.Ctrl | KeyModifiers.Meta };

    private static (UIPanel Root, UILabel Text) NewText()
    {
        var root = new UIPanel { Name = "root", Width = 300, Height = 60 };
        var text = new UILabel { Name = "text", Width = 200, Height = 14, IsSelectable = true, Text = "hello world" };
        root.AddChild(text);

        var updateClip = typeof(UIElement).GetMethod("UpdateClipRect", BindingFlags.NonPublic | BindingFlags.Instance)!;
        updateClip.Invoke(root, null);
        updateClip.Invoke(text, null);

        return (root, text);
    }

    private static void Press(InputDispatcher dispatcher, UIPanel root, int x, int y)
    {
        dispatcher.DispatchMouseButton(root, x, y, 0, KeyModifiers.None, MouseButton.Left, isPress: true);
        dispatcher.DispatchMouseButton(root, x, y, 0, KeyModifiers.None, MouseButton.Left, isPress: false);
    }

    [Fact]
    public void TheCopyKeyCopiesTheTextThatThePressWentTo()
    {
        var (root, text) = NewText();
        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        var clipboard = TestClipboard.Instance.Text;

        try
        {
            TestClipboard.Instance.Text = string.Empty;
            Press(dispatcher, root, 5, 5);
            text.OnKeyDown(Chord(Keys.A));

            var copy = Chord(Keys.C);
            dispatcher.DispatchKeyboardEvent(root, copy);

            Assert.True(copy.Handled);
            Assert.Equal("hello world", TestClipboard.Instance.Text);

            //a press outside the text ends it: the copy key goes on to the world
            TestClipboard.Instance.Text = string.Empty;
            Press(dispatcher, root, 250, 40);
            var later = Chord(Keys.C);
            dispatcher.DispatchKeyboardEvent(root, later);

            Assert.False(later.Handled);
            Assert.Equal(string.Empty, TestClipboard.Instance.Text);
        } finally
        {
            TestClipboard.Instance.Text = clipboard;
        }
    }

    [Fact]
    public void NewContentHasNoSelectionOfTheLastContent()
    {
        var box = new UITextBox { Text = "ABCDE", IsSelectable = true };
        box.SelectAll();
        Assert.True(box.HasSelection);

        box.LoadText("Shopping list", caretAtEnd: true);

        Assert.False(box.HasSelection);
        Assert.Equal(13, box.CursorPosition);

        box.LoadText("Food");

        Assert.Equal(0, box.CursorPosition);
        Assert.False(box.HasSelection);
    }

    //a focused text box with no selection let the copy key through, and the old selection of a text went over the
    //clipboard
    [Fact]
    public void AFocusedTextBoxKeepsTheCopyKey()
    {
        var (root, text) = NewText();
        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        var clipboard = TestClipboard.Instance.Text;

        try
        {
            Press(dispatcher, root, 5, 5);
            text.OnKeyDown(Chord(Keys.A));
            TestClipboard.Instance.Text = "outside";

            var box = new UITextBox { Name = "box", Width = 100, Height = 14, X = 210 };
            root.AddChild(box);
            dispatcher.SetExplicitFocus(box);
            dispatcher.DispatchKeyboardEvent(root, Chord(Keys.C));

            Assert.Equal("outside", TestClipboard.Instance.Text);
        } finally
        {
            TestClipboard.Instance.Text = clipboard;
        }
    }
}
