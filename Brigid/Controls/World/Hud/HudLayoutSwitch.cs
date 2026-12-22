namespace Brigid.Controls.World.Hud;

/// <summary>The three HUDs while the new HUD is built (BRIG-127).</summary>
internal enum HudLayout
{
    Classic,
    Large,
    Main
}

/// <summary>
///     Which HUD shows (BRIG-127 D42, BRIG-156 D-E9). On a retail server the world starts on the classic HUD, / swaps the
///     classic and the large HUD, and Shift+/ changes to the new HUD and back to the HUD that showed before it. On every
///     other server only the new HUD shows: the world starts on it, and the switch gives no other HUD. While the new HUD
///     shows, / hides it (Q1, <see cref="SlashHides" />), so <see cref="Swap" /> changes nothing. BRIG-156 E3 puts the
///     retail layouts in place of the classic and the large HUD.
/// </summary>
internal sealed class HudLayoutSwitch(bool retail)
{
    //the HUD that the main HUD goes back to
    private HudLayout Previous = HudLayout.Classic;

    public HudLayout Active { get; private set; } = retail ? HudLayout.Classic : HudLayout.Main;

    /// <summary>True when / hides the HUD that shows, and does not swap the HUDs (Q1).</summary>
    public bool SlashHides => Active == HudLayout.Main;

    /// <summary>Swaps the classic and the large HUD. Returns false, and changes nothing, while the main HUD shows.</summary>
    public bool Swap()
    {
        if (Active == HudLayout.Main)
            return false;

        Active = Active == HudLayout.Classic ? HudLayout.Large : HudLayout.Classic;

        return true;
    }

    /// <summary>
    ///     Changes to the main HUD, or from it to the HUD that showed before. Returns false, and changes nothing, off a retail
    ///     server.
    /// </summary>
    public bool ToggleMain()
    {
        if (!retail)
            return false;

        if (Active == HudLayout.Main)
            Active = Previous;
        else
        {
            Previous = Active;
            Active = HudLayout.Main;
        }

        return true;
    }
}
