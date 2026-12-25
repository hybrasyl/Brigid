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

    //BRIG-178: the darkness pass reads width x height pixels with no check, so a frame with fewer pixels than its
    //size threw in the draw; such a frame is an empty mask, which the cache keeps, so the frame is read once
    [Fact]
    public void Get_GivesAnEmptyMaskForAShortFrame_AndReadsItOnce()
    {
        var reads = 0;
        var repository = new LightMaskRepository(name =>
        {
            reads++;

            return LightMaskRepository.FromFrame(name, [1, 2, 3], 2, 2);
        });

        var first = repository.Get(LanternSize.Small);
        var second = repository.Get(LanternSize.Small);

        Assert.Equal(1, reads);
        Assert.Same(first, second);
        Assert.Equal((0, 0, 0), (first!.Width, first.Height, first.Pixels.Length));
        Assert.False(first.Lights);
    }

    //BRIG-227: an EPF with no frames gave null, which the cache does not keep, so the lighting pass parsed the EPF
    //again in each frame
    [Fact]
    public void Get_GivesAnEmptyMaskForAnEpfWithNoFrames_AndReadsItOnce()
    {
        var reads = 0;
        var repository = new LightMaskRepository(name =>
        {
            reads++;

            return LightMaskRepository.FromFrames(name, []);
        });

        var first = repository.Get(LanternSize.Small);
        var second = repository.Get(LanternSize.Small);

        Assert.Equal(1, reads);
        Assert.Same(first, second);
        Assert.Equal((0, 0, 0), (first!.Width, first.Height, first.Pixels.Length));
        Assert.False(first.Lights);
    }

    [Theory]
    [InlineData(0, 4)]
    [InlineData(4, 0)]
    [InlineData(-1, -4)]
    public void FromFrame_GivesAnEmptyMaskForASizeOfNoPixels(int width, int height)
        => Assert.Equal(0, LightMaskRepository.FromFrame("mask101", [1, 2, 3, 4], width, height).Width);

    [Fact]
    public void FromFrame_KeepsAWholeFrame()
    {
        byte[] pixels = [1, 2, 3, 4, 5, 6];
        var mask = LightMaskRepository.FromFrame("mask101", pixels, 3, 2);

        Assert.Equal((3, 2), (mask.Width, mask.Height));
        Assert.True(mask.Lights);
        Assert.Same(pixels, mask.Pixels);
    }

    [Fact]
    public void Get_GivesNullForAMissingMask()
    {
        var repository = new LightMaskRepository(_ => null);

        Assert.Null(repository.Get(LanternSize.Small));
        Assert.Null(repository.Get(LanternSize.None));
    }
}
