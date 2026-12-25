#region
using System.Buffers.Binary;
using System.Text;
using Brigid.Data.AssetPacks;
using SkiaSharp;
using Xunit;
using static Brigid.Tests.TestPacks;
#endregion

namespace Brigid.Tests;

/// <summary>
///     The three results of a pack read (BRIG-227). A read that fails with an IO or permission error is
///     <see cref="PackRead.Unreadable" />, because the next read can succeed; an entry that is not there or that is bad
///     is <see cref="PackRead.Missing" />. A lookup across packs is Unreadable when a pack before the one that answered
///     could not be read, so the caller tries the key again. Each archive is in memory, on a stream that fails while a
///     test says so.
/// </summary>
[Collection("AssetPackRegistry")]
public sealed class PackReadTests : IDisposable
{
    private static readonly SKColor First = SKColors.Red;
    private static readonly SKColor Second = SKColors.Blue;

    private const uint CENTRAL_HEADER = 0x02014b50;

    public PackReadTests() => AssetPackRegistry.ResetForTest();

    public void Dispose() => AssetPackRegistry.ResetForTest();

    public static TheoryData<string> Failures() => ["io", "access"];

    private static Func<Exception> FailureOf(string kind)
        => kind switch
        {
            "io"     => static () => new IOException("the disk is gone"),
            "access" => static () => new UnauthorizedAccessException("no access"),
            _        => throw new ArgumentOutOfRangeException(nameof(kind))
        };

