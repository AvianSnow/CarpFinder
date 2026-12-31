using System.Numerics;
using Content.Shared.ActionBlocker;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Spells;
using Content.Shared.CF.Terrain;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee.Components;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;

namespace Content.Shared.CF.Actions;

/// <summary>Track actual travel for Sudden Charge and Barreling Charge before resolving the melee attack.</summary>
[RegisterComponent]
public sealed partial class CFSuddenChargeComponent : Component
{
    public EntityUid Target;
    public MapCoordinates Previous;
    public float StridesLeft = 2f;
    public float TilesPerStride;
    public TimeSpan Expires;
    public Vector2 Direction;
    public HashSet<EntityUid>? Passed;
    public int AthleticsDie;
    public int AthleticsTotal;
}

public sealed partial class CFActivitySystem
{
    [Dependency] private CFSizeSystem _sizes = default!;
    [Dependency] private CFWeaponSystem _weapons = default!;
    [Dependency] private CFArmorSystem _armor = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;

    private float ChargeStride(EntityUid user, bool groundOnly = false)
    {
        if (!TryComp(user, out CFCombatantComponent? combat))
            return 0f;

        var terrain = CompOrNull<CFTerrainWalkerComponent>(user);
        var feet = combat.SpeedFeet;
        if (!groundOnly && _flight.CanFly(user) && _flight.FlyFeet(user, combat) > 0)
            feet = _flight.FlyFeet(user, combat);
        else if (terrain is { Water: CFWaterState.Swimming or CFWaterState.Submerged })
            feet = groundOnly ? 0 : terrain.ActiveSwimFeet;

        if (feet <= 0)
            return 0f;

        feet = Math.Max(CFArmorSystem.MinimumSpeedFeet,
            feet + _armor.SpeedPenalty(user) + _bonuses.Total(user, CFBonusStat.Speed));
        return feet / CFMelee.FeetPerTile * (terrain?.Multiplier ?? 1f);
    }

    private bool CanAdvance(EntityUid user)
    {
        return _mobState.IsAlive(user) && !_conditions.IsProne(user)
            && CompOrNull<CFConditionComponent>(user) is not ({ Grabbed: true } or { Immobilized: true })
            && !(CompOrNull<CFConditionComponent>(user)?.ForcedMovementUntil > _timing.CurTime)
            && _blocker.CanMove(user) && !HasComp<ThrownItemComponent>(user)
            && TryComp(user, out PhysicsComponent? body) && body.BodyType != BodyType.Static;
    }

    private bool AdvanceTarget(EntityUid user, EntityUid target, out Vector2 delta)
    {
        delta = default;
        if (user == target || TerminatingOrDeleted(target) || !_mobState.IsAlive(target)
            || !_factions.CanHarm(user, target) || _conditions.IsCharmedAgainst(user, target)
            || _conditions.CannotActHostile(user) || !CanAdvance(user))
            return false;

        var here = _transform.GetMapCoordinates(user);
        var there = _transform.GetMapCoordinates(target);
        if (here.MapId != there.MapId)
            return false;

        delta = there.Position - here.Position;
        return _interaction.InRangeUnobstructed(user, target, delta.Length() + 0.1f)
               && _effects.CanReachCreature(user, here, target);
    }

    private bool ChargePath(EntityUid user, EntityUid target, out Vector2 delta, out float reach)
    {
        reach = 0f;
        if (!AdvanceTarget(user, target, out delta)
            || CompOrNull<CFBattleFormComponent>(user)?.NoStrikes == true
            || !_strikes.TryMeleeWeapon(user, out _, out var weapon)
            || HasComp<MeleeRequiresWieldComponent>(weapon) && CompOrNull<WieldableComponent>(weapon)?.Wielded != true)
            return false;

        reach = _sizes.ReachTo(user, target, _weapons.ReachFeet(weapon));
        return true;
    }

    private bool CanStartCharge(EntityUid user, EntityUid target, bool barreling)
    {
        var stride = ChargeStride(user);
        return stride > 0f && !HasComp<CFSuddenChargeComponent>(user) && !HasComp<CFDastardlyDashComponent>(user)
               && _actions.CanFlourish(user)
               && _actions.CanAffordActions(user, 2)
               && (!barreling || CFDefense.CanAttemptTrainedAction(_prototypes, Comp<CFCombatantComponent>(user), "Athletics"))
               && ChargePath(user, target, out var delta, out var reach)
               && delta.Length() <= (barreling ? 1 : 2) * stride + reach;
    }

    private bool StartCharge(EntityUid user, EntityUid target, bool barreling)
    {
        if (!CanStartCharge(user, target, barreling))
            return false;

        // CFRadialSlot and CFFlourish pay and mark the activity on ActionPerformed.
        var charge = EnsureComp<CFSuddenChargeComponent>(user);
        charge.Target = target;
        charge.StridesLeft = barreling ? 1f : 2f;
        charge.Passed = barreling ? new() : null;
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
            if (charge.Passed != null && !CanBarrelThrough(user, charge, speed * frameTime))
            {
                _popup.PopupEntity(Loc.GetString("cf-act-barreling-stopped"), user, user);
                EndCharge(user, charge);
                continue;
            }
            _physics.SetLinearVelocity(user, charge.Direction * speed);
        }
    }

    private bool CanBarrelThrough(EntityUid user, CFSuddenChargeComponent charge, float step)
    {
        var here = charge.Previous;
        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(here, step + 2f))
        {
            var enemy = mob.Owner;
            if (enemy == user || enemy == charge.Target || charge.Passed!.Contains(enemy)
                || !HasComp<CFCombatantComponent>(enemy) || !_mobState.IsAlive(enemy) || !_factions.CanHarm(user, enemy))
                continue;

            var offset = _transform.GetMapCoordinates(enemy).Position - here.Position;
            var ahead = Vector2.Dot(offset, charge.Direction);
            var radius = _sizes.SpaceRadius(enemy);
            if (ahead <= 0 || (offset - charge.Direction * Math.Min(ahead, step)).LengthSquared() > radius * radius)
                continue;

            // Check only enemies actually encountered. The first check consumes Aid and any reroll once.
            var dc = 10 + _conditions.DefenseModifier(enemy, CFDefenseType.Fortitude);
            var degree = charge.AthleticsDie == 0
                ? _conditions.RollSkillAgainst(user, "Athletics", CFAbility.Strength, dc, out charge.AthleticsTotal, out charge.AthleticsDie, against: enemy)
                : CFDegrees.DegreeOfSuccess(charge.AthleticsDie, charge.AthleticsTotal - charge.AthleticsDie, dc);
            if (degree is not (CFDegree.Success or CFDegree.CriticalSuccess))
                return false;
            charge.Passed.Add(enemy);
        }

        return true;
    }

    private void EndCharge(EntityUid user, CFSuddenChargeComponent charge)
    {
        StopAdvance(user, charge.Direction);
        RemCompDeferred<CFSuddenChargeComponent>(user);
    }

    private void StopAdvance(EntityUid user, Vector2 direction)
    {
        // Preserve external impulses, particularly a Shove that interrupted the advance.
        if (TryComp(user, out PhysicsComponent? body) && body.BodyType != BodyType.Static
            && !HasComp<ThrownItemComponent>(user)
            && !(CompOrNull<CFConditionComponent>(user)?.ForcedMovementUntil > _timing.CurTime))
        {
            var forward = Vector2.Dot(body.LinearVelocity, direction);
            if (forward > 0)
                _physics.SetLinearVelocity(user, body.LinearVelocity - direction * forward, body: body);
        }
    }
}
