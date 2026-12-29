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

    //the most that a say or a shout can have beside the name and its two marks
    private static int SpokenMax => byte.MaxValue - NAME.Length - 2;

    private static void Enter(ChatInputControl chat, bool isRepeat = false)
        => chat.OnKeyDown(new KeyDownEvent { Key = Keys.Enter, IsRepeat = isRepeat });

    //Up gives a whisper of the history to a say. It stays whole, and Enter sends it only when the player made it shorter.
    [Theory]
    [InlineData($"{NAME}: ")]
    [InlineData($"{NAME}! ")]
    [InlineData("-> Kedian: ")]
    public void ALongTextStaysInTheBoxUntilItFits(string prompt)
    {
        var (chat, box) = NewChat();
        var sent = new List<string>();
        var excesses = new List<int>();
        chat.MessageSent += sent.Add;
        chat.ShoutSent += sent.Add;
        chat.WhisperSent += (_, message) => sent.Add(message);
        chat.MessageTooLong += (excess, _) => excesses.Add(excess);
        chat.Focus(prompt, Color.White);
        var fits = prompt.StartsWith("->") ? WHISPER_MAX : SpokenMax;

        chat.SetText(new string('a', fits + 11), fits + 11);
        Enter(chat);
        Enter(chat, isRepeat: true);

        Assert.Equal(fits + 11, box.Text.Length);
        Assert.Equal([11], excesses);
        Assert.Empty(sent);
        Assert.True(chat.IsFocused);

        //the player holds Enter while the text changes to one that fits
        chat.SetText(new string('a', fits), fits);
        Enter(chat, isRepeat: true);
        Assert.Empty(sent);

        Enter(chat);

        Assert.Equal([new string('a', fits)], sent);
        Assert.False(chat.IsFocused);
    }

    //a box at the limit of the say took two letters of these four, and the message that was left went with no notice
    [Fact]
    public void ALongTextTakesTheLettersThatThePlayerTypes()
    {
        var (chat, box) = NewChat();
        chat.Focus($"{NAME}: ", Color.White);
        chat.SetText(new string('a', WHISPER_MAX), 0);

        for (var i = 0; i < 13; i++)
            box.OnKeyDown(new KeyDownEvent { Key = Keys.Right, Modifiers = KeyModifiers.Shift });

        foreach (var letter in "KEEP")
            box.OnTextInput(new TextInputEvent { Character = letter, Text = letter.ToString() });

        Assert.Equal("KEEP" + new string('a', WHISPER_MAX - 13), box.Text);
        chat.Unfocus();
    }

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

    //each ellipsis goes as three characters, so this text fits the box and not the wire
    [Fact]
    public void AnEllipsisCountsAsThreeCharactersAtTheSend()
    {
        var (chat, box) = NewChat();
        (int Count, bool HasEllipsis) excess = default;
        chat.MessageTooLong += (count, hasEllipsis) => excess = (count, hasEllipsis);
        chat.MessageSent += _ => Assert.Fail("the message would lose its end");
        chat.Focus($"{NAME}: ", Color.White);
        var text = new string('a', 240) + "…END";
        Assert.Equal(SpokenMax, text.Length);

        chat.SetText(text, text.Length);
        Enter(chat);

        Assert.Equal((2, true), excess);
        Assert.Equal(text, box.Text);
        chat.Unfocus();
    }

    [Theory]
    [InlineData(1, false, "Your message is too long by 1 character.")]
    [InlineData(11, false, "Your message is too long by 11 characters.")]
    [InlineData(140, true, "Too long by 140. Each … counts as 3.")]
    public void TheNoticeGivesTheNumberOfCharacters(int excess, bool hasEllipsis, string notice)
        => Assert.Equal(notice, WorldScreen.MessageTooLongNotice(excess, hasEllipsis));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheNoticeFitsAToastInEachFace(bool hasEllipsis)
    {
        var notice = WorldScreen.MessageTooLongNotice(510, hasEllipsis);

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
