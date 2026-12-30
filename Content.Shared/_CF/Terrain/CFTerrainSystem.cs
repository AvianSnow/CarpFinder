using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.CF.ZLevels.Flight;
using Content.Shared.Maps;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Throwing;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Terrain;

/// <summary>
/// Difficult terrain. A creature whose centre is on a tile of difficult terrain moves at half its Speed, or a third on
/// greater difficult terrain: the real-time form of each square costing 5 or 10 extra feet. A tile counts when the tile
/// itself has <c>cfDifficultTerrain</c>, or something on it has <see cref="CFDifficultTerrainComponent"/>, or the creature
/// is inside an enemy's Hampering Stance. Ignoring a kind of difficult terrain makes greater difficult terrain of that
/// kind only difficult, as the rules say. Jumping, flying and being thrown cross it freely.
/// </summary>
/// <remarks>
/// The server looks a few times a second at every creature that is moving, and sends the result in
/// <see cref="CFTerrainWalkerComponent.Multiplier"/>. Both sides read that number for the Speed.
/// </remarks>
public sealed partial class CFTerrainSystem : EntitySystem
{
    private const float CheckEvery = 0.2f;
    private const float Difficult = 0.5f;
    private const float Greater = 1f / 3f;

    private const LookupFlags Flags = LookupFlags.Static | LookupFlags.Dynamic | LookupFlags.Sundries | LookupFlags.Sensors | LookupFlags.Approximate;

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private CFWaterSystem _water = default!;
    [Dependency] private CFCreatureFlightSystem _flight = default!;
    [Dependency] private CFStanceSystem _stances = default!;

    private readonly HashSet<Entity<CFDifficultTerrainComponent>> _found = new();
    private float _accumulator;

