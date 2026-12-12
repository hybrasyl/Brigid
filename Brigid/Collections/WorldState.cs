#region
using Brigid.Data;
using Brigid.Data.AssetPacks;
using Brigid.Data.Models;
using Brigid.Data.Utilities;
using Brigid.Extensions;
using Brigid.Models;
using Brigid.Networking;
using Brigid.Systems;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using Chaos.Extensions.Common;
using Chaos.Geometry;
using Chaos.Geometry.Abstractions;
using Chaos.Geometry.Abstractions.Definitions;
using DALib.Networking.Packets.Server;
#endregion

namespace Brigid.Collections;

/// <summary>
///     Tracks all visible entities in the current map and exposes all authoritative game state (inventory, skills, spells,
///     equipment, chat, etc.) via static ViewModel properties. Updated from network packets, read by WorldScreen for rendering.
/// </summary>
public static class WorldState
{
    private static readonly Dictionary<uint, WorldEntity> Entities = [];
    private static readonly List<WorldEntity> SortBuffer = [];
    private static int SortVersion;
    private static int LastSortedVersion = -1;

    //cached chant data — loaded once per login, invalidated on save
    private static List<SkillChantEntry>? CachedSkillChants;
    private static List<SpellChantEntry>? CachedSpellChants;

    //true after ReloadChants opened the chants of this character. At a relog to another character the add packets come
    //before the world screen opens the new character's folder, and a read then took the last character's chants
    private static bool ChantsReady;

    /// <summary>
    ///     The player's entity ID, assigned by the server.
    /// </summary>
    public static uint PlayerEntityId { get; set; }

    /// <summary>
    ///     The player's character name, set from the initial SelfProfile packet.
    /// </summary>
    public static string PlayerName { get; set; } = string.Empty;

    /// <summary>
    ///     Whether the player has attained master class status. Set from the SelfProfile packet's EnableMasterQuestMetaData flag.
    /// </summary>
    public static bool IsMaster { get; set; }

    /// <summary>
    ///     Active spell/effect animations currently playing in the world.
    /// </summary>
    public static List<Animation> ActiveEffects { get; } = [];

    /// <summary>
    ///     Active projectile animations currently in flight.
    /// </summary>
    public static List<Projectile> ActiveProjectiles { get; } = [];

    /// <summary>
    ///     Authoritative player attributes (stats, HP/MP, exp, etc.).
    /// </summary>
    public static PlayerAttributes Attributes { get; } = new();

    /// <summary>The player's own profile: the facts of the self profile, the portrait and the profile text (BRIG-151).</summary>
    public static SelfProfile SelfProfile { get; } = new();

    /// <summary>The activity log of the session, which the Details window shows (BRIG-151). It reads its own sources.</summary>
    public static ActivityLog Activity { get; } = new(Attributes, SelfProfile);

    /// <summary>
    ///     Authoritative bulletin board / mail state.
    /// </summary>
    public static Board Board { get; } = new();

    /// <summary>
    ///     Authoritative chat and orange bar message state.
    /// </summary>
    public static Chat Chat { get; } = new();

    /// <summary>
    ///     Active creature death dissolve animations.
    /// </summary>
    public static List<EntityRemovalAnimation> DyingEffects { get; } = [];

    /// <summary>
    ///     Authoritative equipment state.
    /// </summary>
    public static Equipment Equipment { get; } = new();

    /// <summary>
    ///     Authoritative exchange (trade) state.
    /// </summary>
    public static Exchange Exchange { get; } = new();

    /// <summary>
    ///     Derived per-frame state (sort order, hover, tile under cursor) populated only by
    ///     <see cref="Brigid.Screens.WorldScreen" />.Update; NOT authoritative game state like Inventory/Equipment.
    /// </summary>
    public static DrawState CurrentFrame { get; } = new();

    /// <summary>
    ///     Authoritative group/party membership state.
    /// </summary>
    public static GroupState Group { get; } = new();

    /// <summary>
    ///     Authoritative group invite state.
    /// </summary>
    public static GroupInvite GroupInvite { get; } = new();

