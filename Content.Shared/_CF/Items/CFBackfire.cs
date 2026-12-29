using Content.Shared.CF.Factions;
using Content.Shared.Inventory;

namespace Content.Shared.CF.Items;

/// <summary>A cloak that guards against its wearer's own side: their allies' spells and bombs, and their own (Backfire Mantle).</summary>
[RegisterComponent]
public sealed partial class CFBackfireComponent : Component
{
    /// <summary>A circumstance bonus to Reflex saves against such spells.</summary>
    [DataField]
    public int SaveBonus = 1;

    /// <summary>Resistance to the splash of such bombs, whatever its type.</summary>
    [DataField]
    public int SplashResistance = 3;
}

public sealed partial class CFBackfireSystem : EntitySystem
{
    private const string Slot = "neck";

    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private CFFactionSystem _factions = default!;

    public int SaveBonus(EntityUid wearer, EntityUid caster) => Worn(wearer, caster)?.SaveBonus ?? 0;

    public int SplashResistance(EntityUid wearer, EntityUid thrower) => Worn(wearer, thrower)?.SplashResistance ?? 0;

    /// <summary>The mantle, when what comes at its wearer comes from their own party or from themselves.</summary>
    private CFBackfireComponent? Worn(EntityUid wearer, EntityUid source)
    {
        return _inventory.TryGetSlotEntity(wearer, Slot, out var cloak)
               && TryComp(cloak, out CFBackfireComponent? mantle)
               && (wearer == source || _factions.GetAlliance(wearer, source) == CFAlliance.Party)
            ? mantle
            : null;
    }
}
