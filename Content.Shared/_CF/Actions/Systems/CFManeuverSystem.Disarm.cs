using Content.Shared.Actions.Events;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Spells;
using Content.Shared.Hands;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Verbs;

namespace Content.Shared.CF.Actions;

[RegisterComponent]
public sealed partial class CFDisarmingTwistComponent : Component;

public sealed partial class CFManeuverSystem
{
    [Dependency] private CFStanceSystem _stances = default!;
    [Dependency] private CFStrikeSystem _strikes = default!;

    // Prefer the active hand, but changing the selected hand cannot hide an item from a Disarm.
    private EntityUid? DisarmItem(EntityUid target)
    {
        if (_hands.TryGetActiveItem(target, out var item) && !HasComp<VirtualItemComponent>(item.Value))
            return item;

        foreach (var held in _hands.EnumerateHeld(target))
        {
            if (!HasComp<VirtualItemComponent>(held))
                return held;
        }
        return null;
    }

    public bool CanDisarm(EntityUid user, EntityUid target, int extraReachFeet = 0)
    {
        if (!HasStats(user) || !IsEnemy(user, target) || !_mobState.IsAlive(user)
            || _conditions.CannotActHostile(user) || _conditions.IsCharmedAgainst(user, target)
            || !_sizes.CanManeuver(user, target, disarm: true) || DisarmItem(target) == null
            || !CFDefense.CanAttemptTrainedAction(_prototypes, Comp<CFCombatantComponent>(user), "Athletics"))
            return false;

        var reach = CFFlanking.DefaultReachFeet;
        if (_hands.TryGetActiveItem(user, out var held) && HasComp<CFMeleeWeaponComponent>(held.Value)
            && _weapons.Traits(held.Value).Disarm)
        {
            if (_activities.CanUseManeuverWeapon(held.Value))
                reach = _weapons.ReachFeet(held.Value) + extraReachFeet;
            else if (extraReachFeet > 0 || !CanUseLivingHair(user))
                return false;
        }
        else if (extraReachFeet > 0 || _hands.CountFreeHands(user) == 0 && !CanUseLivingHair(user))
            return false;

        return InReach(user, target, reach)
               && _interaction.InRangeUnobstructed(user, target, _sizes.ReachTo(user, target, reach) + 0.1f);
    }

    public bool TryDisarm(EntityUid user, EntityUid target)
    {
        if (!_net.IsServer || !CanDisarm(user, target) || !_actions.TrySpendActions(user, 1))
            return false;

        ResolveDisarm(user, target);
        return true;
    }

    public int DisarmBonus(EntityUid user, EntityUid target)
    {
        if (_conditions.GripPenalty(target, DisarmItem(target)) < 0)
            return 2;

        return CompOrNull<CFActiveStanceComponent>(user)?.InDisarmingStance == true ? 1 : 0;
    }

    public int DisarmAttackBonus(EntityUid user, out EntityUid? used, out bool agile)
    {
        var bonus = _activities.ManeuverBonus(user, t => t.Disarm, out used, out agile);
        return used == null && CanUseLivingHair(user) ? HairBonus(user, out agile) : bonus;
    }

    /// <summary>One already-paid Athletics attack, including the weapon's potency, MAP and failure option.</summary>
    public void ResolveDisarm(EntityUid user, EntityUid target)
    {
        var item = DisarmItem(target);
        var bonus = DisarmAttackBonus(user, out var used, out var agile);
        var degree = _conditions.RollSkill(user, target, "Athletics", CFAbility.Strength, CFDefenseType.Reflex,
            attackTrait: true, itemBonus: bonus, map: CFAttackMap.Count, agile: agile, disarm: true);
        if (degree == CFDegree.CriticalFailure && TrySacrificeWeapon(user, used))
            degree = CFDegree.Failure;

        if (degree.IsSuccess())
            DisarmHit(user, target, item, degree);
        else if (degree == CFDegree.CriticalFailure)
            _conditions.SetOffGuardAll(user, 6f);
        else
            _popup.PopupEntity(Loc.GetString("cf-act-disarm-fail"), user, user);
    }

    private void DisarmHit(EntityUid user, EntityUid target, EntityUid? item, CFDegree degree)
    {
        if (item is not { } held || !_hands.IsHolding(target, held))
            return;

        if (degree == CFDegree.CriticalSuccess)
        {
            if (!_hands.TryDrop(target, held, checkActionBlocker: false))
                return;
            _popup.PopupEntity(Loc.GetString("cf-act-disarm-drop"), target);
        }
        else
        {
            _conditions.Ensure(target).LoosenedItems.Add(held);
            _popup.PopupEntity(Loc.GetString("cf-act-disarm"), target);
            _popup.PopupEntity(Loc.GetString("cf-disarming-loose"), target, target);
        }
        _conditions.GainDisarmPanache(user);
    }