    /// <summary>
    ///     Authoritative inventory state with gold tracking.
    /// </summary>
    public static Inventory Inventory { get; } = new();

    /// <summary>
    ///     Authoritative NPC dialog/menu interaction state.
    /// </summary>
    public static NpcInteraction NpcInteraction { get; } = new();

    /// <summary>
    ///     Authoritative skill book state with cooldown timers.
    /// </summary>
    public static SkillBook SkillBook { get; } = new();

    /// <summary>
    ///     Authoritative spell book state with cooldown timers.
    /// </summary>
    public static SpellBook SpellBook { get; } = new();

    /// <summary>The hotbar of the new HUD (BRIG-146). It reads the books, the inventory and the equipment, so it comes after them.</summary>
    public static Hotbar Hotbar { get; } = new(SkillBook, SpellBook, Inventory, Equipment);

    /// <summary>
    ///     Authoritative server-controlled user option toggles.
    /// </summary>
    public static UserOptions UserOptions { get; } = new();

    /// <summary>
    ///     Authoritative online players list state.
    /// </summary>
    public static WorldList WorldList { get; } = new();

    /// <summary>
    ///     Per-ability metadata for the player's class, parsed from the client's SClass meta file (the class is only
    ///     revealed by the self-profile packet, so this stays null until the first one arrives). Look an ability up by
    ///     name with <see cref="Data.Models.AbilityMetadata.TryGet" />.
    /// </summary>
    public static AbilityMetadata? AbilityMetadata { get; set; }

    /// <summary>
    ///     Adds or updates an aisling entity from a DisplayAisling packet.
    /// </summary>
    public static void AddOrUpdateAisling(DisplayUserPacket args)
    {
        if (!Entities.TryGetValue(args.Id, out var entity))
        {
            entity = new WorldEntity
            {
                Id = args.Id,
                Type = ClientEntityType.Aisling
            };

            Entities[args.Id] = entity;
        }

        SortVersion++;

        var wasCreatureSprite = entity.IsRenderedAsCreatureSprite;

        entity.Type = ClientEntityType.Aisling;
        entity.TileX = args.X;
        entity.TileY = args.Y;
        entity.Direction = (Direction)(byte)args.Direction;
        entity.Name = args.Name;
        entity.NameTagStyle = (NameTagStyle)args.NameTagStyle;
        entity.GroupBoxText = args.GroupName;

        switch (args.Appearance)
        {
            //morph mode (creature form)
            case CreatureSpriteAppearance creatureForm:
                //wire creature sprites carry the 0x4000 creature-range offset; strip it (see the creature
                //branch in AddOrUpdateVisibleEntities)
                entity.SpriteId = (ushort)(creatureForm.Sprite - 0x4000);
                entity.Appearance = null;
                entity.IsHidden = false;
                entity.IsTransparent = false;
                entity.IsDead = false;

                //sprite-form players default to a small lantern when the server hasn't sent one
                if (entity.LanternSize == LanternSize.None)
                    entity.LanternSize = LanternSize.Small;

                break;

            case EquipmentAppearance eq:
                entity.SpriteId = 0;

                //wire body byte: high nibble = body form, low nibble = pants dye (0 = undyed)
                var pantsColor = (byte)(eq.BodySprite & 0x0F);
                var bodySprite = (BodySprite)(eq.BodySprite & 0xF0);

                //a bodiless (None) body form means "draw nothing". Retail gates sight server-side: a viewer who
                //cannot see a stealthed player receives body 0x00 with no equipment (and admin \hide is likewise the
                //None form). Do NOT also require the wire Hide flag — retail clears it in that no-sight case, so
                //gating on it left the None body drawn as a normal naked body. An aisling is otherwise invisible —
                //drawn as a translucent outline — when a viewer CAN see them: the retail MaleInvis/FemaleInvis body
                //form, or the Hide flag (Hybrasyl sends the normal body + flag).
                var isInvisibleForm = bodySprite is BodySprite.MaleInvis or BodySprite.FemaleInvis;
                entity.IsHidden = bodySprite == BodySprite.None;
                entity.IsDead = bodySprite is BodySprite.MaleGhost or BodySprite.FemaleGhost;

                //dead wins over transparent, as on the server, which sends the ghost body for a dead player even when
                //the Hide flag is set. A ghost draws translucent at its own alpha. If it also drew as the invisible
                //outline, the two alphas would multiply and the avatar would be almost invisible.
                entity.IsTransparent = !entity.IsHidden && !entity.IsDead && (eq.IsHidden || isInvisibleForm);
                entity.LanternSize = (LanternSize)eq.LanternSize;
                entity.RestPosition = (RestPosition)eq.RestPosition;

                entity.Appearance = new AislingAppearance
                {
                    Gender = DataUtilities.DetermineGender(bodySprite),
                    //an invisible aisling renders as the gender-neutral "invisible" body outline (mb003) with its real
                    //equipment drawn on top, the whole avatar translucent (IsTransparent). A visible aisling uses its
                    //normal body form.
                    BodySpriteId = entity.IsTransparent ? 3 : GetBodySpriteId(bodySprite),
                    BodyColor = entity.IsDead ? GHOST_BODY_COLOR : eq.BodyColor,
                    HeadSprite = eq.HeadSprite,
                    HeadColor = (DisplayColor)eq.HeadColor,
                    FaceSprite = eq.FaceSprite,
                    ArmorSprite1 = eq.ArmorSprite1,
                    ArmorSprite2 = eq.ArmorSprite2,
                    ArmorColor = DisplayColor.Default,
                    OvercoatSprite = eq.OvercoatSprite,
                    OvercoatColor = (DisplayColor)eq.OvercoatColor,
                    BootsSprite = eq.BootsSprite,
                    BootsColor = (DisplayColor)eq.BootsColor,
                    WeaponSprite = eq.WeaponSprite,
                    ShieldSprite = eq.ShieldSprite,
                    Accessory1Sprite = eq.AccessorySprite1,
                    Accessory1Color = (DisplayColor)eq.AccessoryColor1,
                    Accessory2Sprite = eq.AccessorySprite2,
                    Accessory2Color = (DisplayColor)eq.AccessoryColor2,
                    Accessory3Sprite = eq.AccessorySprite3,
                    Accessory3Color = (DisplayColor)eq.AccessoryColor3,
                    PantsColor = pantsColor == 0 ? null : (DisplayColor)pantsColor
                };

                break;
        }

        AnimationSystem.CancelAllAnimations(entity);

        //entering or leaving monster form changes the idle frames and interval, so the cycle starts again
        if (wasCreatureSprite != entity.IsRenderedAsCreatureSprite)
            AnimationSystem.ResetIdleCycle(entity);
    }

