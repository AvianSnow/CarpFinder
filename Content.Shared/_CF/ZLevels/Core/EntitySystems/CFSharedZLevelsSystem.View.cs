// Ported from CrystallEdge's z-level system (https://github.com/crystallpunk-14/crystall-edge),
// with permission from eshhhed. CrystallEdge sublicenses it under the MIT License.
// CarpFinder changes: CF names and namespaces, and whatever each file's comments say.

using System.Numerics;
using Content.Shared.Alert;
using Robust.Shared.Analyzers;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.Maps;
using Content.Shared.Toggleable;
using JetBrains.Annotations;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.ZLevels.Core.EntitySystems;

public abstract partial class CFSharedZLevelsSystem
{
    [Dependency] protected ITileDefinitionManager TilDefMan = null!;
    [Dependency] private AlertsSystem _alerts = null!;

    // CarpFinder: Look up is a button on the alerts panel, beside the temperature and pressure icons, for anything
    // with an alerts panel. The toggle action stays for ghosts, which have none.
    public static readonly ProtoId<AlertCategoryPrototype> LookAlertCategory = "CFLook";
    public static readonly ProtoId<AlertPrototype> LookUpAlert = "CFLookUp";
    public static readonly ProtoId<AlertPrototype> LookDownAlert = "CFLookDown";

    [SubscribeLocalEvent]
    private void OnToggleLookUp(Entity<CFZLevelViewerComponent> entity, ref ToggleActionEvent args)
    {
        if (args.Handled)
            return;

        if (args.Action.Owner != entity.Comp.ActionEntity)
            return;

        args.Handled = true;
        SetLookUp(entity, !entity.Comp.LookUp);
    }

    [SubscribeLocalEvent]
    private void OnLookUpAlert(Entity<CFZLevelViewerComponent> entity, ref CFLookUpAlertEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        SetLookUp(entity, !entity.Comp.LookUp);
    }

    private void SetLookUp(Entity<CFZLevelViewerComponent> entity, bool lookUp)
    {
        entity.Comp.LookUp = lookUp;
        DirtyField(entity, entity.Comp, nameof(CFZLevelViewerComponent.LookUp));

        if (entity.Comp.ActionEntity != null)
            _actions.SetToggled(entity.Comp.ActionEntity, lookUp);

        RefreshLookAlert(entity);
    }

    /// <summary>
    /// Shows the Look up button, or Looking up while the viewer looks up, when there is a level above to look at.
    /// With nothing above, or no alerts panel, it shows nothing.
    /// </summary>
    protected void RefreshLookAlert(Entity<CFZLevelViewerComponent> entity)
    {
        if (!HasComp<AlertsComponent>(entity) || TerminatingOrDeleted(entity))
            return;

        if (Transform(entity).MapUid is not { } map || !TryMapUp(map, out _))
        {
            _alerts.ClearAlertCategory(entity.Owner, LookAlertCategory);
            return;
        }

        _alerts.ShowAlert(entity.Owner, entity.Comp.LookUp ? LookDownAlert : LookUpAlert);
    }

    protected void ClearLookAlert(EntityUid uid)
    {
        _alerts.ClearAlertCategory(uid, LookAlertCategory);
    }

