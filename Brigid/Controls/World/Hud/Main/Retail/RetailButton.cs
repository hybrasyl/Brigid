namespace Brigid.Controls.World.Hud.Main.Retail;

/// <summary>A button of a retail layout (BRIG-156 D-E12). The world screen gives the action of each one but <see cref="Expand" /> (<see cref="RetailHudControl.Bind" />).</summary>
internal enum RetailButton
{
    Legend,
    Map,
    Group,
    Settings,
    Screenshot,
    Help,

    /// <summary>The mark of unread mail, which shows only while a letter is unread.</summary>
    MailMark,

    /// <summary>The group open state, and its change.</summary>
    GroupOpen,
    PauseMenu,
    Boards,
    Community,
    Emotes,

    /// <summary>Expands the tab area, or makes it normal.</summary>
    Expand,

    /// <summary>The next layout.</summary>
    LayoutStep
}
