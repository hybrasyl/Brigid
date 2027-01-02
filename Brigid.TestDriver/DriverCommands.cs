#region
using System.Text.Json.Nodes;
using Brigid.Controls.Components;
using Brigid.Collections;
using Brigid.Controls.Generic;
using Brigid.Controls.LobbyLogin;
using Brigid.Controls.World.Hud.Main;
using Brigid.Data;
using Brigid.Definitions;
using Brigid.DevModules;
using Brigid.Screens;
using Brigid.ViewModel;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.TestDriver;

/// <summary>An error that the driver sends back to the test as the reply to a command.</summary>
internal sealed class DriverException(string message) : Exception(message);

/// <summary>
///     The commands of the test driver (BRIG-184). Each command runs on the game thread as a sequence of steps: a step
///     that yields null waits for the next update, and the step that yields a <see cref="JsonObject" /> ends the command
///     with that result. Input commands spread over updates as a player's input does: a click hovers in one update,
///     presses in the next and releases in the one after, so hover, capture and click run as for a person.
/// </summary>
internal static class DriverCommands
{
    //a screenshot that does not appear in this many updates fails
    private const int SCREENSHOT_UPDATES = 600;

    //a stall whose step does not come in this many updates fails
    private const int STALL_UPDATES = 600;

    internal static IEnumerator<JsonObject?> Start(JsonObject request, DriverContext context)
    {
        var command = request["cmd"]?.GetValue<string>() ?? throw new DriverException("the request has no \"cmd\"");

        return command switch
        {
            "ping"       => Result(new JsonObject()),
            "state"      => Result(State(context)),
            "paths"      => Result(Paths()),
            "player"     => Result(Player()),
            "tile"       => Tile(context, RequiredInt(request, "x"), RequiredInt(request, "y")),
            "orangebar"  => Result(OrangeBar()),
            "chat"       => Result(ChatLog()),
            "find"       => Result(Find(context, RequiredString(request, "path"))),
            "alerts"     => Result(Alerts(context)),
            "click"      => Click(request, context),
            "hover"      => Hover(request, context),
            "key"        => Key(request, context),
            "text"       => Text(RequiredString(request, "text"), context),
            "screenshot" => Screenshot(context),
            "stall"      => Stall(RequiredInt(request, "walkMs"), RequiredInt(request, "ms")),
            "drop"       => Drop(RequiredString(request, "path"), context),
            "quit"       => Quit(context),
            _            => throw new DriverException($"unknown command \"{command}\"")
        };
    }

    private static IEnumerator<JsonObject?> Result(JsonObject result)
    {
        yield return result;
    }

    //drops a file on the window: SDL gives a drop only from the desktop, so the driver starts where the window event ends
    private static IEnumerator<JsonObject?> Drop(string path, DriverContext context)
    {
        context.Host.Game.DropFiles([path]);

        yield return new JsonObject();
    }

    //the screen and the connection; in the world, also the map, the player's name and the player's tile
    private static JsonObject State(DriverContext context)
    {
        var screen = context.Host.Screens.ActiveScreen;
        var state = new JsonObject
        {
            ["screen"] = screen?.GetType().Name,
            ["connection"] = context.Host.Connection.State.ToString()
        };

        if (screen is WorldScreen world)
        {
            var (id, loaded) = world.MapState;
            state["mapId"] = id;
            state["mapLoaded"] = loaded;
            state["playerName"] = WorldState.PlayerName;

            if (WorldState.GetPlayerEntity() is { } player)
            {
                state["playerX"] = player.TileX;
                state["playerY"] = player.TileY;
                state["playerDirection"] = player.Direction.ToString();
            }
        }

        return state;
    }

