#region
using Brigid.Systems;
using Brigid.ViewModel;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>BRIG-145: the chat box opens as the player left it, from <c>brigid.cfg</c>.</summary>
[Collection("SettingsFiles")]
public sealed class ChatBoxSettingsTests : IDisposable
{
    private readonly string Root = Path.Combine(Path.GetTempPath(), "brigid-chat-cfg-" + Guid.NewGuid().ToString("N"));
    private readonly string SavedTab = ClientSettings.SelectedChatTab;
    private readonly bool SavedHidden = ClientSettings.ChatBoxHidden;
    private readonly IReadOnlyList<ChatTab> SavedTabs = ClientSettings.ChatTabs;
    private readonly bool SavedFocused = ClientSettings.ChatFocused;
    private readonly (int X, int Y)? SavedPlace = ClientSettings.ChatBoxPlace;

    public ChatBoxSettingsTests() => Directory.CreateDirectory(Root);

    public void Dispose()
    {
        ClientSettings.SelectedChatTab = SavedTab;
        ClientSettings.ChatBoxHidden = SavedHidden;
        ClientSettings.ChatTabs = SavedTabs;
        ClientSettings.ChatFocused = SavedFocused;
        ClientSettings.ChatBoxPlace = SavedPlace;
        Directory.Delete(Root, true);
    }

    //BRIG-216: focused chat and the place of the windowed box come back; no place writes no line, and a bad place is skipped
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FocusedChatAndThePlaceOfTheBoxComeBackFromTheFile(bool focused)
    {
        var path = Path.Combine(Root, "brigid.cfg");
        ClientSettings.ChatFocused = focused;
        ClientSettings.ChatBoxPlace = (120, 64);
        ClientSettings.Save(path);

        ClientSettings.ChatFocused = !focused;
        ClientSettings.ChatBoxPlace = null;
        ClientSettings.Load(path);

        Assert.Equal(focused, ClientSettings.ChatFocused);
        Assert.Equal((120, 64), ClientSettings.ChatBoxPlace);
    }

    [Fact]
    public void NoPlaceOfTheBoxWritesNoLineAndABadPlaceIsSkipped()
    {
        var path = Path.Combine(Root, "brigid.cfg");
        ClientSettings.ChatBoxPlace = null;
        ClientSettings.Save(path);

        Assert.DoesNotContain(File.ReadAllLines(path), line => line.StartsWith("ChatBoxPlace", StringComparison.Ordinal));

        File.AppendAllLines(path, ["ChatBoxPlace: left,top"]);
        ClientSettings.ChatBoxPlace = (7, 9);
        ClientSettings.Load(path);

        //the bad line changes nothing
        Assert.Equal((7, 9), ClientSettings.ChatBoxPlace);
    }

    [Theory]
    [InlineData("System", true)]
    [InlineData("Chat", false)]
    public void TheTabAndTheHiddenStateComeBackFromTheFile(string tab, bool hidden)
    {
        var path = Path.Combine(Root, "brigid.cfg");
        ClientSettings.SelectedChatTab = tab;
        ClientSettings.ChatBoxHidden = hidden;
        ClientSettings.Save(path);

        ClientSettings.SelectedChatTab = "other";
        ClientSettings.ChatBoxHidden = !hidden;
        ClientSettings.Load(path);

        Assert.Equal(tab, ClientSettings.SelectedChatTab);
        Assert.Equal(hidden, ClientSettings.ChatBoxHidden);
    }

    [Fact]
    public void TheCustomTabsComeBackInTheirOrderAndABadLineIsSkipped()
    {
        var path = Path.Combine(Root, "brigid.cfg");
        ClientSettings.ChatTabs =
        [
            new ChatTab("Party", new HashSet<ChatChannel> { ChatChannel.Group }),
            new ChatTab("Mixed", new HashSet<ChatChannel> { ChatChannel.System, ChatChannel.Whisper })
        ];
        ClientSettings.Save(path);
        File.AppendAllLines(path, ["ChatTab: Bad|Loot"]);

        ClientSettings.ChatTabs = [new ChatTab("Other", new HashSet<ChatChannel> { ChatChannel.Say })];
        ClientSettings.Load(path);

        Assert.Equal(["Party", "Mixed"], ClientSettings.ChatTabs.Select(tab => tab.Name));
        Assert.Equal(new HashSet<ChatChannel> { ChatChannel.System, ChatChannel.Whisper }, ClientSettings.ChatTabs[1].Channels);
    }

    //a tab name is typed text: half an emoji threw from the default encoder of the write
    [Fact]
    public void ATabNameWithHalfAnEmojiSaves()
    {
        var path = Path.Combine(Root, "brigid.cfg");
        ClientSettings.ChatTabs = [new ChatTab("Loot\uD83D", new HashSet<ChatChannel> { ChatChannel.Say })];

        Assert.Equal(Brigid.Data.SaveResult.Saved, ClientSettings.Save(path));
        Assert.Contains("Loot�", File.ReadAllText(path));
    }
}
