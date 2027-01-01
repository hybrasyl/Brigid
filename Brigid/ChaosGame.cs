#region
using System.Buffers.Binary;
using System.IO.Compression;
using System.Runtime.InteropServices;
using Brigid.Collections;
using Brigid.Data;
using Brigid.Data.AssetPacks;
using DALib.Utility;
using Brigid.Controls.Generic;
using Brigid.DevModules;
using Brigid.Networking;
using Brigid.Networking.Definitions;
using Brigid.Screens;
using Brigid.Systems;
using Brigid.Systems.Reports;
using Brigid.Systems.Keybinds;
using Brigid.Utilities;
using Chaos.DarkAges.Definitions;
using DALib.Cryptography;
using DALib.Extensions;
using DALib.Networking.Wire;
using ServerPackets = DALib.Networking.Packets.Server;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using SkiaSharp;
#endregion

namespace Brigid;

public sealed class ChaosGame : Game
{
    public const int VIRTUAL_WIDTH = 640;
    public const int VIRTUAL_HEIGHT = 480;
    private const float ASPECT_RATIO = (float)VIRTUAL_WIDTH / VIRTUAL_HEIGHT;

    //the window opens at this integer multiple of the virtual resolution (2 → 1280×960); the F-key cycle continues from here
    private const int DEFAULT_WINDOW_MULTIPLIER = 2;

    /// <summary>
    ///     Sets the window title to <c>Brigid {version}</c>, with <c> - {server}</c> appended once a server is
    ///     selected. The server suffix reuses <see cref="ConnectionManager.ServerName" /> — the friendly name the
    ///     lobby resolves (the same value the HUD's SZ_SERVER label shows), so retail reads "Dark Ages" and
    ///     Hybrasyl reads "Hybrasyl" without a duplicate host→name mapping here. Driven by <see cref="ConnectionManager.ServerNameChanged" />.
    /// </summary>
    private void UpdateWindowTitle()
    {
        var server = Connection.ServerName;
        var version = VersionInfo.Display;
        Window.Title = string.IsNullOrWhiteSpace(server) ? $"Brigid {version}" : $"Brigid {version} - {server}";
    }

    /// <summary>
    ///     Sets the SDL window (title-bar + taskbar) icon to the embedded Brigid logo. MonoGame's built-in Icon.bmp
    ///     loader can't parse our BMP and falls back to its default icon, so we decode a PNG with SkiaSharp and set the
    ///     icon directly via SDL. Best-effort: any missing resource/handle just leaves MonoGame's default in place.
    /// </summary>
    /// <remarks>
    ///     On Windows and Linux the icon is the round medallion, the house icon there. On macOS, SDL sets the window icon
    ///     as the application's Dock icon, and MonoGame sets its own logo when it creates the window. So on macOS the
    ///     icon is the inset tile, the same art as the bundle's <c>Brigid.icns</c>.
    /// </remarks>
    private void SetWindowIcon()
    {
        var window = Window.Handle;

        if (window == nint.Zero)
            return;

        using var stream = typeof(ChaosGame).Assembly.GetManifestResourceStream(
            OperatingSystem.IsMacOS() ? "BrigidIconMac.png" :
            OperatingSystem.IsLinux() ? "BrigidIconLinux.png" : "BrigidIcon.png");

        if (stream is null)
            return;

        using var decoded = SKBitmap.Decode(stream);

        if (decoded is null)
            return;

        //straight (unpremultiplied) RGBA8888: byte order R,G,B,A matches SDL's ABGR8888 masks on little-endian
        var info = new SKImageInfo(decoded.Width, decoded.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        var pixels = new byte[info.BytesSize];
        var pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);

        try
        {
            using var image = SKImage.FromBitmap(decoded);

            if (!image.ReadPixels(info, pin.AddrOfPinnedObject(), info.RowBytes, 0, 0))
                return;

            var surface = Sdl.SDL_CreateRGBSurfaceFrom(
                pin.AddrOfPinnedObject(),
                info.Width,
                info.Height,
                32,
                info.RowBytes,
                0x000000FFu,
                0x0000FF00u,
                0x00FF0000u,
                0xFF000000u);

            if (surface == nint.Zero)
                return;

            //SDL_SetWindowIcon copies the surface, so it's safe to free the surface and unpin the buffer right after
            Sdl.SDL_SetWindowIcon(window, surface);
            Sdl.SDL_FreeSurface(surface);
        } finally
        {
            pin.Free();
        }
    }

    private readonly GraphicsDeviceManager Graphics;
    private static string MetaFilePath => AppPaths.MetaFileDir;
    private readonly MetaFileSession MetaSync;
    private readonly List<IServerPacket> PacketBuffer = [];

    //the host of the dev modules (BRIG-29); null unless BRIGID_DEV_MODULES is set
    private DevHost? DevModuleHost;
    internal volatile bool GcRequested;
    private bool ScreenshotRequested;

    //the next full-frame capture (the BRIG-184 test driver): its file, and the call that gets the result; or null
    private (string Path, Action<bool> Done)? FrameCapture;
    private RenderTarget2D RenderTarget = null!;
    private bool ResizingInProgress;
    private CancellationTokenSource? LatencyPollCts;
    private int WindowSizeMultiplier;
    private SpriteBatch SpriteBatch = null!;

