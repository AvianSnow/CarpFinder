using System.Linq;
using System.Threading.Tasks;
using Content.Server.CF.Adventure;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Adventure.Generation;
using Content.Shared.CF.Planet;
using Content.Shared.CF.ZLevels;
using Content.Shared.Maps;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server.CF.Planet;

/// <summary>
/// Crypts and dungeons on the planet below go down three floors, one on each level under the surface, each the site
/// built as usual on a grid of its own dug out of the earth there. The stairs between floors are found where both floors
/// have room, and a stone building on the surface stands over the first.
/// </summary>
public sealed partial class CFPlanetBelowSystem
{
    [Dependency] private ITileDefinitionManager _tiles = default!;

    /// <summary>A level under the surface: breathable, with gravity, and unbreakable earth everywhere until dug.</summary>
    private EntityUid DeepMap()
    {
        var map = _maps.CreateMap(out _);
        _meta.SetEntityName(map, Loc.GetString("cf-planet-below-deep"));
        _outdoors.ApplySkyWorld(map);
        _sites.FillWithEarth(map);
        return map;
    }

    /// <summary>
    /// Builds a site that goes down: up to <paramref name="floors"/> floors on the levels under the surface, then the
    /// stairs between them, then <paramref name="hall"/> on the surface over the first. A floor below the last stair that
    /// fitted is thrown away. Null when not even the first floor and its way up could be built, with nothing left behind.
    /// Unpaced (the planet under the castle), each floor is the site built again a level harder for a party of four.
    /// <paramref name="paced"/> (a voyage), each is built at <paramref name="level"/> for the crew's
    /// <paramref name="partySize"/>, and its encounters climb with <see cref="CFEncounterPacing"/> to a severe core on
    /// the deepest. The number of floors is the same either way.
    /// </summary>
    public Task<CFDescentResult?> BuildDescent(
        Entity<CFPlanetBelowComponent> ent,
        Vector2i region,
        int level,
        int seed,
        CFAdventureSitePrototype site,
        Vector2i middle,
        CFDescentHall hall,
        int floors,
        Vector2i? toward = null,
        int partySize = CFEncounterRules.BaseParty,
        bool paced = false)
    {
        var list = new List<CFDescentFloor>();
        var count = Math.Min(floors, ent.Comp.DeepMaps.Count);
        for (var i = 0; i < count; i++)
        {
            list.Add(paced
                ? new CFDescentFloor(site, level, null, partySize, 1, new CFDungeonPacing(CFDungeonKind.Standard, i, count, ent.Comp.Muster))
                : new CFDescentFloor(site, CFPlanetDescent.FloorLevel(level, i)));
        }

        return BuildDescent(ent, region, seed, list, middle, hall, toward);
    }

