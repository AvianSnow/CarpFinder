using System.Linq;
using Content.Shared.CF.Character.Grants;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Character;

/// <summary>PF2e proficiency ranks and the flat bonus they add (before level).</summary>
public enum CFProficiencyRank : byte
{
    Untrained = 0,
    Trained = 2,
    Expert = 4,
    Master = 6,
    Legendary = 8,
}

/// <summary>Level-one fixed skills and the remaining player choices, shared by the lobby and spawn.</summary>
public readonly record struct CFClassTraining(
    HashSet<string> Fixed,
    int Slots,
    int Replacements,
    List<ProtoId<CFAbilitySkillPrototype>> Picks);

/// <summary>Skill / Perception check math for Carpfinder character sheets.</summary>
public static class CFSkills
{
    /// <summary>
    /// Sheet skill columns (user layout). Thievery is appended to column 3.
    /// </summary>
    public static readonly string[] Column1 =
    [
        "Acrobatics",
        "Crafting",
        "Intimidation",
        "Occultism",
        "Society",
        "Lore",
    ];

    public static readonly string[] Column2 =
    [
        "Arcana",
        "Deception",
        "Medicine",
        "Performance",
        "Survival",
    ];

    public static readonly string[] Column3 =
    [
        "Athletics",
        "Diplomacy",
        "Nature",
        "Religion",
        "Stealth",
        "Thievery",
    ];

    public static int ProficiencyBonus(int level, CFProficiencyRank rank)
    {
        if (rank == CFProficiencyRank.Untrained)
            return 0;

        return level + (int)rank;
    }

    public static CFProficiencyRank RankFromList(CFProficiencyList list, string id)
    {
        if (list.Legendary.Contains(id))
            return CFProficiencyRank.Legendary;
        if (list.Master.Contains(id))
            return CFProficiencyRank.Master;
        if (list.Expert.Contains(id))
            return CFProficiencyRank.Expert;
        if (list.Trained.Contains(id))
            return CFProficiencyRank.Trained;
        return CFProficiencyRank.Untrained;
    }

    public static CFProficiencyRank GetSkillRank(
        CFClassPrototype? cls,
        CFBackgroundPrototype? background,
        string skillId,
        IReadOnlyCollection<string>? trainedSkills = null)
    {
        var rank = CFProficiencyRank.Untrained;
        if (cls != null)
            rank = RankFromList(cls.Proficiencies.Skills, skillId);

        if (rank != CFProficiencyRank.Untrained)
            return rank;

        if (trainedSkills != null)
            return trainedSkills.Contains(skillId) ? CFProficiencyRank.Trained : CFProficiencyRank.Untrained;

        // Fallback when no explicit picks (NPC / incomplete build): prototype background lists.
        if (background != null && BackgroundSkillSlots(background).Any(skill => skill.Id == skillId))
        {
            return CFProficiencyRank.Trained;
        }

        return CFProficiencyRank.Untrained;
    }

    /// <summary>
    /// A skill increase raises a rank by one. Master needs level 7, so nothing below that goes past Expert.
    /// </summary>
    public static CFProficiencyRank RaiseRank(CFProficiencyRank rank, int increases, int level = 1)
    {
        for (var i = 0; i < increases; i++)
        {
            if (rank == CFProficiencyRank.Untrained)
                rank = CFProficiencyRank.Trained;
            else if (rank == CFProficiencyRank.Trained)
                rank = CFProficiencyRank.Expert;
            else if (rank == CFProficiencyRank.Expert && level >= 7)
                rank = CFProficiencyRank.Master;
        }

        return rank;
    }

    /// <summary>The increases Additional Lore gives by a level: one at 3 and one at 7.</summary>
    public static int AdditionalLoreIncreases(int level)
    {
        return level >= 7 ? 2 : level >= 3 ? 1 : 0;
    }

