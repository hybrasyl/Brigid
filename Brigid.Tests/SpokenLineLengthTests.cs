using Brigid.Collections;
using Brigid.Controls.Components;
using Brigid.Controls.World.Hud;
using Brigid.Controls.World.Hud.Main;
using Brigid.Definitions;
using Brigid.Networking;
using Brigid.Rendering;
using Brigid.Screens;
using Brigid.Systems;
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

    private static void Enter(ChatInputControl chat, bool isRepeat = false)
        => chat.OnKeyDown(new KeyDownEvent { Key = Keys.Enter, IsRepeat = isRepeat });

    //one limit for each player and each chat, so a text of the history fits in every chat
    [Theory]
    [InlineData($"{NAME}: ", "say")]
    [InlineData($"{NAME}! ", "shout")]
    [InlineData("-> Kedian: ", "whisper Kedian")]
    public void EachChatTakes240Characters(string prompt, string kind)
    {
        var (chat, box) = NewChat();
        var sent = new List<string>();
        chat.MessageSent += message => sent.Add("say " + message);
        chat.ShoutSent += message => sent.Add("shout " + message);
        chat.WhisperSent += (name, message) => sent.Add($"whisper {name} {message}");
        chat.MessageTooLong += (_, _) => Assert.Fail("a full box fits the wire");
        chat.Focus(prompt, Color.White);

        for (var i = 0; i < 300; i++)
            box.OnTextInput(new TextInputEvent { Character = 'a', Text = "a" });

        Enter(chat);

        Assert.Equal([$"{kind} {new string('a', 240)}"], sent);
        Assert.False(chat.IsFocused);
    }

    [Fact]
    public void AFullMessageLeavesRoomForTheLongestName()
        => Assert.True(WireText.MESSAGE_MAX <= WireText.SpokenMax(new string('N', 12)));

    //the notice of the last text goes when another text takes its place
    [Fact]
    public void ATextThatTakesThePlaceOfAnother_IsRaised()
    {
        var (chat, _) = NewChat();
        var replaced = 0;
        chat.MessageReplaced += () => replaced++;
        chat.Focus($"{NAME}: ", Color.White);
        Assert.Equal(0, replaced);

        chat.SetText("hello", 5);

        Assert.Equal(1, replaced);
        chat.Unfocus();
    }

    //each ellipsis goes as three characters, so this text fits the box and not the wire. It stays until the player makes it
    //shorter
    [Theory]
    [InlineData($"{NAME}: ")]
    [InlineData($"{NAME}! ")]
    [InlineData("-> Kedian: ")]
    public void AnEllipsisCountsAsThreeCharactersAtTheSend(string prompt)
    {
        var (chat, box) = NewChat();
        var sent = new List<string>();
        var excesses = new List<int>();
        chat.MessageSent += sent.Add;
        chat.ShoutSent += sent.Add;
        chat.WhisperSent += (_, message) => sent.Add(message);
        chat.MessageTooLong += (excess, _) => excesses.Add(excess);
        chat.Focus(prompt, Color.White);
        var text = new string('a', 236) + "…END";
        Assert.Equal(box.MaxLength, text.Length);

        chat.SetText(text, text.Length);
        Enter(chat);
        Enter(chat, isRepeat: true);

        Assert.Equal([2], excesses);
        Assert.Equal(text, box.Text);
        Assert.Empty(sent);
        Assert.True(chat.IsFocused);

        //the player holds Enter while the text changes to one that fits
        chat.SetText(text[2..], 0);
        Enter(chat, isRepeat: true);
        Assert.Empty(sent);

        Enter(chat);

        Assert.Equal([text[2..]], sent);
        Assert.False(chat.IsFocused);
    }

    private static void Paste(UITextBox box, string text)
    {
        TestClipboard.Instance.Text = text;
        box.OnKeyDown(new KeyDownEvent { Key = Keys.V, Modifiers = KeyModifiers.Ctrl | KeyModifiers.Meta });
    }

    //a paste lost its end with no notice: the box cut it before Enter trimmed it
    [Theory]
    [InlineData($"{NAME}: ")]
    [InlineData($"{NAME}! ")]
    [InlineData("-> Kedian: ")]
    public void APasteIntoAMessageIsNotCut(string prompt)
    {
        var (chat, box) = NewChat();
        var sent = new List<string>();
        var refused = new List<(int, bool)>();
        chat.MessageSent += sent.Add;
        chat.ShoutSent += sent.Add;
        chat.WhisperSent += (_, message) => sent.Add(message);
        chat.MessageTooLong += (excess, hasEllipsis) => refused.Add((excess, hasEllipsis));
        chat.Focus(prompt, Color.White);
        var text = new string('a', 237) + "END";

        //spaces at both ends do not count, because Enter trims them
        Paste(box, $"  {text}  ");
        Enter(chat);
        Assert.Equal([text], sent);

        chat.Focus(prompt, Color.White);
        Paste(box, text + "1234");
        Enter(chat);

        Assert.Equal([(4, false)], refused);
        Assert.Equal(text + "1234", box.Text);
        Assert.Single(sent);

        //the keys add nothing to a text that is too long
        box.OnTextInput(new TextInputEvent { Character = '5', Text = "5" });
        Assert.Equal(text + "1234", box.Text);
        chat.Unfocus();
    }

    //the box of a name and of a count still cuts, because nothing checks its length later
    [Fact]
    public void APasteIntoAPromptIsCut()
    {
        var (chat, box) = NewChat();
        chat.Focus($"{NAME}: ", Color.White);
        chat.ShowPrompt(string.Empty, 5, _ => { });

        Paste(box, "123456789");

        Assert.Equal("12345", box.Text);
        chat.Unfocus();
    }

    //the notice of a refused message stayed after an edit that made the message fit
    [Fact]
    public void AnEditThatMakesTheMessageFit_EndsItsNotice()
    {
        var (chat, box) = NewChat();
        var shown = new ToastQueue();
        WorldScreen.WireTooLongNotice(chat, shown, shown.Add);
        chat.Focus($"{NAME}: ", Color.White);
        Paste(box, new string('a', 243));
        Enter(chat);
        Assert.Equal("Too long by 3.", Assert.Single(shown.Shown).Toast.Text);

        box.OnKeyDown(new KeyDownEvent { Key = Keys.Back });
        chat.Update(new GameTime());
        Assert.DoesNotContain(shown.Shown, toast => toast.Phase == ToastPhase.Falling);

        box.SelectAll();
        Paste(box, "hello");
        chat.Update(new GameTime());
        Assert.All(shown.Shown, toast => Assert.Equal(ToastPhase.Falling, toast.Phase));
        chat.Unfocus();
    }

    //a text of the history takes the place of the message, and so does a macro
    [Fact]
    public void AReplacedMessage_EndsItsNotice()
    {
        var (chat, box) = NewChat();
        var shown = new ToastQueue();
        WorldScreen.WireTooLongNotice(chat, shown, shown.Add);
        chat.Focus($"{NAME}: ", Color.White);
        Paste(box, new string('a', 243));
        Enter(chat);

        chat.SetText("hello", 5);

        Assert.All(shown.Shown, toast => Assert.Equal(ToastPhase.Falling, toast.Phase));
        chat.Unfocus();
    }

    [Fact]
    public void TheNoticeFitsAToastInEachFace()
    {
        var notice = WireText.TooLongMessage(480, true);
        Assert.Equal("Too long by 480. Each … counts as 3.", notice);

        try
        {
            for (var face = 0; face < FontEngine.Instance.FontCount; face++)
            {
                FontEngine.Initialize(face);
                using var toast = new ToastControl();
                toast.Show(new ShownToast(new Toast(notice)));

                Assert.Equal(notice, string.Join(' ', toast.LineTexts.Select(line => line.Trim())));
            }
        } finally
        {
            FontEngine.Initialize(0);
        }
    }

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
