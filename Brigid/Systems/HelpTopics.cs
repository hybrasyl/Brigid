#region
using System.Text;
using Brigid.Networking;
using Brigid.Systems.Keybinds;
using Brigid.Utilities;
#endregion

namespace Brigid.Systems;

/// <summary>
///     A topic of the Help window (BRIG-153): its category, its title and its markdown. <see cref="Text" /> is a function,
///     because the keys topic is made again at each show, so that a key that the player changed shows correctly. A topic is
///     a class, not a record, because the list finds the selected topic by reference.
/// </summary>
internal sealed class HelpTopic(string category, string title, Func<string> text)
{
    public string Category { get; } = category;

    public string Title { get; } = title;

    public Func<string> Text { get; } = text;

    /// <summary>True when the title or the text has <paramref name="search" />, with no case; an empty search matches each topic.</summary>
    public bool Matches(string search)
        => string.IsNullOrWhiteSpace(search)
           || Title.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase)
           || Text().Contains(search.Trim(), StringComparison.OrdinalIgnoreCase);
}

/// <summary>
///     A row of the topic list of the Help window: a category header (<see cref="Topic" /> is null) or a topic. A header
///     shows whether its category is folded.
/// </summary>
internal sealed record HelpRow(string Category, HelpTopic? Topic, bool Folded = false)
{
    public bool IsHeader => Topic is null;
}

/// <summary>
///     The topics of the Help window (BRIG-153). They are built in until the server gives topics (BRIG-161): the markdown
///     files in <c>Resources/Help/</c>, embedded in the client, and the keys topic, which <see cref="KeysText" /> makes from
///     <see cref="Keybinds.Keybinds" />. The first two lines of a file give its category and its title
///     (<c>category: …</c>, <c>title: …</c>); the markdown follows them.
/// </summary>
internal static class HelpTopics
{
    public const string KEYS_CATEGORY = "Controls";
    public const string KEYS_TITLE = "Keys";

    private const string RESOURCE_PREFIX = "Brigid.Help.";
    private const string CATEGORY_FIELD = "category:";
    private const string TITLE_FIELD = "title:";

    /// <summary>The topics, in the order of the list: by category, then by title.</summary>
    public static IReadOnlyList<HelpTopic> All()
    {
        List<HelpTopic> topics = [new(KEYS_CATEGORY, KEYS_TITLE, KeysText)];

        foreach (var name in EmbeddedText.Names(RESOURCE_PREFIX))
            if (Parse(EmbeddedText.Read(name)) is { } topic)
                topics.Add(topic);
            else
                NoticeDebugLog.Write($"[help] '{name}' does not start with the category and title lines; the topic does not show");

        return Sorted(topics);
    }

    /// <summary>The topics by category, then by title, with no case.</summary>
    internal static IReadOnlyList<HelpTopic> Sorted(IEnumerable<HelpTopic> topics)
        => [.. topics.OrderBy(topic => topic.Category, StringComparer.OrdinalIgnoreCase).ThenBy(topic => topic.Title, StringComparer.OrdinalIgnoreCase)];

    /// <summary>A topic from the text of a file, or null when its first two lines do not give a category and a title.</summary>
    internal static HelpTopic? Parse(string file)
    {
        var lines = file.Replace("\r\n", "\n").Split('\n');

        if ((lines.Length < 2)
            || !lines[0].StartsWith(CATEGORY_FIELD, StringComparison.OrdinalIgnoreCase)
            || !lines[1].StartsWith(TITLE_FIELD, StringComparison.OrdinalIgnoreCase))
            return null;

        var category = lines[0][CATEGORY_FIELD.Length..].Trim();
        var title = lines[1][TITLE_FIELD.Length..].Trim();

        if ((category.Length == 0) || (title.Length == 0))
            return null;

        var text = string.Join('\n', lines.Skip(2)).Trim();

        return new HelpTopic(category, title, () => text);
    }

    /// <summary>
    ///     The rows of the topic list. With no search: each category header, and the topics of each category that is not in
    ///     <paramref name="folded" />. With a search: the topics that match it, under their headers, and no fold.
    /// </summary>
    public static IReadOnlyList<HelpRow> Rows(IReadOnlyList<HelpTopic> topics, string search, IReadOnlySet<string> folded)
    {
        var searching = !string.IsNullOrWhiteSpace(search);
        List<HelpRow> rows = [];

        foreach (var group in topics.Where(topic => topic.Matches(search)).GroupBy(topic => topic.Category, StringComparer.OrdinalIgnoreCase))
        {
            var isFolded = !searching && folded.Contains(group.Key);
            rows.Add(new HelpRow(group.Key, null, isFolded));

            if (!isFolded)
                rows.AddRange(group.Select(topic => new HelpRow(group.Key, topic)));
        }

        return rows;
    }

    /// <summary>The keys topic: each command of <see cref="KeybindCatalog" />, by section, with its key now.</summary>
    public static string KeysText()
    {
        var text = new StringBuilder("These are the keys now. To change a key, open the Keybinds tab of the settings.\n");

        foreach (var section in KeybindCatalog.SectionOrder)
        {
            text.Append($"\n## {KeybindCatalog.SectionLabel(section)}\n\n");

            foreach (var entry in KeybindCatalog.Entries.Where(entry => entry.Section == section))
                text.Append($"- {entry.DisplayName}: {(KeybindCatalog.KeyText(entry.Id) is { } key ? CodeSpan(key) : "no key")}\n");
        }

        return text.ToString();
    }

    //a key in a code span, so that a key such as ` or \ shows as itself and not as markdown; a span that holds a backtick
    //opens with two
    internal static string CodeSpan(string text) => text.Contains('`') ? $"`` {text} ``" : $"`{text}`";
}