    /// <summary>The rank this build will have in a skill at a level, counting the skill increases by then.</summary>
    public static CFProficiencyRank BuildRank(
        IPrototypeManager prototypes,
        CFCharacterBuildData build,
        string? ancestryId,
        string skillId,
        int level)
    {
        CFClassPrototype? cls = null;
        if (build.Class is { } classId)
            prototypes.TryIndex(classId, out cls);

        CFBackgroundPrototype? background = null;
        if (build.Background is { } backgroundId)
            prototypes.TryIndex(backgroundId, out background);

        var trained = CollectTrainedSkills(prototypes, build, ancestryId, cls?.ID, level);
        var increases = 0;
        if (level >= 3 && build.SkillIncreaseLevel3?.Id == skillId)
            increases++;
        if (level >= 5 && build.SkillIncreaseLevel5?.Id == skillId)
            increases++;

        // A wasted early pick cannot turn into a master increase on reaching level 7.
        var rank = RaiseRank(GetSkillRank(cls, background, skillId, trained), increases);
        if (level >= 5 && SkilledHumanSkill(build, ancestryId) == skillId && rank < CFProficiencyRank.Expert)
            rank = CFProficiencyRank.Expert;
        for (var at = 2; at <= Math.Min(level, CFExperienceComponent.MaxLevel); at++)
        {
            if (at is 7 or 9 && CFLevelUp.Pick(build, CFLevelSlot.SkillIncrease, at) == skillId)
                rank = RaiseRank(rank, 1, at);
            if (cls?.BonusSkillIncreases.Contains(at) == true && build.BonusSkillIncreases.GetValueOrDefault(at) == skillId)
                rank = RaiseRank(rank, 1, at);
        }

        if (skillId == "Lore" && SelectedFeats(prototypes, build, ancestryId, cls?.ID, level).Exists(feat => feat.ID == "CFAdditionalLore"))
            rank = RaiseRank(rank, AdditionalLoreIncreases(level), level);

        return rank;
    }

    public static string? SkilledHumanSkill(CFCharacterBuildData build, string? ancestryId)
    {
        return ancestryId == "Human" && build.Heritage?.Id == "SkilledHuman"
            ? build.OptionPicks.FirstOrDefault(p => p.Source == "SkilledHuman" && p.Slot == 0)?.Value
            : null;
    }

    /// <summary>Whether this build meets a feat's skill requirement at a level.</summary>
    public static bool Qualifies(
        IPrototypeManager prototypes,
        CFCharacterBuildData build,
        string? ancestryId,
        CFFeatPrototype feat,
        int level)
    {
        return (feat.RequiresSkill is not { } skill
                || BuildRank(prototypes, build, ancestryId, skill.Id, level) >= feat.RequiresRank)
               && (feat.RequiresAnySkill.Count == 0
                   || feat.RequiresAnySkill.Exists(id => BuildRank(prototypes, build, ancestryId, id.Id, level) >= feat.RequiresRank))
               && MeetsPrerequisites(prototypes, build, ancestryId, feat, level);
    }

