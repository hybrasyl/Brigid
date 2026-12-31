using Brigid.Screens;
using Brigid.Systems;
using Xunit;

namespace Brigid.Tests;

/// <summary>
///     BRIG-139: Exit to Menu and Exit Game share the safe quit. The confirmation confirms by itself after its time, Cancel
///     stops it, and Exit Game closes the client when the logout completes or when the grace time after the confirm ends.
/// </summary>
public sealed class ExitFlowTests
{
    private readonly ExitFlow Flow = new();

    [Fact]
    public void TheConfirmationConfirmsByItselfWhenItsTimeEnds()
    {
        Assert.True(Flow.Begin(false));

        Assert.Equal(ExitStep.None, Flow.Tick(ExitFlow.CONFIRM_SECONDS - 1, redirecting: false));
        Assert.True(Flow.IsConfirming);
        Assert.Equal(ExitStep.Confirm, Flow.Tick(1, redirecting: false));
        Assert.False(Flow.IsConfirming);

        //the screen confirms: it sends the exit confirm, and the grace time starts
        Flow.Confirm();

        Assert.True(Flow.IsAwaitingLogout);
    }

    //an exit dropped a form of the Mail window that was not sent, with no question: that exit waits for OK
    [Fact]
    public void AnExitThatWouldDropAFormWaitsForOk()
    {
        Assert.True(Flow.Begin(false, waitsForOk: true));

        Assert.Equal(ExitStep.None, Flow.Tick(ExitFlow.CONFIRM_SECONDS * 3, redirecting: false));
        Assert.True(Flow.IsConfirming);

        var (title, text) = WorldScreen.ExitConfirmationText(Flow.ClosesClient, Flow.ConfirmSecondsLeft, Flow.WaitsForOk, losesMail: true, losesReport: false);
        Assert.Equal("Log Out", title);
        Assert.Equal("The Mail window has a form that is not sent.\nPress OK to log out, and the form is lost.", text);

        Flow.Confirm();
        Assert.False(Flow.WaitsForOk);
        Assert.True(Flow.IsAwaitingLogout);
    }

    [Theory]
    [InlineData(false, "The Report window has a report that is not sent.\nPress OK to exit, and the report is lost.")]
    [InlineData(true, "A mail and a report are not sent.\nPress OK to exit, and both are lost.")]
    public void TheConfirmationNamesTheReportThatIsLost(bool losesMail, string expected)
        => Assert.Equal(expected, WorldScreen.ExitConfirmationText(true, 10, waitsForOk: true, losesMail, losesReport: true).Text);

    //the text went while the question showed: the player sent it or cleared it, so the question names no send
    [Fact]
    public void TheConfirmationSaysThatNothingIsLost_WhenTheTextIsGone()
        => Assert.Equal(
            "No mail or report is lost now.\nPress OK to exit.",
            WorldScreen.ExitConfirmationText(true, 10, waitsForOk: true, losesMail: false, losesReport: false).Text);

    //a Cancel ends the wait, and the next exit with no form confirms by itself again
    [Fact]
    public void AfterACancelTheNextExitConfirmsByItself()
    {
        Flow.Begin(true, waitsForOk: true);
        Assert.Equal(
            ("Exit Game", "The Mail window has a form that is not sent.\nPress OK to exit, and the form is lost."),
            WorldScreen.ExitConfirmationText(Flow.ClosesClient, Flow.ConfirmSecondsLeft, Flow.WaitsForOk, losesMail: true, losesReport: false));
        Flow.Cancel();
        Assert.False(Flow.WaitsForOk);

        Flow.Begin(false);

        Assert.Equal(
            ("Log Out", $"Logging out in {(int)ExitFlow.CONFIRM_SECONDS} s.\nPress OK to log out now."),
            WorldScreen.ExitConfirmationText(Flow.ClosesClient, Flow.ConfirmSecondsLeft, Flow.WaitsForOk, losesMail: false, losesReport: false));
        Assert.Equal(("Exit Game", "Exiting the game in 3 s.\nPress OK to exit now."), WorldScreen.ExitConfirmationText(true, 3, false, losesMail: false, losesReport: false));
        Assert.Equal(ExitStep.Confirm, Flow.Tick(ExitFlow.CONFIRM_SECONDS, redirecting: false));
    }