    /// <summary>
    ///     Input dispatcher that routes mouse and keyboard events to UI elements via hit-testing and focus routing.
    /// </summary>
    public InputDispatcher Dispatcher { get; private set; } = null!;

    /// <summary>
    ///     The screen manager that owns the active screen stack.
    /// </summary>
    public ScreenManager Screens { get; private set; } = null!;

    /// <summary>
    ///     The hand cursor shows in place of the pointer. Each frame starts with the pointer, and a screen that wants the hand
    ///     sets this in its update, so a screen that goes away cannot leave the hand on.
    /// </summary>
    public bool UseHandCursor { get; set; }

    /// <summary>
    ///     The homepage that the world sent, with the name of that world. It stays for each lobby screen of the same server (a
    ///     theme change makes the lobby again) and across a reconnect to the same world, so Homepage opens it also while
    ///     offline. A server change clears it, and so does a pick of another world (<c>LobbyLoginScreen.KeepsHomepage</c>).
    /// </summary>
    public LobbyHomepage? LobbyHomepage { get; set; }

    /// <summary>
    ///     The checksum of the lobby greeting that the player accepted. A lobby connection to the same server skips that
    ///     greeting, also from a lobby screen that a theme change made again. A server change clears it.
    /// </summary>
    public uint? AcceptedGreetingCheckSum { get; set; }

    /// <summary>
    ///     Shared aisling renderer for compositing player/NPC equipment layers.
    /// </summary>
    public AislingRenderer AislingRenderer { get; } = new();

    /// <summary>
    ///     The connection manager that orchestrates lobby, login, and world connections.
    /// </summary>
    public ConnectionManager Connection { get; }

    /// <summary>
    ///     Shared creature sprite renderer with per-frame texture cache.
    /// </summary>
    public CreatureRenderer CreatureRenderer { get; } = new();

    /// <summary>
    ///     Shared spell/effect animation renderer with per-frame texture cache.
    /// </summary>
    public EffectRenderer EffectRenderer { get; } = new();

    /// <summary>
    ///     Shared item sprite renderer with frame offset metadata. Evicted on map change.
    /// </summary>
    public ItemRenderer ItemRenderer { get; } = new();

    /// <summary>
    ///     Manages sound effect and music playback.
    /// </summary>
    public SoundSystem SoundSystem { get; } = new();

    /// <summary>The one sender of reports (BRIG-229). It lives as long as the client, so a logout does not cancel a send.</summary>
    internal ReportSender Reports { get; } = new();

    /// <summary>The theme file that is in work (BRIG-133). It lives as long as the client, so a change of screen does not lose it.</summary>
    internal ThemeInstalls ThemeInstalls { get; } = new();

    public static GraphicsDevice Device => TextureConverter.Device;

    public ChaosGame()
    {
        //sdl by default is polling all possible input devices
        //some devices apparently don't like to always respond in a timely manner
        //when this occurs it causes the entire application to hang
        //to remedy this, we use this to disable polling of extraneous devices
        Sdl.SDL_QuitSubSystem(
            Sdl.SDL_INIT_JOYSTICK
            | Sdl.SDL_INIT_GAMECONTROLLER
            | Sdl.SDL_INIT_HAPTIC
            | Sdl.SDL_INIT_SENSOR);

        //open at the user's saved window size (chosen in the launcher), falling back to the default multiple of 640×480.
        //the display can't be queried yet (no window exists), so this isn't clamped here — the launcher's selector is the
        //display-aware path, and the OS clamps an oversized window if the saved size no longer fits.
        var startupMultiplier = Math.Max(1, LauncherConfig.WindowMultiplier ?? DEFAULT_WINDOW_MULTIPLIER);
        WindowSizeMultiplier = startupMultiplier;

        Graphics = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = VIRTUAL_WIDTH * startupMultiplier,
            PreferredBackBufferHeight = VIRTUAL_HEIGHT * startupMultiplier,
            PreferredDepthStencilFormat = DepthFormat.Depth24Stencil8,
            SynchronizeWithVerticalRetrace = false
        };

        IsFixedTimeStep = true;
        TargetElapsedTime = TimeSpan.FromSeconds(1.0 / 60.0);
        InactiveSleepTime = TimeSpan.Zero;

        Connection = new ConnectionManager();

        //trust policy is consulted per hop: the identity is usually the lobby's host for all three, but a
        //redirect that leaves it authenticates as itself and must be looked up under its own name.
        CertificateTrustStore.Load();
        Connection.Client.TlsOptions = CertificateTrustStore.OptionsFor;
        Connection.OnTransportEstablished += OnTransportEstablished;

