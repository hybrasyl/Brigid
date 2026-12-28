#region
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Brigid.Data.Utilities;
#endregion

namespace Brigid.Systems.Reports;

internal enum ReportKind
{
    Bug,
    Feedback
}

/// <summary>What the player wrote in the Report window. <paramref name="Details" /> is the report block.</summary>
internal sealed record ReportDraft(
    ReportKind Kind,
    string Title,
    string Text,
    string Details,
    string Contact)
{
    /// <summary>True when the report has the two texts that the server needs.</summary>
    public bool IsComplete => HasText(Title) && HasText(Text);

    //false for a text that Report.Clean makes empty
    private static bool HasText(string text) => text.Any(c => !char.IsControl(c) && !char.IsWhiteSpace(c));
}

/// <summary>
///     One report in the form of <c>POST /v1/reports</c>: each text in its limit, with no control character but a tab and
///     a new line. The server counts a text in characters and the details in bytes of UTF-8.
/// </summary>
internal sealed record Report
{
    internal const int TITLE_MAX = 120;
    internal const int TEXT_MAX = 4000;
    internal const int CONTACT_MAX = 100;
    internal const int BODY_MAX_BYTES = 64 * 1024;

    //the relaxed encoder writes a letter that is not ASCII as it is, not in six bytes. The body goes in no HTML.
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public Guid Id { get; }
    public string App => "brigid";
    public string Kind { get; }
    public string Title { get; }
    public string Text { get; }
    public string? Details { get; private init; }
    public string? Contact { get; }

    public Report(Guid id, ReportDraft draft)
    {
        Id = id;
        Kind = draft.Kind == ReportKind.Bug ? "bug" : "feedback";
        Title = TextCut.To(OneLine(draft.Title), TITLE_MAX);
        Text = TextCut.To(Clean(draft.Text), TEXT_MAX);
        Details = NullIfEmpty(ReportBlock.Fit(Clean(draft.Details), ReportBlock.MAX_BYTES));
        Contact = NullIfEmpty(TextCut.To(OneLine(draft.Contact), CONTACT_MAX));
    }

    /// <summary>
    ///     True when all of the details of <paramref name="draft" /> go to the server. The field counts characters, so a
    ///     block of another script or with many quotes can be too long.
    /// </summary>
    public static bool Fits(ReportDraft draft)
    {
        var details = Clean(draft.Details);

        return (Encoding.UTF8.GetByteCount(details) <= ReportBlock.MAX_BYTES)
               && (JsonSerializer.SerializeToUtf8Bytes(new Report(Guid.Empty, draft), Options).Length <= BODY_MAX_BYTES);
    }

    /// <summary>
    ///     The body of the request, in <see cref="BODY_MAX_BYTES" />. JSON writes a quote in two bytes and an emoji in
    ///     twelve, so details in their own limit can still be too long here; they lose their oldest log lines then.
    /// </summary>
    public byte[] ToJson()
    {
        var report = this;
        var json = JsonSerializer.SerializeToUtf8Bytes(report, Options);

        while ((json.Length > BODY_MAX_BYTES) && report.Details is { } details)
        {
            var room = Encoding.UTF8.GetByteCount(details) - (json.Length - BODY_MAX_BYTES);
            report = report with { Details = room > 0 ? NullIfEmpty(ReportBlock.Fit(details, room)) : null };
            json = JsonSerializer.SerializeToUtf8Bytes(report, Options);
        }

        return json;
    }

    private static string? NullIfEmpty(string text) => text.Length == 0 ? null : text;

    private static string OneLine(string text) => Clean(text).Replace('\n', ' ').Replace('\t', ' ');

    internal static string Clean(string text)
    {
        var clean = new StringBuilder(text.Length);

        foreach (var c in text.ReplaceLineEndings("\n"))
            if (!char.IsControl(c) || c is '\n' or '\t')
                clean.Append(c);

        return clean.ToString().Trim();
    }
}
