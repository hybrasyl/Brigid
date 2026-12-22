#region
using System.Collections.Frozen;
using Brigid.Data.Abstractions;
using Brigid.Data.AssetPacks;
using Chaos.DarkAges.Definitions;
using Brigid.Data.Models;
using Chaos.Extensions.Common;
using DALib.Data;
using DALib.Definitions;
using DALib.Drawing;
using DALib.Drawing.Virtualized;
using DALib.Extensions;
using Microsoft.Extensions.Caching.Memory;
using SkiaSharp;
#endregion

namespace Brigid.Data.Repositories;

public sealed class UiComponentRepository : RepositoryBase
{
    private readonly IDictionary<int, Palette> GuiPalettes = LoadGuiPalettes();

    //the prefab sets, read once at the start; a set with a ui_sprite_overrides frame that could not be read keeps the
    //legacy frame and is read again after the retry time (BRIG-227). Each set counts as pack art, so a set is replaced
    //at most one time. A replaced set is not disposed, because a panel built from it keeps its images; the cache
    //disposes only a set that never showed
    private readonly PackArtCache<string, ControlPrefabSet> PrefabSets;
    private readonly Lock PrefabLock = new();

    /// <summary>
    ///     Localized display names for <see cref="SocialStatus"/>, mirroring the original client's msg.tbl entries
    ///     (setoa.dat/msg.tbl, lines 36+). Indexed by the enum's byte value.
    /// </summary>
    public static readonly string[] SocialStatusNames =
    [
        "Awake",
        "DoNotDisturb",
        "DayDreaming",
        "Need Group",
        "Grouped",
        "Lone Hunter",
        "GroupHunting",
        "Need Help"
    ];

    public static string GetSocialStatusName(SocialStatus status)
    {
        var index = (byte)status;

        return index < SocialStatusNames.Length ? SocialStatusNames[index] : status.ToString();
    }

    public UiComponentRepository()
    {
        PrefabSets = new PackArtCache<string, ControlPrefabSet>(
            ReadPrefabSet,
            static _ => null,
            static set => set.Dispose(),
            comparer: StringComparer.OrdinalIgnoreCase);

        foreach (var archive in PrefabArchives)
            PreloadFromArchive(archive);
    }

    //the archives of the control files, in order: the first archive that has a name gives its set, at the preload and
    //at a read again
    private static DataArchive[] PrefabArchives => [DatArchives.Setoa, DatArchives.Cious];

    /// <inheritdoc />
    protected override void ConfigureEntry(ICacheEntry entry) => entry.SetPriority(CacheItemPriority.NeverRemove);

    /// <summary>
    ///     The prefab set of <paramref name="key" />, or null. A set with a frame that could not be read is read again
    ///     after the retry time, and a later get gives the new set.
    /// </summary>
    public ControlPrefabSet? Get(string key)
    {
        using var scope = PrefabLock.EnterScope();

        return PrefabSets.Get(key);
    }

    /// <summary>
    ///     Returns the EpfFrame metadata (dimensions, offsets) for a specific frame in an EPF file from setoa.dat.
    /// </summary>
    public EpfFrame? GetEpfFrame(string fileName, int frameIndex)
    {
        if (!DatArchives.Setoa.TryGetValue(fileName, out var entry))
            return null;

        var epf = GetOrCreate($"EPF_{fileName}", () => EpfView.FromEntry(entry));

        if ((frameIndex < 0) || (frameIndex >= epf.Count))
            return null;

        return epf[frameIndex];
    }

    /// <summary>
    ///     The number of frames of an EPF file in setoa.dat that renders with a GUI palette, or 0. A
    ///     <c>ui_sprite_overrides</c> pack can replace these frames, and no more.
    /// </summary>
    public int GetEpfFrameCount(string fileName)
    {
        if (!DatArchives.Setoa.TryGetValue(fileName, out var entry) || !GuiPalettes.ContainsKey(GetGuiPaletteNumber(fileName)))
            return 0;

        return GetOrCreate($"EPF_{fileName}", () => EpfView.FromEntry(entry)).Count;
    }

