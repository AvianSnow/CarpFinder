using System.Linq;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Character;

/// <summary>
/// Carpfinder 2e attribute / HP / AC / save calculation for character creation and spawn.
/// Attribute modifiers start at +0; each boost is +1 and each flaw is -1.
/// </summary>
public static class CFAttributeMath
{
    public const int LevelOneMaxModifier = 4;
    public const int FinishingFreeBoostCount = 4;
    public const int TrainedProficiencyBonus = 2;

    /// <summary>Different attributes boosted at each of levels 5 and 10.</summary>
    public const int LevelBoostCount = 4;

    // Existing lobby profiles only store the first set.
    public const int LevelFiveBoostCount = LevelBoostCount;

    public static Dictionary<CFAbility, int> EmptyModifiers()
    {
        return Enum.GetValues<CFAbility>().ToDictionary(ability => ability, _ => 0);
    }

    public static int EffectiveSpeed(CFAncestryPrototype? ancestry, CFHeritagePrototype? heritage)
    {
        if (heritage is { Speed: > 0 })
            return heritage.Speed;

        return ancestry?.Speed ?? 25;
    }

    public static CFSize EffectiveSize(CFAncestryPrototype? ancestry, CFHeritagePrototype? heritage)
    {
        if (heritage?.Size is { } size)
            return size;

        return ancestry?.Size ?? CFSize.Medium;
    }

    public static bool HasDarkvision(CFAncestryPrototype? ancestry, CFHeritagePrototype? heritage)
    {
        if (ancestry?.Darkvision == true || heritage?.Darkvision == true)
            return true;

        if (heritage?.UpgradeVision != true || ancestry == null)
            return false;

        return ancestry.Darkvision || ancestry.Traits.Any(trait => trait.Id == "cf-trait-low-light-vision");
    }

    public static CFAncestryPrototype? FindAncestry(IPrototypeManager prototypes, ProtoId<SpeciesPrototype> species)
    {
        foreach (var ancestry in prototypes.EnumeratePrototypes<CFAncestryPrototype>())
        {
            if (ancestry.OwnsSpecies(species))
                return ancestry;
        }

        return null;
    }

    /// <summary>
    /// Background prototypes list candidate abilities for the restricted boost (pick one) plus an implicit free boost.
    /// </summary>
    public static List<CFAbility> BackgroundBoostChoices(CFBackgroundPrototype background)
    {
        var choices = new List<CFAbility>();
        foreach (var boost in background.AbilityBoosts)
        {
            if (boost == CFAbilityBoost.Free)
                continue;

            var ability = (CFAbility)boost;
            if (!choices.Contains(ability))
                choices.Add(ability);
        }

        return choices;
    }

    /// <summary>A background grants one boost from its list and one free boost to a different attribute.
    /// Preserve valid picks independently so an unfinished character can still preview the sheet.</summary>
    public static (CFAbility? Restricted, CFAbility? Free) ValidBackgroundBoosts(
        CFBackgroundPrototype background, CFCharacterBuildData build)
    {
        var restricted = build.BackgroundBoost;
        if (restricted is { } choice && (!Enum.IsDefined(choice) || !background.AbilityBoosts.Contains((CFAbilityBoost) choice)))
            restricted = null;

        var free = build.BackgroundFreeBoost;
        if (free is { } ability && (!Enum.IsDefined(ability) || free == restricted))
            free = null;
        return (restricted, free);
    }

    public static int CountAncestryFreeBoosts(CFAncestryPrototype ancestry, bool alternate = false)
    {
        if (alternate)
            return 2;

        var count = 0;
        foreach (var boost in ancestry.AbilityBoosts)
        {
            if (boost == CFAbilityBoost.Free)
                count++;
        }

        return count;
    }

    public static bool CanChooseAncestryBoost(CFAncestryPrototype ancestry, CFAbility ability, bool alternate)
        => Enum.IsDefined(ability) && (alternate || !ancestry.AbilityBoosts.Contains((CFAbilityBoost) ability));

