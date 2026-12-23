using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Crafting;
using Content.Shared.CF.Languages;
using Content.Shared.CF.Magic;
using Content.Shared.CF.Spells;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Spells;

/// <summary>Decipher Writing, Player Core. Spell pages use the best trained skill for a tradition on the page.</summary>
public sealed partial class CFSpellStudySystem : EntitySystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFIdentifySystem _identify = default!;
    [Dependency] private CFLanguageSystem _languages = default!;
    [Dependency] private CFFightSystem _fight = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private MobStateSystem _mobs = default!;

    public static (string Skill, CFAbility Ability) StudySkill(CFSpellTradition tradition) => tradition switch
    {
        CFSpellTradition.Arcane => ("Arcana", CFAbility.Intelligence),
        CFSpellTradition.Divine => ("Religion", CFAbility.Wisdom),
        CFSpellTradition.Occult => ("Occultism", CFAbility.Intelligence),
        CFSpellTradition.Primal => ("Nature", CFAbility.Wisdom),
        _ => throw new ArgumentOutOfRangeException(nameof(tradition)),
    };

    private bool CanStudy(EntityUid user, Entity<CFSpellWritingComponent> page)
    {
        return _hands.IsHolding(user, page.Owner) && _mobs.IsAlive(user) && !_fight.IsFighting(user)
            && !_conditions.Has(user, CFConditionKind.Blinded)
            && _languages.Understands(user, page.Comp.Language)
            && HasComp<CFAbilityScoreComponent>(user) && HasComp<CFCombatantComponent>(user);
    }

    private (string Skill, CFAbility Ability)? ReadingSkill(EntityUid user, CFSpellPrototype spell)
    {
        var combat = Comp<CFCombatantComponent>(user);
        var abilities = Comp<CFAbilityScoreComponent>(user);
        (string Skill, CFAbility Ability)? best = null;
        var highest = int.MinValue;
        foreach (var tradition in spell.Traditions)
        {
            var choice = StudySkill(tradition);
            if (!CFDefense.CanAttemptTrainedAction(_prototypes, combat, choice.Skill))
                continue;
            var bonus = CFDefense.SkillModifier(_prototypes, combat, abilities, choice.Skill, choice.Ability,
                _conditions.SkillBonus(user, choice.Skill) + _identify.SeerBonus(user, choice.Skill));
            if (bonus > highest)
            {
                best = choice;
                highest = bonus;
            }
        }
        return best;
    }

    [SubscribeLocalEvent]
    private void OnUse(Entity<CFSpellWritingComponent> page, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (!StartReading(args.User, page.Owner))
            _popup.PopupEntity(Loc.GetString("cf-page-cannot-read"), args.User, args.User);
    }

    public bool StartReading(EntityUid user, EntityUid item)
    {
        if (!TryComp(item, out CFSpellWritingComponent? page) || !CanStudy(user, (item, page)))
            return false;

        var spell = _prototypes.Index(page.Spell);
        if (page.Readers.Contains(user))
        {
            ShowText(user, spell);
            return true;
        }

        if (ReadingSkill(user, spell) == null)
            return false;

        EnsureComp<CFSkillActionsComponent>(user);
        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, 15f,
            new CFReadSpellPageEvent(), eventTarget: user, used: item)
        {
            NeedHand = true,
            BreakOnMove = true,
            BreakOnDamage = true,
        });
    }

    [SubscribeLocalEvent]
    private void OnRead(Entity<CFSkillActionsComponent> ent, ref CFReadSpellPageEvent args)
    {
        if (args.Handled || args.Cancelled || args.Used is not { } item
            || !TryComp(item, out CFSpellWritingComponent? page) || !CanStudy(ent, (item, page)))
            return;
        args.Handled = true;
        var spell = _prototypes.Index(page.Spell);
        if (page.Readers.Contains(ent) || ReadingSkill(ent, spell) is not { } choice)
            return;
        var dc = CFCraftingRules.Dc(Math.Max(1, spell.Rank * 2 - 1), spell.Rarity);
        var result = _conditions.RollSkillAgainst(ent, choice.Skill, choice.Ability, dc, out _,
            itemBonus: _identify.SeerBonus(ent, choice.Skill) - (page.Failed.Contains(ent) ? 2 : 0));
        result = CanonResult(ent, page, choice.Skill, result, recall: false);
        if (result.IsSuccess())
        {
            page.Readers.Add(ent);
            page.Failed.Remove(ent);
            ShowText(ent, spell);
            return;
        }

        if (result == CFDegree.Failure)
            page.Failed.Add(ent);
        var message = result == CFDegree.Failure ? Loc.GetString("cf-page-failed") : Loc.GetString(page.Misreading);
        _popup.PopupEntity(message, ent, ent);
    }

    private void ShowText(EntityUid user, CFSpellPrototype spell)
    {
        _popup.PopupEntity(Loc.GetString("cf-page-read", ("name", spell.Name), ("text", spell.Summary)),
            user, user, PopupType.Large);
    }
}