    /// <summary>
    /// The prerequisites written as data: another feat, an attribute, a heritage. Skill ranks are <see cref="Qualifies"/>
    /// and subclass picks <see cref="CFClassChoices.MeetsRequirement"/>. Anything else is text only.
    /// </summary>
    public static bool MeetsPrerequisites(
        IPrototypeManager prototypes,
        CFCharacterBuildData build,
        string? ancestryId,
        CFFeatPrototype feat,
        int level)
    {
        if (feat.ID is "CFAdaptedCantrip" or "CFAdaptiveAdept")
        {
            if (build.Class is not { } caster || !prototypes.TryIndex(caster, out var cls) || cls.Spellcasting == null)
                return false;
            if (feat.ID == "CFAdaptiveAdept" && (!CFSpellSlots.ForClass(cls, level).Any(slot => slot.Rank >= 3)
                || CFOptionChoices.Allowed(prototypes, feat.Choices[0], build, ancestryId, feat.ID).Count == 0))
                return false;
        }

        if (feat.RequiresHeritage.Count > 0 && (build.Heritage is not { } heritage || !feat.RequiresHeritage.Contains(heritage)))
        {
            if (feat.HeritageAlternativeFeat is not { } alternative
                || !SelectedFeats(prototypes, build, ancestryId, build.Class?.Id, level).Exists(other => other.ID == alternative.Id))
                return false;
        }

        if (feat.RequiresCombatOption is { } option)
        {
            bool Grants(IEnumerable<CFGrant> grants) => grants.OfType<CFGrantOption>().Any(grant => grant.Option == option);
            bool Provides(CFClassFeature feature) => feature.Level <= level && Grants(feature.Grants);
            var fromClass = build.Class is { } id && prototypes.TryIndex(id, out CFClassPrototype? owner)
                && owner.Features.Any(Provides);
            if (!fromClass
                && !CFClassChoices.Selected(prototypes, build).Any(choice => Grants(choice.Grants) || choice.Features.Any(Provides))
                && !SelectedFeats(prototypes, build, ancestryId, build.Class?.Id, level)
                    .Any(other => other.ID != feat.ID && Grants(other.Grants)))
                return false;
        }

        if (feat.RequiresFeats.Count > 0)
        {
            var had = SelectedFeats(prototypes, build, ancestryId, build.Class?.Id, level);
            if (!had.Exists(other => other.ID != feat.ID && feat.RequiresFeats.Contains(other.ID)))
                return false;
        }

        if (feat.RequiresAbility.Count > 0)
        {
            var species = ancestryId != null && prototypes.TryIndex<CFAncestryPrototype>(ancestryId, out var ancestry)
                ? ancestry.Species
                : new ProtoId<SpeciesPrototype>("Human");
            var modifiers = CFAttributeMath.ComputeModifiers(prototypes, species, build);
            if (level >= 5)
            {
                foreach (var boost in build.AbilityBoostsLevel5.Distinct().Take(CFAttributeMath.LevelBoostCount))
                {
                    CFAttributeMath.TryLevelBoost(modifiers, boost);
                }
            }

            if (level >= 10)
            {
                foreach (var boost in build.AbilityBoostsLevel10.Distinct().Take(CFAttributeMath.LevelBoostCount))
                    CFAttributeMath.TryLevelBoost(modifiers, boost, build.PartialBoosts.Contains(boost));
            }

            foreach (var (ability, least) in feat.RequiresAbility)
            {
                if (modifiers.GetValueOrDefault(ability) < least)
                    return false;
            }
        }

        return true;
    }

    public static List<CFFeatPrototype> SelectedFeats(
        IPrototypeManager prototypes,
        CFCharacterBuildData build,
        string? ancestryId,
        string? classId,
        int level)
    {
        var result = new List<CFFeatPrototype>();
        if (level >= 1)
        {
            foreach (var id in BackgroundFeats(prototypes, build))
            {
                AddFeat(prototypes, result, id, _ => true);
            }

            AddFeat(prototypes, result, build.AncestryFeat, feat => feat.Fits(ancestryId, 1));
            AddFeat(prototypes, result, build.ClassFeat, feat => feat.FitsClass(classId, 1) && CFClassChoices.MeetsRequirement(prototypes, build, feat));
        }

        if (level >= 2)
        {
            AddFeat(prototypes, result, build.ClassFeatLevel2, feat => feat.FitsClass(classId, 2) && CFClassChoices.MeetsRequirement(prototypes, build, feat));
            AddFeat(prototypes, result, build.SkillFeatLevel2, feat => feat.FitsSkillSlot(2));
            AddFeat(prototypes, result, build.ArchetypeFeatLevel2, feat => CFArchetypes.Fits(prototypes, build, feat, 2));
        }

        if (level >= 3)
            AddFeat(prototypes, result, build.GeneralFeatLevel3, feat => feat.FitsGeneralSlot(3));

        if (level >= 4)
        {
            AddFeat(prototypes, result, build.ClassFeatLevel4, feat => feat.FitsClass(classId, 4) && CFClassChoices.MeetsRequirement(prototypes, build, feat));
            AddFeat(prototypes, result, build.SkillFeatLevel4, feat => feat.FitsSkillSlot(4));
            AddFeat(prototypes, result, build.ArchetypeFeatLevel4, feat => CFArchetypes.Fits(prototypes, build, feat, 4));
        }

        if (level >= 5)
            AddFeat(prototypes, result, build.AncestryFeatLevel5, feat => feat.Fits(ancestryId, 5));

        foreach (var (at, slot, id) in build.LaterFeats(level))
        {
            AddFeat(prototypes, result, new ProtoId<CFFeatPrototype>(id), feat => slot switch
            {
                CFLevelSlot.ClassFeat => feat.FitsClass(classId, at) && CFClassChoices.MeetsRequirement(prototypes, build, feat),
                CFLevelSlot.SkillFeat => feat.FitsSkillSlot(at),
                CFLevelSlot.GeneralFeat => feat.FitsGeneralSlot(at),
                CFLevelSlot.AncestryFeat => feat.Fits(ancestryId, at),
                CFLevelSlot.ArchetypeFeat => CFArchetypes.Fits(prototypes, build, feat, at),
                _ => false,
            });
        }

        if (classId != null && prototypes.TryIndex<CFClassPrototype>(classId, out var cls))
        {
            foreach (var bonusLevel in cls.BonusSkillFeats)
            {
                if (bonusLevel <= level && build.BonusSkillFeats.TryGetValue(bonusLevel, out var id))
                    AddFeat(prototypes, result, new ProtoId<CFFeatPrototype>(id), feat => feat.FitsSkillSlot(bonusLevel));
            }
        }

        foreach (var feat in ExtraFeats(prototypes, build, ancestryId, level, result))
        {
            AddFeat(prototypes, result, feat.ID, _ => true);
        }

        return result;
    }

