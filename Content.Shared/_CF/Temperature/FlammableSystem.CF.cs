using Content.Shared.Atmos.Components;

namespace Content.Shared.Atmos.EntitySystems;

// CarpFinder: upstream made FlammableComponent writable only by FlammableSystem, and gave FirestackFade no setter.
// A CF fireplace flares while it has fuel and dies down without it (CFFireplaceSystem), so it sets the fade here.
public abstract partial class FlammableSystem
{
    /// <summary>
    /// How fast the fire's stacks change each tick: negative dies down, positive flares up.
    /// </summary>
    public void SetFirestackFade(Entity<FlammableComponent?> ent, float fade)
    {
        if (!Resolve(ent, ref ent.Comp, false) || ent.Comp.FirestackFade.Equals(fade))
            return;

        ent.Comp.FirestackFade = fade;
        Dirty(ent.Owner, ent.Comp);
    }
}
