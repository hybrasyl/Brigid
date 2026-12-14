using Brigid.Controls.Components;
using Brigid.Definitions;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace Brigid.Tests;

// An emoji is two UTF-16 units (a surrogate pair). A text box that keeps one half of it holds text that is not valid
// UTF-16, and the default encoder of a file write threw on it: Backspace after "hi 😀" in a macro closed the client at
// the save. A text input is one whole scalar, the caret steps over the pair, and no edit keeps half of it.
[Collection("UITextBoxFocus")]
public class TextBoxSurrogatePairTests
{
    private const string EMOJI = "\U0001F600";

    private static UITextBox FocusedBox(int maxLength = 100)
        => new()
        {
            Width = 200,
            Height = 14,
            MaxLength = maxLength,
            IsFocused = true
        };

    //one event for each Unicode scalar, as InputBuffer gives them
    private static void Type(UITextBox box, string text)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            var scalar = rune.ToString();
            box.OnTextInput(new TextInputEvent { Character = scalar[0], Text = scalar });
        }
    }

    private static void Key(UITextBox box, Keys key, KeyModifiers mods = KeyModifiers.None)
    {
        if ((mods & KeyModifiers.Ctrl) != 0)
            mods |= KeyModifiers.Meta;

        box.OnKeyDown(new KeyDownEvent { Key = key, Modifiers = mods });
    }

    [Fact]
    public void BackspaceRemovesTheWholeEmoji()
    {
        var box = FocusedBox();
        Type(box, "hi " + EMOJI);

        Key(box, Keys.Back);

        Assert.Equal("hi ", box.Text);
    }

    [Fact]
    public void DeleteRemovesTheWholeEmoji()
    {
        var box = FocusedBox();
        Type(box, EMOJI + "a");
        Key(box, Keys.Home);

        Key(box, Keys.Delete);

        Assert.Equal("a", box.Text);
    }

    [Fact]
    public void TheArrowsStepOverTheEmoji()
    {
        var box = FocusedBox();
        Type(box, "a" + EMOJI + "b");

        Key(box, Keys.Left);
        Key(box, Keys.Left);
        Assert.Equal(1, box.CursorPosition);

        Key(box, Keys.Right);
        Assert.Equal(3, box.CursorPosition);
    }

    [Fact]
    public void AShiftSelectionDoesNotCutTheEmoji()
    {
        var box = FocusedBox();
        Type(box, "a" + EMOJI);

        Key(box, Keys.Left, KeyModifiers.Shift);
        Key(box, Keys.Back);

        Assert.Equal("a", box.Text);
    }

    [Fact]
    public void AnEmojiThatDoesNotFitIsNotTyped()
    {
        var box = FocusedBox(maxLength: 3);
        Type(box, "ab" + EMOJI);

        Assert.Equal("ab", box.Text);
    }

    //an event with one half of an emoji alone (InputBuffer gave each half as an event of its own) types nothing
    [Fact]
    public void HalfAnEmojiAloneIsNotTyped()
    {
        var box = FocusedBox();
        Type(box, "a");

        box.OnTextInput(new TextInputEvent { Character = EMOJI[0] });
        box.OnTextInput(new TextInputEvent { Character = EMOJI[1] });

        Assert.Equal("a", box.Text);
    }

    [Fact]
    public void AnEmojiIsTypedWhole()
    {
        var box = FocusedBox();
        Type(box, "a" + EMOJI);

        Assert.Equal("a" + EMOJI, box.Text);
        Assert.Equal(3, box.CursorPosition);
    }

    //the selection went first, and the emoji did not fit after it: the selected text was lost and nothing was typed
    [Fact]
    public void AnEmojiThatDoesNotFitInPlaceOfTheSelectionKeepsTheSelection()
    {
        var box = FocusedBox(maxLength: 3);
        Type(box, "abc");
        Key(box, Keys.Left, KeyModifiers.Shift);

        Type(box, EMOJI);

        Assert.Equal("abc", box.Text);
    }

    [Fact]
    public void APastedEmojiThatDoesNotFitInPlaceOfTheSelectionKeepsTheSelection()
    {
        var box = FocusedBox(maxLength: 3);
        Type(box, "abc");
        Key(box, Keys.Left, KeyModifiers.Shift);
        TestClipboard.Instance.Text = EMOJI;

        Key(box, Keys.V, KeyModifiers.Ctrl);

        Assert.Equal("abc", box.Text);
    }

    [Fact]
    public void AnEmojiThatFitsInPlaceOfTheSelectionReplacesIt()
    {
        var box = FocusedBox(maxLength: 4);
        Type(box, "abc");
        Key(box, Keys.Left, KeyModifiers.Shift);

        Type(box, EMOJI);

        Assert.Equal("ab" + EMOJI, box.Text);
    }

    [Theory]
    [InlineData("host", "hos")]
    [InlineData("host\U0001F600", "host")]
    [InlineData("", "")]
    [InlineData("\U0001F600", "")]
    public void TheLauncherBackspaceRemovesAWholeEmoji(string text, string expected)
        => Assert.Equal(expected, Brigid.Screens.LauncherScreen.WithoutLastScalar(text));

    [Fact]
    public void APasteCutAtTheMaxLengthDoesNotKeepHalfAnEmoji()
    {
        var box = FocusedBox(maxLength: 3);
        Type(box, "ab");
        TestClipboard.Instance.Text = EMOJI + "c";

        Key(box, Keys.V, KeyModifiers.Ctrl);

        Assert.Equal("ab", box.Text);
    }

    //room for "x" and half of the emoji after it: a cut that kept the half wrote text that is not valid UTF-16
    [Fact]
    public void APasteCutInTheEmojiAfterTextKeepsTheText()
    {
        var box = FocusedBox(maxLength: 4);
        Type(box, "ab");
        TestClipboard.Instance.Text = "x" + EMOJI;

        Key(box, Keys.V, KeyModifiers.Ctrl);

        Assert.Equal("abx", box.Text);
    }

    //the same cut in place of a selection
    [Fact]
    public void APasteInPlaceOfASelectionIsCutBeforeTheEmoji()
    {
        var box = FocusedBox(maxLength: 4);
        Type(box, "abc");
        Key(box, Keys.Left, KeyModifiers.Shift);
        TestClipboard.Instance.Text = "x" + EMOJI;

        Key(box, Keys.V, KeyModifiers.Ctrl);

        Assert.Equal("abx", box.Text);
    }

    [Fact]
    public void APasteThatFitsKeepsTheEmoji()
    {
        var box = FocusedBox(maxLength: 4);
        Type(box, "ab");
        TestClipboard.Instance.Text = EMOJI + "c";

        Key(box, Keys.V, KeyModifiers.Ctrl);

        Assert.Equal("ab" + EMOJI, box.Text);
    }
}
