using System.Linq;
using Content.Shared.ActionBlocker;
using Content.Shared.CF.Afflictions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Random;

namespace Content.Shared.CF.Combat;

public sealed partial class CFMonsterShotSystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private CFStrikeSystem _strikes = default!;
    [Dependency] private CFSizeSystem _sizes = default!;

    // One tongue cannot grab a second creature while still attached to its first.
    private bool HasTether(EntityUid holder)
    {
        var query = EntityQueryEnumerator<CFTetheredComponent, CFConditionComponent>();
        while (query.MoveNext(out _, out _, out var condition))
        {
            if (condition.Grabbed && condition.Grabber == holder)
                return true;
        }

        return false;
    }

    [SubscribeLocalEvent]
    private void OnCutVerbs(Entity<CFConditionComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!_net.IsServer || !args.CanInteract || ent.Comp.Grabber is not { } holder
            || !CanCut(args.User, ent, holder, out _))
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString(HasComp<CFStickyHoldComponent>(holder) ? "cf-cut-web" : "cf-cut-tongue"),
            Act = () => TryCut(user, ent, holder),
        });
    }

    private bool CanCut(EntityUid user, EntityUid captive, EntityUid holder, out CFStrikeWeaponStats weapon)
    {
        weapon = default;
        if (TerminatingOrDeleted(holder) || !_mobState.IsAlive(user)
            || !TryComp(captive, out CFConditionComponent? condition) || !condition.Grabbed || condition.Grabber != holder
            || !(CompOrNull<CFStickyHoldComponent>(holder)?.Held == captive || HasComp<CFTetheredComponent>(captive))
            || !_blocker.CanAttack(user) || !_strikes.TryMeleeWeapon(user, out weapon, out var item)
            || weapon.NeedsGrabbed || weapon.DamageType != "Slashing" && !weapon.Traits.Versatile.Contains("Slashing"))
            return false;

        if (user == captive)
            return true;

        var feet = EntityManager.System<CFWeaponSystem>().ReachFeet(item);
        var attacks = EntityManager.System<CFMonsterAttackSystem>();
        if (item == user && attacks.TryCurrent(user, out var attack))
            feet = attacks.ReachFeet(attack);

        return _sizes.InReach(user, captive, feet)
               && _interaction.InRangeUnobstructed(user, captive, _sizes.ReachTo(user, captive, feet));
    }

    /// <summary>A melee Strike against the binding, never against the captive. A miss still costs the action and MAP.</summary>
    public bool TryCut(EntityUid user, EntityUid captive, EntityUid holder)
    {
        if (!_net.IsServer || !CanCut(user, captive, holder, out var weapon)
            || !TryComp(user, out CFCombatantComponent? combat) || !TryComp(user, out CFAbilityScoreComponent? abilities)
            || !_pool.TrySpendActions(user, 1))
            return false;

        var web = CompOrNull<CFStickyHoldComponent>(holder);
        weapon = weapon with { DamageType = "Slashing" };
        var modifier = _strikes.RangedAttackModifier(user, holder, weapon);
        var degree = CFDegrees.DegreeOfSuccess(_random.Next(1, 21), modifier, web?.ArmorClass ?? 13);
        var damage = degree is CFDegree.Success or CFDegree.CriticalSuccess
            ? CFMelee.RollStrikeDamage(_random, weapon, CFMelee.DamageBonus(abilities, weapon, combat), degree == CFDegree.CriticalSuccess)
            : 0;

        if (web != null)
            web.HitPoints -= Math.Max(0, damage - web.Hardness);

        if (web != null ? web.HitPoints > 0 : damage < 2)
        {
            _popup.PopupEntity(Loc.GetString("cf-cut-hold-failed"), captive, user);
            return true;
        }

        if (web == null)
        {
            var week = EntityManager.System<CFAfflictionSystem>().WorldTime(7 * 24 * 60);
            foreach (var action in _actions.GetActions(holder))
            {
                if (CompOrNull<CFMonsterShotComponent>(action)?.Tongue == true)
                    _actions.SetCooldown(action.AsNullable(), week);
            }

            _popup.PopupEntity(Loc.GetString("cf-tongue-severed"), holder, holder);
        }

        _conditions.ReleaseGrab(captive);
        _popup.PopupEntity(Loc.GetString("cf-cut-hold-freed"), captive, user);
        return true;
    }
}
