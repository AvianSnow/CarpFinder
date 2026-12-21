using System.Linq;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Character;

/// <summary>
/// What counts as a valid subclass or deity pick. A build comes from a client, so everything that reads one goes through
/// here and not to the lists on <see cref="CFCharacterBuildData"/>.
/// </summary>
public static class CFClassChoices
{
    /// <summary>The picks that are real, belong to the build's class, and are the first in their slot.</summary>
    public static List<CFClassChoicePrototype> Selected(IPrototypeManager prototypes, CFCharacterBuildData build)
    {
        var result = new List<CFClassChoicePrototype>();
        if (build.Class is not { } classId)
            return result;

        foreach (var id in build.ClassChoices)
        {
            if (!prototypes.TryIndex(id, out CFClassChoicePrototype? choice) || choice.Class != classId)
                continue;

            if (!result.Exists(other => other.Slot == choice.Slot || SameGroup(other, choice)))
                result.Add(choice);
        }

        // A modification picked for one innovation goes when the innovation changes, whichever was picked first.
        var dropped = true;
        while (dropped)
        {
            dropped = result.RemoveAll(choice => !Fits(choice, result)) > 0;
        }

        return result;
    }

    /// <summary>Whether an option's own requirement is met by the options beside it.</summary>
    public static bool Fits(CFClassChoicePrototype choice, List<CFClassChoicePrototype> others)
    {
        return choice.RequiresChoice.Count == 0 || choice.RequiresChoice.Any(id => others.Exists(other => other.ID == id.Id));
    }

    private static bool SameGroup(CFClassChoicePrototype a, CFClassChoicePrototype b)
    {
        return a.Group.Length > 0 && a.Group == b.Group;
    }

    /// <summary>Whether the build has a subclass option this feat asks for.</summary>
    public static bool MeetsRequirement(IPrototypeManager prototypes, CFCharacterBuildData build, CFFeatPrototype feat)
    {
        if (feat.RequiresChoice.Count == 0 || HasOwn(prototypes, build, feat))
            return true;

        var joined = Joined(prototypes, build);
        return feat.RequiresChoice.Any(joined.Contains);
    }

    /// <summary>Whether one of the subclass options this feat asks for is the build's own pick.</summary>
    public static bool HasOwn(IPrototypeManager prototypes, CFCharacterBuildData build, CFFeatPrototype feat)
    {
        var selected = Selected(prototypes, build);
        return feat.RequiresChoice.Any(id => selected.Exists(choice => choice.ID == id.Id));
    }

    /// <summary>
    /// Subclass options the build counts as having without picking them: a class feat with a
    /// <see cref="CFOptionChoice.JoinsSubclass"/> choice (Order Explorer) joins the options its chosen feat asks for.
    /// Only the class feat slots are read, so this never asks what the build qualifies for.
    /// </summary>
    public static List<ProtoId<CFClassChoicePrototype>> Joined(IPrototypeManager prototypes, CFCharacterBuildData build)
    {
        var result = new List<ProtoId<CFClassChoicePrototype>>();
        var later = build.LaterFeats(CFExperienceComponent.MaxLevel)
            .Where(p => p.Slot == CFLevelSlot.ClassFeat)
            .Select(p => (ProtoId<CFFeatPrototype>?) new ProtoId<CFFeatPrototype>(p.Id));
        foreach (var slot in new[] { build.ClassFeat, build.ClassFeatLevel2, build.ClassFeatLevel4 }.Concat(later))
        {
            if (slot is not { } id || !prototypes.TryIndex(id, out CFFeatPrototype? source))
                continue;

            var index = 0;
            foreach (var choice in source.Choices)
            {
                for (var i = 0; i < choice.Count; i++, index++)
                {
                    if (!choice.JoinsSubclass)
                        continue;

                    var at = index;
                    var pick = build.OptionPicks.FirstOrDefault(p => p.Source == source.ID && p.Slot == at);
                    if (pick != null && prototypes.TryIndex<CFFeatPrototype>(pick.Value, out var joinedFeat))
                        result.AddRange(joinedFeat.RequiresChoice);
                }
            }
        }

        return result;
    }

    /// <summary>The build's deity, if it has one and its class follows one.</summary>
    public static CFDeityPrototype? SelectedDeity(IPrototypeManager prototypes, CFCharacterBuildData build)
    {
        if (build.Deity is not { } deityId
            || build.Class is not { } classId
            || !prototypes.TryIndex(classId, out CFClassPrototype? cls)
            || !cls.UsesDeity
            || !prototypes.TryIndex(deityId, out CFDeityPrototype? deity))
        {
            return null;
        }

        return deity;
    }

