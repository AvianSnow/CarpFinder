using Content.Shared.Actions.Events;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Checks;
using Content.Shared.CF.DamageTypes;
using Content.Shared.CF.Spells;
using Content.Shared.CF.Traits;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Terrain;

public sealed partial class CFWaterSystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    private bool InWater(EntityUid uid)
    {
        return CompOrNull<CFTerrainWalkerComponent>(uid)?.Water is CFWaterState.Swimming or CFWaterState.Submerged;
    }

    public bool Submerged(EntityUid uid) => CompOrNull<CFTerrainWalkerComponent>(uid)?.Water == CFWaterState.Submerged;

    public bool HasMarauder(EntityUid uid, CFTerrainWalkerComponent walker)
    {
        return walker.UnderwaterMarauder || walker.StudentOfWater && TryComp(uid, out CFCombatantComponent? combat)
            && CFDefense.PermanentSkillRank(_prototypes, combat, "Athletics") >= CFProficiencyRank.Trained;
    }

    public bool StudentCover(EntityUid target, EntityUid attacker)
    {
        return CompOrNull<CFTerrainWalkerComponent>(target) is { StudentOfWater: true, Water: CFWaterState.Submerged }
            && !InWater(attacker);
    }

    public int Resistance(EntityUid target, string damageType)
    {
        if (!InWater(target))
            return 0;

        return CFDamageTypes.Same(_prototypes, damageType, "Acid") || CFDamageTypes.Same(_prototypes, damageType, "Fire")
            ? 5 : 0;
    }

    /// <summary>A melee weapon crosses the surface when either combatant is swimming.
    /// A shot through air above the surface is unaffected until one end is underwater.</summary>
    public int AttackPenalty(EntityUid attacker, EntityUid target, string damageType, bool ranged, bool unarmed = false)
    {
        if (ranged ? !Submerged(attacker) && !Submerged(target) : !InWater(attacker) && !InWater(target))
            return 0;

        if (!ranged)
        {
            var walker = CompOrNull<CFTerrainWalkerComponent>(attacker);
            if (walker != null && (HasMarauder(attacker, walker) || walker.AquaticWarrior)
                || unarmed && (CompOrNull<CFTraitComponent>(attacker)?.HasTrait("Amphibious") == true
                    || CompOrNull<CFActiveStanceComponent>(attacker)?.InFloodStance == true))
                return 0;
        }

        return CFDamageTypes.Same(_prototypes, damageType, "Bludgeoning") || CFDamageTypes.Same(_prototypes, damageType, "Slashing")
            ? -2 : 0;
    }

    public int RangeIncrement(EntityUid attacker, EntityUid target, int feet)
    {
        return feet > 0 && (Submerged(attacker) || Submerged(target)) ? Math.Max(1, feet / 2) : feet;
    }

    public bool BlocksFire(EntityUid user, EntityUid source)
    {
        if (!Submerged(user))
            return false;

        if (TryComp(source, out CFSpellComponent? spell))
        {
            if (spell.Spell == "Ignition" && CompOrNull<CFTerrainWalkerComponent>(user)?.MarinersFire == true)
                return false;

            if (_prototypes.TryIndex(spell.Spell, out CFSpellPrototype? prototype) && prototype.Traits.Contains("Fire"))
                return true;
        }

        return CompOrNull<CFTraitComponent>(source)?.HasTrait("Fire") == true;
    }

    [SubscribeLocalEvent]
    private void OnActionAttempt(Entity<CFTraitComponent> action, ref ActionAttemptEvent args)
    {
        if (!HasComp<CFSpellComponent>(action))
            CheckFire(action.Owner, ref args);
    }

    public void CheckFire(EntityUid action, ref ActionAttemptEvent args)
    {
        if (args.Cancelled || !BlocksFire(args.User, action))
            return;

        args.Cancelled = true;
        args.Reason = Loc.GetString("cf-water-no-fire");
    }
}
