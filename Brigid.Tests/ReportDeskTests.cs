using Brigid.Networking;
using Brigid.Systems.Reports;
using Brigid.Utilities;
using Xunit;

namespace Brigid.Tests;

public class ReportDeskTests
{
    private static readonly ReportDraft Draft = new(ReportKind.Bug, "A title", "A text", "App: Brigid", "tom@example.com");
    private static readonly ScrubFacts NoNames = new(null, null, [], null);

    private readonly List<Report> Sent = [];
    private readonly List<string> Copied = [];
    private readonly List<string> Opened = [];
    private TaskCompletionSource<ReportResult> Answer = new();
    private string? LogFolder;

    private ReportDesk NewDesk()
        => new(new ReportEffects(
            report =>
            {
                Sent.Add(report);
                Answer = new TaskCompletionSource<ReportResult>();

                return Answer.Task;
            },
            text =>
            {
                Copied.Add(text);

                return true;
            },
            folder =>
            {
                Opened.Add(folder);

                return true;
            },
            () => LogFolder));

    private ReportResult? SendAndTake(ReportDesk desk, ReportDraft draft, ReportOutcome outcome)
    {
        Assert.True(desk.Send(draft));
        Answer.SetResult(new ReportResult(outcome));

        return desk.TakeResult();
    }

    [Fact]
    public void OneSendWaits_AndItsResultComesOnce()
    {
        var desk = NewDesk();

        Assert.True(desk.Send(Draft));
        Assert.True(desk.IsSending);
        Assert.Null(desk.TakeResult());
        Assert.False(desk.Send(Draft));
        Assert.Single(Sent);

        Answer.SetResult(new ReportResult(ReportOutcome.Stored, "R-1"));

        Assert.Equal("R-1", desk.TakeResult()?.Reference);
        Assert.False(desk.IsSending);
        Assert.Null(desk.TakeResult());
    }

    [Fact]
    public void ASecondTry_KeepsTheId()
    {
        var desk = NewDesk();
        SendAndTake(desk, Draft, ReportOutcome.Unreachable);
        SendAndTake(desk, Draft with { }, ReportOutcome.Unreachable);

        Assert.Equal(Sent[0].Id, Sent[1].Id);
    }

    //the server can have the first text, and its answer would say that the changed one is stored
    [Fact]
    public void AChangedLog_IsAnotherReport()
    {
        var desk = NewDesk();
        var first = Draft with { Details = ReportBlock.WithLog(Draft.Details, "a line\na private line") };
        SendAndTake(desk, first, ReportOutcome.Unreachable);
        SendAndTake(desk, first with { Details = ReportBlock.WithLog(Draft.Details, "a line") }, ReportOutcome.Unreachable);

        Assert.NotEqual(Sent[0].Id, Sent[1].Id);
    }

    //the field counts characters: three bytes for each of these letters, and two for a quote in JSON
    [Theory]
    [InlineData('한', 12000)]
    [InlineData('"', 32768)]
    public void ABlockThatTheSendWouldCut_DoesNotGo(char letter, int count)
    {
        var desk = NewDesk();

        Assert.False(desk.Send(Draft with { Details = new string(letter, count) }));
        Assert.Empty(Sent);
        Assert.True(desk.Send(Draft with { Details = new string(letter, 10000) }));
    }

    [Fact]
    public void OtherWords_AndASendAfterAStoredReport_GetANewId()
    {
        var desk = NewDesk();
        SendAndTake(desk, Draft, ReportOutcome.Unreachable);
        SendAndTake(desk, Draft with { Text = "Other words" }, ReportOutcome.Stored);
        SendAndTake(desk, Draft with { Text = "Other words" }, ReportOutcome.Stored);

        SendAndTake(desk, Draft, ReportOutcome.Unreachable);
        SendAndTake(desk, Draft with { Details = "App: Brigid\nalso on map 137" }, ReportOutcome.Unreachable);

        Assert.Equal(5, Sent.Select(report => report.Id).Distinct().Count());
    }

    [Theory]
    [InlineData(" ", "text")]
    [InlineData("title", "\n")]
    [InlineData("\u0001", "text")]
    public void AnIncompleteReport_DoesNotGo(string title, string text)
    {
        var desk = NewDesk();

        Assert.False(desk.Send(Draft with { Title = title, Text = text }));
        Assert.Empty(Sent);
        Assert.False(desk.IsSending);
    }

    [Fact]
    public void ASendThatThrows_IsNoConnection()
    {
        var desk = NewDesk();
        desk.Send(Draft);
        Answer.SetException(new InvalidOperationException());

        Assert.Equal(ReportOutcome.Unreachable, desk.TakeResult()?.Outcome);
    }

    [Fact]
    public void ACopy_HasNoContact()
    {
        NewDesk().Copy(Draft);

        Assert.Equal(["Bug report\n\nA title\n\nA text\n\nApp: Brigid"], Copied);
    }

    [Fact]
    public void WithNoLogFolder_ThereIsNoLog_AndNothingOpens()
    {
        var desk = NewDesk();

        Assert.False(desk.HasLogFolder);
        Assert.Null(desk.ReadLog(NoNames));
        Assert.False(desk.OpenLogFolder());
        Assert.Empty(Opened);
    }

    [Fact]
    public void TheLog_IsScrubbed()
    {
        LogFolder = Directory.CreateTempSubdirectory("brigid-report-").FullName;

        try
        {
            File.WriteAllText(Path.Combine(LogFolder, NoticeDebugLog.FILE_NAME), "connect to 10.1.2.3\nAoife is in\n");
            var desk = NewDesk();

            Assert.Equal("connect to <ip>\n<character> is in", desk.ReadLog(NoNames with { CharacterNames = ["Aoife"] }));
            Assert.True(desk.OpenLogFolder());
            Assert.Equal([LogFolder], Opened);
        } finally
        {
            Directory.Delete(LogFolder, true);
        }
    }

    [Fact]
    public void TheFolderOpener_RunsNoFile()
    {
        Assert.False(FolderOpener.Open(typeof(ReportDeskTests).Assembly.Location));
        Assert.False(FolderOpener.Open("https://www.hybrasyl.com"));
    }
}
