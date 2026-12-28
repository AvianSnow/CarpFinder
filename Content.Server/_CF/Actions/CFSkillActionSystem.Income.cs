using Content.Server.CF.Shop;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Crafting;
using Content.Shared.CF.Quests;
using Content.Shared.CF.Shop;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Verbs;

namespace Content.Server.CF.Actions;

public sealed partial class CFSkillActionSystem
{
    private static readonly CFAbilitySkill[] Jobs =
    {
        CFAbilitySkill.Crafting,
        CFAbilitySkill.Lore,
        CFAbilitySkill.Performance,
        CFAbilitySkill.Diplomacy,
    };

    [SubscribeLocalEvent]
    private void OnJobBoard(Entity<CFQuestBoardComponent> board, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        foreach (var skill in Jobs)
        {
            if (!CanWork(user, board.Owner, skill, out var level, out var rank))
                continue;
            var name = Loc.GetString($"cf-job-{skill.ToString().ToLowerInvariant()}");
            var price = CFCoins.FormatPrice(CFEarnIncome.Pay(PayLevel(user, skill, level), rank, CFDegree.Success));
            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString("cf-job-start", ("job", name), ("pay", price)),
                Act = () => StartJob(user, board.Owner, skill),
            });
        }
    }

    private bool CanWork(EntityUid user, EntityUid board, CFAbilitySkill skill, out int level, out CFProficiencyRank rank)
    {
        level = 0;
        rank = CFProficiencyRank.Untrained;
        if (skill is not (CFAbilitySkill.Crafting or CFAbilitySkill.Performance or CFAbilitySkill.Lore)
            && !(skill == CFAbilitySkill.Diplomacy && CompOrNull<CFCombatOptionsComponent>(user)?.BargainHunter == true)
            || !HasComp<CFQuestBoardComponent>(board)
            || !TryComp(user, out CFCombatantComponent? combat) || !HasComp<CFAbilityScoreComponent>(user)
            || CompOrNull<CFSkillActionsComponent>(user)?.Worked == true
            || !_mobState.IsAlive(user) || EntityManager.System<CFFightSystem>().IsFighting(user)
            || !EntityManager.System<SharedInteractionSystem>().InRangeUnobstructed(user, board))
            return false;

        level = Math.Clamp(combat.Level, 0, CFExperienceComponent.MaxLevel);
        rank = CFDefense.SkillRank(_prototypes, combat, skill.ToString());
        return rank >= CFProficiencyRank.Trained;
    }

    /// <summary>A smuggler who knows the underworld hears of jobs that pay as if they were a level higher.</summary>
    public int PayLevel(EntityUid user, CFAbilitySkill skill, int level)
    {
        var smuggling = skill == CFAbilitySkill.Lore && Options(user).ExperiencedSmuggler
            && CompOrNull<CFCombatantComponent>(user)?.LoreNames.Contains(Loc.GetString("cf-pick-loreunderworld")) == true;
        return Math.Min(level + (smuggling ? 1 : 0), CFExperienceComponent.MaxLevel);
    }

    public bool StartJob(EntityUid user, EntityUid board, CFAbilitySkill skill)
    {
        if (!CanWork(user, board, skill, out var level, out _))
            return false;
        EnsureComp<CFSkillActionsComponent>(user);
        var ev = new CFEarnIncomeDoAfterEvent { Skill = skill, Level = level };
        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, WorkSeconds, ev, user, board)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            DistanceThreshold = 2f,
        });
    }

    [SubscribeLocalEvent]
    private void OnJobFinished(Entity<CFSkillActionsComponent> ent, ref CFEarnIncomeDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } board
            || !CanWork(ent, board, args.Skill, out _, out var rank))
            return;

        args.Handled = true;
        ent.Comp.Worked = true;
        Dirty(ent);
        var ability = args.Skill is CFAbilitySkill.Performance or CFAbilitySkill.Diplomacy ? CFAbility.Charisma : CFAbility.Intelligence;
        var degree = _conditions.RollSkillAgainst(ent, args.Skill.ToString(), ability, CFCraftingRules.LevelDc(args.Level), out _);
        var pay = PayLevel(ent, args.Skill, args.Level);
        var professional = args.Skill == CFAbilitySkill.Lore
            && CompOrNull<CFCombatOptionsComponent>(ent)?.ExperiencedProfessional == true;
        var copper = professional
            ? CFEarnIncome.ProfessionalPay(pay, rank, degree)
            : CFEarnIncome.Pay(pay, rank, degree);
        EntityManager.System<CFCoinSystem>().Pay(ent, copper);
        var text = copper == 0 ? Loc.GetString("cf-job-unpaid")
            : Loc.GetString("cf-job-paid", ("pay", CFCoins.FormatPrice(copper)));
        _popup.PopupEntity(text, ent, ent);
    }
}
