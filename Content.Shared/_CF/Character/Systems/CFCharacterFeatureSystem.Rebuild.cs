using System.Linq;
using Content.Shared.CF.Character.Grants;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;

namespace Content.Shared.CF.Character;

public sealed partial class CFCharacterFeatureSystem
{
    // Only replay complete, reversible features. Gear and other one-time grants
    // must not run a second time when the character earns a level again.
    private static bool ReversibleFeature(CFClassFeature feature)
        => (feature.Grants.Count != 0 || feature.Choices.Count != 0)
            && feature.Choices.All(choice => choice.Kind == CFOptionChoiceKind.WeaponGroup)
            && feature.Grants.All(grant => grant is CFGrantProficiency or CFGrantSaveUpgrade
                or CFGrantCriticalSpecialization or CFGrantAction or CFGrantWhile { While: CFBonusWhile.Panache }
                or CFGrantBonus { Stat: CFBonusStat.Speed }
                || grant is CFGrantOption { Option: { } option, PointMark: null } && SimpleOptions.ContainsKey(option));

    private void ReconcileClass(EntityUid mob, CFCharacterFeaturesComponent features,
        string? classId, HashSet<string> removed)
    {
        foreach (var (source, (cls, feature)) in features.ClassSources.ToArray())
        {
            if (cls.ID == classId && feature.Level == 1)
                continue;

            features.ClassSources.Remove(source);
            removed.Add(source);
            // Class choices use a name without the feature level.
            if (feature.Choices.Count != 0)
                removed.Add(CFOptionChoices.FeatureSource(cls, feature));

            EntityManager.System<CFBonusSystem>().RemoveSaveUpgrades(mob, source);
            EntityManager.System<CFBonusSystem>().RemoveBonusesFrom(mob, source);
            if (!TryComp(mob, out CFCriticalSpecializationsComponent? critical))
                continue;
            foreach (var grant in feature.Grants.OfType<CFGrantCriticalSpecialization>())
                critical.Rules.Remove(grant.Specialization);
        }

        if (removed.Count == 0 || !TryComp(mob, out CFCombatantComponent? combat))
            return;

        foreach (var (name, contributions) in features.ProficiencySources.ToArray())
        {
            var old = contributions.Values.DefaultIfEmpty().Max();
            var changed = false;
            foreach (var source in removed)
                changed |= contributions.Remove(source);
            if (!changed)
                continue;
            if (contributions.Count == 0)
                features.ProficiencySources.Remove(name);

            // Preserve a separate rank set directly by another system.
            if (combat.ProficiencyRanks.GetValueOrDefault(name) != old)
                continue;
            if (contributions.Count == 0)
                combat.ProficiencyRanks.Remove(name);
            else
                combat.ProficiencyRanks[name] = contributions.Values.Max();
            Dirty(mob, combat);
        }
    }

    private void RemoveOption(EntityUid mob, CFCombatOptionsComponent options, CFCombatOption option)
    {
        SimpleOptions[option](options, false);
        if (option == CFCombatOption.PanacheStyle)
            options.Panache = false;
        Dirty(mob, options);
        if (CFReactionSystem.BuiltIn(option) is { } reaction
            && TryComp(mob, out CFReactionOrderComponent? order)
            && order.Entries.RemoveAll(entry => entry.Key == reaction.Key) > 0)
            Dirty(mob, order);
    }
}
