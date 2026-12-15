#region
using Brigid.Controls.Components;
using Brigid.Data.Repositories;
using Brigid.Definitions;
using Microsoft.Xna.Framework.Input;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-155 review: Backspace after a pasted emoji removed one half of its surrogate pair, and the save of the note
///     then threw <see cref="System.Text.EncoderFallbackException" />, which no caller catches, so the typed text was lost.
///     The text box keeps a pair whole, and a save writes a lone half as U+FFFD.
/// </summary>
[Collection("UITextBoxFocus")]
public class TextBoxSurrogateTests
{
    private const string EMOJI = "\U0001F600";

    private static UITextBox NewBox(int maxLength = 50) => new() { Width = 200, Height = 14, MaxLength = maxLength, IsFocused = true };

    private static void Key(UITextBox box, Keys key) => box.OnKeyDown(new KeyDownEvent { Key = key });

    private static void Paste(UITextBox box, string text)
    {
        var clipboard = TestClipboard.Instance.Text;
        TestClipboard.Instance.Text = text;

        try
        {
            box.OnKeyDown(new KeyDownEvent { Key = Keys.V, Modifiers = KeyModifiers.Ctrl | KeyModifiers.Meta });
        } finally
        {
            TestClipboard.Instance.Text = clipboard;
        }
    }

    [Fact]
    public void BackspaceAndDeleteRemoveAWholeEmoji()
    {
        var box = NewBox();
        box.Text = "a" + EMOJI + "b";
        box.CursorPosition = 3;
        box.ClearSelection();

        Key(box, Keys.Back);
        Assert.Equal("ab", box.Text);

        box.Text = "a" + EMOJI + "b";
        box.CursorPosition = 1;
        box.ClearSelection();

        Key(box, Keys.Delete);
        Assert.Equal("ab", box.Text);
    }

    [Fact]
    public void ThePasteLimitKeepsAPairWhole()
    {
        var box = NewBox(maxLength: 2);
        box.Text = string.Empty;

        Paste(box, "a" + EMOJI);

        Assert.Equal("a", box.Text);
    }

    [Fact]
    public void AnEmojiIsTypedOnlyWithRoomForBothHalves()
    {
        var box = NewBox(maxLength: 2);
        box.Text = "a";
        box.CursorPosition = 1;
        box.ClearSelection();

        foreach (var c in EMOJI)
            box.OnTextInput(new TextInputEvent { Character = c });

        Assert.Equal("a", box.Text);

        box.MaxLength = 3;

        foreach (var c in EMOJI)
            box.OnTextInput(new TextInputEvent { Character = c });

        Assert.Equal("a" + EMOJI, box.Text);
    }

    //an emoji that did not fit deleted the selected text
    [Fact]
    public void AnEmojiThatDoesNotFitKeepsTheSelection()
    {
        var box = NewBox(maxLength: 1);
        box.Text = "a";
        box.SelectAll();

        foreach (var c in EMOJI)
            box.OnTextInput(new TextInputEvent { Character = c });

        Assert.Equal("a", box.Text);

        Paste(box, EMOJI);

        Assert.Equal("a", box.Text);
        Assert.Equal("a", box.SelectedText);
    }

    //a paste into a full box has the room of the selection that it replaces
    [Fact]
    public void APasteIntoAFullBoxReplacesTheSelection()
    {
        var box = NewBox(maxLength: 2);
        box.Text = "ab";
        box.SelectAll();

        Paste(box, "xyz");

        Assert.Equal("xy", box.Text);
    }

    [Fact]
    public void ASaveWritesALoneHalfAsTheReplacementCharacter()
    {
        var folder = Directory.CreateTempSubdirectory("brigid-surrogate-").FullName;

        try
        {
            var path = Path.Combine(folder, "note.txt");

            Assert.True(LocalPlayerSettingsRepository.WriteTextThroughTemp(path, "a" + EMOJI[0], "test"));
            Assert.True(LocalPlayerSettingsRepository.WriteLinesThroughTemp(path + "2", ["b" + EMOJI[1]], "test"));

            Assert.Equal("a�", File.ReadAllText(path));
            Assert.Equal(["b�"], File.ReadAllLines(path + "2"));
        } finally
        {
            Directory.Delete(folder, true);
        }
    }
}