        //the friendly server name drives the window-title suffix; refresh from the write itself so no caller has to remember
        Connection.ServerNameChanged += UpdateWindowTitle;
        MetaSync = new MetaFileSession(
            static () => MetaFilePath,
            name => Connection.SendMetaDataRequest(MetaDataRequestType.DataByName, name),
            () => OnMetaDataSyncComplete?.Invoke(),
            static () => DataContext.MetaFiles);
        Connection.OnMetaData += HandleMetaData;
        Connection.OnWorldEntryComplete += () => Connection.SendMetaDataRequest(MetaDataRequestType.AllCheckSums);
        Connection.StateChanged += OnConnectionStateChanged;

        //wire state events to worldstate at startup so state is tracked
        //even during world entry (before worldscreen is created)
        WorldState.SubscribeTo(Connection);
        Connection.OnDisplayVisibleEntities += WorldState.AddOrUpdateVisibleEntities;
        Connection.OnDisplayAisling += WorldState.AddOrUpdateAisling;

        //removeentity wired in worldscreen — it needs to capture the creature sprite for
        //the death dissolve animation before removing the entity from worldstate.
        //fallback for non-world screens (e.g., during world entry before worldscreen exists).
        Connection.OnRemoveEntity += id =>
        {
            if (Screens.ActiveScreen is not WorldScreen)
                WorldState.RemoveEntity(id);
        };

        Connection.OnCreatureWalk += (
            id,
            oldX,
            oldY,
            dir) =>
        {
            var entity = WorldState.GetEntity(id);
            var walkFrames = entity is not null && (entity.SpriteId > 0) ? CreatureRenderer.GetWalkFrameCount(entity.SpriteId) : null;

            WorldState.HandleCreatureWalk(
                id,
                oldX,
                oldY,
                dir,
                walkFrames);
        };
        Connection.OnCreatureTurn += (id, dir) => WorldState.HandleCreatureTurn(id, dir);

