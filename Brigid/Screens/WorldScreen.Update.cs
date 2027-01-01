#region
using Brigid.Collections;
using Brigid.Controls.Components;
using Brigid.Controls.World.Popups.Dialog;
using Brigid.Models;
using Brigid.Networking.Definitions;
using Brigid.Systems;
using Brigid.ViewModel;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Screens;

public sealed partial class WorldScreen
{
    /// <summary>
    ///     What Update does with a connection event. A close that came before the game loop handled the server's Redirect
    ///     does nothing: the redirect is under way, and its own result (Login, World, or a connect that fails) decides. A
    ///     close while packets of the connection still wait is decided after the next drain, because a server can send a
    ///     Redirect and close between the drain and this update. A close in the grace time is the logout (Exit to Menu goes
    ///     to the login screen, and Exit Game closes the client). Any other close is a lost connection.
    /// </summary>
    internal static ConnectionOutcome ConnectionOutcomeFor(
        ConnectionEvent connectionEvent,
        bool redirectInProgress,
        bool awaitingLogout,
        bool packetsWait)
        => connectionEvent switch
        {
            ConnectionEvent.LoggedOut => ConnectionOutcome.EndLogout,
            ConnectionEvent.Closed when redirectInProgress => ConnectionOutcome.None,
            ConnectionEvent.Closed when packetsWait => ConnectionOutcome.DecideNextFrame,
            ConnectionEvent.Closed when awaitingLogout => ConnectionOutcome.EndLogout,
            ConnectionEvent.Closed => ConnectionOutcome.ConnectionLost,
            _ => ConnectionOutcome.None
        };

    /// <summary>
    ///     Takes the connection event that waits in <paramref name="pendingEvent" /> and decides it
    ///     (<see cref="ConnectionOutcomeFor" />). A close that is decided after the next drain goes back for the next frame,
    ///     unless the network thread recorded another event since then (a logout).
    /// </summary>
    internal static ConnectionOutcome TakeConnectionOutcome(ref int pendingEvent, bool redirectInProgress, bool awaitingLogout, bool packetsWait)
    {
        var connectionEvent = (ConnectionEvent)Interlocked.Exchange(ref pendingEvent, (int)ConnectionEvent.None);
        var outcome = ConnectionOutcomeFor(connectionEvent, redirectInProgress, awaitingLogout, packetsWait);

        if (outcome == ConnectionOutcome.DecideNextFrame)
            Interlocked.CompareExchange(ref pendingEvent, (int)ConnectionEvent.Closed, (int)ConnectionEvent.None);

        return outcome;
    }

    /// <summary>
    ///     True when the exit grace time waits this frame: while a redirect connects, and while a close waits for the
    ///     packets before it, which can hold the logout Redirect. A grace time that ended then cleared the exit confirm, and
    ///     the logout went back to the world.
    /// </summary>
    internal static bool ExitGraceWaits(bool redirectInProgress, ConnectionOutcome outcome)
        => redirectInProgress || (outcome == ConnectionOutcome.DecideNextFrame);

    private readonly StackLayers StackLayers = new();

    /// <summary>
    ///     Shows the notice of an NPC pick with no answer where the dialogue shows now, which can be another layout than that
    ///     of the pick: a toast on New, and over the options in the retail dialogue.
    /// </summary>
    internal static void ShowTimeoutNotice(string notice, DialogueWindowControl window, RetailDialogueControl retail, Action<Toast> showToast)
    {
        if (window.Visible)
            showToast(new Toast(notice));
        else if (retail.Visible)
            retail.ShowNotice(notice);
    }

