using System.Linq;
using System.Numerics;
using Content.Server.CF.Adventure;
using Content.Server.CF.ZLevels.Roof;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Party;
using Content.Shared.CF.Planet;
using Content.Shared.Ghost;
using Content.Shared.Ghost.Components;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;

namespace Content.Server.CF.Planet;

/// <summary>
/// Taking a region of the planet away again once nobody is near it, when no player ever set foot in it: ground laid
/// under an airship's flight and never landed on. The ground is one grid whose roof is sent whole on every change,
/// so the fewer regions there are, the less that is. A region is built from its seed, so one that went comes back
/// as it was. Where players have walked nothing is taken away, and what they build and leave lasts the round.
/// </summary>
public sealed partial class CFPlanetBelowSystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedRoofSystem _roof = default!;

    /// <summary>
    /// Notes the regions nobody is near, and begins taking away those that have been so for
    /// <see cref="CFPlanetBelowComponent.UnloadAfter"/>.
    /// </summary>
    private void FindIdle(Entity<CFPlanetBelowComponent> ent)
    {
        var comp = ent.Comp;
        if (comp.Started.Count == 0)
            return;

        var anchors = new List<Vector2>();
        Anchors(comp, anchors);

        var now = _timing.CurTime;
        List<Vector2i>? due = null;
        foreach (var region in comp.Started)
        {
            if (!MayUnload(comp, region) || Near(anchors, BoxOf(comp, region), comp.UnloadMargin))
            {
                comp.Idle.Remove(region);
                continue;
            }

            if (!comp.Idle.TryGetValue(region, out var since))
            {
                comp.Idle[region] = now;
                continue;
            }

            if (now - since >= comp.UnloadAfter)
                (due ??= new List<Vector2i>()).Add(region);
        }

        if (due == null)
            return;

        foreach (var region in due)
        {
            BeginUnload(ent, region);
        }
    }

    /// <summary>
    /// Whether a region is one that can go at all: built, not being built or taken away, not one a player has set
    /// foot in, and not one of those under the station, where whoever falls off it lands.
    /// </summary>
    public bool MayUnload(CFPlanetBelowComponent comp, Vector2i region)
    {
        if (!comp.Started.Contains(region) || comp.Walked.Contains(region))
            return false;

        foreach (var job in comp.Queue)
        {
            if (job.Region == region)
                return false;
        }

        foreach (var unload in comp.Unloading)
        {
            if (unload.Region == region)
                return false;
        }

        foreach (var home in CFPlanetRules.RegionsNear(Vector2.Zero, comp.RegionSize, comp.LoadMargin))
        {
            if (home == region)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Where everything is that keeps the ground round it: players in a body, the bodies of players' characters with
    /// or without a player in them, companions that have a master, and every grid that is not part of the world, which
    /// is to say every airship. On any level of the planet's network: a region is kept by what is over or under it.
    /// </summary>
    private void Anchors(CFPlanetBelowComponent comp, List<Vector2> anchors)
    {
        var players = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (players.MoveNext(out var uid, out _, out var xform))
        {
            if (!HasComp<GhostComponent>(uid) && OnNetwork(comp, xform))
                anchors.Add(_transform.GetWorldPosition(xform));
        }

        var characters = EntityQueryEnumerator<CFPlayerCharacterComponent, TransformComponent>();
        while (characters.MoveNext(out _, out _, out var xform))
        {
            if (OnNetwork(comp, xform))
                anchors.Add(_transform.GetWorldPosition(xform));
        }

        var companions = EntityQueryEnumerator<CFCompanionComponent, TransformComponent>();
        while (companions.MoveNext(out _, out var companion, out var xform))
        {
            if (Exists(companion.Summoner) && OnNetwork(comp, xform))
                anchors.Add(_transform.GetWorldPosition(xform));
        }

        var grids = EntityQueryEnumerator<MapGridComponent, TransformComponent>();
        while (grids.MoveNext(out var uid, out var grid, out var xform))
        {
            if (HasComp<MapComponent>(uid) || HasComp<CFAnchoredGridComponent>(uid) || !OnNetwork(comp, xform))
                continue;

            anchors.Add(Vector2.Transform(grid.LocalAABB.Center, _transform.GetWorldMatrix(xform)));
        }
    }

    /// <summary>
    /// Notes the regions a body stands in, when it stands on the planet itself: its ground, or a grid that is part of
    /// the world on one of the planet's own levels (a hilltop, a storey, a crypt's floor). Not aboard an airship, and
    /// not in the air. True when it does.
    /// </summary>
    public bool NoteStanding(Entity<CFPlanetBelowComponent> ent, EntityUid body)
    {
        var comp = ent.Comp;
        if (!TryComp(body, out TransformComponent? xform) || xform.GridUid is not { } grid || xform.MapUid is not { } map)
            return false;

        if (map != comp.SurfaceMap && !comp.LevelMaps.Contains(map) && !comp.DeepMaps.Contains(map))
            return false;

        if (grid != map && !HasComp<CFAnchoredGridComponent>(grid))
            return false;

        var local = _transform.GetWorldPosition(xform) - comp.Centre;
        foreach (var region in CFPlanetRules.RegionsNear(local, comp.RegionSize, comp.WalkedMargin))
        {
            comp.Walked.Add(region);
        }

        return true;
    }

    private bool OnNetwork(CFPlanetBelowComponent comp, TransformComponent xform)
    {
        return xform.MapUid is { } map && _zLevels.TryGetMapNetwork(map, out var network) && network.Owner == comp.Network;
    }

    /// <summary>Whether any of the points is within <paramref name="margin"/> tiles of the box.</summary>
    public static bool Near(List<Vector2> points, Box2i box, float margin)
    {
        foreach (var point in points)
        {
            var dx = MathF.Max(MathF.Max(box.Left - point.X, 0f), point.X - box.Right);
            var dy = MathF.Max(MathF.Max(box.Bottom - point.Y, 0f), point.Y - box.Top);
            if (dx * dx + dy * dy <= margin * margin)
                return true;
        }

        return false;
    }

    private static bool Inside(Box2i box, Vector2 point)
    {
        return point.X >= box.Left && point.X < box.Right && point.Y >= box.Bottom && point.Y < box.Top;
    }

    /// <summary>
    /// Begins taking a region away, whoever is near: its grids on the other levels are listed now, and it stays begun
    /// until its last chunk is cleared, so it is not built again meanwhile. False for a region that cannot go
    /// (<see cref="MayUnload"/>).
    /// </summary>
    public bool BeginUnload(Entity<CFPlanetBelowComponent> ent, Vector2i region)
    {
        var comp = ent.Comp;
        if (!MayUnload(comp, region))
            return false;

        var box = BoxOf(comp, region);
        var unload = new CFPlanetRegionUnload { Region = region };
        var listed = new HashSet<EntityUid>();

        // The hills' tiers and the trees' crowns over it.
        foreach (var key in comp.Cells.Keys.ToList())
        {
            if (!Inside(box, CellOrigin(comp, key.Cell)))
                continue;

            if (listed.Add(comp.Cells[key]))
                unload.Grids.Add(comp.Cells[key]);

            comp.Cells.Remove(key);
        }

        // The floors of a crypt or dungeon under it, which may have been moved aside from its middle.
        foreach (var descent in comp.Descents)
        {
            if (descent.Region != region)
                continue;

            foreach (var floor in descent.Floors)
            {
                if (listed.Add(floor))
                    unload.Grids.Add(floor);
            }
        }

        comp.Descents.RemoveAll(descent => descent.Region == region);

        // A site's storeys, roofs and cellars, and anything that split off any of these: every grid that is part of
        // the world, on a level of the planet's own, with its middle over or under the region.
        var own = new HashSet<EntityUid>(comp.LevelMaps);
        own.UnionWith(comp.DeepMaps);
        var grids = EntityQueryEnumerator<CFAnchoredGridComponent, MapGridComponent, TransformComponent>();
        while (grids.MoveNext(out var uid, out _, out var grid, out var xform))
        {
            if (HasComp<MapComponent>(uid) || xform.MapUid is not { } map || !own.Contains(map))
                continue;

            if (Inside(box, Vector2.Transform(grid.LocalAABB.Center, _transform.GetWorldMatrix(xform))) && listed.Add(uid))
                unload.Grids.Add(uid);
        }

        comp.Idle.Remove(region);
        comp.Unloading.Add(unload);
        return true;
    }

    /// <summary>
    /// The next step of the first region being taken away: one of its grids on another level, then one chunk of its
    /// ground. True once that region is gone.
    /// </summary>
    public bool Unwork(Entity<CFPlanetBelowComponent> ent, Entity<MapGridComponent> surface)
    {
        var comp = ent.Comp;
        if (comp.Unloading.Count == 0)
            return true;

        var unload = comp.Unloading[0];
        while (unload.Grids.Count > 0)
        {
            var grid = unload.Grids[^1];
            unload.Grids.RemoveAt(unload.Grids.Count - 1);
            if (TerminatingOrDeleted(grid))
                continue;

            _anchored.DeleteWithPieces(grid);
            return false;
        }

        var box = BoxOf(comp, unload.Region);
        var perSide = comp.RegionSize / ChunkSize;
        var chunk = unload.NextChunk++;
        var origin = box.BottomLeft + new Vector2i(chunk % perSide, chunk / perSide) * ChunkSize;
        ClearChunk(surface, new Box2i(origin, origin + new Vector2i(ChunkSize, ChunkSize)));

        if (unload.NextChunk < perSide * perSide)
            return false;

        comp.Unloading.RemoveAt(0);
        comp.Started.Remove(unload.Region);
        comp.Holes.RemoveWhere(hole => Inside(box, hole));
        comp.Unsown.RemoveWhere(tile => Inside(box, tile));
        return true;
    }

    /// <summary>
    /// Empties a box of the surface: everything standing on it, its roofs and its ground. The decals go with the
    /// ground. A player, or a player's character, is never deleted: one who came this far this fast falls.
    /// </summary>
    private void ClearChunk(Entity<MapGridComponent> surface, Box2i box)
    {
        var found = new HashSet<EntityUid>();
        _lookup.GetEntitiesIntersecting(Transform(surface).MapID, new Box2(box.Left, box.Bottom, box.Right, box.Top), found,
            LookupFlags.Uncontained);

        foreach (var uid in found)
        {
            if (uid == surface.Owner || TerminatingOrDeleted(uid) || !TryComp(uid, out TransformComponent? xform) ||
                xform.ParentUid != surface.Owner || !Inside(box, xform.LocalPosition))
            {
                continue;
            }

            if (HasComp<MapGridComponent>(uid) || HasComp<ActorComponent>(uid) || HasComp<CFPlayerCharacterComponent>(uid))
                continue;

            Del(uid);
        }

        TryComp(surface, out RoofComponent? roof);
        TryComp(surface, out CFZLevelCastRoofComponent? cast);
        var tiles = new List<(Vector2i, Tile)>();
        for (var x = box.Left; x < box.Right; x++)
        {
            for (var y = box.Bottom; y < box.Top; y++)
            {
                var index = new Vector2i(x, y);
                if (roof != null && _roof.IsRooved((surface.Owner, surface.Comp, roof), index))
                    _roof.SetRoof((surface.Owner, surface.Comp, roof), index, false);

                cast?.Cast.Remove(index);

                if (_maps.TryGetTileRef(surface, surface.Comp, index, out var tile) && !tile.Tile.IsEmpty)
                    tiles.Add((index, Tile.Empty));
            }
        }

        if (tiles.Count > 0)
            _maps.SetTiles(surface, surface.Comp, tiles);
    }
}
