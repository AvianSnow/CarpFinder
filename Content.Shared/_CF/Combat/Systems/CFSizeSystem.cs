using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Combat;

/// <summary>Rules use the creature's size category, independent of cosmetic height and width.</summary>
public sealed partial class CFSizeSystem : EntitySystem
{
    [Dependency] private CFArmorSystem _armor = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    public CFSize Size(EntityUid uid) => CompOrNull<CFCombatantComponent>(uid)?.Size ?? CFSize.Medium;

    public bool CanManeuver(EntityUid user, EntityUid target)
    {
        if (!TryComp(user, out CFCombatantComponent? combat))
            return false;

        var difference = (int) Size(target) - (int) combat.Size;
        if (difference <= 1)
            return true;

        if (!TryComp(user, out CFCombatOptionsComponent? options))
            return false;

        if (options.LargerThanLife && _armor.TryGetWornArmor(user, out var armor)
            && armor.Comp.Category == CFArmorCategory.Heavy)
            difference--;

        if (difference <= 1)
            return true;

        return options.TitanWrestler && (difference <= 2
            || difference == 3 && CFDefense.SkillRank(_prototypes, combat, "Athletics") == CFProficiencyRank.Legendary);
    }
}