    public void Update(GameTime gameTime)
    {
        var outcome = TakeConnectionOutcome(ref PendingConnectionEvent, RedirectInProgress, ExitFlow.IsAwaitingLogout, Game.Connection.Client.HasQueuedPackets);

        switch (outcome)
        {
            case ConnectionOutcome.EndLogout:
                EndLogout();

                return;

            //a world transfer that cannot connect also ends here, so its loading bar goes
            case ConnectionOutcome.ConnectionLost:
                MapLoading.Hide();
                DisconnectPopup.Show("Connection lost.");

                break;
        }

        var elapsedMs = (float)gameTime.ElapsedGameTime.TotalMilliseconds;
        var inWorld = Game.Connection.State == ConnectionState.World;

        ReportWindow.TakeResult();
        ThemeInstall.Update();

        //a reply of the dialogue that the server did not answer stops waiting after its time (BRIG-201), and a
        //close that waited for it goes; out of the world the closes that wait do not go. The timeout of a pick
        //that retail can answer with nothing gets a notice; a retail layout has no toasts, so its dialogue shows it
        if (NpcSteps.Tick(elapsedMs, inWorld) && Dialogue.TimeoutNotice is { } notice)
            ShowTimeoutNotice(notice, DialogueWindow, RetailDialogue, ShowToast);

        if (!inWorld)
            LeaveWorldServer();

        //a mail or a report that the player starts while the time runs would be lost too
        if (ExitFlow.IsConfirming && HoldsUnsentText(MailWindow, ReportWindow))
            ExitFlow.WaitForOk();

        //the confirmation confirms by itself when its time ends. After the confirm, a logout goes through
        //HandleStateChanged; when the grace time ends with no logout, Exit to Menu leaves the player in the world, and
        //Exit Game closes the client
        switch (ExitFlow.Tick(elapsedMs / 1000f, ExitGraceWaits(RedirectInProgress, outcome)))
        {
            case ExitStep.Confirm:
                ConfirmExit();

                break;

            //the server ignored the confirm: forget it, so that the next world transfer stays in the world (BRIG-169)
            case ExitStep.ExitIgnored:
                Game.Connection.ClearExitConfirm();

                break;

            case ExitStep.CloseClient:
                Game.Exit();

                return;
        }

        //the text changes with the whole seconds left, and when a send of a mail or a report ends
        if (ExitFlow.IsConfirming && (ExitConfirmation != ShownExit))
            ShowExitConfirmation();

        //the time limits of the Vault: a refresh that a silent bank does not answer lets the next send go, here and not at
        //the next click, so the sends keep their order
        if (inWorld)
            SendNpcMenuStep(NpcWindows.Tick());

        //ease the transfer loading bar while it's up across the reconnect gap (cosmetic; see MapLoadingBar)
        MapLoading.Tick(elapsedMs);
        TickMapDataWatchdog(elapsedMs);

        //polled rather than driven by the transport event, which fires on the connect task: this is the
        //thread allowed to touch the control tree, and a world transfer re-establishes the transport
        //without any other signal reaching the HUD.
        var secure = Game.Connection.Client.Negotiated is not null;

        if (secure != TransportSecure)
        {
            TransportSecure = secure;
            MainHud.SetTransportSecure(secure);

            //a world transfer re-establishes the transport under a new connection; a panel left open
            //would otherwise keep describing the hop that has already gone.
            if (ServerInfo.Visible)
                RefreshServerInfo();
        }

        //global tile animation tick — 100ms resolution (matches tile animation table format)
        AnimationTick = (int)(gameTime.TotalGameTime.TotalMilliseconds / 100);
        MapRenderer.UpdatePaletteCycling(AnimationTick);

        //advance entity animations and active effects
        var smoothScroll = ClientSettings.ScrollLevel > 0;
        var player = WorldState.GetPlayerEntity();

        //animation advancement doesn't depend on sort order — iterate unordered to avoid a stale sort
        //(SortDepth is position-derived; movement later in Update would invalidate any sort taken here).
        foreach (var entity in WorldState.GetEntities())
        {
            //update water tile state before animation so swimming idle tick advances
            UpdateEntityWaterState(entity);

            //all entities step discretely by default. player gets smooth lerp only if setting enabled.
            var isSmooth = (entity == player) && smoothScroll;

            if (entity == player)
                StepPace.Advance(entity, elapsedMs, isSmooth);
            else
                AnimationSystem.Advance(entity, elapsedMs, isSmooth);

            //update the optional standing animation cycle of a creature sprite, including an aisling in monster form.
            //a swimmer draws the swim sprite, whose idle keeps the default interval.
            if (entity.IsRenderedAsCreatureSprite && !entity.IsOnSwimmingTile)
            {
                var animInfo = Game.CreatureRenderer.GetAnimInfo(entity.SpriteId);

                if (animInfo.HasValue)
                {
                    var info = animInfo.Value;
                    AnimationSystem.UpdateCreatureIdleCycle(entity, in info);
                }
            }

            //tick emote overlay timer and cycle animated emote frames
            if (entity.ActiveEmoteFrame >= 0)
            {
                entity.EmoteElapsedMs += elapsedMs;
                entity.EmoteRemainingMs -= elapsedMs;

                if (entity.EmoteRemainingMs <= 0)
                {
                    entity.ActiveEmoteFrame = -1;
                    entity.EmoteFrameCount = 0;
                } else if (entity.EmoteFrameCount > 1)
                {
                    var frameDuration = entity.EmoteDurationMs / entity.EmoteFrameCount;
                    var frameIndex = (int)(entity.EmoteElapsedMs / frameDuration) % entity.EmoteFrameCount;
                    entity.ActiveEmoteFrame = entity.EmoteStartFrame + frameIndex;
                }
            }

            if (entity.HitTintExpiryMs > 0)
                entity.HitTintExpiryMs = Math.Max(0, entity.HitTintExpiryMs - elapsedMs);
        }

        WorldState.UpdateEffects(elapsedMs);
        AdvanceProjectiles(elapsedMs);

        //group highlight auto-expire (1000ms flash)
        if (GroupHighlightedIds.Count > 0)
        {
            GroupHighlightTimer -= elapsedMs;

            if (GroupHighlightTimer <= 0)
            {
                GroupHighlightedIds.Clear();
                Game.AislingRenderer.ClearGroupTintCache();
                Game.CreatureRenderer.ClearTintCaches();
            }
        }

        //camera follows player's visual position (tile + walk interpolation offset)
        FollowPlayerCamera();

        //viewport-layer updates — must always run regardless of which ui panel has input focus
        //so that the world keeps animating visually behind open windows.
        if (MapFile is not null)
            Overlays.Update(
                Camera,
                MapFile.Height,
                Game.CreatureRenderer,
                gameTime);

        //gather light sources for this frame and feed them to consumers
        Lighting.Gather(MapFile, CurrentMapFlags, Camera);

        if (DarknessRenderer.IsActive)
            DarknessRenderer.Update(Camera, MainHud.ViewportBounds, Lighting.Sources);

        WeatherRenderer.Update(gameTime, MainHud.ViewportBounds);

        HideBlockedItemTooltips();

        //── track which entity the mouse is hovering over ──
        var hoverEntity = GetEntityAtScreen(InputBuffer.MouseX, InputBuffer.MouseY);

        //an item or gold drag of an inventory: a drop on the player goes to the ground
        var isItemDrag = InputDispatcher.Instance?.ActiveDragPayload is ItemDragPayload or GoldDragPayload;

        var newHoveredId = hoverEntity?.Type is ClientEntityType.Aisling or ClientEntityType.Creature
                           && !hoverEntity.IsHidden
                           && !(isItemDrag && (hoverEntity.Id == Game.Connection.AislingId))
            ? hoverEntity.Id
            : (uint?)null;

        Game.UseHandCursor = newHoveredId.HasValue;

        //tick casting timer (chant lines are sent on a 1-second interval)
        CastingSystem.Update(elapsedMs, Game.Connection);

        //spacebar assail is handled in OnRootKeyDown — the dispatcher delivers both the
        //initial press and os key-repeat keydowns through the event pipeline, so dialogs
        //that consume spacebar (via e.Handled = true) naturally block it.

        Game.Dispatcher.ProcessInput(Root!, gameTime);

        //the input can leave the world (OK on "Connection lost"): the unload reset the state that the rest of the update reads
        if (Game.Screens.ActiveScreen != this)
            return;

        //execute the queued walk after the walk animation: a turn at once, a step when the player can step again.
        //it comes after the input of the frame, because a key or a click is newer than the queued step and the route
        var movementHandled = false;

        if (player is not null)
            switch (StepPace.TakeQueued(player, Pathfinding.HasPath || Pathfinding.HasTarget, out var queuedDir))
            {
                case StepKeyAction.Turn:
                    Face(player, queuedDir);
                    movementHandled = true;

                    break;
                case StepKeyAction.Walk:
                    PredictAndWalk(player, queuedDir);
                    movementHandled = true;

                    break;
            }

        Pathfinding.Tick(elapsedMs);

        if (!movementHandled && player is { IsAtRest: true })
        {
            var target = Pathfinding.TargetEntityId is { } targetId ? WorldState.GetEntity(targetId) : null;
            PathWalker.AtRest(Pathfinding, PathWorld, target is null ? null : (target.TileX, target.TileY));
        }

        //all movement has been processed at this point — sort once and publish the frame state.
        PopulateFrameState(newHoveredId);

        //the packets and the input of the frame opened and closed their windows
        StackLayers.Place(Game.Dispatcher.Stack, Root!);
        Root!.Update(gameTime);
    }