    /// <summary>
    /// Feats the build has without a feat slot: given outright by a <see cref="CFGrantFeat"/> on its heritage, background,
    /// subclass options, class features or feats, or chosen for a <see cref="CFOptionChoiceKind.Feat"/> choice on one of those.
    /// A chosen feat only has to be of the right kind here. Whether it qualifies is checked when the pick is validated.
    /// </summary>
    /// <param name="slotFeats">The feats from the build's slots, whose grants and choices are read too. Null reads them itself.</param>
    public static List<CFFeatPrototype> ExtraFeats(
        IPrototypeManager prototypes,
        CFCharacterBuildData build,
        string? ancestryId,
        int level,
        IReadOnlyList<CFFeatPrototype>? slotFeats = null)
    {
        var result = new List<CFFeatPrototype>();
        var classId = build.Class?.Id;

        void Read(string source, IEnumerable<CFGrant> grants, IEnumerable<CFOptionChoice> choices)
        {
            foreach (var grant in grants.OfType<CFGrantFeat>())
            {
                AddFeat(prototypes, result, grant.Feat, _ => true);
            }

            var index = 0;
            foreach (var choice in choices)
            {
                for (var i = 0; i < choice.Count; i++, index++)
                {
                    if (choice.Kind != CFOptionChoiceKind.Feat || choice.Daily)
                        continue;

                    var slot = index;
                    var pick = build.OptionPicks.FirstOrDefault(p => p.Source == source && p.Slot == slot);
                    if (pick != null)
                        AddFeat(prototypes, result, new ProtoId<CFFeatPrototype>(pick.Value), feat => CFOptionChoices.FeatFits(choice, feat, classId, ancestryId));
                }
            }
        }

        if (build.Heritage is { } heritageId
            && prototypes.TryIndex(heritageId, out CFHeritagePrototype? heritage)
            && heritage.Fits(ancestryId))
        {
            Read(heritage.ID, heritage.Grants, heritage.Choices);
        }

        if (build.Background is { } backgroundId && prototypes.TryIndex(backgroundId, out CFBackgroundPrototype? background))
            Read(background.ID, background.Grants, Array.Empty<CFOptionChoice>());

        foreach (var choice in CFClassChoices.Selected(prototypes, build))
        {
            Read(choice.ID, choice.Grants, choice.Choices);
            foreach (var feature in choice.Features)
            {
                if (feature.Level <= level)
                    Read(choice.ID, feature.Grants, Array.Empty<CFOptionChoice>());
            }
        }

        if (classId != null && prototypes.TryIndex<CFClassPrototype>(classId, out var cls))
        {
            foreach (var feature in cls.Features)
            {
                if (feature.Level <= level)
                    Read(CFOptionChoices.FeatureSource(cls, feature), feature.Grants, feature.Choices);
            }
        }

        // Only the slot feats hand out more feats, so a feat given by another feat does not give a third.
        var featsRead = slotFeats ?? SelectedFeats(prototypes, build, ancestryId, classId, level);
        foreach (var feat in featsRead.ToList())
        {
            if (!result.Contains(feat))
                Read(feat.ID, feat.Grants, feat.Choices);
        }

        return result;
    }

