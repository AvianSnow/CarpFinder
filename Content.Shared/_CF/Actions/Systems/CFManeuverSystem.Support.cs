using Content.Shared.CF.Classes;
using Content.Shared.CF.Items;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Crafting;
using Content.Shared.CF.Time;
using Content.Shared.Examine;
using Content.Shared.Mobs.Components;
using Content.Shared.Verbs;
using Robust.Shared.Utility;

namespace Content.Shared.CF.Actions;

/// <summary>Reposition, Aid, and Recall Knowledge.</summary>
public sealed partial class CFManeuverSystem
{
    private const int AidDc = 15;

    private const int RepositionBackfireFeet = 5;

    /// <summary>Creatures have no trait data yet, so a character uses whichever of these it knows best.</summary>
    private static readonly (string Skill, CFAbility Ability)[] RecallSkills =
    {
        ("Arcana", CFAbility.Intelligence),
        ("Nature", CFAbility.Wisdom),
        ("Occultism", CFAbility.Intelligence),
        ("Religion", CFAbility.Wisdom),
        ("Society", CFAbility.Intelligence),
    };

    private static readonly CFDefenseType[] Saves =
    {
        CFDefenseType.Fortitude,
        CFDefenseType.Reflex,
        CFDefenseType.Will,
    };

    [Dependency] private ExamineSystemShared _examine = default!;

    /// <summary>
    /// One action, Athletics against Fortitude, when stock's move-pulled input is used on a grabbed creature.
    /// Stock then moves it. On a critical failure the target shoves the user 5 feet instead.
    /// </summary>
    public bool TryReposition(EntityUid user, EntityUid target) => TryReposition(user, target, out _);

    public bool TryReposition(EntityUid user, EntityUid target, out int feet)
    {
        feet = 0;
        if (!_net.IsServer || !HasStats(user) || _conditions.Has(user, CFConditionKind.Restrained)
            || !_sizes.CanManeuver(user, target) || !_actions.TrySpendActions(user, 1))
            return false;

        return ResolveReposition(user, target, out feet);
    }

    private bool ResolveReposition(EntityUid user, EntityUid target, out int feet)
    {
        feet = 0;
        var degree = _conditions.RollSkill(user, target, "Athletics", CFAbility.Strength, CFDefenseType.Fortitude, attackTrait: true, map: CFAttackMap.Count);
        if (degree.IsSuccess())
        {
            feet = degree == CFDegree.CriticalSuccess ? 10 : 5;
            return true;
        }

        if (degree == CFDegree.CriticalFailure)
            _conditions.Push(target, user, RepositionBackfireFeet);

        _popup.PopupEntity(Loc.GetString("cf-act-reposition-fail"), user, user);
        return false;
    }

