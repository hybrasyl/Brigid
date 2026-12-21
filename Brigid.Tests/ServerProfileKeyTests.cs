using Brigid.Data;
using Xunit;

namespace Brigid.Tests;

// ServerProfileKey scopes per-character config by server (profiles/{serverKey}/{char}) so the same character name on
// different servers does not share one folder. Retail (*.kru.com) -> "kru"; the Hybrasyl hosts -> "hybrasyl"; each other
// host a key of its own (BRIG-58), so no other host reads the files of a Hybrasyl character.
public class ServerProfileKeyTests
{
    [Theory]
    [InlineData("da0.kru.com", true)]
    [InlineData("da1.kru.com", true)]
    [InlineData("login.KRU.COM", true)]     //case-insensitive
    [InlineData("kru.com", true)]
    [InlineData("da0.kru.com.", true)]       //a full DNS name, which a saved server keeps
    [InlineData("notkru.com", false)]        //must not false-match the dotted suffix
    [InlineData("qa.hybrasyl.com", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsRetail_MatchesOnlyKruDotComHosts(string? host, bool expected)
        => Assert.Equal(expected, ServerProfileKey.IsRetail(host));

    [Theory]
    [InlineData("qa.hybrasyl.com", "Hybrasyl")]
    [InlineData("production.hybrasyl.com", null)]
    [InlineData("hybrasyl.com", "Some World")]
    [InlineData("QA.Hybrasyl.com.", null)]
    [InlineData("127.0.0.1", "Hybrasyl")]
    [InlineData("127.0.1.1", "Hybrasyl")]
    [InlineData("localhost", "Hybrasyl Dev")]
    [InlineData("::1", "hybrasyl")]
    public void Resolve_GivesTheHybrasylHostsTheHybrasylProfile(string host, string? serverName)
        => Assert.Equal(ServerProfileKey.HybrasylKey, ServerProfileKey.Resolve(host, serverName));

    [Theory]
    [InlineData("hybrasyl.attacker.example", "Hybrasyl", "hybrasyl_attacker_example")]
    [InlineData("evilhybrasyl.com", null, "evilhybrasyl_com")]
    [InlineData("hybrasyl.com.attacker.example", null, "hybrasyl_com_attacker_example")]
    [InlineData("somehost.net", "Hybrasyl Test", "somehost_net")]
    [InlineData("127.0.0.1", "Other World", "127_0_0_1")]
    [InlineData("192.168.1.5", "Hybrasyl", "192_168_1_5")]
    [InlineData("128.0.0.1", "Hybrasyl", "128_0_0_1")]
    [InlineData("localhost.attacker.example", "Hybrasyl", "localhost_attacker_example")]
    public void Resolve_GivesEveryOtherHostItsOwnKey(string host, string? serverName, string expected)
        => Assert.Equal(expected, ServerProfileKey.Resolve(host, serverName));

    [Theory]
    [InlineData("da0.kru.com", "Dark Ages", "kru")]
    [InlineData("play.example.org", null, "play_example_org")]
    [InlineData("Play.Example.org.", null, "play_example_org")]
    public void Resolve_KeepsTheKeyOfTheEarlierClientsForAPlainHost(string host, string? serverName, string expected)
        => Assert.Equal(expected, ServerProfileKey.Resolve(host, serverName));

    [Theory]
    [InlineData("hybrasyl", "~hybrasyl")]
    [InlineData("kru", "~kru")]
    [InlineData("unknown", "~unknown")]
    [InlineData("con", "~con")]
    [InlineData("play_example.org", "~play_005fexample.org")]
    [InlineData("Play.Some-Server:9999", "~play.some-server_003a9999")]
    public void Resolve_EscapesAHostWhoseSlugIsNotItsAlone(string host, string expected)
        => Assert.Equal(expected, ServerProfileKey.Resolve(host, null));

    [Theory]
    [InlineData("play_example.org", "play.example.org")]
    [InlineData("hybrasyl", "qa.hybrasyl.com")]
    [InlineData("kru", "da0.kru.com")]
    [InlineData("a.b-c", "a_b-c")]
    public void Resolve_GivesTwoHostsTwoKeys(string host, string otherHost)
        => Assert.NotEqual(ServerProfileKey.Resolve(otherHost, null), ServerProfileKey.Resolve(host, null));

    [Fact]
    public void Resolve_GivesTwoLongHostsWithOneStartTwoKeys()
    {
        var start = new string('a', 60) + ".";

        Assert.NotEqual(ServerProfileKey.Resolve(start + "one.example", null), ServerProfileKey.Resolve(start + "two.example", null));
    }

    [Theory]
    [InlineData("con")]
    [InlineData("nul.example.com")]
    [InlineData("a:b\\c/d")]
    [InlineData("da0.kru.com..")]
    [InlineData("münchen.example")]
    public void Resolve_GivesASafeFileName(string host)
        => Assert.True(FileNames.IsSafeName(ServerProfileKey.Resolve(host, null)));

    [Theory]
    [InlineData(null, "Hybrasyl")]
    [InlineData("  ", "Hybrasyl")]
    [InlineData(null, null)]
    public void Resolve_GivesNoHostTheUnknownKey(string? host, string? serverName)
        => Assert.Equal("unknown", ServerProfileKey.Resolve(host, serverName));

    [Fact]
    public void Resolve_RetailBeatsHybrasylAndSlug()
        => Assert.Equal("kru", ServerProfileKey.Resolve("da0.kru.com", "Hybrasyl"));

    [Theory]
    [InlineData("hybrasyl.attacker.example", null, true)]
    [InlineData("somehost.net", "Hybrasyl Test", true)]
    [InlineData("da0.kru.com", "Dark Ages", false)]
    public void IsHybrasyl_StillReadsTheNameForTheBehaviour(string host, string? serverName, bool expected)
        => Assert.Equal(expected, ServerProfileKey.IsHybrasyl(host, serverName));

    //a plain host keeps the slug of the earlier clients, hyphens too, so its files stay where they are
    [Fact]
    public void Resolve_KeepsTheEarlierSlugOfAHostWithAHyphen()
        => Assert.Equal("play-test_example_org", ServerProfileKey.Resolve("play-test.example.org", null));

    [Fact]
    public void Resolve_OfALongEscapedHost_IsAtMostTheLimit_AndASafeFileName()
    {
        var key = ServerProfileKey.Resolve(new string('a', 200) + "_b.example.org", null);

        Assert.Equal(ServerProfileKey.MaxKeyLength, key.Length);
        Assert.True(FileNames.IsSafeName(key));
    }

    [Fact]
    public void Bounded_KeepsAKeyOfTheLimitOrLess()
    {
        foreach (var key in new[] { "", "2610-qa.hybrasyl.com", new string('a', ServerProfileKey.MaxKeyLength) })
            Assert.Equal(key, ServerProfileKey.Bounded(key));
    }

    [Fact]
    public void Bounded_CutsALongerKey_ToTheLimit_AndKeepsItsStart()
    {
        var key = new string('a', ServerProfileKey.MaxKeyLength + 1);
        var cut = ServerProfileKey.Bounded(key);

        Assert.Equal(ServerProfileKey.MaxKeyLength, cut.Length);
        Assert.Matches("^a+=[0-9a-f]{16}$", cut);
    }

    //the cut and the hash are in the names of folders on disk, so a change of either loses the player's folder
    [Fact]
    public void Bounded_GivesTheNameThatIsOnDisk()
        => Assert.Equal(new string('a', 103) + "=e9615320128cc7a3", ServerProfileKey.Bounded(new string('a', 121)));

    [Fact]
    public void Bounded_GivesTwoLongKeysThatStartAlike_TwoNames()
    {
        var start = new string('a', 200);

        Assert.NotEqual(ServerProfileKey.Bounded(start + "x"), ServerProfileKey.Bounded(start + "y"));
    }
}
