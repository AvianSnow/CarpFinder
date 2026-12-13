using Content.Shared.CF.Combat;
using Content.Shared.CF.ZLevels.Core.EntitySystems;

namespace Content.Shared.CF.Planet;

/// <summary>
/// A creature that falls into a level with <see cref="CFLongDropComponent"/> from the level above carries its feet
/// until it lands, where <c>CFZLevelDamageSystem</c> adds them to the fall.
/// </summary>
public sealed partial class CFLongDropSystem : EntitySystem
{
    [SubscribeLocalEvent]
    private void OnFellIntoMap(Entity<CFCombatantComponent> ent, ref CFZLevelFallMapEvent args)
    {
        if (Transform(ent).MapUid is not { } map || !TryComp(map, out CFLongDropComponent? drop))
            return;

        EnsureComp<CFLongFallComponent>(ent).Feet += drop.Feet;
    }

    /// <summary>The extra feet a landing creature has fallen, removed as it is read.</summary>
    public int TakeExtraFeet(EntityUid creature)
    {
        if (!TryComp(creature, out CFLongFallComponent? fall))
            return 0;

        var feet = fall.Feet;
        RemComp<CFLongFallComponent>(creature);
        return feet;
    }
}
