using System.Linq;
using Content.Shared.CF.Character;
using Content.Shared.Preferences;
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
            ClearClass(prototypes, result, current);

        if (result.Heritage is { } heritage
            && (!prototypes.TryIndex(heritage, out var proto)
                || proto.Ancestries.Count > 0 && !proto.Ancestries.Contains(newAncestry)))
        {
            result.OptionPicks.RemoveAll(p => p.Source == heritage.Id);
            result.Heritage = null;
        }

        return result;
    }

    /// <summary>
    /// Drops what the old class chose. What the GM picked for the new class stays: options and feats of that class,
    /// and skills, spells and a deity that differ from the old build's.
    /// </summary>
    private static void ClearClass(IPrototypeManager prototypes, CFCharacterBuildData build, CFCharacterBuildData current)
    {
        var newClass = build.Class?.Id;
        build.OptionPicks.RemoveAll(p => IsClassOption(prototypes, p.Source) && !OfClass(prototypes, p.Source, newClass));
        build.ClassChoices.RemoveAll(id => !OfClass(prototypes, id.Id, newClass));
        if (build.Deity == current.Deity)
            build.Deity = null;
        if (build.ClassFeat is { } feat && !OfClass(prototypes, feat.Id, newClass))
            build.ClassFeat = null;
        if (build.ClassTrainedSkills.SequenceEqual(current.ClassTrainedSkills))
            build.ClassTrainedSkills.Clear();
        if (build.Spells.SequenceEqual(current.Spells))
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

    /// <summary>A subclass option of the class, or a feat that class may take.</summary>
    private static bool OfClass(IPrototypeManager prototypes, string source, string? classId)
    {
        if (classId == null)
            return false;

        if (prototypes.TryIndex<CFClassChoicePrototype>(source, out var choice))
            return choice.Class.Id == classId;

        return prototypes.TryIndex<CFFeatPrototype>(source, out var feat)
            && (feat.Class == classId || feat.Classes.Exists(c => c == classId));
    }

    /// <summary>A subclass option, or a feat of a class or archetype.</summary>
    private static bool IsClassOption(IPrototypeManager prototypes, string source)
    {
        if (prototypes.HasIndex<CFClassChoicePrototype>(source))
            return true;

        return prototypes.TryIndex<CFFeatPrototype>(source, out var feat)
            && (!string.IsNullOrEmpty(feat.Class) || feat.Classes.Count > 0 || feat.Archetype != null);
    }

    /// <summary>
    /// What an edited character still lacks before the GM can apply it, as locale ids: what the lobby asks before a
    /// character may join (a job aside, since the character is already in the round), and an option in every class
    /// choice slot that has one it could take. Empty when it can be applied.
    /// </summary>
    /// <param name="current">The build before the edit. A heritage it had that the edit dropped must be picked again.</param>
    public static List<LocId> Missing(
        IPrototypeManager prototypes,
        string species,
        CFCharacterBuildData build,
        CFCharacterBuildData? current = null)
    {
        var profile = HumanoidCharacterProfile.DefaultWithSpecies(species).WithCFBuild(build);
        var missing = CFCharacterRequirements.Missing(prototypes, profile);
        missing.RemoveAll(id => id == "cf-character-missing-job");
        if (current?.Heritage != null && build.Heritage == null)
            missing.Add("cf-gm-missing-heritage");

        if (build.Class is not { } classId || !prototypes.HasIndex(classId))
            return missing;

        var selected = CFClassChoices.Selected(prototypes, build);
        foreach (var slot in CFClassChoices.Slots(prototypes, classId))
        {
            if (selected.Exists(choice => choice.Slot == slot))
                continue;

            // A slot whose every option needs another the build lacks (an armor modification without the armor
            // innovation) asks for nothing.
            var open = prototypes.EnumeratePrototypes<CFClassChoicePrototype>()
                .Any(choice => choice.Class == classId && choice.Slot == slot && CFClassChoices.Fits(choice, selected));
            if (open)
            {
                missing.Add("cf-gm-missing-class-choice");
                break;
            }
        }

        return missing;
    }
}
