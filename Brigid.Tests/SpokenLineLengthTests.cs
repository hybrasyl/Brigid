using Brigid.Collections;
using Brigid.Controls.Components;
using Brigid.Controls.World.Hud;
using Brigid.Definitions;
using Brigid.Networking;
using Brigid.Rendering;
using Brigid.Screens;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Xunit;
using Cli = DALib.Networking.Packets.Client;

namespace Brigid.Tests;

// BRIG-244: the server repeats a say as "Name: text" and a shout as "Name! text" in one string8 of 255 bytes. The chat box
// took 255 characters for the text alone, so with a full box the length byte went round to the length of the name, and the
// line showed as "Angelique:".
[Collection("FontEngine")]
public sealed class SpokenLineLengthTests : IDisposable
{
    private const string NAME = "Angelique";
    private const int WHISPER_MAX = 255;
    private readonly string OldName = WorldState.PlayerName;

    public SpokenLineLengthTests()
    {
        FontEngine.Initialize(0);
        WorldState.PlayerName = NAME;
    }

    public void Dispose() => WorldState.PlayerName = OldName;

    private static (ChatInputControl Chat, UITextBox Box) NewChat()
    {
        var chat = new ChatInputControl(new Rectangle(0, 0, 400, 14));

        return (chat, chat.FindChild<UITextBox>("chat_text_box")!);
    }

    [Theory]
    [InlineData(": ")]
    [InlineData("! ")]
    public void AFullBoxLeavesRoomForTheNameThatTheServerAdds(string mark)
    {
        var (chat, box) = NewChat();

        chat.Focus(NAME + mark, Color.White);

        Assert.Equal(byte.MaxValue, (NAME + mark).Length + box.MaxLength);
        chat.Unfocus();
        Assert.Equal(WHISPER_MAX, box.MaxLength);
    }

    //the server sends a whisper in a longer field, so it keeps the full box
    [Fact]
    public void AWhisperKeepsTheFullBox()
    {
        var (chat, box) = NewChat();

        chat.FocusWhisperTo("Kedian");

        Assert.Equal(WHISPER_MAX, box.MaxLength);
        chat.Unfocus();
    }

    private static void Enter(ChatInputControl chat, bool isRepeat = false)
        => chat.OnKeyDown(new KeyDownEvent { Key = Keys.Enter, IsRepeat = isRepeat });

    //Up gives a whisper of the history to a say. It stays whole, and Enter sends it only when the player made it shorter.
    [Theory]
    [InlineData(": ")]
    [InlineData("! ")]
    public void ALongTextFromTheHistoryStaysInTheBoxUntilItFits(string mark)
    {
        var (chat, box) = NewChat();
        var sent = new List<string>();
        var excesses = new List<int>();
        chat.MessageSent += sent.Add;
        chat.ShoutSent += sent.Add;
        chat.MessageTooLong += excesses.Add;
        chat.Focus(NAME + mark, Color.White);
        var fits = box.MaxLength;

        chat.SetText(new string('a', WHISPER_MAX), WHISPER_MAX);
        Enter(chat);
        Enter(chat, isRepeat: true);

        Assert.Equal(WHISPER_MAX, box.Text.Length);
        Assert.Equal([WHISPER_MAX - fits], excesses);
        Assert.Empty(sent);
        Assert.True(chat.IsFocused);

        chat.SetText(new string('a', fits), fits);
        Enter(chat);

        Assert.Equal([new string('a', fits)], sent);
        Assert.False(chat.IsFocused);
    }

    //each ellipsis goes as three characters, so this text fits the box and not the wire
    [Fact]
    public void AnEllipsisCountsAsThreeCharactersAtTheSend()
    {
        var (chat, box) = NewChat();
        var excess = 0;
        chat.MessageTooLong += count => excess = count;
        chat.MessageSent += _ => Assert.Fail("the message would lose its end");
        chat.Focus($"{NAME}: ", Color.White);
        var text = new string('a', 240) + "…END";
        Assert.Equal(box.MaxLength, text.Length);

        chat.SetText(text, text.Length);
        Enter(chat);

        Assert.Equal(2, excess);
        Assert.Equal(text, box.Text);
        chat.Unfocus();
    }

    [Theory]
    [InlineData(1, "Your message is too long by 1 character.")]
    [InlineData(11, "Your message is too long by 11 characters.")]
    public void TheNoticeGivesTheNumberOfCharacters(int excess, string notice)
        => Assert.Equal(notice, WorldScreen.MessageTooLongNotice(excess));

    //a retail box takes 55 characters from the keys, and a macro of the Tools tab has up to 63
    [Fact]
    public void ARetailMacroLongerThanTheBoxGoesInWhole()
    {
        var (chat, box) = NewChat();
        chat.Focus($"{NAME}: ", Color.White);
        box.MaxLength = 55;

        chat.SetText(new string('a', 63), 63);

        Assert.Equal(63, box.Text.Length);
        chat.Unfocus();
    }

    //an ellipsis goes as three characters, so a text that fits the box can still be too long for the wire
    [Theory]
    [InlineData(Cli.ChatType.Say)]
    [InlineData(Cli.ChatType.Shout)]
    public void TheSentLineFitsWithTheName(Cli.ChatType type)
    {
        var packet = ConnectionManager.SpokenPacket(type, NAME, new string('a', 240) + "……");

        Assert.Equal(type, packet.ChatType);
        Assert.Equal(byte.MaxValue, $"{NAME}: {packet.Message}".Length);
    }
}
