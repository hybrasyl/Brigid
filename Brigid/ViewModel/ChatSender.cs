namespace Brigid.ViewModel;

/// <summary>
///     The sender of a chat line, for the ignore list (BRIG-154). A say or a shout comes with the id of the aisling that
///     speaks, so its sender is the aisling's name; a whisper comes as a server message <c>Name" text</c>.
/// </summary>
public static class ChatSender
{
    //an Aisling's name has at most 12 letters
    private const int MAX_NAME = 12;

    /// <summary>
    ///     The sender of a say (<c>Name: text</c>) or a shout (<c>Name! text</c>), from the text: a shout reaches the whole
    ///     map, so it often comes from an aisling that is not on the screen, and an invisible aisling has no name.
    /// </summary>
    public static string? OfPublic(string message, bool shout)
    {
        var end = message.IndexOf(shout ? '!' : ':');

        return SenderBefore(message, end);
    }

    /// <summary>
    ///     The sender of a whisper that came, or null: the text before the first <c>"</c>, when it is a name (1 to 12 letters
    ///     or digits). A whisper that the player sent reads <c>-&gt; Name: text</c>, which is not a name, so it has no sender.
    /// </summary>
    public static string? OfWhisper(string message)
    {
        var end = message.IndexOf('"');

        return SenderBefore(message, end);
    }

    //the text before end, when it is a name
    private static string? SenderBefore(string message, int end)
    {
        if (end is < 1 or > MAX_NAME)
            return null;

        var name = message[..end];

        return name.All(char.IsLetterOrDigit) ? name : null;
    }
}
