#region
using Brigid.Controls.World.Popups.Boards;
using Brigid.Networking;
using Chaos.DarkAges.Definitions;
using Xunit;
using Cli = DALib.Networking.Packets.Client;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-155 review: the wire sends a text in Latin-1, so a curly quote or a long dash arrived as "?". The connection sends
///     each typographic mark as its plain form, and a letter with no Latin-1 form is refused before the send.
/// </summary>
public sealed class WireTextTests
{
    //curly quotes and long dashes were refused, although each has a plain form that the wire sends
    [Fact]
    public void TypographicMarksGoAsTheirPlainForms()
    {
        Assert.Equal("\"It's\" - done...", WireText.ToWire("“It’s” — done…"));
        Assert.Equal("a b", WireText.ToWire("a b"));
        Assert.Null(WireText.ToWire(null));

        //a text with no mark is the same string
        const string plain = "Meet me at the docks.";
        Assert.Same(plain, WireText.ToWire(plain));
    }

    //each letter that the wire cannot send is named once, in the order of the texts; a mark with a plain form is not one
    [Fact]
    public void TheLettersThatTheWireCannotSendAreFound()
    {
        Assert.Empty(WireText.Unsendable("Kedian", "Café", null, "“Hi”"));
        Assert.Equal(["€"], WireText.Unsendable("Kedian", "10 € and 5 €"));
        Assert.Equal(["\U0001F600", "€"], WireText.Unsendable("Hi \U0001F600 there", "10 €"));

        Assert.Equal("\"€\" cannot be sent. Change it, then send again.", BoardText.UnsendableMessage(["€"]));
        Assert.Contains("\"\U0001F600\" \"€\"", BoardText.UnsendableMessage(["\U0001F600", "€"]));
    }

    //a full chat line with an ellipsis grew past the 255 bytes of a string8, and the codec threw on the game thread
    [Fact]
    public void AFoldKeepsAString8InItsLimit()
    {
        var line = new string('a', WireText.STRING8_MAX - 1) + "\u2026";

        Assert.Equal(new string('a', WireText.STRING8_MAX - 1) + ".", WireText.ToWire(line, WireText.STRING8_MAX));

        //the cut leaves no half of a pair
        var emoji = new string('a', WireText.STRING8_MAX - 1) + "\U0001F600";
        Assert.Equal(new string('a', WireText.STRING8_MAX - 1), WireText.ToWire(emoji, WireText.STRING8_MAX));

        Assert.Equal(string.Empty, WireText.ToWire(null, WireText.STRING8_MAX));

        var subject = Assert.IsType<Cli.NewPostPacket>(ConnectionManager.BoardPacketFor(BoardRequestType.NewPost, 3, subject: line)).Subject;
        Assert.Equal(WireText.STRING8_MAX, subject.Length);
    }

    //the board packets fold the subject and the body; the recipient, a name, is not changed
    [Fact]
    public void TheBoardPacketsFoldTheirTexts()
    {
        var mail = Assert.IsType<Cli.SendMailPacket>(
            ConnectionManager.BoardPacketFor(BoardRequestType.SendMail, to: "Kedian", subject: "“Hi”", message: "It’s done — see you."));

        Assert.Equal(("Kedian", "\"Hi\"", "It's done - see you."), (mail.Recipient, mail.Subject, mail.Body));

        var post = Assert.IsType<Cli.NewPostPacket>(ConnectionManager.BoardPacketFor(BoardRequestType.NewPost, 3, subject: "A…", message: "B–C"));

        Assert.Equal(("A...", "B-C"), (post.Subject, post.Body));
    }
}