    // Player Core, Character Creation, Alternate Ancestry Boosts. An invalid pair cannot cancel a flaw.
    public static bool AncestryBoostsComplete(CFAncestryPrototype ancestry, CFCharacterBuildData build)
    {
        var choices = build.AncestryFreeBoosts;
        return choices.Count == CountAncestryFreeBoosts(ancestry, build.AlternateAncestryBoosts)
               && choices.Distinct().Count() == choices.Count
               && choices.All(choice => CanChooseAncestryBoost(ancestry, choice, build.AlternateAncestryBoosts));
    }

    /// <summary>Allow partial drafts, but never award a repeated, fixed or out-of-range attribute.</summary>
    public static IEnumerable<CFAbility> ValidAncestryBoosts(CFAncestryPrototype ancestry, CFCharacterBuildData build)
    {
        if (build.AlternateAncestryBoosts)
            return AncestryBoostsComplete(ancestry, build) ? build.AncestryFreeBoosts : Array.Empty<CFAbility>();

        return build.AncestryFreeBoosts.Where(choice => CanChooseAncestryBoost(ancestry, choice, false))
            .Distinct().Take(CountAncestryFreeBoosts(ancestry));
    }

    public static Dictionary<CFAbility, int> ComputeModifiers(
        IPrototypeManager prototypes,
        ProtoId<SpeciesPrototype> species,
        CFCharacterBuildData build)
    {
        var mods = EmptyModifiers();
        var ancestry = FindAncestry(prototypes, species);

        if (ancestry != null)
        {
            if (!build.AlternateAncestryBoosts || !AncestryBoostsComplete(ancestry, build))
            {
                foreach (var boost in ancestry.AbilityBoosts)
                {
                    if (boost != CFAbilityBoost.Free)
                        ApplyBoost(mods, (CFAbility) boost);
                }

                foreach (var flaw in ancestry.AbilityFlaws)
                    mods[flaw] -= 1;
            }

            foreach (var free in ValidAncestryBoosts(ancestry, build))
                ApplyBoost(mods, free);
        }

        if (build.Background != null && prototypes.TryIndex(build.Background.Value, out CFBackgroundPrototype? background))
        {
            var (restricted, freeBoost) = ValidBackgroundBoosts(background, build);
            if (restricted is { } choice)
                ApplyBoost(mods, choice);

            if (freeBoost is { } free)
                ApplyBoost(mods, free);
        }

        if (build.Class != null && prototypes.TryIndex(build.Class.Value, out CFClassPrototype? cls))
            ApplyBoost(mods, CFClassChoices.KeyAbility(prototypes, build, cls));

        foreach (var free in build.FreeBoosts)
            ApplyBoost(mods, free);

        return mods;
    }

    public static int ComputeMaxHp(
        IPrototypeManager prototypes,
        ProtoId<SpeciesPrototype> species,
        CFCharacterBuildData build,
        IReadOnlyDictionary<CFAbility, int> mods)
    {
        var ancestry = FindAncestry(prototypes, species);
        var ancestryHp = ancestry?.HitPoints ?? 0;
        if (build.Heritage != null
            && prototypes.TryIndex(build.Heritage.Value, out CFHeritagePrototype? heritage)
            && heritage.HitPoints > 0
            && heritage.Fits(ancestry?.ID))
            ancestryHp = heritage.HitPoints;
        var classHp = 0;
        if (build.Class != null && prototypes.TryIndex(build.Class.Value, out CFClassPrototype? cls))
            classHp = cls.HitPoints;

        var hp = ancestryHp + classHp + mods[CFAbility.Constitution];
        return Math.Max(1, hp);
    }

    public static int ComputeUnarmoredAc(IReadOnlyDictionary<CFAbility, int> mods, int level, CFProficiencyRank rank)
    {
        return ComputeAc(mods, level, rank, itemBonus: 0, dexCap: null);
    }

