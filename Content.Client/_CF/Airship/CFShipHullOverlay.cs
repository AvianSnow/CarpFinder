using System.Numerics;
using Content.Client.Parallax;
using Content.Shared.CF.Airship;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Client.CF.Airship;

/// <summary>
/// Draws the hulls of the airships in view, under every floor of their level and over the levels below. A dock, an
/// island or the ground a ship has landed on therefore covers a hull, and a hull never covers anyone. A ship in a timed
/// climb is left to <see cref="CFAirshipClimbFloorOverlay"/>, which draws its deck too.
/// </summary>
public sealed partial class CFShipHullOverlay : Overlay
{
    [Dependency] private IEntityManager _entities = default!;

    private CFShipHullSystem? _hulls;
    private CFAirshipClimbVisualsSystem? _climbs;
    private SharedMapSystem? _maps;
    private SharedTransformSystem? _transform;
    private List<Entity<MapGridComponent>> _grids = new();

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowWorld;

    public CFShipHullOverlay()
    {
        IoCManager.InjectDependencies(this);
        // After the sky, the mist, the climb's copy of what lies below, and the lips under other floors.
        ZIndex = ParallaxSystem.ParallaxZIndex + 3;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return args.MapId != MapId.Nullspace && args.Viewport.Eye != null;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        _hulls ??= _entities.System<CFShipHullSystem>();
        _climbs ??= _entities.System<CFAirshipClimbVisualsSystem>();
        _maps ??= _entities.System<SharedMapSystem>();
        _transform ??= _entities.System<SharedTransformSystem>();

        var handle = args.WorldHandle;
        _grids.Clear();
        _maps.FindGridsIntersecting(args.MapId, args.WorldAABB.Enlarged(CFShipHullSystem.Reach), ref _grids, approx: true,
            includeMap: false);
        foreach (var grid in _grids)
        {
            if (!_hulls.TryGet(grid, out var hull) || _climbs.IsDisplaced(grid))
                continue;

            handle.SetTransform(_transform.GetWorldMatrix(grid.Owner));
            _hulls.DrawHull(handle, hull, ScreenDown(args.Viewport.Eye!.Rotation, _transform.GetWorldRotation(grid.Owner)));
        }

        handle.SetTransform(Matrix3x2.Identity);
    }

    /// <summary>The way down the screen in the space of a grid turned this way.</summary>
    public static Vector2 ScreenDown(Angle eye, Angle grid)
    {
        return (-eye - grid).RotateVec(new Vector2(0f, -1f));
    }
}

/// <summary>
/// Draws an airship's deck with the wood edge bent round it, straight after the engine draws that grid's floor: over its
/// tiles and wings, and under floor marks, whatever stands there and the floor of grids drawn later.
/// </summary>
public sealed partial class CFShipDeckOverlay : GridOverlay
{
    [Dependency] private IEntityManager _entities = default!;

    private CFShipHullSystem? _hulls;
    private CFAirshipClimbVisualsSystem? _climbs;
    private SharedTransformSystem? _transform;

    public CFShipDeckOverlay()
    {
        IoCManager.InjectDependencies(this);
        // Before the decals.
        ZIndex = -10;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        _hulls ??= _entities.System<CFShipHullSystem>();
        _climbs ??= _entities.System<CFAirshipClimbVisualsSystem>();
        _transform ??= _entities.System<SharedTransformSystem>();

        if (args.MapId == MapId.Nullspace || !_hulls.TryGet(Grid, out var hull) || _climbs.IsDisplaced(Grid))
            return;

        var handle = args.WorldHandle;
        handle.SetTransform(_transform.GetWorldMatrix(Grid.Owner));
        _hulls.DrawDeck(handle, hull);
        handle.SetTransform(Matrix3x2.Identity);
        RequiresFlush = true;
    }
}