    public override void Update(float frameTime)
    {
        if (!_net.IsServer)
            return;

        _accumulator += frameTime;
        if (_accumulator < CheckEvery)
            return;

        _accumulator = 0f;
        var query = EntityQueryEnumerator<MovementSpeedModifierComponent, PhysicsComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var physics, out var xform))
        {
            if (!physics.Awake && !HasComp<CFTerrainWalkerComponent>(uid))
                continue;

            Check(uid, physics, xform);
        }
    }

    /// <summary>Looks again at once at what <paramref name="uid"/> stands in.</summary>
    public void Recheck(EntityUid uid)
    {
        if (_net.IsServer && TryComp(uid, out PhysicsComponent? physics) && HasComp<MovementSpeedModifierComponent>(uid))
            Check(uid, physics, Transform(uid));
    }

    /// <summary>True while the creature is in difficult terrain it does not ignore. It cannot Step there without Feather Step.</summary>
    public bool InDifficultTerrain(EntityUid uid)
    {
        return CompOrNull<CFTerrainWalkerComponent>(uid)?.InTerrain == true;
    }

    /// <summary>False when the creature would be stepping in difficult terrain, which the rules forbid.</summary>
    public bool CanStep(EntityUid uid)
    {
        return !TryComp(uid, out CFTerrainWalkerComponent? walker) || !walker.InTerrain || walker.FeatherStep || walker.GearFeatherStep
            || walker.MarshRunner && walker.ActiveSwimFeet > 0 && Level(uid, walker, Transform(uid), ignoreWater: true) == 0;
    }

    public CFTerrainWalkerComponent Walker(EntityUid uid)
    {
        return EnsureComp<CFTerrainWalkerComponent>(uid);
    }

    /// <summary>The creature ignores every difficult terrain for this long (Light Paws).</summary>
    public void IgnoreAllFor(EntityUid uid, float seconds)
    {
        var walker = Walker(uid);
        var until = _timing.CurTime + TimeSpan.FromSeconds(seconds);
        if (until > walker.IgnoreAllUntil)
            walker.IgnoreAllUntil = until;

        Dirty(uid, walker);
        Recheck(uid);
    }

    /// <summary>The creature is inside <paramref name="owner"/>'s Hampering Stance, or has left it.</summary>
    public void SetHampered(EntityUid uid, EntityUid owner, bool inside)
    {
        if (!inside && !HasComp<CFTerrainWalkerComponent>(uid))
            return;

        var walker = Walker(uid);
        if (inside ? walker.HamperedBy.Add(owner) : walker.HamperedBy.Remove(owner))
            Recheck(uid);
    }

    private void Check(EntityUid uid, PhysicsComponent physics, TransformComponent xform)
    {
        TryComp(uid, out CFTerrainWalkerComponent? walker);
        var airborne = Airborne(uid, physics);
        var combat = CompOrNull<CFCombatantComponent>(uid);
        var flying = combat != null && _flight.FlyFeet(uid, combat) > 0 && _flight.CanFly(uid) && _flight.OverGap(uid, xform);
        airborne |= flying;
        Entity<CFWaterTileComponent> tile = default;
        var water = !airborne && combat != null ? _water.State(uid, xform, walker, out tile) : CFWaterState.Dry;
        if (walker != null && combat != null)
            water = _water.Sprint(uid, walker, combat, xform, water, airborne);
        var level = airborne || water != CFWaterState.Dry ? 0 : Level(uid, walker, xform);
        var footing = !airborne && water == CFWaterState.Dry && combat != null && !_flight.CanFly(uid) && HasComp<InputMoverComponent>(uid)
            ? Footing(xform)
            : null;
        if (level == 0 && walker == null && water == CFWaterState.Dry && !flying && footing == null)
            return;

        walker ??= EnsureComp<CFTerrainWalkerComponent>(uid);
        var now = _timing.CurTime;
        var inTerrain = level > 0;
        if (inTerrain && !walker.InTerrain)
            walker.EnteredAt = now;

        var multiplier = level switch
        {
            0 when flying => _flight.FlyFeet(uid, combat) / (float) Math.Max(5, combat!.SpeedFeet),
            0 => 1f,
            1 => Difficult,
            _ => Greater,
        };

        // Dragon Stance: the first square of difficult terrain is free. Here that is the time it takes to cross one.
        if (inTerrain && _stances.Current(uid)?.FreeTerrainFeet is > 0 and var feet && TryComp(uid, out MovementSpeedModifierComponent? movement))
        {
            var tilesPerSecond = Math.Max(0.1f, movement.BaseSprintSpeed);
            if (now - walker.EnteredAt < TimeSpan.FromSeconds(feet / 5f / tilesPerSecond))
                multiplier = 1f;
        }

        if (combat != null)
            _water.RefreshSwimSpeed(uid, walker, combat.SpeedFeet);

        var changed = walker.Water != water;
        if (changed)
            _water.Enter(uid, walker, water);

        _water.CheckCurrent(uid, walker, tile, physics);
        if (water != CFWaterState.Dry)
        {
            multiplier = CFWaterSystem.MovementMultiplier(walker, combat!.SpeedFeet);
            if (water is CFWaterState.Swimming or CFWaterState.Submerged
                && multiplier > 0 && walker.DiveTiles > 0 && walker.DiveSwimUntil > now)
                multiplier = Math.Max(1f, multiplier);
        }
        else if (!airborne)
            walker.DiveTiles = 0;

        var offGuard = footing != null && !Steady(walker, footing.Cause);
        var pace = BalanceSpeed(uid, walker, footing);
        if (footing != null)
            multiplier = Math.Min(multiplier, pace);
        if (footing != null && multiplier < 1f)
            inTerrain = true;
        changed |= offGuard != walker.BalancingOffGuard;
        walker.BalancingOffGuard = offGuard;
        if (!changed && walker.InTerrain == inTerrain && MathHelper.CloseTo(walker.Multiplier, multiplier))
            return;

        walker.InTerrain = inTerrain;
        walker.Multiplier = multiplier;
        Dirty(uid, walker);
        _speed.RefreshMovementSpeedModifiers(uid);
    }

    private bool Airborne(EntityUid uid, PhysicsComponent physics)
    {
        return physics.BodyStatus == BodyStatus.InAir || HasComp<ThrownItemComponent>(uid);
    }

    /// <summary>In the absence of biome boundaries, test the natural terrain on the character's tile.
    /// Mobility benefits such as Forest Passage do not remove foliage as a hiding place.</summary>
    public bool OnNaturalTerrain(EntityUid uid, CFTerrainCause cause)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } gridUid || !TryComp(gridUid, out MapGridComponent? grid))
            return false;

        var tile = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
        if (_map.TryGetTileRef(gridUid, grid, tile, out var tileRef)
            && _tiles[tileRef.Tile.TypeId] is ContentTileDefinition definition && definition.CFDifficultTerrain == cause)
            return true;

        _found.Clear();
        _lookup.GetEntitiesInRange(xform.Coordinates, 1f, _found, Flags);
        foreach (var (other, terrain) in _found)
        {
            if (other == uid || terrain.Magical || terrain.Cause != cause)
                continue;

            var where = Transform(other);
            if (where.GridUid == gridUid && _map.TileIndicesFor(gridUid, grid, where.Coordinates) == tile)
                return true;
        }

        return false;
    }

    /// <summary>0 for easy ground, 1 for difficult terrain and 2 for greater, after what the creature ignores.</summary>
    private int Level(EntityUid uid, CFTerrainWalkerComponent? walker, TransformComponent xform, bool ignoreWater = false)
    {
        if (walker != null && _timing.CurTime < walker.IgnoreAllUntil)
            return 0;

        ignoreWater |= walker?.ConvergentTides == true
            && CompOrNull<CFActiveStanceComponent>(uid)?.Stance?.Id == "CFActArcaneCascade";
        var level = 0;
        if (walker != null && walker.HamperedBy.Count > 0)
            level = Math.Max(level, Count(uid, walker, CFTerrainCause.Creature, greater: false, magical: false));

        if (xform.GridUid is not { } gridUid || !TryComp(gridUid, out MapGridComponent? grid))
            return level;

        var tile = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
        if (_map.TryGetTileRef(gridUid, grid, tile, out var tileRef)
            && _tiles[tileRef.Tile.TypeId] is ContentTileDefinition { CFDifficultTerrain: { } cause } definition
            && (!ignoreWater || cause != CFTerrainCause.Water))
        {
            level = Math.Max(level, Count(uid, walker, cause, definition.CFGreaterDifficultTerrain, magical: false));
        }

        _found.Clear();
        _lookup.GetEntitiesInRange(xform.Coordinates, 1f, _found, Flags);
        foreach (var (terrainUid, terrain) in _found)
        {
            if (terrainUid == uid || terrain.BalanceDc > 0 || ignoreWater && terrain.Cause == CFTerrainCause.Water)
                continue;

            var other = Transform(terrainUid);
            if (other.GridUid != gridUid || _map.TileIndicesFor(gridUid, grid, other.Coordinates) != tile)
                continue;

            level = Math.Max(level, Count(uid, walker, terrain.Cause, terrain.Greater, terrain.Magical));
            if (level == 2)
                break;
        }

        return level;
    }

    /// <summary>Cost of the fixed terrain on a route. A shared path cannot depend on the leader's feats.</summary>
    public int PathLevel(EntityUid uid, EntityUid grid, MapGridComponent gridComp, Vector2i tile, bool individual)
    {
        var walker = individual ? CompOrNull<CFTerrainWalkerComponent>(uid) : null;
        if (walker != null && _timing.CurTime < walker.IgnoreAllUntil)
            return 0;

        int Cost(CFTerrainCause cause, bool greater, bool magical)
        {
            if (!individual)
                return greater ? 2 : 1;
            return Count(uid, walker, cause, greater, magical);
        }

        var level = 0;
        if (_map.TryGetTileRef(grid, gridComp, tile, out var tileRef)
            && _tiles[tileRef.Tile.TypeId] is ContentTileDefinition { CFDifficultTerrain: { } cause } definition)
            level = Cost(cause, definition.CFGreaterDifficultTerrain, false);

        var anchored = _map.GetAnchoredEntities(grid, gridComp, tile);
        while (level < 2 && anchored.MoveNext(out var entry))
        {
            if (TryComp(entry.Value, out CFDifficultTerrainComponent? terrain))
                level = Math.Max(level, Cost(terrain.Cause, terrain.Greater, terrain.Magical));
        }
        return level;
    }

    private int Count(EntityUid uid, CFTerrainWalkerComponent? walker, CFTerrainCause cause, bool greater, bool magical)
    {
        var level = greater ? 2 : 1;
        if (TryComp(uid, out CFCompanionComponent? companion) && companion.Summoner.IsValid()
            && TryComp(companion.Summoner, out CFCompanionSupportComponent? support) && support.Pet == uid)
        {
            var benefits = EntityManager.System<CFCompanionSupportSystem>();
            if (!magical && cause == CFTerrainCause.Plants && benefits.Helps(companion.Summoner, CFSupportAid.Foliage))
                return 0;
            if (benefits.Helps(companion.Summoner, CFSupportAid.Terrain))
                return level - 1;
        }

        if (walker != null && (walker.Ignores.Contains(cause) || walker.GearIgnores.Contains(cause) || !magical && walker.IgnoresNonMagical.Contains(cause))
            || HasComp<CFMountComponent>(uid) && TryComp(uid, out CFCompanionComponent? pet)
            && pet.PetId.Length > 0 && TryComp(pet.Summoner, out CFAcclimatedMountComponent? acclimated)
            && Array.IndexOf(acclimated.Causes, cause) >= 0)
            level--;

        return level;
    }

    [SubscribeLocalEvent]
    private void OnRefreshSpeed(Entity<CFTerrainWalkerComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (!MathHelper.CloseTo(ent.Comp.Multiplier, 1f))
            args.ModifySpeed(ent.Comp.Multiplier, ent.Comp.Multiplier);
    }

    [SubscribeLocalEvent]
    private void OnState(Entity<CFTerrainWalkerComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        _speed.RefreshMovementSpeedModifiers(ent.Owner);
    }
}