    /// <summary>
    /// AC = 10 + Dex (capped) + proficiency + armor item bonus.
    /// </summary>
    public static int ComputeAc(
        IReadOnlyDictionary<CFAbility, int> mods,
        int level,
        CFProficiencyRank rank,
        int itemBonus,
        int? dexCap)
    {
        var proficiency = CFSkills.ProficiencyBonus(level, rank);
        // Partial creature stat blocks omit neutral modifiers, as in CFAbilityScoreComponent.GetModifier.
        var dex = mods.GetValueOrDefault(CFAbility.Dexterity);
        if (dexCap is { } cap)
            dex = Math.Min(dex, cap);

        return 10 + dex + proficiency + itemBonus;
    }

    public static int ComputeSave(
        IReadOnlyDictionary<CFAbility, int> mods,
        CFAbility ability,
        int level,
        CFProficiencyRank rank)
    {
        return mods[ability] + CFSkills.ProficiencyBonus(level, rank);
    }

    public static bool IsSaveTrained(CFClassPrototype? cls, string saveName)
    {
        if (cls == null)
            return false;

        return cls.Proficiencies.SavingThrows.Trained.Contains(saveName)
               || cls.Proficiencies.SavingThrows.Expert.Contains(saveName)
               || cls.Proficiencies.SavingThrows.Master.Contains(saveName)
               || cls.Proficiencies.SavingThrows.Legendary.Contains(saveName);
    }

    public static int ProficiencyBonus(int level, bool trained)
    {
        return trained ? level + TrainedProficiencyBonus : 0;
    }

    public static CFCharacterSheet Snapshot(IPrototypeManager prototypes, HumanoidCharacterProfile profile)
    {
        var build = profile.CFBuild;
        var mods = ComputeModifiers(prototypes, profile.Species, build);
        CFClassPrototype? cls = null;
        if (build.Class != null)
            prototypes.TryIndex(build.Class.Value, out cls);

        var level = Math.Max(1, build.Level);

        return new CFCharacterSheet
        {
            Modifiers = mods,
            MaxHp = ComputeMaxHp(prototypes, profile.Species, build, mods),
            ArmorClass = ComputeUnarmoredAc(mods, level, CFSkills.GetDefenseRank(cls, "Unarmored")),
            Fortitude = ComputeSave(mods, CFAbility.Constitution, level, CFSkills.GetSaveRank(cls, "Fortitude")),
            Reflex = ComputeSave(mods, CFAbility.Dexterity, level, CFSkills.GetSaveRank(cls, "Reflex")),
            Will = ComputeSave(mods, CFAbility.Wisdom, level, CFSkills.GetSaveRank(cls, "Will")),
            Level = level,
            Class = cls,
            Ancestry = FindAncestry(prototypes, profile.Species),
        };
    }

    /// <summary>
    /// A boost at +4 needs a second boost at level 10 to raise the modifier to +5.
    /// </summary>
    public static bool TryLevelBoost(Dictionary<CFAbility, int> mods, CFAbility ability, bool completesPartial = false)
    {
        if (mods.GetValueOrDefault(ability) >= (completesPartial ? 5 : LevelOneMaxModifier))
            return false;

        mods[ability] = mods.GetValueOrDefault(ability) + 1;
        return true;
    }

    private static void ApplyBoost(Dictionary<CFAbility, int> mods, CFAbility ability)
    {
        // Level-1 soft cap: never raise above +4 via a boost.
        if (mods[ability] >= LevelOneMaxModifier)
            return;

        mods[ability] += 1;
    }
}

public sealed class CFCharacterSheet
{
    public required Dictionary<CFAbility, int> Modifiers { get; init; }
    public int MaxHp { get; init; }
    public int ArmorClass { get; init; }
    public int Fortitude { get; init; }
    public int Reflex { get; init; }
    public int Will { get; init; }
    public int Level { get; init; }
    public CFClassPrototype? Class { get; init; }
    public CFAncestryPrototype? Ancestry { get; init; }
}