    /// <summary>
    ///     Adds or updates visible entities (creatures + ground items) from a batch packet.
    /// </summary>
    public static void AddOrUpdateVisibleEntities(DrawObjectsPacket args)
    {
        foreach (var obj in args.Objects)
        {
            if (!Entities.TryGetValue(obj.Id, out var entity))
            {
                entity = new WorldEntity
                {
                    Id = obj.Id
                };
                Entities[obj.Id] = entity;
            }

            entity.TileX = obj.X;
            entity.TileY = obj.Y;
            entity.SpriteId = obj.Sprite;
            entity.Appearance = null;

            switch (obj)
            {
                case CreatureWorldObject creature:
                    entity.Type = ClientEntityType.Creature;
                    //wire creature sprites carry the 0x4000 creature-range offset; strip it so mns/asset-pack
                    //lookups (which use the real sprite id) resolve.
                    entity.SpriteId = (ushort)(creature.Sprite - 0x4000);
                    entity.CreatureType = (CreatureType)creature.Type;
                    entity.Direction = (Direction)creature.Direction;
                    entity.Name = creature.Name;

                    break;

                case ItemWorldObject groundItem:
                    entity.Type = ClientEntityType.GroundItem;
                    //wire item sprites carry the 0x8000 item-range flag; strip it so pack lookups resolve
                    entity.SpriteId = (ushort)ItemSpriteIds.ToSpriteId(entity.SpriteId);
                    entity.ItemColor = groundItem.Color;

                    break;
            }

            AnimationSystem.CancelAllAnimations(entity);
        }

        SortVersion++;
    }

