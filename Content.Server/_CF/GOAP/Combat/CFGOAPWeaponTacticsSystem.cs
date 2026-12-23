using System.Numerics;
using Content.Server.CF.Combat;
using Content.Server.CF.GOAP.Steering;
using Content.Server.CF.GOAP.Tactics;
using Content.Server.Hands.Systems;
using Content.Shared.ActionBlocker;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Cover;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Factions;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server.CF.GOAP.Combat;

[RegisterComponent]
public sealed partial class CFJavelinThrowerComponent : Component;

/// <summary>Opening and reload decisions for creatures using the ordinary Strike and Shoot steps.</summary>
public sealed partial class CFGOAPWeaponTacticsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private CFArrowSupplySystem _supply = default!;
    [Dependency] private CFGOAPSteeringSystem _steering = default!;
    [Dependency] private CFGOAPTacticsSystem _tactics = default!;
    [Dependency] private CFCoverSystem _cover = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFStealthSystem _stealth = default!;
    [Dependency] private CFGOAPPackSystem _pack = default!;
    [Dependency] private HandsSystem _hands = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;

    private bool CanAttack(EntityUid uid, EntityUid target)
    {
        return !HasComp<ActorComponent>(uid) && !TerminatingOrDeleted(target)
            && _mobs.IsAlive(uid) && _mobs.IsAlive(target) && !_conditions.CannotActHostile(uid)
            && !_conditions.IsCharmedAgainst(uid, target) && _factions.CanHarm(uid, target)
            && !_stealth.IsUnseenBy(target, uid);
    }

    public void PrepareAmbush(EntityUid uid, EntityUid target)
    {
        if (!HasComp<CFBanditAmbushComponent>(uid) || !CanAttack(uid, target)
            || EntityManager.System<CFFightSystem>().IsFighting(uid) || _stealth.IsUnseenBy(uid, target)
            || !_actions.CanAffordActions(uid, 2) || !_interaction.InRangeUnobstructed(uid, target, 6f)
            || _stealth.CoverBonus(uid, target) <= 0 && !_stealth.IsConcealed(uid, target))
            return;

        _stealth.TryHide(uid);
    }

    /// <summary>Use the first range increment, then close when out of ammunition or caught in melee.</summary>
    public bool CanThrow(EntityUid uid, EntityUid target, out EntityUid javelin)
    {
        javelin = default;
        if (!HasComp<CFJavelinThrowerComponent>(uid) || !CanAttack(uid, target)
            || EntityManager.System<CFSizeSystem>().InReach(uid, target))
            return false;

        foreach (var held in _hands.EnumerateHeld(uid))
        {
            if (MetaData(held).EntityPrototype?.ID == "CFJavelin")
            {
                javelin = held;
                break;
            }
        }

        if (!javelin.IsValid())
        {
            if (!_pack.TryGetPack(uid, out var pack)
                || _hands.CountFreeHands(uid) == 0 && CompOrNull<WieldableComponent>(_hands.GetActiveItem(uid))?.Wielded != true)
                return false;

            foreach (var item in pack.Comp.Container.ContainedEntities)
            {
                if (MetaData(item).EntityPrototype?.ID == "CFJavelin")
                {
                    javelin = item;
                    break;
                }
            }
        }

        if (!javelin.IsValid())
            return false;
        var range = EntityManager.System<CFWeaponSystem>().ThrownIncrement(javelin) / CFMelee.FeetPerTile;
        return range > 0 && _interaction.InRangeUnobstructed(uid, target, range);
    }

    public bool TryThrow(EntityUid uid, EntityUid target)
    {
        if (!CanThrow(uid, target, out var item))
            return false;

        var previous = _hands.GetActiveHand(uid);
        if (!_hands.IsHolding(uid, item))
        {
            if (!_actions.CanAffordActions(uid, 2))
                return false;

            if (_hands.CountFreeHands(uid) == 0 && _hands.GetActiveItem(uid) is { } weapon
                && !EntityManager.System<SharedWieldableSystem>().TryUnwield(weapon, uid))
                return false;

            if (!_pack.TryRetrieve(uid, item))
                return false;
            _actions.TrySpendActions(uid, 1);
        }

        if (!_actions.CanAffordActions(uid, 1) || !_hands.IsHolding(uid, item, out var hand))
            return false;

        _hands.TrySetActiveHand(uid, hand);
        try
        {
            // BeforeThrowEvent pays for the Strike. The physical hit resolves damage and MAP.
            return _hands.GetActiveItem(uid) == item && _hands.ThrowHeldItem(uid, Transform(target).Coordinates)
                && !_hands.IsHolding(uid, item);
        }
        finally
        {
            _hands.TrySetActiveHand(uid, previous);
        }
    }

    public void RunningReload(EntityUid uid, CFGOAPRangedComponent ranged, EntityUid weapon)
    {
        if (!_supply.HasReload(uid, weapon) || !_actions.CanAffordActions(uid, 1)
            || !CanAttack(uid, ranged.Target))
            return;

        var here = _transform.GetMapCoordinates(uid);
        var now = _timing.CurTime;
        if (ranged.ReloadSpot == null && _blocker.CanMove(uid) && !_conditions.IsProne(uid)
            && !_conditions.Has(uid, CFConditionKind.Immobilized))
        {
            // Prefer a short Stride to cover. On open ground sidestep along a clear line of fire.
            if (_tactics.TryCoverSpot(uid, ranged.Target, out var shelter, out _))
                ranged.ReloadSpot = shelter;
            else
                ranged.ReloadSpot = Sidestep(uid, ranged.Target, here);

            if (ranged.ReloadSpot is { } destination)
            {
                ranged.ReloadDeadline = now + TimeSpan.FromSeconds(1.5);
                _steering.MoveTo(uid, destination, CFGOAPFeltMobs.Ignore);
            }
        }

        if (ranged.ReloadSpot is { } spot && now < ranged.ReloadDeadline
            && Vector2.DistanceSquared(here.Position, spot) > 0.35f * 0.35f)
            return;

        // A blocked or immobile archer can still spend one action on an ordinary reload.
        _steering.Hold(uid);
        ranged.ReloadSpot = null;
        _supply.TryRunningReload(uid, weapon);
    }

    private Vector2? Sidestep(EntityUid uid, EntityUid target, MapCoordinates here)
    {
        var foe = _transform.GetMapCoordinates(target);
        var away = here.Position - foe.Position;
        if (away.LengthSquared() < 0.01f)
            return null;

        var side = Vector2.Normalize(new Vector2(-away.Y, away.X));
        for (var sign = 1; sign >= -1; sign -= 2)
        {
            var spot = new MapCoordinates(here.Position + side * sign, here.MapId);
            if (_steering.IsWalkable(uid, spot) && _cover.ClearLine(here, spot, uid)
                && _cover.ClearLine(foe, spot, uid, target))
                return spot.Position;
        }
        return null;
    }
}
