#region
using Brigid.Controls.Components;
#endregion

namespace Brigid.Controls.World.Popups.Profile;

/// <summary>
///     How an event shows (BRIG-211): the circle line, and the art of each state, the <c>icon.event.*</c> role, else the
///     frame of <c>leicon.epf</c>, read only when the role has no art. The Events page of the status book, its popup and the Events
///     window of the new HUD use it.
/// </summary>
internal static class EventStateArt
{
    private const int MASTER_PAGE = 6;

    /// <summary>The circle line of an entry on <paramref name="page" />, as the status book shows it.</summary>
    public static string CircleText(int page) => page >= MASTER_PAGE ? "master" : $"{page} level range";

    /// <summary>The circle of an entry on <paramref name="page" />: the page, and one Master circle for each page from the first Master page.</summary>
    public static int CircleOf(int page) => Math.Min(page, MASTER_PAGE);

    /// <summary>The name of the circle of <paramref name="page" /> in the header of the Events window.</summary>
    public static string CircleName(int page) => page >= MASTER_PAGE ? "Master" : $"Circle {page}";

    /// <summary>The icon role of a state.</summary>
    public static string IconRole(EventState state)
        => state switch
        {
            EventState.Completed => ThemeRoles.IconEventCompleted,
            EventState.Available => ThemeRoles.IconEventAvailable,
            _                    => ThemeRoles.IconEventUnavailable
        };

    /// <summary>The frame of the legacy art of a state in <c>leicon.epf</c>: completed, available, unavailable.</summary>
    public static int LegacyFrame(EventState state)
        => state switch
        {
            EventState.Completed => 0,
            EventState.Available => 1,
            _                    => 2
        };

    /// <summary>
    ///     Shows <paramref name="state" />: the role art in <paramref name="icon" />, else the legacy frame in
    ///     <paramref name="legacy" />, which is cleared while the art shows.
    /// </summary>
    public static void Show(EventState state, Generic.RoleIcon icon, UIImage? legacy)
    {
        var role = IconRole(state);

        if (IconArt.Has(role))
        {
            icon.Role = role;
            legacy?.Texture = null;

            return;
        }

        icon.Role = null;
        legacy?.Texture = UiRenderer.Instance!.GetEpfTexture("leicon.epf", LegacyFrame(state));
    }
}