    /// <summary>
    ///     One frame of an EPF file in setoa.dat, rendered with its GUI palette, or null. The legacy art only: the caller
    ///     asks the <c>ui_sprite_overrides</c> packs first.
    /// </summary>
    public SKImage? GetLegacyEpfImage(string fileName, int frameIndex)
    {
        if (!DatArchives.Setoa.TryGetValue(fileName, out var entry)
            || !GuiPalettes.TryGetValue(GetGuiPaletteNumber(fileName), out var palette))
            return null;

        var epf = GetOrCreate($"EPF_{fileName}", () => EpfView.FromEntry(entry));

        return (frameIndex >= 0) && (frameIndex < epf.Count) ? Graphics.RenderImage(epf[frameIndex], palette) : null;
    }

    /// <summary>
    ///     Loads a field image from setoa.dat using its co-located palette (fieldName.epf + fieldName.pal) rather than the GUI
    ///     palette.
    /// </summary>
    public SKImage? GetFieldImage(string fieldName)
    {
        if (!DatArchives.Setoa.TryGetValue($"{fieldName}.epf", out var epfEntry))
            return null;

        if (!DatArchives.Setoa.TryGetValue($"{fieldName}.pal", out var palEntry))
            return null;

        var epf = EpfView.FromEntry(epfEntry);
        var palette = Palette.FromEntry(palEntry);

        if (epf.Count == 0)
            return null;

        return Graphics.RenderImage(epf[0], palette);
    }

    /// <summary>
    ///     Determines which GUI palette number to use for a given EPF image name, based on filename prefix matching.
    /// </summary>
    /// <remarks>
    ///     The prefix-to-palette mapping is derived from ChaosAssetManager's RenderUtil setoa dispatch table.
    /// </remarks>

    // ReSharper disable once CognitiveComplexity
    private static int GetGuiPaletteNumber(string imageName)
    {
        //exceptions — must be checked before their broader prefix matches below
        if (imageName.StartsWithI("dlgcre01"))
            return 8;

        if (imageName.StartsWithI("gbicon02") || imageName.StartsWithI("mernum"))
            return 0;

        if (imageName.StartsWithI("emot00") || imageName.StartsWithI("emotdlg"))
            return 0;

        if (imageName.StartsWithI("lsbackm"))
            return 0;

        if (imageName.StartsWithI("setup12") || imageName.StartsWithI("setup13") || imageName.StartsWithI("setup14"))
            return 0;

        //1
        if (imageName.StartsWithI("gbicon12") || imageName.StartsWithI("orb"))
            return 1;

        //2
        if (imageName.StartsWithI("gbicon01") || imageName.StartsWithI("gbicon03"))
            return 2;

        //3
        if (imageName.StartsWithI("emot")
            || imageName.StartsWithI("equip02")
            || imageName.StartsWithI("mouse")
            || imageName.StartsWithI("legends"))
            return 3;

        if (imageName.StartsWithI("lback")
            || imageName.StartsWithI("dlgcre")
            || imageName.StartsWithI("lod0")
            || imageName.StartsWithI("setup"))
            return 4;

        if (imageName.StartsWithI("nation"))
            return 5;

        if (imageName.StartsWithI("skill0") || imageName.StartsWithI("spell0"))
            return 6;

        if (imageName.StartsWithI("lodbk"))
            return 7;

        if (imageName.StartsWithI("staff"))
            return 9;

        if (imageName.StartsWithI("lsback") || imageName.StartsWithI("lss") || imageName.StartsWithI("leicon"))
            return 10;

        if (imageName.StartsWithI("ldi"))
            return 11;

        if (imageName.StartsWithI("lwmap") || imageName.StartsWithI("tmapv"))
            return 12;

        if (imageName.StartsWithI("bw_back") || imageName.StartsWithI("bw_check"))
            return 13;

        if (imageName.StartsWithI("kdesc") || imageName.StartsWithI("key") || imageName.StartsWithI("khotkey"))
            return 14;

        if (imageName.StartsWithI("lg_"))
            return 15;

        if (imageName.StartsWithI("bw_flag"))
            return 16;

        if (imageName.StartsWithI("album_b") || imageName.EqualsI("album"))
            return 17;

        return 0;
    }

