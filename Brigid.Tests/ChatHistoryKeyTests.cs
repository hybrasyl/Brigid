using Brigid.Controls.Components;
using Brigid.Controls.World.Hud;
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace Brigid.Tests;

// Up and Down step through the sent messages. The chat input read them from a poll of the frame, so a macro on a key with Up
// opened the chat with its text, and the same press then showed the last message in its place (BRIG-42).
[Collection("FontEngine")]
public sealed class ChatHistoryKeyTests : IDisposable
{
    private const string PROMPT = "Angelique: ";

    private readonly InputDispatcher Dispatcher = new();
    private readonly Root World = new() { Width = 640, Height = 480 };
    private readonly ChatInputControl Chat = new(new Rectangle(0, 0, 400, 14));
    private readonly UITextBox Box;

    //opens the chat with the text of a macro, as the slot key of a chat tab does
    private sealed class Root : UIPanel
    {
        public Action? Macro;

        public override void OnKeyDown(KeyDownEvent e)
        {
            Macro?.Invoke();
            e.Handled = true;
        }
    }

    public ChatHistoryKeyTests()
    {
        FontEngine.Initialize(0);
        World.AddChild(Chat);
        Box = Chat.FindChild<UITextBox>("chat_text_box")!;

        foreach (var message in (string[]) ["first", "last"])
        {
            Chat.Focus(PROMPT, Color.White);
            Chat.SetText(message, message.Length);
            Press(Keys.Enter);
        }

        World.Macro = () =>
        {
            Chat.Focus(PROMPT, Color.White);
            Chat.SetText("macro", 5);
        };
    }

    public void Dispose()
    {
        Chat.Unfocus();
        World.Dispose();
        Dispatcher.Dispose();
    }

    private void Press(Keys key, bool repeat = false)
        => Dispatcher.DispatchEvents(World, [BufferedInputEvent.ForKeyDown(key, KeyModifiers.None) with { IsRepeat = repeat }], 0);

    [Fact]
    public void UpAndDownStepThroughTheSentMessages_AndBackToTheText()
    {
        World.Macro!();

        Press(Keys.Up);
        Assert.Equal("last", Box.Text);
        Press(Keys.Up);
        Assert.Equal("first", Box.Text);
        Press(Keys.Down);
        Press(Keys.Down);
        Assert.Equal("macro", Box.Text);
    }

    [Fact]
    public void AMacroOnUpKeepsItsText()
    {
        Assert.False(Chat.IsFocused);

        Press(Keys.Up);
        Press(Keys.Up, repeat: true);
        Chat.Update(new GameTime());

        Assert.True(Chat.IsFocused);
        Assert.Equal("macro", Box.Text);
    }
}