    /// <summary>
    ///     Clears all tracked entities and active effects. Call on map change.
    /// </summary>
    public static void Clear()
    {
        Entities.Clear();
        ActiveEffects.Clear();
        ActiveProjectiles.Clear();

        foreach (var dying in DyingEffects)
            dying.Dispose();

        DyingEffects.Clear();
        SortVersion++;
    }

    /// <summary>
    ///     Resets all character-specific state. Call on logout / character switch before any new character data arrives.
    /// </summary>
    public static void ResetAll()
    {
        Clear();
        InvalidateChantCache();
        ChantsReady = false;
        PlayerEntityId = 0;
        PlayerName = string.Empty;
        Inventory.Clear();
        SkillBook.Clear();
        SpellBook.Clear();
        Hotbar.Reset();
        Equipment.Clear();
        Attributes.Clear();
        SelfProfile.Clear();
        Activity.Clear();
        Chat.Clear();
        Board.CloseSession();
        Group.ResetAll();
        GroupInvite.Clear();
        NpcInteraction.Close();
        Exchange.Close();
        WorldList.Clear();
        UserOptions.ClearServerSettings();

        //character-scoped: a re-login as a different class must not resolve ability names against the old SClass table.
        AbilityMetadata = null;
    }

    /// <summary>
    ///     Returns tile positions of all blocking entities (creatures except WalkThrough, and aislings excluding the player).
    /// </summary>
    public static List<IPoint> GetBlockedPoints()
    {
        var blocked = new List<IPoint>();

        foreach (var entity in Entities.Values)
        {
            if (entity.Id == PlayerEntityId)
                continue;

            if (!IsBlockingEntity(entity))
                continue;

            blocked.Add(new Point(entity.TileX, entity.TileY));
        }

        return blocked;
    }

    //a ghost's face draws with the pale ghost palette, whatever skin byte the server sends: the body is the wraith
    //sprite with its own palette, and the face is the one layer drawn from the body palette. This keeps the older
    //retail look on purpose; the current retail client draws the face in the sent skin color.
    private const int GHOST_BODY_COLOR = (int)BodyColor.LightBlue;

    //MaleInvis/FemaleInvis are intentionally absent: an invisible aisling is forced to the mb003 outline via the
    //IsTransparent path in AddOrUpdateAisling, so this only maps visible body forms.
    private static int GetBodySpriteId(BodySprite bodySprite)
        => bodySprite switch
        {
            BodySprite.MaleGhost or BodySprite.FemaleGhost => 2,
            BodySprite.MaleJester                          => 4,
            _                                              => 1
        };

    /// <summary>
    ///     Returns an entity by ID, or null if not tracked.
    /// </summary>
    public static WorldEntity? GetEntity(uint id) => Entities.GetValueOrDefault(id);

    /// <summary>
    ///     Returns the first entity at the specified tile, prioritizing creatures/aislings over ground items.
    /// </summary>
    public static WorldEntity? GetEntityAt(int tileX, int tileY)
    {
        WorldEntity? groundItem = null;

        foreach (var entity in Entities.Values)
        {
            if ((entity.TileX != tileX) || (entity.TileY != tileY))
                continue;

            //prefer clickable entities over ground items
            if (entity.Type is ClientEntityType.Aisling or ClientEntityType.Creature)
                return entity;

            groundItem ??= entity;
        }

        return groundItem;
    }

    /// <summary>
    ///     Returns the first ground item at the specified tile, or null.
    /// </summary>
    public static WorldEntity? GetGroundItemAt(int tileX, int tileY)
    {
        foreach (var entity in Entities.Values)
            if ((entity.Type == ClientEntityType.GroundItem) && (entity.TileX == tileX) && (entity.TileY == tileY))
                return entity;

        return null;
    }

    /// <summary>
    ///     Returns the player entity, or null if not yet tracked.
    /// </summary>
    public static WorldEntity? GetPlayerEntity() => Entities.GetValueOrDefault(PlayerEntityId);

