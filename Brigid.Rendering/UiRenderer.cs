#region
using System.Buffers;
using Brigid.Data;
using Brigid.Data.AssetPacks;
using Brigid.Data.Models;
using Brigid.Rendering.Utility;
using Chaos.DarkAges.Definitions;
using DALib.Drawing;
using DALib.Utility;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SkiaSharp;
#endregion

namespace Brigid.Rendering;

/// <summary>
///     Cached UI texture renderer. Deduplicates GPU textures across all UI consumers via a dictionary-backed cache. All
///     returned textures are <see cref="CachedTexture2D" /> whose Dispose is a no-op — only this renderer can release GPU
///     memory. Single instance owned by ChaosGame, exposed via <see cref="Instance" />. The art that a pack can give is
///     in a <see cref="PackArtCache{TKey,TValue}" /> for each kind (BRIG-227): a pack read that could not be read keeps
///     the fallback and is read again after the retry time, so a control shows the pack art at its next bind.
/// </summary>
public sealed class UiRenderer : IDisposable
{
    private const int CHECKER_SIZE = 32;
    private const int CELL_SIZE = ImageUtil.MISSING_ASSET_CELL_SIZE;
    private static readonly Color CheckerA = ImageUtil.MissingAssetColorA; //neon purple
    private static readonly Color CheckerB = ImageUtil.MissingAssetColorB; //neon green

    private const int MAX_ATLAS_ENTRY_SIZE = 512;

    /// <summary>The SPF file of the legacy nation badges: frame <c>nationId - 1</c>.</summary>
    internal const string NATION_SPF = "_nui_nat.spf";

    //the art that no pack gives: the national.dat frames, and the pack art that is cached only when a pack gives it
    private readonly Dictionary<string, CachedTexture2D> Cache = new(StringComparer.OrdinalIgnoreCase);

    private readonly PackArtCache<(int SpriteId, byte Color), Art> Items;
    private readonly PackArtCache<ushort, Art> Skills;
    private readonly PackArtCache<ushort, Art> Spells;
    private readonly PackArtCache<ushort, Art> HalfSpells;
    private readonly PackArtCache<byte, Art> Nations;
    private readonly PackArtCache<string, Art> Fields;
    private readonly PackArtCache<(string File, int Frame), Art> EpfFrames;
    private readonly PackArtCache<(string File, int Frame), Art> SpfFrames;

    //a tint is made again when its icon was read again; a prefab frame when its set was read again
    private readonly SourcedCache<Texture2D, CachedTexture2D> Tints = new(Release, LeaveAtlas);
    private readonly SourcedCache<ControlPrefabSet, CachedTexture2D> PrefabTextures = new(Release, LeaveAtlas);

    private readonly GraphicsDevice Device;
    private readonly Dictionary<string, int> EpfFrameCounts = new(StringComparer.OrdinalIgnoreCase);
    private CachedTexture2D? MissingTextureField;
    private TextureAtlas? UiAtlas;

    public static UiRenderer? Instance { get; set; }

    /// <summary>
    ///     A neon green/purple checkerboard texture returned when an asset fails to load. 32x32, 4px cells.
    /// </summary>
    public Texture2D MissingTexture => MissingTextureField ??= ImageUtil.BuildCheckerCached(Device, CHECKER_SIZE, CELL_SIZE, CheckerA, CheckerB);

    public UiRenderer(GraphicsDevice device)
    {
        Device = device;
        Items = NewCache<(int SpriteId, byte Color)>(ReadItem, LegacyItem);
        Skills = NewCache<ushort>((id, out art) => ReadAbility("skill", id, out art), id => LegacyAbility(DataContext.PanelSprites.GetSkillIcon(id)));
        Spells = NewCache<ushort>((id, out art) => ReadAbility("spell", id, out art), id => LegacyAbility(DataContext.PanelSprites.GetSpellIcon(id)));
        HalfSpells = NewCache<ushort>(ReadHalfSpell, LegacyHalfSpell);
        Nations = NewCache<byte>(ReadNation, LegacyNation);
        Fields = NewCache<string>(ReadField, LegacyField, StringComparer.OrdinalIgnoreCase);
        EpfFrames = NewCache<(string File, int Frame)>(ReadUiSprite, key => ArtOf(DataContext.UserControls.GetLegacyEpfImage(key.File, key.Frame), false), FileFrameComparer.Instance);
        SpfFrames = NewCache<(string File, int Frame)>(ReadUiSprite, key => ArtOf(DataContext.UserControls.GetLegacySpfImage(key.File, key.Frame), false), FileFrameComparer.Instance);
    }

