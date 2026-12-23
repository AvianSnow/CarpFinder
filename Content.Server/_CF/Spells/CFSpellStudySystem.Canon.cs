using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Crafting;
using Content.Shared.Popups;
using Content.Shared.Verbs;

namespace Content.Server.CF.Spells;

public sealed partial class CFSpellStudySystem
{
    /// <summary>
    /// Student of the Canon (Player Core). Apply one adjustment to the original result.
    /// Deciphering never gets the extra improvement for recalling one's own faith.
    /// </summary>
    public CFDegree CanonResult(EntityUid user, CFSpellWritingComponent page, string skill, CFDegree roll, bool recall)
    {
        if (skill != "Religion" || page.Faith is not { } faith
            || CompOrNull<CFCombatOptionsComponent>(user)?.StudentOfTheCanon != true)
            return roll;

        if (roll == CFDegree.CriticalFailure)
            return CFDegree.Failure;

        if (recall && CompOrNull<CFExperienceComponent>(user)?.Build is { } build
            && CFClassChoices.SelectedDeity(_prototypes, build)?.ID == faith.Deity.Id)
            return CFDegrees.Improve(roll);

        return roll;
    }

    private bool CanRecallFaith(EntityUid user, Entity<CFSpellWritingComponent> page)
        => page.Comp.Faith != null && CanStudy(user, page) && !_conditions.Incapacitated(user)
            && _conditions.CanRecall(user, page.Owner);

    [SubscribeLocalEvent]
    private void OnFaithVerb(Entity<CFSpellWritingComponent> page, ref GetVerbsEvent<ExamineVerb> args)
    {
        var user = args.User;
        if (!args.CanAccess || !args.CanInteract || !CanRecallFaith(user, page))
            return;

        args.Verbs.Add(new ExamineVerb
        {
            Text = Loc.GetString("cf-page-recall-tenets"),
            Category = VerbCategory.Examine,
            Act = () => RecallFaith(user, page.Owner),
        });
    }

    /// <summary>The visible emblem identifies the faith without first deciphering the spell.</summary>
    public CFDegree? RecallFaith(EntityUid user, EntityUid item)
    {
        if (!TryComp(item, out CFSpellWritingComponent? page) || page.Faith is not { } faith
            || !CanRecallFaith(user, (item, page))
            || (!EntityManager.System<CFTomeSystem>().TryRecall(user)
                && !EntityManager.System<CFActionPoolSystem>().TrySpendActions(user, 1)))
            return null;

        _conditions.NoteRecall(user, item);
        var deity = _prototypes.Index(faith.Deity);
        var dc = CFCraftingRules.Dc(1, deity.Rarity);
        // Preserve the usual Recall Knowledge bonuses without the creature identification effects.
        var bonus = EntityManager.System<CFImplementSystem>().IsHolding(user, CFImplementKind.Tome) ? 1 : 0;
        if (CompOrNull<CFCombatOptionsComponent>(user)?.KeenRecollection == true
            && TryComp(user, out CFCombatantComponent? combat)
            && CFDefense.SkillRank(_prototypes, combat, "Religion") == CFProficiencyRank.Untrained)
            bonus += combat.Level - CFDefense.Improvisation(combat);
        var check = _conditions.RollSkillAgainst(user, "Religion", CFAbility.Wisdom, dc, out _, itemBonus: bonus);
        var degree = CanonResult(user, page, "Religion", check, recall: true);
        var text = degree switch
        {
            CFDegree.CriticalFailure => Loc.GetString(faith.FalseTenet),
            CFDegree.Failure => Loc.GetString("cf-page-tenet-forgotten"),
            CFDegree.Success => Loc.GetString(faith.Tenet),
            _ => Loc.GetString("cf-page-tenet-detail", ("tenet", Loc.GetString(faith.Tenet)),
                ("detail", Loc.GetString(deity.Description))),
        };
        _popup.PopupEntity(text, user, user, PopupType.Large);
        return degree;
    }
}