    /// <summary>
    ///     Returns all entities sorted by depth (TileX + TileY), then by TileX ascending. Reuses an internal buffer to avoid
    ///     per-frame allocation.
    /// </summary>
    public static IReadOnlyList<WorldEntity> GetSortedEntities()
    {
        if (SortVersion == LastSortedVersion)
            return SortBuffer;

        LastSortedVersion = SortVersion;

        SortBuffer.Clear();
        SortBuffer.AddRange(Entities.Values);

        SortBuffer.Sort(static (a, b) =>
        {
            var depthCmp = a.SortDepth.CompareTo(b.SortDepth);

            if (depthCmp != 0)
                return depthCmp;

            var tileCmp = a.TileX.CompareTo(b.TileX);

            if (tileCmp != 0)
                return tileCmp;

            //newer entities (higher id) sort later so they render on top
            return a.Id.CompareTo(b.Id);
        });

        return SortBuffer;
    }

    public static Dictionary<uint, WorldEntity>.ValueCollection GetEntities() => Entities.Values;

    /// <summary>
    ///     Updates a tracked entity's facing direction from a server CreatureTurn packet.
    /// </summary>
    public static void HandleCreatureTurn(uint id, Direction direction)
    {
        if (!Entities.TryGetValue(id, out var entity))
            return;

        // Only cancel animations when the direction actually changes. A turn to the same direction
        // the entity is already walking/facing is a no-op and must not snap the walk to its destination.
        if (entity.Direction == direction)
            return;

        entity.Direction = direction;
        AnimationSystem.CancelAllAnimations(entity);
    }

    /// <summary>
    ///     Updates a tracked entity's position and starts its walk animation from a server CreatureWalk packet.
    /// </summary>
    public static void HandleCreatureWalk(
        uint id,
        int oldX,
        int oldY,
        Direction direction,
        int? walkFrameCount = null)
    {
        if (!Entities.TryGetValue(id, out var entity))
            return;

        //compute new position from oldpoint + direction
        (var dx, var dy) = direction.ToTileOffset();
        entity.TileX = oldX + dx;
        entity.TileY = oldY + dy;
        entity.Direction = direction;

        SortVersion++;

        AnimationSystem.StartWalk(
            entity,
            direction,
            entity.IsRenderedAsCreatureSprite,
            walkFrameOverride: walkFrameCount);
    }

    /// <summary>
    ///     Returns true if any blocking entity (aisling, non-WalkThrough creature) occupies the tile,
    ///     excluding the specified entity ID (typically the player).
    /// </summary>
    public static bool HasBlockingEntityAt(int tileX, int tileY, uint excludeId)
    {
        foreach (var entity in Entities.Values)
        {
            if ((entity.TileX != tileX) || (entity.TileY != tileY) || (entity.Id == excludeId))
                continue;

            if (IsBlockingEntity(entity))
                return true;
        }

        return false;
    }

    /// <summary>
    ///     Returns true if there is a ground item at the specified tile.
    /// </summary>
    public static bool HasGroundItemAt(int tileX, int tileY) => GetGroundItemAt(tileX, tileY) is not null;

    /// <summary>
    ///     Invalidates the cached chant data, forcing a reload on the next spell/skill addition. Call after chant editing is
    ///     saved.
    /// </summary>
    public static void InvalidateChantCache()
    {
        CachedSkillChants = null;
        CachedSpellChants = null;
    }

    /// <summary>
    ///     After a save of the skill chants: the cache takes the saved chants, also from a write that failed, and each skill
    ///     slot gets its chant from it, so every HUD casts with the typed chant, a slot that the server fills again keeps
    ///     it, and the next save writes it. After a refused save (the file could not be read) the file wins at its next
    ///     read. The spell chants do not change: a read of both files lost the typed chants of a spell save that had failed.
    /// </summary>
    public static void SkillChantsSaved(List<SkillChantEntry> entries, SaveResult result)
    {
        if (!ChantsReady || result is not (SaveResult.Saved or SaveResult.Failed))
            return;

        CachedSkillChants = entries;
        ApplySkillChants();
    }

