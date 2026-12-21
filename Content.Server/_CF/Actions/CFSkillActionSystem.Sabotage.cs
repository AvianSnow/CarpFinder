using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.Verbs;

namespace Content.Server.CF.Actions;

public sealed partial class CFSkillActionSystem
{
    private void AddSabotageVerbs(EntityUid user, EntityUid target, GetVerbsEvent<InteractionVerb> args)
    {
        if (CompOrNull<CFCombatOptionsComponent>(user)?.Sabotage != true || !CanReachPockets(user, target))
            return;

        var weapons = EntityManager.System<CFWeaponSystem>();
        foreach (var item in _hands.EnumerateHeld(target))
        {
            if (!TryComp(item, out CFRangedWeaponComponent? ranged) || weapons.MechanismHardness(item) == 0
                || ranged.SabotageImmune.Contains(user) || weapons.BrokenMechanism((item, ranged)))
                continue;

            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString("cf-sabotage", ("item", item)),
                Act = () => Sabotage(user, target, item),
            });
        }
    }

    /// <summary>A critical failure protects the item, even if it changes hands.</summary>
    public CFDegree? Sabotage(EntityUid user, EntityUid target, EntityUid item)
    {
        var weapons = EntityManager.System<CFWeaponSystem>();
        if (CompOrNull<CFCombatOptionsComponent>(user)?.Sabotage != true || !CanReachPockets(user, target)
            || !_hands.IsHolding(target, item) || !TryComp(item, out CFRangedWeaponComponent? ranged)
            || ranged.SabotageImmune.Contains(user) || weapons.BrokenMechanism((item, ranged)))
            return null;

        var hardness = weapons.MechanismHardness(item);
        if (hardness == 0 || !NeedsTrained(user, "Thievery") || !_actions.TrySpendActions(user, 1, stealthy: true)
            || _conditions.DisruptsManipulation(user))
            return null;

        var level = Comp<CFCombatantComponent>(user).Level;
        var degree = _conditions.RollSkill(user, target, "Thievery", CFAbility.Dexterity, CFDefenseType.Reflex);
        if (Comp<CFCombatantComponent>(target).Level > level)
            degree = CFDegrees.Worsen(degree);

        if (!degree.IsSuccess())
        {
            var key = "cf-sabotage-fail";
            if (degree == CFDegree.CriticalFailure)
            {
                ranged.SabotageImmune.Add(user);
                key = "cf-sabotage-immune";
            }
            _popup.PopupEntity(Loc.GetString(key), user, user);
            return degree;
        }

        var bonus = CFSkills.ProficiencyBonus(level, Rank(user, "Thievery"));
        var damage = Math.Max(0, bonus * (degree == CFDegree.CriticalSuccess ? 4 : 2) - hardness);
        damage = Math.Min(damage, 2 * hardness - ranged.MechanismDamage);
        ranged.MechanismDamage += damage;
        Dirty(item, ranged);
        _popup.PopupEntity(Loc.GetString("cf-sabotage-damage", ("item", item), ("damage", damage)), target);
        return degree;
    }

    [SubscribeLocalEvent]
    private void OnMechanismVerbs(Entity<CFRangedWeaponComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        var user = args.User;
        if (!args.CanAccess || !args.CanInteract || ent.Comp.MechanismDamage == 0
            || !HasComp<CFCombatantComponent>(user))
            return;

        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("cf-skill-repair"),
            Act = () => StartRepair(user, ent),
        });
    }

    [SubscribeLocalEvent]
    private void OnMechanismRepaired(Entity<CFRangedWeaponComponent> ent, ref CFRepairDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || ent.Comp.MechanismDamage == 0)
            return;

        args.Handled = true;
        var hardness = EntityManager.System<CFWeaponSystem>().MechanismHardness(ent);
        var degree = RepairRoll(args.User, ent, hardness, out var change);
        ent.Comp.MechanismDamage = Math.Clamp(ent.Comp.MechanismDamage - change, 0, 2 * hardness);
        Dirty(ent);
        _popup.PopupEntity(Loc.GetString($"cf-skill-repair-{Key(degree)}"), ent, args.User);
    }
}