    /// <summary>
    ///     Publishes derived per-frame state (sort order, hover, tile under cursor) to <see cref="WorldState.CurrentFrame" /> after
    ///     all movement has been processed for the frame. Called once at the end of Update; Draw and overlay systems read
    ///     from <c>WorldState.Frame</c> rather than recomputing.
    /// </summary>
    private void PopulateFrameState(uint? newHoveredId)
    {
        //capture prev before Clear wipes it so the dirty-check still has last frame's value.
        var prevHoveredId = WorldState.CurrentFrame.HoveredEntityId;
        WorldState.CurrentFrame.Reset();

        if (newHoveredId != prevHoveredId)
        {
            Game.AislingRenderer.ClearTintedCache();
            Game.CreatureRenderer.ClearTintCaches();
        }

        //GetSortedEntities is self-caching via dirty flag, so this call is free when the sort is still valid.
        WorldState.CurrentFrame.SortedEntities = WorldState.GetSortedEntities();
        WorldState.CurrentFrame.HoveredEntityId = newHoveredId;
        WorldState.CurrentFrame.ShowTintHighlight = CastingSystem.IsTargeting || Game.Dispatcher.IsDragging;
        WorldState.CurrentFrame.UseDragCursor = Game.Dispatcher.IsDragging;

        var worldViewport = MainHud.ViewportBounds;

        WorldState.CurrentFrame.HoveredGroupBoxId = Overlays
                                             .GetGroupBoxAtScreen(
                                                 InputBuffer.MouseX - worldViewport.X,
                                                 InputBuffer.MouseY - worldViewport.Y)
                                             ?.EntityId;

        //mirror DrawTileCursor bounds-check logic exactly: viewport rect, then ScreenToTile, then map bounds.
        //HoveredTile is already null from Clear() — we only assign when all checks pass.
        if (MapFile is null
            || (InputBuffer.MouseX < worldViewport.X)
            || (InputBuffer.MouseX >= (worldViewport.X + worldViewport.Width))
            || (InputBuffer.MouseY < worldViewport.Y)
            || (InputBuffer.MouseY >= (worldViewport.Y + worldViewport.Height)))
            return;

        (var tileX, var tileY) = ScreenToTile(InputBuffer.MouseX, InputBuffer.MouseY);

        if ((tileX < 0) || (tileX >= MapFile.Width) || (tileY < 0) || (tileY >= MapFile.Height))
            return;

        WorldState.CurrentFrame.HoveredTile = new Point(tileX, tileY);
    }