    //what the server gave the player: the stats, the gold, the inventory, the equipment and the books (BRIG-248)
    private static JsonObject Player()
    {
        var attributes = WorldState.Attributes;
        var inventory = new JsonArray();
        var skills = new JsonArray();
        var spells = new JsonArray();
        var equipment = new JsonObject();

        for (byte slot = 1; slot <= Inventory.MAX_SLOTS; slot++)
            if (WorldState.Inventory.GetSlot(slot) is { IsOccupied: true } item)
                inventory.Add(new JsonObject { ["slot"] = slot, ["name"] = item.Name, ["count"] = item.Count });

        for (byte slot = 1; slot <= SkillBook.MAX_SLOTS; slot++)
            if (WorldState.SkillBook.GetSlot(slot) is { IsOccupied: true } skill)
                skills.Add(Ability(slot, skill.AbilityName, WorldState.SkillBook.GetCooldownRemainingMs(slot)));

        for (byte slot = 1; slot <= SpellBook.MAX_SLOTS; slot++)
            if (WorldState.SpellBook.GetSlot(slot) is { IsOccupied: true } spell)
                spells.Add(Ability(slot, spell.AbilityName, WorldState.SpellBook.GetCooldownRemainingMs(slot)));

        foreach (var (slot, item) in WorldState.Equipment.GetAll())
            equipment[slot.ToString()] = item.Name;

        return new JsonObject
        {
            ["level"] = attributes.Level,
            ["points"] = attributes.UnspentPoints,
            ["str"] = attributes.Str,
            ["hp"] = attributes.CurrentHp,
            ["mp"] = attributes.CurrentMp,
            ["gold"] = attributes.Gold,
            ["blind"] = attributes.Blind,
            ["inventory"] = inventory,
            ["equipment"] = equipment,
            ["skills"] = skills,
            ["spells"] = spells
        };
    }

    private static JsonObject Ability(byte slot, string? name, float cooldownMs)
        => new() { ["slot"] = slot, ["name"] = name, ["cooldownMs"] = cooldownMs };

    //the folders and files of this client, so that a test does not copy the client's path rules. The character's
    //profile text file is known from world entry
    private static JsonObject Paths()
    {
        var profileFile = DataContext.LocalPlayerSettings.TryGetFilePath("profile.txt", out var path) ? path : null;

        return new JsonObject { ["appRoot"] = AppPaths.AppRoot, ["profileFile"] = profileFile };
    }

    //the virtual point at the centre of a world tile, whether it is in the map viewport, and whether a creature or an aisling
    //stands on the tile. the camera follows a walk of the player, so the point is right only when the walk is over
    private static IEnumerator<JsonObject?> Tile(DriverContext context, int x, int y)
    {
        while (WorldState.GetPlayerEntity() is { AnimState: EntityAnimState.Walking })
            yield return null;

        if (context.Host.Screens.ActiveScreen is not WorldScreen world || world.TileToScreen(x, y) is not { } tile)
            throw new DriverException("no map is shown");

        var (point, inViewport) = tile;

        yield return new JsonObject
        {
            ["x"] = point.X,
            ["y"] = point.Y,
            ["inViewport"] = inViewport,
            ["occupied"] = WorldState.HasBlockingEntityAt(x, y, 0)
        };
    }

    //the text of the orange bar messages in this session, oldest first
    private static JsonObject OrangeBar()
        => new() { ["lines"] = new JsonArray(WorldState.Chat.Entries.Where(entry => Chat.ShowsInOrangeBar(entry.Channel)).Select(entry => (JsonNode?)JsonValue.Create(entry.Text)).ToArray()) };

    //the text of the chat log entries, oldest first
    private static JsonObject ChatLog()
        => new() { ["lines"] = new JsonArray(WorldState.Chat.Entries.Select(entry => (JsonNode?)JsonValue.Create(entry.Text)).ToArray()) };

    private static JsonObject Find(DriverContext context, string path)
    {
        if (UiLocator.Find(context.Host.Screens.ActiveScreen?.Root, path) is not { } element)
            return new JsonObject { ["found"] = false };

        return new JsonObject
        {
            ["found"] = true,
            ["path"] = UiLocator.PathOf(element),
            ["type"] = element.GetType().Name,
            ["shown"] = element.IsEffectivelyVisible,
            ["enabled"] = element.Enabled,
            ["x"] = element.ScreenX,
            ["y"] = element.ScreenY,
            ["width"] = element.Width,
            ["height"] = element.Height,
            ["text"] = element switch
            {
                UILabel label     => label.Text,
                UITextBox textBox => textBox.Text,
                TextButton button => button.Text,
                TooltipFrame tip  => string.Join('\n', tip.WrappedText),

                //the icon number, and the sixths of the time that have gone
                HudEffectSlot { Icon: { } icon } slot => $"{icon} {MathF.Round(slot.Gone * HudEffectBar.BANDS)}/{HudEffectBar.BANDS}",
                _                 => null
            }
        };
    }

