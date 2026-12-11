namespace Brigid.Data.Models;

/// <summary>
///     A spell name paired with its 10 sequential chant lines.
/// </summary>
public sealed class SpellChantEntry
{
    /// <summary>The number of chant lines that the client keeps for a spell.</summary>
    public const int MAX_LINES = 10;

    public string[] Chants { get; set; } = new string[MAX_LINES];
    public string Name { get; set; } = string.Empty;

    public SpellChantEntry()
    {
        Array.Fill(Chants, string.Empty);
    }
}