    //a cancelled exit saved the note: the save runs at the confirm, and a save that fails stops the exit
    [Fact]
    public void TheWorkSavesAtTheConfirmAndAFailedSaveStopsTheExit()
    {
        var saves = 0;
        Flow.Begin(false);
        Flow.Cancel();
        Assert.Equal(0, saves);

        Flow.Begin(false);
        Assert.False(Flow.Confirm(() => ++saves > 1));
        Assert.Equal(1, saves);
        Assert.False(Flow.IsConfirming);
        Assert.False(Flow.IsAwaitingLogout);

        Flow.Begin(false);
        Assert.True(Flow.Confirm(() => ++saves > 1));
        Assert.True(Flow.IsAwaitingLogout);
    }

    //the player starts a report while the time runs
    [Fact]
    public void ATextThatStartsInTheCountdownStopsIt()
    {
        Flow.WaitForOk();
        Assert.False(Flow.WaitsForOk);

        Flow.Begin(false);
        Flow.Tick(ExitFlow.CONFIRM_SECONDS / 2, redirecting: false);
        Flow.WaitForOk();

        Assert.Equal(ExitStep.None, Flow.Tick(ExitFlow.CONFIRM_SECONDS, redirecting: false));
        Assert.True(Flow.IsConfirming);
    }

    //a second exit while the confirmation is open can make it wait; it never ends a wait
    [Fact]
    public void ASecondExitCanMakeTheConfirmationWait()
    {
        Flow.Begin(false);
        Flow.Begin(true, waitsForOk: true);
        Assert.True(Flow.WaitsForOk);

        Flow.Begin(false);
        Assert.True(Flow.WaitsForOk);
        Assert.Equal(ExitStep.None, Flow.Tick(ExitFlow.CONFIRM_SECONDS, redirecting: false));
    }

    [Fact]
    public void TheCountdownRoundsUpToWholeSeconds()
    {
        Assert.Equal(0, Flow.ConfirmSecondsLeft);

        Flow.Begin(false);

        Assert.Equal((int)ExitFlow.CONFIRM_SECONDS, Flow.ConfirmSecondsLeft);

        Flow.Tick(0.25f, redirecting: false);

        Assert.Equal((int)ExitFlow.CONFIRM_SECONDS, Flow.ConfirmSecondsLeft);

        //0.75 s left
        Flow.Tick(ExitFlow.CONFIRM_SECONDS - 1f, redirecting: false);

        Assert.Equal(1, Flow.ConfirmSecondsLeft);

        Flow.Cancel();

        Assert.Equal(0, Flow.ConfirmSecondsLeft);
    }

    //a long frame ends the confirmation only; the grace time starts with the screen's confirm, not in the same tick
    [Fact]
    public void ALongTickConfirmsAndDoesNotClose()
    {
        Flow.Begin(true);

        Assert.Equal(ExitStep.Confirm, Flow.Tick(ExitFlow.CONFIRM_SECONDS + ExitFlow.GRACE_SECONDS + 5, redirecting: false));
        Assert.Equal(ExitStep.None, Flow.Tick(1, redirecting: false));
        Assert.True(Flow.ClosesClient);
    }

    //the log-out Escape fault: a cancel stops the timer, so no logout comes after it
    [Fact]
    public void CancelStopsTheConfirmation_AndNoLogoutFollows()
    {
        Flow.Begin(true);

        Flow.Cancel();

        Assert.False(Flow.IsConfirming);
        Assert.False(Flow.ClosesClient);
        Assert.Equal(ExitStep.None, Flow.Tick(ExitFlow.CONFIRM_SECONDS + ExitFlow.GRACE_SECONDS, redirecting: false));
        Assert.False(Flow.IsAwaitingLogout);
    }

    [Fact]
    public void ASecondExitToMenuWhileConfirmingSendsNothing()
    {
        Assert.True(Flow.Begin(false));
        Assert.False(Flow.Begin(false));

        Assert.True(Flow.IsConfirming);
        Assert.False(Flow.ClosesClient);
    }

    //the screen then shows the Exit Game confirmation
    [Fact]
    public void ExitGameWhileTheLogOutConfirmationIsOpenChangesItToExitGame()
    {
        Flow.Begin(false);

        Assert.False(Flow.Begin(true));
        Assert.True(Flow.ClosesClient);

        Flow.Confirm();

        Assert.True(Flow.CompleteLogout());
    }