    private static JsonObject Alerts(DriverContext context)
    {
        var titles = new JsonArray();

        if (context.Host.Screens.ActiveScreen?.Root?.FindChild<MainMenuControl>("mainmenu") is { } menu)
            foreach (var alert in menu.Alerts.Alerts)
                titles.Add(alert.Title);

        return new JsonObject { ["titles"] = titles };
    }

    //puts the pointer over a control, for its hover look and its tooltip
    private static IEnumerator<JsonObject?> Hover(JsonObject request, DriverContext context)
    {
        var (x, y, path) = Target(request, context);
        InputBuffer.SetPointerOverride(x, y);

        yield return null;

        yield return new JsonObject { ["x"] = x, ["y"] = y, ["path"] = path };
    }

    //with "toX" and "toY", the pointer moves there before the release: a drag. A "count" of 2 is a double click, in one
    //command, so that a slow test host does not put the clicks too far apart
    private static IEnumerator<JsonObject?> Click(JsonObject request, DriverContext context)
    {
        var (x, y, path) = Target(request, context);
        var button = (request["button"]?.GetValue<string>() ?? "left") switch
        {
            "left"  => Sdl.BUTTON_LEFT,
            "right" => Sdl.BUTTON_RIGHT,
            var other => throw new DriverException($"unknown button \"{other}\"")
        };
        var (mods, _) = Modifiers(request);
        var count = request["count"]?.GetValue<int>() ?? 1;

        //hover first, as a player's mouse arrives before it presses; InputBuffer reads the pointer at the next update
        InputBuffer.SetPointerOverride(x, y);

        yield return null;

        var before = SdlInput.SetModifiers(mods);

        try
        {
            var (windowX, windowY) = InputBuffer.ToWindowPoint(x, y);

            for (var click = 1; click < count; click++)
            {
                SdlInput.PushButton(context.WindowId, button, true, windowX, windowY);

                yield return null;

                SdlInput.PushButton(context.WindowId, button, false, windowX, windowY);

                yield return null;
            }

            SdlInput.PushButton(context.WindowId, button, true, windowX, windowY);

            yield return null;

            if (request["toX"]?.GetValue<int>() is { } toX && request["toY"]?.GetValue<int>() is { } toY)
            {
                InputBuffer.SetPointerOverride(toX, toY);

                yield return null;

                (windowX, windowY) = InputBuffer.ToWindowPoint(toX, toY);
            }

            SdlInput.PushButton(context.WindowId, button, false, windowX, windowY);
        } finally
        {
            SdlInput.RestoreModifiers(before);
        }

        yield return null;

        yield return new JsonObject { ["x"] = x, ["y"] = y, ["path"] = path };
    }

    private static IEnumerator<JsonObject?> Key(JsonObject request, DriverContext context)
    {
        var name = RequiredString(request, "key");

        if (!Enum.TryParse<Keys>(name, true, out var key) || !SdlInput.TryGetScancode(key, out var scancode))
            throw new DriverException($"unknown key \"{name}\"");

        var (mods, modifierKeys) = Modifiers(request);
        var before = SdlInput.SetModifiers(mods);

        try
        {
            //the modifiers go down first and stay down for one update, so IsKeyHeld sees them when the key arrives
            foreach (var modifier in modifierKeys)
                SdlInput.PushKey(context.WindowId, Scancode(modifier), true, mods);

            SdlInput.PushKey(context.WindowId, scancode, true, mods);

            yield return null;

            SdlInput.PushKey(context.WindowId, scancode, false, mods);

            foreach (var modifier in modifierKeys.AsEnumerable().Reverse())
                SdlInput.PushKey(context.WindowId, Scancode(modifier), false, 0);
        } finally
        {
            SdlInput.RestoreModifiers(before);
        }

        yield return null;

        yield return new JsonObject();
    }

    private static IEnumerator<JsonObject?> Text(string text, DriverContext context)
    {
        SdlInput.PushText(context.WindowId, text);

        yield return null;

        yield return new JsonObject();
    }

