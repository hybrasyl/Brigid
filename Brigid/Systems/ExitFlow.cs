namespace Brigid.Systems;

/// <summary>
///     What the world screen must do after an <see cref="ExitFlow.Tick" />.
/// </summary>
public enum ExitStep
{
    /// <summary>Nothing.</summary>
    None,

    /// <summary>The confirmation time ended with no answer: confirm, as OK does.</summary>
    Confirm,

    /// <summary>The grace time ended with no logout, and the player chose Exit Game: close the client.</summary>
    CloseClient,

    /// <summary>
    ///     The grace time ended with no logout, and the player chose Exit to Menu: the server ignored the exit, and the
    ///     player stays in the world. The screen tells the connection to forget the confirm (BRIG-169).
    /// </summary>
    ExitIgnored
}

/// <summary>
///     The timers of the safe quit (<c>0x0B</c>, BRIG-139) and whether the client closes after it. The world screen sends
///     the packets. <see cref="Begin" /> starts the confirmation: the screen sends the exit query and shows the
///     confirmation. OK, or the end of the confirmation time, is <see cref="Confirm" />: the screen sends the exit confirm,
///     and the grace time starts. <see cref="Cancel" /> stops the confirmation. It needs no packet, because the client
///     does not send the confirm. A logout in the grace time is <see cref="CompleteLogout" />.
///     <para>
///         Exit to Menu and Exit Game send the same packets. Exit Game closes the client when the logout completes or
///         the grace time ends. The confirm is sent before the grace time starts, so the client never closes before the
///         server has the exit request. When the grace time ends with no logout, Exit to Menu leaves the player in the
///         world, and the screen tells the connection to forget the confirm (<see cref="ExitStep.ExitIgnored" />).
///     </para>
///     <para>
///         A redirect that connects holds the grace time, for up to <see cref="REDIRECT_WAIT_SECONDS" />: the logout
///         redirect can take longer than the time that is left (a slow TLS upgrade or TCP connect), and its result, a
///         logout or a failed connect, ends the exit. The limit keeps a login server that does not answer from holding
///         the exit for the whole TCP connect timeout.
///     </para>
///     <para>
///         Use it only on the game thread. The screen records a state change of the connection, which comes on the
///         network thread, and acts on it in its update.
///     </para>
/// </summary>
/// <remarks>
///     Some servers close the connection and send no Redirect. Hybrasyl sends the Redirect after 1200 ms, but it removes
///     the player from its world state first. So a disconnect in the grace time is the logout, not a lost connection.
/// </remarks>
public sealed class ExitFlow
{
    /// <summary>The time the confirmation waits for OK or Cancel before it confirms.</summary>
    public const float CONFIRM_SECONDS = 10f;

    /// <summary>
    ///     The time after the confirm in which a disconnect counts as the logout. A redirect that connects holds it, for
    ///     up to <see cref="REDIRECT_WAIT_SECONDS" />.
    /// </summary>
    public const float GRACE_SECONDS = 10f;

    /// <summary>The longest time that a redirect that connects holds the grace time.</summary>
    public const float REDIRECT_WAIT_SECONDS = 10f;

    private float ConfirmSecondsRemaining;
    private float GraceSecondsRemaining;
    private float RedirectWaitRemaining;

    /// <summary>True when the player chose Exit Game: the client closes after the logout.</summary>
    public bool ClosesClient { get; private set; }

    /// <summary>True while the confirmation waits for OK or Cancel.</summary>
    public bool IsConfirming => ConfirmSecondsRemaining > 0f;

    /// <summary>
    ///     True when the confirmation does not confirm by itself: the exit would drop text that the player wrote, so only OK
    ///     confirms it.
    /// </summary>
    public bool WaitsForOk { get; private set; }

    /// <summary>
    ///     The whole seconds before the confirmation confirms by itself, rounded up, for the countdown that the
    ///     confirmation shows. 0 when no confirmation is open.
    /// </summary>
    public int ConfirmSecondsLeft => (int)MathF.Ceiling(MathF.Max(ConfirmSecondsRemaining, 0f));

