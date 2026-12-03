using Content.Shared.CF.Character;
using Content.Shared.CF.Spells;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Character;

/// <summary>Stores what a prepared caster wants to prepare. It comes from a client, so it is checked here.</summary>
public sealed partial class CFSpellPreparationSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    [SubscribeNetworkEvent]
    private void OnPlan(CFPlanPreparationEvent ev, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } caster || !TryComp(caster, out CFSpellbookComponent? book))
            return;

        TrySetPlan((caster, book), ev.Slots, ev.Entry);
    }

    /// <param name="entry">The casting entry being planned. Empty is the main one.</param>
    public bool TrySetPlan(Entity<CFSpellbookComponent> caster, List<CFPreparedSlot> plan, string entry = "")
    {
        // The entry comes from a client: one the caster does not have is refused, not swapped for the main one.
        var book = entry.Length == 0 ? CFCastingEntries.Main(caster.Comp) : CFCastingEntries.Find(caster.Comp, entry);
        if (book == null || !book.Prepared || !CFPreparedSpells.IsValidPlan(book, plan))
            return false;

        // A lower rank spell can go in a higher slot, where it is heightened. The other way round cannot happen.
        foreach (var slot in plan)
        {
            if (!_prototypes.TryIndex(slot.Spell, out var spell) || spell.Rank > slot.Rank)
                return false;
        }

        book.PlannedSlots = new List<CFPreparedSlot>(plan);
        Dirty(caster);
        return true;
    }
}
