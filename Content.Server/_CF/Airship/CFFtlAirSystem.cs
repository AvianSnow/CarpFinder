using Content.Server.Atmos.EntitySystems;
using Content.Server.CF.Adventure;
using Content.Server.CF.Outdoors;
using Content.Shared.Atmos.Components;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Airship;

/// <summary>
/// Gives the map a ship crosses during a jump the sky's air. Stock makes it with no air at all, so every tile round
/// the hull was space, and an airship has an open deck: its air leaked out and the crew suffocated on the way.
/// Only the air is taken from the sky world. The jump keeps stock's own backdrop, and nothing falls into the void there.
/// </summary>
public sealed partial class CFFtlAirSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private AtmosphereSystem _atmosphere = default!;

    [SubscribeLocalEvent]
    private void OnStartup(Entity<FTLMapComponent> ent, ref ComponentStartup args)
    {
        if (!_prototypes.TryIndex<EntityPrototype>(CFOutdoorsSystem.SkyWorld, out var sky)
            || !sky.TryComp(out MapAtmosphereComponent? air, Factory))
            return;

        _atmosphere.SetMapAtmosphere(ent, air.Space, air.Mixture);
    }
}