    /// <summary>
    ///     Loads a single EPF frame from Legend.dat rendered with the appropriate GUI palette.
    /// </summary>
    public SKImage? GetLegendEpfImage(string fileName, int frameIndex = 0)
    {
        if (!DatArchives.Legend.TryGetValue(fileName, out var entry))
            return null;

        return RenderEpfFrame(entry, fileName, frameIndex);
    }

    /// <summary>
    ///     Returns the GUI palette for the given EPF filename, determined by prefix matching.
    /// </summary>
    public Palette? GetLegendPalette(string fileName)
    {
        var palNum = GetGuiPaletteNumber(fileName);

        return GuiPalettes.TryGetValue(palNum, out var palette) ? palette : null;
    }


    /// <summary>
    ///     Loads a single frame from an EPF file in national.dat rendered with legend.pal.
    /// </summary>
    public SKImage? GetNationalEpfImage(string fileName, int frameIndex = 0)
    {
        if (!DatArchives.National.TryGetValue(fileName, out var entry))
            return null;

        var epf = EpfView.FromEntry(entry);

        if ((frameIndex < 0) || (frameIndex >= epf.Count))
            return null;

        return Graphics.RenderImage(epf[frameIndex], LegendPalette.GetPalette());
    }

    /// <summary>
    ///     Returns the total frame count of an EPF file in national.dat, or 0 if not found.
    /// </summary>
    public int GetNationalEpfFrameCount(string fileName)
    {
        if (!DatArchives.National.TryGetValue(fileName, out var entry))
            return 0;

        var epf = EpfView.FromEntry(entry);

        return epf.Count;
    }

    /// <summary>
    ///     Loads a single frame from an SPF file in national.dat as an SKImage.
    /// </summary>
    public SKImage? GetNationalSpfImage(string fileName, int frameIndex = 0)
    {
        var spf = GetOrCreateOrNull($"NSPF_{fileName}", () => LoadNationalSpfFile(fileName));

        if (spf is null || (frameIndex >= spf.Count))
            return null;

        return SpfRenderer.RenderFrame(spf, frameIndex);
    }

    /// <summary>
    ///     One frame of an SPF file in setoa.dat, or null. The legacy art only: the caller asks the
    ///     <c>ui_sprite_overrides</c> packs first.
    /// </summary>
    public SKImage? GetLegacySpfImage(string fileName, int frameIndex = 0)
    {
        var spf = GetOrCreateOrNull($"SPF_{fileName}", () => LoadSpfFile(fileName));

        if (spf is null || (frameIndex < 0) || (frameIndex >= spf.Count))
            return null;

        return SpfRenderer.RenderFrame(spf, frameIndex);
    }

    private static FrozenDictionary<int, Palette> LoadGuiPalettes()
    {
        var palettes = Palette.FromArchive("gui", DatArchives.Setoa);

        //match original client behavior: copy entry[0] to entry[255], then entry[0] becomes transparent at render time
        foreach (var palette in palettes.Values)
            palette[255] = palette[0];

        return palettes.ToFrozenDictionary();
    }

    private static SpfView? LoadNationalSpfFile(string fileName)
    {
        if (!DatArchives.National.TryGetValue(fileName, out var entry))
            return null;

        return SpfView.FromEntry(entry);
    }

    private PackRead ReadPrefabSet(string key, out ControlPrefabSet? set)
    {
        set = null;
        var txtKey = key.WithExtension(".txt");

        DataArchiveEntry? entry = null;

        foreach (var archive in PrefabArchives)
            if (archive.TryGetValue(txtKey, out entry))
                break;

        if (entry is null)
            return PackRead.Missing;

        try
        {
            set = ResolvePrefabSet(key, ControlFile.FromEntry(entry), out var read);

            return read;
        }
        //rule 6 exemption: corrupt asset -> graceful null fallback (no validate-before-parse path)
        catch
        {
            set = null;

            return PackRead.Missing;
        }
    }

