#region
using System.Buffers.Binary;
using System.Text;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Data;
using Brigid.Data.AssetPacks;
using Brigid.Rendering;
using Brigid.Systems;
using DALib.Cryptography;
using SkiaSharp;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-133: the player installs a theme file and removes it in the client. A file that is not a good theme changes
///     nothing, an installed theme registers at once and at the next start, and only the player's own themes can go.
/// </summary>
[Collection("AssetPackRegistry")]
public sealed class UiThemeInstallerTests : IDisposable
{
    private readonly string Root = Path.Combine(Path.GetTempPath(), "brigid-install-" + Guid.NewGuid().ToString("N"));

    private string Assets => Path.Combine(Root, "assets");
    private string Themes => Path.Combine(Assets, "themes");

    public UiThemeInstallerTests()
    {
        FontEngine.Initialize(0);
        AssetPackRegistry.ResetForTest();
        AppPaths.SetAppRootOverrideForTests(Root);
        Directory.CreateDirectory(Assets);
    }

    public void Dispose()
    {
        AssetPackRegistry.ResetForTest();
        AppPaths.SetAppRootOverrideForTests(null);
        Directory.Delete(Root, true);
    }

    private static string Manifest(string id, string type = "ui_theme", int schema = 1, int priority = 100)
        => $$"""{ "schema_version": {{schema}}, "pack_id": "{{id}}", "content_type": "{{type}}", "name": "Theme {{id}}", "priority": {{priority}} }""";

    private const string ONE_PART = """{ "parts": { "frame.panel": { "file": "frame.png" } } }""";