    /// <summary>After a save of the spell chants, as <see cref="SkillChantsSaved" /> does; the skill chants do not change.</summary>
    public static void SpellChantsSaved(List<SpellChantEntry> entries, SaveResult result)
    {
        if (!ChantsReady || result is not (SaveResult.Saved or SaveResult.Failed))
            return;

        CachedSpellChants = entries;
        ApplySpellChants();
    }

    private static bool IsBlockingEntity(WorldEntity entity)
        => (entity.Type == ClientEntityType.Aisling)
           || ((entity.Type == ClientEntityType.Creature) && (entity.CreatureType != CreatureType.WalkThrough));

    //the chant of a skill by its name with no level (SkillSlotData.AbilityName)
    private static string? LookupSkillChant(string? name)
    {
        if (string.IsNullOrEmpty(name) || !ChantsReady)
            return null;

        if (SkillChants() is not { } chants)
            return null;

        foreach (var entry in chants)
            if (entry.Name.EqualsI(name))
                return entry.Chant;

        return null;
    }

    //the chants of the file, or null when the file cannot be read. A failed read is not cached, so the next use reads the
    //file again. Each read that succeeds gives every occupied slot its chants: the slots that the server filled while the
    //file could not be read have none, and a save must not write the empty chants over the file. The file wins over a
    //chant that the player typed while it could not be read: the save of that chant was refused, and the player was told
    private static List<SkillChantEntry>? SkillChants()
    {
        if (CachedSkillChants is not null)
            return CachedSkillChants;

        if (!DataContext.LocalPlayerSettings.TryLoadSkillChants(out var loaded))
            return null;

        CachedSkillChants = loaded;
        ApplySkillChants();

        return CachedSkillChants;
    }

    private static List<SpellChantEntry>? SpellChants()
    {
        if (CachedSpellChants is not null)
            return CachedSpellChants;

        if (!DataContext.LocalPlayerSettings.TryLoadSpellChants(out var loaded))
            return null;

        CachedSpellChants = loaded;
        ApplySpellChants();

        return CachedSpellChants;
    }

    //the chant lines of a spell by its name with no level (SpellSlotData.AbilityName)
    private static string[]? LookupSpellChants(string? name)
    {
        if (string.IsNullOrEmpty(name) || !ChantsReady)
            return null;

        if (SpellChants() is not { } chants)
            return null;

        foreach (var entry in chants)
            if (entry.Name.EqualsI(name))
                return entry.Chants;

        return null;
    }

    /// <summary>
    ///     Marks the entity sort buffer as dirty so the next <see cref="GetSortedEntities" /> call re-sorts. Call when entity
    ///     positions are modified outside of WorldState methods (e.g. client-side prediction).
    /// </summary>
    public static void MarkSortDirty() => SortVersion++;

    /// <summary>
    ///     Re-applies chant data to all occupied skill/spell slots. Call after the world screen opens the character folder
    ///     (first DisplayAisling for the player); until then a slot gets no chant. A chant file that cannot be read changes
    ///     no slot: a failed read gives no chants, and the slots keep the chants they have.
    /// </summary>
    public static void ReloadChants()
    {
        InvalidateChantCache();
        ChantsReady = DataContext.LocalPlayerSettings.IsInitialized;

        if (!ChantsReady)
            return;

        //a read that succeeds gives every slot its chants
        SpellChants();
        SkillChants();
    }

    //gives each occupied slot its chants from the cached file; call it only while the cache holds the file
    private static void ApplySpellChants()
    {
        for (byte i = 1; i <= SpellBook.MAX_SLOTS; i++)
        {
            var spell = SpellBook.GetSlot(i);

            if (spell.IsOccupied)
            {
                var chants = LookupSpellChants(spell.AbilityName);

                SpellBook.SetSlot(
                    i,
                    spell.Sprite,
                    spell.Name,
                    spell.SpellType,
                    spell.Prompt,
                    spell.CastLines,
                    chants);
            }
        }
    }

    private static void ApplySkillChants()
    {
        for (byte i = 1; i <= SkillBook.MAX_SLOTS; i++)
        {
            var skill = SkillBook.GetSlot(i);

            if (skill.IsOccupied)
            {
                var chant = LookupSkillChant(skill.AbilityName);

                SkillBook.SetSlot(
                    i,
                    skill.Sprite,
                    skill.Name,
                    chant);
            }
        }
    }

