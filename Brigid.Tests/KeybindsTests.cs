using Brigid;
using Brigid.Data;
using Brigid.Definitions;
using Brigid.Systems.Keybinds;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace Brigid.Tests;

/// <summary>
///     B1 foundation tests: the default bindings must resolve byte-for-byte to the client's current
///     Windows chords, the per-OS <see cref="ChordMods.Meta" /> split must behave, and overrides must
///     round-trip through <c>keybinds.json</c>. Every test calls <see cref="Keybinds.ResetAll" /> first
///     because the registry is process-global static.
/// </summary>
[Collection("Keybinds")]
public sealed class KeybindsTests
{
    //simulates a Windows/Linux key event: pressing Ctrl sets BOTH Ctrl and Meta (same physical key),
    //mirroring InputBuffer.TranslateSdlMods on non-macOS.
    private static KeyDownEvent WinKey(Keys key, bool ctrl = false, bool shift = false, bool alt = false)
    {
        var mods = KeyModifiers.None;

        if (ctrl)
            mods |= KeyModifiers.Ctrl | KeyModifiers.Meta;

        if (shift)
            mods |= KeyModifiers.Shift;

        if (alt)
            mods |= KeyModifiers.Alt;

        return new KeyDownEvent { Key = key, Modifiers = mods };
    }

    //simulates a macOS key event: Cmd sets Meta only, physical Ctrl sets Ctrl only — they are distinct keys.
    private static KeyDownEvent MacKey(Keys key, bool cmd = false, bool ctrl = false, bool shift = false, bool alt = false)
    {
        var mods = KeyModifiers.None;

        if (cmd)
            mods |= KeyModifiers.Meta;

        if (ctrl)
            mods |= KeyModifiers.Ctrl;

        if (shift)
            mods |= KeyModifiers.Shift;

        if (alt)
            mods |= KeyModifiers.Alt;

        return new KeyDownEvent { Key = key, Modifiers = mods };
    }

    [Theory]
    [InlineData(Keys.C, false, CommandId.Editor_Copy)]
    [InlineData(Keys.X, false, CommandId.Editor_Cut)]
    [InlineData(Keys.V, false, CommandId.Editor_Paste)]
    [InlineData(Keys.Z, false, CommandId.Editor_Undo)]
    [InlineData(Keys.Z, true, CommandId.Editor_Redo)]
    [InlineData(Keys.A, false, CommandId.Editor_SelectAll)]
    public void Windows_EditorChords_ResolveToCurrentDefaults(Keys key, bool shift, CommandId expected)
    {
        Keybinds.ResetAll();

        Assert.Equal(expected, Keybinds.Resolve(WinKey(key, ctrl: true, shift: shift), KeybindContext.TextEditing));
    }

    [Fact]
    public void Windows_CtrlA_IsSelectAll()
    {
        Keybinds.ResetAll();

        //average-user convention: bare Ctrl+A is select-all. Ctrl+Shift+A is no longer bound (was select-all).
        Assert.Equal(CommandId.Editor_SelectAll, Keybinds.Resolve(WinKey(Keys.A, ctrl: true), KeybindContext.TextEditing));
        Assert.Null(Keybinds.Resolve(WinKey(Keys.A, ctrl: true, shift: true), KeybindContext.TextEditing));
    }

    [Fact]
    public void Windows_LineStartEnd_AreAltArrows_NotCtrlAE()
    {
        Keybinds.ResetAll();

        //readline line-start/end kept as remappable commands but defaulted onto Alt+Left/Right so Ctrl+A is free
        //for select-all. The old Ctrl+A/Ctrl+E readline chords no longer resolve to line-start/end.
        Assert.Equal(CommandId.Editor_LineStart, Keybinds.Resolve(WinKey(Keys.Left, alt: true), KeybindContext.TextEditing));
        Assert.Equal(CommandId.Editor_LineEnd, Keybinds.Resolve(WinKey(Keys.Right, alt: true), KeybindContext.TextEditing));
        Assert.Null(Keybinds.Resolve(WinKey(Keys.E, ctrl: true), KeybindContext.TextEditing));
    }

    [Fact]
    public void Windows_CtrlZ_IsUndo_CtrlShiftZ_IsRedo()
    {
        Keybinds.ResetAll();

        Assert.Equal(CommandId.Editor_Undo, Keybinds.Resolve(WinKey(Keys.Z, ctrl: true), KeybindContext.TextEditing));
        Assert.Equal(CommandId.Editor_Redo, Keybinds.Resolve(WinKey(Keys.Z, ctrl: true, shift: true), KeybindContext.TextEditing));
    }

    [Fact]
    public void ExtraModifier_DoesNotMatch()
    {
        Keybinds.ResetAll();

        //Ctrl+Shift+C is not bound to anything — Copy has no Shift, so it must not fire.
        Assert.Null(Keybinds.Resolve(WinKey(Keys.C, ctrl: true, shift: true), KeybindContext.TextEditing));
    }

    [Fact]
    public void NoPrimaryModifier_DoesNotMatchMetaChord()
    {
        Keybinds.ResetAll();

        //plain C (no Ctrl) must not match Meta+C.
        Assert.Null(Keybinds.Resolve(WinKey(Keys.C), KeybindContext.TextEditing));
        Assert.False(Keybinds.Matches(WinKey(Keys.C), CommandId.Editor_Copy));
    }