    [SubscribeLocalEvent]
    private void OnReleaseGrip(Entity<CFConditionComponent> ent, ref DidUnequipHandEvent args)
    {
        ent.Comp.LoosenedItems.Remove(args.Unequipped);
    }

    [SubscribeLocalEvent]
    private void OnGripVerbs(Entity<CFConditionComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!_net.IsServer || args.User != ent.Owner || !args.CanInteract || !args.CanAccess)
            return;

        foreach (var item in ent.Comp.LoosenedItems)
        {
            if (!_hands.IsHolding(ent.Owner, item))
                continue;

            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString("cf-disarming-regrip", ("item", MetaData(item).EntityName)),
                Act = () => TryRegrip(ent.Owner, item),
            });
        }
    }

    public bool TryRegrip(EntityUid user, EntityUid item)
    {
        if (!_net.IsServer || !_mobState.IsAlive(user) || _conditions.Incapacitated(user)
            || _conditions.Has(user, CFConditionKind.Restrained) || !_hands.IsHolding(user, item)
            || !TryComp(user, out CFConditionComponent? grip) || !grip.LoosenedItems.Contains(item)
            || !_actions.TrySpendActions(user, 1))
            return false;

        _strikes.ReactiveStrike(user);
        if (!_mobState.IsAlive(user) || _conditions.DisruptsManipulation(user))
            return false;
        return grip.LoosenedItems.Remove(item);
    }

    private string? TwistFailure(EntityUid user, EntityUid target)
    {
        if (CompOrNull<CFActionPoolComponent>(user) is not { MapAttacks: > 0 })
            return "cf-strike-action-needs-press";
        if (!_stances.TryDuelingWeapon(user, out var weapon))
            return "cf-disarming-needs-weapon";
        var reach = _weapons.ReachFeet(weapon);
        if (!HasStats(user) || !_mobState.IsAlive(user) || !IsEnemy(user, target)
            || _conditions.CannotActHostile(user) || _conditions.IsCharmedAgainst(user, target)
            || _conditions.IsConfused(user) || HasComp<CFBattleFormComponent>(user)
            || _stances.Current(user)?.OnlyStanceStrikes == true || !InReach(user, target, reach)
            || !_interaction.InRangeUnobstructed(user, target, _sizes.ReachTo(user, target, reach) + 0.1f))
            return "cf-act-cannot-target";
        return null;
    }

    [SubscribeLocalEvent]
    private void OnTwistAttempt(Entity<CFDisarmingTwistComponent> ent, ref ActionAttemptEvent args)
    {
        if (_net.IsServer && args.Target is { } target && TwistFailure(args.User, target) is { } reason)
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString(reason);
        }
    }

    public int TwistBonus(EntityUid user)
    {
        if (CompOrNull<CFActiveStanceComponent>(user)?.InDisarmingStance != true
            || TryComp(user, out CFConditionComponent? aid) && aid.AidBonus > 0 && aid.AidUntil > _timing.CurTime)
            return 0;

        return _bonuses.Total(user, CFBonusStat.AttackRoll, circumstanceFloor: 1)
               - _bonuses.Total(user, CFBonusStat.AttackRoll);
    }

    [SubscribeLocalEvent]
    private void OnTwist(Entity<CFDisarmingTwistComponent> ent, ref CFActivityTargetEvent args)
    {
        if (args.Handled)
            return;
        if (!_net.IsServer)
        {
            args.Handled = true;
            return;
        }

        var user = args.Performer;
        var target = args.Target;
        if (TwistFailure(user, target) != null || !_actions.CanAffordActions(user, 1)
            || !_stances.TryDuelingWeapon(user, out var weapon) || !_weapons.TryStats(weapon, out var stats))
            return;

        // Twist applies the Strike's degree to the item. There is no second roll, action cost or MAP stage.
        args.Handled = true;
        var item = DisarmItem(target);
        _strikes.PerformStrike(user, target, stats, weapon, melee: true, attackPenalty: TwistBonus(user),
            resolved: (degree, _) => ResolveTwist(user, target, item, degree));
    }

    /// <summary>The failed Press opens the target only for the remainder of the attacker's turn.</summary>
    public void ResolveTwist(EntityUid user, EntityUid target, EntityUid? item, CFDegree degree)
    {
        if (!_net.IsServer || TerminatingOrDeleted(target))
            return;

        if (degree.IsSuccess())
            DisarmHit(user, target, item, degree);
        else if (degree == CFDegree.Failure)
        {
            _conditions.Ensure(user).TwistTargets.Add(target);
            _conditions.Ensure(target).TwistUntil[user] = _timing.CurTime + CFBonusSystem.Round;
        }
    }
}
