using System.Linq;
using System.Threading.Tasks;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Adventure.Generation;
using Content.Shared.Light.Components;
using Robust.Shared.Map.Components;

namespace Content.Server.CF.Adventure;

/// <summary>Mega dungeons: several sites built in a line, and the ways carved between them.</summary>
public sealed partial class CFAdventureSiteSystem
{
    /// <summary>
    /// Builds each stage of a mega dungeon in turn along the way from <paramref name="approach"/> to
    /// <paramref name="position"/>: the first round the position, each after it past the one before with its gap
    /// between, lined up with the way out of the one before. Then carves the link into each stage after the first.
    /// The entrance is the first stage's, and the deepest point is the last stage's, which <see cref="CFSiteLayout.End"/>
    /// tells of, for the depths a voyage world builds under it. With
    /// <paramref name="upperLevels"/>, a stage that raises buildings (the village) builds its upper levels, and those of
    /// every stage are gathered by depth; if the mega dungeon fails after, they are deleted.
    /// </summary>
    private async Task<CFSiteLayout?> GenerateMega(
        CFAdventureSitePrototype site,
        CFMegaGenerator mega,
        Entity<MapGridComponent> grid,
        Vector2i position,
        Vector2i? approach,
        int partyLevel,
        int partySize,
        int seed,
        bool upperLevels = false,
        IReadOnlyDictionary<int, EntityUid>? levelMaps = null,
        CFLevelBudget? budget = null,
        bool paced = false,
        CFMuster? muster = null)
    {
        if (mega.Stages.Count == 0)
            return null;

        // Paced, as a voyage is, the stages are the first floors of one descent, and the depths built under the last
        // (CFPlanetBelowSystem.BuildDepths) the rest: the core is the deepest's.
        var floors = mega.Stages.Count + mega.Depths.Count;

        var from = approach ?? position - new Vector2i(100, 0);
        var axis = Cardinal(position - from);
        var side = new Vector2i(-axis.Y, axis.X);

        var stages = new List<BuiltStage>();
        var claimed = new HashSet<Vector2i>();
        var floor = new HashSet<Vector2i>();
        var areas = new List<Box2i>();
        var decorated = new List<Box2i>();
        var upper = new Dictionary<int, EntityUid>();
        var holes = new HashSet<Vector2i>();
        var far = 0;
        var lastMiddle = position;
        for (var i = 0; i < mega.Stages.Count; i++)
        {
            var stage = mega.Stages[i];
            var stageSite = _prototypes.Index(stage.Site);
            var last = i == mega.Stages.Count - 1;

            Vector2i middle;
            Vector2i stageApproach;
            if (i == 0)
            {
                middle = position;
                stageApproach = from;
            }
            else
            {
                var exit = stages[^1].Layout.Exit!.Value;
                middle = side * Dot(exit, side) + axis * (far + stage.Gap + stage.Reach);
                stageApproach = exit;
            }

            var built = await BuildStage(stageSite, grid, middle, stageApproach, axis, !last, stage.Encounters,
                partyLevel, partySize, seed + 1009 * (i + 1), upperLevels, levelMaps, budget,
                pacing: paced ? new CFDungeonPacing(CFDungeonKind.Mega, i, floors, muster) : null);
            if (TerminatingOrDeleted(grid))
            {
                DeleteLevels(upper);
                DeleteLevels(built?.Layout.LevelMaps);
                return null;
            }

            if (built == null)
            {
                Log.Warning($"Mega dungeon {site.ID} lost its stage {i}, {stageSite.ID}.");
                DeleteLevels(upper);
                return null;
            }

            // Two stages never both raise buildings; if they did, the first keeps its levels.
            var lostBasement = false;
            if (built.Layout.LevelMaps is { } stageUpper)
            {
                foreach (var (depth, map) in stageUpper)
                {
                    if (upper.TryAdd(depth, map))
                        continue;

                    QueueDel(map);
                    lostBasement |= depth < 0;
                }
            }

            // A stage whose basement was thrown away keeps its ground whole: its holes would lead nowhere.
            if (built.Layout.Holes is { } stageHoles && !lostBasement)
                holes.UnionWith(stageHoles);

            var near = built.Claimed.Min(t => Dot(t, axis));
            if (i > 0 && near <= far)
                Log.Error($"Mega dungeon {site.ID}'s stage {i}, {stageSite.ID}, reaches back past the one before: give it more reach.");

            far = built.Claimed.Max(t => Dot(t, axis));
            claimed.UnionWith(built.Claimed);
            floor.UnionWith(built.Shape.Floor);
            areas.Add(built.Layout.Bounds);
            if (!stageSite.Roofed && stageSite.Decals != null)
                decorated.Add(built.Layout.Bounds);

            stages.Add(built);
            lastMiddle = middle;
        }

        var random = new System.Random(seed + 77);
        for (var i = 1; i < stages.Count; i++)
        {
            var stage = mega.Stages[i];
            var link = CFMegaLinkShaper.Carve(mega, stage.Link, stage.Width, stages[i - 1].Layout.Exit!.Value,
                stages[i].Layout.Entrance, axis, claimed, floor, random);
            BuildLink(grid, link, floor, partyLevel);

            var tiles = new HashSet<Vector2i>(link.Path);
            tiles.UnionWith(link.Walls);
            var (min, max) = CFSiteTiles.Bounds(tiles);
            areas.Add(new Box2i(min - Vector2i.One, max + Vector2i.One * 2));
        }

        var bounds = areas[0];
        foreach (var area in areas)
        {
            bounds = bounds.Union(area);
        }

        return new CFSiteLayout(stages[0].Layout.Entrance, stages[^1].Layout.Deepest, bounds)
        {
            Areas = areas,
            Exit = stages[0].Layout.Exit,
            Gates = stages[0].Layout.Gates,
            Decorated = decorated,
            LevelMaps = upper.Count > 0 ? upper : null,
            Holes = holes.Count > 0 ? holes : null,
            ArriveFrom = stages[0].Layout.ArriveFrom,
            Floor = stages[0].Layout.ArriveFrom != null ? floor : null,
            End = StageEnd(grid, stages[^1], lastMiddle),
        };
    }