    /// <summary>The feats the build's background gives.</summary>
    public static IReadOnlyList<ProtoId<CFFeatPrototype>> BackgroundFeats(IPrototypeManager prototypes, CFCharacterBuildData build)
    {
        return build.Background is { } id && prototypes.TryIndex(id, out CFBackgroundPrototype? background)
            ? background.SkillFeats
            : Array.Empty<ProtoId<CFFeatPrototype>>();
    }

    /// <summary>
    /// Clears the skill and general feat slots the build no longer qualifies for, and extra slots its class does not have.
    /// Dropping a feat can cost a later one the skill it trained, so this repeats until nothing changes.
    /// </summary>
    /// <returns>Whether anything was cleared.</returns>
    public static bool DropUnqualifiedFeats(IPrototypeManager prototypes, CFCharacterBuildData build, string? ancestryId)
    {
        CFClassPrototype? cls = null;
        if (build.Class is { } classId)
            prototypes.TryIndex(classId, out cls);

        var dropped = false;
        foreach (var level in build.BonusSkillIncreases.Keys.ToList())
        {
            if (cls?.BonusSkillIncreases.Contains(level) == true)
                continue;

            build.BonusSkillIncreases.Remove(level);
            dropped = true;
        }

        var given = BackgroundFeats(prototypes, build).Select(id => id.Id).ToHashSet();
        bool Bad(string? id, int level)
        {
            return id != null
                   && (given.Contains(id)
                       || !prototypes.TryIndex<CFFeatPrototype>(id, out var feat)
                       || !Qualifies(prototypes, build, ancestryId, feat, level));
        }

        bool again;
        do
        {
            again = false;
            if (Bad(build.SkillFeatLevel2?.Id, 2))
            {
                build.SkillFeatLevel2 = null;
                again = true;
            }

            if (Bad(build.GeneralFeatLevel3?.Id, 3))
            {
                build.GeneralFeatLevel3 = null;
                again = true;
            }

            if (Bad(build.SkillFeatLevel4?.Id, 4))
            {
                build.SkillFeatLevel4 = null;
                again = true;
            }

            // Class and ancestry feats fit their slots by class and ancestry, which the builder checks. Here it is only
            // their prerequisites, which a change elsewhere can take away.
            if (Bad(build.AncestryFeat?.Id, 1))
            {
                build.AncestryFeat = null;
                again = true;
            }

            if (Bad(build.ClassFeat?.Id, 1))
            {
                build.ClassFeat = null;
                again = true;
            }

            if (Bad(build.ClassFeatLevel2?.Id, 2))
            {
                build.ClassFeatLevel2 = null;
                again = true;
            }

            if (Bad(build.ClassFeatLevel4?.Id, 4))
            {
                build.ClassFeatLevel4 = null;
                again = true;
            }

            if (Bad(build.AncestryFeatLevel5?.Id, 5))
            {
                build.AncestryFeatLevel5 = null;
                again = true;
            }

            // An archetype feat also has to fit its slot: the level 4 one goes when the dedication under it does.
            bool BadArchetype(ProtoId<CFFeatPrototype>? id, int level)
            {
                return id != null
                       && (Bad(id.Value.Id, level)
                           || !prototypes.TryIndex(id.Value, out CFFeatPrototype? feat)
                           || !CFArchetypes.Fits(prototypes, build, feat, level));
            }

            if (BadArchetype(build.ArchetypeFeatLevel2, 2))
            {
                build.ArchetypeFeatLevel2 = null;
                again = true;
            }

            if (BadArchetype(build.ArchetypeFeatLevel4, 4))
            {
                build.ArchetypeFeatLevel4 = null;
                again = true;
            }

            foreach (var (at, slot, id) in build.LaterFeats(CFExperienceComponent.MaxLevel).ToList())
            {
                if (!Bad(id, at) && (slot != CFLevelSlot.ArchetypeFeat
                    || !BadArchetype(new ProtoId<CFFeatPrototype>(id), at)))
                    continue;

                CFLevelUp.SetPick(build, slot, at, null);
                again = true;
            }

            foreach (var (level, id) in build.BonusSkillFeats.ToList())
            {
                if (cls?.BonusSkillFeats.Contains(level) == true && !Bad(id, level))
                    continue;

                build.BonusSkillFeats.Remove(level);
                again = true;
            }

            dropped |= again;
        } while (again);

        return dropped;
    }