    /// <summary>
    /// Builds sites that go down, one on each level under the surface from the first, as <paramref name="floors"/> lists
    /// them: each floor built round <paramref name="middle"/> and dug out of the earth, then a stair up from it to the
    /// floor above, the first's to <paramref name="hall"/> on the surface. With <paramref name="ground"/>, the hall stands
    /// on that ground and is reached over it (<see cref="CFPlanetDescent.FindMouth"/>). A floor with a landing (a lair)
    /// is set so its landing lies under room for a stair, and the stair comes down onto it. A floor that cannot be built
    /// or has no stair up is left out with those under it, and named in a warning. Null when not even the first floor and
    /// its way up could be built, with nothing left behind.
    /// </summary>
    public async Task<CFDescentResult?> BuildDescent(
        Entity<CFPlanetBelowComponent> ent,
        Vector2i region,
        int seed,
        IReadOnlyList<CFDescentFloor> floors,
        Vector2i middle,
        CFDescentHall hall,
        Vector2i? toward = null,
        CFDescentGround? ground = null)
    {
        var comp = ent.Comp;
        if (floors.Count == 0 || comp.SurfaceMap is not { } surfaceMap || !TryComp(surfaceMap, out MapGridComponent? surfaceGrid))
            return null;

        var built = new List<(Entity<MapGridComponent> Grid, Vector2i Deepest, HashSet<Vector2i> Free, Vector2i? Hoard)>();
        CFPlanetDescentBuilt? record = null;
        CFDescentStair entry = default;
        var mouths = new List<CFDescentStair>();
        var cuts = new List<Vector2i>();
        var from = middle;
        for (var i = 0; i < Math.Min(floors.Count, comp.DeepMaps.Count); i++)
        {
            var map = comp.DeepMaps[i];
            if (TerminatingOrDeleted(map) || TerminatingOrDeleted(ent) || TerminatingOrDeleted(surfaceMap))
                break;

            var floor = floors[i];

            // A floor come into only at its landing is set with the landing under room for a stair on the floor above.
            var at = middle;
            if (i > 0 && floor.Site.Generator is CFLairGenerator lair)
            {
                var offset = CFLairShaper.LandingCentre(lair, Vector2i.Zero, CFAdventureSiteSystem.DefaultFacing);
                var sides = new List<IReadOnlySet<Vector2i>>();
                foreach (var chamber in CFLairShaper.SideChambers(lair, Vector2i.Zero, CFAdventureSiteSystem.DefaultFacing).Take(floor.Ways - 1))
                {
                    sides.Add(chamber.Select(t => t - offset).ToHashSet());
                }

                if (CFPlanetDescent.FindLanding(built[i - 1].Free, middle + offset, sides, LandingSearch) is not { } landing)
                {
                    Log.Warning($"Floor {i + 1} ({floor.Site.ID}) of the descent in region {region} has no room above its landing, so it and those under it are left out.");
                    break;
                }

                at = landing - offset;
            }

            var grid = LevelGrid(map);
            var gridComp = Comp<MapGridComponent>(grid);

            // The first floor keeps clear of what is already dug on its level (a village's cellars). Its tiles are
            // checked as soon as its shape is worked out, before anything is set out on it or a crate is filled, so a
            // floor that comes too near takes no quest's seed with it when it is thrown away. Too near, it is moved on
            // past the cellars and tried there, a few times: a cave's shape changes with where it is dug. A floor that
            // cannot be moved, held at the edge of the ground above, or still too near after its last move, is built
            // where it is and that is an error.
            var keep = i == 0 && ground is { Dug.Count: > 0 } given ? given : null;
            var rebuilt = false;
            CFSiteLayout? layout = null;
            var gone = false;
            for (var attempt = 0; ; attempt++)
            {
                HashSet<Vector2i>? planned = null;
                var near = 0;
                Func<IReadOnlySet<Vector2i>, bool>? accept = null;
                var trying = (grid, gridComp);
                if (keep != null && attempt <= MaxMoves)
                {
                    var last = attempt == MaxMoves;
                    accept = tiles =>
                    {
                        // A cave lays tiles its shape does not list (its dungeon job's own), so the grid is read as well.
                        planned = new HashSet<Vector2i>(tiles);
                        var laidTiles = _maps.GetAllTiles(trying.grid, trying.gridComp);
                        while (laidTiles.MoveNext(out var laidTile))
                        {
                            planned.Add(laidTile.Value.GridIndices);
                        }

                        near = Overlap(planned, keep.Dug);
                        if (near == 0)
                            return true;

                        var next = MovePast(planned, keep, middle);
                        if (!last && next != middle)
                            return false;

                        Log.Error($"The {floor.Site.ID} under region {region} comes within 2 tiles of what was dug on its level ({near} tiles), such as a village's cellars, and cannot be moved further on.");
                        return true;
                    };
                }

                layout = await _sites.GenerateOn(floor.Site, (grid, gridComp), at, null, floor.Level,
                    floor.PartySize, seed + 7919 * (i + 1), encounters: floor.Encounters, accept: accept, pacing: floor.Pacing);

                if (TerminatingOrDeleted(grid) || TerminatingOrDeleted(map))
                {
                    gone = true;
                    break;
                }

                // Refused: moved on and tried again on a new grid (a cave's tiles are laid while its shape is worked out).
                if (keep == null || layout != null || planned == null || near == 0 || attempt >= MaxMoves)
                    break;

                var moved = MovePast(planned, keep, middle);
                Log.Warning($"The {floor.Site.ID} under region {region} would come within 2 tiles of what was dug on its level ({near} tiles), so it is built {moved - middle} further on.");
                middle = moved;
                at = moved;
                rebuilt = true;
                Drop(grid);
                grid = LevelGrid(map);
                gridComp = Comp<MapGridComponent>(grid);
            }

            if (gone)
            {
                Drop(grid);
                break;
            }

            if (layout is not { } laid)
            {
                Log.Warning($"Floor {i + 1} ({floor.Site.ID}) of the descent in region {region} could not be built, so it and those under it are left out.");
                Drop(grid);
                break;
            }

            _sites.DigOut(map, (grid, gridComp));
            var free = Free((grid, gridComp));

            if (i == 0)
            {
                // A floor with its own place to come down, such as a tunnel cave's way in, is come into there where
                // the ground above allows.
                var into = free;
                if (laid.Arrivals is { } own)
                {
                    into = new HashSet<Vector2i>(free);
                    into.IntersectWith(own);
                }

                var found = ground is { } on
                    ? FindMouth(into, on, hall, floor.Site.ID, region) ?? (into == free ? null : FindMouth(free, on, hall, floor.Site.ID, region))
                    : null;
                var onGround = found != null;

                // Off the ground it was given, the building still never stands on what the stage put there or its trail.
                found ??= CFPlanetDescent.FindEntry(into, middle, toward, hall, ground is { } off ? Kept(off) : null)
                    ?? CFPlanetDescent.FindEntry(free, middle, toward, hall, ground is { } wider ? Kept(wider) : null);
                if (found is not { } first)
                {
                    Log.Warning(ground == null
                        ? $"The {floor.Site.ID} in region {region} of the planet below has no room for its way up."
                        : $"The {floor.Site.ID} in region {region} of the planet below has no room for its way up that clears nothing put on the ground above or its trail.");
                    Drop(grid);
                    return null;
                }

                if (ground is { } reached && !onGround && !CFPlanetDescent.Reachable(reached.Walkable, reached.From, first, hall))
                    Log.Warning($"The way up from the {floor.Site.ID} under region {region} stands where it may not be reached from the ground it was given.");

                if (rebuilt && onGround && ground is { } wanted && ((first.Tile + first.Climb * MouthLength(hall)) - wanted.Target).Length > MouthNear)
                    Log.Warning($"The {floor.Site.ID} under region {region} was moved off what was dug on its level, so its way up opens {first.Tile + first.Climb * MouthLength(hall)}, more than {MouthNear} tiles from where it was wanted at {wanted.Target}.");

                entry = first;
                SetStair(comp, (grid, gridComp), free, entry);
                record = new CFPlanetDescentBuilt { Region = region, Entry = entry, OnGround = onGround, Ground = ground };
                record.Floors.Add(grid);
                from = entry.Tile;

                // More ways down from the ground, each apart from those before it.
                if (onGround && ground is { } wide)
                {
                    var taken = new List<CFDescentStair> { entry };
                    for (var w = 1; w < floor.Ways; w++)
                    {
                        // Into the floor's own way in where it fits, else clear of its fights, else anywhere.
                        var found2 = FindMoreMouth(into, wide, hall, taken, out var cut);
                        if (found2 == null && laid.Fights is { } fights)
                            found2 = FindMoreMouth(ClearOf(free, fights), wide, hall, taken, out cut);

                        found2 ??= FindMoreMouth(free, wide, hall, taken, out cut);
                        if (found2 is not { } more)
                        {
                            var under = free.Count(wide.Walkable.Contains);
                            var among = free.Count(wide.Placed.Contains);
                            Log.Warning($"The {floor.Site.ID} under region {region} has room for {w} of its {floor.Ways} ways up on the ground it was given: of its {free.Count} free tiles, {under} lie under open ground and {among} under what was set out there.");
                            break;
                        }

                        SetStair(comp, (grid, gridComp), free, more);
                        taken.Add(more);
                        mouths.Add(more);
                        cuts.AddRange(cut);
                    }
                }
            }
            else
            {
                // A floor with a landing is come down onto there and nowhere else.
                var lower = free;
                if (laid.Arrivals is { } arrivals)
                {
                    lower = new HashSet<Vector2i>(free);
                    lower.IntersectWith(arrivals);
                }

                var above = built[i - 1];
                if (CFPlanetDescent.FindStair(above.Free, lower, from) is not { } stair)
                {
                    Log.Warning($"Floor {i + 1} ({floor.Site.ID}) of the descent in region {region} has no stair up, so it and those under it are left out.");
                    Drop(grid);
                    break;
                }

                SetStairBetween(comp, above.Grid, above.Free, (grid, gridComp), free, stair);
                from = stair.Tile;
                record!.Stairs.Add(stair);
                record.Floors.Add(grid);

                // More ways down to this floor: into each of its side chambers where it has them, anywhere spread apart
                // where it can be come into anywhere.
                var forks = new List<CFDescentStair>();
                if (laid.Arrivals != null)
                {
                    foreach (var chamber in (laid.MoreArrivals ?? new List<HashSet<Vector2i>>()).Take(floor.Ways - 1))
                    {
                        var into = new HashSet<Vector2i>(free);
                        into.IntersectWith(chamber);
                        if (CFPlanetDescent.FindStair(above.Free, into, stair.Tile) is not { } side)
                            continue;

                        SetStairBetween(comp, above.Grid, above.Free, (grid, gridComp), free, side);
                        forks.Add(side);
                    }
                }
                else if (floor.Ways > 1)
                {
                    foreach (var other in CFPlanetDescent.FindStairs(above.Free, free, from, floor.Ways - 1))
                    {
                        // Each is looked for after the last was set, so none shares a tile; apart from the first as well.
                        if ((other.Tile - stair.Tile).Length < CFPlanetDescent.StairSpread ||
                            forks.Any(f => (f.Tile - other.Tile).Length < CFPlanetDescent.StairSpread) ||
                            !CFPlanetDescent.Fits(other, above.Free, free))
                        {
                            continue;
                        }

                        SetStairBetween(comp, above.Grid, above.Free, (grid, gridComp), free, other);
                        forks.Add(other);
                    }
                }

                foreach (var fork in forks)
                {
                    record.Forks.Add((i, fork));
                }

                if (forks.Count + 1 < floor.Ways)
                    Log.Warning($"Floor {i + 1} ({floor.Site.ID}) of the descent in region {region} has {forks.Count + 1} of its {floor.Ways} ways down to it.");
            }

            built.Add(((grid, gridComp), laid.Deepest, free, laid.Hoard));
        }

        // The planet, its surface or its first floor may have gone while the floors were built: then nothing of the
        // descent is kept, so no floor is left under a world that is no more.
        if (record == null || TerminatingOrDeleted(ent) || TerminatingOrDeleted(surfaceMap) ||
            !TryComp(surfaceMap, out surfaceGrid) || built.Count == 0 || TerminatingOrDeleted(built[0].Grid))
        {
            foreach (var (grid, _, _, _) in built)
            {
                Drop(grid);
            }

            return null;
        }

        comp.Descents.Add(record);
        SetDescentOpenings(comp, record, true);

        // The way down stays open: the ground's tiles are never laid over it.
        var plan = CFPlanetDescent.Hall(entry, hall);
        comp.Holes.UnionWith(entry.Opening);
        record.Hall = plan;
        SetHall(comp, (surfaceMap, surfaceGrid), hall, plan, entry, record.Cleared);
        if (hall != CFDescentHall.CaveMouth && comp.LevelMaps.Count > 0)
            SetHallRoof(comp, (surfaceMap, surfaceGrid), plan);

        var moreHalls = new List<CFDescentHallPlan>();
        foreach (var mouth in mouths)
        {
            var morePlan = CFPlanetDescent.Hall(mouth, hall);
            comp.Holes.UnionWith(mouth.Opening);
            SetHall(comp, (surfaceMap, surfaceGrid), hall, morePlan, mouth, record.Cleared);
            if (hall != CFDescentHall.CaveMouth && comp.LevelMaps.Count > 0)
                SetHallRoof(comp, (surfaceMap, surfaceGrid), morePlan);

            record.Mouths.Add((mouth, morePlan));
            moreHalls.Add(morePlan);
        }

        // The way cut to a building set among the trees.
        foreach (var tile in cuts)
        {
            Clear((surfaceMap, surfaceGrid), tile, record.Cleared);
        }

        var deepest = built[^1];
        record.Hoard = deepest.Hoard;
        return new CFDescentResult(entry, plan, deepest.Grid, deepest.Deepest, built.Count) { MoreHalls = moreHalls };
    }