    /// <summary>
    ///     Removes an entity from tracking.
    /// </summary>
    public static void RemoveEntity(uint id)
    {
        Entities.Remove(id);
        SortVersion++;
    }

    /// <summary>Applies one exchange event from the server to <see cref="Exchange" />. Internal for the tests.</summary>
    internal static void ApplyExchange(ExchangeResponsePacket args)
    {
        switch (args)
        {
            case StartExchangeResponsePacket start:
                Exchange.Start(start.OtherUserId, start.OtherUserName);

                break;

            case RequestExchangeAmountPacket req:
                Exchange.RequestAmount(req.SourceSlot);

                break;

            case AddExchangeItemResponsePacket add:
                Exchange.AddItem(
                    add.RightSide,
                    add.ExchangeIndex,
                    add.Sprite,
                    (DisplayColor)add.Color,
                    add.Name);

                break;

            case SetExchangeGoldResponsePacket gold:
                Exchange.SetGold(gold.RightSide, (int)gold.GoldAmount);

                break;

            //the side byte says whose accept the server confirms: 0 = yours, 1 = the other player's. The exchange
            //closes when both are confirmed (BRIG-140). On Hybrasyl a 0 comes only when the exchange completes;
            //retail sends a 0 to the player who accepts
            case AcceptExchangeResponsePacket accept:
                Exchange.SetAccepted(accept.RightSide, accept.Message);

                break;

            case CancelExchangeResponsePacket cancel:
                Exchange.Close(cancel.Message);

                break;
        }
    }

    /// <summary>Puts a skill from the server in its slot, with its chant from the file. Internal for the tests.</summary>
    internal static void AddSkill(AddSkillPacket args)
    {
        //the server sends the name with the level ("Assail (Lev:5/100)"), and the chant file keys the name with no level
        var chant = LookupSkillChant(SkillBook.SkillSlotData.ParseAbilityName(args.Name));

        SkillBook.SetSlot(
            args.Slot,
            args.Icon,
            args.Name,
            chant);
    }

    /// <summary>Puts a spell from the server in its slot, with its chants from the file. Internal for the tests.</summary>
    internal static void AddSpell(AddSpellPacket args)
    {
        //as AddSkill: a spell update after each cast carries the level, and a lookup by that name cleared the chants
        var chants = LookupSpellChants(SpellBook.SpellSlotData.ParseAbilityName(args.Name));

        SpellBook.SetSlot(
            args.Slot,
            args.Icon,
            args.Name,
            (SpellType)(byte)args.UseType,
            args.Prompt,
            args.CastLines,
            chants);
    }

