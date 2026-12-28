using Brigid.Data.Models;
using DALib.Data;
using Xunit;

namespace Brigid.Tests;

public sealed class LightMetadataTests
{
    //a map id is a u16 on the wire; the light type of a map above 32,767 was dropped (BRIG-248)
    [Fact]
    public void AHighMapIdHasItsLightType()
    {
        var file = new MetaFile { new MetaFileEntry("40000", ["Cave"]) };

        Assert.Equal("cave", LightMetadata.Parse(file).MapLightTypes[40000]);
    }
}
