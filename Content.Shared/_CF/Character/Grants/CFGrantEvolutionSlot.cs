using Content.Shared.Actions;
using Content.Shared.CF.Spells;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Character.Grants;

/// <summary>Divine and Primal Evolution each give a Sorcerer one slot shared by two spells.</summary>
public sealed partial class CFGrantEvolutionSlot : CFGrant
{
    [DataField(required: true)]
    public CFSpellTradition Tradition;

    [DataField(required: true)]
    public List<ProtoId<CFSpellPrototype>> Spells = new();

    public override void Apply(IEntityManager entities, CFGrantArgs args)
    {
        if (!CFCastingEntries.TryMain(entities, args.Mob, out var book) || book.Prepared
            || book.Id != CFCastingEntries.ClassEntry("Sorcerer") || book.Tradition != Tradition
            || book.EvolutionSpells.Count != 0)
            return;

        var actions = entities.System<SharedActionsSystem>();
        var features = entities.System<CFCharacterFeatureSystem>();
        foreach (var spell in Spells)
        {
            // A bloodline can already give a spell (for example, Angelic gives Heal).
            // Preserve its normal base-rank cast even when it wasn't a repertoire pick.
            if (!book.KnownAtRank.Exists(known => known.Spell == spell))
            {
                foreach (var action in actions.GetActions(args.Mob))
                {
                    if (entities.TryGetComponent<CFSpellComponent>(action.Owner, out var data)
                        && !entities.HasComponent<Content.Shared.CF.Items.CFItemSpellComponent>(action.Owner)
                        && data.Spell == spell && data.Rank > 0 && (data.Entry == "" || data.Entry == book.Id))
                    {
                        book.KnownAtRank.Add(new CFPreparedSlot(spell, data.Rank));
                        break;
                    }
                }
            }

            features.GrantSpell(args.Mob, spell, book.Id);
            book.EvolutionSpells.Add(spell);
        }

        CFCastingEntries.Dirty(entities, args.Mob);
    }
}