    public void Dispose() => Clear();

    /// <summary>
    ///     Builds a texture atlas from all currently cached UI textures. Textures larger than 512px in either dimension are
    ///     skipped. After building, CachedTexture2D entries have their AtlasRegion set so AtlasHelper.Draw() can route draws
    ///     through the atlas. Safe to call multiple times — rebuilds from scratch each time.
    /// </summary>
    public void BuildAtlas()
    {
        //dispose previous atlas and clear regions
        UiAtlas?.Dispose();
        UiAtlas = null;

        foreach ((_, var texture) in AllTextures())
            texture.AtlasRegion = null;

        var atlas = new TextureAtlas(Device, PackingMode.Shelf);

        foreach ((var key, var texture) in AllTextures())
        {
            if ((texture.Width > MAX_ATLAS_ENTRY_SIZE) || (texture.Height > MAX_ATLAS_ENTRY_SIZE))
                continue;

            if (texture.IsDisposed)
                continue;

            atlas.Add(key, texture);
        }

        atlas.Build();

        //set atlasregion on each cached texture that was packed
        foreach ((var key, var texture) in AllTextures())
        {
            var region = atlas.TryGetRegion(key);

            if (region.HasValue)
                texture.AtlasRegion = region.Value;
        }

        UiAtlas = atlas;
    }

    public void Clear()
    {
        UiAtlas?.Dispose();
        UiAtlas = null;

        foreach (var texture in Cache.Values)
            Release(texture);

        Cache.Clear();
        Items.Clear();
        Skills.Clear();
        Spells.Clear();
        HalfSpells.Clear();
        Nations.Clear();
        Fields.Clear();
        EpfFrames.Clear();
        SpfFrames.Clear();
        Tints.Clear();
        PrefabTextures.Clear();
        EpfFrameCounts.Clear();

        MissingTextureField?.ForceDispose();
        MissingTextureField = null;
    }

    //every cached texture with a key that is unique in the atlas; the replaced textures are not in it
    private IEnumerable<(string Key, CachedTexture2D Texture)> AllTextures()
    {
        foreach ((var key, var texture) in Cache)
            yield return (key, texture);

        foreach ((var key, var art) in Items.Entries)
            yield return ($"item:{key.SpriteId}:{key.Color}", art.Texture);

        foreach ((var key, var art) in Skills.Entries)
            yield return ($"skill:{key}", art.Texture);

        foreach ((var key, var art) in Spells.Entries)
            yield return ($"spell:{key}", art.Texture);

        foreach ((var key, var art) in HalfSpells.Entries)
            yield return ($"spell_half:{key}", art.Texture);

        foreach ((var key, var art) in Nations.Entries)
            yield return ($"nation:{key}", art.Texture);

        foreach ((var key, var art) in Fields.Entries)
            yield return ($"field:{key}", art.Texture);

        foreach ((var key, var art) in EpfFrames.Entries)
            yield return ($"epf:{key.File}:{key.Frame}", art.Texture);

        foreach ((var key, var art) in SpfFrames.Entries)
            yield return ($"spf:{key.File}:{key.Frame}", art.Texture);

        foreach ((var key, var texture) in Tints.Entries)
            yield return (key, texture);

        foreach ((var key, var texture) in PrefabTextures.Entries)
            yield return (key, texture);
    }

    private PackArtCache<TKey, Art> NewCache<TKey>(
        PackArtReader<TKey, Art> read,
        Func<TKey, Art?> fallback,
        IEqualityComparer<TKey>? comparer = null) where TKey : notnull
        => new(
            read,
            fallback,
            static art => Release(art.Texture),
            replaced: static (_, art) =>
            {
                if (art is not null)
                    LeaveAtlas(art.Texture);
            },
            comparer: comparer);

    private static void Release(CachedTexture2D texture)
    {
        texture.AtlasRegion = null;
        texture.ForceDispose();
    }

    //a replaced texture can still draw from a bound control, but a later atlas does not hold it
    private static void LeaveAtlas(CachedTexture2D texture) => texture.AtlasRegion = null;

    private CachedTexture2D Convert(SKImage image)
        => TextureConverter.ConvertImage(image, static (d, w, h) => new CachedTexture2D(d, w, h));

