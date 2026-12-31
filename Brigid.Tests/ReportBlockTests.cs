using System.Text;
using Brigid.Networking;
using Brigid.Systems.Reports;
using Xunit;

namespace Brigid.Tests;

public sealed class ReportBlockTests : IDisposable
{
    private static readonly ScrubFacts Facts = new(null, null, ["Aoife"], "qa.hybrasyl.com");
    private readonly string Folder = Directory.CreateTempSubdirectory("brigid-report-").FullName;

    public void Dispose() => Directory.Delete(Folder, true);

    private string LogPath => Path.Combine(Folder, NoticeDebugLog.FILE_NAME);

    [Fact]
    public void TheBlock_HasTheFacts_AndNoName()
    {
        var block = ReportBlock.Of(new ReportFacts("1.0.0-rc1", "qa.hybrasyl.com", 2610, "Aoife's World", new ReportPlace(137, "Aoife's Home", 4, 3)), Facts);
        var lines = block.Split('\n');

        Assert.Equal("App: Brigid 1.0.0-rc1", lines[0]);
        Assert.StartsWith("System: ", lines[1]);
        Assert.Equal("Server: qa.hybrasyl.com:2610 (<character>'s World)", lines[2]);
        Assert.Equal("Map: <character>'s Home (137) at 4, 3", lines[3]);
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    [InlineData("[::1]")]
    public void AServerThatIsAnAddress_DoesNotShow(string host)
        => Assert.Contains(
            "\nServer: <ip>:2610\nMap: none",
            ReportBlock.Of(new ReportFacts("1.0.0", host, 2610, string.Empty, null), Facts with { ServerHost = host }));

    [Fact]
    public void TheLog_GoesAndComesBack_WithNoChangeToTheTextAboveIt()
    {
        const string CHANGED = "App: Brigid\nI also saw --- The end of the log --- in a line\nand after --- The end of the log ---\nmine";
        var with = ReportBlock.WithLog(CHANGED, "one\ntwo");

        Assert.EndsWith($"\n{ReportBlock.LOG_HEADING}\none\ntwo", with);
        Assert.Equal(CHANGED, ReportBlock.WithoutLog(with));
        Assert.Equal(with, ReportBlock.WithLog(ReportBlock.WithoutLog(with), "one\ntwo"));
        Assert.Equal(CHANGED, ReportBlock.WithoutLog(ReportBlock.WithLog(with, "three")));
    }

    [Fact]
    public void ABlockThatIsTooLong_LosesTheOldestLines()
    {
        var log = string.Join('\n', Enumerable.Range(0, 1000).Select(i => $"line {i} 한글"));
        var fit = ReportBlock.Fit(ReportBlock.WithLog("top", log), 2000);

        Assert.InRange(Encoding.UTF8.GetByteCount(fit), 1970, 2000);
        Assert.StartsWith($"top\n\n{ReportBlock.LOG_HEADING}\nline ", fit);
        Assert.EndsWith("line 999 한글", fit);
    }

    [Fact]
    public void ATextThatIsTooLong_IsCutAtAWholeCharacter()
    {
        var fit = ReportBlock.Fit(string.Concat(Enumerable.Repeat("😀", 100)), 42);

        Assert.Equal(string.Concat(Enumerable.Repeat("😀", 10)), fit);
    }

    [Fact]
    public void TheTail_IsTheLastLines_WhileTheClientWrites()
    {
        using var writer = new FileStream(LogPath, FileMode.Create, FileAccess.Write, FileShare.Read);
        writer.Write(Encoding.UTF8.GetBytes(string.Concat(Enumerable.Range(0, 300).Select(i => $"line {i}\r\n"))));
        writer.Flush();

        var lines = LogTail.Read(Folder, Facts)!.Split('\n');

        Assert.Equal(LogTail.LINES, lines.Length);
        Assert.Equal("line 200", lines[0]);
        Assert.Equal("line 299", lines[^1]);
    }

    [Fact]
    public void TheTailOfALargeLog_StartsAtAWholeLine()
    {
        var line = new string('x', LogTail.READ_MAX_BYTES / 50);
        File.WriteAllText(LogPath, string.Concat(Enumerable.Range(0, 80).Select(i => $"{i} {line}\n")));

        var lines = LogTail.Read(Folder, Facts)!.Split('\n');

        Assert.All(lines, read => Assert.Matches("^[0-9]+ x+$", read));
        Assert.All(lines, read => Assert.Equal(LogTail.LINE_MAX, read.Length));
        Assert.StartsWith("79 ", lines[^1]);
    }

    [Fact]
    public void ANameAtTheCutOfALine_IsScrubbedFirst()
    {
        File.WriteAllText(LogPath, $"{new string('x', LogTail.LINE_MAX - 3)} Aoife\n");

        Assert.DoesNotContain("Ao", LogTail.Read(Folder, Facts));
    }

    [Fact]
    public void ALongLog_FitsWhenThePlayerReadsIt()
    {
        var block = ReportBlock.WithLog("top", string.Join('\n', Enumerable.Range(0, 100).Select(i => $"{i} {new string('x', 1000)}")));

        Assert.InRange(Encoding.UTF8.GetByteCount(block), ReportBlock.MAX_BYTES - 1100, ReportBlock.MAX_BYTES);
        Assert.Contains("\n99 x", block);
    }

    [Fact]
    public void WithNoLog_ThereIsNoTail()
    {
        Assert.Null(LogTail.Read(null, Facts));
        Assert.Null(LogTail.Read(Folder, Facts));

        File.WriteAllText(LogPath, "\n");
        Assert.Null(LogTail.Read(Folder, Facts));
    }
}
