using Brigid.Data;
using Xunit;

namespace Brigid.Tests;

// BRIG-58: the metafile and map caches are in the folder of the lobby endpoint, under servers/, and the start deletes the
// cache roots of the older clients, which other servers could write.
[Collection("AppRoot")]
public sealed class ServerCacheFolderTests : IDisposable
{
    private readonly string Root = Directory.CreateTempSubdirectory("brigid-caches-").FullName;

    public ServerCacheFolderTests() => AppPaths.SetAppRootOverrideForTests(Root);

    public void Dispose()
    {
        AppPaths.ResetServerScopeForTests();
        AppPaths.ResetAppRootOverrideForTests();
        Directory.Delete(Root, true);
    }

    private static void Write(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
    }

    [Fact]
    public void SetServerScope_PutsBothCachesInTheFolderOfTheEndpoint()
    {
        var endpoint = ServerEndpoint.Of("qa.hybrasyl.com", 2610);

        AppPaths.SetServerScope(endpoint);

        Assert.Equal(Path.Combine(Root, "servers", endpoint.Key, "metafile"), AppPaths.MetaFileDir);
        Assert.Equal(Path.Combine(Root, "servers", endpoint.Key, "maps"), AppPaths.MapsDir);
    }

    [Fact]
    public void RemoveLegacyServerCaches_DeletesTheOldCacheRoots()
    {
        Write(Path.Combine(Root, "metafile", "hybrasyl", "ItemInfo0"));
        Write(Path.Combine(Root, "maps", "lod500.map"));
        Write(Path.Combine(Root, "maps", "kru", "lod500.map"));

        var removed = AppPaths.RemoveLegacyServerCachesIn(Root);

        Assert.Equal(["metafile", "maps"], removed);
        Assert.False(Directory.Exists(Path.Combine(Root, "metafile")));
        Assert.False(Directory.Exists(Path.Combine(Root, "maps")));
    }

    [Fact]
    public void RemoveLegacyServerCaches_KeepsEveryOtherFolder()
    {
        var endpoint = ServerEndpoint.Of("qa.hybrasyl.com", 2610);
        var kept = new[]
        {
            Path.Combine(Root, "servers", endpoint.Key, "metafile", "ItemInfo0"),
            Path.Combine(Root, "servers", endpoint.Key, "maps", "lod500.map"),
            Path.Combine(Root, "profiles", "hybrasyl", "Angelique", "Macro.cfg"),
            Path.Combine(Root, "brigid.cfg")
        };

        foreach (var file in kept)
            Write(file);

        Write(Path.Combine(Root, "metafile", "kru", "ItemInfo0"));

        AppPaths.RemoveLegacyServerCachesIn(Root);

        Assert.All(kept, file => Assert.True(File.Exists(file), file));
    }

    [Fact]
    public void RemoveLegacyServerCaches_DoesNothingWhenTheOldRootsAreGone() => Assert.Empty(AppPaths.RemoveLegacyServerCachesIn(Root));

    //review of #91: a player can unpack Dark Ages in the default app folder, and maps/ and metafile/ are then the game's
    [Theory]
    [InlineData("legend.dat")]
    [InlineData("npc/npcbase.dat")]
    public void RemoveLegacyServerCaches_DeletesNothing_InAFolderWithAGameArchive(string archive)
    {
        var kept = new[] { Path.Combine(Root, "metafile", "SClass1"), Path.Combine(Root, "maps", "lod500.map") };

        foreach (var file in kept)
            Write(file);

        Write(Path.Combine(Root, archive));

        Assert.Empty(AppPaths.RemoveLegacyServerCachesIn(Root));
        Assert.All(kept, file => Assert.True(File.Exists(file), file));
    }

    //BRIGID_APP_ROOT is the player's choice: a Dark Ages folder has maps/ and metafile/ of its own
    [Fact]
    public void RemoveLegacyServerCaches_DeletesNothing_WhileTheAppRootIsOverridden()
    {
        var kept = new[] { Path.Combine(Root, "metafile", "SClass1"), Path.Combine(Root, "maps", "lod500.map") };

        foreach (var file in kept)
            Write(file);

        Assert.True(AppPaths.IsAppRootOverridden);
        Assert.Empty(AppPaths.RemoveLegacyServerCaches());
        Assert.All(kept, file => Assert.True(File.Exists(file), file));
    }
}
