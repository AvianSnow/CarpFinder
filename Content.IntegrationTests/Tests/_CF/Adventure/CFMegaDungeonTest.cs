using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Atmos.Components;
using Content.Server.CF.Adventure;
using Content.Server.CF.Outdoors;
using Content.Server.Parallax;
using Content.Server.CF.Planet;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Adventure.Generation;
using Content.Shared.CF.Planet;
using Content.Shared.CF.ZLevels;
using Content.Shared.Doors.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Adventure;

/// <summary>The mega dungeon built on a planet: every stage, the ways between, and the dragon at the end.</summary>
[TestFixture]
[TestOf(typeof(CFAdventureSiteSystem))]
public sealed class CFMegaDungeonTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    private static readonly ProtoId<CFPlanetSitePrototype> Meadow = "Meadow";
    private static readonly ProtoId<CFAdventureSitePrototype> Mega = "MegaDungeon";
    private static readonly ProtoId<CFAdventurePrototype> Descent = "DragonsDescent";
    private static readonly ProtoId<CFAdventureSitePrototype> Lair = "DragonLair";
    private static readonly ProtoId<CFAdventureSitePrototype> Cave = "Cave";

    /// <summary>A cave on a stock noise layout, which is dug over ticks; a tunnel cave is dug at once.</summary>
    private static readonly ProtoId<CFAdventureSitePrototype> NoiseCave = "SkyRuinCave";
    private static readonly ProtoId<CFAdventureSitePrototype> Crypt = "Crypt";

    /// <summary>
    /// The run goes down. From the village's entrance a party walks through the forest to the cave's mouth, down into
    /// the cave on the first level below, on down to the crypt on the second and the dragon's lair on the third. There it
    /// lands before the rest room with its burning bonfire and its chest of potions, meets that room before the dragon,
    /// and walks on to the dragon and the core past it.
    /// </summary>
    [Test]
    public async Task TheWholeRunCanBeWalkedToTheDragon([Values(3, 41, 7, 19)] int seed)
    {
        var (planet, world) = await Voyage(seed);

        // Long enough for the bonfire to catch.
        await Pair.RunTicksSync(90);

        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var comp = world.Comp;
            Assert.That(comp.Descents, Has.Count.EqualTo(1), "One way down from the ground.");
            var descent = comp.Descents[0];
            Assert.That(descent.Floors, Has.Count.EqualTo(3), "The cave, the crypt and the lair, one under another.");
            Assert.That(descent.Stairs, Has.Count.EqualTo(2), "A stair between each two floors.");
            for (var i = 0; i < 3; i++)
            {
                Assert.That(SEntMan.GetComponent<TransformComponent>(descent.Floors[i]).MapUid, Is.EqualTo(comp.DeepMaps[i]),
                    $"Floor {i + 1} is on level {i + 1} below the ground.");
            }

            var counts = new Dictionary<(EntityUid, string), List<EntityUid>>();
            var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var meta, out var xform))
            {
                if (xform.GridUid is not { } on || meta.EntityPrototype is not { } proto)
                    continue;

                if (!counts.TryGetValue((on, proto.ID), out var list))
                    counts[(on, proto.ID)] = list = new List<EntityUid>();
                list.Add(uid);
            }

            List<EntityUid> Of(EntityUid grid, string id) => counts.GetValueOrDefault((grid, id)) ?? new List<EntityUid>();

            var surface = comp.SurfaceMap!.Value;
            var cave = descent.Floors[0];
            var crypt = descent.Floors[1];
            var lair = descent.Floors[2];
            Assert.That(new[] { "FloraStalagmite", "CFWallStoneIronOre", "CFWallStoneCopperOre", "CFWallStoneCoalOre" }
                .Any(id => Of(cave, id).Count > 0), "The first floor is the cave.");
            Assert.That(Of(crypt, "CFWallMarbleBrick"), Is.Not.Empty, "The second floor is the crypt.");
            Assert.That(Of(lair, "CFEncounterSpawnerDragonLair"), Has.Count.EqualTo(1), "The dragon waits on the third.");
            Assert.That(Of(lair, "CFBonfireLit"), Has.Count.EqualTo(1), "The rest room has its bonfire.");
            Assert.That(Of(lair, "CFLairSupplies"), Has.Count.EqualTo(1), "The rest room has its supplies.");
            Assert.That(Of(surface, "CFEncounterSpawnerDragonLair"), Is.Empty, "No dragon on the ground.");
            var dragon = Of(lair, "CFEncounterSpawnerDragonLair")[0];
            var bonfire = Of(lair, "CFBonfireLit")[0];
            var supplies = Of(lair, "CFLairSupplies")[0];

            Assert.Multiple(() =>
            {
                // The stairs really stand where the walk below goes down them, with the floor above open over each.
                var stair = comp.DescentStair.Id;
                bool StairOn(EntityUid grid, Vector2i at)
                {
                    var anchored = maps.GetAnchoredEntities(grid, SEntMan.GetComponent<MapGridComponent>(grid), at);
                    while (anchored.MoveNext(out var uid))
                    {
                        if (SEntMan.GetComponent<MetaDataComponent>(uid.Value).EntityPrototype?.ID == stair)
                            return true;
                    }

                    return false;
                }

                bool OpenOver(EntityUid grid, CFDescentStair way) => way.Opening.All(t =>
                    maps.GetTileRef(grid, SEntMan.GetComponent<MapGridComponent>(grid), t).Tile.IsEmpty);

                Assert.That(StairOn(cave, descent.Entry.Tile), "A stair climbs from the cave to the mouth.");
                Assert.That(OpenOver(surface, descent.Entry), "The ground is open over it.");
                for (var i = 0; i < descent.Stairs.Count; i++)
                {
                    Assert.That(StairOn(descent.Floors[i + 1], descent.Stairs[i].Tile), $"A stair climbs from floor {i + 2} to floor {i + 1}.");
                    Assert.That(OpenOver(descent.Floors[i], descent.Stairs[i]), $"Floor {i + 1} is open over it.");
                }

                // The hoard is where the lair's shape put it: coins on its tile and the chest a few steps off.
                Assert.That(descent.Hoard, Is.Not.Null, "The lair has a hoard.");
                var hoard = descent.Hoard!.Value;
                var lairTiles = SEntMan.GetComponent<MapGridComponent>(lair);
                Assert.That(maps.GetTileRef(lair, lairTiles, hoard).Tile.IsEmpty, Is.False, "The hoard lies on the lair's floor.");
                var chests = Of(lair, "CFGoldChest")
                    .Select(c => maps.CoordinatesToTile(lair, lairTiles, SEntMan.GetComponent<TransformComponent>(c).Coordinates))
                    .ToList();
                Assert.That(chests.Any(c => (c - hoard).Length <= 6), $"The dragon's chest stands by its hoard at {hoard}; chests at {string.Join(", ", chests)}.");

                Assert.That(SEntMan.GetComponent<FlammableComponent>(bonfire).OnFire, "The bonfire is burning.");

                var inside = SEntMan.System<SharedContainerSystem>().GetContainer(supplies, "entity_storage").ContainedEntities
                    .Select(e => SEntMan.GetComponent<MetaDataComponent>(e).EntityPrototype!.ID)
                    .ToList();
                Assert.That(inside.Count(id => id == "CFHealingPotionMinor"), Is.EqualTo(4), "Four healing potions.");
                Assert.That(inside.Count(id => id == "CFElixirOfLifeMinor"), Is.EqualTo(2), "Two elixirs of life.");

                // On the ground: from the village's entrance to the arrival inside the cave's mouth.
                var ground = SEntMan.GetComponent<MapGridComponent>(surface);
                var start = maps.CoordinatesToTile(surface, ground, planet.Entrance);
                Assert.That(CFAround(Walk(surface, ground, start, 450), descent.Entry.Arrival),
                    "The cave's mouth can be walked to from the village.");

                // Down each floor: from the foot of the stair down to it, to the arrival by the opening of the next.
                var landings = new List<Vector2i> { descent.Entry.Approach };
                landings.AddRange(descent.Stairs.Select(s => s.Approach));
                for (var i = 0; i < 2; i++)
                {
                    var floor = descent.Floors[i];
                    var reached = Walk(floor, SEntMan.GetComponent<MapGridComponent>(floor), landings[i], 450);
                    Assert.That(CFAround(reached, descent.Stairs[i].Arrival), $"Floor {i + 1} can be crossed to the way down.");
                }

                var lairGrid = SEntMan.GetComponent<MapGridComponent>(lair);
                var tile = (EntityUid uid) => maps.CoordinatesToTile(lair, lairGrid, SEntMan.GetComponent<TransformComponent>(uid).Coordinates);
                var steps = Steps(lair, lairGrid, landings[2], 450);
                int StepsTo(Vector2i target)
                {
                    var best = int.MaxValue;
                    foreach (var (at, n) in steps)
                    {
                        if (System.Math.Abs(at.X - target.X) <= 1 && System.Math.Abs(at.Y - target.Y) <= 1)
                            best = System.Math.Min(best, n);
                    }

                    return best;
                }

                Assert.That(StepsTo(tile(bonfire)), Is.LessThan(int.MaxValue), "The rest room can be walked to.");
                Assert.That(StepsTo(tile(dragon)), Is.LessThan(int.MaxValue), "The dragon can be walked to.");
                Assert.That(StepsTo(tile(bonfire)), Is.LessThan(StepsTo(tile(dragon))), "The rest room is met before the dragon.");
                Assert.That((tile(dragon) - descent.Stairs[1].Tile).Length, Is.GreaterThan(20),
                    "The dragon is far from where the party lands.");

                // The rest room and the landing are laid in brick, the cavern not: the dragon is out of reach of all of it.
                var safe = ((CFLairGenerator) SProtoMan.Index(Lair).Generator).SafeDistance;
                var tiles = Server.ResolveDependency<ITileDefinitionManager>();
                // The brick floor round the bonfire, walls and doors left out: the rest room and the landing before it.
                var hearth = tile(bonfire);
                bool Walled(Vector2i at)
                {
                    var anchored = maps.GetAnchoredEntities(lair, lairGrid, at);
                    while (anchored.MoveNext(out var uid))
                    {
                        if (SEntMan.HasComponent<DoorComponent>(uid.Value) ||
                            SEntMan.TryGetComponent(uid.Value, out OccluderComponent occluder) && occluder.Enabled)
                        {
                            return true;
                        }
                    }

                    return false;
                }

                var rest = maps.GetAllTiles(lair, lairGrid)
                    .Where(t => tiles[t.Tile.TypeId].ID == "CFFloorStonebricks" &&
                                System.Math.Max(System.Math.Abs(t.GridIndices.X - hearth.X), System.Math.Abs(t.GridIndices.Y - hearth.Y)) <= 6 &&
                                !Walled(t.GridIndices))
                    .Select(t => t.GridIndices)
                    .ToList();
                Assert.That(rest, Is.Not.Empty, "The rest room is laid.");
                var near = rest.Where(t => (t - tile(dragon)).Length <= safe).ToList();
                Assert.That(near, Is.Empty,
                    $"The dragon at {tile(dragon)} is out of reach of every tile of the rest room; nearest {string.Join(", ", near.Take(5))}.");

                Assert.That(planet.Deepest.EntityId, Is.EqualTo(lair), "The core is in the lair.");
                var core = maps.CoordinatesToTile(lair, lairGrid, planet.Deepest);
                Assert.That(StepsTo(core), Is.LessThan(int.MaxValue), "The core, which is solid, can be walked up to.");
            });
        });

        await Server.WaitPost(() => SEntMan.DeleteEntity(planet.Map));
    }

    /// <summary>
    /// There is more than one way to the dragon: two cave mouths on the ground, two stairs from the cave to the crypt,
    /// and three ways into the lair, the landing and a chamber either side of the cavern. Every way down from the ground
    /// leads to the core, and with any one way shut (a mouth, or a stair between two floors) the core is still reached.
    /// </summary>
    [Test]
    public async Task ThereAreSeveralWaysToTheCore([Values(3, 41, 7, 19)] int seed)
    {
        var (planet, world) = await Voyage(seed);

        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var comp = world.Comp;
            var descent = comp.Descents[0];
            Assert.That(descent.Floors, Has.Count.EqualTo(3));
            var surface = comp.SurfaceMap!.Value;
            var ground = SEntMan.GetComponent<MapGridComponent>(surface);

            var mouths = new List<CFDescentStair> { descent.Entry };
            mouths.AddRange(descent.Mouths.Select(m => m.Entry));
            // The stairs down to each floor below the first: [0] cave to crypt, [1] crypt to lair.
            var stairs = new List<List<CFDescentStair>>();
            for (var i = 1; i < descent.Floors.Count; i++)
            {
                var down = new List<CFDescentStair> { descent.Stairs[i - 1] };
                down.AddRange(descent.Forks.Where(f => f.Floor == i).Select(f => f.Stair));
                var dug = SEntMan.GetComponent<CFZLevelDugHolesComponent>(comp.DeepMaps[i - 1]);
                Assert.That(dug.Holes, Is.EquivalentTo(down.SelectMany(stair => stair.Opening)),
                    $"Only the openings over the main and side stairs to floor {i + 1} allow descent.");
                stairs.Add(down);
            }

            Assert.Multiple(() =>
            {
                Assert.That(mouths, Has.Count.GreaterThanOrEqualTo(2), "Two cave mouths on the ground.");
                Assert.That(stairs[0], Has.Count.GreaterThanOrEqualTo(2), "Two stairs from the cave down to the crypt.");
                Assert.That(stairs[1], Has.Count.EqualTo(3), "Three ways into the lair.");
            });

            // Stairs stand well apart; cave mouths too, or as far as the forest over the cave leaves room for.
            foreach (var list in stairs.Append(mouths))
            {
                var least = ReferenceEquals(list, mouths) ? CFPlanetDescent.MouthSpreadLeast : CFPlanetDescent.StairSpread;
                for (var a = 0; a < list.Count; a++)
                {
                    for (var b = a + 1; b < list.Count; b++)
                    {
                        Assert.That((list[a].Tile - list[b].Tile).Length, Is.GreaterThanOrEqualTo(least),
                            $"The ways down at {list[a].Tile} and {list[b].Tile} are apart.");
                    }
                }
            }

            var cave = descent.Floors[0];
            var caveGrid = SEntMan.GetComponent<MapGridComponent>(cave);
            var caveMap = SEntMan.GetComponent<TransformComponent>(cave).MapUid;
            var monsters = SEntMan.EntityQueryEnumerator<CFCombatantComponent, TransformComponent>();
            while (monsters.MoveNext(out _, out var combat, out var xform))
            {
                if (xform.MapUid != caveMap || !combat.DiesAtZeroHp)
                    continue;

                var at = maps.TileIndicesFor(cave, caveGrid, xform.Coordinates);
                foreach (var mouth in mouths)
                {
                    Assert.That((mouth.Tile - at).Length, Is.GreaterThan(5f), $"The way down at {mouth.Tile} does not land among monsters.");
                }
            }

            var stairId = comp.DescentStair.Id;
            bool StairOn(EntityUid grid, Vector2i at)
            {
                var anchored = maps.GetAnchoredEntities(grid, SEntMan.GetComponent<MapGridComponent>(grid), at);
                while (anchored.MoveNext(out var uid))
                {
                    if (SEntMan.GetComponent<MetaDataComponent>(uid.Value).EntityPrototype?.ID == stairId)
                        return true;
                }

                return false;
            }

            bool OpenOver(EntityUid grid, CFDescentStair way) => way.Opening.All(t =>
                maps.GetTileRef(grid, SEntMan.GetComponent<MapGridComponent>(grid), t).Tile.IsEmpty);

            foreach (var mouth in mouths)
            {
                Assert.That(StairOn(descent.Floors[0], mouth.Tile), $"A stair climbs from the cave to the mouth at {mouth.Tile}.");
                Assert.That(OpenOver(surface, mouth), $"The ground is open over the mouth at {mouth.Tile}.");
            }

            for (var i = 0; i < stairs.Count; i++)
            {
                foreach (var stair in stairs[i])
                {
                    Assert.That(StairOn(descent.Floors[i + 1], stair.Tile), $"A stair climbs from floor {i + 2} at {stair.Tile}.");
                    Assert.That(OpenOver(descent.Floors[i], stair), $"Floor {i + 1} is open over the stair at {stair.Tile}.");
                }
            }

            // Every mouth can be walked to from the village.
            var start = maps.CoordinatesToTile(surface, ground, planet.Entrance);
            var overGround = Walk(surface, ground, start, 450);
            foreach (var mouth in mouths)
            {
                Assert.That(CFAround(overGround, mouth.Arrival), $"The mouth at {mouth.Tile} can be walked to from the village.");
            }

            // Walks are kept: each floor is walked once from each place a party can come down onto it.
            var walks = new Dictionary<(int, Vector2i), HashSet<Vector2i>>();
            HashSet<Vector2i> From(int floor, Vector2i at)
            {
                if (!walks.TryGetValue((floor, at), out var reached))
                {
                    var grid = descent.Floors[floor];
                    walks[(floor, at)] = reached = Walk(grid, SEntMan.GetComponent<MapGridComponent>(grid), at, 450);
                }

                return reached;
            }

            var lair = descent.Floors[2];
            var core = maps.CoordinatesToTile(lair, SEntMan.GetComponent<MapGridComponent>(lair), planet.Deepest);

            // Whether the core is reached from the given mouths, going down only stairs that are not shut.
            bool Reaches(IEnumerable<CFDescentStair> open, CFDescentStair? shut)
            {
                var landings = open.Where(m => m != shut).Select(m => m.Approach).ToList();
                for (var floor = 0; floor < 3; floor++)
                {
                    if (landings.Count == 0)
                        return false;

                    if (floor == 2)
                        return landings.Any(l => CFAround(From(2, l), core));

                    var next = new List<Vector2i>();
                    foreach (var stair in stairs[floor])
                    {
                        if (stair != shut && landings.Any(l => CFAround(From(floor, l), stair.Arrival)))
                            next.Add(stair.Approach);
                    }

                    landings = next;
                }

                return false;
            }

            Assert.Multiple(() =>
            {
                foreach (var mouth in mouths)
                {
                    Assert.That(Reaches(new[] { mouth }, null), $"The mouth at {mouth.Tile} leads to the core.");
                }

                foreach (var way in mouths.Concat(stairs.SelectMany(s => s)))
                {
                    Assert.That(Reaches(mouths, way), $"With the way down at {way.Tile} shut, the core is still reached.");
                }

                // Each way into the lair leads to the core by itself.
                foreach (var stair in stairs[1])
                {
                    Assert.That(CFAround(From(2, stair.Approach), core), $"The way into the lair at {stair.Tile} leads to the core.");
                }
            });
        });

        await Server.WaitPost(() => SEntMan.DeleteEntity(planet.Map));
    }

    /// <summary>
    /// The cave's mouth stands at the end of the forest's trail, where a party following it arrives, and clears nothing
    /// that was put in the forest: no creature, treasure or trap stood in its box, and no tile of the trail lies under it.
    /// What it took off its box is counted as it was set: no creature, spawner, crate or trap among it, and none is left
    /// standing in the box either, so as many stood there before it as after, none.
    /// </summary>
    [Test]
    public async Task TheMouthStandsAtTheTrailsEndAndClearsNothing([Values(3, 41, 7, 19)] int seed)
    {
        var (planet, world) = await Voyage(seed);

        await Server.WaitAssertion(() =>
        {
            Assert.That(world.Comp.Descents, Has.Count.EqualTo(1));
            var descent = world.Comp.Descents[0];
            var ground = descent.Ground;
            Assert.That(ground, Is.Not.Null, "The mouth was given the forest to stand on.");
            Assert.That(descent.OnGround, "It stands there.");
            var hall = descent.Hall!;
            var box = hall.Bounds;
            bool InBox(Vector2i t) => t.X >= box.Left && t.X < box.Right && t.Y >= box.Bottom && t.Y < box.Top;
            var outside = hall.Door + descent.Entry.Climb;

            Assert.Multiple(() =>
            {
                Assert.That(ground!.Populated, Is.Not.Empty, "The forest's encounters and treasure were seen.");
                Assert.That(ground.Populated.Where(InBox), Is.Empty, "Nothing put in the forest stood where the mouth was set.");
                Assert.That(ground.Trail, Is.Not.Empty, "The forest has its trail.");
                Assert.That(ground.Trail.Where(InBox), Is.Empty, "No tile of the trail is under the mouth.");
                Assert.That(ground.Trail, Does.Contain(ground.Target), "The mouth is wanted at the trail's end.");
                Assert.That((outside - ground.Target).Length, Is.LessThanOrEqualTo(8), "It opens near the trail's end.");

                // Before it was set: what it cleared, and what still stands in its box. After: only what still stands.
                bool Kept(EntityPrototype proto) => proto.ID.StartsWith("CFEncounterSpawner") ||
                                                    proto.Components.ContainsKey("EntityStorage") ||
                                                    proto.Components.ContainsKey("CFHazard") ||
                                                    proto.Components.ContainsKey("MobState");
                var removed = descent.Cleared.Where(id => Kept(SProtoMan.Index<EntityPrototype>(id))).ToList();
                var surface = world.Comp.SurfaceMap!.Value;
                var standing = new HashSet<EntityUid>();
                SEntMan.System<EntityLookupSystem>().GetLocalEntitiesIntersecting(surface,
                    new Box2(box.Left + 0.01f, box.Bottom + 0.01f, box.Right - 0.01f, box.Top - 0.01f), standing,
                    LookupFlags.Uncontained);
                var after = standing.Where(uid => SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype is { } proto &&
                                                  !proto.Components.ContainsKey("MobState") && Kept(proto))
                    .Select(uid => SEntMan.ToPrettyString(uid).ToString())
                    .ToList();
                var before = removed.Count(id => !SProtoMan.Index<EntityPrototype>(id).Components.ContainsKey("MobState")) + after.Count;
                Assert.That(after.Count, Is.EqualTo(before),
                    $"As many spawners, crates and traps stand in its box after it was set as before; it removed {string.Join(", ", removed)}.");
                Assert.That(removed, Is.Empty, "Setting the mouth removed no creature either.");
                Assert.That(after, Is.Empty, "No spawner, crate or trap is left inside its walls.");

                // A party at the trail's end walks to the mouth in a few steps, round its walls.
                var steps = new Dictionary<Vector2i, int> { [ground.Target] = 0 };
                var open = new Queue<Vector2i>();
                open.Enqueue(ground.Target);
                while (open.TryDequeue(out var at))
                {
                    foreach (var w in new[] { new Vector2i(1, 0), new Vector2i(-1, 0), new Vector2i(0, 1), new Vector2i(0, -1) })
                    {
                        var next = at + w;
                        if (steps.ContainsKey(next) || steps[at] >= 20 || hall.Walls.Contains(next) || hall.Floor.Contains(next) ||
                            !ground.Walkable.Contains(next) && !ground.Trail.Contains(next))
                        {
                            continue;
                        }

                        steps[next] = steps[at] + 1;
                        open.Enqueue(next);
                    }
                }

                Assert.That(steps.GetValueOrDefault(outside, int.MaxValue), Is.LessThanOrEqualTo(16),
                    "From the trail's end the mouth is a few steps away.");
            });
        });

        await Server.WaitPost(() => SEntMan.DeleteEntity(planet.Map));
    }

    /// <summary>
    /// The village's cellars and the cave share the first level below. The cave lies under the forest, clear of them:
    /// no tile of it comes within 2 tiles of a cellar's.
    /// </summary>
    [Test]
    public async Task TheCaveKeepsClearOfTheCellars([Values(3, 41, 7, 19)] int seed)
    {
        var (planet, world) = await Voyage(seed);

        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var comp = world.Comp;
            Assert.That(comp.Descents, Has.Count.EqualTo(1));
            var cave = comp.Descents[0].Floors[0];
            var level = comp.DeepMaps[0];
            var near = new HashSet<Vector2i>();
            var cellars = 0;
            var grids = SEntMan.AllEntityQueryEnumerator<MapGridComponent, TransformComponent>();
            while (grids.MoveNext(out var uid, out var grid, out var xform))
            {
                if (xform.MapUid != level || uid == level || uid == cave)
                    continue;

                foreach (var tile in maps.GetAllTiles(uid, grid))
                {
                    cellars++;
                    for (var x = -2; x <= 2; x++)
                    {
                        for (var y = -2; y <= 2; y++)
                        {
                            near.Add(tile.GridIndices + new Vector2i(x, y));
                        }
                    }
                }
            }

            Assert.That(cellars, Is.GreaterThan(0), "The village has cellars on the first level below.");
            var caveGrid = SEntMan.GetComponent<MapGridComponent>(cave);
            var close = maps.GetAllTiles(cave, caveGrid).Count(t => near.Contains(t.GridIndices));
            Assert.That(close, Is.Zero, "No tile of the cave comes within 2 tiles of a cellar.");
        });

        await Server.WaitPost(() => SEntMan.DeleteEntity(planet.Map));
    }

    /// <summary>
    /// The cobblestone road from the landing pad comes into the village, the first stage, down one of its streets, so a
    /// party that keeps to the cobbles walks from the landing point to the well in its square.
    /// </summary>
    [Test]
    public async Task TheLandingRoadJoinsTheVillageStreets()
    {
        var (planet, world) = await Voyage(3);
        var surface = world.Comp.SurfaceMap!.Value;

        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var grid = SEntMan.GetComponent<MapGridComponent>(surface);
            var tiles = Server.ResolveDependency<ITileDefinitionManager>();
            var wells = new HashSet<Vector2i>();
            var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out _, out var meta, out var xform))
            {
                if (xform.MapUid == surface && meta.EntityPrototype?.ID == "CFStoneWellBroken")
                    wells.Add(maps.CoordinatesToTile(surface, grid, xform.Coordinates));
            }

            Assert.That(wells, Is.Not.Empty, "The village has its well.");

            var seen = new HashSet<Vector2i> { Vector2i.Zero };
            var open = new Queue<Vector2i>();
            open.Enqueue(Vector2i.Zero);
            var reached = false;
            while (open.TryDequeue(out var tile))
            {
                if (wells.Any(w => System.Math.Abs(w.X - tile.X) + System.Math.Abs(w.Y - tile.Y) <= 1))
                {
                    reached = true;
                    break;
                }

                foreach (var step in new[] { new Vector2i(1, 0), new Vector2i(-1, 0), new Vector2i(0, 1), new Vector2i(0, -1) })
                {
                    var next = tile + step;
                    if (seen.Count > 40000 || !seen.Add(next))
                        continue;

                    if (tiles[maps.GetTileRef(surface, grid, next).Tile.TypeId].ID == "CFFloorCobblestone")
                        open.Enqueue(next);
                }
            }

            Assert.That(reached, Is.True, "Road and street lead from the landing point to the village's well.");
        });

        await Server.WaitPost(() => SEntMan.DeleteEntity(planet.Map));
    }

    /// <summary>
    /// The ground stages end at the forest, and the way down is a cave's mouth there: from the village's entrance a
    /// party walks through the forest into the mouth, every tile of the walk is inside the world's bounds, and no dragon
    /// waits on the ground.
    /// </summary>
    [Test]
    public async Task TheVillageAndForestCanBeWalkedToTheCaveMouth([Values(3, 41)] int seed)
    {
        var (planet, world) = await Voyage(seed);
        var surface = world.Comp.SurfaceMap!.Value;

        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var grid = SEntMan.GetComponent<MapGridComponent>(surface);
            var start = maps.CoordinatesToTile(surface, grid, planet.Entrance);
            Assert.That(world.Comp.Descents, Has.Count.EqualTo(1), "There is a way down.");
            var descent = world.Comp.Descents[0];
            Assert.That(descent.OnGround, "The mouth stands on the forest's walkable floor, reached from its entrance.");
            var mouth = descent.Entry.Arrival;
            var reached = Walk(surface, grid, start, 450);
            Assert.That(CFAround(reached, mouth), "The cave's mouth, in the forest, can be walked to.");
            Assert.That((mouth - start).Length, Is.GreaterThan(60), "The forest lies a way beyond the village.");

            // The mouth is a knoll of earth: the cave's wall round it.
            var wall = SEntMan.GetComponent<CFPlanetBelowComponent>(planet.Map).CaveWall.Id;
            var walls = 0;
            foreach (var tile in descent.Hall!.Walls)
            {
                var anchored = maps.GetAnchoredEntities(surface, grid, tile);
                while (anchored.MoveNext(out var uid))
                {
                    if (SEntMan.GetComponent<MetaDataComponent>(uid.Value).EntityPrototype?.ID == wall)
                        walls++;
                }
            }

            Assert.That(walls, Is.EqualTo(descent.Hall.Walls.Count), "The way down is a cave's mouth.");

            var bounds = world.Comp.Bounds!.Value;
            Assert.That(reached.All(t => bounds.Contains(t)), "Every tile of the walk is inside the world's bounds.");

            var dragons = 0;
            var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out _, out var meta, out var xform))
            {
                if (xform.MapUid == surface && meta.EntityPrototype?.ID == "CFEncounterSpawnerDragonLair")
                    dragons++;
            }

            Assert.That(dragons, Is.Zero, "No dragon on the ground: the lair is the deepest level.");
        });

        await Server.WaitPost(() => SEntMan.DeleteEntity(planet.Map));
    }

    /// <summary>The village's upper storeys stand on the world's level grids, and nothing breaks for the empty deep maps.</summary>
    [Test]
    public async Task TheVillageStoreysStandOnTheLevelGrids()
    {
        var (planet, world) = await Voyage(3);

        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            Assert.That(world.Comp.DeepMaps, Has.Count.EqualTo(3), "Three earth levels lie below.");
            var surface = world.Comp.SurfaceMap!.Value;
            var wells = new List<Vector2i>();
            var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out _, out var meta, out var xform))
            {
                if (xform.MapUid == surface && meta.EntityPrototype?.ID == "CFStoneWellBroken")
                    wells.Add(maps.CoordinatesToTile(surface, SEntMan.GetComponent<MapGridComponent>(surface), xform.Coordinates));
            }

            Assert.That(wells, Is.Not.Empty, "The village has its well.");

            // The first level up is the world's own map in its network; the village's storeys are grids on it, beside
            // the hills' grid. Hills are kept off the village, so a tile near the well is a storey or a roof.
            Assert.That(SEntMan.System<Content.Server.CF.ZLevels.Core.CFZLevelsSystem>()
                .TryGetMapAtDepth(world.Comp.Network!.Value, world.Comp.SurfaceDepth + 1, out var up), "A level lies above the ground.");
            var near = 0;
            var grids = SEntMan.AllEntityQueryEnumerator<MapGridComponent, TransformComponent>();
            while (grids.MoveNext(out var uid, out var grid, out var xform))
            {
                if (xform.MapUid != up || world.Comp.Cells.Values.Contains(uid))
                    continue;

                foreach (var tile in maps.GetAllTiles(uid, grid))
                {
                    if (!tile.Tile.IsEmpty && wells.Any(w => (w - tile.GridIndices).Length < 30))
                        near++;
                }
            }

            Assert.That(near, Is.GreaterThan(0), "A storey or a roof stands on a level grid in the village.");
        });

        await Server.WaitPost(() => SEntMan.DeleteEntity(planet.Map));
    }

    /// <summary>
    /// A world thrown away while a descent is dug under it leaves nothing behind: the descent gives up, touches nothing
    /// of the gone world, and deletes every floor it built.
    /// </summary>
    [Test]
    public async Task AWorldDeletedWhileADescentIsDugLeavesNothing()
    {
        var (planet, world) = await Voyage(3);

        System.Threading.Tasks.Task<CFDescentResult> job = default!;
        var deep = new List<EntityUid>();
        var before = new HashSet<EntityUid>();
        await Server.WaitPost(() =>
        {
            deep = new List<EntityUid>(world.Comp.DeepMaps);
            before = DeepGrids(deep);
            var floors = new List<CFDescentFloor>
            {
                new(SProtoMan.Index(NoiseCave), 2),
                new(SProtoMan.Index(Crypt), 2),
            };

            // Far off the dungeon, so the cave is dug over ticks under nothing. It is still being dug when the world goes.
            job = Planets.BuildDescent(world, new Vector2i(9, 9), 5, floors, new Vector2i(400, 400), CFDescentHall.CaveMouth);
            Assert.That(job.IsCompleted, Is.False, "The cave is dug over ticks.");
            SEntMan.DeleteEntity(planet.Map);
        });

        for (var i = 0; i < 4000 && !job.IsCompleted; i++)
            await Pair.RunTicksSync(5);

        Assert.That(job.IsCompleted, "The descent ends.");
        Assert.That(job.IsFaulted, Is.False, "It ends without an error.");
        Assert.That(await job, Is.Null, "There is no descent under a world thrown away.");

        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            var left = DeepGrids(deep);
            left.ExceptWith(before);
            Assert.That(left.Select(g => $"{SEntMan.ToPrettyString(g)} at {SEntMan.GetComponent<TransformComponent>(g).LocalPosition}"),
                Is.Empty, "No floor of the descent, nor an island split off one, is left on the levels below.");
        });

        await Server.WaitPost(() =>
        {
            if (planet.Network is { } network && !SEntMan.Deleted(network))
                SEntMan.DeleteEntity(network);

            foreach (var map in deep)
            {
                if (!SEntMan.Deleted(map))
                    SEntMan.DeleteEntity(map);
            }
        });
    }

    /// <summary>
    /// A cave planned over what is already dug on its level, a cellar laid right under where it is wanted, is moved on
    /// past it along the ground's axis before anything is set out in it, and built there: no tile of it comes within 2
    /// tiles of the cellar's.
    /// </summary>
    [Test]
    public async Task ACaveWantedOverACellarIsMovedPastIt()
    {
        var (planet, world) = await Voyage(3);

        var middle = new Vector2i(400, 400);
        var cellar = new HashSet<Vector2i>();
        for (var x = -3; x <= 3; x++)
        {
            for (var y = -3; y <= 3; y++)
            {
                cellar.Add(middle + new Vector2i(x, y));
            }
        }

        var walkable = new HashSet<Vector2i>();
        for (var x = -60; x <= 60; x++)
        {
            for (var y = -60; y <= 60; y++)
            {
                walkable.Add(middle + new Vector2i(x, y));
            }
        }

        System.Threading.Tasks.Task<CFDescentResult> job = default!;
        await Server.WaitPost(() =>
        {
            var floors = new List<CFDescentFloor> { new(SProtoMan.Index(Cave), 2) };
            var ground = new CFDescentGround(walkable, middle + new Vector2i(-50, 0), middle)
            {
                Dug = cellar,
                Axis = new Vector2i(1, 0),
            };
            job = Planets.BuildDescent(world, new Vector2i(9, 9), 5, floors, middle, CFDescentHall.CaveMouth, null, ground);
        });

        for (var i = 0; i < 4000 && !job.IsCompleted; i++)
            await Pair.RunTicksSync(5);

        Assert.That(job.IsCompleted, "The descent ends.");
        var result = await job;
        Assert.That(result, Is.Not.Null, "The cave is built.");

        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var built = world.Comp.Descents[^1];
            var cave = built.Floors[0];
            var tiles = maps.GetAllTiles(cave, SEntMan.GetComponent<MapGridComponent>(cave)).Select(t => t.GridIndices).ToList();
            Assert.That(tiles, Is.Not.Empty);
            var close = tiles.Where(t => cellar.Any(c => System.Math.Abs(c.X - t.X) <= 2 && System.Math.Abs(c.Y - t.Y) <= 2)).ToList();
            Assert.That(close, Is.Empty, $"No tile of the cave comes within 2 tiles of the cellar; {close.Count} do.");
            Assert.That(tiles.Average(t => t.X), Is.GreaterThan(cellar.Max(c => c.X)),
                "It was moved on past the cellar along the ground's axis, where it was wanted over it.");
        });

        await Server.WaitPost(() =>
        {
            var deep = new List<EntityUid>(world.Comp.DeepMaps);
            SEntMan.DeleteEntity(planet.Map);
            if (planet.Network is { } network && !SEntMan.Deleted(network))
                SEntMan.DeleteEntity(network);

            foreach (var map in deep)
            {
                if (!SEntMan.Deleted(map))
                    SEntMan.DeleteEntity(map);
            }
        });
    }

    /// <summary>Every grid standing on one of <paramref name="levels"/>, not counting the levels' own earth.</summary>
    private HashSet<EntityUid> DeepGrids(List<EntityUid> levels)
    {
        var found = new HashSet<EntityUid>();
        var grids = SEntMan.AllEntityQueryEnumerator<MapGridComponent, TransformComponent>();
        while (grids.MoveNext(out var grid, out _, out var xform))
        {
            if (xform.MapUid is { } map && levels.Contains(map) && grid != map && !SEntMan.IsQueuedForDeletion(grid))
                found.Add(grid);
        }

        return found;
    }

    private CFPlanetBelowSystem Planets => SEntMan.System<CFPlanetBelowSystem>();

    /// <summary>Builds Dragon's Descent's voyage world and waits until every region queued is built.</summary>
    private async Task<(CFPlanet Planet, Entity<CFPlanetBelowComponent> World)> Voyage(int seed)
    {
        System.Threading.Tasks.Task<CFPlanet?> job = default!;
        await Server.WaitPost(() =>
        {
            var adventure = SProtoMan.Index(Descent);
            job = Planets.BuildVoyage(adventure, SProtoMan.Index(adventure.Planet!.Value), 4, seed);
        });

        for (var i = 0; i < 2000 && !job.IsCompleted; i++)
            await Pair.RunTicksSync(5);

        var built = await job;
        Assert.That(built, Is.Not.Null, "Dragon's Descent built its world.");
        var planet = built!.Value;
        Entity<CFPlanetBelowComponent> world = default;
        await Server.WaitPost(() => world = (planet.Map, SEntMan.GetComponent<CFPlanetBelowComponent>(planet.Map)));

        for (var i = 0; i < 6000; i++)
        {
            var busy = false;
            await Server.WaitPost(() => busy = Planets.Busy(world.Comp));
            if (!busy)
                break;

            await Pair.RunTicksSync(5);
        }

        return (planet, world);
    }

    /// <summary>
    /// The village's way on to the next stage starts at a street mouth facing on along the axis, as the way in does,
    /// and not at whatever floor lies furthest on.
    /// </summary>
    [Test]
    public async Task TheWayOnLeavesDownAStreet([Range(1, 6)] int seed)
    {
        Task<CFSiteLayout?> job = default!;
        EntityUid map = default;
        await Server.WaitPost(() =>
        {
            var planet = SProtoMan.Index(Meadow);
            map = SEntMan.System<SharedMapSystem>().CreateMap(out _);
            SEntMan.System<CFOutdoorsSystem>().ApplySkyWorld(map);
            SEntMan.System<BiomeSystem>().EnsurePlanet(map, SProtoMan.Index(planet.Biome), seed, mapLight: planet.Light);
            job = SEntMan.System<CFAdventureSiteSystem>().GenerateOn(SProtoMan.Index(Mega),
                (map, SEntMan.GetComponent<MapGridComponent>(map)), new Vector2i(80, 0), Vector2i.Zero, 3, 4, seed);
        });
        for (var i = 0; i < 2000 && !job.IsCompleted; i++)
        {
            await Pair.RunTicksSync(5);
        }

        Assert.That(job.IsCompleted, "The mega dungeon finished building.");
        var layout = await job;
        Assert.That(layout, Is.Not.Null, "The mega dungeon built.");

        await Server.WaitAssertion(() =>
        {
            Assert.That(layout!.Value.Exit, Is.Not.Null, "The village has a way on.");
            Assert.That(layout.Value.Gates, Is.Not.Null.And.Not.Empty, "The village has street mouths.");
            Assert.That(layout.Value.Gates!, Does.Contain((layout.Value.Exit!.Value, new Vector2i(1, 0))),
                "The way on starts at a street mouth facing along the axis.");
        });

        await Server.WaitPost(() =>
        {
            SEntMan.System<CFAdventureSiteSystem>().DeleteLevels(layout!.Value.LevelMaps);
            SEntMan.DeleteEntity(map);
        });
    }

    /// <summary>
    /// Every area the mega dungeon builds, stages and links, from any side the party comes, lies inside the ground
    /// laid for it (<see cref="CFMegaGenerator.Footprint"/>).
    /// </summary>
    [Test]
    public async Task EveryAreaLiesInTheFootprint([Range(1, 3)] int seed, [Values(0, 1, 2, 3)] int side)
    {
        var from = new[] { new Vector2i(-100, 0), new Vector2i(100, 0), new Vector2i(0, -100), new Vector2i(0, 100) }[side];
        var position = new Vector2i(80, 40);
        Task<CFSiteLayout?> job = default!;
        EntityUid map = default;
        await Server.WaitPost(() =>
        {
            var planet = SProtoMan.Index(Meadow);
            map = SEntMan.System<SharedMapSystem>().CreateMap(out _);
            SEntMan.System<CFOutdoorsSystem>().ApplySkyWorld(map);
            SEntMan.System<BiomeSystem>().EnsurePlanet(map, SProtoMan.Index(planet.Biome), seed, mapLight: planet.Light);
            job = SEntMan.System<CFAdventureSiteSystem>().GenerateOn(SProtoMan.Index(Mega),
                (map, SEntMan.GetComponent<MapGridComponent>(map)), position, position + from, 3, 4, seed);
        });
        for (var i = 0; i < 2000 && !job.IsCompleted; i++)
        {
            await Pair.RunTicksSync(5);
        }

        var layout = await job;
        Assert.That(layout, Is.Not.Null, "The mega dungeon built.");

        await Server.WaitAssertion(() =>
        {
            var mega = (CFMegaGenerator) SProtoMan.Index(Mega).Generator;
            var footprint = mega.Footprint(position, CFAdventureSiteSystem.Cardinal(-from));
            Assert.That(layout!.Value.Areas, Is.Not.Null.And.Not.Empty);
            foreach (var area in layout.Value.Areas!)
            {
                Assert.That(footprint.Contains(area.BottomLeft) && footprint.Contains(area.TopRight - Vector2i.One),
                    $"Area {area} lies inside the footprint {footprint}.");
            }
        });

        await Server.WaitPost(() =>
        {
            SEntMan.System<CFAdventureSiteSystem>().DeleteLevels(layout!.Value.LevelMaps);
            SEntMan.DeleteEntity(map);
        });
    }

    private static bool CFAround(HashSet<Vector2i> reached, Vector2i tile)
    {
        for (var x = -1; x <= 1; x++)
        {
            for (var y = -1; y <= 1; y++)
            {
                if (reached.Contains(tile + new Vector2i(x, y)))
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Every tile reachable on foot from <paramref name="start"/>: floor with nothing hard anchored on it, a door counting
    /// as open, out to <paramref name="radius"/> tiles.
    /// </summary>
    private HashSet<Vector2i> Walk(EntityUid map, MapGridComponent grid, Vector2i start, int radius)
    {
        return new HashSet<Vector2i>(Steps(map, grid, start, radius).Keys);
    }

    /// <summary>As <see cref="Walk"/>, with how many steps each tile is from the start.</summary>
    private Dictionary<Vector2i, int> Steps(EntityUid map, MapGridComponent grid, Vector2i start, int radius)
    {
        var maps = SEntMan.System<SharedMapSystem>();
        bool Open(Vector2i tile)
        {
            if (maps.GetTileRef(map, grid, tile).Tile.IsEmpty)
                return false;

            var anchored = maps.GetAnchoredEntities(map, grid, tile);
            while (anchored.MoveNext(out var uid))
            {
                if (SEntMan.HasComponent<DoorComponent>(uid.Value))
                    continue;

                if (SEntMan.TryGetComponent(uid.Value, out PhysicsComponent body) && body.CanCollide && body.Hard)
                    return false;
            }

            return true;
        }

        var seen = new Dictionary<Vector2i, int> { [start] = 0 };
        var open = new Queue<Vector2i>();
        open.Enqueue(start);
        var steps = new[] { new Vector2i(1, 0), new Vector2i(-1, 0), new Vector2i(0, 1), new Vector2i(0, -1) };
        while (open.TryDequeue(out var tile))
        {
            foreach (var step in steps)
            {
                var next = tile + step;
                if ((next - start).Length > radius || seen.ContainsKey(next) || !Open(next))
                    continue;

                seen[next] = seen[tile] + 1;
                open.Enqueue(next);
            }
        }

        return seen;
    }
}