        UpdateWindowTitle();
        Window.AllowUserResizing = true;
        IsMouseVisible = true;
    }

    protected override void Draw(GameTime gameTime)
    {
        //world / background layer — rendered at virtual 640×480 resolution into the render target
        GraphicsDevice.SetRenderTarget(RenderTarget);
        GraphicsDevice.Clear(Color.Black);
        Screens.Draw(SpriteBatch, gameTime);

        //capture screenshot while the render target is still bound — this grabs the world layer only (the stylized
        //"lod" capture is intentionally UI-free). DiscardContents may invalidate pixel data after SetRenderTarget(null).
        if (ScreenshotRequested)
        {
            ScreenshotRequested = false;
            SaveScreenshot();
        }

        //stretch the virtual 640×480 render target to fill the window. when 4:3 is locked this
        //fills perfectly; when the user has maximized to a non-4:3 window the image stretches
        //to cover the full backbuffer (by design — "maximize covers the whole screen").
        GraphicsDevice.SetRenderTarget(null);
        SpriteBatch.Begin(samplerState: GlobalSettings.Sampler);
        SpriteBatch.Draw(RenderTarget, GraphicsDevice.Viewport.Bounds, Color.White);
        SpriteBatch.End();

        //native layer — world-anchored overlays and the UI are drawn directly to the backbuffer at native resolution
        //so text is crisp rather than sharing the render target's point-upscale. Panel/overlay sprites point-scale
        //identically under the transform; FontEngine rasterizes glyphs at native size and cancels the transform per
        //glyph (see FontEngine.DrawLine). The screen issues its own passes; we just set the scale and draw the cursor.
        var pp = GraphicsDevice.PresentationParameters;
        var scaleX = (float)pp.BackBufferWidth / VIRTUAL_WIDTH;
        var scaleY = (float)pp.BackBufferHeight / VIRTUAL_HEIGHT;

        var nativeScale = Matrix.CreateScale(scaleX, scaleY, 1f);

        FontEngine.Instance.SetNativeScale(scaleX, scaleY);
        Screens.DrawNative(SpriteBatch, scaleX, scaleY);

        //stats readout draws here, not in the virtual pass: it is the last text that was rasterizing at 640x480 and
        //then point-upscaled, which is why the heap/fps/draw counters read blurry next to crisp UI text. Also keeps it
        //out of the render target, so the screenshot capture above stays UI-free as intended.
        if (DebugOverlay.IsActive)
            DebugOverlay.DrawStats(SpriteBatch, nativeScale);

        DrawCursor(nativeScale);

        //after the last pass, so that the capture has the UI, which the F12 screenshot leaves out
        if (FrameCapture is { } capture)
        {
            FrameCapture = null;
            capture.Done(SaveFrameCapture(capture.Path));
        }

        FontEngine.Instance.SetNativeScale(1f, 1f);

        base.Draw(gameTime);

        DebugOverlay.EndFrame();
        ThemeArt.EndFrame();
        BuiltInArt.EndFrame();
        DrawnFrames++;
    }

    /// <summary>The number of frames drawn. After a stutter, several updates run with no draw between them.</summary>
    internal long DrawnFrames { get; private set; }

    protected override void EndDraw()
    {
        base.EndDraw();

        if (GcRequested)
        {
            GcRequested = false;

            GC.Collect(
                2,
                GCCollectionMode.Aggressive,
                true,
                true);

            GC.WaitForPendingFinalizers();
        }
    }

    public void RequestScreenshot() => ScreenshotRequested = true;

    /// <summary>
    ///     Saves the next drawn frame as a PNG at <paramref name="path" />: the whole window at its size, UI and cursor
    ///     included, and then calls <paramref name="done" /> with true when the file was written. For the BRIG-184 test
    ///     driver, which saves one when a smoke test fails. The player's screenshot (F12, <see cref="RequestScreenshot" />)
    ///     stays the world layer only.
    /// </summary>
    internal void RequestFrameCapture(string path, Action<bool> done) => FrameCapture = (path, done);

    //a capture is a diagnostic: a back buffer that cannot be read (a resize, a lost device) gives false, and the frame goes on
    private bool SaveFrameCapture(string path)
    {
        try
        {
            return WriteFrameCapture(path);
        } catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            NoticeDebugLog.Write($"[capture] the frame could not be read: {ex.GetType().Name}: {ex.Message}");

            return false;
        }
    }

    private bool WriteFrameCapture(string path)
    {
        var parameters = GraphicsDevice.PresentationParameters;
        var width = parameters.BackBufferWidth;
        var height = parameters.BackBufferHeight;
        var pixels = new Color[width * height];
        GraphicsDevice.GetBackBufferData(pixels);

        //the back buffer's alpha is not part of the picture
        var info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque);
        using var image = SKImage.FromPixelCopy(info, MemoryMarshal.AsBytes(pixels.AsSpan()), width * 4);
        using var png = image?.Encode(SKEncodedImageFormat.Png, 100);

        if (png is null)
        {
            NoticeDebugLog.Write("[capture] the frame could not be encoded");

            return false;
        }

        return DataDiagnostics.Try(
            () =>
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                using var file = File.Create(path);
                png.SaveTo(file);
            },
            "save the frame capture");
    }

    private void SaveScreenshot()
    {
        var dir = AppPaths.ScreenshotsDir;

        //retail keeps DA's "lod" prefix; Hybrasyl / any non-retail server uses "hyb". Numbering is per-prefix.
        var prefix = GlobalSettings.IsCursed ? "lod" : "hyb";

        if (!DataDiagnostics.Try(() => Directory.CreateDirectory(dir), "create screenshots dir"))
            return;

        var highestNumber = 0;

        foreach (var file in Directory.EnumerateFiles(dir, $"{prefix}*.*"))
        {
            var name = Path.GetFileNameWithoutExtension(file);

            if ((name.Length > prefix.Length) && int.TryParse(name.AsSpan(prefix.Length), out var num) && (num > highestNumber))
                highestNumber = num;
        }

        var nextNumber = highestNumber + 1;
        var fileName = Path.Combine(dir, $"{prefix}{nextNumber:D3}.png");

        var pixels = new Color[VIRTUAL_WIDTH * VIRTUAL_HEIGHT];
        RenderTarget.GetData(pixels);

        var imageInfo = new SKImageInfo(VIRTUAL_WIDTH, VIRTUAL_HEIGHT, SKColorType.Rgba8888, SKAlphaType.Premul);

        using var sourceImage = SKImage.FromPixelCopy(
            imageInfo,
            MemoryMarshal.AsBytes(pixels.AsSpan()),
            VIRTUAL_WIDTH * 4);

        using var intermediary = ImageProcessor.PreserveNonTransparentBlacks(sourceImage);
        using var quantized = ImageProcessor.Quantize(QuantizerOptions.Default, intermediary);
        var palette = quantized.Palette;
        //not DALib's GetPalettizedPixelData: it throws when a pixel is not an exact palette member, and Quantize does
        //not guarantee its own output satisfies that. A screenshot must not be able to crash the game loop.
        var indices = PaletteMapper.MapToIndices(quantized.Entity, palette);

        var rgbPalette = new List<uint>(palette.Count);

        for (var i = 0; i < palette.Count; i++)
        {
            var c = palette[i];
            rgbPalette.Add(((uint)c.Red << 16) | ((uint)c.Green << 8) | c.Blue);
        }

        DataDiagnostics.Try(() => WritePalettizedPng(fileName, VIRTUAL_WIDTH, VIRTUAL_HEIGHT, indices, rgbPalette), "SaveScreenshot");
    }

    private static void WritePalettizedPng(string fileName, int width, int height, byte[] indices, List<uint> palette)
    {
        using var file = File.Create(fileName);

        //PNG signature
        file.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

        //IHDR — width, height, 8-bit indexed color
        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(0), width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), height);
        ihdr[8] = 8; //bit depth
        ihdr[9] = 3; //color type: indexed
        WritePngChunk(file, "IHDR"u8, ihdr);

        //PLTE — RGB triplets
        var plte = new byte[palette.Count * 3];

        for (var i = 0; i < palette.Count; i++)
        {
            var rgb = palette[i];
            plte[i * 3] = (byte)(rgb >> 16);
            plte[i * 3 + 1] = (byte)(rgb >> 8);
            plte[i * 3 + 2] = (byte)rgb;
        }

        WritePngChunk(file, "PLTE"u8, plte);

        //IDAT — zlib-compressed scanlines with no-filter bytes
        using var idatBuffer = new MemoryStream();

        using (var zlib = new ZLibStream(idatBuffer, CompressionLevel.Optimal, true))
            for (var y = 0; y < height; y++)
            {
                zlib.WriteByte(0); //filter: none
                zlib.Write(indices, y * width, width);
            }

        WritePngChunk(file, "IDAT"u8, idatBuffer.ToArray());

        //IEND
        WritePngChunk(file, "IEND"u8, []);
    }

    private static void WritePngChunk(Stream stream, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> buf = stackalloc byte[4];

        //chunk length (big-endian)
        BinaryPrimitives.WriteInt32BigEndian(buf, data.Length);
        stream.Write(buf);

        //chunk type
        stream.Write(type);

        //chunk data
        stream.Write(data);

        //CRC32 over type + data (PNG uses the standard CRC32 polynomial)
        var crc = 0xFFFFFFFFu;

        foreach (var b in type)
            crc = PngCrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);

        foreach (var b in data)
            crc = PngCrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);

        BinaryPrimitives.WriteUInt32BigEndian(buf, crc ^ 0xFFFFFFFF);
        stream.Write(buf);
    }

    private static readonly uint[] PngCrcTable = BuildCrcTable();

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];

        for (uint n = 0; n < 256; n++)
        {
            var c = n;

            for (var k = 0; k < 8; k++)
                c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;

            table[n] = c;
        }

        return table;
    }

    //the cursor, topmost, in the native pass (BRIG-217): the theme's cursor, else Brigid's own, from the launcher on. The
    //system cursor shows only when there is no cursor art. Outside the window the pointer position is the last one in the
    //window, so the drawn cursor does not show there
    private void DrawCursor(Matrix nativeScale)
    {
        var drawn = false;

        if (InputBuffer.PointerInWindow)
        {
            var role = UseHandCursor ? ThemeRoles.CursorHand : ThemeRoles.CursorPointer;

            SpriteBatch.Begin(samplerState: GlobalSettings.Sampler, transformMatrix: nativeScale);
            drawn = CursorArt.TryDraw(SpriteBatch, role, InputBuffer.PointerPosition);
            SpriteBatch.End();
        }

        if (IsMouseVisible == drawn)
            IsMouseVisible = !drawn;
    }

    protected override void Initialize()
    {
        base.Initialize();

        //set the window icon here (not in the ctor) — the SDL window doesn't exist until Run() creates it, so
        //Window.Handle is only valid once base.Initialize() has run
        SetWindowIcon();

        Window.ClientSizeChanged += OnClientSizeChanged;
        Window.FileDrop += OnFileDrop;

        //best-effort async release check; the start screen polls UpdateChecker.Available
        UpdateChecker.BeginCheck();
    }

    protected override void LoadContent()
    {
        SpriteBatch = new SpriteBatch(GraphicsDevice);

        RenderTarget = new RenderTarget2D(
            GraphicsDevice,
            VIRTUAL_WIDTH,
            VIRTUAL_HEIGHT,
            false,
            SurfaceFormat.Color,
            DepthFormat.Depth24Stencil8);
        InputBuffer.Initialize();
        Dispatcher = new InputDispatcher();
        Screens = new ScreenManager(this);

        TextureConverter.Device = GraphicsDevice;
        //construct FontEngine up front so the per-frame native UI pass always has a non-null FontEngine.Instance, even
        //while the launcher is up (it draws via SystemFontText, not FontEngine). Starts on the default face; the saved
        //face is applied in FinishAssetInitialization once ClientSettings has loaded.
        FontEngine.Initialize();
        UiRenderer.Instance = new UiRenderer(GraphicsDevice);

        //the launcher (server select + asset path) renders without any DA assets; it shows when the client is not set up
        //or the player asked for it (GlobalSettings.DecideStart). The asset-dependent startup is deferred to
        //FinishAssetInitialization until the user connects with a usable path.
        if (GlobalSettings.ShowLauncher)
            Screens.Switch(new LauncherScreen());
        else
            FinishAssetInitialization();
    }

    /// <summary>
    ///     Completes the asset-path-dependent startup once a usable asset path is known (resolved from config/env at
    ///     launch, or chosen in <see cref="LauncherScreen" />): loads the data context, client settings, fonts, and
    ///     cursor, then switches to the lobby/login screen. Called exactly once.
    /// </summary>
    /// <param name="launcherChoices">
    ///     The settings that the player chose in the launcher, or null. They replace the saved settings once the settings
    ///     load, before the theme is selected.
    /// </param>
    public void FinishAssetInitialization(LauncherChoices? launcherChoices = null)
    {
        //a data file that is there but damaged throws here; the next start then shows the launcher, not the same end
        GlobalSettings.InitializeAssetData();

        //the lobby host is settled by now (launcher selection or env override), so scope the server-pushed caches
        //before anything reads or writes them.
        ScopeServerCaches();
        ClientSettings.Load();

        if (launcherChoices is not null)
            ClientSettings.Apply(launcherChoices);

        AssetPackRegistry.SelectUiTheme(ClientSettings.UiTheme);
        //load keybind overrides from the app folder (DataPath was resolved during config/launcher setup, for the move of
        //an older keybinds.json from the data folder); pure defaults if absent.
        Keybinds.Load();
        //LoadContent constructed FontEngine early (with the default face) so the launcher's frames have a non-null
        //Instance; now that ClientSettings is loaded, switch to the user's saved face before the lobby appears.
        FontEngine.Instance.SetActiveFont(ClientSettings.FontIndex);
        FontEngine.Instance.SetButtonFont(ClientSettings.ButtonFont);

        //the data context, the screens and the dispatcher are ready here, and the first ScreenChanged is the lobby's
        DevModuleHost = DevModuleLoader.Load(this);
        Screens.Switch(new LobbyLoginScreen());
    }

    /// <summary>
    ///     Makes <paramref name="host" />:<paramref name="port" /> the lobby server, for the Servers window of the main
    ///     menu (BRIG-105, BRIG-218). Returns false, and changes nothing, when it is the server that the client uses now. Otherwise
    ///     the server state follows it: the metafile and map folders, the metafile data in memory, and the certificate
    ///     prompts of the old server. The data folder does not change.
    /// </summary>
    public bool UseLobbyServer(string host, int port)
    {
        if (!GlobalSettings.SetLobbyServer(host, port))
            return false;

        ScopeServerCaches();
        LobbyHomepage = null;
        AcceptedGreetingCheckSum = null;
        MetaSync.ServerChanged();
        CertificateTrustStore.ClearPendingPrompts();
        NoticeDebugLog.Write($"lobby server changed to {GlobalSettings.LobbyHost}:{GlobalSettings.LobbyPort}");

        return true;
    }

    //the one place that scopes the server caches (the metafile and map folders) to the lobby server
    internal static void ScopeServerCaches()
    {
        AppPaths.SetServerScope(GlobalSettings.LobbyEndpoint);
        DataDiagnostics.Try(() => Directory.CreateDirectory(MetaFilePath), "create metafile dir");
    }

    #region Window Sizing
    /// <summary>Current window size as an integer multiple of the 640×480 virtual resolution.</summary>
    internal int CurrentWindowMultiplier => WindowSizeMultiplier;

    /// <summary>
    ///     Largest integer multiple of the virtual resolution whose window still fits the current display, or
    ///     <see cref="DEFAULT_WINDOW_MULTIPLIER" /> as a fallback when the display can't be queried (never below 1).
    /// </summary>
    internal int MaxWindowMultiplierForDisplay()
    {
        var displayIndex = Sdl.SDL_GetWindowDisplayIndex(Window.Handle);

        if ((displayIndex < 0) || (Sdl.SDL_GetDisplayBounds(displayIndex, out var bounds) < 0))
            return DEFAULT_WINDOW_MULTIPLIER;

        return Math.Max(1, Math.Min(bounds.W / VIRTUAL_WIDTH, bounds.H / VIRTUAL_HEIGHT));
    }

    /// <summary>
    ///     Republishes the virtual→native scale to everything that caches it: the mouse coordinate transform and text
    ///     measurement. The render target is stretched to fill the backbuffer, so the scale is per-axis — equal on both
    ///     axes when 4:3 is locked, unequal when the user has maximized to a non-4:3 window.
    ///     <para>
    ///         Every <c>ApplyChanges</c> must be followed by this. The backbuffer can change part-way through a frame
    ///         (Alt+Enter cycling resizes from inside input dispatch), and until the scale is republished the rest of
    ///         that frame maps mouse events and measures text against the previous window size. Worse, <c>Draw</c> then
    ///         reads a fresh native scale while <see cref="FontEngine" /> still holds the stale layout scale, and the
    ///         native-pass assertion fires on a legitimate draw.
    ///     </para>
    /// </summary>
    private void SyncScalesToBackBuffer()
    {
        var pp = GraphicsDevice.PresentationParameters;
        var scaleX = (float)pp.BackBufferWidth / VIRTUAL_WIDTH;
        var scaleY = (float)pp.BackBufferHeight / VIRTUAL_HEIGHT;

        InputBuffer.SetVirtualScale(scaleX, scaleY);

        //a ClientSizeChanged raised while the window is still being created lands before LoadContent builds the engine
        FontEngine.Instance?.SetLayoutScale(scaleX, scaleY);
    }

    /// <summary>
    ///     Resizes the window to <paramref name="multiplier" />× the 640×480 virtual resolution, clamped to what fits the
    ///     current display. Leaves any maximized state so the OS window actually resizes. Returns the applied multiplier.
    /// </summary>
    internal int SetWindowMultiplier(int multiplier)
    {
        var clamped = Math.Clamp(multiplier, 1, MaxWindowMultiplierForDisplay());

        WindowSizeMultiplier = clamped;

        ResizingInProgress = true;

        //leave maximized state so the backbuffer resize actually shrinks the OS window
        if ((Sdl.SDL_GetWindowFlags(Window.Handle) & Sdl.SDL_WINDOW_MAXIMIZED) != 0)
            Sdl.SDL_RestoreWindow(Window.Handle);

        Graphics.PreferredBackBufferWidth = VIRTUAL_WIDTH * clamped;
        Graphics.PreferredBackBufferHeight = VIRTUAL_HEIGHT * clamped;
        Graphics.ApplyChanges();
        SyncScalesToBackBuffer();
        ResizingInProgress = false;

        return clamped;
    }

    /// <summary>
    ///     Brings the game window to the front and makes it the key window. An external dialog that took activation
    ///     does not always hand it back, and on macOS SDL hides the cursor through cursor rects that only the key
    ///     window applies.
    /// </summary>
    internal void RaiseWindow() => Sdl.SDL_RaiseWindow(Window.Handle);

    /// <summary>
    ///     Corrects the window size after a resize to enforce 4:3 aspect ratio.
    ///     Uses the larger dimension as the reference and adjusts the other.
    /// </summary>
