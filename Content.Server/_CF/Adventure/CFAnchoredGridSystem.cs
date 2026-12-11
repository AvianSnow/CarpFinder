using System.Numerics;
using Content.Shared.Shuttles.Components;
using Content.Server.Shuttles.Events;
using Content.Server.Shuttles.Systems;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Server.CF.Adventure;

/// <summary>
/// Keeps a <see cref="CFAnchoredGridComponent"/> grid static. It does what stock's station anchor does: the grid's
/// shuttle is switched off, which makes its body static. Stock turns a grid back on when FTL sets it down over open
/// sky, so that is undone here too.
/// </summary>
public sealed partial class CFAnchoredGridSystem : EntitySystem
{
    [Dependency] private ShuttleSystem _shuttle = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;

    [SubscribeLocalEvent]
    private void OnStartup(Entity<CFAnchoredGridComponent> ent, ref ComponentStartup args)
    {
        Anchor(ent);
    }

    /// <summary>A shuttle that started after this component switched itself on again: switch it off.</summary>
    [SubscribeLocalEvent]
    private void OnMapInit(Entity<CFAnchoredGridComponent> ent, ref MapInitEvent args)
    {
        Anchor(ent);
    }

    [SubscribeLocalEvent]
    private void OnFtlCompleted(Entity<CFAnchoredGridComponent> ent, ref FTLCompletedEvent args)
    {
        Anchor(ent);
    }

    /// <summary>Makes a grid part of the world: static, and never switched on as a shuttle again.</summary>
    public void Anchor(EntityUid grid)
    {
        EnsureComp<CFAnchoredGridComponent>(grid);

        if (TryComp(grid, out ShuttleComponent? shuttle))
            shuttle.Enabled = false;

        if (!TryComp(grid, out PhysicsComponent? body))
            return;

        _physics.SetLinearVelocity(grid, Vector2.Zero, body: body);
        _physics.SetAngularVelocity(grid, 0f, body: body);
        _shuttle.Disable(grid, component: body);
    }
}
