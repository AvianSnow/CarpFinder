// Ported from CrystallEdge's z-level system (https://github.com/crystallpunk-14/crystall-edge),
// with permission from eshhhed. CrystallEdge sublicenses it under the MIT License.
// CarpFinder changes: CF names and namespaces, and whatever each file's comments say.
/*
 * This file is sublicensed under MIT License
 * https://github.com/space-wizards/space-station-14/blob/master/LICENSE.TXT
 * CarpFinder's transit passes adapt Monolith eris-pzn2's ScalingViewport.CEZLevels.cs.
 */

using System.Numerics;
using Content.Client.CF.Airship;
using Content.Shared.CF.Airship;
using Content.Client.CF.ZLevels.Core;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Client.Viewport;

public sealed partial class ScalingViewport
{
    private static readonly ProtoId<ShaderPrototype> TransitFadeShader = "CFZTransitFade";
    [Dependency] private IEyeManager _eyeManager = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IOverlayManager _overlayManager = default!;

    private CFClientZLevelsSystem? _zLevels;

    private EntityQuery<TransformComponent>? _xformQuery;
    private EntityQuery<MapComponent>? _mapQuery;
    private EntityQuery<CFZMapComponent>? _zMapQuery;

    private readonly List<(EntityUid Map, float Depth, float MapOffset)> _transitPasses = new();
    private readonly List<(EntityUid Map, float Depth)> _airshipTransitLevels = new();
    private IClydeViewport? _transitScratch;
    private ShaderInstance? _transitFadeShader;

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

