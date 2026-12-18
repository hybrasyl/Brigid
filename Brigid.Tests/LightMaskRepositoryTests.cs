#region
using Brigid.Data.Models;
using Brigid.Data.Repositories;
using Chaos.DarkAges.Definitions;
using Xunit;
#endregion

namespace Brigid.Tests;

public sealed class LightMaskRepositoryTests
{
    [Fact]
    public void Get_ReadsAMaskOnce()
    {
        var reads = 0;
        var repository = new LightMaskRepository(_ =>
        {
            reads++;

            return new LightMask { Pixels = [1], Width = 1, Height = 1 };
        });

        var first = repository.Get(LanternSize.Small);
        var second = repository.Get(LanternSize.Small);

        Assert.Equal(1, reads);
        Assert.Same(first, second);
    }

    [Fact]
    public void Get_ReadsEachMaskByItsName()
    {
        var names = new List<string>();
        var repository = new LightMaskRepository(name =>
        {
            names.Add(name);

            return new LightMask { Pixels = [1], Width = 1, Height = 1 };
        });

        repository.Get(LanternSize.Small);
        repository.Get(LanternSize.Large);

        Assert.Equal(["mask101", "mask102"], names);
    }

    [Fact]
    public void Get_GivesNullForAMissingMask()
    {
        var repository = new LightMaskRepository(_ => null);

        Assert.Null(repository.Get(LanternSize.Small));
        Assert.Null(repository.Get(LanternSize.None));
    }
}
