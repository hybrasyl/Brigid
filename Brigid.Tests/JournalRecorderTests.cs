using System.Reflection;
using System.Text;
using Brigid.Controls.World.Hud;
using Brigid.Controls.World.Hud.Main;
using Brigid.Data.Repositories;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Systems;
using Brigid.ViewModel;
using Microsoft.Xna.Framework;
using Xunit;

namespace Brigid.Tests;

// BRIG-155: the chat recording of retail's Alt+J. While it records, each line of the chat panel goes to the journal with
// no color codes; the System lines do not. A write that fails stops it, and a System line says so.
[Collection("FontEngine")]
public sealed class JournalRecorderTests : IDisposable
{
    private static readonly DateTime Morning = new(2026, 12, 9, 8, 30, 15);

    private readonly string Root = Path.Combine(Path.GetTempPath(), "brigid-recorder-" + Guid.NewGuid().ToString("N"));
    private readonly Chat Chat = new();
    private readonly DiaryStore Store;
    private readonly JournalRecorder Recorder;
    private int Changes;

    public JournalRecorderTests()
    {
        FontEngine.Initialize(0);
        Store = new DiaryStore(Root, "Angelique");
        Recorder = new JournalRecorder(Chat) { Now = () => Morning };
        Recorder.Changed += () => Changes++;
    }

    public void Dispose()
    {
        Recorder.Stop();

        if (Directory.Exists(Root))
            Directory.Delete(Root, true);
    }

    //Alt+J starts a recording only after the first display of the player: before it, the folder can be the last
    //character's, and the name is empty
    [Theory]
    [InlineData(false, "Angelique", false)]
    [InlineData(true, "", false)]
    [InlineData(true, "Angelique", true)]
    public void ARecordingStartsOnlyForTheCharacterThatShows(bool folderReady, string name, bool starts)
        => Assert.Equal(starts, Brigid.Screens.WorldScreen.CanStartRecording(folderReady, name));

    private string JournalText() => File.ReadAllText(Path.Combine(Root, "Angelique12090830.txt"));

    private string[] SystemLines() => Chat.Entries.Where(e => e.Channel == ChatChannel.System).Select(e => e.Text).ToArray();

    [Fact]
    public void ARecordingWritesTheChatLinesWithNoColorCodesAndNoSystemLines()
    {
        Recorder.Toggle(Store);

        Assert.True(Recorder.IsRecording);
        Assert.Equal("Angelique12090830.txt", Recorder.Journal);

        Chat.Add(ChatChannel.Say, "Angelique: {=bhello", Color.White);
        Chat.Add(ChatChannel.System, "You feel better.", Color.White);
        Chat.Add(ChatChannel.Whisper, "Bob\" hi", Color.White);

        Recorder.Toggle(Store);

        Assert.False(Recorder.IsRecording);
        Assert.Null(Recorder.Journal);
        Assert.Equal("\r\nStart Recording...\r\n\r\nAngelique: hello\r\nBob\" hi", JournalText());
        Assert.Equal([JournalRecorder.STARTED_LINE, "You feel better.", JournalRecorder.STOPPED_LINE], SystemLines());
        Assert.Equal(2, Changes);
    }

    [Fact]
    public void ALineAfterTheStopIsNotRecorded()
    {
        Recorder.Start(Store);
        Recorder.Stop();
        Chat.Add(ChatChannel.Say, "late", Color.White);

        Assert.DoesNotContain("late", JournalText());
        Assert.Equal(0, Chat.ListenerCountForTests);
    }

    [Fact]
    public void AStopWithNoRecordingDoesNothing()
    {
        Recorder.Stop();

        Assert.Empty(Chat.Entries);
        Assert.Equal(0, Changes);
    }

    [Fact]
    public void ARecordingThatCannotStartSaysSo()
    {
        File.WriteAllText(Root, "a file where the folder must be");

        try
        {
            Recorder.Start(Store);

            Assert.False(Recorder.IsRecording);
            Assert.Equal([JournalRecorder.NOT_STARTED_LINE], SystemLines());
            Assert.Equal(0, Changes);
            Assert.Equal(0, Chat.ListenerCountForTests);
        } finally
        {
            File.Delete(Root);
        }
    }

    [Fact]
    public void AWriteThatFailsStopsTheRecordingAndSaysSo()
    {
        var stream = new FailingStream();
        Recorder.Open = (_, _) => OpenOn(stream);
        Recorder.Start(Store);

        stream.Fail = true;
        Chat.Add(ChatChannel.Say, "lost", Color.White);

        Assert.False(Recorder.IsRecording);
        Assert.Equal([JournalRecorder.STARTED_LINE, JournalRecorder.FAILED_LINE], SystemLines());
        Assert.Equal(2, Changes);
        Assert.Equal(0, Chat.ListenerCountForTests);
    }

    [Fact]
    public void AChangeOfCharacterStopsTheRecording()
    {
        Recorder.Start(Store);

        Recorder.StopIfNotIn(Root);
        Assert.True(Recorder.IsRecording);

        Recorder.StopIfNotIn(Root + "-other");
        Assert.False(Recorder.IsRecording);
        Assert.Equal([JournalRecorder.STARTED_LINE, JournalRecorder.STOPPED_LINE], SystemLines());
    }

    [Fact]
    public void TheJournalButtonShowsTheRecording()
    {
        var hud = new MainHudControl(DispatchProxy.Create<IWorldHud, MainHudControlTests.RecordingHud>(), attributes: new PlayerAttributes(), chat: new Chat());

        try
        {
            var button = hud.ChatBox.FocusedChatButtons[1];
            var toggled = 0;
            hud.ChatBox.JournalToggled += () => toggled++;

            Assert.StartsWith("Start Journal", button.TooltipLines!().First().Text);

            hud.ChatBox.ShowsRecording = true;

            Assert.True(button.IsSelected);
            Assert.StartsWith("Stop Journal", button.TooltipLines!().First().Text);

            button.OnMouseDown(new MouseDownEvent { Button = MouseButton.Left });
            button.OnClick(new ClickEvent { Button = MouseButton.Left });

            Assert.Equal(1, toggled);
        } finally
        {
            hud.Dispose();
        }
    }

    private static JournalRecording OpenOn(Stream stream)
    {
        var recording = new JournalRecording("Angelique12090830.txt", new StreamWriter(stream, new UTF8Encoding(false)));
        Assert.True(recording.Begin());

        return recording;
    }

    private sealed class FailingStream : MemoryStream
    {
        public bool Fail { get; set; }

        public override void Write(byte[] buffer, int offset, int count)
        {
            if (Fail)
                throw new IOException("disk full");

            base.Write(buffer, offset, count);
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (Fail)
                throw new IOException("disk full");

            base.Write(buffer);
        }
    }
}
