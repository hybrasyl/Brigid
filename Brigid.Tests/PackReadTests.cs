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

    private const uint LOCAL_HEADER = 0x04034b50;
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

        Assert.Equal(PackRead.Unreadable, pack.ReadSfxBytes(1, out var bytes));
        Assert.Null(bytes);

        stream.Failure = null;

        Assert.Equal(PackRead.Found, pack.ReadSfxBytes(1, out bytes));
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

    //a size past the limit is not read: the read gives Missing also while the stream fails
    [Fact]
    public void AnEntryPastTheSizeLimit_IsMissing_AndIsNotRead()
    {
        (var archive, var stream) = Archive(new() { ["sfx_1.wav"] = [1, 2, 3] },
            buffer => SetDeclaredSize(buffer, (uint)AssetPack.MAX_ENTRY_BYTES + 1));
        var pack = new SfxPack(archive, Manifest("sound_effects", "a"));
        stream.Failure = FailureOf("io");

        Assert.Equal(PackRead.Missing, pack.ReadSfxBytes(1, out var bytes));
        Assert.Null(bytes);
    }

    [Fact]
    public void AnEntryWhoseDataIsShorterThanItsSize_IsMissing()
    {
        byte[] data = [1, 2, 3, 4, 5, 6, 7, 8];
        (var archive, _) = Archive(new() { ["sfx_1.wav"] = data }, buffer => SetDeclaredSize(buffer, (uint)data.Length + 1));
        var pack = new SfxPack(archive, Manifest("sound_effects", "a"));

        Assert.Equal(PackRead.Missing, pack.ReadSfxBytes(1, out var bytes));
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
    public void ATheme_WhoseThemeJsonCannotBeRead_IsNotMade()
    {
        (var archive, var stream) = Archive(new() { [UiThemePack.THEME_ENTRY_NAME] = Encoding.UTF8.GetBytes("{}") });
        stream.Failure = FailureOf("io");

        var thrown = Assert.Throws<IOException>(() => new UiThemePack(archive, Manifest("ui_theme", "theme")));
        Assert.Contains("'theme'", thrown.Message);
    }

    //the manifest reads and theme.json does not, so the registry skips the pack with a warning that names it, and
    //disposes its archive
    [Fact]
    public void Registration_SkipsATheme_WhoseThemeJsonCannotBeRead()
    {
        (var archive, var stream) = Archive(new()
        {
            ["_manifest.json"] = Encoding.UTF8.GetBytes("""{ "schema_version": 1, "pack_id": "theme", "content_type": "ui_theme" }"""),
            [UiThemePack.THEME_ENTRY_NAME] = Encoding.UTF8.GetBytes("{}")
        });
        stream.FailFrom = LocalHeaderOffset(stream.GetBuffer(), 1);
        stream.Failure = FailureOf("io");

        var warnings = new List<string>();
        void Collect(string line) => warnings.Add(line);
        AssetPackRegistry.WarningLogged += Collect;

        try
        {
            AssetPackRegistry.TryRegisterPack("theme.datf", () => archive);
        } finally
        {
            AssetPackRegistry.WarningLogged -= Collect;
        }

        Assert.Empty(AssetPackRegistry.UiThemePacks);
        var warning = Assert.Single(warnings);
        Assert.Contains("theme.datf", warning);
        Assert.Contains(UiThemePack.THEME_ENTRY_NAME, warning);
        Assert.Throws<ObjectDisposedException>(() => archive.Entries);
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

    private static long LocalHeaderOffset(byte[] buffer, int index) => SignatureOffset(buffer, LOCAL_HEADER, index);

    private static int SignatureOffset(byte[] buffer, uint signature, int index)
    {
        var left = index;

        for (var at = 0; at <= buffer.Length - 4; at++)
            if ((BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(at)) == signature) && (left-- == 0))
                return at;

        throw new InvalidOperationException($"no header {index} with signature {signature:X8}");
    }
}
