using Content.Server.CF.Character;
using Content.Shared.ActionBlocker;
using Content.Shared.Alert;
using Content.Shared.CF.Character;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Spells;
using Content.Shared.CF.ZLevels;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Maps;
using Content.Shared.Mobs.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server.CF.Companions;

/// <summary>
/// The Call companion button on the alerts panel, for an animal companion, a familiar or a construct. It shows when one is
/// dead, far off or not chosen yet. The first call is free and asks which pet it is, for a feat taken in play. After that a
/// call takes <see cref="CallTime"/> and a Focus Point, where the rules take a week of downtime: a living pet comes as it
/// is, a dead one in a new body at full Hit Points with everything the old one wore.
/// </summary>
public sealed partial class CFCompanionCallSystem : EntitySystem
{
    public static readonly TimeSpan CallTime = TimeSpan.FromSeconds(12);

    /// <summary>Further off than this, in tiles, a living pet can be called. Just past the edge of the screen.</summary>
    public const float FarTiles = 12f;

    /// <summary>How long it has to be away first, so the button does not blink while it takes the stairs after its master.</summary>
    public static readonly TimeSpan AwayTime = TimeSpan.FromSeconds(5);

    private const int MaxNameLength = 32;

    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(1);
    private static readonly ProtoId<AlertPrototype> CallAlert = "CFCallCompanion";
    private static readonly CFPetKind[] Kinds = { CFPetKind.Companion, CFPetKind.Familiar, CFPetKind.Construct };
    private static readonly Vector2i[] Beside = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private CFCharacterFeatureSystem _features = default!;
    [Dependency] private CFCharacterSpawnSystem _spawn = default!;
    [Dependency] private CFChasmEdgeSystem _edges = default!;
    [Dependency] private CFCompanionSystem _companions = default!;
    [Dependency] private CFSizeSystem _sizes = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;