    //the art of an image, which this disposes
    private Art? ArtOf(SKImage? image, bool fromPack)
    {
        if (image is null)
            return null;

        using (image)
            return new Art(Convert(image), fromPack);
    }

    private PackRead ReadItem((int SpriteId, byte Color) key, out Art? art)
    {
        var read = ItemIconSource.ReadFromPacks(key.SpriteId, key.Color, out var image);
        art = image is { } item ? ArtOf(item.Image, true) : null;

        return read;
    }

    private Art? LegacyItem((int SpriteId, byte Color) key)
        => ItemIconSource.LoadFromLegacy(key.SpriteId, key.Color) is { } item ? ArtOf(item.Image, false) : null;

    private PackRead ReadAbility(string prefix, ushort spriteId, out Art? art)
    {
        var read = AssetPackRegistry.ReadIconImage(prefix, spriteId, out var image);
        art = ArtOf(image, true);

        return read;
    }

    private Art? LegacyAbility(Palettized<EpfFrame>? palettized)
        => RenderSprite(palettized) is { } texture ? new Art(texture, false) : null;

    private PackRead ReadHalfSpell(ushort iconId, out Art? art)
    {
        var read = AssetPackRegistry.ReadIconImage("spell", iconId, out var image);
        art = HalfSizeArt(image, true);

        return read;
    }

    private Art? LegacyHalfSpell(ushort iconId)
    {
        var palettized = DataContext.PanelSprites.GetSpellIcon(iconId);

        return palettized is null ? null : HalfSizeArt(Graphics.RenderImage(palettized.Entity, palettized.Palette), false);
    }

    //the half-size art of an image, which this disposes
    private Art? HalfSizeArt(SKImage? source, bool fromPack)
    {
        if (source is null)
            return null;

        using (source)
        {
            //2x2 box filter samples the top-left (HALF_SPELL_ICON*2)x(HALF_SPELL_ICON*2) of the source.
            //legacy 31x31 EPF drops 1px edge; modern 32x32 .datf drops 2px — imperceptible at 15x15.
            //the filter reads a block of (HALF_SPELL_ICON*2) px on each side: a smaller pack icon is first scaled up to it
            var halvedPixels = HalfSizePixels(source, HALF_SPELL_ICON);

            using var halfBitmap = new SKBitmap(
                new SKImageInfo(
                    HALF_SPELL_ICON,
                    HALF_SPELL_ICON,
                    SKColorType.Rgba8888,
                    SKAlphaType.Premul));
            halfBitmap.Pixels = halvedPixels;

            using var halfImage = SKImage.FromBitmap(halfBitmap);

            return new Art(Convert(halfImage), fromPack);
        }
    }

    private PackRead ReadNation(byte nationId, out Art? art)
    {
        var read = ReadNationBadge(nationId, out var image);
        art = ArtOf(image, true);

        return read;
    }

    private Art? LegacyNation(byte nationId) => ArtOf(DataContext.UserControls.GetLegacySpfImage(NATION_SPF, nationId - 1), false);

    /// <summary>
    ///     The pack art of a nation badge: the <c>nation_badges</c> packs, then the <c>ui_sprite_overrides</c> frame
    ///     <c>nationId - 1</c> of <see cref="NATION_SPF" />, the frame of the legacy badge. The caller owns the image.
    /// </summary>
    internal static PackRead ReadNationBadge(byte nationId, out SKImage? image)
    {
        var walk = new PackWalk();

        if (walk.TakeImage(AssetPackRegistry.ReadBadgeImage(nationId, out image), image)
            || walk.TakeImage(AssetPackRegistry.ReadUiSprite(NATION_SPF, nationId - 1, out image), image))
            return walk.Found;

        return walk.NotFound;
    }

    private PackRead ReadField(string fieldName, out Art? art)
    {
        var read = AssetPackRegistry.ReadFieldImage(fieldName, out var image);
        art = ArtOf(image, true);

        return read;
    }

    private Art? LegacyField(string fieldName) => ArtOf(DataContext.UserControls.GetFieldImage(fieldName), false);

    private PackRead ReadUiSprite((string File, int Frame) key, out Art? art)
    {
        var read = AssetPackRegistry.ReadUiSprite(key.File, key.Frame, out var image);
        art = ArtOf(image, true);

        return read;
    }

