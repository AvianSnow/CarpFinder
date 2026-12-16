using System.Numerics;
using Content.Server.Destructible;
using Content.Server.Destructible.Thresholds.Behaviors;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.IoC;
using Robust.Shared.Maths;

namespace Content.Server.CF.ZLevels;

/// <summary>
/// A roof frame giving way: the tile it stands on becomes an empty tile, and so does the one the slope climbs toward,
/// which is where the roof's other half lay. Whatever stands there falls into the room below. Then the owner is deleted.
/// </summary>
[Serializable]
[DataDefinition]
public sealed partial class CFOpenHoleBehavior : IThresholdBehavior
{
    /// <summary>Also empty the tile one step the way the slope climbs (its local north, turned by its rotation).</summary>
    [DataField]
    public bool Behind = true;

    public void Execute(EntityUid owner, DestructibleSystem system, EntityUid? cause = null)
    {
        var entMan = system.EntityManager;
        if (!entMan.TryGetComponent(owner, out TransformComponent? xform) ||
            xform.GridUid is not { } gridUid ||
            !entMan.TryGetComponent(gridUid, out MapGridComponent? grid))
        {
            return;
        }

        var maps = entMan.System<SharedMapSystem>();
        var tile = maps.CoordinatesToTile(gridUid, grid, xform.Coordinates);
        maps.SetTile(gridUid, grid, tile, Tile.Empty);

        if (Behind)
        {
            var climb = xform.LocalRotation.RotateVec(Vector2.UnitY);
            var step = new Vector2i((int) MathF.Round(climb.X), (int) MathF.Round(climb.Y));
            if (step != Vector2i.Zero && BehindIsOpenable(entMan, maps, gridUid, grid, tile + step, owner))
                maps.SetTile(gridUid, grid, tile + step, Tile.Empty);
        }

        entMan.QueueDeleteEntity(owner);
    }

    /// <summary>Only a roof tile with nothing anchored on it is opened.</summary>
    private static bool BehindIsOpenable(IEntityManager entMan, SharedMapSystem maps, EntityUid gridUid,
        MapGridComponent grid, Vector2i tile, EntityUid owner)
    {
        var tileRef = maps.GetTileRef(gridUid, grid, tile);
        if (tileRef.Tile.IsEmpty)
            return false;

        var tiles = IoCManager.Resolve<ITileDefinitionManager>();
        if (!tiles[tileRef.Tile.TypeId].ID.StartsWith("CFRoof", StringComparison.Ordinal))
            return false;

        foreach (var anchored in maps.GetAnchoredEntities(gridUid, grid, tile))
        {
            if (anchored != owner)
                return false;
        }

        return true;
    }
}