    #region Projectile Advancement
    private void AdvanceProjectiles(float elapsedMs)
    {
        if (MapFile is null)
            return;

        for (var i = WorldState.ActiveProjectiles.Count - 1; i >= 0; i--)
        {
            var proj = WorldState.ActiveProjectiles[i];
            proj.ElapsedMs += elapsedMs;

            //defensive: a malformed projectile spec (StepDelayMs <= 0 or Step <= 0) would never
            //drain ElapsedMs or never reach the target, freezing the game thread inside this loop.
            if (proj.StepDelayMs <= 0f || proj.Step <= 0)
            {
                proj.IsComplete = true;
                WorldState.ActiveProjectiles.RemoveAt(i);

                continue;
            }

            //iteration cap defends against pathological cases where the projectile genuinely
            //can't catch a moving target within one frame's worth of elapsed time.
            const int MAX_STEPS_PER_FRAME = 64;
            var steps = 0;

            while ((proj.ElapsedMs >= proj.StepDelayMs) && !proj.IsComplete && (steps < MAX_STEPS_PER_FRAME))
            {
                proj.ElapsedMs -= proj.StepDelayMs;
                AdvanceProjectileStep(proj);
                steps++;
            }

            if (proj.IsComplete)
                WorldState.ActiveProjectiles.RemoveAt(i);
        }
    }