    [Fact]
    public void ContextIsolation_ReadViewOnlyResolvesReadCommands()
    {
        Keybinds.ResetAll();

        //Ctrl+C resolves to the ReadView copy in a read-only view and the editor copy in an editor — the same
        //physical chord, disambiguated by context.
        Assert.Equal(CommandId.Read_Copy, Keybinds.Resolve(WinKey(Keys.C, ctrl: true), KeybindContext.ReadView));
        Assert.Equal(CommandId.Editor_Copy, Keybinds.Resolve(WinKey(Keys.C, ctrl: true), KeybindContext.TextEditing));

        //Ctrl+A is select-all in both contexts (consistent average-user convention), routed per context.
        Assert.Equal(CommandId.Read_SelectAll, Keybinds.Resolve(WinKey(Keys.A, ctrl: true), KeybindContext.ReadView));
        Assert.Equal(CommandId.Editor_SelectAll, Keybinds.Resolve(WinKey(Keys.A, ctrl: true), KeybindContext.TextEditing));

        //editor-only commands (cut/paste/undo) have no ReadView binding.
        Assert.Null(Keybinds.Resolve(WinKey(Keys.X, ctrl: true), KeybindContext.ReadView));
    }

    [Fact]
    public void MacOS_Cmd_DrivesPrimaryActions_PhysicalCtrlUnbound()
    {
        Keybinds.ResetAll();

        //Cmd+C copy, Cmd+A select-all; line-start/end are Alt+Left/Right cross-OS.
        Assert.Equal(CommandId.Editor_Copy, Keybinds.Resolve(MacKey(Keys.C, cmd: true), KeybindContext.TextEditing));
        Assert.Equal(CommandId.Editor_SelectAll, Keybinds.Resolve(MacKey(Keys.A, cmd: true), KeybindContext.TextEditing));
        Assert.Equal(CommandId.Editor_LineStart, Keybinds.Resolve(MacKey(Keys.Left, alt: true), KeybindContext.TextEditing));

        //physical Ctrl+A on macOS is NOT bound (select-all is Cmd+A); physical Ctrl+C is NOT copy (copy is Cmd+C).
        Assert.Null(Keybinds.Resolve(MacKey(Keys.A, ctrl: true), KeybindContext.TextEditing));
        Assert.Null(Keybinds.Resolve(MacKey(Keys.C, ctrl: true), KeybindContext.TextEditing));
    }

    //runs body with the macOS default-value overlay active, restoring the flag + overrides afterwards. The seam
    //(Keybinds.MacDefaultsActive) lets a non-mac host exercise the overlay the same way MacKey simulates events.
    private static void WithMacDefaults(Action body)
    {
        Keybinds.ResetAll();
        var previous = Keybinds.MacDefaultsActive;
        Keybinds.MacDefaultsActive = true;

        try
        {
            body();
        } finally
        {
            Keybinds.MacDefaultsActive = previous;
            Keybinds.ResetAll();
        }
    }

    [Fact]
    public void MacDefaults_AddCmdArrowLineNav_AsSecondary()
    {
        WithMacDefaults(() =>
        {
            //the mac overlay adds Cmd+Left/Right as a SECONDARY on top of the cross-OS Alt+Left/Right primary.
            var lineStart = Keybinds.EffectiveDefault(CommandId.Editor_LineStart);
            Assert.Equal(new KeyChord(Keys.Left, ChordMods.Alt), lineStart.Primary);
            Assert.Equal(new KeyChord(Keys.Left, ChordMods.Meta), lineStart.Secondary);
            Assert.True(Keybinds.SupportsSecondary(CommandId.Editor_LineStart));

            //both chords resolve on macOS: the portable Alt+Left and the platform-native Cmd+Left.
            Assert.Equal(CommandId.Editor_LineStart, Keybinds.Resolve(MacKey(Keys.Left, alt: true), KeybindContext.TextEditing));
            Assert.Equal(CommandId.Editor_LineStart, Keybinds.Resolve(MacKey(Keys.Left, cmd: true), KeybindContext.TextEditing));
            Assert.Equal(CommandId.Editor_LineEnd, Keybinds.Resolve(MacKey(Keys.Right, cmd: true), KeybindContext.TextEditing));
        });
    }

    [Fact]
    public void MacDefaults_DoNotLeakToNonMac()
    {
        Keybinds.ResetAll();
        var previous = Keybinds.MacDefaultsActive;
        Keybinds.MacDefaultsActive = false;

        try
        {
            //without the overlay, line-nav is single-chord Alt+arrows and Cmd+Left carries no secondary meaning.
            Assert.Null(Keybinds.EffectiveDefault(CommandId.Editor_LineStart).Secondary);
            Assert.False(Keybinds.SupportsSecondary(CommandId.Editor_LineStart));
            Assert.Equal(new KeyChord(Keys.Left, ChordMods.Alt), Keybinds.EffectiveDefault(CommandId.Editor_LineStart).Primary);
        } finally
        {
            Keybinds.MacDefaultsActive = previous;
        }
    }

    [Fact]
    public void MacDefaults_LineNav_KeepTheBasePrimary()
    {
        //the line-nav overlay is purely additive: it must keep the cross-OS Alt+arrow primary and only add the
        //Cmd+arrow secondary. Guards against a base-primary change silently leaving the mac table stale. (A
        //future non-additive mac default — e.g. Cmd+, for settings — would legitimately not be listed here.)
        WithMacDefaults(() =>
        {
            foreach (var id in new[] { CommandId.Editor_LineStart, CommandId.Editor_LineEnd })
                Assert.Equal(Keybinds.Defaults[id].Binding.Primary, Keybinds.EffectiveDefault(id).Primary);
        });
    }