    /// <summary>
    /// The earth biome treats empty tiles as unloaded ground unless the map records a deliberate opening.
    /// Each dungeon grid starts at the map origin, so the opening uses the same tiles on the map above the stair.
    /// </summary>
    private void SetDescentOpenings(CFPlanetBelowComponent comp, CFPlanetDescentBuilt descent, bool open)
    {
        for (var i = 0; i < descent.Stairs.Count; i++)
            SetOpening(comp.DeepMaps[i], descent.Stairs[i]);

        foreach (var (floor, stair) in descent.Forks)
            SetOpening(comp.DeepMaps[floor - 1], stair);

        void SetOpening(EntityUid map, CFDescentStair stair)
        {
            var dug = EnsureComp<CFZLevelDugHolesComponent>(map);
            if (open)
                dug.Holes.UnionWith(stair.Opening);
            else
                dug.Holes.ExceptWith(stair.Opening);

            Dirty(map, dug);
        }
    }

    /// <summary>
    /// Deletes a floor's grid, unless it is gone already, and every island that split off it (a cave's dungeon job
    /// splits its grid as it finishes).
    /// </summary>
    private void Drop(EntityUid grid)
    {
        _anchored.DeleteWithPieces(grid);
    }

    /// <summary>How near the target a building on given ground is first looked for, with its door opening there.</summary>
    private const float MouthNear = 8f;