    private static void AddFeat(
        IPrototypeManager prototypes,
        List<CFFeatPrototype> result,
        ProtoId<CFFeatPrototype>? id,
        Func<CFFeatPrototype, bool> fits)
    {
        if (id != null
            && prototypes.TryIndex(id.Value, out CFFeatPrototype? feat)
            && fits(feat)
            && !result.Exists(other => other.ID == feat.ID))
            result.Add(feat);
    }

    public static List<string> CollectTrainedSkills(
        IPrototypeManager prototypes,
        CFCharacterBuildData build,
        string? ancestryId = null,
        string? classId = null,
        int level = 1)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        if (build.Class is { } id && prototypes.TryIndex(id, out CFClassPrototype? cls))
        {
            var training = ClassTraining(prototypes, build, ancestryId, cls);
            result.UnionWith(training.Fixed);
            result.UnionWith(training.Picks.Select(skill => skill.Id));
        }
        else
        {
            result.UnionWith(BackgroundSkills(prototypes, build));
            result.UnionWith(HeritageSkills(prototypes, build, ancestryId));
            // Skill prerequisite previews can be made before a class or ancestry has been selected.
            if (ancestryId == null && build.Class == null)
                result.UnionWith(build.ClassTrainedSkills.Where(skill => prototypes.HasIndex(skill)).Select(skill => skill.Id));
        }

        if (level > 1 || build.Class == null)
        {
            result.UnionWith(CFOptionChoices.TrainedSkills(prototypes, build, ancestryId, level));
            foreach (var feat in SelectedFeats(prototypes, build, ancestryId, classId, level))
                result.UnionWith(feat.TrainedSkills.Select(skill => skill.Id));
        }

