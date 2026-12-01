using Content.Shared.CF.Character;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Character.Systems;

public sealed partial class CFSpellbookSystem : EntitySystem
{
    [Dependency] private CFCharacterFeatureSystem _feature = default!;
    [Dependency] private IPrototypeManager _protoMan = default!;


    // Adds a prepared spell slot with the spell at base rank, or unlimited if it's a cantrip.
    public void AddPreparedSpell(Entity<CFSpellbookComponent> ent, ProtoId<CFSpellPrototype> spell, int slots)
    {
        // Can't add the spell if it doesn't exist.
        if (!_protoMan.Resolve(spell, out var spellProto))
            return;
        _feature.GrantSpell(ent, spell);
        ent.Comp.Repertoire.Add(spell);
        if (spellProto.Rank < 1)
            return;

        //This part is just a placeholder so they actually get the spell until spell preparation gets a bit more fleshed out (next week :godo:).
        ent.Comp.PreparableSlots[spellProto.Rank] += 1;

        var spellSlot = new CFPreparedSlot(spell, spellProto.Rank);
        ent.Comp.PlannedSlots.Add(spellSlot);
        ent.Comp.PreparedSlots.Add(spellSlot);

        Dirty(ent);
    }
}
