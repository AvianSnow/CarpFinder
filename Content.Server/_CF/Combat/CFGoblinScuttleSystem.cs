using System.Numerics;
using Content.Server.CF.GOAP.Steering;
using Content.Shared.ActionBlocker;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Terrain;
using Content.Shared.CF.Traits;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server.CF.Combat;

/// <summary>Monster Core's Goblin Scuttle requires a goblin ally, unlike the ancestry feat.</summary>
[RegisterComponent]
public sealed partial class CFGoblinScuttleComponent : Component;

/// <summary>Only movers that actually changed position can trigger an adjacent goblin's reaction.</summary>
[RegisterComponent]
public sealed partial class CFGoblinMoveComponent : Component
{
    public TimeSpan LastMove;
}

public sealed partial class CFGoblinScuttleSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFReactionSystem _reactions = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private CFStealthSystem _stealth = default!;
    [Dependency] private CFTerrainSystem _terrain = default!;

    private static readonly TimeSpan StopDelay = TimeSpan.FromSeconds(0.1);

    [SubscribeLocalEvent]
    private void OnMove(Entity<CFTraitComponent> ent, ref MoveEvent args)
    {
        if (!ent.Comp.HasTrait("Goblin") || !TryComp(ent, out InputMoverComponent? input)
            || args.OldPosition == args.NewPosition
            || !input.HasDirectionalMovement && CompOrNull<CFGOAPSteeringComponent>(ent)?.Moving != true
            || Forced(ent))
            return;

        EnsureComp<CFGoblinMoveComponent>(ent).LastMove = _timing.CurTime;
    }

    private bool Forced(EntityUid uid)
    {
        return TryComp(uid, out CFConditionComponent? cond)
            && (cond.Grabbed || _timing.CurTime < cond.ForcedMovementUntil);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<CFGoblinMoveComponent>();
        while (query.MoveNext(out var mover, out var motion))
        {
            if (_timing.CurTime < motion.LastMove + StopDelay)
                continue;

            RemCompDeferred<CFGoblinMoveComponent>(mover);
            if (Forced(mover) || !_mobs.IsAlive(mover))
                continue;

            foreach (var (goblin, _) in _lookup.GetEntitiesInRange<CFGoblinScuttleComponent>(
                         Transform(mover).Coordinates, CFMelee.MeleeRange))
                TryScuttle(goblin, mover);
        }
    }

    /// <summary>Only spend the reaction if a legal Step closes the gap to a visible enemy.</summary>
    public bool TryScuttle(EntityUid goblin, EntityUid ally)
    {
        if (goblin == ally || !HasComp<CFGoblinScuttleComponent>(goblin)
            || CompOrNull<CFTraitComponent>(ally)?.HasTrait("Goblin") != true
            || !_mobs.IsAlive(goblin) || !_mobs.IsAlive(ally) || Forced(ally) || Forced(goblin)
            || _factions.GetAlliance(goblin, ally) != CFAlliance.Party
            || !TryComp(goblin, out CFCombatOptionsComponent? options)
            || !CFReactions.CanSpend(options, CFReactions.Granted)
            || _conditions.Incapacitated(goblin) || _conditions.IsProne(goblin)
            || _conditions.Has(goblin, CFConditionKind.Immobilized)
            || _conditions.Has(goblin, CFConditionKind.Restrained)
            || !_blocker.CanMove(goblin) || !_terrain.CanStep(goblin)
            || Transform(goblin).GridUid is not { } grid || !TryComp(grid, out MapGridComponent? map))
            return false;

        var here = _transform.GetMapCoordinates(goblin);
        var there = _transform.GetMapCoordinates(ally);
        if (here.MapId != there.MapId || Vector2.Distance(here.Position, there.Position) > CFMelee.MeleeRange
            || !_interaction.InRangeUnobstructed(goblin, ally, CFMelee.MeleeRange))
            return false;

        var nearest = 6f;
        var direction = Vector2.Zero;
        foreach (var (foe, _) in _lookup.GetEntitiesInRange<CFCombatantComponent>(here, nearest))
        {
            var offset = _transform.GetWorldPosition(foe) - here.Position;
            var distance = offset.Length();
            if (distance >= nearest || !_mobs.IsAlive(foe)
                || _factions.GetAlliance(goblin, foe) != CFAlliance.Opposition
                || _stealth.Detection(foe, goblin) != CFDetection.Observed
                || !_interaction.InRangeUnobstructed(goblin, foe, distance + 0.1f))
                continue;

            nearest = distance;
            direction = offset;
        }

        if (direction == Vector2.Zero || nearest < 1.8f)
            return false;

        var destination = new MapCoordinates(here.Position + Vector2.Normalize(direction), here.MapId);
        var tile = _maps.WorldToTile(grid, map, destination.Position);
        if (!_maps.TryGetTileRef(grid, map, tile, out var floor) || floor.Tile.IsEmpty
            || _terrain.PathLevel(goblin, grid, map, tile, individual: true) > 0
            || !_interaction.InRangeUnobstructed(goblin, destination, 1.1f))
            return false;

        foreach (var (other, _) in _lookup.GetEntitiesInRange<CFCombatantComponent>(destination, 0.8f))
        {
            if (other != goblin && Vector2.Distance(_transform.GetWorldPosition(other), destination.Position) < 0.8f)
                return false;
        }

        CFReactions.Spend(options, CFReactions.Granted);
        Dirty(goblin, options);
        EnsureComp<CFActionPoolComponent>(goblin);
        _reactions.CoverSteps(goblin, 0.25f);
        _transform.SetMapCoordinates(goblin, destination);
        _popup.PopupEntity(Loc.GetString("cf-feat-goblin-scuttle"), goblin);
        return true;
    }
}