    /// <summary>
    ///     Returns the number of frames in an EPF file of setoa.dat; a <c>ui_sprite_overrides</c> pack can replace these
    ///     frames.
    /// </summary>
    public int GetEpfFrameCount(string fileName)
    {
        if (!EpfFrameCounts.TryGetValue(fileName, out var count))
            EpfFrameCounts[fileName] = count = DataContext.UserControls.GetEpfFrameCount(fileName);

        return count;
    }

    /// <summary>
    ///     One EPF frame of setoa.dat (GUI palette), or its <c>ui_sprite_overrides</c> frame, cached. A frame past the end
    ///     of the file gives <see cref="MissingTexture" />.
    /// </summary>
    public Texture2D GetEpfTexture(string fileName, int frameIndex)
    {
        if ((frameIndex < 0) || (frameIndex >= GetEpfFrameCount(fileName)))
            return MissingTexture;

        return EpfFrames.Get((fileName, frameIndex))?.Texture ?? MissingTexture;
    }

    /// <summary>
    ///     A world map field background: the <c>world_maps</c> pack image, else the field EPF with its own PAL from
    ///     setoa.dat.
    /// </summary>
    public Texture2D GetFieldImage(string fieldName) => Fields.Get(fieldName)?.Texture ?? MissingTexture;

    /// <summary>
    ///     Returns the cached full-panel town-map texture supplied by a <c>town_maps</c> .datf pack for the given map
    ///     ID, or null when no pack provides one — signalling the caller to fall back to the legacy
    ///     <c>national.dat</c> town-map composite. Unlike <see cref="GetFieldImage" /> there is no built-in art
    ///     fallback here (the legacy path is a multi-layer composite the control assembles itself), so absence must be
    ///     distinguishable from a missing-texture placeholder. Only a pack image is cached, so a map with no pack image
    ///     asks the packs again at the next call.
    /// </summary>
    public Texture2D? GetTownMapImage(short mapId)
    {
        var key = $"townmap:{mapId}";

        if (Cache.TryGetValue(key, out var cached))
            return cached;

        AssetPackRegistry.ReadTownMapImage(mapId, out var modern);

        if (modern is not null)
            using (modern)
            {
                var texture = Convert(modern);
                Cache[key] = texture;

                return texture;
            }

        return null;
    }

    /// <summary>The side of a half-size spell icon: the effect bars draw it.</summary>
    public const int HALF_SPELL_ICON = 15;

    /// <summary>
    ///     Renders and caches a half-size (15x15) spell icon for the effect bar. Tries the modern .datf pack first,
    ///     falls back to the legacy EPF sheet. The 15x15 downscale happens on whichever source is used — no 1px offset
    ///     math needed at this size since the icon is being rescaled anyway.
    /// </summary>
    public Texture2D GetHalfSizeSpellIcon(ushort iconId) => HalfSpells.Get(iconId)?.Texture ?? MissingTexture;

    //the pixels of the half-size icon of an image: side x side, from a block of side * 2 px on each side
    internal static SKColor[] HalfSizePixels(SKImage image, int side)
    {
        using var source = ToDownsampleSource(image, side * 2);

        return ImageUtil.DownsampleIcon(source.Pixels, source.Width, side, side);
    }

    //the bitmap of an image, scaled up to side size when it is smaller than that on an axis
    internal static SKBitmap ToDownsampleSource(SKImage image, int size)
    {
        if ((image.Width >= size) && (image.Height >= size))
            return SKBitmap.FromImage(image);

        var scaled = new SKBitmap(new SKImageInfo(size, size, SKColorType.Rgba8888, SKAlphaType.Premul));

        using (var canvas = new SKCanvas(scaled))
        {
            canvas.Clear(SKColors.Transparent);
            canvas.DrawImage(image, new SKRect(0, 0, size, size), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None));
        }