    /// <summary>How many times a first floor too near what is dug on its level is moved on and tried again.</summary>
    private const int MaxMoves = 3;

    /// <summary>
    /// The way up from the first floor to a building on the ground it was given. Near the target first, then anywhere:
    /// each where it touches nothing the stage set out or put there and none of its trail, then where it only keeps off
    /// what was put there and the trail, clearing trees and rocks. Null, with a warning, when none fits.
    /// </summary>
    private CFDescentStair? FindMouth(HashSet<Vector2i> free, CFDescentGround ground, CFDescentHall hall, string site, Vector2i region)
    {
        var kept = Kept(ground);
        var strict = new HashSet<Vector2i>(kept);
        strict.UnionWith(ground.Placed);
        foreach (var within in new float?[] { MouthNear, null })
        {
            if (CFPlanetDescent.FindMouth(free, ground.Walkable, ground.From, hall, ground.Target, strict, within: within) is { } clear)
                return clear;

            if (CFPlanetDescent.FindMouth(free, ground.Walkable, ground.From, hall, ground.Target, kept, within: within) is { } cleared)
                return cleared;
        }

        Log.Warning($"The {site} under region {region} has no room for its way up on the ground it was given, so it goes nearest the middle.");
        return null;
    }

    /// <summary>How much further from where it was wanted a lair's landing may go to give its side chambers room above.</summary>
    private const int LandingSearch = 14;