    [SubscribeLocalEvent]
    private void OnGetVerbs(Entity<CFCombatantComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        var user = args.User;
        if (_net.IsServer && args.CanInteract && args.CanAccess && user != ent.Owner && CanDisarm(user, ent))
        {
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("cf-disarming-disarm"),
                Act = () => TryDisarm(user, ent),
            });
        }

        if (user == ent.Owner && args.CanInteract && args.CanAccess && CanLeapVertically(user))
        {
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("cf-act-vertical-leap"),
                Act = () => TryVerticalLeap(user),
            });
        }

        if (user == ent.Owner && args.CanInteract && args.CanAccess
            && TryComp(user, out CFShoveStrideComponent? stride) && !stride.Following && stride.Expires > _timing.CurTime)
        {
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("cf-act-shove-stride"),
                Act = () => TryShoveStride(user, stride),
            });
        }

        if (!args.CanAccess || !args.CanInteract || user == ent.Owner || !HasStats(user) || _factions.CanHarm(user, ent))
            return;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("cf-act-aid"),
            Act = () => PerformBasic(user, CFBasicAction.Aid, ent),
        });
    }

    public int AidModifier(EntityUid helper)
    {
        var modifier = _conditions.PerceptionModifier(helper);
        if (CompOrNull<CFCombatOptionsComponent>(helper)?.CooperativeNature == true)
            modifier += _bonuses.Total(helper, CFBonusStat.Perception, circumstanceFloor: 4)
                - _bonuses.Total(helper, CFBonusStat.Perception);
        return modifier;
    }

    /// <summary>
    /// One action now, and the result waits for the ally's next check. The printed Aid uses whichever check fits
    /// what the helper describes, and there is no one to ask, so this rolls Perception.
    /// </summary>
    public bool TryAid(EntityUid helper, EntityUid ally)
    {
        if (!_net.IsServer || !_actions.TrySpendActions(helper, 1))
            return false;

        var degree = CFDefense.Roll(_random, AidModifier(helper), AidDc);
        var bonus = degree switch
        {
            CFDegree.CriticalSuccess => CFDefense.PerceptionRank(_prototypes, CompOrNull<CFCombatantComponent>(helper)) switch
            {
                CFProficiencyRank.Legendary => 4,
                CFProficiencyRank.Master => 3,
                _ => 2,
            },
            CFDegree.Success => 1,
            CFDegree.CriticalFailure => -1,
            _ => 0,
        };

        if (bonus != 0)
            _conditions.SetAid(ally, bonus);

        _popup.PopupEntity(Loc.GetString(bonus > 0 ? "cf-act-aid-success" : "cf-act-aid-fail"), ally, helper);
        return bonus > 0;
    }

    [SubscribeLocalEvent]
    private void OnGetExamineVerbs(Entity<CFCombatantComponent> ent, ref GetVerbsEvent<ExamineVerb> args)
    {
        var user = args.User;
        if (user == ent.Owner || !HasStats(user) || !HasComp<MobStateComponent>(ent))
            return;

        args.Verbs.Add(new ExamineVerb
        {
            Text = Loc.GetString("cf-act-recall"),
            Message = Loc.GetString("cf-act-recall-message"),
            Category = VerbCategory.Examine,
            Icon = new SpriteSpecifier.Texture(new("/Textures/Interface/VerbIcons/information.svg.192dpi.png")),
            Act = () => PerformBasic(user, CFBasicAction.RecallKnowledge, ent),
        });
    }

    /// <summary>
    /// One action and a secret check against the DC for the creature's level. Each character gets one try per
    /// creature. A critical failure tells it something false, and it looks just like the truth.
    /// </summary>
    /// <param name="free">The check is part of another action, such as Hunt Prey with Monster Hunter, and costs nothing more.</param>
    public CFDegree? TryRecall(EntityUid user, EntityUid target, bool free = false, CFDegree? assessment = null)
    {
        if (!_net.IsServer)
            return null;

        if (assessment is { } hit)
        {
            if (!hit.IsSuccess())
                return null;

            var condition = _conditions.Ensure(target);
            if (condition.AssessmentImmuneUntil > _timing.CurTime)
                return null;

            var clocks = EntityQueryEnumerator<CFTimeComponent>();
            var duration = clocks.MoveNext(out var clock) && clock.TryGetRealSeconds(86400f, CFTimeScale.CarpFinder, out var seconds)
                ? TimeSpan.FromSeconds(seconds) : TimeSpan.FromHours(6);
            condition.AssessmentImmuneUntil = _timing.CurTime + duration;
            free = true;
        }

        var tomeRecall = !free && _tomes.TryRecall(user);
        if (!tomeRecall && (!_conditions.CanRecall(user, target) || !free && !_actions.TrySpendActions(user, 1)))
            return null;

        _conditions.NoteRecall(user, target);
        var level = CompOrNull<CFCombatantComponent>(target)?.Level ?? 0;
        var style = CompOrNull<CFCombatOptionsComponent>(user);

        var bonus = RecallCircumstanceBonus(user, target, free, assessment);
        var degree = RollRecall(user, CFCraftingRules.LevelDc(level), bonus);
        if (tomeRecall && degree.IsSuccess())
            Comp<CFTomeTrainingComponent>(user).Insight = target;

        // The Mastermind racket: an identified creature is off-guard to the Rogue for a while.
        if (style is { MastermindRecall: true } && degree.IsSuccess())
            _conditions.SetOffGuardTo(target, user, degree == CFDegree.CriticalSuccess ? 60f : 6f);

        if (style is { MonsterHunter: true } && style.Prey == target
            && (degree == CFDegree.CriticalSuccess || degree == CFDegree.Success && style.MasterMonsterHunter))
            _bonuses.ShareHunt(user, target, style.MonsterWarden);

        var text = degree == CFDegree.Failure && style is { DubiousKnowledge: true }
            ? DubiousText(target, level)
            : RecallText(target, level, degree);
        _examine.SendExamineTooltip(user, target, FormattedMessage.FromMarkupOrThrow(text), getVerbs: false, centerAtCursor: false);
        return degree;
    }

    /// <summary>Outwit, Observational Analysis, Combat Assessment and a held tome do not stack.</summary>
    public int RecallCircumstanceBonus(EntityUid user, EntityUid target, bool free, CFDegree? assessment)
    {
        var style = CompOrNull<CFCombatOptionsComponent>(user);
        if (assessment == CFDegree.CriticalSuccess || free && style is { ObservationalAnalysis: true }
            || style is { PreyOutwit: true } && style.Prey == target)
            return 2;

        return _implements.IsHolding(user, CFImplementKind.Tome) ? 1 : 0;
    }

    private CFDegree RollRecall(EntityUid user, int dc, int circumstance)
    {
        var best = RecallSkills[0];
        var bestModifier = int.MinValue;
        var bestKeen = 0;
        var keenRecollection = CompOrNull<CFCombatOptionsComponent>(user)?.KeenRecollection == true;
        if (TryComp(user, out CFCombatantComponent? combat) && TryComp(user, out CFAbilityScoreComponent? abilities))
        {
            foreach (var option in RecallSkills)
            {
                var modifier = CFDefense.SkillModifier(_prototypes, combat, abilities, option.Skill, option.Ability,
                    _conditions.SkillBonus(user, option.Skill, circumstanceFloor: circumstance));

                // Keen Recollection: an untrained skill counts the Investigator's level.
                var keen = keenRecollection && CFDefense.SkillRank(_prototypes, combat, option.Skill) < CFProficiencyRank.Trained
                    ? combat.Level - CFDefense.Improvisation(combat)
                    : 0;
                if (modifier + keen <= bestModifier)
                    continue;

                best = option;
                bestModifier = modifier + keen;
                bestKeen = keen;
            }
        }

        // Esoteric Lore: a Thaumaturge's Charisma-based lore for any creature, when that is the better modifier.
        if (CompOrNull<CFCombatOptionsComponent>(user)?.EsotericLore == true
            && TryComp(user, out CFCombatantComponent? lorekeeper)
            && TryComp(user, out CFAbilityScoreComponent? charm))
        {
            var rank = LoreRank(lorekeeper.Level);
            var esoteric = charm.GetModifier(CFAbility.Charisma) + CFSkills.ProficiencyBonus(lorekeeper.Level, rank) + circumstance;
            if (esoteric > bestModifier)
                bestKeen += esoteric - bestModifier;
        }

        // The roll works the modifier out again, so what it does not count is passed along. Assurance then leaves it out.
        var extra = _conditions.SkillBonus(user, best.Skill, circumstanceFloor: circumstance)
                    - _conditions.SkillBonus(user, best.Skill);
        return _conditions.RollSkillAgainst(user, best.Skill, best.Ability, dc, out _, itemBonus: bestKeen + extra);
    }

    public bool Whisper(EntityUid user, EntityUid target)
    {
        if (!_net.IsServer || user == target || !HasStats(target) || !_bonuses.TryWhisper(user, target))
            return false;

        var text = Loc.GetString("cf-whispers-save", ("save", WeakestSave(target).ToString()));
        var weaknesses = _bonuses.DescribeDefenses(target);
        text += weaknesses.Length > 0 ? weaknesses : "\n" + Loc.GetString("cf-whispers-none");
        _examine.SendExamineTooltip(user, target, FormattedMessage.FromMarkupOrThrow(text), getVerbs: false, centerAtCursor: false);
        return true;
    }

    /// <summary>Dubious Knowledge: a failure recalls one thing that is true and one that is not, in no telling order.</summary>
    public string DubiousText(EntityUid target, int level)
    {
        var truth = RecallText(target, level, CFDegree.Success);
        var error = RecallText(target, level, CFDegree.CriticalFailure);
        var (first, second) = _random.Next(2) == 0 ? (truth, error) : (error, truth);
        return Loc.GetString("cf-act-recall-dubious") + "\n" + first + "\n" + second;
    }

    public string RecallText(EntityUid target, int level, CFDegree degree)
    {
        var weakest = WeakestSave(target);
        switch (degree)
        {
            case CFDegree.CriticalSuccess:
                var armor = CompOrNull<CFCombatantComponent>(target)?.ArmorClass ?? 10;
                return Loc.GetString("cf-act-recall-critical", ("level", level), ("save", weakest.ToString()), ("ac", armor))
                    + _bonuses.DescribeDefenses(target, includeResistances: true);
            case CFDegree.Success:
                return Loc.GetString("cf-act-recall-success", ("level", level), ("save", weakest.ToString()))
                    + _bonuses.DescribeDefenses(target);
            case CFDegree.CriticalFailure:
                var wrong = Saves[(Array.IndexOf(Saves, weakest) + _random.Next(1, Saves.Length)) % Saves.Length];
                return Loc.GetString("cf-act-recall-success", ("level", level + _random.Next(1, 4)), ("save", wrong.ToString()));
            default:
                return Loc.GetString("cf-act-recall-fail");
        }
    }

    private CFDefenseType WeakestSave(EntityUid target)
    {
        var weakest = Saves[0];
        var lowest = int.MaxValue;
        var combat = CompOrNull<CFCombatantComponent>(target);
        var abilities = CompOrNull<CFAbilityScoreComponent>(target);
        foreach (var save in Saves)
        {
            var modifier = CFDefense.SaveModifier(_prototypes, combat, abilities, save);
            if (modifier >= lowest)
                continue;

            weakest = save;
            lowest = modifier;
        }

        return weakest;
    }
}