    private void RenderZLevels(IRenderHandle renderHandle, IClydeViewport viewport)
    {
        if (_eye is null)
            return;

        _fallbackEye = _eye;

        // Cache frequently accessed components/systems
        _xformQuery ??= _entityManager.GetEntityQuery<TransformComponent>();
        _mapQuery ??= _entityManager.GetEntityQuery<MapComponent>();

        // Cache systems and components
        _zLevels ??= _entityManager.System<CFClientZLevelsSystem>();
        _zMapQuery ??= _entityManager.GetEntityQuery<CFZMapComponent>();

        if (_player.LocalEntity is null)
            return;

        if (!_entityManager.TryGetComponent<CFZLevelViewerComponent>(_player.LocalEntity.Value, out var zLevelViewer))
            return;

        if (!_xformQuery.Value.TryComp(_player.LocalEntity, out var playerXform))
            return;

        if (playerXform.MapUid is null)
            return;

        if (_entityManager.TryGetComponent(playerXform.MapUid.Value, out CFZTransitMapComponent? transit))
        {
            RenderAirshipTransit(renderHandle, viewport, transit);
            return;
        }

        var lookUp = _zLevels.LevelsAboveInView((_player.LocalEntity.Value, playerXform), zLevelViewer.LookUp);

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
        var altitude = _entityManager.TryGetComponent(_player.LocalEntity.Value, out CFZPhysicsComponent? zPhys)
            ? zPhys.LocalPosition
            : 0f;
        CollectTransitPasses(playerXform.MapUid.Value, altitude, lowestDepth, lookUp + 1f);
        var placement = lowestDepth != 0 || lookUp != 0 || _transitPasses.Count != 0 ? FindPlacementOverlay() : null;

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

                    viewport.Eye = new ZEye(_fallbackEye, mapComp.MapId, lowestDepth, depth, lookUp, drawFov: depth >= 0);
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

                foreach (var transitPass in _transitPasses)
                {
                    if (transitPass.Depth < depth || transitPass.Depth >= depth + 1f)
                        continue;

                    if (!_mapQuery.Value.TryComp(transitPass.Map, out var transitMapComp))
                        continue;

                    if (placement != null)
                        _overlayManager.RemoveOverlay(placement);

                    viewport.ClearColor = null;
                    viewport.Eye = new ZEye(_fallbackEye, transitMapComp.MapId, lowestDepth,
                        transitPass.Depth, lookUp, mapOffset: transitPass.MapOffset);
                    RenderTransitPass(renderHandle, viewport, TransitFade(transitPass.Depth));

                    if (placement != null && depth == 0)
                        _overlayManager.AddOverlay(placement);
                }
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

    /// <summary>Finds transiting ships in the viewer's z-network and gives them fractional render depths.</summary>
    private void CollectTransitPasses(EntityUid playerMap, float altitude, float lowestDepth, float endDepth,
        EntityUid? ownGap = null)
    {
        _transitPasses.Clear();
        if (!_zMapQuery!.Value.TryComp(playerMap, out var playerZMap) ||
            !_zLevels!.TryGetMapNetwork(playerMap, out var playerNetwork))
        {
            return;
        }

        var query = _entityManager.EntityQueryEnumerator<CFZTransitMapComponent>();
        while (query.MoveNext(out var map, out var transit))
        {
            if (map == ownGap || !_zMapQuery.Value.TryComp(transit.LowerMap, out var lowerZ) ||
                !_zLevels.TryGetMapNetwork(transit.LowerMap, out var transitNetwork) ||
                transitNetwork.Owner != playerNetwork.Owner ||
                !_entityManager.TryGetComponent(transit.PrimaryGrid, out CFAirshipClimbComponent? climb))
            {
                continue;
            }

            var mapOffset = lowerZ.Depth - playerZMap.Depth + Math.Clamp(climb.Progress, 0f, 1f);
            var depth = mapOffset - altitude;
            if (depth < lowestDepth || depth >= endDepth)
                continue;

            _transitPasses.Add((map, depth, mapOffset));
        }

        _transitPasses.Sort(static (a, b) => a.Depth.CompareTo(b.Depth));
    }

    /// <summary>
    /// Draws the maps around a climbing airship at Monolith's fractional transit depths. The ship's temporary map
    /// is the primary pass; the lower and upper maps slide toward it as the pilot changes altitude. The lower stack
    /// follows the normal view range and opening checks, so descent keeps showing the world beneath the ship.
    /// </summary>
    private void RenderAirshipTransit(IRenderHandle renderHandle, IClydeViewport viewport, CFZTransitMapComponent transit)
    {
        if (_fallbackEye is null || !_mapQuery!.Value.TryComp(transit.LowerMap, out var lower) ||
            !_mapQuery.Value.TryComp(transit.UpperMap, out var upper))
        {
            return;
        }

        var progress = 0f;
        if (_entityManager.TryGetComponent(transit.PrimaryGrid, out CFAirshipClimbComponent? climb))
            progress = Math.Clamp(climb.Progress, 0f, 1f);

        if (!_xformQuery!.Value.TryComp(transit.PrimaryGrid, out var shipTransform) ||
            shipTransform.MapUid is not { } transitMapUid ||
            !_mapQuery.Value.TryComp(transitMapUid, out var transitMap))
        {
            // A transit map has no visible ground of its own; its surrounding levels provide the backdrop.
            return;
        }

        var placement = FindPlacementOverlay();
        if (placement != null)
            _overlayManager.RemoveOverlay(placement);

        try
        {
            _airshipTransitLevels.Clear();
            var currentMap = transit.LowerMap;
            var depth = -progress;
            for (var below = 0; below <= CFSharedZLevelsSystem.MaxZLevelsBelowRendering; below++)
            {
                if (!_mapQuery.Value.TryComp(currentMap, out var level))
                    break;

                _airshipTransitLevels.Add((currentMap, depth));
                if (below == CFSharedZLevelsSystem.MaxZLevelsBelowRendering || !TryFindEmptyTiles(currentMap) ||
                    !_zLevels!.TryMapDown(currentMap, out var nextMap))
                {
                    break;
                }

                currentMap = nextMap;
                depth -= 1f;
            }

            var lowestDepth = _airshipTransitLevels[^1].Depth;
            var upperDepth = 1f - progress;
            var highestDepth = upperDepth;
            MapComponent? above = null;
            if (progress > 0f && _zLevels!.TryMapOffset(transit.UpperMap, 1, out _, out above))
                highestDepth += 1f;

            // Each linked deck has its own gap. Interleave lower moving decks with the fixed levels
            // under the rider, never drawing the rider's own gap a second time.
            CollectTransitPasses(transit.LowerMap, progress, lowestDepth, 0f, transitMapUid);
            for (var i = _airshipTransitLevels.Count - 1; i >= 0; i--)
            {
                var (levelUid, levelDepth) = _airshipTransitLevels[i];
                if (!_mapQuery.Value.TryComp(levelUid, out var level))
                    continue;

                viewport.ClearColor = i == _airshipTransitLevels.Count - 1 ? Color.Black : null;
                viewport.Eye = new ZEye(_fallbackEye, level.MapId, lowestDepth, levelDepth, highestDepth);
                viewport.Render();

                foreach (var pass in _transitPasses)
                {
                    if (pass.Depth < levelDepth || pass.Depth >= levelDepth + 1f ||
                        !_mapQuery.Value.TryComp(pass.Map, out var moving))
                        continue;

                    viewport.ClearColor = null;
                    viewport.Eye = new ZEye(_fallbackEye, moving.MapId, lowestDepth, pass.Depth, highestDepth);
                    viewport.Render();
                }
            }

            // A roof one level overhead has the same opacity on either side of a map change.
            void RenderScenery(MapComponent map, float sceneryDepth)
            {
                viewport.Eye = new ZEye(_fallbackEye, map.MapId, lowestDepth, sceneryDepth, highestDepth);
                viewport.ClearColor = null;
                RenderTransitPass(renderHandle, viewport, CFAirshipClimbProjection.SceneryOpacity(sceneryDepth));
            }

            RenderScenery(upper, upperDepth);
            if (above != null)
                RenderScenery(above, highestDepth);

            // Keep the rider and the ship in front of overhead scenery throughout the crossing.
            if (placement != null)
            {
                _overlayManager.AddOverlay(placement);
                placement = null;
            }

            viewport.Eye = new ZEye(_fallbackEye, transitMap.MapId, lowestDepth, 0f, highestDepth, drawFov: true);
            viewport.ClearColor = null;
            viewport.Render();
        }
        finally
        {
            if (placement != null)
                _overlayManager.AddOverlay(placement);
            viewport.Eye = _fallbackEye;
        }
    }

    private void RenderTransitPass(IRenderHandle renderHandle, IClydeViewport viewport, float fade)
    {
        if (fade <= 0f)
            return;

        if (fade >= 0.999f)
        {
            viewport.Render();
            return;
        }

        if (_transitScratch == null || _transitScratch.Size != viewport.Size)
        {
            _transitScratch?.Dispose();
            _transitScratch = _clyde.CreateViewport(viewport.Size, nameof(_transitScratch));
            _transitScratch.RenderScale = viewport.RenderScale;
        }

        _transitFadeShader ??= _prototypeManager.Index(TransitFadeShader).InstanceUnique();
        _transitScratch.Eye = viewport.Eye;
        _transitScratch.ClearColor = new Color(0f, 0f, 0f, 0f);
        _transitScratch.Render();

        _transitFadeShader.SetParameter("FADE", Math.Clamp(fade, 0f, 1f));
        var screenHandle = renderHandle.DrawingHandleScreen;
        screenHandle.RenderInRenderTarget(viewport.RenderTarget, () =>
        {
            var texture = _transitScratch.RenderTarget.Texture;
            screenHandle.UseShader(_transitFadeShader);
            screenHandle.DrawTextureRect(texture, new UIBox2(Vector2.Zero, texture.Size));
            screenHandle.UseShader(null);
        }, null);
    }

    private const float TransitFadeDepth = 0.8f;

    private static float TransitFade(float depth)
    {
        return Math.Clamp(1f - depth / TransitFadeDepth, 0f, 1f);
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

    private const string PlacementOverlayType = "Robust.Client.Placement.PlacementSystem+PlacementOverlay";

    public sealed partial class ZEye : Robust.Shared.Graphics.Eye
    {
        public readonly float LowestDepth;
        public readonly float Depth;
        public readonly float HighestDepth;

        // A fixed level and a moving deck at the same depth must project identically at the handoff.
        // For a jumping viewer the source eye already includes their local height.
        public ZEye(IEye source, MapId map, float lowest, float depth, float high,
            bool drawFov = false, float? mapOffset = null)
        {
            LowestDepth = lowest;
            Depth = depth;
            HighestDepth = high;
            Position = new MapCoordinates(source.Position.Position, map);
            DrawFov = drawFov && source.DrawFov;
            DrawLight = source.DrawLight;
            Offset = source.Offset - CFAirshipClimbProjection.LevelShift(source.Rotation, mapOffset ?? depth);
            Rotation = source.Rotation;
            Scale = source.Scale;
        }
    }
}