    [Fact]
    public void AfterACancelTheNextBeginStartsAgain()
    {
        Flow.Begin(true);
        Flow.Cancel();

        Assert.True(Flow.Begin(false));
        Assert.False(Flow.ClosesClient);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void TheLogoutClosesTheClientOnlyForExitGame(bool closeClient, bool expectedClose)
    {
        Flow.Begin(closeClient);
        Flow.Confirm();

        Assert.Equal(expectedClose, Flow.CompleteLogout());
        Assert.False(Flow.IsAwaitingLogout);
    }

    [Fact]
    public void ExitGameClosesTheClientWhenTheGraceTimeEndsWithNoLogout()
    {
        Flow.Begin(true);
        Flow.Confirm();

        Assert.Equal(ExitStep.None, Flow.Tick(ExitFlow.GRACE_SECONDS - 1, redirecting: false));
        Assert.Equal(ExitStep.CloseClient, Flow.Tick(1, redirecting: false));
        Assert.Equal(ExitStep.None, Flow.Tick(1, redirecting: false));
    }

    //a slow logout redirect: its result ends the exit, not the grace time
    [Fact]
    public void TheGraceTimeDoesNotRunWhileARedirectConnects()
    {
        Flow.Begin(false);
        Flow.Confirm();

        Assert.Equal(ExitStep.None, Flow.Tick(ExitFlow.REDIRECT_WAIT_SECONDS - 1, redirecting: true));
        Assert.True(Flow.IsAwaitingLogout);

        //the held seconds did not count: the whole grace time is still left after the redirect (BRIG-181)
        Assert.Equal(ExitStep.None, Flow.Tick(ExitFlow.GRACE_SECONDS - 1, redirecting: false));
        Assert.Equal(ExitStep.ExitIgnored, Flow.Tick(1, redirecting: false));
    }

    //a login server that does not answer the connect cannot hold the exit for the whole TCP connect timeout
    [Fact]
    public void ARedirectHoldsTheGraceTimeForUpToItsWait()
    {
        Flow.Begin(true);
        Flow.Confirm();

        Assert.Equal(ExitStep.None, Flow.Tick(ExitFlow.REDIRECT_WAIT_SECONDS, redirecting: true));
        Assert.Equal(ExitStep.None, Flow.Tick(ExitFlow.GRACE_SECONDS - 1, redirecting: true));
        Assert.Equal(ExitStep.CloseClient, Flow.Tick(1, redirecting: true));
    }

    [Fact]
    public void ExitToMenuLeavesThePlayerInTheWorldWhenTheGraceTimeEnds()
    {
        Flow.Begin(false);
        Flow.Confirm();

        //BRIG-169: the screen then tells the connection to forget the confirm, once
        Assert.Equal(ExitStep.None, Flow.Tick(ExitFlow.GRACE_SECONDS - 1, redirecting: false));
        Assert.Equal(ExitStep.ExitIgnored, Flow.Tick(1, redirecting: false));
        Assert.Equal(ExitStep.None, Flow.Tick(1, redirecting: false));
        Assert.False(Flow.IsAwaitingLogout);
    }

    [Fact]
    public void ExitGameDuringTheGraceTimeOfExitToMenuClosesTheClient()
    {
        Flow.Begin(false);
        Flow.Confirm();

        Assert.False(Flow.Begin(true));
        Assert.Equal(ExitStep.CloseClient, Flow.Tick(ExitFlow.GRACE_SECONDS, redirecting: false));
    }

    //the last choice wins: the player who changes their mind to Exit to Menu stays in the client
    [Fact]
    public void ExitToMenuWhileTheExitGameConfirmationIsOpenChangesItToExitToMenu()
    {
        Flow.Begin(true);

        Assert.False(Flow.Begin(false));
        Assert.False(Flow.ClosesClient);

        Flow.Confirm();

        Assert.False(Flow.CompleteLogout());
    }

    [Fact]
    public void ExitToMenuDuringTheGraceTimeOfExitGameDoesNotCloseTheClient()
    {
        Flow.Begin(true);
        Flow.Confirm();

        Assert.False(Flow.Begin(false));
        Assert.Equal(ExitStep.ExitIgnored, Flow.Tick(ExitFlow.GRACE_SECONDS, redirecting: false));
        Assert.False(Flow.IsAwaitingLogout);
    }

    [Fact]
    public void ALogoutWithNoExitInProgressDoesNotClose()
    {
        Assert.False(Flow.CompleteLogout());
    }

    //the logout came during the confirmation, before the client sent the confirm: the server logged the player out
    [Fact]
    public void ALogoutDuringTheConfirmationDoesNotClose()
    {
        Flow.Begin(true);

        Assert.False(Flow.CompleteLogout());
        Assert.False(Flow.IsConfirming);
    }

    [Fact]
    public void ALogoutAfterTheGraceTimeDoesNotClose()
    {
        Flow.Begin(true);
        Flow.Confirm();
        Flow.Tick(ExitFlow.GRACE_SECONDS, redirecting: false);

        Assert.False(Flow.CompleteLogout());
    }
}
