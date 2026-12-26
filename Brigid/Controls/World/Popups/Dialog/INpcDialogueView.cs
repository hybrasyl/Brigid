namespace Brigid.Controls.World.Popups.Dialog;

/// <summary>
///     The steps of the player that each view of an <see cref="Systems.NpcDialogue" /> has: the Dialogue window of New and
///     the retail dialogue. The world screen sends the replies.
/// </summary>
internal interface INpcDialogueView
{
    event Action? CloseRequested;
    event Action? PreviousRequested;
    event Action? NextRequested;

    /// <summary>The player picked the option of this index, from 0.</summary>
    event Action<int>? OptionPicked;

    event Action<string>? TextSubmitted;

    /// <summary>The ID and the password of a Protected dialogue.</summary>
    event Action<string, string>? ProtectedSubmitted;
}