    //holds the game thread for a time, when the walk of the player's step has run for walkMs: a stutter, which the game then
    //catches up with a burst of updates (BRIG-239). The walk gives the time, because a request comes at any time of a step
    private static IEnumerator<JsonObject?> Stall(int walkMs, int ms)
    {
        for (var update = 0; WorldState.GetPlayerEntity() is not { AnimState: EntityAnimState.Walking } player || (player.AnimElapsedMs < walkMs); update++)
        {
            if (update == STALL_UPDATES)
                throw new DriverException($"no step of the player ran for {walkMs} ms");

            yield return null;
        }

        Thread.Sleep(ms);

        yield return new JsonObject();
    }

    //the whole window, UI included, through the client's frame capture; the F12 screenshot has no UI
    private static IEnumerator<JsonObject?> Screenshot(DriverContext context)
    {
        var path = Path.Combine(context.Host.OutputDirectory, "test-driver", $"frame-{DateTime.Now:HHmmss-fff}.png");
        bool? saved = null;
        context.Host.Game.RequestFrameCapture(path, result => saved = result);

        //the capture runs in the next draw; a minimized window can skip draws, so the wait has a limit
        for (var i = 0; (i < SCREENSHOT_UPDATES) && saved is null; i++)
            yield return null;

        if (saved != true)
            throw new DriverException(saved is null ? "the client drew no frame for the capture" : $"the frame capture could not be written to {path}");

        yield return new JsonObject { ["path"] = path };
    }

    private static IEnumerator<JsonObject?> Quit(DriverContext context)
    {
        context.ExitRequested = true;

        yield return new JsonObject();
    }

    //the centre of the control at "path", or the virtual point "x", "y"
    private static (int X, int Y, string? Path) Target(JsonObject request, DriverContext context)
    {
        if (request["path"]?.GetValue<string>() is { } path)
        {
            var element = UiLocator.Find(context.Host.Screens.ActiveScreen?.Root, path) ?? throw new DriverException($"no control \"{path}\"");

            if (!element.IsEffectivelyVisible)
                throw new DriverException($"the control \"{path}\" is not shown");

            return (element.ScreenX + element.Width / 2, element.ScreenY + element.Height / 2, UiLocator.PathOf(element));
        }

        if (request["x"]?.GetValue<int>() is { } x && request["y"]?.GetValue<int>() is { } y)
            return (x, y, null);

        throw new DriverException("the request has no \"path\" and no \"x\" and \"y\"");
    }

    //"mods": ["shift", "ctrl", "alt", "meta"]; meta is the primary modifier of the OS (Cmd on macOS, else Ctrl)
    private static (ushort Mods, Keys[] Keys) Modifiers(JsonObject request)
    {
        if (request["mods"] is not JsonArray names)
            return (0, []);

        ushort mods = 0;
        var keys = new List<Keys>();

        foreach (var name in names.Select(node => node?.GetValue<string>()))
        {
            var (bit, key) = name switch
            {
                "shift"                              => (SdlInput.KMOD_LSHIFT, Keys.LeftShift),
                "ctrl"                               => (SdlInput.KMOD_LCTRL, Keys.LeftControl),
                "alt"                                => (SdlInput.KMOD_LALT, Keys.LeftAlt),
                "meta" when OperatingSystem.IsMacOS() => (SdlInput.KMOD_LGUI, Keys.LeftWindows),
                "meta"                               => (SdlInput.KMOD_LCTRL, Keys.LeftControl),
                _                                    => throw new DriverException($"unknown modifier \"{name}\"")
            };

            mods |= bit;

            if (!keys.Contains(key))
                keys.Add(key);
        }

        return (mods, keys.ToArray());
    }

    private static int Scancode(Keys key)
        => SdlInput.TryGetScancode(key, out var scancode) ? scancode : throw new DriverException($"no scancode for {key}");

    private static int RequiredInt(JsonObject request, string name)
        => request[name]?.GetValue<int>() ?? throw new DriverException($"the request has no \"{name}\"");

    private static string RequiredString(JsonObject request, string name)
        => request[name]?.GetValue<string>() ?? throw new DriverException($"the request has no \"{name}\"");
}

/// <summary>What the commands need from the module.</summary>
internal sealed class DriverContext(IDevHost host, uint windowId)
{
    internal IDevHost Host { get; } = host;

    internal uint WindowId { get; } = windowId;

    internal bool ExitRequested { get; set; }
}