    private string Write(string folder, string fileName, string manifest, string? theme = ONE_PART, params (string Name, byte[] Bytes)[] entries)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, fileName);
        var all = entries.ToDictionary(entry => entry.Name, entry => entry.Bytes);
        all["_manifest.json"] = Encoding.UTF8.GetBytes(manifest);

        if (theme is not null)
            all["theme.json"] = Encoding.UTF8.GetBytes(theme);

        TestPacks.WriteFile(path, all);

        return path;
    }

    private string Theme(string id, int priority = 100)
        => Write(Root, $"{id} {Guid.NewGuid():N}.datf", Manifest(id, priority: priority), ONE_PART, ("frame.png", UiThemeTests.Png(8, 8)));

    private PreparedTheme Prepare(string path) => UiThemeInstaller.Prepare(path, Themes, FontFileCheck.TryValidate);

    private string? Install(string path) => UiThemeInstaller.Install(Prepare(path), Assets, Themes);

    private string[] FilesInThemes() => Directory.Exists(Themes) ? [.. Directory.GetFiles(Themes).Select(Path.GetFileName).Order()!] : [];

    //a PNG whose header declares the size; the pixels are not there
    private static byte[] PngThatDeclares(int width, int height)
    {
        var png = UiThemeTests.Png(8, 8);
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(20), height);
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(29), CRC32.Calculate(png.AsSpan(12, 17).ToArray()));

        return png;
    }

    //a whole image, so only a limit refuses it
    private static byte[] GrayPng(int width, int height)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Gray8, SKAlphaType.Opaque));
        bitmap.Erase(SKColors.Gray);

        return TestPacks.Png(bitmap);
    }

    //each image is at the limit of one image
    private string ManyImages(string fileName, int count)
    {
        var png = GrayPng(4096, 4096);
        var parts = string.Join(", ", Enumerable.Range(0, count).Select(i => $"\"part.{i}\": {{ \"file\": \"{i}.png\" }}"));

        return Write(Root, fileName, Manifest("x"), $$"""{ "parts": { {{parts}} } }""", [.. Enumerable.Range(0, count).Select(i => ($"{i}.png", png))]);
    }

    [Fact]
    public void TheStartRegistersTheInstalledThemes()
    {
        Write(AppPaths.ThemesDir, "ice.datf", Manifest("ice"));
        AssetPackRegistry.ResetForTest(initialized: false);

        AssetPackRegistry.Initialize();

        Assert.True(AssetPackRegistry.IsPlayerTheme("ice"));
    }

    //Automatic takes the first theme, so an install must give the order of the next start
    [Fact]
    public void AnInstalledThemeHasItsPlaceOfTheNextStart()
    {
        Write(Assets, "z-launcher.datf", Manifest("launcher"), "{}");
        AssetPackRegistry.InitializeFrom(Assets, AssetPackRegistry.EnumeratePackFiles);

        foreach (var (id, priority) in new[] { ("zebra", 100), ("amber", 100), ("mist", 100), ("low", 50), ("top", 200), ("also-low", 50) })
            Assert.Null(Install(Theme(id, priority)));

        Assert.Equal(["top", "launcher", "amber", "mist", "zebra", "also-low", "low"], Ids());
        Assert.Equal(AssetPackRegistry.ScanUiThemes(Assets, Themes).Select(manifest => manifest.PackId), Ids());

        static IEnumerable<string> Ids() => AssetPackRegistry.UiThemePacks.Select(pack => pack.Manifest.PackId);
    }

    //another client removed the theme and installed a new version at the same path
    [Fact]
    public void ARemoveKeepsAFileThatChangedSinceItWasRegistered()
    {
        Assert.Null(Install(Theme("ice")));
        Assert.Null(Install(Theme("wood")));
        var path = Path.Combine(Themes, "ice.datf");
        File.SetLastWriteTimeUtc(path, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        Assert.False(AssetPackRegistry.RemovePlayerTheme("ice"));
        Assert.True(File.Exists(path));
        Assert.Equal("ice", AssetPackRegistry.GetUiThemePack()!.Manifest.PackId);

        //the list has the new file now, so a second remove takes it
        Assert.True(AssetPackRegistry.RemovePlayerTheme("ice"));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void AnInstalledThemeRegistersAtOnceAndAtTheNextStart()
    {
        var source = Theme("ice");

        Assert.Null(Install(source));

        Assert.Equal(["ice.datf"], FilesInThemes());
        Assert.True(File.Exists(source));
        Assert.True(AssetPackRegistry.IsPlayerTheme("ICE"));
        Assert.Equal("ice", AssetPackRegistry.GetUiThemePack()!.Manifest.PackId);

        AssetPackRegistry.ResetForTest();
        AssetPackRegistry.RegisterPlayerThemes(Themes);

        Assert.True(AssetPackRegistry.IsPlayerTheme("ice"));
        Assert.Equal(["ice"], AssetPackRegistry.ScanUiThemes(Assets, Themes).Select(manifest => manifest.PackId));
    }

    public static TheoryData<string, string> BadFiles => new()
    {
        { "no zip", "not a theme" },
        { "no manifest", "not a theme" },
        { "manifest is no json", "not a theme" },
        { "other type", "another kind" },
        { "newer schema", "newer version" },
        { "bad id", "pack_id '../x'" },
        { "no schema", "no schema_version" },
        { "no theme.json", "theme.json" },
        { "theme.json is no json", "theme.json" },
        { "large theme.json", "theme.json" },
        { "no image", "frame.png" },
        { "damaged image", "frame.png" },
        { "large image", "frame.png" },
        { "image over the limit of a theme", "frame.png" },
        { "images together too large", "images are too large" },
        { "bad slice", "part 'frame.panel': slice" },
        { "bad color", "color 'text'" },
        { "parts that are a list", "parts: must be an object" },
        { "no font", "title.ttf" },
        { "damaged font", "title.ttf" },
        { "font with a wrong signature", "title.ttf" },
        { "no file", "cannot be read" },
        { "a folder", "cannot be read" }
    };

    [Theory]
    [MemberData(nameof(BadFiles))]
    public void ABadFileIsRefusedWithItsReasonAndLeavesNothing(string kind, string reason)
    {
        const string FONT = """{ "fonts": { "title": "title.ttf" } }""";
        var image = ("frame.png", UiThemeTests.Png(8, 8));
        var name = "bad.datf";

        var path = kind switch
        {
            "manifest is no json"   => Write(Root, name, "{"),
            "other type"            => Write(Root, name, Manifest("x", "item_icons")),
            "newer schema"          => Write(Root, name, Manifest("x", schema: 99), ONE_PART, image),
            "bad id"                => Write(Root, name, Manifest("../x"), ONE_PART, image),
            "no schema"             => Write(Root, name, """{ "pack_id": "x", "content_type": "ui_theme" }""", ONE_PART, image),
            "no theme.json"         => Write(Root, name, Manifest("x"), null),
            "theme.json is no json" => Write(Root, name, Manifest("x"), "{"),
            "large theme.json"      => Write(Root, name, Manifest("x"), "{}" + new string(' ', 1024 * 1024)),
            "no image"              => Write(Root, name, Manifest("x")),
            "damaged image"         => Write(Root, name, Manifest("x"), ONE_PART, ("frame.png", [1, 2, 3])),
            "large image"           => Write(Root, name, Manifest("x"), ONE_PART, ("frame.png", PngThatDeclares(30000, 30000))),
            "image over the limit of a theme" => Write(Root, name, Manifest("x"), ONE_PART, ("frame.png", GrayPng(4097, 4096))),
            "images together too large" => ManyImages(name, 17),
            "bad slice"             => Write(Root, name, Manifest("x"), """{ "parts": { "frame.panel": { "file": "gone.png", "slice": [1, 2] } } }"""),
            "parts that are a list" => Write(Root, name, Manifest("x"), """{ "parts": [] }"""),
            "bad color"             => Write(Root, name, Manifest("x"), """{ "colors": { "text": "red" } }"""),
            "font with a wrong signature" => Write(Root, name, Manifest("x"), FONT, ("title.ttf", [1, 2, 3, 4, .. FontFileCheckTests.MinimalFont()[4..]])),
            "no font"               => Write(Root, name, Manifest("x"), FONT),
            "damaged font"          => Write(Root, name, Manifest("x"), FONT, ("title.ttf", FontFileCheckTests.MinimalFont()[..40])),
            "a folder"              => Root,
            _                       => Path.Combine(Root, name)
        };

        if (kind == "no zip")
            File.WriteAllBytes(path, [1, 2, 3]);

        if (kind == "no manifest")
            TestPacks.WriteFile(path, []);

        var theme = Prepare(path);

        Assert.Null(theme.Manifest);
        Assert.Contains(reason, theme.Problem);
        Assert.Equal(theme.Problem, UiThemeInstaller.Install(theme, Assets, Themes));
        Assert.Empty(FilesInThemes());
        Assert.Empty(AssetPackRegistry.UiThemePacks);
    }

    [Fact]
    public void AGoodFontPasses()
        => Assert.Null(Prepare(Write(Root, "f.datf", Manifest("x"), """{ "fonts": { "title": "t.ttf" } }""", ("t.ttf", FontFileCheckTests.MinimalFont()))).Problem);

    //BRIG-251: the colours of the buttons, the icons and the edges, and the font of the buttons
    [Fact]
    public void AThemeWithTheButtonColoursAndFontInstalls()
    {
        string[] roles =
        [
            ThemeRoles.ButtonText, ThemeRoles.ButtonTextEdge, ThemeRoles.ButtonTextPressed, ThemeRoles.ButtonTextDisabled, ThemeRoles.ButtonIcon,
            ThemeRoles.ButtonIconFill, ThemeRoles.ButtonIconFillHover, ThemeRoles.ButtonIconFillPressed, ThemeRoles.ButtonIconEdge, "icon",
            ThemeRoles.IconWindowMail, ThemeRoles.TextEdge
        ];
        var colors = string.Join(", ", roles.Select(role => $"\"{role}\": \"#80102030\""));
        var path = Write(Root, "b.datf", Manifest("b"), $$"""{ "colors": { {{colors}} }, "fonts": { "button": "b.ttf" } }""", ("b.ttf", FontFileCheckTests.MinimalFont()));

        Assert.Null(Install(path));

        var theme = AssetPackRegistry.GetUiThemePack()!.Theme;
        Assert.All(roles, role => Assert.Contains(role, theme.Colors.Keys));
        Assert.Contains("button", theme.Fonts.Keys);
    }

    [Fact]
    public void AFileThatIsTooLargeIsRefused()
    {
        var path = Path.Combine(Root, "large.datf");

        using (var file = File.Create(path))
            file.SetLength(UiThemeInstaller.MAX_FILE_BYTES + 1);

        Assert.Contains("larger than 64 MB", Prepare(path).Problem);
        Assert.Empty(FilesInThemes());
    }

    //the names of the entries stay in the archive: nothing is written by its name
    [Fact]
    public void APathOutOfTheArchiveWritesNoFile()
    {
        var before = Directory.GetFiles(Root, "*", SearchOption.AllDirectories).Length;
        var path = Write(Root, "slip.datf", Manifest("slip"), "{}", ("../../evil.txt", [1]));

        Assert.Null(Install(path));
        Assert.Equal(before + 2, Directory.GetFiles(Root, "*", SearchOption.AllDirectories).Length);
        Assert.False(File.Exists(Path.Combine(Assets, "evil.txt")));
    }

    [Fact]
    public void AnInstalledIdIsRefused_AndTheOldThemeStays()
    {
        Assert.Null(Install(Theme("ice")));

        Assert.Contains("Remove it first", Install(Theme("ICE")));
        Assert.Equal(["ice.datf"], FilesInThemes());

        //a pack of the assets folder is not the player's to remove
        TestPacks.Register("item_icons", "items", new Dictionary<string, byte[]> { ["item00001.png"] = [1] });
        Assert.DoesNotContain("Remove", Install(Theme("items")));

        //another client installed it after this one started
        Write(Themes, "wood.datf", Manifest("wood"), "{}");
        Assert.Contains("Start Brigid again", Install(Theme("wood")));
        Assert.Equal(["ice.datf", "wood.datf"], FilesInThemes());

        //a pack of another type that came after the start has the id at the next start
        Write(Assets, "late.datf", Manifest("late", "item_icons"));
        Assert.Contains("another asset pack, Theme late", Install(Theme("late")));
    }

    [Fact]
    public void AFileWithTheSameNameIsNotReplaced()
    {
        Directory.CreateDirectory(Themes);
        File.WriteAllText(Path.Combine(Themes, "ice.datf"), "mine");

        Assert.Null(Install(Theme("ice")));

        Assert.Equal(["ice-2.datf", "ice.datf"], FilesInThemes());
        Assert.Equal("mine", File.ReadAllText(Path.Combine(Themes, "ice.datf")));
    }

    [Fact]
    public void ARemoveDeletesTheFileAndActivatesTheFirstTheme()
    {
        Assert.Null(Install(Theme("ice")));
        Assert.Null(Install(Theme("wood", 50)));
        AssetPackRegistry.SelectUiTheme("wood");

        Assert.True(AssetPackRegistry.RemovePlayerTheme("Wood"));

        Assert.Equal(["ice.datf"], FilesInThemes());
        Assert.Equal("ice", AssetPackRegistry.GetUiThemePack()!.Manifest.PackId);

        //the removed theme is not selected again when it comes back
        Assert.Null(Install(Theme("wood", 50)));
        Assert.Equal("ice", AssetPackRegistry.GetUiThemePack()!.Manifest.PackId);
    }

    [Fact]
    public void OnlyAThemeOfThePlayerCanBeRemoved()
    {
        TestPacks.Register("ui_theme", "launcher", new Dictionary<string, byte[]> { ["theme.json"] = "{}"u8.ToArray() });

        Assert.False(AssetPackRegistry.IsPlayerTheme("launcher"));
        Assert.False(AssetPackRegistry.RemovePlayerTheme("launcher"));
        Assert.Single(AssetPackRegistry.UiThemePacks);
    }

    [Fact]
    public void AThemeWhoseFileIsHeldStaysInstalled()
    {
        //only Windows refuses to delete an open file
        if (!OperatingSystem.IsWindows())
            return;

        //two of one priority, and the setting is Automatic: the first one stays active
        Assert.Null(Install(Theme("ice")));
        Assert.Null(Install(Theme("wood")));

        using (File.Open(Path.Combine(Themes, "ice.datf"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.False(AssetPackRegistry.RemovePlayerTheme("ice"));

        Assert.True(AssetPackRegistry.IsPlayerTheme("ice"));
        Assert.Equal("ice", AssetPackRegistry.GetUiThemePack()!.Manifest.PackId);
        Assert.True(AssetPackRegistry.RemovePlayerTheme("ice"));
    }

    [Fact]
    public void TheThemesFolderTakesOnlyThemes_AndABadFileStopsNothing()
    {
        Write(Themes, "a-items.datf", Manifest("items", "item_icons"));
        Directory.CreateDirectory(Themes);
        File.WriteAllBytes(Path.Combine(Themes, "b-bad.datf"), [1, 2, 3]);
        Write(Themes, "c-huge.datf", Manifest("huge"), ONE_PART, ("frame.png", PngThatDeclares(30000, 30000)));

        AssetPackRegistry.RegisterPlayerThemes(Themes);

        var huge = Assert.Single(AssetPackRegistry.UiThemePacks);
        Assert.Equal(1, AssetPackRegistry.RegisteredCount);
        Assert.Equal(PackRead.Missing, huge.ReadPartImage("frame.panel", out _, out _));
        Assert.Equal(["huge"], AssetPackRegistry.ScanUiThemes(Assets, Themes).Select(manifest => manifest.PackId));
    }

    [Fact]
    public void APackOfTheAssetsFolderKeepsItsIdInTheScan()
    {
        Write(Assets, "z.datf", Manifest("ice", priority: 7), "{}");
        Write(Themes, "a.datf", Manifest("ice", priority: 9), "{}");

        Assert.Equal(7, Assert.Single(AssetPackRegistry.ScanUiThemes(Assets, Themes)).Priority);
    }

    [Fact]
    public async Task TheWorkTakesOneFileAtATime_AndTheNextDropWaits()
    {
        var gate = new TaskCompletionSource();
        var prepared = new List<string>();

        var installs = new ThemeInstalls(
            (out string? path) =>
            {
                gate.Task.Wait(TestContext());
                path = null;

                return true;
            },
            path =>
            {
                prepared.Add(path);

                return path == "throws" ? throw new InvalidOperationException() : PreparedTheme.Refused(path);
            });

        installs.PickAndPrepare();
        installs.PickAndPrepare();
        installs.PrepareFile("throws");
        installs.PrepareFile("a");
        installs.PrepareFile("b");
        Assert.False(installs.TryTake(out _));
        Assert.Empty(prepared);
        gate.SetResult();

        Assert.Equal((null, true), await TakeAsync(installs));
        Assert.True(installs.IsBusy);
        Assert.Equal((ThemeInstalls.FAILED, false), await TakeAsync(installs));
        Assert.Equal(("a", false), await TakeAsync(installs));
        Assert.Equal(("b", false), await TakeAsync(installs));
        Assert.False(installs.IsBusy);

        static CancellationToken TestContext() => new CancellationTokenSource(TimeSpan.FromSeconds(10)).Token;
    }

    [Fact]
    public async Task WithNoDialogToolTheMessageNamesTheDrop()
    {
        var installs = new ThemeInstalls((out string? path) => { path = null; return false; }, _ => throw new InvalidOperationException());
        installs.PickAndPrepare();

        Assert.Equal((ThemeInstalls.NO_DIALOG, true), await TakeAsync(installs));
    }

    private static async Task<(string? Problem, bool FromDialog)> TakeAsync(ThemeInstalls installs)
    {
        var fromDialog = false;

        for (var i = 0; i < 1000; i++)
        {
            //in the order of the game: the end of the dialog, then the screen
            fromDialog |= installs.TakeDialogEnd();

            if (installs.TryTake(out var theme))
                return (theme?.Problem, fromDialog);

            await Task.Delay(10);
        }

        throw new TimeoutException();
    }

    [Fact]
    public async Task TheFlowInstallsChoosesAndRemoves()
    {
        var installs = new ThemeInstalls(
            (out string? path) =>
            {
                path = Theme("ice");

                return true;
            },
            Prepare);

        var picker = new ThemePicker(300, ButtonTiers.NORMAL, UiThemeChoices.Installed(), null);
        var chosen = new List<string?>();
        var flow = new ThemeInstallFlow(installs, picker, chosen.Add);

        //with no theme of the player, - does nothing
        picker.RemoveButton.PerformClick();
        Assert.False(flow.RemovePrompt.Visible);

        picker.InstallButton.PerformClick();
        await UpdateUntil(() => chosen.Count > 0);

        Assert.Equal(["ice"], chosen);
        Assert.Equal("Theme ice", picker.Choice.SelectedText);
        Assert.False(picker.InstallButton.Dimmed);
        Assert.False(picker.RemoveButton.Dimmed);

        //the same theme again: a message, and no change
        picker.InstallButton.PerformClick();
        await UpdateUntil(() => flow.Notice.Visible);
        flow.Notice.OkButton.PerformClick();
        Assert.False(flow.Notice.Visible);
        Assert.Equal(["ice"], chosen);

        picker.RemoveButton.PerformClick();
        flow.RemovePrompt.CancelButton!.PerformClick();
        Assert.Single(FilesInThemes());

        picker.RemoveButton.PerformClick();
        flow.RemovePrompt.OkButton.PerformClick();
        Assert.Equal(["ice", null], chosen);
        Assert.Empty(FilesInThemes());
        Assert.Equal(["Automatic", "None"], picker.Choice.Entries);
        Assert.True(picker.RemoveButton.Dimmed);

        async Task UpdateUntil(Func<bool> done)
        {
            for (var i = 0; (i < 1000) && !done(); i++)
            {
                flow.Update();
                await Task.Delay(10);
            }

            Assert.True(done());
        }
    }

    [Fact]
    public async Task AFileThatIsReadyWaitsForTheQuestion()
    {
        Assert.Null(Install(Theme("ice")));
        var installs = new ThemeInstalls((out string? path) => { path = null; return true; }, Prepare);
        var picker = new ThemePicker(300, ButtonTiers.NORMAL, UiThemeChoices.Installed(), "ice");
        var chosen = new List<string?>();
        var flow = new ThemeInstallFlow(installs, picker, chosen.Add);
        picker.RemoveButton.PerformClick();
        installs.PrepareFile(Theme("wood"));

        for (var i = 0; (i < 1000) && (FilesInThemes().Length < 2); i++)
            await Task.Delay(10);

        await Task.Delay(100);
        flow.Update();
        Assert.Empty(chosen);

        flow.RemovePrompt.OkButton.PerformClick();

        for (var i = 0; (i < 1000) && (chosen.Count < 2); i++)
        {
            flow.Update();
            await Task.Delay(10);
        }

        Assert.Equal([null, "wood"], chosen);
        Assert.Equal(["wood.datf"], FilesInThemes());
    }

    [Fact]
    public void ADropDownTakesNewItems()
    {
        var list = new DropDown(["a", "b", "c"], 60, 18);
        list.SetEntryEnabled(1, false);
        list.SetSelected(2);
        list.Open();

        list.SetItems(["x", "y"]);

        Assert.False(list.IsOpen);
        Assert.Equal("x", list.SelectedText);
        Assert.True(list.IsEntryEnabled(1));
        Assert.False(list.IsEntryEnabled(2));
    }
}
