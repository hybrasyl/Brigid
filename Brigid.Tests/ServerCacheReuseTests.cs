using System.Text;
using Brigid.Data;
using DALib.Cryptography;
using DALib.Networking.Wire;
using Xunit;
using static Brigid.Tests.MetaFileTestData;

namespace Brigid.Tests;

// BRIG-58: each lobby endpoint has its own cache folder. A second login to one endpoint uses the files of the first and
// requests none, and a change of endpoint and back keeps the files of each, so a scope bug is not taken for a checksum bug.
[Collection("AppRoot")]
public sealed class ServerCacheReuseTests : IDisposable
{
    private static readonly ServerEndpoint Qa = ServerEndpoint.Of("qa.hybrasyl.com", 2610);
    private static readonly ServerEndpoint Retail = ServerEndpoint.Of("da0.kru.com", 2610);
    private static readonly byte[] QaItems = Encoding.ASCII.GetBytes("ItemInfo0 of qa");
    private static readonly byte[] RetailItems = Encoding.ASCII.GetBytes("ItemInfo0 of retail");
    private static readonly byte[] MapBytes = [0x02, 0x01, 0x04, 0x03, 0x06, 0x05, 0x12, 0x11, 0x14, 0x13, 0x16, 0x15];

    private readonly string Root = Directory.CreateTempSubdirectory("brigid-reuse-").FullName;
    private readonly List<string> Requests = [];

    public ServerCacheReuseTests() => AppPaths.SetAppRootOverrideForTests(Root);

    public void Dispose()
    {
        AppPaths.ResetServerScopeForTests();
        AppPaths.ResetAppRootOverrideForTests();
        Directory.Delete(Root, true);
    }

    //one login: the endpoint's scope, then a sync of one ItemInfo0, answered when it is requested
    private void Login(ServerEndpoint endpoint, byte[] items)
    {
        AppPaths.SetServerScope(endpoint);
        var checksum = CRC32.Calculate(items);
        var sync = new MetaFileSync(() => AppPaths.MetaFileDir, Requests.Add, () => { }, _ => { });
        var requestsBefore = Requests.Count;

        sync.OnChecksums([("ItemInfo0", checksum)]);

        if (Requests.Count > requestsBefore)
            sync.OnData("ItemInfo0", checksum, Compress(items));
    }

    private static uint? CachedItems() => MetaFileCache.GetChecksum(AppPaths.MetaFileDir, "ItemInfo0");

    [Fact]
    public void ASecondLoginToOneEndpointRequestsNoFile()
    {
        Login(Qa, QaItems);
        Assert.Equal(["ItemInfo0"], Requests);
        Requests.Clear();

        Login(Qa, QaItems);

        Assert.Empty(Requests);
    }

    [Fact]
    public void AChangeOfEndpointAndBackKeepsTheMetafilesOfEach()
    {
        Login(Qa, QaItems);
        Login(Retail, RetailItems);
        Requests.Clear();

        Login(Qa, QaItems);
        Assert.Empty(Requests);
        Assert.Equal(CRC32.Calculate(QaItems), CachedItems());

        Login(Retail, RetailItems);
        Assert.Empty(Requests);
        Assert.Equal(CRC32.Calculate(RetailItems), CachedItems());
    }

    [Fact]
    public void AChangeOfEndpointAndBackKeepsTheMapsOfEach()
    {
        var checksum = CrcCcitt.Compute(MapBytes);
        AppPaths.SetServerScope(Qa);
        Assert.True(MapCache.TrySave(AppPaths.MapsDir, 500, MapBytes));

        AppPaths.SetServerScope(Retail);
        Assert.Null(MapCache.TryLoad(AppPaths.MapsDir, 500, 1, 2, checksum));

        AppPaths.SetServerScope(Qa);
        Assert.NotNull(MapCache.TryLoad(AppPaths.MapsDir, 500, 1, 2, checksum));
    }
}
