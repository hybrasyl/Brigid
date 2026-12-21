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

    //a text of a window that is not on the control stack (a journal) takes the select all key too
    [Fact]
    public void TheSelectAllKeySelectsTheTextThatThePressWentTo()
    {
        var (root, text) = NewText();
        using var dispatcher = new InputDispatcher(registerAsInstance: false);

        var before = Chord(Keys.A);
        dispatcher.DispatchKeyboardEvent(root, before);
        Assert.False(before.Handled);

        Press(dispatcher, root, 5, 5);
        var selectAll = Chord(Keys.A);
        dispatcher.DispatchKeyboardEvent(root, selectAll);

        Assert.True(selectAll.Handled);
        Assert.True(text.HasSelection);

        //the A of the world stays the world's
        var inventory = new KeyDownEvent { Key = Keys.A };
        dispatcher.DispatchKeyboardEvent(root, inventory);
        Assert.False(inventory.Handled);
    }

    //the Boards modal gives the select all key to the body of a post, also when the last press went to the subject
    [Fact]
    public void APanelThatHoldsTheTextGetsTheSelectAllKeyItself()
    {
        var root = new UIPanel { Name = "root", Width = 300, Height = 60 };
        var modal = new KeyPanel { Name = "modal", Width = 300, Height = 60 };
        var text = new UILabel { Name = "text", Width = 200, Height = 14, IsSelectable = true, Text = "subject" };
        root.AddChild(modal);
        modal.AddChild(text);

        var updateClip = typeof(UIElement).GetMethod("UpdateClipRect", BindingFlags.NonPublic | BindingFlags.Instance)!;
        updateClip.Invoke(root, null);
        updateClip.Invoke(modal, null);
        updateClip.Invoke(text, null);

        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        dispatcher.PushControl(modal);
        Press(dispatcher, root, 5, 5);
        dispatcher.DispatchKeyboardEvent(root, Chord(Keys.A));

        Assert.Equal([Keys.A], modal.Downs);
        Assert.False(text.HasSelection);
    }

    private sealed class KeyPanel : UIPanel
    {
        public readonly List<Keys> Downs = [];

        public override void OnKeyDown(KeyDownEvent e) => Downs.Add(e.Key);
    }

    [Fact]
    public void NewContentHasNoSelectionOfTheLastContent()
    {
        var box = new UITextBox { Text = "ABCDE", IsSelectable = true };
        box.SelectAll();
        Assert.True(box.HasSelection);

        box.ResetText("Shopping list", cursorAtEnd: true);

        Assert.False(box.HasSelection);
        Assert.Equal(13, box.CursorPosition);

        box.ResetText("Food");

        Assert.Equal(0, box.CursorPosition);
        Assert.False(box.HasSelection);
    }

    //with a popup in front, the copy key copied the word that was selected in the letter behind it
    [Fact]
    public void APopupInFrontTakesTheCopyKey()
    {
        var (root, text) = NewText();
        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        var clipboard = TestClipboard.Instance.Text;

        try
        {
            Press(dispatcher, root, 5, 5);
            text.OnKeyDown(Chord(Keys.A));
            TestClipboard.Instance.Text = "outside";

            var popup = new UIPanel { Name = "popup", Width = 50, Height = 20, X = 220 };
            root.AddChild(popup);
            dispatcher.PushControl(popup);
            dispatcher.DispatchKeyboardEvent(root, Chord(Keys.C));

            Assert.Equal("outside", TestClipboard.Instance.Text);

            //the popup closes: the selection of the text copies again
            dispatcher.RemoveControl(popup);
            dispatcher.DispatchKeyboardEvent(root, Chord(Keys.C));

            Assert.Equal("hello world", TestClipboard.Instance.Text);
        } finally
        {
            TestClipboard.Instance.Text = clipboard;
        }
    }

    //a panel that was on the stack at the press, and closed after it, took the copy key from the text
    [Fact]
    public void APanelThatClosesAfterThePressGivesBackTheCopyKey()
    {
        var (root, text) = NewText();
        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        var clipboard = TestClipboard.Instance.Text;

        try
        {
            var exchange = new UIPanel { Name = "exchange", Width = 50, Height = 20, X = 220 };
            root.AddChild(exchange);
            dispatcher.PushControl(exchange);
            Press(dispatcher, root, 5, 5);
            text.OnKeyDown(Chord(Keys.A));

            //the panel was on the stack at the press, so the text keeps the copy key while it stays open
            TestClipboard.Instance.Text = "outside";
            dispatcher.DispatchKeyboardEvent(root, Chord(Keys.C));
            Assert.Equal("hello world", TestClipboard.Instance.Text);

            TestClipboard.Instance.Text = "outside";
            dispatcher.RemoveControl(exchange);
            dispatcher.DispatchKeyboardEvent(root, Chord(Keys.C));

            Assert.Equal("hello world", TestClipboard.Instance.Text);
        } finally
        {
            TestClipboard.Instance.Text = clipboard;
        }
    }

    //a panel that holds the text, and comes to the stack after the press, does not take the copy key from its own text
    [Fact]
    public void APanelThatHoldsTheTextKeepsItsCopyKey()
    {
        var root = new UIPanel { Name = "root", Width = 300, Height = 60 };
        var window = new UIPanel { Name = "window", Width = 300, Height = 60 };
        var text = new UILabel { Name = "text", Width = 200, Height = 14, IsSelectable = true, Text = "hello world" };
        root.AddChild(window);
        window.AddChild(text);

        var updateClip = typeof(UIElement).GetMethod("UpdateClipRect", BindingFlags.NonPublic | BindingFlags.Instance)!;
        updateClip.Invoke(root, null);
        updateClip.Invoke(window, null);
        updateClip.Invoke(text, null);

        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        var clipboard = TestClipboard.Instance.Text;

        try
        {
            Press(dispatcher, root, 5, 5);
            text.OnKeyDown(Chord(Keys.A));
            dispatcher.PushControl(window);
            TestClipboard.Instance.Text = "outside";

            var copy = Chord(Keys.C);
            dispatcher.DispatchKeyboardEvent(root, copy);

            Assert.True(copy.Handled);
            Assert.Equal("hello world", TestClipboard.Instance.Text);
        } finally
        {
            TestClipboard.Instance.Text = clipboard;
        }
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