    /// <summary>How many places a further way up is walked to before giving up: more than the first, which has its pick.</summary>
    private const int MoreMouthTries = 200;

    /// <summary>How far from a fight chamber's edge another way down keeps.</summary>
    private const int FightClearance = 5;

    /// <summary>The tiles of <paramref name="free"/> well away from every chamber in <paramref name="fights"/>.</summary>
    private static HashSet<Vector2i> ClearOf(HashSet<Vector2i> free, List<Box2i> fights)
    {
        return free.Where(t => !fights.Any(box =>
                t.X >= box.Left - FightClearance && t.X < box.Right + FightClearance
                && t.Y >= box.Bottom - FightClearance && t.Y < box.Top + FightClearance))
            .ToHashSet();
    }

    /// <summary>
    /// One more way up from the first floor to a building on the ground it was given: as near the target as the first,
    /// no tile of its box within <see cref="CFPlanetDescent.StairSpread"/> of a stair already <paramref name="taken"/>,
    /// or, with no room that far off, within <see cref="CFPlanetDescent.MouthSpreadLeast"/>. On open ground first; then
    /// among what the stage set out (a forest's trees), with the way to it in <paramref name="cut"/>.
    /// </summary>
    private CFDescentStair? FindMoreMouth(HashSet<Vector2i> free, CFDescentGround ground, CFDescentHall hall,
        List<CFDescentStair> taken, out List<Vector2i> cut)
    {
        cut = new List<Vector2i>();
        foreach (var spread in new[] { (int) CFPlanetDescent.StairSpread, CFPlanetDescent.MouthSpreadLeast })
        {
            var kept = Kept(ground);
            foreach (var stair in taken)
            {
                for (var x = -spread; x <= spread; x++)
                {
                    for (var y = -spread; y <= spread; y++)
                    {
                        kept.Add(stair.Tile + new Vector2i(x, y));
                    }
                }
            }

            var strict = new HashSet<Vector2i>(kept);
            strict.UnionWith(ground.Placed);
            if ((CFPlanetDescent.FindMouth(free, ground.Walkable, ground.From, hall, ground.Target, strict, MoreMouthTries) ??
                 CFPlanetDescent.FindMouth(free, ground.Walkable, ground.From, hall, ground.Target, kept, MoreMouthTries)) is { } found)
            {
                return found;
            }

            // No room on the open ground: among what the stage set out (a forest's trees), with a way cut to it.
            var open = new HashSet<Vector2i>(ground.Walkable);
            open.UnionWith(ground.Placed);
            open.ExceptWith(ground.Populated);
            if (!open.Contains(ground.From) ||
                CFPlanetDescent.FindMouth(free, open, ground.From, hall, ground.Target, kept, MoreMouthTries) is not { } among ||
                CFPlanetDescent.CutPath(ground.Walkable, open, ground.From, among, hall) is not { } way)
            {
                continue;
            }

            cut = way;
            return among;
        }

        return null;
    }

