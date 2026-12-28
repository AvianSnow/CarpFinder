using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Effects;

namespace Content.Shared.CF.Combat;

public sealed partial class CFConditionSystem
{
    /// <summary>The die Assurance stands in for. A 10 is never a natural 1 or 20, so the degree is not shifted.</summary>
    private const int AssuredDie = 10;

    /// <summary>What an assured check with this skill comes to: 10 and the proficiency bonus, and nothing else.</summary>
    public int AssuredResult(EntityUid user, string skill)
    {
        if (!TryComp(user, out CFCombatantComponent? combat))
            return AssuredDie;

        return AssuredDie + CFSkills.ProficiencyBonus(combat.Level, CFDefense.SkillRank(_prototypes, combat, skill));
    }

    /// <summary>
    /// Whether this check is not rolled, because the character has Assurance switched on for a skill it is trained in.
    /// Assurance is a fortune effect: with a misfortune waiting the two cancel, and <paramref name="cancelled"/> says to
    /// roll one plain die.
    /// </summary>
    private bool IsAssured(EntityUid user, string skill, out int modifier, out bool cancelled)
    {
        modifier = 0;
        cancelled = false;
        if (!TryComp(user, out CFSkillFeatsComponent? feats) || !feats.Assured || feats.AssuredSkill != skill
            || !TryComp(user, out CFCombatantComponent? combat)
            || CFDefense.SkillRank(_prototypes, combat, skill) < CFProficiencyRank.Trained)
            return false;

        if (TryComp(user, out CFBonusesComponent? bonuses) && bonuses.MisfortuneUntil > _timing.CurTime)
        {
            cancelled = true;
            return false;
        }

        modifier = AssuredResult(user, skill) - AssuredDie;
        return true;
    }
}
