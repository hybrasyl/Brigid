using Brigid.Data;
using Xunit;

namespace Brigid.Tests;

// BRIG-58: the server caches have one folder for each lobby endpoint, so one server cannot write the cache of another.
public sealed class ServerEndpointTests
{
    [Theory]
    [InlineData("qa.hybrasyl.com", 2610, "2610-qa.hybrasyl.com")]
    [InlineData("da0.kru.com", 2610, "2610-da0.kru.com")]
    [InlineData("127.0.0.1", 2611, "2611-127.0.0.1")]
    public void Key_IsThePortAndTheHost(string host, int port, string expected) => Assert.Equal(expected, ServerEndpoint.Of(host, port).Key);

    [Theory]
    [InlineData("QA.Hybrasyl.com", "qa.hybrasyl.com")]
    [InlineData(" qa.hybrasyl.com ", "qa.hybrasyl.com")]
    [InlineData("da0.kru.com.", "da0.kru.com")]
    public void Of_GivesOneKeyForTheFormsOfOneHost(string host, string other)
        => Assert.Equal(ServerEndpoint.Of(other, 2610).Key, ServerEndpoint.Of(host, 2610).Key);

    [Theory]
    [InlineData("hybrasyl.attacker.example", 2610, "qa.hybrasyl.com", 2610)]
    [InlineData("qa.hybrasyl.com", 2611, "qa.hybrasyl.com", 2610)]
    [InlineData("play_example.org", 2610, "play.example.org", 2610)]
    [InlineData("play_002eexample.org", 2610, "play_example.org", 2610)]
    [InlineData("da0.kru.com..", 2610, "da0.kru.com", 2610)]
    [InlineData("a b", 2610, "a_b", 2610)]
    [InlineData("a:b", 2610, "a b", 2610)]
    [InlineData("a-2610", 2610, "a", 2610)]
    public void Key_DiffersForTwoServers(string host, int port, string otherHost, int otherPort)
        => Assert.NotEqual(ServerEndpoint.Of(otherHost, otherPort).Key, ServerEndpoint.Of(host, port).Key);

    [Theory]
    [InlineData("play_example.org", "2610-play_005fexample.org")]
    [InlineData("da0.kru.com..", "2610-da0.kru.com_002e")]
    [InlineData("a b", "2610-a_0020b")]
    public void Key_WritesEachOtherCharacterAsItsCode(string host, string expected) => Assert.Equal(expected, ServerEndpoint.Of(host, 2610).Key);

    [Theory]
    [InlineData("con")]
    [InlineData("nul.example.com")]
    [InlineData("da0.kru.com..")]
    [InlineData("a:b\\c/d")]
    [InlineData("")]
    public void Key_IsASafeFileName(string host) => Assert.True(FileNames.IsSafeName(ServerEndpoint.Of(host, 2610).Key));

    [Theory]
    [InlineData("qa.hybrasyl.com", "Hybrasyl", "2610-qa.hybrasyl.com~hybrasyl")]
    [InlineData("da0.kru.com", "Dark Ages", "2610-da0.kru.com~dark_0020ages")]
    [InlineData("qa.hybrasyl.com", "", "2610-qa.hybrasyl.com")]
    [InlineData("qa.hybrasyl.com", null, "2610-qa.hybrasyl.com")]
    public void WorldKey_IsTheKeyAndTheWorld(string host, string? world, string expected)
        => Assert.Equal(expected, ServerEndpoint.Of(host, 2610).WorldKey(world));

    [Theory]
    [InlineData("qa.hybrasyl.com", 2610, "Hybrasyl", "hybrasyl.attacker.example", 2610, "Hybrasyl")]
    [InlineData("qa.hybrasyl.com", 2610, "Hybrasyl", "qa.hybrasyl.com", 2611, "Hybrasyl")]
    [InlineData("qa.hybrasyl.com", 2610, "Hybrasyl", "qa.hybrasyl.com", 2610, "Hybrasyl Test")]
    [InlineData("qa.hybrasyl.com", 2610, "a b", "qa.hybrasyl.com", 2610, "a_b")]
    [InlineData("qa.hybrasyl.com", 2610, "a:b", "qa.hybrasyl.com", 2610, "ab")]
    [InlineData("a", 2610, "b c", "a b", 2610, "c")]
    [InlineData("qa.hybrasyl.com", 2610, null, "qa.hybrasyl.com~", 2610, null)]
    public void WorldKey_DiffersForTwoWorlds(string host, int port, string? world, string otherHost, int otherPort, string? otherWorld)
        => Assert.NotEqual(ServerEndpoint.Of(otherHost, otherPort).WorldKey(otherWorld), ServerEndpoint.Of(host, port).WorldKey(world));

    [Theory]
    [InlineData("../../profiles")]
    [InlineData("con")]
    [InlineData("World.")]
    [InlineData("a:b\\c/d")]
    public void WorldKey_IsASafeFileName(string world) => Assert.True(FileNames.IsSafeName(ServerEndpoint.Of("qa.hybrasyl.com", 2610).WorldKey(world)));

    //a host of 253 characters, the longest DNS name, and a world name of 48 Korean letters, which escape to five characters each
    private static readonly string LongHost = string.Join('.', Enumerable.Repeat(new string('a', 62), 4)) + ".b";
    private static readonly string KoreanWorld = new('\uD55C', 48);

    [Fact]
    public void Key_OfALongHost_IsAtMostTheLimit_AndASafeFileName()
    {
        var key = ServerEndpoint.Of(LongHost, 2610).Key;

        Assert.Equal(253, LongHost.Length);
        Assert.Equal(ServerProfileKey.MaxKeyLength, key.Length);
        Assert.True(FileNames.IsSafeName(key));
    }

    [Fact]
    public void WorldKey_OfALongWorldName_IsAtMostTheLimit_AndASafeFileName()
    {
        var key = ServerEndpoint.Of("play.example.org", 2610).WorldKey(KoreanWorld);

        Assert.Equal(ServerProfileKey.MaxKeyLength, key.Length);
        Assert.True(FileNames.IsSafeName(key));
    }
}