    /// <summary>Sets a stair from a floor up to the one above: the stair, the opening over it and the rail round that.</summary>
    private void SetStairBetween(CFPlanetBelowComponent comp, Entity<MapGridComponent> upper, HashSet<Vector2i> upperFree,
        Entity<MapGridComponent> lower, HashSet<Vector2i> lowerFree, CFDescentStair stair)
    {
        SetStair(comp, lower, lowerFree, stair);
        Open(upper, stair);
        Place(comp.DescentRail, upper, stair.Tile, false, stair.Rotation);
        foreach (var tile in stair.Opening)
        {
            upperFree.Remove(tile);
        }

        upperFree.Remove(stair.Arrival);
    }

    /// <summary>What a building on given ground never covers: what the stage put there after its shape, and its trail.</summary>
    private static HashSet<Vector2i> Kept(CFDescentGround ground)
    {
        var kept = new HashSet<Vector2i>(ground.Populated);
        kept.UnionWith(ground.Trail);
        return kept;
    }

    /// <summary>How far along its climb from its stair a building's door opens onto the ground: the tile past its door.</summary>
    private static int MouthLength(CFDescentHall hall)
    {
        var stair = new CFDescentStair(Vector2i.Zero, new Vector2i(0, 1));
        return CFPlanetDescent.Hall(stair, hall).Door.Y + 1;
    }

    /// <summary>How many tiles of a floor lie within 2 tiles of one in <paramref name="dug"/>.</summary>
    private int Overlap(Entity<MapGridComponent> grid, IReadOnlySet<Vector2i> dug)
    {
        var tiles = new List<Vector2i>();
        var all = _maps.GetAllTiles(grid, grid.Comp);
        while (all.MoveNext(out var tileRef))
        {
            tiles.Add(tileRef.Value.GridIndices);
        }

        return Overlap(tiles, dug);
    }

    /// <summary>How many of <paramref name="tiles"/> lie within 2 tiles of one in <paramref name="dug"/>.</summary>
    private static int Overlap(IEnumerable<Vector2i> tiles, IReadOnlySet<Vector2i> dug)
    {
        var count = 0;
        foreach (var tile in tiles)
        {
            var near = false;
            for (var x = -2; x <= 2 && !near; x++)
            {
                for (var y = -2; y <= 2 && !near; y++)
                {
                    near = dug.Contains(tile + new Vector2i(x, y));
                }
            }

            if (near)
                count++;
        }

        return count;
    }

    /// <summary>
    /// Where the middle of a floor that came too near <paramref name="ground"/>'s dug tiles goes: on along its axis until
    /// the near edge of the floor as it would be built (<paramref name="tiles"/>) lies 3 tiles past the farthest dug tile,
    /// kept inside its box.
    /// </summary>
    private Vector2i MovePast(IEnumerable<Vector2i> tiles, CFDescentGround ground, Vector2i middle)
    {
        var axis = ground.Axis;
        var near = int.MaxValue;
        foreach (var tile in tiles)
        {
            near = Math.Min(near, Dot(tile, axis));
        }

        var far = ground.Dug.Max(t => Dot(t, axis));
        var shift = Math.Max(4, far + 3 - near);
        return Within(middle + axis * shift, ground, "rebuilt");
    }

    /// <summary>A point kept 4 tiles inside the ground's box, with a warning when it had to be pulled back.</summary>
    internal Vector2i Within(Vector2i point, CFDescentGround ground, string what)
    {
        if (ground.Within is not { } box)
            return point;

        var kept = new Vector2i(
            Math.Clamp(point.X, box.Left + 4, Math.Max(box.Left + 4, box.Right - 5)),
            Math.Clamp(point.Y, box.Bottom + 4, Math.Max(box.Bottom + 4, box.Top - 5)));
        if (kept != point)
            Log.Warning($"The middle of the depths ({what}) was held at the edge of the ground above, at {kept} in place of {point}.");

        return kept;
    }