    /// <summary>Every slot a class has options in, in a stable order.</summary>
    public static List<LocId> Slots(IPrototypeManager prototypes, ProtoId<CFClassPrototype> classId)
    {
        return prototypes.EnumeratePrototypes<CFClassChoicePrototype>()
            .Where(choice => choice.Class == classId)
            .Select(choice => choice.Slot)
            .Distinct()
            .OrderBy(slot => slot.Id, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>The tradition a build casts from: its class's, unless one of its options replaces it.</summary>
    public static CFSpellTradition Tradition(IPrototypeManager prototypes, CFCharacterBuildData build, CFSpellTradition classTradition)
    {
        foreach (var choice in Selected(prototypes, build))
        {
            if (choice.Tradition is { } tradition)
                return tradition;
        }

        return classTradition;
    }

    public static CFAbility KeyAbility(IPrototypeManager prototypes, CFCharacterBuildData build, CFClassPrototype cls)
    {
        foreach (var choice in Selected(prototypes, build))
        {
            if (PickedKeyAbility(build, choice) is { } picked)
                return picked;

            if (choice.KeyAbility is { } ability)
                return ability;
        }

        return cls.KeyAbility;
    }

    /// <summary>The key attribute the player chose for this option, if it offers one and the answer is one it offers.</summary>
    private static CFAbility? PickedKeyAbility(CFCharacterBuildData build, CFClassChoicePrototype choice)
    {
        foreach (var offer in choice.Choices)
        {
            if (offer.Kind != CFOptionChoiceKind.KeyAttribute)
                continue;

            foreach (var ability in offer.Abilities)
            {
                if (build.OptionPicks.Exists(pick => pick.Source == choice.ID && pick.Value == ability.ToString()))
                    return ability;
            }
        }

        return null;
    }

    /// <summary>Skills trained by the build's subclass picks and deity.</summary>
    public static List<string> TrainedSkills(IPrototypeManager prototypes, CFCharacterBuildData build)
    {
        var result = new List<string>();
        foreach (var choice in Selected(prototypes, build))
        {
            foreach (var skill in choice.TrainedSkills)
                result.Add(skill.Id);
        }

        if (SelectedDeity(prototypes, build) is { } deity)
        {
            foreach (var skill in deity.TrainedSkills)
                result.Add(skill.Id);
        }

        return result;
    }

    /// <summary>Puts an option in its slot, replacing the old one. A skill it now trains stops being a wasted pick.</summary>
    public static void Assign(IPrototypeManager prototypes, CFCharacterBuildData build, ProtoId<CFClassChoicePrototype> id)
    {
        if (!prototypes.TryIndex(id, out CFClassChoicePrototype? choice))
            return;

        build.ClassChoices.RemoveAll(existing =>
            prototypes.TryIndex(existing, out CFClassChoicePrototype? other) && (other.Slot == choice.Slot || SameGroup(other, choice)));
        build.ClassChoices.Add(id);
        DropRepeatedPicks(prototypes, build);
        DropFeatsWithoutTheirChoice(prototypes, build);
    }

    public static void AssignDeity(IPrototypeManager prototypes, CFCharacterBuildData build, ProtoId<CFDeityPrototype> id)
    {
        build.Deity = id;
        DropRepeatedPicks(prototypes, build);
    }

    /// <summary>Removes picks that no longer exist or no longer fit the build's class.</summary>
    public static void Sanitize(IPrototypeManager prototypes, CFCharacterBuildData build)
    {
        build.ClassChoices = Selected(prototypes, build)
            .Select(choice => new ProtoId<CFClassChoicePrototype>(choice.ID))
            .ToList();

        if (SelectedDeity(prototypes, build) == null)
            build.Deity = null;

        DropFeatsWithoutTheirChoice(prototypes, build);
    }

    private static void DropFeatsWithoutTheirChoice(IPrototypeManager prototypes, CFCharacterBuildData build)
    {
        build.ClassFeat = Kept(prototypes, build, build.ClassFeat);
        build.ClassFeatLevel2 = Kept(prototypes, build, build.ClassFeatLevel2);
        build.ClassFeatLevel4 = Kept(prototypes, build, build.ClassFeatLevel4);
    }

    private static ProtoId<CFFeatPrototype>? Kept(IPrototypeManager prototypes, CFCharacterBuildData build, ProtoId<CFFeatPrototype>? id)
    {
        return id is { } feat && prototypes.TryIndex(feat, out CFFeatPrototype? proto) && !MeetsRequirement(prototypes, build, proto)
            ? null
            : id;
    }

    private static void DropRepeatedPicks(IPrototypeManager prototypes, CFCharacterBuildData build)
    {
        var trained = TrainedSkills(prototypes, build);
        build.ClassTrainedSkills.RemoveAll(skill => trained.Contains(skill.Id));
    }
}
