using Content.Shared.CF.Character;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.GameMaster;

/// <summary>
/// The GM panel's arithmetic, with no game state: how large a gift may be, and what an edited build loses before the
/// character is rebuilt on it.
/// </summary>
public static class CFGameMasterRules
{
    public const int MaxXpGift = 10000;

    /// <summary>1,000 gp.</summary>
    public const int MaxCopperGift = 100000;

    public static int ClampXp(int amount) => amount <= 0 ? 0 : Math.Min(amount, MaxXpGift);

    public static int ClampCopper(int copper) => copper <= 0 ? 0 : Math.Min(copper, MaxCopperGift);

    /// <summary>The levels a character must take again after an edit sends it back to level 1.</summary>
    public static int LevelsToRetake(int level) => Math.Max(0, level - 1);

    /// <summary>
    /// A copy of <paramref name="edited"/> ready to rebuild on. A new class drops everything the old one chose: its
    /// level 1 picks, every later pick, and the option picks of its feats and subclass options, so the GM picks
    /// them again. A heritage that does not fit <paramref name="newAncestry"/> goes, with its picks.
    /// </summary>
    public static CFCharacterBuildData PrepareEdit(
        IPrototypeManager prototypes,
        CFCharacterBuildData current,
        CFCharacterBuildData edited,
        string oldAncestry,
        string newAncestry)
    {
        var result = edited.Clone();

        if (result.Class != current.Class)
            ClearClass(prototypes, result);

        if (result.Heritage is { } heritage
            && (!prototypes.TryIndex(heritage, out var proto)
                || proto.Ancestries.Count > 0 && !proto.Ancestries.Contains(newAncestry)))
        {
            result.OptionPicks.RemoveAll(p => p.Source == heritage.Id);
            result.Heritage = null;
        }

        return result;
    }

    private static void ClearClass(IPrototypeManager prototypes, CFCharacterBuildData build)
    {
        build.OptionPicks.RemoveAll(p => IsClassOption(prototypes, p.Source));
        build.ClassChoices.Clear();
        build.Deity = null;
        build.ClassFeat = null;
        build.ClassTrainedSkills.Clear();
        build.Spells.Clear();

        // Every later pick was made for the old class's levels.
        build.ClassFeatLevel2 = null;
        build.ClassFeatLevel4 = null;
        build.ArchetypeFeatLevel2 = null;
        build.ArchetypeFeatLevel4 = null;
        build.AncestryFeatLevel5 = null;
        build.SkillFeatLevel2 = null;
        build.GeneralFeatLevel3 = null;
        build.SkillFeatLevel4 = null;
        build.SkillIncreaseLevel3 = null;
        build.SkillIncreaseLevel5 = null;
        build.AbilityBoostsLevel5.Clear();
        build.AbilityBoostsLevel10.Clear();
        build.PartialBoosts.Clear();
        build.LaterPicks.Clear();
        build.BonusSkillFeats.Clear();
        build.BonusSkillIncreases.Clear();
    }

    /// <summary>A subclass option, or a feat of a class or archetype.</summary>
    private static bool IsClassOption(IPrototypeManager prototypes, string source)
    {
        if (prototypes.HasIndex<CFClassChoicePrototype>(source))
            return true;

        return prototypes.TryIndex<CFFeatPrototype>(source, out var feat)
            && (!string.IsNullOrEmpty(feat.Class) || feat.Classes.Count > 0 || feat.Archetype != null);
    }
}
