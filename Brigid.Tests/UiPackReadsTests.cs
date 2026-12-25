#region
using Brigid.Data.AssetPacks;
using Brigid.Data.Repositories;
using Brigid.Rendering;
using SkiaSharp;
using Xunit;
using static Brigid.Tests.TestPacks;
#endregion

namespace Brigid.Tests;

/// <summary>
///     The pack reads of the UI art that walk more than one name or content type (BRIG-227): a nation badge (the
///     <c>nation_badges</c> packs, then the <c>ui_sprite_overrides</c> frame of the legacy badge) and a prefab image (the
///     <c>.epf</c> name, then the <c>.spf</c> name). A read before the art that could not be read makes the result
///     Unreadable, so the caller reads it again later.
/// </summary>
[Collection("AssetPackRegistry")]
public sealed class UiPackReadsTests : IDisposable
{
    public UiPackReadsTests() => AssetPackRegistry.ResetForTest();

    public void Dispose() => AssetPackRegistry.ResetForTest();

    private static FlakyStream FailingNow(FlakyStream stream)
    {
        stream.Failure = static () => new IOException("the disk is gone");

        return stream;
    }

    [Fact]
    public void ANationBadgeOfABadgePack_IsFound()
    {
        Register("nation_badges", "badges", new() { ["nation0002.png"] = Png(SKColors.Red) });

        var read = UiRenderer.ReadNationBadge(2, out var image);

        using (image)
        {
            Assert.Equal(PackRead.Found, read);
            Assert.Equal(SKColors.Red, ColorOf(image));
        }
    }

    //the frame of the legacy badge is nationId - 1
    [Fact]
    public void ANationBadgeOfASpriteOverride_IsFound()
    {
        Register("ui_sprite_overrides", "ui", new() { [$"{UiRenderer.NATION_SPF}/0001.png"] = Png(SKColors.Blue) });

        var read = UiRenderer.ReadNationBadge(2, out var image);

        using (image)
        {
            Assert.Equal(PackRead.Found, read);
            Assert.Equal(SKColors.Blue, ColorOf(image));
        }
    }

    [Fact]
    public void ABadgePackThatCouldNotBeRead_GivesTheOverride_AsUnreadable()
    {
        FailingNow(Register("nation_badges", "badges", new() { ["nation0002.png"] = Png(SKColors.Red) }));
        Register("ui_sprite_overrides", "ui", new() { [$"{UiRenderer.NATION_SPF}/0001.png"] = Png(SKColors.Blue) });

        var read = UiRenderer.ReadNationBadge(2, out var image);

        using (image)
        {
            Assert.Equal(PackRead.Unreadable, read);
            Assert.Equal(SKColors.Blue, ColorOf(image));
        }
    }

    //a lower badge pack's badge is the badge, also when a higher badge pack could not be read; no override is read
    [Fact]
    public void ALowerBadgePacksBadge_IsTaken_AsUnreadable()
    {
        FailingNow(Register("nation_badges", "badges-a", new() { ["nation0002.png"] = Png(SKColors.Red) }));
        Register("nation_badges", "badges-b", new() { ["nation0002.png"] = Png(SKColors.Green) });
        Register("ui_sprite_overrides", "ui", new() { [$"{UiRenderer.NATION_SPF}/0001.png"] = Png(SKColors.Blue) });

        var read = UiRenderer.ReadNationBadge(2, out var image);

        using (image)
        {
            Assert.Equal(PackRead.Unreadable, read);
            Assert.Equal(SKColors.Green, ColorOf(image));
        }
    }

    [Fact]
    public void ANationBadgeThatNoPackHas_IsMissing_AndOneThatCouldNotBeReadIsUnreadable()
    {
        Assert.Equal(PackRead.Missing, UiRenderer.ReadNationBadge(2, out var image));
        Assert.Null(image);

        FailingNow(Register("ui_sprite_overrides", "ui", new() { [$"{UiRenderer.NATION_SPF}/0001.png"] = Png(SKColors.Blue) }));

        Assert.Equal(PackRead.Unreadable, UiRenderer.ReadNationBadge(2, out image));
        Assert.Null(image);
    }

    [Fact]
    public void APrefabImage_TakesTheEpfNameFirst_ThenTheSpfName()
    {
        Register("ui_sprite_overrides", "ui", new() { ["butt001.spf/0000.png"] = Png(SKColors.Blue) });

        var read = UiComponentRepository.ReadPrefabOverride("butt001", 0, out var image);

        using (image)
        {
            Assert.Equal(PackRead.Found, read);
            Assert.Equal(SKColors.Blue, ColorOf(image));
        }

        Register("ui_sprite_overrides", "ui2", new() { ["butt001.epf/0000.png"] = Png(SKColors.Red) });

        using var epf = UiComponentRepository.ReadPrefabOverride("butt001", 0, out var first) == PackRead.Found ? first : null;
        Assert.Equal(SKColors.Red, ColorOf(epf));
    }

    [Fact]
    public void APrefabEpfNameThatCouldNotBeRead_GivesTheSpfArt_AsUnreadable()
    {
        FailingNow(Register("ui_sprite_overrides", "ui", new() { ["butt001.epf/0000.png"] = Png(SKColors.Red) }));
        Register("ui_sprite_overrides", "ui2", new() { ["butt001.spf/0000.png"] = Png(SKColors.Blue) });

        var read = UiComponentRepository.ReadPrefabOverride("butt001", 0, out var image);

        using (image)
        {
            Assert.Equal(PackRead.Unreadable, read);
            Assert.Equal(SKColors.Blue, ColorOf(image));
        }
    }

    [Fact]
    public void APrefabImageThatNoPackHas_IsMissing()
    {
        Assert.Equal(PackRead.Missing, UiComponentRepository.ReadPrefabOverride("butt001", 0, out var image));
        Assert.Null(image);
    }
}