    [Fact]
    public void MacDefaults_OverrideStillWins()
    {
        WithMacDefaults(() =>
        {
            //a user override supersedes the per-OS default, same as on any platform.
            Keybinds.SetBinding(CommandId.Editor_LineStart, new KeyChord(Keys.Home));
            Assert.Equal(new KeyChord(Keys.Home), Keybinds.Effective(CommandId.Editor_LineStart).Primary);
            Assert.Null(Keybinds.Resolve(MacKey(Keys.Left, cmd: true), KeybindContext.TextEditing));
        });
    }

    [Fact]
    public void Override_TakesPrecedenceOverDefault()
    {
        Keybinds.ResetAll();

        try
        {
            Keybinds.SetBinding(CommandId.Editor_Copy, new KeyChord(Keys.Insert, ChordMods.Meta));

            Assert.Equal(new KeyChord(Keys.Insert, ChordMods.Meta), Keybinds.Effective(CommandId.Editor_Copy).Primary);
            Assert.Equal(CommandId.Editor_Copy, Keybinds.Resolve(WinKey(Keys.Insert, ctrl: true), KeybindContext.TextEditing));

            //the former default chord no longer resolves to Copy.
            Assert.Null(Keybinds.Resolve(WinKey(Keys.C, ctrl: true), KeybindContext.TextEditing));
        } finally
        {
            Keybinds.ResetAll();
        }
    }