    /// <summary>
    ///     Subscribes to ConnectionManager events and routes them to state mutations.
    ///     Call once at startup after ConnectionManager is constructed.
    /// </summary>
    public static void SubscribeTo(ConnectionManager connection)
    {
        connection.OnAddSkillToPane += AddSkill;

        connection.OnRemoveSkillFromPane += args => SkillBook.ClearSlot(args.Slot);

        connection.OnAddSpellToPane += AddSpell;

        connection.OnRemoveSpellFromPane += args => SpellBook.ClearSlot(args.Slot);

        connection.OnCooldown += args =>
        {
            if (args.IsSkill)
                SkillBook.SetCooldown(args.Slot, args.Seconds);
            else
                SpellBook.SetCooldown(args.Slot, args.Seconds);
        };

        //inventory
        connection.OnAddItemToPane += args => Inventory.SetSlot(
            args.Slot,
            args.Sprite,
            (DisplayColor)args.Color,
            args.Name,
            args.Stackable,
            args.Count,
            (int)args.MaxDurability,
            (int)args.CurrentDurability);

        connection.OnRemoveItemFromPane += args => Inventory.ClearSlot(args.Slot);

        //equipment
        connection.OnEquipment += args => Equipment.SetSlot(
            (EquipmentSlot)(byte)args.Slot,
            args.Sprite,
            (DisplayColor)args.Color,
            args.Name,
            (int)args.MaxDurability,
            (int)args.CurrentDurability);

        connection.OnDisplayUnequip += args => Equipment.ClearSlot((EquipmentSlot)(byte)args.Slot);

        //attributes (stats, hp/mp, etc.) — gold also routed to inventory
        connection.OnAttributes += args =>
        {
            Attributes.Update(args);

            if (args.Experience is { } exp)
                Inventory.SetGold(exp.Gold);
        };

        //exchange
        connection.OnDisplayExchange += ApplyExchange;

        //npc dialog/menu
        connection.OnDisplayDialog += args => NpcInteraction.ShowDialog(args);
        connection.OnDisplayMenu += args => NpcInteraction.ShowMenu(args);

        //board/mail
        connection.OnDisplayBoard += args =>
        {
            switch (args)
            {
                case BoardListPacket list:
                    Board.ShowBoardList(list.Boards);

                    break;

                case BoardIndexPacket index:
                    var isPublic = index.ResponseType == BoardResponseType.PublicBoard;

                    var entries = index.Messages
                                       .Select(m => new MailEntry(
                                           (short)m.PostId,
                                           m.Author,
                                           m.Month,
                                           m.Day,
                                           //subjects can carry embedded line breaks (e.g. retail post 306); flatten them
                                           //to a single space so each list row stays on one line like retail.
                                           m.Subject.ReplaceLineEndings(" "),
                                           m.Highlight))
                                       .ToList();

                    //DALib carries no append cursor (old StartPostId); always replace.
                    Board.ShowPostList(index.BoardId, entries, isPublic);

                    break;

                case BoardPostPacket post:
                    if (post.PostId == 0)
                    {
                        Board.HandleResponse("No such post.", false);

                        break;
                    }

                    //RefreshFlag is the enable-prev-button byte (Hybrasyl sends 0x03 for mail)
                    NoticeDebugLog.Write(
                        $"[Board] post id={post.PostId} type={post.ResponseType} refreshFlag=0x{post.RefreshFlag:X2}");
                    Board.ShowPost(
                        (short)post.PostId,
                        post.Author,
                        post.Month,
                        post.Day,
                        post.Subject,
                        post.Body,
                        post.RefreshFlag != 0);

                    break;

                case BoardResultPacket result:
                    Board.HandleResponse(result.Message, result.Success);

                    break;
            }
        };

        //group invite
        connection.OnDisplayGroupInvite += args => GroupInvite.Set(args);

        //world list (online players)
        connection.OnWorldList += args =>
        {
            //class byte: bits 0-2 = base class, bit 3 = guilded (Hybrasyl sends a plain class byte;
            //Chaos-convention servers pack the guild bit)
            var entries = args.Users
                              .Select(m => new WorldListEntry(
                                  m.Name,
                                  m.Title,
                                  (BaseClass)(m.Class & 7),
                                  m.IsMaster,
                                  (m.Class & 8) != 0,
                                  (WorldListColor)m.Color,
                                  (Chaos.DarkAges.Definitions.SocialStatus)(byte)m.SocialStatus))
                              .ToList();

            WorldList.Update(entries, args.TotalUserCount ?? (ushort)args.Users.Count);
        };
    }

    /// <summary>
    ///     Advances all active spell/effect animations and cooldown timers by the given elapsed time.
    /// </summary>
    public static void UpdateEffects(float elapsedMs)
    {
        SkillBook.Update(elapsedMs);
        SpellBook.Update(elapsedMs);

        for (var i = ActiveEffects.Count - 1; i >= 0; i--)
        {
            var effect = ActiveEffects[i];
            effect.ElapsedMs += elapsedMs;

            while (effect.ElapsedMs >= effect.FrameIntervalMs)
            {
                effect.CurrentFrame++;
                effect.ElapsedMs -= effect.FrameIntervalMs;
            }

            if (effect.IsComplete)
                ActiveEffects.RemoveAt(i);
        }

        for (var i = DyingEffects.Count - 1; i >= 0; i--)
        {
            var dying = DyingEffects[i];
            dying.Update(elapsedMs);

            if (dying.IsComplete)
            {
                dying.Dispose();
                DyingEffects.RemoveAt(i);
            }
        }
    }
}