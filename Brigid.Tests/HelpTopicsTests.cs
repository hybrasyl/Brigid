using Brigid.Systems;
using Brigid.Systems.Keybinds;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace Brigid.Tests;

// BRIG-153: the topics of the Help window: the built-in files, the keys topic from the keybinds now, the search and the
// folds of the topic list.
[Collection("Keybinds")]
public sealed class HelpTopicsTests
{
    private static readonly IReadOnlySet<string> NoFolds = new HashSet<string>();

    private static HelpTopic Topic(string category, string title, string text) => new(category, title, () => text);

    [Fact]
    public void TheBuiltInTopicsAreTheKeysAndTheFiles()
    {
        var topics = HelpTopics.All();

        Assert.Equal(
            [("Controls", "Keys"), ("Interface", "Chat"), ("Interface", "HUD windows"), ("Interface", "Themes")],
            topics.Select(topic => (topic.Category, topic.Title)));
        Assert.All(topics, topic => Assert.False(string.IsNullOrWhiteSpace(topic.Text())));
        Assert.DoesNotContain("title:", topics.Single(topic => topic.Title == "Chat").Text());
    }

    [Fact]
    public void AFileGivesItsCategoryAndTitleInItsFirstTwoLines()
    {
        var topic = HelpTopics.Parse("category: Basics\r\ntitle: Moving \r\n\r\nWalk with the arrows.\r\n")!;

        Assert.Equal(("Basics", "Moving", "Walk with the arrows."), (topic.Category, topic.Title, topic.Text()));
        Assert.Null(HelpTopics.Parse("title: Moving\ncategory: Basics\n\nText"));
        Assert.Null(HelpTopics.Parse("category: Basics\ntitle:\n\nText"));
        Assert.Null(HelpTopics.Parse("category: Basics\nMoving on\n\nText"));
        Assert.Null(HelpTopics.Parse("category: Basics"));
    }

    [Fact]
    public void TheSearchMatchesTheTitleAndTheTextWithNoCase()
    {
        var topic = Topic("Interface", "Chat", "Press Enter to type.");

        Assert.True(topic.Matches("CHAT"));
        Assert.True(topic.Matches(" enter "));
        Assert.True(topic.Matches(""));
        Assert.False(topic.Matches("whisper"));
    }

    [Fact]
    public void AFoldedCategoryShowsOnlyItsHeader()
    {
        IReadOnlyList<HelpTopic> topics = [Topic("A", "One", "x"), Topic("A", "Two", "x"), Topic("B", "Three", "x")];

        var open = HelpTopics.Rows(topics, "", NoFolds);
        Assert.Equal(["A", "One", "Two", "B", "Three"], open.Select(Label));

        var folded = HelpTopics.Rows(topics, "", new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "a" });
        Assert.Equal(["A", "B", "Three"], folded.Select(Label));
        Assert.True(folded[0] is { IsHeader: true, Folded: true });
        Assert.False(folded[1].Folded);
    }

    //a search shows the topics that match under their headers, also in a folded category, and no header with no match
    [Fact]
    public void ASearchShowsTheMatchesUnfolded()
    {
        IReadOnlyList<HelpTopic> topics = [Topic("A", "One", "apple"), Topic("A", "Two", "pear"), Topic("B", "Three", "plum")];

        var rows = HelpTopics.Rows(topics, "APPLE", new HashSet<string> { "A" });

        Assert.Equal(["A", "One"], rows.Select(Label));
        Assert.False(rows[0].Folded);
        Assert.Empty(HelpTopics.Rows(topics, "kiwi", NoFolds));
    }

    [Fact]
    public void TheTopicsSortByCategoryThenTitle()
        => Assert.Equal(
            ["a/x", "a/Y", "B/a"],
            HelpTopics.Sorted([Topic("B", "a", ""), Topic("a", "Y", ""), Topic("a", "x", "")]).Select(topic => $"{topic.Category}/{topic.Title}"));

    //BRIG-153 outcome 5: the keys topic is made at each show, so a key that the player changed shows
    [Fact]
    public void TheKeysTopicShowsAKeyAfterARebinding()
    {
        Keybinds.ResetAll();
        var keys = HelpTopics.All().Single(topic => topic.Title == HelpTopics.KEYS_TITLE);

        try
        {
            Assert.Contains("- Help Window: no key", keys.Text());
            Assert.Contains($"- Town Map: {HelpTopics.CodeSpan(KeybindCatalog.KeyText(CommandId.World_TownMap)!)}", keys.Text());

            Keybinds.SetBinding(CommandId.World_ToggleHelp, new KeyChord(Keys.F2));

            Assert.Contains("- Help Window: `F2`", keys.Text());
        } finally
        {
            Keybinds.ResetAll();
        }
    }

    [Fact]
    public void TheKeysTopicHasASectionForEachSection()
    {
        Keybinds.ResetAll();
        var text = HelpTopics.KeysText();

        Assert.All(KeybindCatalog.SectionOrder, section => Assert.Contains($"## {KeybindCatalog.SectionLabel(section)}\n", text));
        Assert.Equal(KeybindCatalog.Entries.Count, text.Split('\n').Count(line => line.StartsWith("- ", StringComparison.Ordinal)));
    }

    //a key that is a markdown character shows as itself: a code span, with two backticks around a backtick
    [Fact]
    public void AKeyIsACodeSpan()
    {
        Assert.Equal("`Shift+1`", HelpTopics.CodeSpan("Shift+1"));
        Assert.Equal("`` ` ``", HelpTopics.CodeSpan("`"));
        Assert.Equal("`\\`", HelpTopics.CodeSpan("\\"));
    }

    private static string Label(HelpRow row) => row.Topic?.Title ?? row.Category;
}
