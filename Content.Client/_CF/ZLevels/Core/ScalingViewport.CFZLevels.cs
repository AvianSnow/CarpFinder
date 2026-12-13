// Ported from CrystallEdge's z-level system (https://github.com/crystallpunk-14/crystall-edge),
// with permission from eshhhed. CrystallEdge sublicenses it under the MIT License.
// CarpFinder changes: CF names and namespaces, and whatever each file's comments say.

using System.Numerics;
using Content.Client.CF.ZLevels.Core;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Client.Viewport;

public sealed partial class ScalingViewport
{
    [Dependency] private IEyeManager _eyeManager = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IOverlayManager _overlayManager = default!;

    private CFClientZLevelsSystem? _zLevels;

    private EntityQuery<TransformComponent>? _xformQuery;
    private EntityQuery<MapComponent>? _mapQuery;

    private IEye? _fallbackEye;

    /// <summary>
    /// Whether anything on screen can be seen through to the level under that one, so it is worth drawing.
    /// CarpFinder: asks every grid in view (<see cref="CFSharedZLevelsSystem.HasOpeningInView"/>), with no allocation.
    /// </summary>
    public bool TryFindEmptyTiles(EntityUid mapUid)
    {
        if (_zLevels is null)
            return true;

        var drawBox = GetDrawBox();
        var a = _eyeManager.ScreenToMap(drawBox.BottomLeft).Position;
        var b = _eyeManager.ScreenToMap(drawBox.BottomRight).Position;
        var c = _eyeManager.ScreenToMap(drawBox.TopLeft).Position;
        var d = _eyeManager.ScreenToMap(drawBox.TopRight).Position;

        var view = new Box2(
            MathF.Min(MathF.Min(a.X, b.X), MathF.Min(c.X, d.X)),
            MathF.Min(MathF.Min(a.Y, b.Y), MathF.Min(c.Y, d.Y)),
            MathF.Max(MathF.Max(a.X, b.X), MathF.Max(c.X, d.X)),
            MathF.Max(MathF.Max(a.Y, b.Y), MathF.Max(c.Y, d.Y)));

        return _zLevels.HasOpeningInView(mapUid, view);
    }

    private void RenderZLevels(IClydeViewport viewport)
    {
        if (_eye is null)
            return;

        _fallbackEye = _eye;

        // Cache frequently accessed components/systems
        _xformQuery ??= _entityManager.GetEntityQuery<TransformComponent>();
        _mapQuery ??= _entityManager.GetEntityQuery<MapComponent>();

        // Cache systems and components
        _zLevels ??= _entityManager.System<CFClientZLevelsSystem>();

        if (_player.LocalEntity is null)
            return;

        if (!_entityManager.TryGetComponent<CFZLevelViewerComponent>(_player.LocalEntity.Value, out var zLevelViewer))
            return;

        if (!_xformQuery.Value.TryComp(_player.LocalEntity, out var playerXform))
            return;

        if (playerXform.MapUid is null)
            return;

        var lookUp = 0;
        if (zLevelViewer.LookUp)
            lookUp = _zLevels.GetVisibleZLevelsAbove(_player.LocalEntity.Value, playerXform.MapUid);

        var lowestDepth = 0;
        for (var i = 0; i >= -CFSharedZLevelsSystem.MaxZLevelsBelowRendering; i--)
        {
            var checkingMap = playerXform.MapUid.Value;

            if (i != 0)
            {
                if (!_zLevels.TryMapOffset(playerXform.MapUid.Value, i, out var mapUidBelow))
                    continue;

                checkingMap = mapUidBelow;
            }

            lowestDepth = i;

            if (!TryFindEmptyTiles(checkingMap))
                break;
        }

        // CarpFinder: the engine's placement overlay (spawn panel, construction ghost) reads the mouse's grid on the
        // player's own level and the eye's map, so on another level's pass it throws every frame. It only belongs
        // on the player's level, so it sits out the other passes.
        var placement = lowestDepth != 0 || lookUp != 0 ? FindPlacementOverlay() : null;

        try
        {
            //From the lowest depth to the highest, render each level
            for (var depth = lowestDepth; depth <= lookUp; depth++)
            {
                if (depth == 0)
                    viewport.Eye = _fallbackEye;
                else
                {
                    if (!_zLevels.TryMapOffset(playerXform.MapUid.Value, depth, out var mapUidBelow))
                        continue;

                    if (!_mapQuery.Value.TryComp(mapUidBelow, out var mapComp))
                        continue;

                    Angle rotation = _fallbackEye.Rotation * -1;
                    var offset = rotation.ToWorldVec() * CFClientZLevelsSystem.ZLevelOffset * depth;

                    viewport.Eye = new ZEye(lowestDepth, depth, lookUp)
                    {
                        Position = new MapCoordinates(_fallbackEye.Position.Position, mapComp.MapId),
                        DrawFov = _fallbackEye.DrawFov && depth >= 0,
                        DrawLight = _fallbackEye.DrawLight,
                        Offset = _fallbackEye.Offset + offset,
                        Rotation = _fallbackEye.Rotation,
                        Scale = _fallbackEye.Scale,
                    };
                }

                if (placement != null)
                {
                    if (depth == 0)
                        _overlayManager.AddOverlay(placement);
                    else
                        _overlayManager.RemoveOverlay(placement);
                }

                viewport.ClearColor = depth == lowestDepth ? Color.Black : null;
                viewport.Render();
            }
        }
        finally
        {
            if (placement != null)
                _overlayManager.AddOverlay(placement);
        }

        // Restore the Eye
        Eye = _fallbackEye;
        viewport.Eye = Eye;
    }

    /// <summary>
    /// The engine's placement overlay. Its type is internal, so it is found by name.
    /// </summary>
    private Overlay? FindPlacementOverlay()
    {
        foreach (var overlay in _overlayManager.AllOverlays)
        {
            if (overlay.GetType().FullName == PlacementOverlayType)
                return overlay;
        }

        return null;
    }

    private const string PlacementOverlayType = "Robust.Client.Placement.PlacementManager+PlacementOverlay";

    public sealed partial class ZEye(int lowest, int depth, int high) : Robust.Shared.Graphics.Eye
    {
        public int LowestDepth = lowest;
        public int Depth = depth;
        public int HighestDepth = high;
    }
}