    [Fact]
    public void Persistence_RoundTripsOverridesOnly()
    {
        Keybinds.ResetAll();
        var tempDir = Path.Combine(Path.GetTempPath(), "brigid-keybinds-test-" + Guid.NewGuid().ToString("N"));

        //the folder does not exist yet: a save into a new app folder makes it
        var file = Path.Combine(tempDir, Keybinds.FILE_NAME);

        try
        {
            var custom = new KeyChord(Keys.F12, ChordMods.Meta | ChordMods.Shift);
            Keybinds.SetBinding(CommandId.Editor_Paste, custom);
            Keybinds.Save(file);

            //command names — not ordinals — are the JSON keys, so reordering the enum can't corrupt saved
            //files. Assert the name is on disk (a numeric-key regression would still round-trip and hide this).
            Assert.Contains("\"Editor_Paste\"", File.ReadAllText(file));

            //wipe in-memory overrides, then reload from disk.
            Keybinds.ResetAll();
            Assert.Equal(Keybinds.Defaults[CommandId.Editor_Paste].Chord, Keybinds.Effective(CommandId.Editor_Paste).Primary);

            Keybinds.Load(file);
            Assert.Equal(custom, Keybinds.Effective(CommandId.Editor_Paste).Primary);

            //untouched commands remain at their defaults (overrides-only file).
            Assert.Equal(Keybinds.Defaults[CommandId.Editor_Copy].Chord, Keybinds.Effective(CommandId.Editor_Copy).Primary);
        } finally
        {
            Keybinds.ResetAll();

            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    //BRIG-156 D-E5: no tab command goes, so a saved binding of each one still loads
    [Fact]
    public void ASavedBindingOfEachTabCommandStillLoads()
    {
        Keybinds.ResetAll();
        var tempDir = Path.Combine(Path.GetTempPath(), "brigid-keybinds-test-" + Guid.NewGuid().ToString("N"));
        var file = Path.Combine(tempDir, Keybinds.FILE_NAME);
        var commands = Brigid.Screens.WorldScreen.TabCommands.SelectMany(t => t.Alt is { } alt ? new[] { t.Base, alt } : [t.Base]).ToList();
        var catalog = KeybindCatalog.Entries.Where(entry => entry.Section == KeybindCatalog.KeybindSection.HudTabs).Select(entry => entry.Id);
        Assert.Equal(catalog.Order(), commands.Order());
        var chords = commands.Select((_, index) => new KeyChord(Keys.F1 + index, ChordMods.Ctrl | ChordMods.Alt)).ToList();

        try
        {
            for (var i = 0; i < commands.Count; i++)
                Keybinds.SetBinding(commands[i], chords[i]);

            Assert.Equal(SaveResult.Saved, Keybinds.Save(file));
            Keybinds.ResetAll();

            //the file keys a binding by the name of its command, so a renamed command would not load from a player's file
            var text = File.ReadAllText(file);

            foreach (var name in (string[])
                     [
                         "World_TabInventory", "World_TabInventoryExpand", "World_TabSkills", "World_TabSkillsAlt", "World_TabSpells",
                         "World_TabSpellsAlt", "World_TabChat", "World_TabChatHistory", "World_TabStats", "World_TabStatsExtended",
                         "World_TabTools"
                     ])
                Assert.Contains($"\"{name}\"", text);

            Keybinds.Load(file);

            Assert.Equal(chords, commands.Select(command => Keybinds.Effective(command).Primary));
        } finally
        {
            Keybinds.ResetAll();

            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    //writes a keybinds file that binds Paste to Shift+F12, and resets the binds
    private static void WriteBindsFile(string path)
    {
        Keybinds.SetBinding(CommandId.Editor_Paste, new KeyChord(Keys.F12, ChordMods.Shift));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        Assert.Equal(SaveResult.Saved, Keybinds.Save(path));
        Keybinds.ResetAll();
    }

    private static bool PasteIsShiftF12() => Keybinds.Effective(CommandId.Editor_Paste).Primary == new KeyChord(Keys.F12, ChordMods.Shift);

    [Fact]
    public void TheOldFileMovesWhenTheAppFolderHasNone()
    {
        var root = Directory.CreateTempSubdirectory("brigid-keybinds-move-").FullName;

        try
        {
            var data = Path.Combine(root, "data");
            var legacy = Path.Combine(data, Keybinds.FILE_NAME);
            var target = Path.Combine(root, "app", Keybinds.FILE_NAME);
            WriteBindsFile(legacy);

            Keybinds.Load(data, target);

            Assert.True(PasteIsShiftF12());
            Assert.False(File.Exists(legacy));

            //the new file holds the binds
            Keybinds.ResetAll();
            Keybinds.Load(target);
            Assert.True(PasteIsShiftF12());
        } finally
        {
            Keybinds.ResetAll();
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void TheAppFolderFileWinsOverTheOldFile()
    {
        var root = Directory.CreateTempSubdirectory("brigid-keybinds-move-").FullName;

        try
        {
            var data = Path.Combine(root, "data");
            var legacy = Path.Combine(data, Keybinds.FILE_NAME);
            var target = Path.Combine(root, "app", Keybinds.FILE_NAME);
            WriteBindsFile(legacy);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllText(target, "{}");

            Keybinds.Load(data, target);

            Assert.False(PasteIsShiftF12());
            Assert.True(File.Exists(legacy));
        } finally
        {
            Keybinds.ResetAll();
            Directory.Delete(root, recursive: true);
        }
    }

    // A copy of the old file came over read-only from a read-only old file, and each later save of the new file failed.
    // The binds are saved to a new file now, through a temporary file.
    [Fact]
    public void AReadOnlyOldFileGivesANewFileThatSaves()
    {
        var root = Directory.CreateTempSubdirectory("brigid-keybinds-move-").FullName;
        var data = Path.Combine(root, "data");
        var legacy = Path.Combine(data, Keybinds.FILE_NAME);

        try
        {
            var target = Path.Combine(root, "app", Keybinds.FILE_NAME);
            WriteBindsFile(legacy);
            File.SetAttributes(legacy, FileAttributes.ReadOnly);

            Keybinds.Load(data, target);

            Assert.True(PasteIsShiftF12());
            Assert.Equal(SaveResult.Saved, Keybinds.Save(target));
        } finally
        {
            Keybinds.ResetAll();

            if (File.Exists(legacy))
                File.SetAttributes(legacy, FileAttributes.Normal);

            Directory.Delete(root, recursive: true);
        }
    }

    //a target that cannot be read (a folder in its place) is not missing, so the old file does not take its place
    [Fact]
    public void ATargetThatCannotBeReadKeepsTheOldFile()
    {
        var root = Directory.CreateTempSubdirectory("brigid-keybinds-move-").FullName;

        try
        {
            var data = Path.Combine(root, "data");
            var legacy = Path.Combine(data, Keybinds.FILE_NAME);
            var target = Path.Combine(root, "app", Keybinds.FILE_NAME);
            WriteBindsFile(legacy);
            Directory.CreateDirectory(target);

            Keybinds.Load(data, target);

            Assert.False(PasteIsShiftF12());
            Assert.True(File.Exists(legacy));
            Assert.Equal(SaveResult.Unreadable, Keybinds.Save(target));
        } finally
        {
            Keybinds.ResetAll();
            Directory.Delete(root, recursive: true);
        }
    }

    //an old file that could be neither moved nor copied was read in place; when that read also failed, the defaults
    //loaded, and the first save made the new file from them, so the old binds were never read again. A read of the old
    //file that fails now refuses the saves of the new file
    [Fact]
    public void AnOldFileThatCannotBeReadRefusesTheSaveOfTheNewFile()
    {
        var root = Directory.CreateTempSubdirectory("brigid-keybinds-locked-").FullName;
        var old = Path.Combine(root, Keybinds.FILE_NAME);
        var target = Path.Combine(root, "app", Keybinds.FILE_NAME);

        try
        {
            Keybinds.ResetAll();
            File.WriteAllText(old, "{}");

            using (new FileStream(old, FileMode.Open, FileAccess.Read, FileShare.None))
                Keybinds.Load(root, target);

            Keybinds.SetBinding(CommandId.Editor_Paste, new KeyChord(Keys.F12, ChordMods.Shift));

            Assert.Equal(SaveResult.Unreadable, Keybinds.Save(target));
            Assert.False(File.Exists(target));

            //the next start reads the old file, saves its binds to the new file and deletes it, which allows the saves again
            Keybinds.Load(root, target);

            Assert.Equal(SaveResult.Saved, Keybinds.Save(target));
        } finally
        {
            Keybinds.ResetAll();
            Directory.Delete(root, recursive: true);
        }
    }

    //a save that the system refused (a read-only file, a folder that the player cannot change) threw out of the Options
    //rebind and stopped the client. A folder in the place of the file makes the save fail on every platform
    [Fact]
    public void ASaveThatFailsDoesNotThrow()
    {
        var root = Directory.CreateTempSubdirectory("brigid-keybinds-failed-").FullName;
        var path = Path.Combine(root, Keybinds.FILE_NAME);

        try
        {
            Keybinds.ResetAll();
            Directory.CreateDirectory(path);

            Keybinds.SetBinding(CommandId.Editor_Paste, new KeyChord(Keys.F12, ChordMods.Shift));

            Assert.Equal(SaveResult.Failed, Keybinds.Save(path));
            Assert.True(Directory.Exists(path));
        } finally
        {
            Keybinds.ResetAll();
            Directory.Delete(root, recursive: true);
        }
    }

    // A corrupt old file in a data folder that the client cannot change refused the saves of the new file at each
    // start: its .bad copy failed, and the failed copy marked it unreadable. The old file stays now, and the new file
    // saves.
    [Fact]
    public void AnOldFileThatDoesNotParseStaysAndTheNewFileSaves()
    {
        var root = Directory.CreateTempSubdirectory("brigid-keybinds-move-").FullName;

        try
        {
            Keybinds.ResetAll();
            var data = Path.Combine(root, "data");
            var legacy = Path.Combine(data, Keybinds.FILE_NAME);
            var target = Path.Combine(root, "app", Keybinds.FILE_NAME);
            Directory.CreateDirectory(data);
            File.WriteAllText(legacy, "{ broken");

            Keybinds.Load(data, target);

            Assert.Equal("{ broken", File.ReadAllText(legacy));
            Assert.False(File.Exists(legacy + ".bad"));
            Assert.False(File.Exists(target));
            Assert.Equal(SaveResult.Saved, Keybinds.Save(target));
        } finally
        {
            Keybinds.ResetAll();
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("missing")]
    public void NoOldFileMakesNoFile(string dataFolder)
    {
        var root = Directory.CreateTempSubdirectory("brigid-keybinds-move-").FullName;

        try
        {
            Keybinds.ResetAll();
            var data = dataFolder.Length == 0 ? "" : Path.Combine(root, dataFolder);
            var target = Path.Combine(root, "app", Keybinds.FILE_NAME);

            Keybinds.Load(data, target);

            Assert.False(File.Exists(target));
        } finally
        {
            Keybinds.ResetAll();
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Redo_ResolvesFromBothChords()
    {
        Keybinds.ResetAll();

        //redo's two historical chords must both resolve — the single-chord model would silently drop one.
        Assert.Equal(CommandId.Editor_Redo, Keybinds.Resolve(WinKey(Keys.Z, ctrl: true, shift: true), KeybindContext.TextEditing));
        Assert.Equal(CommandId.Editor_Redo, Keybinds.Resolve(WinKey(Keys.Y, ctrl: true), KeybindContext.TextEditing));
    }

    [Theory]
    [InlineData(Keys.F1, CommandId.World_HelpMerchant)]
    [InlineData(Keys.F3, CommandId.World_MacroMenu)]
    [InlineData(Keys.F4, CommandId.World_Settings)]
    [InlineData(Keys.F5, CommandId.World_Refresh)]
    [InlineData(Keys.F7, CommandId.World_BoardList)]
    [InlineData(Keys.F8, CommandId.World_KeybindMenu)]
    [InlineData(Keys.F9, CommandId.World_IgnoreList)]
    [InlineData(Keys.F10, CommandId.World_FriendsList)]
    [InlineData(Keys.Q, CommandId.World_TogglePauseMenu)]
    [InlineData(Keys.Space, CommandId.World_Assail)]
    [InlineData(Keys.T, CommandId.World_TownMap)]
    //Oem/Page keys — the most likely spot for a parity typo, so pin them explicitly.
    [InlineData(Keys.PageUp, CommandId.World_TabMapZoomIn)]
    [InlineData(Keys.PageDown, CommandId.World_TabMapZoomOut)]
    [InlineData(Keys.OemQuestion, CommandId.World_SwapHudLayout)]
    [InlineData(Keys.OemTilde, CommandId.World_UnequipWeaponShield)]
    public void WorldHud_PlainHotkeys_ResolveToCurrentDefaults(Keys key, CommandId expected)
    {
        Keybinds.ResetAll();

        Assert.Equal(expected, Keybinds.Resolve(WinKey(key), KeybindContext.WorldHud));
    }

    [Fact]
    public void WorldHud_ShiftChords_ResolveToCurrentDefaults()
    {
        Keybinds.ResetAll();

        //the migrated Shift chords: Shift is part of the chord (byte-for-byte the old handler's checks).
        Assert.Equal(CommandId.World_Whisper, Keybinds.Resolve(WinKey(Keys.OemQuotes, shift: true), KeybindContext.WorldHud));
        Assert.Equal(CommandId.World_ChatScrollUp, Keybinds.Resolve(WinKey(Keys.Up, shift: true), KeybindContext.WorldHud));
        Assert.Equal(CommandId.World_ChatScrollDown, Keybinds.Resolve(WinKey(Keys.Down, shift: true), KeybindContext.WorldHud));
    }

    //BRIG-144: Shift+/ selects the new HUD while it is built; / keeps the swap of the classic and the large HUD
    [Fact]
    public void WorldHud_ShiftSlash_IsTheMainHud_BareSlash_IsTheSwap()
    {
        Keybinds.ResetAll();

        Assert.Equal(CommandId.World_ToggleMainHud, Keybinds.Resolve(WinKey(Keys.OemQuestion, shift: true), KeybindContext.WorldHud));
        Assert.Equal(CommandId.World_SwapHudLayout, Keybinds.Resolve(WinKey(Keys.OemQuestion), KeybindContext.WorldHud));
    }

    [Theory]
    [InlineData(Keys.Up, CommandId.Move_Up)]
    [InlineData(Keys.C, CommandId.Move_Up)]
    [InlineData(Keys.Right, CommandId.Move_Right)]
    [InlineData(Keys.V, CommandId.Move_Right)]
    [InlineData(Keys.Down, CommandId.Move_Down)]
    [InlineData(Keys.X, CommandId.Move_Down)]
    [InlineData(Keys.Left, CommandId.Move_Left)]
    [InlineData(Keys.Z, CommandId.Move_Left)]
    public void WorldHud_MovementKeys_ResolveToDirection(Keys key, CommandId expected)
    {
        Keybinds.ResetAll();

        //both the arrow (primary) and its zxcv twin (secondary) resolve to the same direction command.
        Assert.Equal(expected, Keybinds.Resolve(WinKey(key), KeybindContext.WorldHud));
    }

    [Fact]
    public void WorldHud_Movement_IsExactChord_And_DisjointFromChatScroll()
    {
        Keybinds.ResetAll();

        //the old switch walked on any modifier; movement is now exact-chord, so Ctrl+C no longer walks.
        Assert.Null(Keybinds.Resolve(WinKey(Keys.C, ctrl: true), KeybindContext.WorldHud));

        //bare Up walks; Shift+Up is chat-scroll — the shared arrow key is split cleanly by Shift.
        Assert.Equal(CommandId.Move_Up, Keybinds.Resolve(WinKey(Keys.Up), KeybindContext.WorldHud));
        Assert.Equal(CommandId.World_ChatScrollUp, Keybinds.Resolve(WinKey(Keys.Up, shift: true), KeybindContext.WorldHud));
    }

    [Fact]
    public void SetChord_EditsOneSlot_PreservesTheOther()
    {
        Keybinds.ResetAll();

        var original = Keybinds.Defaults[CommandId.Move_Up].Binding; // Up (primary) / C (secondary)

        //rebind only the primary; the secondary (C) must survive.
        var newPrimary = new KeyChord(Keys.W);
        Keybinds.SetChord(CommandId.Move_Up, ChordSlot.Primary, newPrimary);

        var after = Keybinds.Effective(CommandId.Move_Up);
        Assert.Equal(newPrimary, after.Primary);
        Assert.Equal(original.Secondary, after.Secondary);

        //now rebind only the secondary; the just-set primary (W) must survive.
        var newSecondary = new KeyChord(Keys.K);
        Keybinds.SetChord(CommandId.Move_Up, ChordSlot.Secondary, newSecondary);

        after = Keybinds.Effective(CommandId.Move_Up);
        Assert.Equal(newPrimary, after.Primary);
        Assert.Equal(newSecondary, after.Secondary);

        Keybinds.ResetAll();
    }

    [Fact]
    public void SetChord_FirstEdit_SeedsFromDefault_NotEmpty()
    {
        Keybinds.ResetAll();

        //no override exists yet; setting only the secondary must seed the primary from the default, not blank it.
        var newSecondary = new KeyChord(Keys.N);
        Keybinds.SetChord(CommandId.Move_Left, ChordSlot.Secondary, newSecondary);

        var after = Keybinds.Effective(CommandId.Move_Left);
        Assert.Equal(Keybinds.Defaults[CommandId.Move_Left].Binding.Primary, after.Primary);
        Assert.Equal(newSecondary, after.Secondary);

        Keybinds.ResetAll();
    }

    [Fact]
    public void SupportsSecondary_TrueForMovement_FalseForSingleChordHotkeys()
    {
        Assert.True(Keybinds.SupportsSecondary(CommandId.Move_Up));
        Assert.False(Keybinds.SupportsSecondary(CommandId.World_Refresh));
    }

    [Theory]
    [InlineData(Keys.D1)]
    [InlineData(Keys.D0)]
    [InlineData(Keys.OemMinus)]
    [InlineData(Keys.OemPlus)]
    public void UsesContestedNumberRow_FlagsNumberRowInWorldHud(Keys key)
    {
        //number-row keys are scanned by the slot/emote handlers before the movement/chat-scroll resolver, so a
        //rebind onto one is flagged (soft warning, not a hard reserve). Modifiers don't matter — the slot
        //handler of the classic HUDs has no modifier guard.
        Assert.True(Keybinds.UsesContestedNumberRow(KeybindContext.WorldHud, new KeyChord(key)));
        Assert.True(Keybinds.UsesContestedNumberRow(KeybindContext.WorldHud, new KeyChord(key, ChordMods.Shift)));

        //non-number keys and non-WorldHud contexts are never contested.
        Assert.False(Keybinds.UsesContestedNumberRow(KeybindContext.WorldHud, new KeyChord(Keys.Up)));
        Assert.False(Keybinds.UsesContestedNumberRow(KeybindContext.TextEditing, new KeyChord(key)));
    }

    [Fact]
    public void WorldHud_TabKeys_ResolveBaseAndAltPanel()
    {
        Keybinds.ResetAll();

        //the HUD tab keys (A/S/D/F/G/H) used to be swallowed by a literal switch and were unbindable; they are
        //now resolver-driven: bare letter -> the tab, Shift+letter -> the tab's alternate panel.
        Assert.Equal(CommandId.World_TabInventory, Keybinds.Resolve(WinKey(Keys.A), WorldCtx));
        Assert.Equal(CommandId.World_TabInventoryExpand, Keybinds.Resolve(WinKey(Keys.A, shift: true), WorldCtx));
        Assert.Equal(CommandId.World_TabSkills, Keybinds.Resolve(WinKey(Keys.S), WorldCtx));
        Assert.Equal(CommandId.World_TabSkillsAlt, Keybinds.Resolve(WinKey(Keys.S, shift: true), WorldCtx));
        Assert.Equal(CommandId.World_TabSpells, Keybinds.Resolve(WinKey(Keys.D), WorldCtx));
        Assert.Equal(CommandId.World_TabSpellsAlt, Keybinds.Resolve(WinKey(Keys.D, shift: true), WorldCtx));
        Assert.Equal(CommandId.World_TabChat, Keybinds.Resolve(WinKey(Keys.F), WorldCtx));
        Assert.Equal(CommandId.World_TabChatHistory, Keybinds.Resolve(WinKey(Keys.F, shift: true), WorldCtx));
        Assert.Equal(CommandId.World_TabStats, Keybinds.Resolve(WinKey(Keys.G), WorldCtx));
        Assert.Equal(CommandId.World_TabStatsExtended, Keybinds.Resolve(WinKey(Keys.G, shift: true), WorldCtx));
        Assert.Equal(CommandId.World_TabTools, Keybinds.Resolve(WinKey(Keys.H), WorldCtx));

        //Tools has no alternate panel, so Shift+H is unbound (not a dead literal reservation any more).
        Assert.Null(Keybinds.Resolve(WinKey(Keys.H, shift: true), WorldCtx));
    }

    [Fact]
    public void WorldHud_AltEnter_IsCycleWindow_BareEnter_IsChatFocus()
    {
        Keybinds.ResetAll();

        //the two Enter chords are disambiguated purely by Alt — the live handler checks Alt+Enter first.
        Assert.Equal(CommandId.World_CycleWindowSize, Keybinds.Resolve(WinKey(Keys.Enter, alt: true), KeybindContext.WorldHud));
        Assert.Equal(CommandId.World_ChatFocus, Keybinds.Resolve(WinKey(Keys.Enter), KeybindContext.WorldHud));
    }

    [Fact]
    public void WorldHud_Shout_IsShiftOne_NotBareOne()
    {
        Keybinds.ResetAll();

        //shout is Shift+1; bare 1 is a slot hotkey handled literally (never entered the resolver catalog).
        Assert.Equal(CommandId.World_Shout, Keybinds.Resolve(WinKey(Keys.D1, shift: true), KeybindContext.WorldHud));
        Assert.Null(Keybinds.Resolve(WinKey(Keys.D1), KeybindContext.WorldHud));
    }

    [Fact]
    public void WorldHud_PlainHotkey_RequiresExactModifiers()
    {
        Keybinds.ResetAll();

        //the migration tightens each plain hotkey to its exact modifier set: Ctrl+F5 (or Shift+F5) no longer
        //resolves to Refresh, where the old bare e.Key check would have fired regardless of held modifiers.
        Assert.Null(Keybinds.Resolve(WinKey(Keys.F5, ctrl: true), KeybindContext.WorldHud));
        Assert.Null(Keybinds.Resolve(WinKey(Keys.F5, shift: true), KeybindContext.WorldHud));
    }

    [Fact]
    public void FindConflicts_ReportsSameContextCollisions_ExcludingSelf()
    {
        Keybinds.ResetAll();

        //binding F1 (currently Help) to Refresh collides with World_HelpMerchant.
        var conflicts = Keybinds.FindConflicts(CommandId.World_Refresh, new KeyChord(Keys.F1), WorldCtx);
        Assert.Contains(CommandId.World_HelpMerchant, conflicts);

        //a command never conflicts with its own current chord (excluding filters it out).
        Assert.Empty(Keybinds.FindConflicts(CommandId.World_Refresh, new KeyChord(Keys.F5), WorldCtx));

        //a genuinely-unbound key collides with nothing.
        Assert.Empty(Keybinds.FindConflicts(CommandId.World_Refresh, new KeyChord(Keys.F12), WorldCtx));
    }

    [Fact]
    public void FindConflicts_HonorsWindowsMetaCtrlOverlap()
    {
        Keybinds.ResetAll();

        //on Windows a literal-Ctrl chord and a Meta chord on the same key fire on the same physical press, so
        //assigning Ctrl+C somewhere in the editor context conflicts with Editor_Copy (Meta+C).
        var conflicts = Keybinds.FindConflicts(CommandId.Editor_Cut, new KeyChord(Keys.C, ChordMods.Ctrl), KeybindContext.TextEditing);

        if (OperatingSystem.IsMacOS())
            Assert.DoesNotContain(CommandId.Editor_Copy, conflicts);
        else
            Assert.Contains(CommandId.Editor_Copy, conflicts);
    }

    private const KeybindContext WorldCtx = KeybindContext.WorldHud;

    [Fact]
    public void ChordFromEvent_NormalisesPrimaryModifier_AndIgnoresBareModifiers()
    {
        //Windows: Ctrl press carries both bits → records the portable Meta (Ctrl+Shift+Z = redo's primary).
        Assert.Equal(new KeyChord(Keys.Z, ChordMods.Meta | ChordMods.Shift), Keybinds.ChordFromEvent(WinKey(Keys.Z, ctrl: true, shift: true), KeyMatch.Position));
        Assert.Equal(new KeyChord(Keys.F5), Keybinds.ChordFromEvent(WinKey(Keys.F5), KeyMatch.Position));

        //macOS: Cmd → Meta; physical Ctrl (no Meta) → literal Ctrl.
        Assert.Equal(new KeyChord(Keys.C, ChordMods.Meta), Keybinds.ChordFromEvent(MacKey(Keys.C, cmd: true), KeyMatch.Position));
        Assert.Equal(new KeyChord(Keys.A, ChordMods.Ctrl), Keybinds.ChordFromEvent(MacKey(Keys.A, ctrl: true), KeyMatch.Position));

        //bare modifier presses produce no chord — the capture widget keeps waiting.
        Assert.Null(Keybinds.ChordFromEvent(new KeyDownEvent { Key = Keys.LeftControl }, KeyMatch.Position));
        Assert.Null(Keybinds.ChordFromEvent(new KeyDownEvent { Key = Keys.RightShift }, KeyMatch.Position));
        Assert.Null(Keybinds.ChordFromEvent(new KeyDownEvent { Key = Keys.None }, KeyMatch.Position));
    }

    [Fact]
    public void EveryCommand_HasADefault()
    {
        foreach (CommandId id in Enum.GetValues<CommandId>())
            Assert.True(Keybinds.Defaults.ContainsKey(id), $"{id} has no default binding");
    }

    [Fact]
    public void NoTwoDefaults_CollideWithinAContext()
    {
        Keybinds.ResetAll();

        //every default chord (primary and secondary) must resolve back to its own command. If two same-context
        //commands shared a chord, one would shadow the other and this fails — guards the B3 catalog expansion.
        //an unbound default (focused chat, BRIG-216) has no chord to resolve
        foreach (var (id, def) in Keybinds.Defaults.Where(entry => entry.Value.Binding.Primary.Key != Keys.None))
        {
            Assert.Equal(id, Keybinds.Resolve(WinEventFor(def.Binding.Primary), def.Context));

            if (def.Binding.Secondary is { } secondary)
                Assert.Equal(id, Keybinds.Resolve(WinEventFor(secondary), def.Context));
        }
    }

    [Fact]
    public void NoTwoDefaults_CollideWithinAContext_UnderMacOverlay()
    {
        //same invariant as above but against the OS-merged mac table (the Cmd+Left/Right line-nav secondaries):
        //every effective-default chord must still resolve back to its own command, and none must collide.
        WithMacDefaults(() =>
        {
            foreach (var (id, def) in Keybinds.Defaults.Where(entry => entry.Value.Binding.Primary.Key != Keys.None))
            {
                var binding = Keybinds.EffectiveDefault(id);
                Assert.Equal(id, Keybinds.Resolve(MacEventFor(binding.Primary), def.Context));

                if (binding.Secondary is { } secondary)
                    Assert.Equal(id, Keybinds.Resolve(MacEventFor(secondary), def.Context));
            }
        });
    }

    //builds the Windows-style event a chord would produce (Ctrl and Meta share the physical key, so a Meta
    //or literal-Ctrl chord sets both bits).
    private static KeyDownEvent WinEventFor(KeyChord chord)
    {
        var mods = KeyModifiers.None;

        if (chord.HasMeta || chord.HasCtrl)
            mods |= KeyModifiers.Ctrl | KeyModifiers.Meta;

        if (chord.HasShift)
            mods |= KeyModifiers.Shift;

        if (chord.HasAlt)
            mods |= KeyModifiers.Alt;

        return new KeyDownEvent { Key = chord.Key, Modifiers = mods };
    }

    //builds the macOS-style event a chord would produce: Cmd (Meta) and physical Ctrl are distinct keys.
    private static KeyDownEvent MacEventFor(KeyChord chord)
    {
        var mods = KeyModifiers.None;

        if (chord.HasMeta)
            mods |= KeyModifiers.Meta;

        if (chord.HasCtrl)
            mods |= KeyModifiers.Ctrl;

        if (chord.HasShift)
            mods |= KeyModifiers.Shift;

        if (chord.HasAlt)
            mods |= KeyModifiers.Alt;

        return new KeyDownEvent { Key = chord.Key, Modifiers = mods };
    }

    //BRIG-215: a HUD button's tooltip names the key of its command under its text, as a window button does, read at each
    //show, so a rebinding shows at once; an unbound command names no key
    [Fact]
    public void AButtonTooltipNamesTheKeyOfItsCommand()
    {
        Keybinds.ResetAll();
        var lines = Brigid.Controls.World.Hud.Main.HudTooltip.WithKey(() => "Hide chat", CommandId.World_TabChat);

        Assert.Equal(["Hide chat", "Key: F"], lines().Select(line => line.Text));

        Keybinds.SetBinding(CommandId.World_TabChat, new KeyChord(Keys.K));
        Assert.Equal(["Hide chat", "Key: K"], lines().Select(line => line.Text));

        Keybinds.SetBinding(CommandId.World_TabChat, new KeyChord(Keys.None));
        Assert.Equal(["Hide chat"], lines().Select(line => line.Text));

        Keybinds.ResetAll();
    }
}
