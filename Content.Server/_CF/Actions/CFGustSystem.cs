using Content.Server.Atmos.EntitySystems;
using Content.Server.CF.Temperature;
using Content.Shared.Atmos.Components;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Effects.Areas;
using Content.Shared.CF.Surfaces;
using Content.Shared.Chemistry.Components;
using Content.Shared.Popups;

namespace Content.Server.CF.Actions;

/// <summary>
/// What a gust of wind does (<see cref="CFGustEffect"/>, Wing-Beat Gust): small flames around the user go out, a
/// creature burning there stops burning, and breath clouds and smoke there blow away. Stock fire is server-side, so
/// this is too.
/// </summary>
public sealed partial class CFGustSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ServerFlammableSystem _flammable = default!;
    [Dependency] private CFBonusSystem _bonuses = default!;
    [Dependency] private CFBreathGasSystem _gas = default!;
    [Dependency] private CFSurfaceReactionSystem _surfaces = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    [SubscribeLocalEvent]
    private void OnGust(Entity<CFCombatantComponent> ent, ref CFGustEvent args)
    {
        var at = _transform.GetMapCoordinates(ent);
        var tiles = args.Feet / CFAreaGrid.FeetPerTile + 0.5f;

        foreach (var flame in _lookup.GetEntitiesInRange<FlammableComponent>(at, tiles))
        {
            // A hearth or a brazier is too big a fire for wings.
            if (!flame.Comp.OnFire || HasComp<CFFireplaceComponent>(flame))
                continue;

            _flammable.TryExtinguish((flame, flame.Comp));
        }

        foreach (var fire in _lookup.GetEntitiesInRange<CFSurfaceFireComponent>(at, tiles))
        {
            _surfaces.PutOut(fire);
        }

        // Persistent fire on a creature is its clothes or fur burning: the gust puts it out.
        foreach (var burning in _lookup.GetEntitiesInRange<CFPersistentDamageComponent>(at, tiles))
        {
            _bonuses.TryRecoverPersistent(burning, "Fire", dc: 0, d20: 20);
        }

        _gas.Disperse(at, args.Feet);
        foreach (var smoke in _lookup.GetEntitiesInRange<SmokeComponent>(at, tiles))
        {
            QueueDel(smoke);
        }

        foreach (var gas in _lookup.GetEntitiesInRange<CFGasTileComponent>(at, tiles))
        {
            // A breath's own tiles went with Disperse.
            if (gas.Comp.Cloud == null)
                QueueDel(gas);
        }

        _popup.PopupEntity(Loc.GetString("cf-act-wing-gust-popup"), ent, PopupType.Small);
    }
}
