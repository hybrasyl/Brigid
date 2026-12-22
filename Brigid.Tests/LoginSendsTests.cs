#region
using Brigid.Networking;
using Brigid.Networking.Definitions;
using DALib.Networking.Wire;
using Xunit;
using Cli = DALib.Networking.Packets.Client;
#endregion

namespace Brigid.Tests;

/// <summary>
///     The login server's requests that wait for their turn (<see cref="LoginSends" />, BRIG-224). Hybrasyl drops a
///     login, a character creation or a password change that comes within 1 s of the last one of its opcode, with no
///     answer, so the right password typed at once after a refusal waited 20 s for the form's time limit.
/// </summary>
public class LoginSendsTests
{
    private const int CONNECTION = 1;

    private readonly List<IClientPacket> Sent = [];
    private long Now = 1000;

    private LoginSends NewSends() => new(Sent.Add, () => Now);

    private static Cli.LoginPacket Login(string password) => new() { Name = "Tester", Password = password };

    private static Cli.ChangePasswordPacket PasswordChange() => new() { Name = "Tester", CurrentPassword = "a", NewPassword = "b" };

    //the literal is the limit of Hybrasyl: it drops a login that comes 1 s or less after the last one
    [Fact]
    public void ALoginWaitsLongerThanTheLimitOfTheServer()
    {
        var sends = NewSends();
        sends.Send(Login("wrong"), CONNECTION);
        sends.Send(Login("right"), CONNECTION);

        Now += 1000;
        sends.Flush(CONNECTION);

        Assert.Single(Sent);
    }

    [Fact]
    public void ALoginWaitsForItsGapAfterTheLastOne()
    {
        var sends = NewSends();
        var second = Login("right");

        sends.Send(Login("wrong"), CONNECTION);
        sends.Send(second, CONNECTION);

        Assert.Single(Sent);
        Assert.Equal(1, sends.Count);

        Now += LoginSends.GAP_MS - 1;
        sends.Flush(CONNECTION);

        Assert.Single(Sent);

        Now += 1;
        sends.Flush(CONNECTION);

        Assert.Same(second, Sent[1]);
        Assert.Equal(0, sends.Count);
    }

    //the server throttles each opcode on its own
    [Fact]
    public void ARequestOfAnotherOpcodeGoesAtOnce()
    {
        var sends = NewSends();

        sends.Send(PasswordChange(), CONNECTION);
        sends.Send(Login("right"), CONNECTION);

        Assert.Equal(2, Sent.Count);
    }

    //the throttle is the state of one connection on the server: a new connection has no wait, and a request that waited
    //on the old connection does not go on the new one
    [Fact]
    public void ANewConnectionDropsTheWaitingRequestAndHasNoWait()
    {
        var sends = NewSends();
        var next = Login("next");

        sends.Send(Login("wrong"), CONNECTION);
        sends.Send(Login("right"), CONNECTION);
        sends.Flush(CONNECTION + 1);

        Assert.Equal(0, sends.Count);

        sends.Send(next, CONNECTION + 1);

        Assert.Equal(2, Sent.Count);
        Assert.Same(next, Sent[1]);
    }

    [Fact]
    public void ConnectionManager_HoldsASecondLoginInsideTheGap()
    {
        var now = 1000L;
        using var manager = new ConnectionManager(() => now);
        manager.SetStateForTests(ConnectionState.Login);

        manager.Login("Tester", "wrong");
        manager.Login("Tester", "right");

        Assert.Equal(1, manager.LoginPacedCountForTests);

        now += LoginSends.GAP_MS;
        manager.ProcessPackets([]);

        Assert.Equal(0, manager.LoginPacedCountForTests);
    }
}