    /// <summary>True after the confirm, until the logout completes or the grace time ends.</summary>
    public bool IsAwaitingLogout => GraceSecondsRemaining > 0f;

    /// <summary>
    ///     Starts the confirmation, and returns true: the screen sends the exit query. When an exit is already in progress,
    ///     it returns false and the screen sends nothing. The last choice then sets whether the client closes after the
    ///     logout: Exit to Menu after Exit Game goes to the menu.
    /// </summary>
    /// <param name="closeClient">True for Exit Game, false for Exit to Menu.</param>
    /// <param name="waitsForOk">True when the exit would drop text that the player wrote: see <see cref="WaitsForOk" />.</param>
    public bool Begin(bool closeClient, bool waitsForOk = false)
    {
        if (IsConfirming || IsAwaitingLogout)
        {
            ClosesClient = closeClient;
            WaitsForOk |= waitsForOk && IsConfirming;

            return false;
        }

        ClosesClient = closeClient;
        WaitsForOk = waitsForOk;
        ConfirmSecondsRemaining = CONFIRM_SECONDS;

        return true;
    }

    /// <summary>Makes an open confirmation wait for OK: the player started a text that the exit would drop.</summary>
    public void WaitForOk() => WaitsForOk |= IsConfirming;

    /// <summary>Stops the confirmation. The player stays in the world.</summary>
    public void Cancel()
    {
        ConfirmSecondsRemaining = 0f;
        WaitsForOk = false;
        ClosesClient = false;
    }

    /// <summary>Ends the confirmation and starts the grace time. The screen sends the exit confirm.</summary>
    public void Confirm()
    {
        ConfirmSecondsRemaining = 0f;
        WaitsForOk = false;
        GraceSecondsRemaining = GRACE_SECONDS;
        RedirectWaitRemaining = REDIRECT_WAIT_SECONDS;
    }

    /// <summary>
    ///     Saves the player's work, then confirms, and returns true: the screen sends the exit confirm. The save runs at the
    ///     confirm, not at <see cref="Begin" />, so a cancelled exit changes no file. A save that fails stops the exit and
    ///     returns false, so the work is not lost.
    /// </summary>
    public bool Confirm(Func<bool> saveWork)
    {
        if (!saveWork())
        {
            Cancel();

            return false;
        }

        Confirm();

        return true;
    }

    /// <summary>
    ///     Ends the exit, because the logout completed: the server redirected to the login server, or closed the
    ///     connection in the grace time. Returns true when the client must close. A logout that the client did not ask
    ///     for returns false.
    /// </summary>
    public bool CompleteLogout()
    {
        var close = ClosesClient && IsAwaitingLogout;

        ConfirmSecondsRemaining = 0f;
        GraceSecondsRemaining = 0f;
        WaitsForOk = false;
        ClosesClient = false;

        return close;
    }

    /// <summary>
    ///     Advances the timers by <paramref name="seconds" /> and returns what the screen must do. When the confirmation
    ///     time ends, the screen calls <see cref="Confirm" />; a confirmation that <see cref="WaitsForOk" /> does not end.
    ///     While <paramref name="redirecting" />, the grace time does
    ///     not run, for up to <see cref="REDIRECT_WAIT_SECONDS" />.
    /// </summary>
    public ExitStep Tick(float seconds, bool redirecting)
    {
        if (ConfirmSecondsRemaining > 0f)
        {
            if (WaitsForOk)
                return ExitStep.None;

            ConfirmSecondsRemaining -= seconds;

            if (ConfirmSecondsRemaining > 0f)
                return ExitStep.None;

            ConfirmSecondsRemaining = 0f;

            return ExitStep.Confirm;
        }

        if (GraceSecondsRemaining > 0f)
        {
            if (redirecting && (RedirectWaitRemaining > 0f))
            {
                RedirectWaitRemaining -= seconds;

                return ExitStep.None;
            }

            GraceSecondsRemaining -= seconds;

            if (GraceSecondsRemaining > 0f)
                return ExitStep.None;

            if (!ClosesClient)
                return ExitStep.ExitIgnored;

            ClosesClient = false;

            return ExitStep.CloseClient;
        }

        return ExitStep.None;
    }
}
