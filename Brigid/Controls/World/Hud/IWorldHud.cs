#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Panel;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud;

/// <summary>
///     The members of the HUD that the world screen uses. <c>MainHudControl</c> is the HUD that shows; the two classic HUDs
///     never show, and hold the panels that it forwards to until BRIG-156 phase 7, which removes this interface.
/// </summary>
public interface IWorldHud
{
    HudTab ActiveTab { get; }

    //buttons — nullable since some may not exist in a given prefab
    UIButton? BulletinButton { get; }
    UIButton? ChangeLayoutButton { get; }
    UIButton? CharScreenshotButton { get; }
    ChatPanel ChatDisplay { get; }
    SystemMessagePanel MessageHistory { get; }
    ChatInputControl ChatInput { get; }
    UIButton? EmoteButton { get; }
    StatusIcon? EmoteStatusIcon { get; }
    UIButton? ExpandButton { get; }
    ExtendedStatsPanel ExtendedStatsPanel { get; }
    UIButton? GroupButton { get; }
    UIButton? GroupIndicator { get; }
    UIButton? HelpButton { get; }
    InventoryPanel Inventory { get; }
    Rectangle InventoryBounds { get; }
    UIButton?[] InventoryTabButtons { get; }
    bool IsOrangeBarDragging { get; }
    UIButton? LegendButton { get; }
    MailButton? MailButton { get; }
    UIButton? OptionButton { get; }
    string PlayerName { get; }
    UIButton? ScreenshotButton { get; }
    UIButton? SettingsButton { get; }
    SkillBookPanel SkillBook { get; }
    SkillBookPanel SkillBookAlt { get; }
    SpellBookPanel SpellBook { get; }
    SpellBookPanel SpellBookAlt { get; }
    StatsPanel StatsPanel { get; }
    ToolsPanel Tools { get; }
    /// <summary>The click region over the server-name box, which opens the connection details.</summary>
    UIButton? ServerBoxButton { get; }

    UIButton? TownMapButton { get; }
    UIButton? UsersButton { get; }
    Rectangle ViewportBounds { get; }
    void SetCoords(int x, int y);
    void SetDescription(string? text);

    /// <summary>Shows, changes or removes one effect on the effect bar (<see cref="EffectColor.None" /> removes it).</summary>
    void SetEffect(ushort icon, EffectColor color);

    void SetGroupOpen(bool groupOpen);
    void SetPlayerName(string name);
    void SetServerName(string name);

    /// <summary>
    ///     Shows or hides the padlock at the right edge of the server-name box. Present only while the
    ///     world connection is carried over TLS; absent is the ordinary retail case and says nothing.
    /// </summary>
    void SetTransportSecure(bool secure);

    void SetWeight(int current, int max);
    void SetZoneName(string zone);
    void ShowPersistentMessage(string text);
    void ShowTab(HudTab tab);
    void ToggleExpand();

    /// <summary>
    ///     Collapses any panel currently in expanded mode back to its normal size. Returns <c>true</c> if anything was
    ///     collapsed, <c>false</c> if nothing was expanded.
    /// </summary>
    bool CollapseExpanded();

    /// <summary>
    ///     Shared activation logic for HUD tab hotkeys (A/S/D/F/G/H) and the matching tab buttons. Mirrors the keyboard
    ///     handler exactly: applies shift modifiers (alt panels, expand inventory, message history, extended stats) and
    ///     the click-while-active behavior gated on <c>UseShiftKeyForAltPanels</c>.
    /// </summary>
    void HandleTabActivation(HudTab tab, bool shift);

    /// <summary>
    ///     Fired when the inventory tab button is clicked while already on the inventory tab.
    /// </summary>
    event ClickedHandler? InventoryReactivated;
}