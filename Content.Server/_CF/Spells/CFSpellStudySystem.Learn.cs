using Content.Server.CF.Shop;
using Content.Shared.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Crafting;
using Content.Shared.CF.Shop;
using Content.Shared.CF.Spells;
using Content.Shared.DoAfter;
using Content.Shared.Verbs;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Spells;

public sealed partial class CFSpellStudySystem
{
    [Dependency] private CFCoinSystem _coins = default!;
    [Dependency] private CFSpellbookSystem _books = default!;
    [Dependency] private SharedActionsSystem _actions = default!;

    // Player Core, Learn a Spell. Material prices in copper for ranks supported through level 10.
    private static readonly int[] MaterialCosts = { 0, 200, 600, 1600, 3600, 7000 };

    [SubscribeLocalEvent]
    private void OnLearnVerb(Entity<CFSpellWritingComponent> page, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !TryComp(args.User, out CFSpellbookComponent? book))
            return;

        var user = args.User;
        foreach (var source in book.Entries)
        {
            if (!CanLearn(user, page, source.Id, out var entry, out var spell))
                continue;

            var price = MaterialCosts[spell.Rank];
            var tradition = CFCastingEntries.DisplayName(_prototypes, entry);
            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString("cf-page-learn", ("name", spell.Name), ("tradition", tradition),
                    ("price", CFCoins.FormatPrice(price))),
                Disabled = _coins.Total(user) < price,
                Act = () => StartLearning(user, page.Owner, entry.Id),
            });
        }
    }

    private bool CanLearn(EntityUid user, Entity<CFSpellWritingComponent> page, string entryId,
        out CFCastingEntry entry, out CFSpellPrototype spell)
    {
        entry = default!;
        spell = _prototypes.Index(page.Comp.Spell);
        // All four pages teach common spells. Spontaneous casters already have access to
        // these as level-up picks. Learning one cannot give them an extra repertoire slot.
        if (!CanStudy(user, page) || !page.Comp.Readers.Contains(user)
            || !TryComp(user, out CFSpellbookComponent? casting)
            || CFCastingEntries.Find(casting, entryId) is not { Prepared: true } book
            || spell.Rank < 1 || spell.Rank >= MaterialCosts.Length || spell.Rank >= book.PreparableSlots.Count
            || book.PreparableSlots[spell.Rank] <= 0 || !spell.HasTradition(book.Tradition)
            || book.Repertoire.Contains(page.Comp.Spell) || !_prototypes.HasIndex<EntityPrototype>("CF" + spell.ID))
            return false;

        var combat = Comp<CFCombatantComponent>(user);
        if (CFDefense.SkillRank(_prototypes, combat, StudySkill(book.Tradition).Skill) < CFProficiencyRank.Trained
            || TryComp(user, out CFSpellStudyComponent? study)
            && study.FailedAt.TryGetValue(page.Comp.Spell, out var level) && level >= combat.Level)
            return false;

        // A spell already granted by a different source can have a different casting entry.
        foreach (var action in _actions.GetActions(user))
        {
            if (TryComp(action, out CFSpellComponent? granted) && granted.Spell == page.Comp.Spell)
                return false;
        }

        entry = book;
        return true;
    }

    public bool StartLearning(EntityUid user, EntityUid item, string entryId)
    {
        if (!TryComp(item, out CFSpellWritingComponent? page)
            || !CanLearn(user, (item, page), entryId, out var entry, out var spell)
            || _coins.Total(user) < MaterialCosts[spell.Rank])
            return false;

        EnsureComp<CFSkillActionsComponent>(user);
        var ev = new CFLearnSpellEvent { Entry = entry.Id, Spell = page.Spell };
        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, 15f * spell.Rank,
            ev, eventTarget: user, used: item)
        {
            NeedHand = true,
            BreakOnMove = true,
            BreakOnDamage = true,
        });
    }

    [SubscribeLocalEvent]
    private void OnLearn(Entity<CFSkillActionsComponent> ent, ref CFLearnSpellEvent args)
    {
        if (args.Handled || args.Cancelled || args.Used is not { } item
            || !TryComp(item, out CFSpellWritingComponent? page) || page.Spell != args.Spell
            || !CanLearn(ent, (item, page), args.Entry, out var entry, out var spell))
            return;
        args.Handled = true;
        var price = MaterialCosts[spell.Rank];
        if (_coins.Total(ent) < price)
            return;

        var skill = StudySkill(entry.Tradition);
        var degree = _conditions.RollSkillAgainst(ent, skill.Skill, skill.Ability,
            CFCraftingRules.Dc(2 * spell.Rank - 1, spell.Rarity), out _);
        var spent = degree switch
        {
            CFDegree.Failure => 0,
            CFDegree.Success => price,
            _ => price / 2,
        };
        if (!_coins.TrySpend(ent, spent))
            return;

        var study = EnsureComp<CFSpellStudyComponent>(ent);
        if (degree.IsSuccess())
        {
            study.FailedAt.Remove(page.Spell);
            _books.AddToRepertoire(ent, page.Spell, entry.Id);
        }
        else
            study.FailedAt[page.Spell] = Comp<CFCombatantComponent>(ent).Level;

        var message = degree.IsSuccess() ? "cf-page-learned" : "cf-page-retry";
        _popup.PopupEntity(Loc.GetString(message, ("name", spell.Name), ("cost", CFCoins.FormatPrice(spent))), ent, ent);
    }
}

/// <summary>Failed study attempts are per character and spell, even across different copies.</summary>
[RegisterComponent]
public sealed partial class CFSpellStudyComponent : Component
{
    public readonly Dictionary<ProtoId<CFSpellPrototype>, int> FailedAt = new();
}
