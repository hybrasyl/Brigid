using System.Diagnostics;
using Xunit;

namespace Brigid.SmokeTests;

// The harness rules that need no client, no data and no server, so they run in every test run. A second smoke run took
// down the stack and deleted the files of a run that still went, and a run with BRIGID_SMOKE=1 and bad paths skipped
// every test and exited 0.
public sealed class HarnessTests
{
    private static Func<string, string?> Environment(params (string Name, string Value)[] values)
        => name => values.FirstOrDefault(value => value.Name == name).Value;

    [Fact]
    public void ANewNameCarriesTheProcessIdOfThisTestHost()
    {
        var name = SmokeOwner.NewName(8);

        Assert.Equal(System.Environment.ProcessId, SmokeOwner.OwnerOf(name));
        Assert.Equal($"{SmokeOwner.PREFIX}{System.Environment.ProcessId}-".Length + 8, name.Length);
    }

    [Theory]
    [InlineData("brigid-smoke-1234-abcd1234", 1234)]
    [InlineData("brigid-smoke-1234-abcd1234.config.xml", 1234)]
    [InlineData("brigid-smoke-0123456789abcdef0123456789abcdef", null)]
    [InlineData("brigid-smoke--abcd", null)]
    [InlineData("other-1234-abcd", null)]
    public void TheOwnerIsTheProcessIdInTheName(string name, int? owner) => Assert.Equal(owner, SmokeOwner.OwnerOf(name));

    [Fact]
    public void ANameOfARunThatStillGoesIsNotStale()
        => Assert.False(SmokeOwner.IsStale(SmokeOwner.NewName(8)));

    [Fact]
    public void ANameOfAStoppedRunIsStale()
    {
        using var stopped = Process.Start(new ProcessStartInfo("dotnet", "--version") { RedirectStandardOutput = true })!;
        stopped.WaitForExit();

        Assert.True(SmokeOwner.IsStale($"{SmokeOwner.PREFIX}{stopped.Id}-abcd1234"));
    }

    //a name with no process id is not a smoke run's name; nothing removes it
    [Fact]
    public void ANameWithNoOwnerIsNotStale() => Assert.False(SmokeOwner.IsStale("brigid-smoke-0123456789abcdef0123456789abcdef"));

    //a timeout on a list of lines named only the type of the list (System.Collections.Generic.List`1[System.String])
    [Fact]
    public void ATimeoutShowsTheLinesOfAList()
        => Assert.Equal("[first | second]", BrigidApp.Describe(new List<string> { "first", "second" }));

    [Fact]
    public void WithoutTheSwitchEveryTestSkips()
    {
        Assert.NotNull(SmokeEnvironment.SkipReasonFor(Environment()));
        Assert.NotNull(SmokeEnvironment.ServerSkipReasonFor(Environment(("BRIGID_SMOKE_SERVER", "server"))));
    }

    //with the switch on, a bad data folder is a failure, not a skip
    [Fact]
    public void WithTheSwitchABadDataFolderFailsAndDoesNotSkip()
    {
        var environment = Environment(("BRIGID_SMOKE", "1"), ("BRIGID_SMOKE_DATA", Path.Combine(Path.GetTempPath(), "brigid-no-such-folder")));

        Assert.Null(SmokeEnvironment.SkipReasonFor(environment));
        Assert.NotNull(SmokeEnvironment.DataErrorFor(environment));
        Assert.NotNull(SmokeEnvironment.DataErrorFor(Environment(("BRIGID_SMOKE", "1"))));
    }

    [Fact]
    public void ADataFolderWithTheArchivesHasNoError()
    {
        var data = Directory.CreateTempSubdirectory("brigid-smoke-data-").FullName;

        try
        {
            File.WriteAllBytes(Path.Combine(data, "Legend.dat"), [0]);

            //the client refuses a folder without khanpal.dat
            Assert.NotNull(SmokeEnvironment.DataErrorFor(Environment(("BRIGID_SMOKE_DATA", data))));

            File.WriteAllBytes(Path.Combine(data, "khanpal.dat"), [0]);

            Assert.Null(SmokeEnvironment.DataErrorFor(Environment(("BRIGID_SMOKE_DATA", data))));
        } finally
        {
            Directory.Delete(data, true);
        }
    }

    //a server checkout that is not set skips the server tests; one that is set and wrong fails them
    [Fact]
    public void AServerCheckoutThatIsNotSetSkipsAndAWrongOneFails()
    {
        var unset = Environment(("BRIGID_SMOKE", "1"));
        var wrong = Environment(("BRIGID_SMOKE", "1"), ("BRIGID_SMOKE_SERVER", Path.GetTempPath()));

        Assert.NotNull(SmokeEnvironment.ServerSkipReasonFor(unset));
        Assert.Null(SmokeEnvironment.ServerErrorFor(unset));
        Assert.Null(SmokeEnvironment.ServerSkipReasonFor(wrong));
        Assert.NotNull(SmokeEnvironment.ServerErrorFor(wrong));
    }

    //an error of the server that names the start room, or a file or an object of the test realm, stops the run; others do not
    [Fact]
    public void OnlyTheErrorsOfTheTestWorldCount()
    {
        const string LOG = """
            server-1  | [09:41:16 ERR] [General]   /world/xml/castables/1test_ssp_smoke-bolt.xml: not valid
            server-1  | [09:41:16 INF] [General] CompileScripts: Loading /reactor/SmokeItems.lua
            server-1  | [09:41:17 ERR] [General] bytesRead: 0, errorCode: Success
            server-1  | [09:41:18 ERR] [General] map Mileth Inn Room 1: a warp is not valid
            server-1  | [09:41:18 ERR] [General] map Mileth Inn Room 10: a warp is not valid
            server-1  | [09:41:18 ERR] [General] Hybrasyl.Objects.MapObject: reactor at 20,19: reactor script SmokeItems not found!
            server-1  | [09:41:18 ERR] [General] spawn group SmokeRealm, creature Smoke Dummy: not found
            """;

        Assert.Collection(
            SmokeServer.WorldErrors(LOG),
            line => Assert.Contains("smoke-bolt.xml", line),
            line => Assert.Contains("Mileth Inn Room 1:", line),
            line => Assert.Contains("reactor script SmokeItems", line),
            line => Assert.Contains("SmokeRealm", line));
    }
}