    private static int Dot(Vector2i a, Vector2i b) => a.X * b.X + a.Y * b.Y;

    /// <summary>A built descent as a site's layout: the building's box is what the ground keeps clear.</summary>
    private static async Task<CFSiteLayout?> DescentLayout(Task<CFDescentResult?> building)
    {
        if (await building is not { } result)
            return null;

        return new CFSiteLayout(result.Entry.Arrival, result.Deepest, result.Hall.Bounds)
        {
            Areas = new List<Box2i> { result.Hall.Bounds },
        };
    }

    /// <summary>The tiles of a floor with floor on them and nothing anchored: where a stair can stand or be walked to.</summary>
    private HashSet<Vector2i> Free(Entity<MapGridComponent> grid)
    {
        var free = new HashSet<Vector2i>();
        var tiles = _maps.GetAllTiles(grid, grid.Comp);
        while (tiles.MoveNext(out var tileRef))
        {
            var anchored = _maps.GetAnchoredEntities(grid, grid.Comp, tileRef.Value.GridIndices);
            if (!anchored.MoveNext(out _))
                free.Add(tileRef.Value.GridIndices);
        }

        return free;
    }

    /// <summary>Puts a stair on a floor, which is then no longer free where it stands and is walked onto from.</summary>
    private void SetStair(CFPlanetBelowComponent comp, Entity<MapGridComponent> grid, HashSet<Vector2i> free, CFDescentStair stair)
    {
        Place(comp.DescentStair, grid, stair.Tile, false, stair.Rotation);
        free.Remove(stair.Tile);
        free.Remove(stair.Approach);
    }

    /// <summary>Leaves a floor open over a stair, with nothing on the open tiles.</summary>
    private void Open(Entity<MapGridComponent> grid, CFDescentStair stair)
    {
        foreach (var tile in stair.Opening)
        {
            Clear(grid, tile);
        }

        _maps.SetTiles(grid, grid.Comp, stair.Opening.Select(tile => (tile, Tile.Empty)).ToList());
    }

    /// <summary>Deletes whatever is anchored on a tile, noting each one's prototype in <paramref name="cleared"/>.</summary>
    private void Clear(Entity<MapGridComponent> grid, Vector2i tile, List<string>? cleared = null)
    {
        var anchored = _maps.GetAnchoredEntities(grid, grid.Comp, tile);
        var doomed = new List<EntityUid>();
        while (anchored.MoveNext(out var uid))
        {
            doomed.Add(uid.Value);
        }

        foreach (var uid in doomed)
        {
            if (cleared != null && MetaData(uid).EntityPrototype?.ID is { } id)
                cleared.Add(id);

            Del(uid);
        }
    }

    /// <summary>
    /// Roofs the hall on the grid of the level above the ground: red roof tiles over its floor, walls and door, and a
    /// slope on each rim tile climbing in to a flat ridge, as a village house's roof is laid. The cell grids are made
    /// with the world, so it is there whenever this region is built.
    /// </summary>
    private void SetHallRoof(CFPlanetBelowComponent comp, Entity<MapGridComponent> surface, CFDescentHallPlan hall)
    {
        var footprint = new HashSet<Vector2i>(hall.Floor.Concat(hall.Walls)) { hall.Door };
        var box = hall.Bounds;
        var ridge = new Box2i(box.Left + 1, box.Bottom + 1, box.Right - 1, box.Top - 1);

        bool InRidge(Vector2i t) => t.X >= ridge.Left && t.X < ridge.Right && t.Y >= ridge.Bottom && t.Y < ridge.Top;

        var tile = new Tile(_tiles[comp.HallRoofTile].TileId);
        foreach (var index in footprint)
        {
            if (Spot(comp, surface, 1, index) is { } spot)
                Clear(spot.Grid, spot.Tile);
        }

        SetLevelTiles(comp, surface, 1, footprint.Select(index => (index, tile)));

        var rim = footprint.Where(t => !InRidge(t)).ToList();
        foreach (var piece in CFCliffRim.Pieces(InRidge, rim))
        {
            var id = piece.Piece switch
            {
                CFCliffPiece.Straight => comp.HallRoofRamp,
                CFCliffPiece.OuterCorner => comp.HallRoofRampCorner,
                _ => comp.HallRoofRampInner,
            };

            var on = CFCliffRim.DrawnOn(piece);
            if (!footprint.Contains(on))
                continue;

            PlaceOn(comp, surface, 1, on, id, false, new Angle(CFHouseShaper.RampTurns(piece) * Math.PI / 2));
        }
    }