        return scaled;
    }

    /// <summary>
    ///     Renders and caches an item icon for the inventory, bank, shop, item menu, exchange and equipment surfaces.
    ///     <paramref name="sprite" /> can carry the 0x8000 wire flag. <see cref="ItemIconSource" /> gives the image: the
    ///     <c>item_icons</c> packs first, then the legacy EPF. A pack icon gets the offset that centres it in the legacy
    ///     31×31 slot (see <see cref="IconTexture.FromPack" />); a legacy icon gets none.
    /// </summary>
    public IconTexture GetItemIcon(ushort sprite, DisplayColor color = DisplayColor.Default)
    {
        if (Items.Get((ItemSpriteIds.ToSpriteId(sprite), (byte)color)) is not { } art)
            return IconTexture.Legacy(MissingTexture);

        return art.FromPack ? IconTexture.FromPack(art.Texture) : IconTexture.Legacy(art.Texture);
    }

    /// <summary>
    ///     Loads a single EPF frame from national.dat (legend.pal) and caches the resulting texture.
    /// </summary>
    public Texture2D GetNationalEpfTexture(string fileName, int frameIndex = 0)
    {
        var key = $"nepf:{fileName}:{frameIndex}";

        if (Cache.TryGetValue(key, out var cached))
            return cached;

        using var image = DataContext.UserControls.GetNationalEpfImage(fileName, frameIndex);

        if (image is null)
            return MissingTexture;

        var texture = Convert(image);
        Cache[key] = texture;

        return texture;
    }

    /// <summary>
    ///     Loads a single SPF frame from national.dat and caches the resulting texture.
    /// </summary>
    public Texture2D GetNationalSpfTexture(string fileName, int frameIndex = 0)
    {
        var key = $"nspf:{fileName}:{frameIndex}";

        if (Cache.TryGetValue(key, out var cached))
            return cached;

        using var image = DataContext.UserControls.GetNationalSpfImage(fileName, frameIndex);

        if (image is null)
            return MissingTexture;

        var texture = Convert(image);
        Cache[key] = texture;

        return texture;
    }

    /// <summary>
    ///     Returns the texture for a specific image index within a named control of a ControlPrefabSet. A set that the
    ///     repository read again gives a new texture.
    /// </summary>
    public Texture2D GetPrefabTexture(string prefabSetName, string controlName, int imageIndex)
    {
        var prefabSet = DataContext.UserControls.Get(prefabSetName);

        if (prefabSet is null || !prefabSet.Contains(controlName))
            return MissingTexture;

        if ((imageIndex < 0) || (imageIndex >= prefabSet[controlName].Images.Count))
            return MissingTexture;

        return PrefabTextures.Get(
            $"prefab:{prefabSetName}:{controlName}:{imageIndex}",
            prefabSet,
            (Renderer: this, Control: controlName, Index: imageIndex),
            static (set, at) => at.Renderer.Convert(set[at.Control].Images[at.Index]));
    }

    /// <summary>
    ///     Returns a cached nation badge texture for the given nation ID. Tries the modern .datf nation-badge pack
    ///     first, then the <c>ui_sprite_overrides</c> frame, and falls back to frame (<c>nationId - 1</c>) of the legacy
    ///     <c>_nui_nat.spf</c>. Callers assign the result to a <see cref="UIImage" />; the image scales to fit its placed
    ///     bounds regardless of source dimensions.
    /// </summary>
    public Texture2D GetNationBadge(byte nationId) => Nations.Get(nationId)?.Texture ?? MissingTexture;

    /// <summary>
    ///     Returns a cached legend-mark icon texture for the given icon ID. Tries the modern <c>.datf</c>
    ///     legend-mark-icon pack first, falls back to frame <paramref name="iconId" /> of the legacy
    ///     <c>legends.epf</c> sheet (<c>setoa.dat</c>, gui palette 3). Unlike nation badges and ability icons, legend
    ///     mark IDs are <b>0-based</b> — the wire byte is used directly as the EPF frame index, so
    ///     <c>legend0000.png</c> replaces server icon ID 0. A pack can give an id past the last frame of the sheet. Null
    ///     when no pack and no frame has the id (BRIG-151).
    /// </summary>
    public Texture2D? GetLegendMarkIcon(byte iconId)
    {
        var key = $"legend:{iconId}";

        if (Cache.TryGetValue(key, out var cached))
            return cached;

        //modern path: pack PNG decoded via SkiaSharp
        AssetPackRegistry.ReadLegendMarkImage(iconId, out var modernImage);

        if (modernImage is not null)
            try
            {
                var modernTex = Convert(modernImage);
                Cache[key] = modernTex;

                return modernTex;
            }
            finally
            {
                modernImage.Dispose();
            }

        //legacy path: frame iconId of legends.epf — GetEpfTexture caches under its own epf frame key, so we don't
        //re-cache under "legend:{iconId}". The legend: key is reserved for modern-pack results, so a lookup that no pack
        //answered asks the packs again at the next call. An id past the last frame gives null, not the missing texture.
        return iconId < GetEpfFrameCount("legends.epf") ? GetEpfTexture("legends.epf", iconId) : null;
    }

    /// <summary>
    ///     Returns a cached copy of <paramref name="source" /> with a 50/50 blend of
    ///     <paramref name="tint" /> applied, used for cooldown overlays on skill/spell icons.
    ///     Retail parity: <see cref="LegendColors.DimGray" /> (<c>legend.pal[0x18]</c>) is the
    ///     dim base layer of <c>SkillInvItemPane::Render</c> (<c>FUN_004991d0</c>);
    ///     <see cref="LegendColors.CornflowerBlue" /> (<c>legend.pal[0x58]</c>) is the upper-half
    ///     overlay of the same method and the full-icon tint of <c>SpellInvItemPane::Render</c>.
    ///     Keyed by <paramref name="sourceKey" /> + the packed tint color so the same source
    ///     key can be tinted multiple colors without collision. Another source texture for the key (an icon that was read
    ///     again) gives a new tint.
    /// </summary>
    public Texture2D GetCooldownTintedTexture(string sourceKey, Texture2D source, Color tint)
        => Tints.Get($"cd_{tint.PackedValue:X8}:{sourceKey}", source, (Device, tint), static (s, at) => ImageUtil.BuildCooldownTintedCached(at.Device, s, at.tint));

    /// <summary>
    ///     Returns a duotone (luminance-tinted) copy of a source texture, cached by (tint, sourceKey). The duotone
    ///     treatment converts each pixel to its Rec. 601 luminance and multiplies by the tint color — producing a
    ///     strong, recognizable state overlay (used for learnable/locked ability icons). Preserves alpha. Another source
    ///     texture for the key gives a new tint.
    /// </summary>
    public Texture2D GetDuotoneTintedTexture(string sourceKey, Texture2D source, Color tint)
        => Tints.Get($"duo_{tint.PackedValue:X8}:{sourceKey}", source, (Device, tint), static (s, at) => CreateDuotoneTintedTexture(at.Device, s, at.tint));

    private static CachedTexture2D CreateDuotoneTintedTexture(GraphicsDevice device, Texture2D source, Color tint)
    {
        var count = source.Width * source.Height;
        var pixels = ArrayPool<Color>.Shared.Rent(count);

        try
        {
            source.GetData(pixels, 0, count);
            TextureConverter.LuminanceTintPixels(pixels, count, tint);

            var tinted = new CachedTexture2D(device, source.Width, source.Height);
            tinted.SetData(pixels, 0, count);

            return tinted;
        } finally
        {
            ArrayPool<Color>.Shared.Return(pixels);
        }
    }

    /// <summary>
    ///     Renders and caches a skill icon. Tries the modern .datf pack first (32x32 PNG, drawn with -1/-1 offset); on
    ///     miss, falls back to the legacy EPF sheet (31x31, zero offset). Callers should draw via
    ///     <see cref="IconTexture.Draw" /> so the offset is applied correctly regardless of source. Learnable and
    ///     Locked visual states are produced by tinting the result at draw time — there are no longer separate
    ///     accessors.
    /// </summary>
    public IconTexture GetSkillIcon(ushort spriteId) => AbilityIcon(Skills.Get(spriteId));

    /// <summary>
    ///     Renders and caches a spell icon. See <see cref="GetSkillIcon" /> for the modern-first dispatch behavior.
    /// </summary>
    public IconTexture GetSpellIcon(ushort spriteId) => AbilityIcon(Spells.Get(spriteId));

    private IconTexture AbilityIcon(Art? art)
        => art is null ? IconTexture.Legacy(MissingTexture) : art.FromPack ? IconTexture.Modern(art.Texture) : IconTexture.Legacy(art.Texture);

    /// <summary>
    ///     One SPF frame of setoa.dat, or its <c>ui_sprite_overrides</c> frame, cached.
    /// </summary>
    public Texture2D GetSpfTexture(string fileName, int frameIndex = 0) => SpfFrames.Get((fileName, frameIndex))?.Texture ?? MissingTexture;

    private CachedTexture2D? RenderSprite(Palettized<EpfFrame>? palettized)
    {
        if (palettized is null)
            return null;

        using var image = Graphics.RenderImage(palettized.Entity, palettized.Palette);

        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        return image is not null ? Convert(image) : null;
    }

    //a texture and whether a pack gave it: a pack icon takes the offset that centres it in the legacy slot
    private sealed record Art(CachedTexture2D Texture, bool FromPack);
}