    private static SpfView? LoadSpfFile(string fileName)
    {
        if (!DatArchives.Setoa.TryGetValue(fileName, out var entry))
            return null;

        return SpfView.FromEntry(entry);
    }

    private void PreloadFromArchive(DataArchive archive)
    {
        var controlFiles = ControlFile.FromArchive(archive);

        foreach ((var name, var controlFile) in controlFiles)
            if (!PrefabSets.Contains(name))
            {
                var set = ResolvePrefabSet(name, controlFile, out var read);
                PrefabSets.Prime(name, read, set);
            }
    }

    private SKImage? RenderEpfFrame(DataArchiveEntry entry, string imageName, int frameIndex)
    {
        var palNum = GetGuiPaletteNumber(imageName);

        if (!GuiPalettes.TryGetValue(palNum, out var palette))
            return null;

        var epf = EpfView.FromEntry(entry);

        if ((frameIndex < 0) || (frameIndex >= epf.Count))
            return null;

        return Graphics.RenderImage(epf[frameIndex], palette);
    }

    /// <summary>
    ///     The <c>ui_sprite_overrides</c> art of a prefab image, which the control file names by its stem only: every
    ///     pack is asked for the <c>.epf</c> name before any pack is asked for the <c>.spf</c> name, the order of the
    ///     legacy lookup. The result is <see cref="PackRead.Unreadable" /> when a read before the art, or of the art,
    ///     could not be read. The caller owns the image.
    /// </summary>
    internal static PackRead ReadPrefabOverride(string imageName, int frameIndex, out SKImage? image)
    {
        var walk = new PackWalk();

        foreach (var fileName in (ReadOnlySpan<string>)[imageName.WithExtension(".epf"), imageName.WithExtension(".spf")])
            if (walk.TakeImage(AssetPackRegistry.ReadUiSprite(fileName, frameIndex, out image), image))
                return walk.Found;

        image = null;

        return walk.NotFound;
    }

    private SKImage? RenderFrame(string imageName, int frameIndex, ref bool unreadable)
    {
        var read = ReadPrefabOverride(imageName, frameIndex, out var overrideImage);
        unreadable |= read == PackRead.Unreadable;

        if (overrideImage is not null)
            return overrideImage;

        var epfName = imageName.WithExtension(".epf");
        var spfName = imageName.WithExtension(".spf");

        //legacy: try epf first, then spf
        if (DatArchives.Setoa.TryGetValue(epfName, out var entry) || DatArchives.Cious.TryGetValue(epfName, out entry))
            return RenderEpfFrame(entry, imageName, frameIndex);

        if (DatArchives.Setoa.TryGetValue(spfName, out entry) || DatArchives.Cious.TryGetValue(spfName, out entry))
            return RenderSpfFrame(entry, frameIndex);

        return null;
    }

    private static SKImage? RenderSpfFrame(DataArchiveEntry entry, int frameIndex)
    {
        var spf = SpfView.FromEntry(entry);

        if ((frameIndex < 0) || (frameIndex >= spf.Count))
            return null;

        return SpfRenderer.RenderFrame(spf, frameIndex);
    }

    //read is Unreadable when a frame's override could not be read, so the set is read again later
    private ControlPrefabSet ResolvePrefabSet(string name, ControlFile controlFile, out PackRead read)
    {
        var set = new ControlPrefabSet(name);
        var unreadable = false;
        var dumpPrefabs = Environment.GetEnvironmentVariable("CHAOS_PREFAB_DUMP") == "1";

        foreach (var control in controlFile)
        {
            var images = new List<SKImage>();

            if (control.Images is not null)
                foreach ((var imageName, var frameIndex) in control.Images)
                {
                    if (dumpPrefabs)
                        Console.Error.WriteLine($"[prefab-dump] {name}/{control.Name} -> {imageName}[{frameIndex}]");

                    var image = RenderFrame(imageName, frameIndex, ref unreadable);

                    if (image is not null)
                        images.Add(image);
                }

            set.Add(
                new ControlPrefab
                {
                    Control = control,
                    Images = images
                });
        }

        read = unreadable ? PackRead.Unreadable : PackRead.Found;

        return set;
    }
}