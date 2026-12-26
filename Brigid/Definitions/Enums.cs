namespace Brigid.Definitions;

public enum HorizontalAlignment
{
    Left,
    Center,
    Right
}

public enum VerticalAlignment
{
    Center,
    Top,
    Bottom
}

public enum ShadowStyle
{
    None,
    BottomLeft,
    BottomRight,
    BothSides,

    //full dark outline (8-way) behind the glyphs — for text over busy/variable backgrounds (e.g. the world map)
    Outline
}

public enum PopupStyle
{
    Scroll,
    NonScroll,
    Wooden
}

/// <summary>
///     Why a <see cref="Screens.LobbyLoginScreen" /> starts. It decides whether the screen connects to the lobby.
/// </summary>
public enum LobbyStart
{
    /// <summary>The first start, or a start that needs a new connection: the screen connects to the lobby.</summary>
    Fresh,

    /// <summary>
    ///     A logout from the world. The redirect leaves the client on the login server, so the screen shows the login
    ///     form; with no connection it connects to the lobby.
    /// </summary>
    ReturningFromWorld,

    /// <summary>
    ///     A lobby that is made again while it was ready, on the same server: after a theme change (BRIG-218). The screen
    ///     keeps the connection, and the menu is ready at once; with no connection it connects to the lobby.
    /// </summary>
    KeepConnection,

    /// <summary>
    ///     A lobby that is made again with no connection: after a theme change while the lobby is offline (BRIG-218). The
    ///     screen shows the offline alert and does not connect, so a player who left the lobby offline stays offline.
    /// </summary>
    Offline
}

/// <summary>The layouts of the HUD (BRIG-156 D-E9). The settings file keeps the name of a value.</summary>
public enum HudLayout
{
    /// <summary>The new HUD: the one layout on a server other than retail.</summary>
    New,

    /// <summary>The retail HUD of the regular size, on a retail server only.</summary>
    Regular,

    /// <summary>The retail HUD with the larger world and the bottom strip of one row, on a retail server only.</summary>
    Mini
}

/// <summary>
///     The tab of a tab key: the tab that a retail layout shows, or what the key does on New.
/// </summary>
public enum HudTab
{
    Inventory,
    Skills,
    Spells,
    SkillsAlt,
    SpellsAlt,
    Chat,
    Stats,
    ExtendedStats,
    Tools,
    MessageHistory
}

/// <summary>
///     The current animation state of a world entity.
/// </summary>
public enum EntityAnimState : byte
{
    Idle,
    Walking,
    BodyAnim
}

/// <summary>
///     The available tabs in the status book.
/// </summary>
public enum StatusBookTab
{
    Equipment,
    Legend,
    Skills,
    Events,
    Album,
    Family
}

/// <summary>
///     Determines which icon variant to display for an ability in the metadata tab.
/// </summary>
public enum AbilityIconState
{
    /// <summary>
    ///     Player already knows this ability — use the standard icon (001 variant).
    /// </summary>
    Known,

    /// <summary>
    ///     Player meets all requirements to learn this ability — use the learnable icon (002 variant).
    /// </summary>
    Learnable,

    /// <summary>
    ///     Player does not meet the requirements — use the locked icon (003 variant).
    /// </summary>
    Locked
}

/// <summary>
///     Determines the display state of an event entry in the events metadata tab.
/// </summary>
public enum EventState
{
    /// <summary>
    ///     Player does not meet circle, class, or prerequisite requirements — gray text.
    /// </summary>
    Unavailable,

    /// <summary>
    ///     Player meets all requirements and can complete this event — blue text.
    /// </summary>
    Available,

    /// <summary>
    ///     Player has a legend mark matching this event's ID — green text.
    /// </summary>
    Completed
}

/// <summary>
///     Scrollbar orientation.
/// </summary>
public enum ScrollOrientation
{
    Vertical,
    Horizontal
}