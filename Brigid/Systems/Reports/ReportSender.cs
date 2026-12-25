#region
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using Brigid.Data;
using Brigid.Networking;
using Brigid.Utilities;
#endregion

namespace Brigid.Systems.Reports;

/// <summary>
///     Sends a report to our own server, where only the team reads it (BRIG-229, HTOO-720). A send has a time limit, and
///     it gives a result for each failure, never an exception. The client keeps one sender until it ends, because the dispose
///     cancels a send that waits.
/// </summary>
internal sealed class ReportSender : IDisposable
{
    internal const string URL_VARIABLE = "BRIGID_REPORT_URL";
    private const int REFERENCE_MAX = 32;

    //the answer is a short JSON object; a longer one is not from the report server
    private const int ANSWER_MAX_BYTES = 64 * 1024;

    internal static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(15);

    private readonly Uri? Address;
    private readonly HttpClient Http;

    public ReportSender()
        : this(AddressFor(AppPaths.IsAppRootOverridden, Environment.GetEnvironmentVariable(URL_VARIABLE)), new HttpClientHandler(), TimeLimit) { }

    internal ReportSender(Uri? address, HttpMessageHandler handler, TimeSpan timeLimit)
    {
        Address = address;

        Http = new HttpClient(handler)
        {
            Timeout = timeLimit,
            MaxResponseContentBufferSize = ANSWER_MAX_BYTES
        };

        Http.DefaultRequestHeaders.UserAgent.TryParseAdd($"Brigid/{VersionInfo.Display}");
        Http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    /// <summary>
    ///     The address of the report server. A test client (<c>BRIGID_APP_ROOT</c>) takes only the address of its test, or
    ///     none, so a test never sends to the real server; the client of a player does not read the variable.
    /// </summary>
    internal static Uri? AddressFor(bool isTestClient, string? testUrl)
        => !isTestClient ? new Uri(GlobalSettings.ReportUrl)
            : Browser.TryGetWebUri(testUrl, out var uri) ? uri
            : null;

    public void Dispose() => Http.Dispose();

    /// <summary>Sends <paramref name="report" /> on another thread, because the look-up of a proxy or a name can block.</summary>
    public Task<ReportResult> Send(Report report) => Task.Run(() => SendAsync(report));

    private async Task<ReportResult> SendAsync(Report report)
    {
        if (Address is null)
        {
            NoticeDebugLog.Write($"[report] a test client with no {URL_VARIABLE} sends no report");

            return new ReportResult(ReportOutcome.Unreachable);
        }

        try
        {
            using var content = new ByteArrayContent(report.ToJson());
            content.Headers.ContentType = new MediaTypeHeaderValue("application/json", "utf-8");

            using var answer = await Http.PostAsync(Address, content).ConfigureAwait(false);
            var body = await answer.Content.ReadAsStringAsync().ConfigureAwait(false);
            var result = Read(answer.StatusCode, body, answer.Headers.RetryAfter, DateTimeOffset.UtcNow);

            NoticeDebugLog.Write($"[report] the server answered {(int)answer.StatusCode}: {result.Outcome}");

            return result;
        } catch (Exception ex)
        {
            //the player still has the text, and a second send is safe, so each failure is one result
            NoticeDebugLog.Write($"[report] the send failed: {ex.GetType().Name}: {ex.Message}");

            return new ReportResult(ReportOutcome.Unreachable);
        }
    }

    /// <summary>
    ///     Reads an answer. A success with no reference is not from the report server (the sign-in page of a public network
    ///     answers 200), so it does not count as stored.
    /// </summary>
    internal static ReportResult Read(HttpStatusCode status, string body, RetryConditionHeaderValue? retryAfter, DateTimeOffset now)
        => status switch
        {
            HttpStatusCode.OK or HttpStatusCode.Created when ReferenceOf(body) is { } reference => new ReportResult(ReportOutcome.Stored, reference),
            HttpStatusCode.TooManyRequests => new ReportResult(ReportOutcome.TooMany, RetryAfter: WaitOf(retryAfter, now)),
            HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound
                or HttpStatusCode.RequestEntityTooLarge => new ReportResult(ReportOutcome.Refused),
            _ => new ReportResult(ReportOutcome.Unreachable)
        };

    private static string? ReferenceOf(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);

            if ((document.RootElement.ValueKind != JsonValueKind.Object)
                || !document.RootElement.TryGetProperty("reference", out var element)
                || (element.ValueKind != JsonValueKind.String))
                return null;

            //the client shows the reference, so it is short and plain
            return element.GetString() is { Length: > 0 and <= REFERENCE_MAX } reference
                   && reference.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')
                ? reference
                : null;
        } catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private static TimeSpan? WaitOf(RetryConditionHeaderValue? retryAfter, DateTimeOffset now)
        => (retryAfter?.Delta ?? (retryAfter?.Date - now)) is { } wait && (wait > TimeSpan.Zero) ? wait : null;
}
