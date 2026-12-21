using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.Character;

/// <summary>A change to one earned skill increase or feat. The server assigns the request number and reads the old skill itself.</summary>
[Serializable, NetSerializable]
public readonly record struct CFRetraining(int Number, int Level, CFLevelSlot Slot, string From, string To)
{
    public static bool IsIncrease(CFLevelSlot slot)
        => slot is CFLevelSlot.SkillIncrease or CFLevelSlot.BonusSkillIncrease;

    public static bool IsFeat(CFLevelSlot slot)
        => slot is CFLevelSlot.SkillFeat or CFLevelSlot.GeneralFeat or CFLevelSlot.BonusSkillFeat;

    private CFCharacterBuildData? PreviewFeat(IPrototypeManager prototypes, CFCharacterBuildData build, string? ancestry)
    {
        if (!prototypes.TryIndex<CFFeatPrototype>(From, out var before)
            || !prototypes.TryIndex<CFFeatPrototype>(To, out var after)
            || !CFCharacterFeatureSystem.CanRetrainFeat(before)
            || !CFCharacterFeatureSystem.CanRetrainFeat(after))
            return null;

        var candidate = build.Clone();
        CFLevelUp.SetPick(candidate, Slot, Level, null);
        var selected = CFSkills.SelectedFeats(prototypes, candidate, ancestry, candidate.Class?.Id, candidate.Level);
        if (selected.Contains(before) || selected.Contains(after)
            || !CFLevelUp.FeatOptions(prototypes, candidate, ancestry, Slot, Level).Contains(after))
            return null;

        CFLevelUp.SetPick(candidate, Slot, Level, To);
        return CFSkills.DropUnqualifiedFeats(prototypes, candidate, ancestry) ? null : candidate;
    }

    /// <summary>Check the original level and all later choices on a copy, including feats taken in between.</summary>
    public CFCharacterBuildData? Preview(IPrototypeManager prototypes, CFCharacterBuildData build, string? ancestry)
    {
        if (Level < 2 || Level > build.Level || Level > CFExperienceComponent.MaxLevel
            || From == To || string.IsNullOrEmpty(From) || string.IsNullOrEmpty(To)
            || !CFLevelUp.SlotsAt(prototypes, build, Level).Contains(Slot)
            || CFLevelUp.Pick(build, Slot, Level) != From)
            return null;

        if (IsFeat(Slot))
            return PreviewFeat(prototypes, build, ancestry);
        if (!IsIncrease(Slot) || !prototypes.HasIndex<CFAbilitySkillPrototype>(To))
            return null;

        var candidate = build.Clone();
        CFLevelUp.SetPick(candidate, Slot, Level, To);
        for (var at = Level; at <= Math.Min(build.Level, CFExperienceComponent.MaxLevel); at++)
        {
            // Neither side of the swap can become a wasted increase at a later rank cap.
            if (CFSkills.BuildRank(prototypes, candidate, ancestry, To, at)
                    <= CFSkills.BuildRank(prototypes, build, ancestry, To, at)
                || CFSkills.BuildRank(prototypes, build, ancestry, From, at)
                    <= CFSkills.BuildRank(prototypes, candidate, ancestry, From, at))
                return null;
        }

        return CFSkills.DropUnqualifiedFeats(prototypes, candidate, ancestry) ? null : candidate;
    }
}

[Serializable, NetSerializable]
public sealed class CFRequestRetrainingEvent(int level, CFLevelSlot slot, string replacement) : EntityEventArgs
{
    public readonly int Level = level;
    public readonly CFLevelSlot Slot = slot;
    public readonly string Replacement = replacement;
}

[Serializable, NetSerializable]
public sealed class CFCancelRetrainingEvent(int number) : EntityEventArgs
{
    public readonly int Number = number;
}
