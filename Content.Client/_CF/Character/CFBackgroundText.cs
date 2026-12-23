using System.Linq;
using Content.Shared.CF.Character;
using Content.Shared.CF.Character.Grants;
using Robust.Shared.Prototypes;

namespace Content.Client.CF.Character;

/// <summary>Show the same background benefits in the picker, guidebook and journal.</summary>
public static class CFBackgroundText
{
    public static string Boosts(CFBackgroundPrototype background)
    {
        var choices = CFAttributeMath.BackgroundBoostChoices(background);
        if (choices.Count == 0)
            return Loc.GetString("cf-character-builder-boost-background-free");
        var restricted = choices.Count == 2
            ? Loc.GetString("cf-background-either-boost",
                ("first", CFOptionText.AbilityName(choices[0])), ("second", CFOptionText.AbilityName(choices[1])))
            : CFOptionText.FormatAbilities(choices);
        return Loc.GetString("cf-background-boost-choice", ("choices", restricted));
    }

    public static string Training(IPrototypeManager prototypes, CFBackgroundPrototype background)
    {
        var lores = background.Grants.OfType<CFGrantLore>()
            .Select(grant => Loc.GetString("cf-background-named-lore", ("subject", grant.Lore))).ToArray();
        if (lores.Length == 0)
            return Loc.GetString("cf-guide-skills",
                ("names", CFOptionText.FormatSkills(prototypes, background.SkillBoosts, background.TrainedSkills)));

        var skills = CFSkills.BackgroundSkillSlots(background)
            .Where(id => id.Id != "Lore")
            .Select(id => Loc.GetString(prototypes.Index(id).Name))
            .Concat(lores).Distinct();
        return Loc.GetString("cf-guide-skills", ("names", string.Join(", ", skills)));
    }

    public static string Feats(IPrototypeManager prototypes, CFBackgroundPrototype background)
    {
        if (background.SkillFeats.Count == 0)
            return string.Empty;

        var names = background.SkillFeats.Select(id =>
        {
            var feat = prototypes.Index(id);
            var name = Loc.GetString(feat.Name);
            return feat.PendingAction ? Loc.GetString("cf-character-builder-feat-tba", ("name", name)) : name;
        });
        return Loc.GetString("cf-guide-skill-feats", ("names", string.Join(", ", names)));
    }
}