    /// <summary>
    /// Calculates how many z-levels above the entity's current position are visible (i.e. not blocked by an opaque tile),
    /// up to <see cref="MaxZLevelsAboveRendering"/>.
    /// </summary>
    public int GetVisibleZLevelsAbove(EntityUid ent, Entity<CFZMapComponent?>? currentMapUid = null)
    {
        currentMapUid ??= Transform(ent).MapUid;

        if (currentMapUid is null)
            return 0;

        if (!TryMapUp(currentMapUid.Value, out var checkingMap))
            return 0;

        var worldPos = _transform.GetWorldPosition(ent);
        var visibleLevels = 0;

        for (var i = 1; i <= MaxZLevelsAboveRendering; i++)
        {
            // No grid or no chunk at this position means there's simply nothing there (open space),
            // not an opaque roof, so it shouldn't block sight upward. Mirrors HasOpaqueAbove below.
            if (_map.TryFindGridAt(checkingMap, worldPos, out var gridUid, out var grid) &&
                _map.TryGetTileRef(gridUid, grid, worldPos, out var tileRef))
            {
                var tileDef = (ContentTileDefinition)TilDefMan[tileRef.Tile.TypeId];
                if (!tileDef.Transparent)
                    break;
            }

            visibleLevels++;

            if (i == MaxZLevelsAboveRendering || !TryMapUp(checkingMap.AsNullable(), out checkingMap))
                break;
        }

        return visibleLevels;
    }

    /// <summary>
    /// Checks whether any grid on the map above has an opaque (non-transparent) tile at the given world position.
    /// </summary>
    [PublicAPI]
    public bool HasOpaqueAbove(Vector2 worldPos, Entity<CFZMapComponent?> currentMap)
    {
        if (!TryMapUp(currentMap, out var mapAboveUid))
            return false;

        if (!_map.TryFindGridAt(mapAboveUid, worldPos, out var gridUid, out var grid))
            return false;

        if (!_map.TryGetTileRef(gridUid, grid, worldPos, out var tileRef))
            return false;

        return !((ContentTileDefinition)TilDefMan[tileRef.Tile.TypeId]).Transparent;
    }

    private List<Entity<MapGridComponent>> _viewGrids = new();
    private readonly List<Matrix3x2> _viewGridInverse = new();

    /// <summary>
    /// CarpFinder: whether anything in that world box of a level can be seen through to the levels under it, a tile
    /// beyond each edge included. Each spot is looked at across every grid in view: it is open when no grid has floor
    /// there, or one has a transparent tile. It replaced a search of the one grid under the box's corner, which
    /// missed openings on any other grid and took another grid's floor for open sky. It allocates nothing.
    /// </summary>
    public bool HasOpeningInView(EntityUid map, Box2 worldAabb)
    {
        var view = worldAabb.Enlarged(1f);
        _viewGrids.Clear();
        _map.FindGridsIntersecting(map, view, ref _viewGrids, approx: true, includeMap: true);
        if (_viewGrids.Count == 0)
            return true;

        _viewGridInverse.Clear();
        foreach (var grid in _viewGrids)
        {
            _viewGridInverse.Add(_transform.GetInvWorldMatrix(grid.Owner));
        }

        var minX = (int) MathF.Floor(view.Left);
        var minY = (int) MathF.Floor(view.Bottom);
        var maxX = (int) MathF.Floor(view.Right);
        var maxY = (int) MathF.Floor(view.Top);

        for (var x = minX; x <= maxX; x++)
        {
            for (var y = minY; y <= maxY; y++)
            {
                var spot = new Vector2(x + 0.5f, y + 0.5f);
                var covered = false;
                for (var i = 0; i < _viewGrids.Count; i++)
                {
                    var grid = _viewGrids[i];
                    var local = Vector2.Transform(spot, _viewGridInverse[i]);
                    var indices = new Vector2i(
                        (int) MathF.Floor(local.X / grid.Comp.TileSize),
                        (int) MathF.Floor(local.Y / grid.Comp.TileSize));

                    if (!_map.TryGetTileRef(grid.Owner, grid.Comp, indices, out var tileRef) || tileRef.Tile.IsEmpty)
                        continue;

                    if (CFZLevelOpenings.IsOpeningTile(tileRef.Tile, TilDefMan))
                        return true;

                    covered = true;
                }

                if (!covered)
                    return true;
            }
        }

        return false;
    }
}

/// <summary>Clicking the Look up or Looking up button on the alerts panel.</summary>
public sealed partial class CFLookUpAlertEvent : BaseAlertEvent;
