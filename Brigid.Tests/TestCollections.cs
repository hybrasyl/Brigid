using Xunit;

namespace Brigid.Tests;

// Every test collection is defined here (BRIG-111). A test class that changes static state joins the collection of that
// state with [Collection("Name")]. A collection with DisableParallelization runs alone; the others run beside other
// test classes, and only their own classes run in series.

// AssetPackRegistry is static: RegisterForTest and ResetForTest change it. The tests that change it run alone.
[CollectionDefinition("AssetPackRegistry", DisableParallelization = true)]
public sealed class AssetPackRegistryCollection;

// ClientSettings is static: ClientSettings.Read sets the settings of a file. The tests that read a settings file run alone.
[CollectionDefinition("ClientSettings", DisableParallelization = true)]
public sealed class ClientSettingsCollection;

// DataDiagnostics.Log is static. The tests that replace it run alone.
[CollectionDefinition("DataDiagnostics", DisableParallelization = true)]
public sealed class DataDiagnosticsCollection;

// DebugOverlay is static. The tests that change it run alone.
[CollectionDefinition("DebugOverlay", DisableParallelization = true)]
public sealed class DebugOverlayCollection;

// FontEngine is static, and its FontStashSharp font system takes one thread at a time (the game draws text from one
// thread). The tests that use it run alone.
[CollectionDefinition("FontEngine", DisableParallelization = true)]
public sealed class FontEngineCollection;

// The GameClient connect timeouts (GreetingTimeout, UpgradeTimeout) are static. The tests that change them run in
// series with each other; the other tests do not read them.
[CollectionDefinition("GameClientTimeouts")]
public sealed class GameClientTimeoutsCollection;

// InputBuffer is static: its held keys and its buffered events. The tests that give it an SDL event run alone.
[CollectionDefinition("InputBuffer", DisableParallelization = true)]
public sealed class InputBufferCollection;

// Keybinds is static: SetBinding and ResetAll change its overrides. The tests that change them run alone: in this
// collection, or in another collection that runs alone.
[CollectionDefinition("Keybinds", DisableParallelization = true)]
public sealed class KeybindsCollection;

// LauncherConfig is static: Load(path) and Save(path) change its servers, its folder and its options. The tests that
// load a config file run in series with each other; a test that also uses FontEngine joins that collection, which runs
// alone.
[CollectionDefinition("SettingsFiles")]
public sealed class SettingsFilesCollection;

// UITextBox keeps one static FocusedTextBox, and a focused box removes the focus from any other.
// InputDispatcher.Instance is static too, and an open DropDown writes to it. The tests that focus a text box or use the
// dispatcher run alone.
[CollectionDefinition("UITextBoxFocus", DisableParallelization = true)]
public sealed class UITextBoxFocusCollection;

// WorldState is static. The tests that change it run alone.
[CollectionDefinition("WorldState", DisableParallelization = true)]
public sealed class WorldStateCollection;
