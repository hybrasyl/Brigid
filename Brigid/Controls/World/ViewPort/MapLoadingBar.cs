#region
using Brigid.Controls.Generic;
#endregion

namespace Brigid.Controls.World.ViewPort;

/// <summary>
///     The map loading window, shown while a map loads and across the reconnect of a world transfer (BRIG-217). It is a
///     <see cref="FramePanel" /> with a "Loading map..." title and a <see cref="ProgressBarControl" />, at the size of the
///     legacy <c>_nloadm</c> panel. It reads no legacy art. A themed window draws the <see cref="ThemeRoles.FramePanel" />,
///     <see cref="ThemeRoles.ProgressTrack" /> and <see cref="ThemeRoles.ProgressFill" /> parts.
/// </summary>
public sealed class MapLoadingBar : FramePanel
{
    //the size of the legacy _nloadm panel
    private const int PANEL_W = 310;
    private const int PANEL_H = 87;

    //the 23 px margin is the legacy margin of the bar, which clears a themed border
    internal const int MARGIN = 23;

    //the bar is at the y of the legacy _nloadm bar, and the title is above it. the 16 px display line is about 21 px
    //high, so the title box is 24 px and goes into the margin; the empty top of the line is in the margin, not the ink
    private const int BAR_Y = 44;
    private const int BAR_H = 10;
    private const int GAP = 2;
    private const int TITLE_SIZE = 16;
    private const int TITLE_H = 24;
    private const int TITLE_Y = BAR_Y - GAP - TITLE_H;

    //cosmetic fill pacing. the visible wait during a world transfer is the network reconnect, which has no
    //real per-unit progress, so the bar eases asymptotically toward a sub-full cap to convey "working". the
    //real tile preload (SetProgress) snaps it to 100% and hides it the moment the destination map arrives.
    private const float CosmeticCap = 0.9f;
    private const float CosmeticTauMs = 1500f;

    private bool CosmeticActive;
    private float CosmeticElapsedMs;

    /// <summary>The bar of the window.</summary>
    internal ProgressBarControl Bar { get; }

    public MapLoadingBar()
    {
        Name = "map_loading";
        UseTheme = true;
        Visible = false;
        Width = PANEL_W;
        Height = PANEL_H;

        AddChild(
            new DisplayTitle
            {
                Name = "title",
                Text = "Loading map...",
                Size = TITLE_SIZE,
                X = MARGIN,
                Y = TITLE_Y,
                Width = PANEL_W - 2 * MARGIN,
                Height = TITLE_H
            });

        Bar = new ProgressBarControl(PANEL_W - 2 * MARGIN, BAR_H)
        {
            Name = "bar",
            X = MARGIN,
            Y = BAR_Y
        };

        AddChild(Bar);
    }

    /// <summary>Sets the fill of the bar, clamped to 0 to 1.</summary>
    public void SetProgress(float progress) => Bar.SetFill(progress);

    /// <summary>
    ///     Advances the cosmetic fill while the screen is visible. No-op during single-tick in-world map
    ///     changes (shown and hidden within one frame); only spans frames during a network transfer.
    /// </summary>
    public void Tick(float elapsedMs)
    {
        if (!Visible || !CosmeticActive)
            return;

        CosmeticElapsedMs += elapsedMs;
        SetProgress(CosmeticCap * (1f - MathF.Exp(-CosmeticElapsedMs / CosmeticTauMs)));
    }

    public void Show(float initialProgress = 0f)
    {
        CosmeticActive = true;
        CosmeticElapsedMs = 0f;
        SetProgress(initialProgress);
        Visible = true;
    }

    public void Hide() => Visible = false;
}
