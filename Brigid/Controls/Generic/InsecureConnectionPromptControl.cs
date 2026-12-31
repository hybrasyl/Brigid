#region
using Brigid.Controls.Components;
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     The downgrade warning: raised when a server that has completed a TLS session before connects
///     without upgrading. Asks whether to continue in plaintext or disconnect.
/// </summary>
/// <remarks>
///     <para>
///         The capability marker that triggers an upgrade rides in plaintext on first contact, so an
///         attacker in the network path can strip it and leave a client that never attempts TLS,
///         observes nothing unusual, and sends a password in the clear. Neither end can detect this
///         from inside TLS, because TLS never happened. The only mitigation is memory the client
///         holds — this prompt is that memory being spent.
///     </para>
///     <para>
///         It blocks rather than informing, because the whole value is in arriving <em>before</em> the
///         credential flow: a banner the user reads while typing a password has already lost. Escape
///         and the Disconnect button are the same action, so the safe outcome is also the reflexive
///         one — continuing takes a deliberate click on a button that is not the default.
///     </para>
/// </remarks>
public sealed class InsecureConnectionPromptControl : CenteredModalPanel
{
    private const int PANEL_W = 396;

    //sized so the wrapped body and guidance clear the action bar with a line to spare: the wrap count is
    //per-face, and the sibling trust prompt shipped a face-dependent line under the bar.
    private const int PANEL_H = 208;
    private const int ROW_H = 14;
    private const int CONTINUE_W = 72;
    private const int DISCONNECT_W = 80;

    private readonly UILabel Headline;
    private readonly UILabel ServerRow;
    private readonly UILabel Explanation;
    private readonly UILabel Guidance;

    private string? Server;

    /// <summary>Raised when the user accepts the plaintext connection and continues.</summary>
    public event Action<string>? OnContinued;

    /// <summary>Raised when the user refuses — the Disconnect button, the close box, or Escape.</summary>
    public event Action<string>? OnRefused;

    public InsecureConnectionPromptControl()
        : base("Connection Is Not Encrypted", PANEL_W, PANEL_H, useTheme: true)
    {
        //the prompt gates a connection in progress, so nothing behind it takes input while it is open
        IsModal = true;

        var y = ContentTop + 4;

        Headline = AddRow("headline", ref y, DialogPalette.RequirementUnmet);
        Headline.WordWrap = true;
        Headline.Height = ROW_H * 2;

        Headline.Text = "This server has used an encrypted connection before, but is not offering one now.";
        y += ROW_H;

        y += 4;
        ServerRow = AddRow("server", ref y);

        y += 4;
        Explanation = AddRow("explanation", ref y);
        Explanation.WordWrap = true;
        Explanation.Height = ROW_H * 4;

        Explanation.Text =
            "Your password and everything you say would travel in the clear. This can mean the server turned "
            + "encryption off, or that something on the network is stripping it out.";

        y += ROW_H * 3;

        y += 4;
        Guidance = AddRow("guidance", ref y, DialogPalette.RequirementUnmet);
        Guidance.WordWrap = true;
        Guidance.Height = ROW_H * 3;
        Guidance.Text = "Continue only if you know encryption was turned off deliberately.";

        //the close box is the refusal, so it says what it does. Escape reaches the same handler.
        CloseButton.SetText("Disconnect");
        CloseButton.SetBounds(new Rectangle(CloseButton.X, CloseButton.Y, DISCONNECT_W, CloseButton.Height));
        RelayoutBottomBar();

        AddBottomBarButton("Continue", CONTINUE_W, AcceptRisk);

        OnClose += Refuse;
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

    /// <summary>Shows the warning for <paramref name="server" />.</summary>
    public void Show(string server)
    {
        ArgumentException.ThrowIfNullOrEmpty(server);

        Server = server;
        ServerRow.Text = $"Server:  {server}";

        base.Show();
    }

    private void AcceptRisk()
    {
        if (Server is not { } server)
            return;

        Server = null;
        Hide();
        OnContinued?.Invoke(server);
    }

    private void Refuse()
    {
        if (Server is not { } server)
            return;

        Server = null;
        OnRefused?.Invoke(server);
    }
}