    private TimeSpan _nextCheck;
    private readonly List<(string Slot, EntityUid Item)> _worn = new();
    private readonly List<EntityUid> _held = new();

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextCheck)
            return;

        _nextCheck = _timing.CurTime + CheckInterval;
        var query = EntityQueryEnumerator<CFPetOwnerComponent>();
        while (query.MoveNext(out var uid, out var owner))
        {
            RefreshAlert((uid, owner));
        }
    }

    /// <summary>
    /// Works out which pets a character's build gives, after a spawn, a level or a reset. A kind already in the game keeps
    /// its pet; a new one waits to be chosen. An owner with no Focus Points is lent the one a call costs.
    /// </summary>
    public void Refresh(EntityUid mob)
    {
        if (!TryComp(mob, out CFExperienceComponent? xp) || xp.Build is not { } build || !TryComp(mob, out CFCombatantComponent? combat))
            return;

        var owner = CompOrNull<CFPetOwnerComponent>(mob);
        foreach (var kind in Kinds)
        {
            if (!CFPetMath.BuildGrants(_prototypes, build, kind, combat.Level))
            {
                owner?.Pets.RemoveAll(pet => pet.Kind == kind);
                continue;
            }

            owner ??= EnsureComp<CFPetOwnerComponent>(mob);
            var record = owner.Pets.Find(pet => pet.Kind == kind);
            if (record == null)
            {
                record = new CFOwnedPet { Kind = kind };
                owner.Pets.Add(record);
            }

            if (record.PetId.Length == 0 && Body(mob, kind) is { } body)
            {
                record.PetId = Comp<CFCompanionComponent>(body).PetId;
                record.Name = record.PetId == build.PetId ? build.PetName : string.Empty;
            }
        }

        if (owner == null)
            return;

        if (owner.Pets.Count == 0)
        {
            RemComp<CFPetOwnerComponent>(mob);
            return;
        }

        _features.LendFocusPoint(mob);
        RefreshAlert((mob, owner));
    }

    [SubscribeLocalEvent]
    private void OnReset(ref CFCharacterResetEvent args)
    {
        Refresh(args.Mob);
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<CFPetOwnerComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _alerts.ClearAlert(ent.Owner, CallAlert);
    }

    private void RefreshAlert(Entity<CFPetOwnerComponent> ent)
    {
        if (Missing(ent) != null)
            _alerts.ShowAlert(ent.Owner, CallAlert);
        else
            _alerts.ClearAlert(ent.Owner, CallAlert);
    }

    /// <summary>The first of the owner's pets that a call would bring, if any.</summary>
    public CFOwnedPet? Missing(Entity<CFPetOwnerComponent> ent)
    {
        foreach (var pet in ent.Comp.Pets)
        {
            if (IsMissing(ent, pet))
                return pet;
        }

        return null;
    }

    private bool IsMissing(EntityUid mob, CFOwnedPet pet)
    {
        if (pet.PetId.Length == 0)
            return true;

        if (Body(mob, pet.Kind) is not { } body || _mobState.IsDead(body))
        {
            pet.AwaySince = null;
            return pet.Kind != CFPetKind.Construct || !IsFolded(mob);
        }

        var here = _transform.GetMapCoordinates(mob);
        if (_transform.GetMapCoordinates(body).InRange(here, FarTiles))
        {
            pet.AwaySince = null;
            return false;
        }

        pet.AwaySince ??= _timing.CurTime;
        return _timing.CurTime - pet.AwaySince.Value >= AwayTime;
    }

    /// <summary>The body of this kind of pet, a living one before a dead one.</summary>
    public EntityUid? Body(EntityUid mob, CFPetKind kind)
    {
        EntityUid? dead = null;
        var query = EntityQueryEnumerator<CFCompanionComponent>();
        while (query.MoveNext(out var uid, out var companion))
        {
            if (companion.Summoner != mob
                || !_prototypes.TryIndex<CFPetPrototype>(companion.PetId, out var pet)
                || pet.Kind != kind
                || EntityManager.IsQueuedForDeletion(uid))
                continue;

            if (!_mobState.IsDead(uid))
                return uid;

            dead = uid;
        }

        return dead;
    }

    /// <summary>What the owner calls this kind of pet. Null if they have none.</summary>
    public string? NameOf(EntityUid mob, CFPetKind kind)
    {
        return CompOrNull<CFPetOwnerComponent>(mob)?.Pets.Find(pet => pet.Kind == kind)?.Name;
    }

    /// <summary>A construct folded into its case is carried, not lost.</summary>
    private bool IsFolded(EntityUid mob)
    {
        var query = EntityQueryEnumerator<CFCollapsedConstructComponent>();
        while (query.MoveNext(out _, out var folded))
        {
            if (folded.Inventor == mob)
                return true;
        }

        return false;
    }

    [SubscribeLocalEvent]
    private void OnAlert(Entity<CFPetOwnerComponent> ent, ref CFCallCompanionAlertEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = TryBegin(ent);
    }

    /// <summary>The button: asks which pet it is the first time, and starts the call every other time.</summary>
    public bool TryBegin(Entity<CFPetOwnerComponent> ent)
    {
        if (Missing(ent) is not { } pet || !_blocker.CanConsciouslyPerformAction(ent))
            return false;

        if (FindSpot(ent) == null)
        {
            Say(ent, "cf-call-companion-no-floor");
            return false;
        }

        if (pet.PetId.Length == 0)
        {
            Offer(ent, pet.Kind);
            return true;
        }

        if (!HasFocus(ent))
        {
            Say(ent, "cf-call-companion-no-focus");
            return false;
        }

        var call = new DoAfterArgs(EntityManager, ent, CallTime, new CFCallCompanionDoAfterEvent(pet.Kind), ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
        };

        if (!_doAfter.TryStartDoAfter(call))
            return false;

        Say(ent, "cf-call-companion-start", pet);
        return true;
    }

    [SubscribeLocalEvent]
    private void OnCalled(Entity<CFPetOwnerComponent> ent, ref CFCallCompanionDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        var kind = args.Kind;
        if (ent.Comp.Pets.Find(pet => pet.Kind == kind) is { } pet)
            FinishCall(ent, pet);
    }

    /// <summary>Brings the pet and only then takes the Focus Point. Much can have changed since the call began.</summary>
    private void FinishCall(Entity<CFPetOwnerComponent> ent, CFOwnedPet pet)
    {
        if (!IsMissing(ent, pet) || pet.PetId.Length == 0)
            return;

        if (!HasFocus(ent))
        {
            Say(ent, "cf-call-companion-no-focus");
            return;
        }

        if (!Return(ent, pet))
        {
            Say(ent, "cf-call-companion-no-floor");
            return;
        }

        var pool = Comp<CFFocusPoolComponent>(ent);
        pool.FocusSpent++;
        Dirty(ent, pool);
        Say(ent, "cf-call-companion-done", pet);
        RefreshAlert(ent);
    }

    private bool HasFocus(EntityUid mob)
    {
        return TryComp(mob, out CFFocusPoolComponent? pool) && CFFocusSystem.Remaining(pool) > 0;
    }

    /// <summary>A night's rest brings back every pet that died, for nothing.</summary>
    public void RestoreDead(EntityUid mob)
    {
        Refresh(mob);
        if (!TryComp(mob, out CFPetOwnerComponent? owner))
            return;

        foreach (var pet in owner.Pets)
        {
            if (pet.PetId.Length > 0 && (Body(mob, pet.Kind) is not { } body || _mobState.IsDead(body)) && IsMissing(mob, pet))
                Return(mob, pet);
        }

        RefreshAlert((mob, owner));
    }

    /// <summary>
    /// The pet stands beside its owner: as it is if it lives, and in a new body with the old one's belongings if it does
    /// not. False, with nothing changed, if there is no floor for it.
    /// </summary>
    private bool Return(EntityUid mob, CFOwnedPet pet)
    {
        if (FindSpot(mob) is not { } spot)
            return false;

        var old = Body(mob, pet.Kind);
        if (old is { } living && !_mobState.IsDead(living))
        {
            _companions.Rejoin(living, spot);
            _companions.ComeAlong(living);
            pet.AwaySince = null;
            return true;
        }

        if (Make(mob, pet, newGear: false) is not { } body)
            return false;

        if (old is { } corpse)
        {
            MoveBelongings(corpse, body);
            QueueDel(corpse);
        }

        return true;
    }

    private EntityUid? Make(EntityUid mob, CFOwnedPet pet, bool newGear)
    {
        if (!TryComp(mob, out CFExperienceComponent? xp)
            || xp.Build is not { } build
            || !TryComp(mob, out CFCombatantComponent? combat)
            || !_prototypes.TryIndex<CFPetPrototype>(pet.PetId, out var proto))
            return null;

        var body = _spawn.SpawnPet(mob, build, proto, null, combat.Level, pet.Name, newGear);
        _companions.MatchOwnerLevel(mob, combat);
        pet.AwaySince = null;
        return body;
    }

    /// <summary>What the old body wore goes on the new one, saddlebags with what is in them. What does not fit lies beside it.</summary>
    private void MoveBelongings(EntityUid old, EntityUid body)
    {
        var at = Transform(body).Coordinates;
        _worn.Clear();
        if (_inventory.TryGetSlots(old, out var slots))
        {
            foreach (var slot in slots)
            {
                if (_inventory.TryGetSlotEntity(old, slot.Name, out var item))
                    _worn.Add((slot.Name, item.Value));
            }
        }

        foreach (var (slot, item) in _worn)
        {
            if (!_inventory.TryUnequip(old, slot, silent: true, force: true)
                || !_inventory.TryEquip(body, item, slot, silent: true, force: true))
                _transform.SetCoordinates(item, at);
        }

        _held.Clear();
        foreach (var item in _hands.EnumerateHeld(old))
        {
            if (!HasComp<VirtualItemComponent>(item))
                _held.Add(item);
        }

        foreach (var item in _held)
        {
            _hands.TryDrop(old, item, checkActionBlocker: false, doDropInteraction: false);
            _transform.SetCoordinates(item, at);
        }
    }

    private void Offer(EntityUid mob, CFPetKind kind)
    {
        if (!TryComp(mob, out CFExperienceComponent? xp) || xp.Build is not { } build)
            return;

        var options = new List<string>();
        foreach (var pet in OptionsFor(mob, build, kind))
        {
            options.Add(pet.ID);
        }

        if (options.Count == 0)
        {
            Say(mob, "cf-call-companion-too-large");
            return;
        }

        var picked = options.Contains(build.PetId);
        RaiseNetworkEvent(new CFOfferCompanionEvent(kind, options, picked ? build.PetId : string.Empty, picked ? build.PetName : string.Empty), mob);
    }

    private List<CFPetPrototype> OptionsFor(EntityUid mob, CFCharacterBuildData build, CFPetKind kind)
    {
        var level = CompOrNull<CFCombatantComponent>(mob)?.Level ?? 1;
        return CFPetMath.Options(_prototypes, build, kind, _sizes.Size(mob), level);
    }

    [SubscribeNetworkEvent]
    private void OnChosen(CFChooseCompanionEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { } mob)
            Choose(mob, msg.Kind, msg.Pet, msg.Name);
    }

    /// <summary>
    /// The owner's first pet of a kind appears, free of charge. Everything here came from a client. False if they have one
    /// already, or cannot have this one.
    /// </summary>
    public bool Choose(EntityUid mob, CFPetKind kind, string petId, string? name)
    {
        if (!TryComp(mob, out CFPetOwnerComponent? owner)
            || owner.Pets.Find(pet => pet.Kind == kind) is not { PetId.Length: 0 } record
            || !_blocker.CanConsciouslyPerformAction(mob)
            || !TryComp(mob, out CFExperienceComponent? xp)
            || xp.Build is not { } build
            || !OptionsFor(mob, build, kind).Exists(pet => pet.ID == petId))
            return false;

        if (FindSpot(mob) == null)
        {
            Say(mob, "cf-call-companion-no-floor");
            return false;
        }

        record.PetId = petId;
        record.Name = CleanName(name);
        if (Make(mob, record, newGear: true) == null)
        {
            record.PetId = string.Empty;
            return false;
        }

        Say(mob, "cf-call-companion-done", record);
        RefreshAlert((mob, owner));
        return true;
    }

    private static string CleanName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return string.Empty;

        // Cut first, so a huge string is not parsed for markup.
        if (name.Length > MaxNameLength)
            name = name.Substring(0, MaxNameLength);

        return FormattedMessage.RemoveMarkupPermissive(name).Trim();
    }

    /// <summary>
    /// Floor beside a creature that a body can stand on, or the tile it stands on itself. Null over a hole or the open sky.
    /// </summary>
    public EntityCoordinates? FindSpot(EntityUid mob)
    {
        if (Transform(mob).GridUid is not { } grid || !TryComp(grid, out MapGridComponent? map))
            return null;

        var here = _maps.TileIndicesFor(grid, map, Transform(mob).Coordinates);
        foreach (var offset in Beside)
        {
            var tile = here + offset;
            if (!HasFloor(grid, map, tile) || _turf.IsTileBlocked(grid, tile, CollisionGroup.MobMask, map))
                continue;

            // A thin wall or a window can stand between two open tiles.
            var centre = _maps.GridTileToLocal(grid, map, tile);
            if (_interaction.InRangeUnobstructed(mob, centre, range: 2f))
                return centre;
        }

        return HasFloor(grid, map, here) ? Transform(mob).Coordinates : null;
    }

    private bool HasFloor(EntityUid grid, MapGridComponent map, Vector2i tile)
    {
        return _maps.TryGetTileRef(grid, map, tile, out var floor) && !floor.Tile.IsEmpty && _edges.Solid(grid, map, tile);
    }

    private void Say(EntityUid mob, string text, CFOwnedPet? pet = null)
    {
        _popup.PopupEntity(Loc.GetString(text, ("name", pet == null ? string.Empty : DisplayName(pet))), mob, mob);
    }

    private string DisplayName(CFOwnedPet pet)
    {
        if (pet.Name.Length > 0)
            return pet.Name;

        return _prototypes.TryIndex<CFPetPrototype>(pet.PetId, out var proto) ? proto.Name : string.Empty;
    }
}
