using Content.Shared.CF.Adventure;
using System.Numerics;
using Content.Shared.Shuttles.Components;
using Content.Server.Shuttles.Events;
using Content.Server.Shuttles.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Server.CF.Adventure;

/// <summary>
/// Keeps a <see cref="CFAnchoredGridComponent"/> grid static. It does what stock's station anchor does: the grid's
/// shuttle is switched off, which makes its body static. Stock turns a grid back on when FTL sets it down over open
/// sky, so that is undone here too. Its tiles are not broken by a ship that rams it, and it never splits: stock
/// split a ring of roof that a ship had cut through into a new grid, which was an ordinary shuttle and drifted off.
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

    /// <summary>A piece that split off anyway (an explosion through a level) is part of the world too.</summary>
    [SubscribeLocalEvent]
    private void OnSplit(Entity<CFAnchoredGridComponent> ent, ref PostGridSplitEvent args)
    {
        Anchor(args.Grid);
        if (args.OldGrid == ent.Owner && args.Grid != ent.Owner)
            ent.Comp.Pieces.Add(args.Grid);
    }

    /// <summary>
    /// Queues a grid for deletion together with every grid that split off it, and off those, so a level that is
    /// thrown away leaves no island of it behind.
    /// </summary>
    public void DeleteWithPieces(EntityUid grid)
    {
        var open = new Stack<EntityUid>();
        open.Push(grid);
        while (open.TryPop(out var next))
        {
            if (TerminatingOrDeleted(next))
                continue;

            if (TryComp(next, out CFAnchoredGridComponent? anchored))
            {
                foreach (var piece in anchored.Pieces)
                {
                    open.Push(piece);
                }
            }

            QueueDel(next);
        }
    }

    /// <summary>Makes a grid part of the world: static, and never switched on as a shuttle again.</summary>
    public void Anchor(EntityUid grid)
    {
        EnsureComp<CFAnchoredGridComponent>(grid);

        if (TryComp(grid, out ShuttleComponent? shuttle))
        {
            shuttle.Enabled = false;
            // A ship that rams it is stopped, and breaks nothing of it.
            shuttle.Invulnerable = true;
        }

        // A level holds rooms and roof that do not touch, so one broken tile would cut a piece loose.
        if (TryComp(grid, out MapGridComponent? mapGrid))
            mapGrid.CanSplit = false;

        if (!TryComp(grid, out PhysicsComponent? body))
            return;

        _physics.SetLinearVelocity(grid, Vector2.Zero, body: body);
        _physics.SetAngularVelocity(grid, 0f, body: body);
        _shuttle.Disable(grid, component: body);
    }
}
