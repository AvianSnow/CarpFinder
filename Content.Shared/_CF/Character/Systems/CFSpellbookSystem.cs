using Content.Shared.CF.Character;
using Robust.Shared.Prototypes;

namespace Content.Shared._CF.Character.Systems;

public sealed class CFSpellbookSystem : EntitySystem
{
    [Dependency] private readonly CFCharacterFeatureSystem _feature = default!;

    // Used for easily adding a prepared spell to the caster.
    public void AddPreparedSpell(Entity<CFSpellbookComponent> ent, ProtoId<CFSpellPrototype> spell, int slots)
    {
        _feature.GrantSpell(ent, "Fear");
        // spell.PreparableSlots[1] += 1;
        // spell.Slots[1] += 1;
        var spellSlot = new CFPreparedSlot("Fear", 1);
        ent.Comp.PlannedSlots.Add(spellSlot);
        ent.Comp.PreparedSlots.Add(spellSlot);
        ent.Comp.Repertoire.Add("Fear");
    }
}
