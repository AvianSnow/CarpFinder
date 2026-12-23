using System.Numerics;
using Content.Shared.ActionBlocker;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Spells;
using Content.Shared.CF.Terrain;
using Content.Shared.Interaction;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee.Components;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;

namespace Content.Shared.CF.Actions;

/// <summary>Two paid Strides. Track actual travel, including detours, before resolving the single melee attack.</summary>
[RegisterComponent]
public sealed partial class CFSuddenChargeComponent : Component
{
    public EntityUid Target;
    public MapCoordinates Previous;
    public float StridesLeft = 2f;
    public float TilesPerStride;
    public TimeSpan Expires;
    public Vector2 Direction;
}

public sealed partial class CFActivitySystem
{
    [Dependency] private CFSizeSystem _sizes = default!;
    [Dependency] private CFWeaponSystem _weapons = default!;
    [Dependency] private CFArmorSystem _armor = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;

    private float ChargeStride(EntityUid user)
    {
        if (!TryComp(user, out CFCombatantComponent? combat))
            return 0f;

        var terrain = CompOrNull<CFTerrainWalkerComponent>(user);
        var feet = combat.SpeedFeet;
        if (_flight.CanFly(user) && combat.FlySpeedFeet > 0)
            feet = combat.FlySpeedFeet;
        else if (terrain is { Water: CFWaterState.Swimming or CFWaterState.Submerged })
            feet = terrain.ActiveSwimFeet;

        if (feet <= 0)
            return 0f;

        feet = Math.Max(CFArmorSystem.MinimumSpeedFeet,
            feet + _armor.SpeedPenalty(user) + _bonuses.Total(user, CFBonusStat.Speed));
        return feet / CFMelee.FeetPerTile * (terrain?.Multiplier ?? 1f);
    }

    private bool ChargePath(EntityUid user, EntityUid target, out Vector2 delta, out float reach)
    {
        delta = default;
        reach = 0f;
        if (user == target || TerminatingOrDeleted(target) || !_mobState.IsAlive(user) || !_mobState.IsAlive(target)
            || !_factions.CanHarm(user, target) || _conditions.IsCharmedAgainst(user, target)
            || _conditions.CannotActHostile(user) || _conditions.IsProne(user)
            || CompOrNull<CFConditionComponent>(user) is { Grabbed: true } or { Immobilized: true }
            || CompOrNull<CFConditionComponent>(user)?.ForcedMovementUntil > _timing.CurTime
            || CompOrNull<CFBattleFormComponent>(user)?.NoStrikes == true || !_blocker.CanMove(user)
            || HasComp<ThrownItemComponent>(user)
            || !TryComp(user, out PhysicsComponent? body) || body.BodyType == BodyType.Static
            || !_strikes.TryMeleeWeapon(user, out _, out var weapon)
            || HasComp<MeleeRequiresWieldComponent>(weapon) && CompOrNull<WieldableComponent>(weapon)?.Wielded != true)
            return false;

        var here = _transform.GetMapCoordinates(user);
        var there = _transform.GetMapCoordinates(target);
        if (here.MapId != there.MapId)
            return false;

        delta = there.Position - here.Position;
        reach = _sizes.ReachTo(user, target, _weapons.ReachFeet(weapon));
        return delta.Length() <= 2 * ChargeStride(user) + reach
               && _interaction.InRangeUnobstructed(user, target, delta.Length() + 0.1f)
               && _effects.CanReachCreature(user, here, target);
    }

    private bool CanStartCharge(EntityUid user, EntityUid target)
    {
        return !HasComp<CFSuddenChargeComponent>(user) && _actions.CanFlourish(user)
               && _actions.CanAffordActions(user, 2) && ChargeStride(user) > 0f
               && ChargePath(user, target, out _, out _);
    }

    private bool StartCharge(EntityUid user, EntityUid target)
    {
        if (!CanStartCharge(user, target))
            return false;

        // CFRadialSlot and CFFlourish pay and mark the activity on ActionPerformed.
        var charge = EnsureComp<CFSuddenChargeComponent>(user);
        charge.Target = target;
        charge.Previous = _transform.GetMapCoordinates(user);
        charge.TilesPerStride = ChargeStride(user);
        charge.Expires = _timing.CurTime + CFBonusSystem.Round;
        return true;
    }

    private void UpdateCharges(float frameTime)
    {
        if (frameTime <= 0f)
            return;

        var query = EntityQueryEnumerator<CFSuddenChargeComponent>();
        while (query.MoveNext(out var user, out var charge))
        {
            var target = charge.Target;
            var here = _transform.GetMapCoordinates(user);
            if (here.MapId != charge.Previous.MapId || _timing.CurTime >= charge.Expires
                || !ChargePath(user, target, out var delta, out var reach))
            {
                EndCharge(user, charge);
                continue;
            }

            var distance = Vector2.Distance(here.Position, charge.Previous.Position);
            charge.StridesLeft -= distance / charge.TilesPerStride;
            charge.Previous = here;
            charge.TilesPerStride = ChargeStride(user);
            var remaining = charge.StridesLeft * charge.TilesPerStride;
            var gap = delta.Length() - reach;
            if (charge.TilesPerStride <= 0f || charge.StridesLeft < -0.001f || remaining + 0.001f < gap)
            {
                EndCharge(user, charge);
                continue;
            }

            if (gap <= 0f)
            {
                EndCharge(user, charge);
                if (_strikes.TryMeleeWeapon(user, out var stats, out var weapon))
                    _strikes.PerformStrike(user, target, stats, weapon, melee: true);
                continue;
            }

            // Physics handles collision. Never throw the user, which would bypass movement reactions.
            // Friction can round the last step down forever at exactly two Strides.
            // Allow sub-millimeter rounding in movement, but never extend Strike reach.
            var travel = Math.Min(remaining + 0.0005f, gap + 0.05f);
            var speed = Math.Min(2f * charge.TilesPerStride, travel / frameTime);
            charge.Direction = Vector2.Normalize(delta);
            _physics.SetLinearVelocity(user, charge.Direction * speed);
        }
    }

    private void EndCharge(EntityUid user, CFSuddenChargeComponent charge)
    {
        // Preserve external impulses, particularly a Shove that interrupted the advance.
        if (TryComp(user, out PhysicsComponent? body) && body.BodyType != BodyType.Static
            && !HasComp<ThrownItemComponent>(user)
            && !(CompOrNull<CFConditionComponent>(user)?.ForcedMovementUntil > _timing.CurTime))
        {
            var forward = Vector2.Dot(body.LinearVelocity, charge.Direction);
            if (forward > 0)
                _physics.SetLinearVelocity(user, body.LinearVelocity - charge.Direction * forward, body: body);
        }

        RemCompDeferred<CFSuddenChargeComponent>(user);
    }
}
