using Brigid.Data;
using Brigid.Data.Repositories;
using Xunit;

namespace Brigid.Tests;

// Half an emoji (a lone surrogate) in typed text threw from the default encoder of the write, and the client closed: a
// macro, a friend's name and the profile text. The text saves of GuardedFile write it as U+FFFD.
public sealed class TypedTextEncodingTests : IDisposable
{
    private const string HALF = "hi \uD83D";

    private readonly string Folder = Path.Combine(Path.GetTempPath(), "brigid-encoding-" + Guid.NewGuid().ToString("N"));
    private readonly LocalPlayerSettingsRepository Settings = new();

    public TypedTextEncodingTests()
    {
        Directory.CreateDirectory(Folder);
        Settings.UseFolderForTests(Folder);
    }

    public void Dispose() => Directory.Delete(Folder, true);

    [Fact]
    public void AMacroWithHalfAnEmojiSaves()
    {
        Assert.Equal(SaveResult.Saved, Settings.SaveMacros([HALF]));
        Assert.Contains("hi �", File.ReadAllText(Path.Combine(Folder, "Macro.cfg")));
    }

    [Fact]
    public void AFriendWithHalfAnEmojiSaves()
    {
        Assert.Equal(SaveResult.Saved, Settings.SaveFriendList([HALF]));
        Assert.Contains("hi �", File.ReadAllText(Path.Combine(Folder, "Friendlist.cfg")));
    }

    [Fact]
    public void AProfileTextWithHalfAnEmojiSaves()
    {
        Assert.Equal(SaveResult.Saved, Settings.SaveProfileText(HALF));
        Assert.Equal("hi �", File.ReadAllText(Path.Combine(Folder, "profile.txt")));
    }

    [Fact]
    public void TheEncodingWritesNoByteOrderMark()
    {
        Settings.SaveProfileText("a");

        Assert.Equal([(byte)'a'], File.ReadAllBytes(Path.Combine(Folder, "profile.txt")));
    }
}
