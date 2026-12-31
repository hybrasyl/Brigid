#region
using Brigid.Controls.Components;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Systems;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     Raised when the user accepts a server certificate.
/// </summary>
/// <param name="server">The server identity being trusted.</param>
/// <param name="fingerprint">The SHA-256 fingerprint to pin.</param>
/// <param name="path">How trust was established, which also selects the revocation policy.</param>
public delegate void CertificateTrustedHandler(string server, string fingerprint, CertificateTrustPath path);

/// <summary>
///     The trust-on-first-use prompt: shows what a server presented and asks whether to pin it. Raised
///     when a TLS upgrade refuses a certificate — either one this server has never presented, or one
///     that <em>differs</em> from what it presented before.
/// </summary>
/// <remarks>
///     <para>
///         The two cases are deliberately not one message. An unknown certificate is the ordinary first
///         contact with a self-hosted or development server; a changed one contradicts something the user
///         already approved and is either a rotation or an attack, which cannot be told apart from here.
///         Collapsing them would train the user to click through the one that matters.
///     </para>
///     <para>
///         Accepting pins and closes; the caller retries the connection, because the refusal that raised
///         this prompt already dropped it. The prompt never accepts on the user's behalf and has no
///         default action — declining is the Close button, which is also what Escape does.
///     </para>
/// </remarks>
public sealed class CertificateTrustPromptControl : CenteredModalPanel
{
    private const int PANEL_W = 396;

    //tall enough for three wrapped guidance lines clear of the action bar. At 208 the guidance ran under
    //it, and the wrap count is per-face — a face that inks larger takes a line the panel has to have.
    private const int PANEL_H = 236;
    private const int ROW_H = 14;
    private const int TRUST_W = 64;

    //a SHA-256 fingerprint is 32 colon-separated bytes; half fits a panel-width line comfortably.
    private const int FINGERPRINT_BYTES_PER_LINE = 16;

    private readonly UILabel Headline;
    private readonly UILabel ServerRow;
    private readonly UILabel SubjectRow;
    private readonly UILabel IssuerRow;
    private readonly UILabel ExpiryRow;
    private readonly UILabel FingerprintLabel;
    private readonly UILabel FingerprintLine1;
    private readonly UILabel FingerprintLine2;
    private readonly UILabel Guidance;

    private PendingCertificateTrust? Subject;

    /// <summary>Raised when the user accepts. The host pins and retries.</summary>
    public event CertificateTrustedHandler? OnTrusted;

    /// <summary>Raised when the user declines, so the host can clear the pending decision.</summary>
    public event Action? OnDeclined;

    public CertificateTrustPromptControl()
        : base("Unrecognized Server Certificate", PANEL_W, PANEL_H, useTheme: true)
    {
        //the prompt gates a connection in progress, so nothing behind it takes input while it is open
        IsModal = true;

        var y = ContentTop + 4;

        Headline = AddRow("headline", ref y);
        Headline.WordWrap = true;
        Headline.Height = ROW_H * 2;
        y += ROW_H;

        y += 4;
        ServerRow = AddRow("server", ref y);
        SubjectRow = AddRow("subject", ref y);
        IssuerRow = AddRow("issuer", ref y);
        ExpiryRow = AddRow("expiry", ref y);

        y += 4;
        FingerprintLabel = AddRow("fingerprint", ref y);
        FingerprintLabel.Text = "SHA-256 fingerprint:";
        FingerprintLine1 = AddRow("fingerprint_line_1", ref y);
        FingerprintLine2 = AddRow("fingerprint_line_2", ref y);

        y += 4;
        Guidance = AddRow("guidance", ref y);
        Guidance.WordWrap = true;
        Guidance.Height = ROW_H * 3;

        AddBottomBarButton("Trust", TRUST_W, AcceptTrust);

        OnClose += Decline;
    }

    //a row with no colour is plain text, in the theme's text colour; a colour passed here carries meaning
    private UILabel AddRow(string name, ref int y, Color? color = null)
    {
        var content = ContentBounds;

        var label = new UILabel
        {
            Name = name,
            X = content.X,
            Y = y,
            Width = content.Width,
            Height = ROW_H,
            IsHitTestVisible = false,
            ShrinkToFit = false
        };

        if (color is { } literal)
            label.ForegroundColor = literal;
        else
            label.SetForegroundRole(ThemeRoles.Text);

        AddChild(label);
        y += ROW_H;

        return label;
    }

    /// <summary>Shows the prompt for <paramref name="pending" />.</summary>
    public void Show(PendingCertificateTrust pending)
    {
        ArgumentNullException.ThrowIfNull(pending);

        Subject = pending;

        SetTitle(pending.IsPinMismatch ? "Server Certificate Changed" : "Unrecognized Server Certificate");

        Headline.Text = pending.IsPinMismatch
            ? "This server is presenting a DIFFERENT certificate from the one you previously trusted."
            : "Brigid does not recognize this server's certificate.";

        //a changed certificate is a warning, so its colour is literal
        if (pending.IsPinMismatch)
            Headline.ForegroundColor = DialogPalette.RequirementUnmet;
        else
            Headline.SetForegroundRole(ThemeRoles.TextTitle);

        ServerRow.Text = $"Server:  {pending.Server}";
        SubjectRow.Text = $"Subject: {pending.Subject}";
        IssuerRow.Text = $"Issuer:  {pending.Issuer}";

        ExpiryRow.Text = pending.NotAfter == DateTime.MinValue
            ? "Expires: unknown"
            : $"Expires: {pending.NotAfter:yyyy-MM-dd}";

        var (first, second) = SplitFingerprint(pending.Fingerprint);
        FingerprintLine1.Text = first;
        FingerprintLine2.Text = second;

        Guidance.Text = pending.IsPinMismatch
            ? "Only continue if you know the server's certificate was replaced. Otherwise the connection may be intercepted."
            : "Trust this only if the fingerprint matches the one published by the server's operator.";

        if (pending.IsPinMismatch)
            Guidance.ForegroundColor = DialogPalette.RequirementUnmet;
        else
            Guidance.SetForegroundRole(ThemeRoles.Text);

        base.Show();
    }

    /// <summary>
    ///     Splits a colon-separated fingerprint across two lines. Returned as a pair rather than wrapped by
    ///     the label so the break always lands on a byte boundary — a fingerprint broken mid-byte is one a
    ///     user cannot compare against a published value.
    /// </summary>
    internal static (string First, string Second) SplitFingerprint(string fingerprint)
    {
        var bytes = (fingerprint ?? string.Empty).Split(':');

        if (bytes.Length <= FINGERPRINT_BYTES_PER_LINE)
            return (string.Join(':', bytes), string.Empty);

        return (
            string.Join(':', bytes[..FINGERPRINT_BYTES_PER_LINE]),
            string.Join(':', bytes[FINGERPRINT_BYTES_PER_LINE..]));
    }

    private void AcceptTrust()
    {
        if (Subject is not { } pending)
            return;

        //a mismatch on a certificate the platform itself accepts is still a public-CA endpoint; recording
        //it as trust-on-first-use would silently drop revocation checking from it.
        var path = pending.PlatformValidated
            ? CertificateTrustPath.PublicCa
            : CertificateTrustPath.TrustOnFirstUse;

        Subject = null;
        Hide();
        OnTrusted?.Invoke(pending.Server, pending.Fingerprint, path);
    }

    private void Decline()
    {
        if (Subject is null)
            return;

        Subject = null;
        OnDeclined?.Invoke();
    }
}
