using System.Linq;
using Content.Shared.CF.Character;
using Content.Shared.CF.Languages;
using Robust.Shared.Prototypes;

namespace Content.Client.CF.Character;

/// <summary>
/// How a character option reads: an ancestry's stats, a class's features, a background's boosts. The character
/// builder and the guidebook both describe options with these, so the two always say the same thing.
/// </summary>
public static class CFOptionText
{
    /// <summary>Both ancestry pickers filter by eligibility. Show what qualified the character as well.</summary>
    public static string AncestryFeatDescription(IPrototypeManager prototypes, CFFeatPrototype feat)
    {
        var description = Loc.GetString(feat.Description);
        if (feat.Ancestry is not { } id || !prototypes.TryIndex(id, out CFAncestryPrototype? ancestry))
            return description;

        var requirements = new List<string>
        {
            Loc.GetString(ancestry.Name),
            Loc.GetString("cf-character-builder-feat-level", ("level", feat.Level)),
        };
        if (feat.Prerequisites.Count > 0)
            requirements.AddRange(feat.Prerequisites);
        else
        {
            if (feat.RequiresFeats.Count > 0)
                requirements.Add(string.Join(" / ", feat.RequiresFeats.Select(required => Loc.GetString(prototypes.Index(required).Name))));
            if (feat.RequiresHeritage.Count > 0)
                requirements.Add(string.Join(" / ", feat.RequiresHeritage.Select(required => Loc.GetString(prototypes.Index(required).Name))));
        }

        var heading = Loc.GetString("cf-character-builder-feat-prerequisites", ("prerequisites", string.Join(", ", requirements)));
        return $"{heading}\n\n{description}";
    }

    public static string Stat(string locId, string value)
    {
        return Loc.GetString(locId, ("value", value));
    }

    public static string Feet(int feet)
    {
        return $"{feet} {Loc.GetString("cf-character-builder-feet")}";
    }

    public static string SizeName(CFSize size)
    {
        return Loc.GetString($"cf-size-{size.ToString().ToLower()}");
    }

    public static string JoinLanguages(IPrototypeManager prototypes, IEnumerable<ProtoId<CFLanguagePrototype>> ids)
    {
        return JoinLoc(ids.Select(id => prototypes.Index(id).Name));
    }

    public static string JoinLoc(IEnumerable<LocId> ids)
    {
        var names = ids.Select(id => Loc.GetString(id)).ToArray();
        return names.Length == 0 ? Loc.GetString("cf-character-builder-none") : string.Join(", ", names);
    }

    public static string FormatAbilities(IEnumerable<CFAbility> abilities)
    {
        var names = abilities.Select(AbilityName).ToArray();
        return names.Length == 0 ? Loc.GetString("cf-character-builder-none") : string.Join(", ", names);
    }

    public static string AbilityName(CFAbility ability)
    {
        return Loc.GetString($"cf-ability-{ability.ToString().ToLower()}");
    }

    /// <summary>Show all available key attributes on a class card before the player picks one.</summary>
    public static string ClassKeyAbilities(IPrototypeManager prototypes, CFClassPrototype cls)
    {
        var keys = prototypes.EnumeratePrototypes<CFClassChoicePrototype>()
            .Where(choice => !choice.Abstract && choice.Class == cls.ID && choice.KeyAbility.HasValue)
            .Select(choice => choice.KeyAbility!.Value)
            .Prepend(cls.KeyAbility)
            .Distinct()
            .ToArray();
        return keys.Length == 2
            ? Loc.GetString("cf-class-key-attribute-pair", ("first", AbilityName(keys[0])), ("second", AbilityName(keys[1])))
            : FormatAbilities(keys);
    }

    public static string FormatBoosts(IEnumerable<CFAbilityBoost> boosts)
    {
        var names = boosts.Select(boost => boost == CFAbilityBoost.Free
            ? Loc.GetString("cf-character-builder-free")
            : AbilityName((CFAbility)boost)).ToArray();
        return names.Length == 0 ? Loc.GetString("cf-character-builder-none") : string.Join(", ", names);
    }

    /// <summary>The skills a background trains or boosts, by name, each once.</summary>
    public static string FormatSkills(
        IPrototypeManager prototypes,
        IEnumerable<ProtoId<CFAbilitySkillPrototype>> boosts,
        IEnumerable<ProtoId<CFAbilitySkillPrototype>> trained)
    {
        var names = boosts.Concat(trained).Distinct().Select(id =>
        {
            if (prototypes.TryIndex(id, out CFAbilitySkillPrototype? skill))
                return Loc.GetString(skill.Name);
            return id.ToString();
        }).ToArray();
        return names.Length == 0 ? Loc.GetString("cf-character-builder-none") : string.Join(", ", names);
    }

    public static string? DescribeTrainedSkills(
        List<ProtoId<CFAbilitySkillPrototype>> skills,
        IReadOnlyDictionary<string, string> labels)
    {
        if (skills.Count == 0)
            return null;

        var names = skills.Select(skill => labels.GetValueOrDefault(skill.Id, skill.Id));
        return Loc.GetString("cf-character-builder-choice-trained", ("skills", string.Join(", ", names)));
    }

    public static string DescribeClass(CFClassPrototype cls)
    {
        var text = Loc.GetString(cls.Description);
        if (cls.Features.Count == 0)
            return text;

        var lines = new List<string> { text };
        foreach (var feature in cls.Features.OrderBy(feature => feature.Level).ThenBy(feature => feature.Name, StringComparer.Ordinal))
        {
            var name = feature.Unfinished
                ? Loc.GetString("cf-character-builder-feat-tba", ("name", feature.Name))
                : feature.Name;
            lines.Add($"Level {feature.Level}: {name}. {feature.Description}");
        }

        return string.Join("\n", lines);
    }

    public static string DescribeProficiencies(CFClassProficiencies proficiencies)
    {
        var lines = new List<string>();
        AppendProficiency(lines, Loc.GetString("cf-character-builder-prof-perception"), proficiencies.Perception);
        AppendProficiency(lines, Loc.GetString("cf-character-builder-prof-saves"), proficiencies.SavingThrows);
        AppendProficiency(lines, Loc.GetString("cf-character-builder-prof-skills"), proficiencies.Skills);
        AppendProficiency(lines, Loc.GetString("cf-character-builder-prof-attacks"), proficiencies.Attacks);
        AppendProficiency(lines, Loc.GetString("cf-character-builder-prof-defenses"), proficiencies.Defenses);
        return string.Join('\n', lines);
    }

    private static void AppendProficiency(List<string> lines, string label, CFProficiencyList list)
    {
        AddRank(lines, "cf-character-builder-trained", label, list.Trained);
        AddRank(lines, "cf-character-builder-expert", label, list.Expert);
        AddRank(lines, "cf-character-builder-master", label, list.Master);
        AddRank(lines, "cf-character-builder-legendary", label, list.Legendary);
    }

    private static void AddRank(List<string> lines, string loc, string label, List<string> items)
    {
        if (items.Count == 0)
            return;

        lines.Add(Loc.GetString(loc, ("items", $"{label}: {string.Join(", ", items)}")));
    }
}