    private const float HIT_TINT_FLASH_MS = 100f;

    private void AdvanceProjectileStep(Projectile proj)
    {
        var targetEntity = WorldState.GetEntity(proj.TargetEntityId);

        if (targetEntity is not null)
        {
            var targetWorld = Camera.TileToWorld(targetEntity.TileX, targetEntity.TileY, MapFile!.Height);
            proj.LastKnownTargetX = targetWorld.X + DaLibConstants.HALF_TILE_WIDTH;
            proj.LastKnownTargetY = targetWorld.Y + DaLibConstants.HALF_TILE_HEIGHT;
        }

        var dx = proj.LastKnownTargetX - proj.CurrentX;
        var dy = proj.LastKnownTargetY - proj.CurrentY;
        var distSq = dx * dx + dy * dy;
        var stepSq = (float)proj.Step * proj.Step;

        if (distSq <= stepSq)
        {
            proj.IsComplete = true;

            targetEntity?.HitTintExpiryMs = HIT_TINT_FLASH_MS;

            return;
        }

        var remainingDistance = MathF.Sqrt(distSq);
        var unitX = dx / remainingDistance;
        var unitY = dy / remainingDistance;

        proj.CurrentX += unitX * proj.Step;
        proj.CurrentY += unitY * proj.Step;
        proj.DistanceTraveled += proj.Step;

        if (proj is { ArcRatioV: not null, ArcRatioH: not null, InitialDistance: > 0 })
        {
            var progress = Math.Clamp(proj.DistanceTraveled / proj.InitialDistance, 0f, 1f);
            var arcHeight = proj.InitialDistance * proj.ArcRatioV.Value / proj.ArcRatioH.Value / 2f;
            var arcOffset = MathF.Sin(MathF.PI * progress) * arcHeight;

            //perpendicular to heading (rotate 90°)
            proj.ArcOffsetX = -unitY * arcOffset;
            proj.ArcOffsetY = unitX * arcOffset;
        }

        if (targetEntity is not null)
        {
            var projTile = Camera.WorldToTile(proj.CurrentX, proj.CurrentY, MapFile!.Height);

            proj.Direction = GetProjectileDirection(
                targetEntity.TileX - projTile.X,
                targetEntity.TileY - projTile.Y);
        }

        if (proj.FramesPerDirection > 1)
            proj.CurrentFrameCycle = (proj.CurrentFrameCycle + 1) % proj.FramesPerDirection;
    }
    #endregion

}