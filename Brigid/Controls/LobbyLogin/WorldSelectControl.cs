#region
using Brigid.Definitions;
using Brigid.Extensions;
using DALib.Networking.Packets.Server;
#endregion

namespace Brigid.Controls.LobbyLogin;

/// <summary>
///     The list of the worlds of the lobby's server table (0x56), titled "Worlds" (BRIG-217). It replaces the legacy prefab
///     list (<c>_nsvr</c>). The lobby shows it when the server table lists more than one world. Each row has the world's name
///     and its description; the first world is selected. A click on a row, or Enter, picks the world at once, as on retail,
///     and raises <see cref="OnWorldSelected" />. Cancel or Escape raises <see cref="Cancelled" />: the lobby cannot go on
///     with no world, so it closes the connection.
/// </summary>
public sealed class WorldSelectControl : ServerListModal
{
    private IReadOnlyList<ServerEntry> Worlds = [];

    /// <summary>Raised with the id of the world that the player picks.</summary>
    public event WorldSelectedHandler? OnWorldSelected;

    /// <summary>Raised when the player closes the list with no world: Cancel or Escape.</summary>
    public event Action? Cancelled;

    /// <param name="title">The title; the debug list says that it is a test list.</param>
    public WorldSelectControl(string title = "Worlds")
        : base(title, "worlds") { }

    /// <summary>Sets the worlds, fits the height to them, and selects the first.</summary>
    public void SetWorlds(IList<ServerEntry> entries)
    {
        Worlds = entries.ToList();

        SetRows(
            Worlds.Select(world => world.SplitNameDescription())
                  .Select(pair => new Row(pair.Name, pair.Description, false))
                  .ToList(),
            0);
    }

    protected override void OnRowClicked(int index) => Pick(index);

    /// <summary>
    ///     Picks the world at <paramref name="index" />: hides the list and raises <see cref="OnWorldSelected" />. A hidden
    ///     list picks nothing, so a click that ends after Enter picked a world does not pick a second one.
    /// </summary>
    internal override void Pick(int index)
    {
        if (!Visible || !IsRow(index))
            return;

        Hide();
        OnWorldSelected?.Invoke(Worlds[index].Id);
    }

    //a close by the player is a cancel; a hide by the screen is quiet
    protected override void CloseByPlayer()
    {
        if (!Visible)
            return;

        Hide();
        Cancelled?.Invoke();
    }
}