    [Theory]
    [MemberData(nameof(Failures))]
    public void AReadThatFails_IsUnreadable_AndFoundWhenTheReadWorksAgain(string kind)
    {
        (var archive, var stream) = Archive(new() { ["nation0001.png"] = Png(First) });
        var pack = new NationBadgePack(archive, Manifest("nation_badges", "a"));

        stream.Failure = FailureOf(kind);

        Assert.Equal(PackRead.Unreadable, pack.ReadBadgeImage(1, out var image));
        Assert.Null(image);

        stream.Failure = null;

        Assert.Equal(PackRead.Found, pack.ReadBadgeImage(1, out image));
        Assert.Equal(First, ColorOf(image));
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public void AnAudioReadThatFails_IsUnreadable_AndFoundWhenTheReadWorksAgain(string kind)
    {
        (var archive, var stream) = Archive(new() { ["sfx_1.wav"] = [1, 2, 3] });
        var pack = new SfxPack(archive, Manifest("sound_effects", "a"));

        stream.Failure = FailureOf(kind);

        Assert.Equal(PackRead.Unreadable, pack.ReadBytes(1, out var bytes));
        Assert.Null(bytes);

        stream.Failure = null;

        Assert.Equal(PackRead.Found, pack.ReadBytes(1, out bytes));
        Assert.Equal([1, 2, 3], bytes);
    }

    [Fact]
    public void AnEntryWithABadDeflateStream_IsMissing_AndTheNextPackAnswers()
    {
        (var archive, _) = Archive(new() { ["nation0001.png"] = Png(First) }, BreakFirstEntry);
        Assert.True(AssetPackRegistry.RegisterForTest(archive, Manifest("nation_badges", "bad")));

        Assert.Equal(PackRead.Missing, AssetPackRegistry.ReadBadgeImage(1, out var image));
        Assert.Null(image);

        Register("nation_badges", "good", new() { ["nation0001.png"] = Png(Second) });

        Assert.Equal(PackRead.Found, AssetPackRegistry.ReadBadgeImage(1, out image));
        Assert.Equal(Second, ColorOf(image));
    }

    //the header of these entries reads, so they gave a transparent or cut image, or stopped the caller, in place of the
    //next pack's art
    [Theory]
    [InlineData("empty")]
    [InlineData("cut")]
    [InlineData("damaged")]
    public void AnImageThatDoesNotDecodeInFull_IsMissing_AndTheNextPackAnswers(string kind)
    {
        Register("nation_badges", "bad", new() { ["nation0001.png"] = BadImage(kind) });

        Assert.Equal(PackRead.Missing, AssetPackRegistry.ReadBadgeImage(1, out var image));
        Assert.Null(image);

        Register("nation_badges", "good", new() { ["nation0001.png"] = Png(Second) });

        Assert.Equal(PackRead.Found, AssetPackRegistry.ReadBadgeImage(1, out image));
        Assert.Equal(Second, ColorOf(image));
    }

    [Fact]
    public void AnImageWithAlpha_KeepsItsColour()
    {
        var color = new SKColor(200, 100, 50, 128);
        Register("nation_badges", "alpha", new() { ["nation0001.png"] = Png(color) });

        Assert.Equal(PackRead.Found, AssetPackRegistry.ReadBadgeImage(1, out var image));

        var read = ColorOf(image);
        Assert.Equal(color.Alpha, read.Alpha);
        Assert.InRange(read.Red, color.Red - 1, color.Red + 1);
        Assert.InRange(read.Green, color.Green - 1, color.Green + 1);
        Assert.InRange(read.Blue, color.Blue - 1, color.Blue + 1);
    }

    //a repository keeps many images that never show, so an image must not hold its decoded pixels
    [Fact]
    public void AnImage_KeepsItsEncodedBytes_NotItsPixels()
    {
        Register("nation_badges", "good", new() { ["nation0001.png"] = Png(First) });

        Assert.Equal(PackRead.Found, AssetPackRegistry.ReadBadgeImage(1, out var image));

        using (image)
            Assert.True(image!.IsLazyGenerated);
    }

    private static byte[] BadImage(string kind)
    {
        //noise, so that the pixel data is long enough to cut and to damage
        using var bitmap = new SKBitmap(32, 32);
        var random = new Random(1);

        for (var y = 0; y < 32; y++)
            for (var x = 0; x < 32; x++)
                bitmap.SetPixel(x, y, new SKColor((uint)random.Next() | 0xFF000000));

        var png = Png(bitmap);

        switch (kind)
        {
            case "empty":
                return [];
            case "cut":
                return png[..(png.Length / 2)];
            default:
                png.AsSpan(png.Length / 2, 64).Fill(0xFF);

                return png;
        }
    }

    //a size past the limit is not read: the read gives Missing also while the stream fails
    [Fact]
    public void AnEntryPastTheSizeLimit_IsMissing_AndIsNotRead()
    {
        (var archive, var stream) = Archive(new() { ["sfx_1.wav"] = [1, 2, 3] },
            buffer => SetDeclaredSize(buffer, (uint)AssetPack.MAX_ENTRY_BYTES + 1));
        var pack = new SfxPack(archive, Manifest("sound_effects", "a"));
        stream.Failure = FailureOf("io");

        Assert.Equal(PackRead.Missing, pack.ReadBytes(1, out var bytes));
        Assert.Null(bytes);
    }

    [Fact]
    public void AnEntryWhoseDataIsShorterThanItsSize_IsMissing()
    {
        byte[] data = [1, 2, 3, 4, 5, 6, 7, 8];
        (var archive, _) = Archive(new() { ["sfx_1.wav"] = data }, buffer => SetDeclaredSize(buffer, (uint)data.Length + 1));
        var pack = new SfxPack(archive, Manifest("sound_effects", "a"));

        Assert.Equal(PackRead.Missing, pack.ReadBytes(1, out var bytes));
        Assert.Null(bytes);
    }

    [Fact]
    public void ALookup_IsUnreadable_WithTheLowerPacksImage_WhenAHigherPackCannotBeRead()
    {
        var stream = Register("nation_badges", "first", new() { ["nation0001.png"] = Png(First) });
        Register("nation_badges", "second", new() { ["nation0001.png"] = Png(Second) });
        stream.Failure = FailureOf("io");

        Assert.Equal(PackRead.Unreadable, AssetPackRegistry.ReadBadgeImage(1, out var image));
        Assert.Equal(Second, ColorOf(image));

        stream.Failure = null;

        Assert.Equal(PackRead.Found, AssetPackRegistry.ReadBadgeImage(1, out image));
        Assert.Equal(First, ColorOf(image));
    }

    [Fact]
    public void ALookup_IsUnreadable_WithNoImage_WhenNoOtherPackHasTheKey()
    {
        var stream = Register("nation_badges", "first", new() { ["nation0001.png"] = Png(First) });
        Register("nation_badges", "second", new() { ["nation0002.png"] = Png(Second) });
        stream.Failure = FailureOf("io");

        Assert.Equal(PackRead.Unreadable, AssetPackRegistry.ReadBadgeImage(1, out var image));
        Assert.Null(image);
    }

    [Fact]
    public void ALookup_IsFound_WhenAPackThatCannotBeReadIsAfterThePackThatAnswers()
    {
        Register("nation_badges", "first", new() { ["nation0001.png"] = Png(First) });
        var stream = Register("nation_badges", "second", new() { ["nation0001.png"] = Png(Second) });
        stream.Failure = FailureOf("io");

        Assert.Equal(PackRead.Found, AssetPackRegistry.ReadBadgeImage(1, out var image));
        Assert.Equal(First, ColorOf(image));
    }

    [Fact]
    public void ATownMapLookup_IsUnreadable_WithTheLowerPacksImage_WhenAHigherPackCannotBeRead()
    {
        var stream = Register("town_maps", "first", new() { ["town_00001.png"] = Png(First) });
        Register("town_maps", "second", new() { ["town_00001.png"] = Png(Second) });
        stream.Failure = FailureOf("io");

        Assert.Equal(PackRead.Unreadable, AssetPackRegistry.ReadTownMap(1, out var image, out _));
        Assert.Equal(Second, ColorOf(image));

        stream.Failure = null;

        Assert.Equal(PackRead.Found, AssetPackRegistry.ReadTownMap(1, out image, out _));
        Assert.Equal(First, ColorOf(image));
    }

    [Fact]
    public void ATownMapLookup_IsUnreadable_WithNoImage_WhenNoOtherPackHasTheMap()
    {
        var stream = Register("town_maps", "first", new() { ["town_00001.png"] = Png(First) });
        Register("town_maps", "second", new() { ["town_00002.png"] = Png(Second) });

        Assert.Equal(PackRead.Missing, AssetPackRegistry.ReadTownMap(3, out var image, out var projection));
        Assert.Null(image);
        Assert.Null(projection);

        stream.Failure = FailureOf("io");

        Assert.Equal(PackRead.Unreadable, AssetPackRegistry.ReadTownMap(1, out image, out projection));
        Assert.Null(image);
        Assert.Null(projection);
    }

    [Fact]
    public void AThemePart_ThatCannotBeRead_IsUnreadable_WithNoPart()
    {
        (var archive, var stream) = Archive(new()
        {
            [UiThemePack.THEME_ENTRY_NAME] = Encoding.UTF8.GetBytes("""{ "parts": { "button.normal": { "file": "button.png" } } }"""),
            ["button.png"] = Png(First)
        });
        var pack = new UiThemePack(archive, Manifest("ui_theme", "theme"));

        stream.Failure = FailureOf("io");

        Assert.Equal(PackRead.Unreadable, pack.ReadPartImage("button.normal", out var part, out var image));
        Assert.Null(part);
        Assert.Null(image);

        stream.Failure = null;

        Assert.Equal(PackRead.Found, pack.ReadPartImage("button.normal", out part, out image));
        Assert.NotNull(part);
        Assert.Equal(First, ColorOf(image));
    }

    [Fact]
    public void ATheme_WhoseThemeJsonCannotBeRead_IsEmpty_UntilItReadsAfterTheRetryTime()
    {
        var now = 1_000L;
        (var archive, var stream) = Archive(new()
        {
            [UiThemePack.THEME_ENTRY_NAME] = Encoding.UTF8.GetBytes("""{ "parts": { "frame.panel": { "file": "p.png" } } }""")
        });
        stream.Failure = FailureOf("io");

        using var pack = new UiThemePack(archive, Manifest("ui_theme", "theme"), () => now);
        Assert.True(ReferenceEquals(UiTheme.Empty, pack.Theme));

        stream.Failure = null;
        Assert.False(pack.ReadThemeAgainIfDue());

        now += MissedKeys<string>.RETRY_MS;
        Assert.True(pack.ReadThemeAgainIfDue());
        Assert.True(pack.Theme.Parts.ContainsKey("frame.panel"));

        now += MissedKeys<string>.MAX_RETRY_MS;
        Assert.False(pack.ReadThemeAgainIfDue());
    }

    //a theme.json that the read finds with no failure is never read again
    [Fact]
    public void AThemeThatReads_IsNotReadAgain()
    {
        var now = 1_000L;
        (var archive, var stream) = Archive(new() { [UiThemePack.THEME_ENTRY_NAME] = Encoding.UTF8.GetBytes("{}") });

        using var pack = new UiThemePack(archive, Manifest("ui_theme", "theme"), () => now);
        var reads = stream.Reads;

        now += MissedKeys<string>.MAX_RETRY_MS;
        Assert.False(pack.ReadThemeAgainIfDue());
        Assert.Equal(reads, stream.Reads);
    }

    //the manifest reads and theme.json does not: the pack registers, so the player's selected theme stays the active
    //theme (with the flat look until theme.json reads), never another theme
    [Fact]
    public void Registration_KeepsATheme_WhoseThemeJsonCannotBeRead()
    {
        (var other, _) = Archive(new()
        {
            ["_manifest.json"] = Encoding.UTF8.GetBytes("""{ "schema_version": 1, "pack_id": "other", "content_type": "ui_theme" }"""),
            [UiThemePack.THEME_ENTRY_NAME] = Encoding.UTF8.GetBytes("{}")
        });
        (var archive, var stream) = Archive(new()
        {
            ["_manifest.json"] = Encoding.UTF8.GetBytes("""{ "schema_version": 1, "pack_id": "theme", "content_type": "ui_theme" }"""),
            [UiThemePack.THEME_ENTRY_NAME] = Encoding.UTF8.GetBytes("{}")
        });
        stream.FailFrom = LocalHeaderOffset(stream.GetBuffer(), 1);
        stream.Failure = FailureOf("io");

        AssetPackRegistry.TryRegisterPack("a-other.datf", () => other);
        AssetPackRegistry.TryRegisterPack("theme.datf", () => archive);
        AssetPackRegistry.SelectUiTheme("theme");

        var pack = AssetPackRegistry.GetUiThemePack();
        Assert.Equal("theme", pack?.Manifest.PackId);
        Assert.True(ReferenceEquals(UiTheme.Empty, pack!.Theme));
    }

    //a read again that fails again waits twice as long before the next read, and the theme stays empty
    [Fact]
    public void ATheme_WhoseThemeJsonFailsAgain_WaitsTwiceAsLong()
    {
        var now = 1_000L;
        (var archive, var stream) = Archive(new()
        {
            [UiThemePack.THEME_ENTRY_NAME] = Encoding.UTF8.GetBytes("""{ "parts": { "frame.panel": { "file": "p.png" } } }""")
        });
        stream.Failure = FailureOf("io");

        using var pack = new UiThemePack(archive, Manifest("ui_theme", "theme"), () => now);

        now += MissedKeys<string>.RETRY_MS;
        Assert.False(pack.ReadThemeAgainIfDue());
        Assert.True(ReferenceEquals(UiTheme.Empty, pack.Theme));

        stream.Failure = null;
        var reads = stream.Reads;
        now += MissedKeys<string>.RETRY_MS;
        Assert.False(pack.ReadThemeAgainIfDue());
        Assert.Equal(reads, stream.Reads);

        now += MissedKeys<string>.RETRY_MS;
        Assert.True(pack.ReadThemeAgainIfDue());
        Assert.True(pack.Theme.Parts.ContainsKey("frame.panel"));
    }

    //a theme.json that reads after the retry time but does not parse stays empty, and is not read again
    [Fact]
    public void ATheme_WhoseThemeJsonReadsLateAndDoesNotParse_StaysEmpty_AndIsNotReadAgain()
    {
        var now = 1_000L;
        (var archive, var stream) = Archive(new() { [UiThemePack.THEME_ENTRY_NAME] = Encoding.UTF8.GetBytes("{ not json") });
        stream.Failure = FailureOf("io");

        using var pack = new UiThemePack(archive, Manifest("ui_theme", "theme"), () => now);

        stream.Failure = null;
        now += MissedKeys<string>.RETRY_MS;
        Assert.False(pack.ReadThemeAgainIfDue());
        Assert.True(ReferenceEquals(UiTheme.Empty, pack.Theme));

        var reads = stream.Reads;
        now += MissedKeys<string>.MAX_RETRY_MS;
        Assert.False(pack.ReadThemeAgainIfDue());
        Assert.Equal(reads, stream.Reads);
    }

    [Theory]
    [InlineData(new PackRead[0], PackRead.Missing)]
    [InlineData(new[] { PackRead.Missing, PackRead.Missing }, PackRead.Missing)]
    [InlineData(new[] { PackRead.Unreadable, PackRead.Missing }, PackRead.Unreadable)]
    [InlineData(new[] { PackRead.Missing, PackRead.Unreadable }, PackRead.Unreadable)]
    public void PackWalk_IsUnreadable_WhenNoPackAnswers_AfterAPackThatCannotBeRead(PackRead[] reads, PackRead expected)
    {
        var walk = new PackWalk();

        foreach (var read in reads)
            Assert.False(walk.Take(read));

        Assert.Equal(expected, walk.NotFound);
    }

    [Theory]
    [InlineData(new[] { PackRead.Found }, PackRead.Found)]
    [InlineData(new[] { PackRead.Missing, PackRead.Found }, PackRead.Found)]
    [InlineData(new[] { PackRead.Unreadable, PackRead.Missing, PackRead.Found }, PackRead.Unreadable)]
    public void PackWalk_StopsAtTheFirstFound_AndIsUnreadable_AfterAPackThatCannotBeRead(PackRead[] reads, PackRead expected)
    {
        var walk = new PackWalk();

        for (var i = 0; i < reads.Length - 1; i++)
            Assert.False(walk.Take(reads[i]));

        Assert.True(walk.Take(reads[^1]));
        Assert.Equal(expected, walk.Found);
    }

    //the first entry's data starts after its 30-byte local header, its name and its extra field. a first deflate block
    //of type 3 is not valid, so the read gives an InvalidDataException at each try
    private static void BreakFirstEntry(byte[] buffer)
    {
        var dataStart = 30 + BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(26)) + BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(28));
        buffer[dataStart] = 0b111;
    }

    //the uncompressed size of the first entry in the central directory, which is the size that the archive gives
    private static void SetDeclaredSize(byte[] buffer, uint size)
        => BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(SignatureOffset(buffer, CENTRAL_HEADER, 0) + 24), size);
}