    /// <summary>
    /// The last stage, as its depths need it: where its trail goes, what its shape set out, and every tile in its box
    /// where something else stands, such as an encounter's creatures, its treasure or a trap.
    /// </summary>
    private CFStageEnd StageEnd(Entity<MapGridComponent> grid, BuiltStage stage, Vector2i middle)
    {
        var shape = stage.Shape;
        var placed = new HashSet<Vector2i>(shape.Occupied);
        placed.UnionWith(shape.KeepClear);
        var shaped = new HashSet<(Vector2i, string)>();
        foreach (var placement in shape.Entities)
        {
            placed.Add(placement.Tile);
            shaped.Add((placement.Tile, placement.Id.Id));
        }

        var populated = new HashSet<Vector2i>();
        var bounds = stage.Layout.Bounds;
        var box = new Box2(bounds.Left, bounds.Bottom, bounds.Right, bounds.Top);
        var found = new HashSet<EntityUid>();
        _lookup.GetLocalEntitiesIntersecting(grid.Owner, box, found, LookupFlags.Uncontained);
        foreach (var uid in found)
        {
            if (uid == grid.Owner || TerminatingOrDeleted(uid))
                continue;

            var tile = _maps.CoordinatesToTile(grid, grid.Comp, Transform(uid).Coordinates);
            if (MetaData(uid).EntityPrototype?.ID is { } id && shaped.Contains((tile, id)))
                continue;

            populated.Add(tile);
        }

        return new CFStageEnd(middle, stage.Layout.Entrance, stage.Layout.Deepest, bounds, stage.Walkable)
        {
            Trail = new HashSet<Vector2i>(shape.Trail),
            Placed = placed,
            Populated = populated,
        };
    }

    /// <summary>
    /// Clears what stands on the way and its walls (a stage's own wall where the way goes through it, trees at a forest's
    /// edge), lays the way's floor and what is set along it, raises its walls, and roofs a walled one.
    /// A stage's own floor is left as it is.
    /// </summary>
    private void BuildLink(Entity<MapGridComponent> grid, CFMegaLinkShaper.Link link, HashSet<Vector2i> stageFloor, int partyLevel)
    {
        var cleared = new List<EntityUid>();
        foreach (var tile in link.Path.Concat(link.Walls))
        {
            if (stageFloor.Contains(tile))
                continue;

            var anchored = _maps.GetAnchoredEntities(grid, grid.Comp, tile);
            while (anchored.MoveNext(out var uid))
            {
                cleared.Add(uid.Value);
            }
        }

        foreach (var uid in cleared)
        {
            Del(uid);
        }

        Lay(grid, link.Shape, partyLevel);
        foreach (var (tile, wall) in link.Shape.WallOverrides)
        {
            SpawnAtPosition(wall, _maps.GridTileToLocal(grid, grid.Comp, tile));
        }

        if (!link.Walled)
            return;

        var roof = EnsureComp<RoofComponent>(grid);
        foreach (var tile in link.Path.Concat(link.Walls))
        {
            _roof.SetRoof((grid, grid.Comp, roof), tile, true);
        }
    }
}