        return result.ToList();
    }

    private static HashSet<string> BackgroundSkills(IPrototypeManager prototypes, CFCharacterBuildData build)
    {
        // Old saves contain editable copies of these skills. The prototype is authoritative.
        return build.Background is { } id && prototypes.TryIndex(id, out CFBackgroundPrototype? background)
            ? BackgroundSkillSlots(background).Select(skill => skill.Id).ToHashSet(StringComparer.Ordinal)
            : new(StringComparer.Ordinal);
    }

    /// <summary>
    /// Player Core, Skills (https://2e.aonprd.com/Rules.aspx?ID=2134). Fixed background training
    /// that overlaps class training gives another free class pick. Different Lore specialties share
    /// a sheet row but never grant a free non-Lore skill.
    /// </summary>
    public static CFClassTraining ClassTraining(
        IPrototypeManager prototypes,
        CFCharacterBuildData build,
        string? ancestryId,
        CFClassPrototype cls)
    {
        var species = ancestryId != null && prototypes.TryIndex<CFAncestryPrototype>(ancestryId, out var ancestry)
            ? ancestry.Species : new ProtoId<SpeciesPrototype>("Human");
        var mods = CFAttributeMath.ComputeModifiers(prototypes, species, build);
        var skills = BackgroundSkills(prototypes, build);
        var fixedClass = cls.Proficiencies.Skills.Trained.Concat(CFClassChoices.TrainedSkills(prototypes, build));
        var replacements = fixedClass.Count(skill => skill != "Lore" && skills.Contains(skill));
        skills.UnionWith(fixedClass);
        skills.UnionWith(HeritageSkills(prototypes, build, ancestryId));
        skills.UnionWith(CFOptionChoices.TrainedSkills(prototypes, build, ancestryId, 1));
        foreach (var feat in SelectedFeats(prototypes, build, ancestryId, cls.ID, 1))
            skills.UnionWith(feat.TrainedSkills.Select(skill => skill.Id));

        var slots = ClassSkillSlotCount(cls, mods) + replacements;
        var picks = build.ClassTrainedSkills
            .Where(skill => prototypes.HasIndex(skill) && !skills.Contains(skill.Id))
            .Distinct()
            .Take(slots)
            .ToList();
        return new CFClassTraining(skills, slots, replacements, picks);
    }

    /// <summary>Skills trained by the build's heritage, if it fits the ancestry.</summary>
    public static List<string> HeritageSkills(IPrototypeManager prototypes, CFCharacterBuildData build, string? ancestryId)
    {
        var result = new List<string>();
        if (build.Heritage is not { } id
            || !prototypes.TryIndex(id, out CFHeritagePrototype? heritage)
            || !heritage.Fits(ancestryId))
        {
            return result;
        }

        foreach (var skill in heritage.TrainedSkills)
            result.Add(skill.Id);

        return result;
    }

    public static List<ProtoId<CFAbilitySkillPrototype>> BackgroundSkillSlots(CFBackgroundPrototype background)
    {
        var skills = background.SkillBoosts.Concat(background.TrainedSkills).Distinct().ToList();
        if (background.Grants.Any(grant => grant is CFGrantLore) && !skills.Contains("Lore"))
            skills.Add("Lore");
        return skills;
    }

    public static int ClassSkillSlotCount(
        CFClassPrototype cls,
        IReadOnlyDictionary<CFAbility, int> abilityModifiers)
    {
        var intMod = abilityModifiers.GetValueOrDefault(CFAbility.Intelligence);
        return Math.Max(0, cls.AdditionalSkillTrainings + intMod);
    }

    public static CFProficiencyRank GetSaveRank(CFClassPrototype? cls, string saveName)
    {
        return cls == null
            ? CFProficiencyRank.Untrained
            : RankFromList(cls.Proficiencies.SavingThrows, saveName);
    }

    /// <summary>A class's rank with a weapon category, by its name in <c>attacks:</c>.</summary>
    public static CFProficiencyRank GetAttackRank(CFClassPrototype? cls, string proficiency)
    {
        return cls == null
            ? CFProficiencyRank.Untrained
            : RankFromList(cls.Proficiencies.Attacks, proficiency);
    }

    /// <summary>A class's rank with armor or unarmored defense, by its name in <c>defenses:</c>.</summary>
    public static CFProficiencyRank GetDefenseRank(CFClassPrototype? cls, string proficiency)
    {
        return cls == null
            ? CFProficiencyRank.Untrained
            : RankFromList(cls.Proficiencies.Defenses, proficiency);
    }

    public static CFProficiencyRank GetPerceptionRank(CFClassPrototype? cls)
    {
        return cls == null
            ? CFProficiencyRank.Untrained
            : RankFromList(cls.Proficiencies.Perception, "Perception");
    }

    public static int SkillModifier(
        IReadOnlyDictionary<CFAbility, int> mods,
        CFAbility ability,
        int level,
        CFProficiencyRank rank,
        int itemBonus = 0)
    {
        return mods.GetValueOrDefault(ability) + ProficiencyBonus(level, rank) + itemBonus;
    }

    public static int AbilityScoreFromModifier(int modifier) => 10 + modifier * 2;

    public static string FormatSigned(int value) => value >= 0 ? $"+{value}" : value.ToString();
}
