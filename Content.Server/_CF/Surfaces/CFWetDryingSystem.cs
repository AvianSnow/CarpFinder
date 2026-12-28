using Content.Server.CF.Temperature;
using Content.Shared.CF.Surfaces;
using Content.Shared.Interaction;
using Robust.Shared.Timing;

namespace Content.Server.CF.Surfaces;

/// <summary>Wet creatures dry beside a burning fireplace, bonfire or furnace. Fire is server-side, so this is too.</summary>
public sealed partial class CFWetDryingSystem : EntitySystem
{
    private const float Range = 2.5f;
    private const float DryAfterSeconds = 6f;
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(1);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private CFFireplaceSystem _fireplaces = default!;
    [Dependency] private CFWetSystem _wet = default!;

    private TimeSpan _next;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = now + Every;

        // Each creature once, however many fires it sits between.
        var warm = new HashSet<Entity<CFWetComponent>>();
        var fires = EntityQueryEnumerator<CFFireplaceComponent, TransformComponent>();
        while (fires.MoveNext(out var fire, out _, out var xform))
        {
            if (!_fireplaces.IsBurning(fire))
                continue;

            foreach (var creature in _lookup.GetEntitiesInRange<CFWetComponent>(xform.Coordinates, Range))
            {
                if (!warm.Contains(creature) && _interaction.InRangeUnobstructed(fire, creature.Owner, Range))
                    warm.Add(creature);
            }
        }

        foreach (var creature in warm)
        {
            creature.Comp.Warmed += (float) Every.TotalSeconds;
            if (creature.Comp.Warmed >= DryAfterSeconds)
                _wet.Dry(creature);
        }
    }
}
