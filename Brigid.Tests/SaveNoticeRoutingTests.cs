using Brigid.Controls.Components;
using Brigid.Controls.World.Hud;
using Brigid.Data;
using Brigid.Data.Models;
using Brigid.Rendering;
using Brigid.Screens;
using Brigid.Systems;
using Xunit;

namespace Brigid.Tests;

// ChaosGame gave the saves that did not go through only to the world and the lobby, so a save that failed while the
// launcher showed was lost when the player quit from it. Each screen that shows them is an ISaveNoticeHost now, and the
// launcher draws them below its panel. The routing ran in ChaosGame, which no test reached.
[Collection("GuardedFileNotices")]
public sealed class SaveNoticeRoutingTests : IDisposable
{
    private readonly string Folder = Path.Combine(Path.GetTempPath(), "brigid-notices-" + Guid.NewGuid().ToString("N"));

    public SaveNoticeRoutingTests()
    {
        Directory.CreateDirectory(Folder);
        SaveNotices.Start();

        while (SaveNotices.TryTake(out _, out _)) { }
    }

    public void Dispose()
    {
        SaveNotices.StopForTests();
        Directory.Delete(Folder, true);
    }

    //SaveNotices hears the saves of each test class that runs beside this one, so a host keeps only the files of its folder
    private sealed class Host(string folder) : ISaveNoticeHost
    {
        public readonly List<(string FileName, SaveResult Result)> Shown = [];

        public void ShowSaveNotice(GuardedFile file, SaveResult result)
        {
            if (file.Path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                Shown.Add((file.FileName, result));
        }
    }

    //a save whose write fails: a folder in the place of the file
    private GuardedFile FailedSave(string name)
    {
        var file = new GuardedFile(Path.Combine(Folder, name), "settings");
        Directory.CreateDirectory(file.Path);
        file.Save(path => File.WriteAllText(path, "new"));

        return file;
    }

    [Fact]
    public void AScreenThatShowsNoticesGetsEachWaitingNotice()
    {
        FailedSave("brigid.cfg");
        FailedSave("launcher.json");
        var host = new Host(Folder);

        SaveNotices.ShowOn(host);

        Assert.Equal([("brigid.cfg", SaveResult.Failed), ("launcher.json", SaveResult.Failed)], host.Shown);

        var left = new Host(Folder);
        SaveNotices.ShowOn(left);
        Assert.Empty(left.Shown);
    }

    [Fact]
    public void ANoticeWaitsOnAScreenThatDoesNotShowNotices()
    {
        FailedSave("brigid.cfg");

        SaveNotices.ShowOn(new object());
        SaveNotices.ShowOn(null);
        var host = new Host(Folder);
        SaveNotices.ShowOn(host);

        Assert.Equal([("brigid.cfg", SaveResult.Failed)], host.Shown);
    }

    [Fact]
    public void TheLauncherAndTheTwoGameScreensShowNotices()
    {
        Assert.True(typeof(ISaveNoticeHost).IsAssignableFrom(typeof(LauncherScreen)));
        Assert.True(typeof(ISaveNoticeHost).IsAssignableFrom(typeof(LobbyLoginScreen)));
        Assert.True(typeof(ISaveNoticeHost).IsAssignableFrom(typeof(WorldScreen)));
    }

    [Fact]
    public void TheLauncherKeepsALineForEachNotice()
    {
        using var launcher = new LauncherScreen();

        //a name of this test: a launcher.json of another test class gives a line too
        var file = FailedSave($"launcher-{Guid.NewGuid():N}.json");

        SaveNotices.ShowOn(launcher);

        //the start notices read the static LauncherConfig, which the SettingsFiles tests change beside this class
        Assert.Single(launcher.NoticesForTests, line => line.Contains(file.FileName, StringComparison.Ordinal));
    }
}

// The chat box registers with the dispatcher, which lives for the run (the UITextBoxFocus collection holds the
// dispatcher instance).
[Collection("UITextBoxFocus")]
public sealed class ChatInputDisposeTests
{
    //the box goes away with its world screen; it kept its registration, and the lobby after a logout had a chat box that
    //no screen showed
    [Fact]
    public void AChatBoxGivesUpItsRegistrationAtItsDispose()
    {
        using var dispatcher = new InputDispatcher(registerAsInstance: true);
        var chat = new ChatInputControl(Microsoft.Xna.Framework.Rectangle.Empty);
        Assert.NotNull(dispatcher.ChatInputTextBox);

        chat.Dispose();

        Assert.Null(dispatcher.ChatInputTextBox);
    }
}
