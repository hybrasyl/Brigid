using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Brigid.Systems.Reports;
using Xunit;

namespace Brigid.Tests;

// The send of a report to our server (BRIG-229). No test opens a connection.
public class ReportSenderTests
{
    private static readonly Uri Address = new("https://reports.test/v1/reports");
    private static readonly ReportDraft Draft = new(ReportKind.Bug, "A title", "A text", "App: Brigid", "");

    private sealed class Server(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        public string Body { get; private set; } = "";
        public HttpRequestMessage? Request { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);

            return await answer(request, cancellationToken);
        }
    }

    private static Server Answers(HttpStatusCode status, string body, Action<HttpResponseMessage>? change = null)
        => new((_, _) =>
        {
            var response = new HttpResponseMessage(status) { Content = new StringContent(body) };
            change?.Invoke(response);

            return Task.FromResult(response);
        });

    private static async Task<ReportResult> Send(HttpMessageHandler server, TimeSpan? limit = null)
    {
        using var sender = new ReportSender(Address, server, limit ?? TimeSpan.FromSeconds(10));

        return await sender.Send(new Report(Guid.NewGuid(), Draft));
    }

    [Fact]
    public async Task AReport_GoesAsJson_WithTheFieldsOfTheServer()
    {
        var server = Answers(HttpStatusCode.Created, """{"reference":"R-1042"}""");
        using var sender = new ReportSender(Address, server, TimeSpan.FromSeconds(10));
        var id = Guid.NewGuid();

        var result = await sender.Send(new Report(id, Draft with { Title = " A\ntitle ", Contact = "tom@example.com" }));

        Assert.Equal(new ReportResult(ReportOutcome.Stored, "R-1042"), result);
        Assert.Equal(HttpMethod.Post, server.Request!.Method);
        Assert.Equal(Address, server.Request.RequestUri);
        Assert.Equal("application/json", server.Request.Content!.Headers.ContentType!.MediaType);
        Assert.StartsWith("Brigid/", server.Request.Headers.UserAgent.ToString());

        using var json = JsonDocument.Parse(server.Body);

        Assert.Equal(
            ["id", "app", "kind", "title", "text", "details", "contact"],
            json.RootElement.EnumerateObject().Select(field => field.Name));

        Assert.Equal(id, json.RootElement.GetProperty("id").GetGuid());
        Assert.Equal("brigid", json.RootElement.GetProperty("app").GetString());
        Assert.Equal("bug", json.RootElement.GetProperty("kind").GetString());
        Assert.Equal("A title", json.RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public void AnEmptyOptionalText_DoesNotGo()
    {
        using var json = JsonDocument.Parse(new Report(Guid.NewGuid(), Draft with { Kind = ReportKind.Feedback, Details = " ", Contact = " " }).ToJson());

        Assert.Equal(["id", "app", "kind", "title", "text"], json.RootElement.EnumerateObject().Select(field => field.Name));
        Assert.Equal("feedback", json.RootElement.GetProperty("kind").GetString());
    }

    [Theory]
    [InlineData("😀")]
    [InlineData("한")]
    [InlineData("\\")]
    [InlineData("한글 \"line\"\n")]
    [InlineData("\u0001a")]
    [InlineData("a\ud83d")]
    public void ATextAtTheLimits_FitsTheServer(string unit)
    {
        var text = string.Concat(Enumerable.Repeat(unit, 40_000));
        var report = new Report(Guid.NewGuid(), new ReportDraft(ReportKind.Bug, text, text, ReportBlock.WithLog(text, text), text));
        var body = report.ToJson();

        Assert.InRange(report.Title.Length, Report.TITLE_MAX - 1, Report.TITLE_MAX);
        Assert.InRange(report.Text.Length, Report.TEXT_MAX - 1, Report.TEXT_MAX);
        Assert.True(Encoding.UTF8.GetByteCount(report.Details!) <= ReportBlock.MAX_BYTES);
        Assert.True(body.Length <= Report.BODY_MAX_BYTES, $"{body.Length} bytes");

        using var json = JsonDocument.Parse(body);
        Assert.DoesNotContain('\u0001', json.RootElement.GetProperty("text").GetString()!);
    }

    [Fact]
    public void ALogThatIsTooLongInJson_LosesItsOldestLines()
    {
        var log = string.Join('\n', Enumerable.Range(0, 3000).Select(i => $"{i} {new string('"', 40)}"));
        var body = new Report(Guid.NewGuid(), Draft with { Text = new string('"', 4000), Details = ReportBlock.WithLog("top", log) }).ToJson();
        using var json = JsonDocument.Parse(body);
        var details = json.RootElement.GetProperty("details").GetString()!;

        Assert.InRange(body.Length, Report.BODY_MAX_BYTES * 3 / 4, Report.BODY_MAX_BYTES);
        Assert.StartsWith("top\n\n", details);
        Assert.Contains("\n2999 ", details);
    }

    [Theory]
    [InlineData("a 😀 b 한 c")]
    [InlineData(@"C:\new\uD83D\uDE00 \\uD83D\uDE00")]
    [InlineData("\"quoted\"\tand\na line")]
    public void AText_ArrivesAsItWas(string text)
    {
        using var json = JsonDocument.Parse(new Report(Guid.NewGuid(), Draft with { Text = text }).ToJson());

        Assert.Equal(text, json.RootElement.GetProperty("text").GetString());
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, """{"reference":"R-1"}""", ReportOutcome.Stored)]
    [InlineData(HttpStatusCode.OK, "<html>sign in</html>", ReportOutcome.Unreachable)]
    [InlineData(HttpStatusCode.Created, "{}", ReportOutcome.Unreachable)]
    [InlineData(HttpStatusCode.Created, "[]", ReportOutcome.Unreachable)]
    [InlineData(HttpStatusCode.Created, """{"reference":5}""", ReportOutcome.Unreachable)]
    [InlineData(HttpStatusCode.Created, """{"reference":"\ud800"}""", ReportOutcome.Unreachable)]
    [InlineData(HttpStatusCode.Created, """{"reference":"a line\nmore"}""", ReportOutcome.Unreachable)]
    [InlineData(HttpStatusCode.BadRequest, "", ReportOutcome.Refused)]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, "", ReportOutcome.Refused)]
    [InlineData(HttpStatusCode.TooManyRequests, "", ReportOutcome.TooMany)]
    [InlineData(HttpStatusCode.Unauthorized, "", ReportOutcome.Refused)]
    [InlineData(HttpStatusCode.Forbidden, "Just a moment...", ReportOutcome.Refused)]
    [InlineData(HttpStatusCode.NotFound, "", ReportOutcome.Refused)]
    [InlineData(HttpStatusCode.BadGateway, "", ReportOutcome.Unreachable)]
    public async Task EachAnswer_HasItsResult(HttpStatusCode status, string body, object expected)
        => Assert.Equal(expected, (object)(await Send(Answers(status, body))).Outcome);

    [Fact]
    public void TooManyReports_SaysHowLongToWait()
    {
        var now = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);

        TimeSpan? WaitFor(RetryConditionHeaderValue? header) => ReportSender.Read(HttpStatusCode.TooManyRequests, "", header, now).RetryAfter;

        Assert.Equal(TimeSpan.FromMinutes(5), WaitFor(new RetryConditionHeaderValue(TimeSpan.FromMinutes(5))));
        Assert.Equal(TimeSpan.FromMinutes(2), WaitFor(new RetryConditionHeaderValue(now.AddMinutes(2))));
        Assert.Null(WaitFor(new RetryConditionHeaderValue(now.AddMinutes(-2))));
        Assert.Null(WaitFor(null));
    }

    [Fact]
    public async Task NoConnection_IsAResult()
        => Assert.Equal(ReportOutcome.Unreachable, (await Send(new Server((_, _) => throw new HttpRequestException("no host")))).Outcome);

    [Fact]
    public async Task ASendWithNoAnswer_EndsAtTheTimeLimit()
    {
        var server = new Server(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);

            return new HttpResponseMessage();
        });

        Assert.Equal(ReportOutcome.Unreachable, (await Send(server, TimeSpan.FromMilliseconds(50)).WaitAsync(TimeSpan.FromSeconds(20))).Outcome);
    }

    [Fact]
    public async Task ALongAnswer_IsNotRead()
        => Assert.Equal(ReportOutcome.Unreachable, (await Send(Answers(HttpStatusCode.Created, new string(' ', 100_000) + """{"reference":"R-1"}"""))).Outcome);

    [Fact]
    public void ATestClient_NeverTakesTheRealAddress()
    {
        Assert.Equal("BRIGID_REPORT_URL", ReportSender.URL_VARIABLE);
        Assert.Equal(GlobalSettings.ReportUrl, ReportSender.AddressFor(false, "http://127.0.0.1:9/")!.AbsoluteUri);
        Assert.Equal("http://127.0.0.1:9/", ReportSender.AddressFor(true, "http://127.0.0.1:9/")!.AbsoluteUri);
        Assert.Null(ReportSender.AddressFor(true, null));
        Assert.Null(ReportSender.AddressFor(true, "file:///x"));
    }

    [Fact]
    public async Task WithNoAddress_NothingGoes()
    {
        var server = Answers(HttpStatusCode.Created, """{"reference":"R-1"}""");
        using var sender = new ReportSender(null, server, TimeSpan.FromSeconds(10));

        Assert.Equal(ReportOutcome.Unreachable, (await sender.Send(new Report(Guid.NewGuid(), Draft))).Outcome);
        Assert.Null(server.Request);
    }
}