/// <summary>
    ///     Returns the centered, integer-rounded rectangle of virtual 4:3 content inside a
    ///     backbuffer of the given size. Equal to the full backbuffer when it's already 4:3;
    ///     pillarboxes (wider windows) or letterboxes (taller windows) otherwise.
    /// </summary>
    

    private void OnClientSizeChanged(object? sender, EventArgs e)
    {
        if (ResizingInProgress)
            return;

        var width = Window.ClientBounds.Width;
        var height = Window.ClientBounds.Height;

        if ((width <= 0) || (height <= 0))
            return;

        //maximize button → fill the full monitor work area; skip 4:3 correction and let the
        //Draw path letterbox the 640×480 render target inside the non-4:3 window.
        var flags = Sdl.SDL_GetWindowFlags(Window.Handle);

        if ((flags & Sdl.SDL_WINDOW_MAXIMIZED) != 0)
            return;

        //determine corrected dimensions preserving 4:3
        var correctedWidth = (int)(height * ASPECT_RATIO);
        var correctedHeight = (int)(width / ASPECT_RATIO);

        int newWidth,
            newHeight;

        if (correctedWidth <= width)
        {
            //height is the constraining dimension
            newWidth = correctedWidth;
            newHeight = height;
        } else
        {
            //width is the constraining dimension
            newWidth = width;
            newHeight = correctedHeight;
        }

        if ((newWidth == width) && (newHeight == height))
            return;

        ResizingInProgress = true;

        Graphics.PreferredBackBufferWidth = newWidth;
        Graphics.PreferredBackBufferHeight = newHeight;
        Graphics.ApplyChanges();
        SyncScalesToBackBuffer();

        ResizingInProgress = false;
    }
    #endregion Window Sizing

    /// <summary>
    ///     Fired when all metadata files are up to date with the server.
    /// </summary>
    public event MetaDataSyncCompleteHandler? OnMetaDataSyncComplete;

    private const int LATENCY_POLL_INTERVAL_MS = 2000;

    /// <summary>
    ///     Keeps the trust store's TLS history current, and flags a server that has stopped upgrading.
    /// </summary>
    /// <remarks>
    ///     Recording is unconditional on success, not limited to hops that prompted: a server with a
    ///     publicly valid certificate is accepted silently and pins nothing, so without this the history
    ///     would be empty for exactly the servers most people connect to, and the downgrade warning
    ///     would never fire for them.
    ///     Raising the warning is left to the screen — this runs on the connect task, which must not
    ///     touch the control tree.
    /// </remarks>
    private void OnTransportEstablished(TransportEstablished transport)
    {
        if (transport.Encrypted)
        {
            if (CertificateTrustStore.RecordTlsSeen(transport.Server))
                NoticeDebugLog.Write($"recorded TLS history for {transport.Server}");

            return;
        }

        CertificateTrustStore.ClearAccepted();

        if (CertificateTrustStore.FlagDowngradeIfSeen(transport.Server))
            NoticeDebugLog.Write(
                $"!!! {transport.Server} has completed a TLS session before but did not upgrade this time");
    }

    private void OnConnectionStateChanged(ConnectionState oldState, ConnectionState newState)
    {
        if (newState == ConnectionState.World)
        {
            LatencyPollCts?.Cancel();
            LatencyPollCts?.Dispose();
            LatencyPollCts = new CancellationTokenSource();
            var token = LatencyPollCts.Token;
            _ = Task.Run(() => PollTcpLatencyAsync(token), token);
        } else if (oldState == ConnectionState.World)
        {
            LatencyPollCts?.Cancel();
            LatencyPollCts?.Dispose();
            LatencyPollCts = null;
            LatencyMonitor.Update(null);
        }
    }

    private async Task PollTcpLatencyAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            LatencyMonitor.Update(Connection.Client.TryGetTcpSmoothedRttMs(out var rttMs) ? rttMs : null);

            try
            {
                await Task.Delay(LATENCY_POLL_INTERVAL_MS, token);
            } catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private void OnFileDrop(object? sender, FileDropEventArgs e) => DropFiles(e.Files);

    /// <summary>
    ///     Installs the first theme file that the player dropped on the window. The launcher runs before the packs load, so
    ///     a drop there does nothing. Internal for the test driver.
    /// </summary>
    internal void DropFiles(IReadOnlyList<string> files)
    {
        if (Screens?.ActiveScreen is not (LobbyLoginScreen or WorldScreen) || (files.Count == 0))
            return;

        ThemeInstalls.PrepareFile(files.FirstOrDefault(file => file.EndsWith(".datf", StringComparison.OrdinalIgnoreCase)) ?? files[0]);
    }

    protected override void UnloadContent()
    {
        //before the screens: a module can hold panels on a screen root
        DevModuleLoader.UnloadAll();
        Window.ClientSizeChanged -= OnClientSizeChanged;
        Window.FileDrop -= OnFileDrop;
        RenderTarget.Dispose();
        Screens.Dispose();
        Connection.Dispose();
        InputBuffer.Shutdown();
        CreatureRenderer.Dispose();
        AislingRenderer.Dispose();
        EffectRenderer.Dispose();
        ItemRenderer.Dispose();
        SoundSystem.Dispose();
        Reports.Dispose();
        UiRenderer.Instance?.Dispose();
        UiRenderer.Instance = null;
        base.UnloadContent();
    }

    protected override void Update(GameTime gameTime)
    {
        DebugOverlay.BeginFrame();

        SyncScalesToBackBuffer();

        //a dev module that gives input pushes it here, so that the freeze below takes it into this update
        DevModuleHost?.RaiseUpdateStarted(gameTime);

        //freeze buffered input for this frame before anything reads it
        InputBuffer.Update(IsActive);
        UseHandCursor = false;

        //f11 — toggle debug overlay (handled globally before screen update); shift+f11 opens the dev menu instead while
        //dev modules are on
        if (InputBuffer.WasKeyPressed(Keybinds.DEBUG_OVERLAY_KEY))
        {
            if (DevModuleHost is not null && (InputBuffer.IsKeyHeld(Keys.LeftShift) || InputBuffer.IsKeyHeld(Keys.RightShift)))
                DevMenuControl.Toggle(Screens.ActiveScreen?.Root, DevModuleLoader.Modules, DevModuleHost.Log);
            else
                DebugOverlay.Toggle();
        }

        //debug key layer — numpad acts as per-feature toggles, but only while the overlay is up. Gating the reads on
        //IsActive keeps the numpad free for normal use when debug is off.
        if (DebugOverlay.IsActive)
        {
            if (InputBuffer.WasKeyPressed(Keys.NumPad1))
                DebugOverlay.ShowUiBoxes ^= true;

            if (InputBuffer.WasKeyPressed(Keys.NumPad2))
                DebugOverlay.ShowUiNames ^= true;

            if (InputBuffer.WasKeyPressed(Keys.NumPad3))
                DebugOverlay.ShowWorld ^= true;

            if (InputBuffer.WasKeyPressed(Keys.NumPad4))
                DebugOverlay.ShowPerf ^= true;

            //numpad 0 — restore all sub-toggles (escape hatch after muting individual layers)
            if (InputBuffer.WasKeyPressed(Keys.NumPad0))
                DebugOverlay.ShowUiBoxes = DebugOverlay.ShowUiNames = DebugOverlay.ShowWorld = DebugOverlay.ShowPerf = true;

            //ctrl+g — the primitive gallery: the reference sheet for the flat look, or for the installed theme
            if ((InputBuffer.IsKeyHeld(Keys.LeftControl) || InputBuffer.IsKeyHeld(Keys.RightControl)) && InputBuffer.WasKeyPressed(Keys.G))
                PrimitiveGallery.Toggle(Screens.ActiveScreen?.Root);
        }

        //f12 — screenshot
        if (InputBuffer.WasKeyPressed(Keybinds.SCREENSHOT_KEY))
            RequestScreenshot();

        DebugOverlay.Update(gameTime);

        //pump audio decodes and reset the same-frame dedup window before any handler can trigger sounds
        SoundSystem.Update();

        //drain and process network packets each frame
        PacketBuffer.Clear();
        Connection.ProcessPackets(PacketBuffer);

        //the metafile sync runs on this thread, and only while the connection is in World: a loss, a logout and a world
        //transfer each leave World, and each world entry asks for a new list. The state is read here, because a close
        //raises StateChanged on the network thread
        MetaSync.Update(Connection.State);

        //the theme title font, here in the update and not in a draw, on every screen: a font that could not be read is
        //read again after its retry time (BRIG-227), and a call with no change returns at once
        ThemeArt.EnsureThemeFonts();

        if (ThemeInstalls.TakeDialogEnd())
            RaiseWindow();

        Screens.Update(gameTime);
        SaveNotices.ShowOn(Screens.ActiveScreen);

        base.Update(gameTime);
    }

    #region Metadata Sync
    private void HandleMetaData(ServerPackets.MetafilePacket pkt)
    {
        switch (pkt)
        {
            case ServerPackets.MetafileChecksumsPacket checksums:
                MetaSync.OnChecksums(Connection.State, checksums.Entries?.Select(entry => (entry.Name, entry.Checksum)));

                break;

            case ServerPackets.MetafileDataPacket data:
                MetaSync.OnData(Connection.State, data.Name, data.Checksum, data.Data);

                break;
        }
    }
    #endregion
}