    /// <summary>
    /// Sets the building over the way down on the surface, over whatever grew there: its floor and walls, its door,
    /// the opening over the stair, and the rail round it.
    /// </summary>
    private void SetHall(CFPlanetBelowComponent comp, Entity<MapGridComponent> surface, CFDescentHall kind,
        CFDescentHallPlan hall, CFDescentStair entry, List<string>? cleared = null)
    {
        var (floorId, wall) = kind switch
        {
            CFDescentHall.Temple => (comp.TempleFloor, comp.TempleWall),
            CFDescentHall.CaveMouth => (comp.CaveFloor, comp.CaveWall),
            _ => (comp.HallFloor, comp.HallWall),
        };
        var floor = new Tile(_tiles[floorId].TileId);

        for (var x = hall.Bounds.Left; x < hall.Bounds.Right; x++)
        {
            for (var y = hall.Bounds.Bottom; y < hall.Bounds.Top; y++)
            {
                Clear(surface, new Vector2i(x, y), cleared);
            }
        }

        var laid = hall.Floor.Concat(hall.Walls).Append(hall.Door).Select(tile => (tile, floor)).ToList();
        _maps.SetTiles(surface, surface.Comp, laid);

        foreach (var tile in hall.Walls)
        {
            Place(wall, surface, tile, false);
        }

        // A cave's mouth is only a way in, with no door.
        if (kind != CFDescentHall.CaveMouth)
            Place(comp.HallDoor, surface, hall.Door, false, entry.Rotation);

        Open(surface, entry);
        Place(comp.DescentRail, surface, entry.Tile, false, entry.Rotation);
    }
}

/// <summary>
/// One floor of a descent: the site built there, the level it is built at, its encounters in place of the site's own,
/// and the party size they are planned for.
/// </summary>
public readonly record struct CFDescentFloor(
    CFAdventureSitePrototype Site,
    int Level,
    IReadOnlyList<CFThreat>? Encounters = null,
    int PartySize = CFEncounterRules.BaseParty,
    int Ways = 1,
    CFDungeonPacing? Pacing = null);

/// <summary>
/// The ground a descent's building must stand on, such as a forest's walkable floor: where the party comes from over
/// it, and where on it the building is wanted (the trail's end).
/// </summary>
public sealed record CFDescentGround(IReadOnlySet<Vector2i> Walkable, Vector2i From, Vector2i Target)
{
    /// <summary>The trail to the target. The building never stands on it.</summary>
    public IReadOnlySet<Vector2i> Trail { get; init; } = new HashSet<Vector2i>();

    /// <summary>Where encounters, treasure and traps stand. The building never clears them.</summary>
    public IReadOnlySet<Vector2i> Populated { get; init; } = new HashSet<Vector2i>();

    /// <summary>What the stage's shape set out (trees, rocks). The building keeps off it where it can.</summary>
    public IReadOnlySet<Vector2i> Placed { get; init; } = new HashSet<Vector2i>();

    /// <summary>What is already dug on the first level below, such as a village's cellars. The first floor keeps 2 tiles off it.</summary>
    public IReadOnlySet<Vector2i> Dug { get; init; } = new HashSet<Vector2i>();

    /// <summary>The way the first floor is moved when it comes too near <see cref="Dug"/>.</summary>
    public Vector2i Axis { get; init; } = new(0, 1);

    /// <summary>The box the depths' middle stays inside, such as the stage's own.</summary>
    public Box2i? Within { get; init; }
}

/// <summary>
/// A site built under the planet: the stair up from its first floor, the building over it, and the deepest floor kept,
/// with the site's deepest point on it, where the dungeon core goes.
/// </summary>
public sealed record CFDescentResult(CFDescentStair Entry, CFDescentHallPlan Hall, EntityUid DeepestGrid, Vector2i Deepest, int Floors)
{
    /// <summary>The buildings over the other ways down from the surface, when there are several.</summary>
    public IReadOnlyList<CFDescentHallPlan> MoreHalls { get; init; } = new List<CFDescentHallPlan>();
}
