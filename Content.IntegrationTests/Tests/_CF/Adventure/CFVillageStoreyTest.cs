using Content.Server.CF.Airship;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Adventure;
using Content.Server.CF.Outdoors;
using Content.Server.Parallax;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Adventure.Generation;
using Content.Shared.CF.Combat;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Gravity;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Maps;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Physics;
using Content.Shared.Wall;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Physics;
using Robust.Shared.Prototypes;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.CF.Adventure;

/// <summary>
/// A village on a planet with buildings of two or three storeys: its upper floors and roofs are maps of their own,
/// linked to the planet as z-levels, with monsters upstairs, and all of it goes when the airship goes home.
/// </summary>
[TestFixture]
[TestOf(typeof(CFAdventureSiteSystem))]
public sealed class CFVillageStoreyTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    // A mega dungeon whose second stage is a dungeon too small to use, so it fails after its village is built.
    [TestPrototypes]
    private const string Prototypes = @"
- type: adventureSite
  id: CFTestTooSmallDungeon
  generator: !type:CFRoomsGenerator
    size: 3
    minRoom: 3
    maxRoom: 3
    rooms: [ Storeroom ]
  wall: CFWallStonebrick
  encounters: [ Low ]
  creatures: [ Vermin ]

- type: adventureSite
  id: CFTestVillageThenTooSmall
  generator: !type:CFMegaGenerator
    stages:
    - site: Houses
      reach: 29
      encounters: [ Low, Moderate ]
    - site: CFTestTooSmallDungeon
      link: Corridor
      gap: 6
      reach: 10
  wall: CFWallStone
  encounters: [ Low ]
  creatures: [ Vermin ]

# A village whose houses never rise: its only upper level is their pitched roofs, with no room on it.
- type: adventureSite
  id: CFTestFlatVillage
  generator: !type:CFHousesGenerator
    buildings:
    - name: House
      minWidth: 7
      maxWidth: 10
      minDepth: 9
      maxDepth: 11
      rooms: [ LivingRoom, Bedroom ]
    materials:
    - name: Wood
      wall: CFWallWooden
      window: CFWindowWooden
      brokenWindow: CFWindowWoodenBroken
      doors: [ CFWoodenDoor ]
      floors: [ CFFloorOakWoodPlanks ]
      roof: CFRoofWooden
      stairs: CFZLevelStairsWooden
      roofTile: CFRoofRed
      roofRamp: CFZLevelStairsRoofRed
      roofRampCorner: CFZLevelStairsRoofRedCorner
      roofRampInnerCorner: CFZLevelStairsRoofRedCornerInner
    upperRooms: [ UpperBedroom ]
    upperEncounters: 2
    well: CFStoneWellBroken
  wall: CFWallWooden
  encounters: [ Low, Low, Moderate ]
  creatures: [ Villagers ]

# A tavern with its cellar and a temple with its crypt, nothing upstairs, and two of its three encounters below.
- type: adventureSite
  id: CFTestCellarVillage
  generator: !type:CFHousesGenerator
    buildings:
    - name: Tavern
      min: 1
      max: 1
      minWidth: 11
      maxWidth: 13
      minDepth: 10
      maxDepth: 12
      rooms: [ TavernHall, Kitchen ]
      basementChance: 1
      basement: Cellar
    - name: Temple
      min: 1
      max: 1
      minWidth: 9
      maxWidth: 11
      minDepth: 12
      maxDepth: 14
      rooms: [ Nave ]
      basementChance: 1
      basement: Crypt
    - name: House
      minWidth: 7
      maxWidth: 9
      minDepth: 9
      maxDepth: 10
      rooms: [ LivingRoom, Bedroom ]
    materials:
    - name: Stone
      wall: CFWallStonebrickOld
      doors: [ CFWoodenDoor ]
      floors: [ CFFloorStonebricks ]
      roof: CFRoofStone
      stairs: CFZLevelStairsStone
      ladder: CFWoodenLadder
    basementMaterial:
      name: Cellar
      wall: CFWallStonebrickOld
      floors: [ CFFloorStonebricks ]
      stairs: CFZLevelStairsStone
      ladder: CFWoodenLadder
    basementEncounters: 2
    well: CFStoneWellBroken
  wall: CFWallWooden
  encounters: [ Low, Low, Low ]
  creatures: [ Villagers ]

# Upstairs and below compete for two encounters, as the real village's would with fewer: one stays on the ground, the
# other goes below, not up.
- type: adventureSite
  id: CFTestCrowdedCellarVillage
  generator: !type:CFHousesGenerator
    buildings:
    - name: Tavern
      min: 1
      max: 1
      minWidth: 11
      maxWidth: 13
      minDepth: 10
      maxDepth: 12
      rooms: [ TavernHall, Kitchen ]
      basementChance: 1
      basement: Cellar
    - name: House
      min: 2
      minWidth: 7
      maxWidth: 9
      minDepth: 9
      maxDepth: 10
      rooms: [ LivingRoom, Bedroom ]
      storeys: [ 0, 1 ]
    materials:
    - name: Stone
      wall: CFWallStonebrickOld
      doors: [ CFWoodenDoor ]
      floors: [ CFFloorStonebricks ]
      roof: CFRoofStone
      stairs: CFZLevelStairsStone
      ladder: CFWoodenLadder
    basementMaterial:
      name: Cellar
      wall: CFWallStonebrickOld
      floors: [ CFFloorStonebricks ]
      stairs: CFZLevelStairsStone
      ladder: CFWoodenLadder
    basementEncounters: 1
    upperRooms: [ UpperBedroom ]
    upperEncounters: 2
    well: CFStoneWellBroken
  wall: CFWallWooden
  encounters: [ Low, Moderate ]
  creatures: [ Villagers ]

- type: entity
  parent: MobHuman
  id: CFBasementTestFaller
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 500
    currentHp: 500
    printedReflex: -60
  - type: CFAbilityScore
";

    private static readonly ProtoId<CFPlanetSitePrototype> Meadow = "Meadow";
    private static readonly ProtoId<CFAdventureSitePrototype> Houses = "Houses";
    private static readonly ProtoId<CFAdventureSitePrototype> Mega = "MegaDungeon";
    private static readonly ProtoId<CFAdventureSitePrototype> SkyRuinVillage = "SkyRuinVillage";
    private static readonly ProtoId<CFAdventureSitePrototype> VillageThenTooSmall = "CFTestVillageThenTooSmall";
    private static readonly ProtoId<CFAdventureSitePrototype> FlatVillage = "CFTestFlatVillage";
    private static readonly ProtoId<CFAdventureSitePrototype> CellarVillage = "CFTestCellarVillage";
    private static readonly ProtoId<CFAdventureSitePrototype> CrowdedCellarVillage = "CFTestCrowdedCellarVillage";
    private static readonly EntProtoId BasementStairs = "CFZLevelStairsStone";
    private static readonly ProtoId<BiomeTemplatePrototype> BasementEarth = "CFBasementEarthFill";
    private static readonly ResPath Ship = new("/Maps/_CF/Airships/CFTestAirship.yml");

    /// <summary>
    /// Found while writing the test: this village raises buildings to three levels above the ground (a third storey's
    /// roof at depth 3), bridges two of them and hangs three balconies.
    /// </summary>
    private const int VillageSeed = 1;

    /// <summary>Found while writing the test: the mega dungeon's village stage (its seed is this plus 1009) raises buildings two levels and bridges them.</summary>
    private const int MegaSeed = 3;

    /// <summary>Found while writing the test: the real village on this seed digs a tunnel between two cellars.</summary>
    private const int TunnelSeed = 1;

    /// <summary>
    /// The villages checked for crates and cores in a stair's ring. Before the fix, seeds 2, 3 and 7 put a crate in a
    /// ring, on the ground and on upper levels.
    /// </summary>
    private static readonly int[] RingSeeds = { 1, 2, 3, 4, 5, 6, 7, 8 };

    private static readonly HashSet<string> RoofTiles = new() { "CFRoofRed", "CFRoofGreen", "CFRoofBlue" };

    /// <summary>The real village rolls up to four storeys: a fourth weight of 0.1 on every building that rises.</summary>
    [Test]
    public async Task TheRealVillageHasAFourthStoreyWeight()
    {
        await Server.WaitAssertion(() =>
        {
            var site = SProtoMan.Index(Houses);
            var gen = (CFHousesGenerator) site.Generator;
            var rising = gen.Buildings.Where(b => b.Storeys.Count > 0).ToList();
            Assert.That(rising, Is.Not.Empty, "Some building of the village rises.");
            foreach (var building in rising)
            {
                Assert.That(building.Storeys, Has.Count.EqualTo(4), $"{building.Name} rolls up to four storeys.");
                Assert.That(building.Storeys[3], Is.EqualTo(0.1f).Within(0.0001f), $"{building.Name}'s fourth weight.");
            }
        });
    }

    [Test]
    public async Task AVillageLinksItsUpperLevels()
    {
        var planet = await BuildVillage();

        await Server.WaitAssertion(() =>
        {
            Assert.That(planet.Network, Is.Not.Null, "A raised village links its levels.");
            var levels = SEntMan.GetComponent<CFZMapNetworkComponent>(planet.Network!.Value).ZLevels;
            Assert.That(levels[0], Is.EqualTo(planet.Map), "The planet is the ground level.");
            Assert.That(levels.Keys.Where(d => d > 0), Is.Not.Empty, "It has levels above the ground.");
            Assert.That(levels.Keys, Has.All.GreaterThanOrEqualTo(-1), "Nothing lies more than one level below a village.");

            foreach (var (depth, map) in levels)
            {
                if (depth == 0)
                    continue;

                var grids = GridsOn(map);
                Assert.That(grids, Has.Count.EqualTo(1), $"Level {depth} holds one grid.");
                // A storey must not be a map-grid, or an airship flies through it. Under the ground the map is the
                // grid of the earth round the basements (a biome, which stock only loads on a map-grid), and no ship
                // may go down into it (NoShipSinksIntoTheEarth).
                if (depth > 0)
                    Assert.That(SEntMan.HasComponent<MapGridComponent>(map), Is.False, $"Level {depth} is a map holding a grid, not a map-grid.");
                else
                    Assert.That(SEntMan.TryGetComponent(map, out BiomeComponent earth) && earth.Template == BasementEarth,
                        $"Level {depth} is dug out of the basement earth.");
                Assert.That(SEntMan.HasComponent<CFAnchoredGridComponent>(grids[0]), $"Level {depth}'s grid is anchored.");
                var gravity = SEntMan.GetComponent<GravityComponent>(grids[0]);
                Assert.That(gravity.Inherent && gravity.Enabled, $"Level {depth}'s grid has inherent gravity.");
            }

            var top = levels[levels.Keys.Max()];
            var topGrid = GridsOn(top)[0];
            Assert.That(TileNames(topGrid).Any(RoofTiles.Contains), "The top level is a roof.");
            Assert.That(Ramps(top), Is.Not.Empty, "The roof has ramps.");
        });
    }

    /// <summary>Every upper level keeps the planet's day, or it would stay bright upstairs while the street is dark.</summary>
    [Test]
    public async Task UpperLevelsFollowThePlanetsDay()
    {
        var planet = await BuildVillage();

        await Server.WaitAssertion(() =>
        {
            var groundCycle = SEntMan.GetComponent<LightCycleComponent>(planet.Map);
            var groundShadow = SEntMan.GetComponent<SunShadowCycleComponent>(planet.Map);
            var levels = SEntMan.GetComponent<CFZMapNetworkComponent>(planet.Network!.Value).ZLevels;
            foreach (var (depth, map) in levels)
            {
                // A basement is underground, where no day reaches.
                if (depth <= 0)
                    continue;

                Assert.That(SEntMan.TryGetComponent(map, out LightCycleComponent cycle), $"Level {depth} has a light cycle.");
                Assert.That(cycle!.Duration, Is.EqualTo(groundCycle.Duration), $"Level {depth}'s day is as long.");
                Assert.That(cycle.Offset, Is.EqualTo(groundCycle.Offset), $"Level {depth}'s day is at the same time.");
                Assert.That(SEntMan.TryGetComponent(map, out SunShadowCycleComponent shadow), $"Level {depth} has a sun shadow cycle.");
                Assert.That(shadow!.Duration, Is.EqualTo(groundShadow.Duration));
                Assert.That(shadow.Offset, Is.EqualTo(groundShadow.Offset));
            }
        });
    }

    /// <summary>
    /// An upper floor roofs the ground under it, so a raised house's ground floor is dark and dry, and a pitched roof
    /// roofs the storey under it. Open ground stays open.
    /// </summary>
    [Test]
    public async Task UpperFloorsRoofTheLevelsBelow()
    {
        var planet = await BuildVillage();

        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var roofs = SEntMan.System<SharedRoofSystem>();
            var levels = SEntMan.GetComponent<CFZMapNetworkComponent>(planet.Network!.Value).ZLevels;
            var ground = SEntMan.GetComponent<MapGridComponent>(planet.Map);
            var groundRoof = SEntMan.GetComponent<RoofComponent>(planet.Map);

            var first = GridsOn(levels[1])[0];
            var firstComp = SEntMan.GetComponent<MapGridComponent>(first);
            var open = new List<Vector2i>();
            foreach (var tile in maps.GetAllTiles(first, firstComp))
            {
                if (!roofs.IsRooved((planet.Map, ground, groundRoof), tile.GridIndices))
                    open.Add(tile.GridIndices);
            }

            Assert.That(open, Is.Empty, $"The ground under the first storey is roofed: {string.Join(", ", open.Take(5))}");
            Assert.That(roofs.IsRooved((planet.Map, ground, groundRoof), Vector2i.Zero), Is.False,
                "The landing pad, out in the open, is not.");

            var topDepth = levels.Keys.Max();
            var top = GridsOn(levels[topDepth])[0];
            var below = GridsOn(levels[topDepth - 1])[0];
            var belowComp = SEntMan.GetComponent<MapGridComponent>(below);
            var belowRoof = SEntMan.GetComponent<RoofComponent>(below);
            var tiles = Server.ResolveDependency<ITileDefinitionManager>();
            var under = new List<Vector2i>();
            var roofTiles = 0;
            foreach (var tile in maps.GetAllTiles(top, SEntMan.GetComponent<MapGridComponent>(top)))
            {
                if (!RoofTiles.Contains(tiles[tile.Tile.TypeId].ID))
                    continue;

                roofTiles++;
                if (!roofs.IsRooved((below, belowComp, belowRoof), tile.GridIndices))
                    under.Add(tile.GridIndices);
            }

            Assert.That(roofTiles, Is.GreaterThan(0), "The top level has a pitched roof.");
            Assert.That(under, Is.Empty, $"The storey under the pitched roof is roofed: {string.Join(", ", under.Take(5))}");
        });
    }

    /// <summary>
    /// A village whose houses all keep one storey still gets their pitched roofs, on a level of roofs alone. It has no
    /// room, so every monster waits on the ground, and the ground under each roof is roofed.
    /// </summary>
    [Test]
    public async Task OneStoreyHousesGetAPitchedRoofLevel()
    {
        var planet = await BuildVillage(site: FlatVillage);
        await Pair.RunTicksSync(60);

        await Server.WaitAssertion(() =>
        {
            var levels = SEntMan.GetComponent<CFZMapNetworkComponent>(planet.Network!.Value).ZLevels;
            Assert.That(levels.Keys.OrderBy(d => d), Is.EqualTo(new[] { 0, 1 }), "The ground and a level of roofs.");

            var roofLevel = levels[1];
            var grid = GridsOn(roofLevel)[0];
            var names = TileNames(grid).ToList();
            Assert.That(names, Is.Not.Empty, "The roof level has floor.");
            Assert.That(names, Is.All.Matches<string>(RoofTiles.Contains), "It is all roof.");
            Assert.That(Ramps(roofLevel), Is.Not.Empty, "The roofs have ramps.");

            Assert.That(Monsters(roofLevel, null), Is.Empty, "Nothing waits on the roofs.");
            Assert.That(Monsters(planet.Map, null), Is.Not.Empty, "The monsters wait on the ground.");

            var maps = SEntMan.System<SharedMapSystem>();
            var roofs = SEntMan.System<SharedRoofSystem>();
            var ground = SEntMan.GetComponent<MapGridComponent>(planet.Map);
            var groundRoof = SEntMan.GetComponent<RoofComponent>(planet.Map);
            var open = new List<Vector2i>();
            foreach (var tile in maps.GetAllTiles(grid, SEntMan.GetComponent<MapGridComponent>(grid)))
            {
                if (!roofs.IsRooved((planet.Map, ground, groundRoof), tile.GridIndices))
                    open.Add(tile.GridIndices);
            }

            Assert.That(open, Is.Empty, $"The ground under each roof is roofed: {string.Join(", ", open.Take(5))}");
        });
    }

    /// <summary>
    /// A cellar is a level of its own below the planet, roofed all over so no daylight gets in. Its stair's hole is an
    /// empty tile of the planet's ground, and a creature that walks onto it falls into the cellar.
    /// </summary>
    [Test]
    public async Task ABasementIsBelowThePlanet()
    {
        var planet = await BuildVillage(site: CellarVillage, mustRaise: false);
        EntityUid basement = default;
        EntityUid hero = default;
        Vector2i hole = default;
        Vector2i climb = default;

        await Server.WaitPost(() =>
        {
            Assert.That(planet.Network, Is.Not.Null, "A village with a cellar links its levels.");
            var levels = SEntMan.GetComponent<CFZMapNetworkComponent>(planet.Network!.Value).ZLevels;
            Assert.That(levels.ContainsKey(-1), "There is a level below the planet.");
            basement = levels[-1];

            var maps = SEntMan.System<SharedMapSystem>();
            var roofs = SEntMan.System<SharedRoofSystem>();
            var grids = GridsOn(basement);
            Assert.That(grids, Has.Count.EqualTo(1), "The basement level holds one grid.");
            var grid = grids[0];
            var gridComp = SEntMan.GetComponent<MapGridComponent>(grid);
            var roof = SEntMan.GetComponent<RoofComponent>(grid);
            var ground = SEntMan.GetComponent<MapGridComponent>(planet.Map);

            var stairs = Stairs(basement, BasementStairs);
            Assert.That(stairs, Is.Not.Empty, "A stair climbs out of the basement.");
            var holes = stairs.Select(s => maps.CoordinatesToTile(grid, gridComp, SEntMan.GetComponent<TransformComponent>(s).Coordinates)).ToList();

            // A stair's opening above runs two tiles, its own and the one before its foot: daylight comes down both.
            var opening = new HashSet<Vector2i>();
            for (var i = 0; i < stairs.Count; i++)
            {
                var turned = SEntMan.GetComponent<TransformComponent>(stairs[i]).LocalRotation;
                var way = CFSiteTiles.Cardinal.First(c =>
                    (turned.Reduced() - CFHouseShaper.Turn(-c).Reduced()).Reduced().EqualsApprox(Angle.Zero, 0.01)
                    || turned.EqualsApprox(CFHouseShaper.Turn(-c), 0.01));
                opening.UnionWith(CFHouseShaper.StairOpening(holes[i], way));
            }

            var open = new List<Vector2i>();
            foreach (var tile in maps.GetAllTiles(grid, gridComp))
            {
                if (!opening.Contains(tile.GridIndices) && !roofs.IsRooved((grid, gridComp, roof), tile.GridIndices))
                    open.Add(tile.GridIndices);
            }

            Assert.That(open, Is.Empty, $"The basement is roofed all over: {string.Join(", ", open.Take(5))}");

            hole = holes[0];
            Assert.That(maps.GetTileRef(planet.Map, ground, hole).Tile.IsEmpty, $"The ground over the stair at {hole} is open.");

            // The way the stair climbs, from how it is turned: its top is on the ground, beside the hole.
            var rotation = SEntMan.GetComponent<TransformComponent>(stairs[0]).LocalRotation;
            climb = CFSiteTiles.Cardinal.First(c =>
                rotation.EqualsApprox(CFHouseShaper.Turn(-c), 0.01) ||
                (rotation.Reduced() - CFHouseShaper.Turn(-c).Reduced()).Reduced().EqualsApprox(Angle.Zero, 0.01));

            // On the arrival, at the top of the stair, as a creature that came up it would stand.
            hero = SEntMan.SpawnAtPosition("CFBasementTestFaller", maps.GridTileToLocal(planet.Map, ground, hole + climb));
        });

        await Pair.RunTicksSync(15);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(hero).MapUid, Is.EqualTo(planet.Map), "It stands on the ground.");
        });

        // Onto the hole and down the stair, a bit at a time, as a walker would.
        for (var along = 0.45f; along >= -0.45f; along -= 0.15f)
        {
            var at = along;
            await Server.WaitPost(() => StepTo(planet, hero, hole, climb, at));
            await Pair.RunTicksSync(5);
        }

        await Server.WaitPost(() => StepTo(planet, hero, hole - climb, climb, 0f));
        await Pair.RunTicksSync(30);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(hero).MapUid, Is.EqualTo(basement),
                "Walking onto the hole and down the stair takes the creature into the basement.");
        });
    }

    /// <summary>
    /// Encounters moved down take their creatures from their room's pool: giant rats in a tavern's cellar, the undead
    /// in a temple's crypt. None waits in the ring round a stair.
    /// </summary>
    [Test]
    public async Task CellarRatsAndCryptSkeletons()
    {
        var planet = await BuildVillage(site: CellarVillage, mustRaise: false);

        await Server.WaitAssertion(() =>
        {
            var levels = SEntMan.GetComponent<CFZMapNetworkComponent>(planet.Network!.Value).ZLevels;
            var basement = levels[-1];
            var grid = GridsOn(basement)[0];
            var gridComp = SEntMan.GetComponent<MapGridComponent>(grid);
            var maps = SEntMan.System<SharedMapSystem>();
            Vector2i TileOf(EntityUid uid) => maps.CoordinatesToTile(grid, gridComp, SEntMan.GetComponent<TransformComponent>(uid).Coordinates);

            var undead = SEntMan.System<CFAdventureSiteSystem>().Pool("Undead");
            var rats = SEntMan.System<CFAdventureSiteSystem>().Pool("Rats");
            var monsters = Monsters(basement, null);
            var ids = monsters.Select(m => SEntMan.GetComponent<MetaDataComponent>(m).EntityPrototype!.ID).ToList();
            Assert.That(ids.Where(id => rats.Contains(id) && !undead.Contains(id)), Is.Not.Empty, "Rats and vermin wait in the cellar.");
            Assert.That(ids.Where(id => undead.Contains(id)), Is.Not.Empty, "The undead wait in the crypt.");
            Assert.That(ids.Where(id => !rats.Contains(id) && !undead.Contains(id)), Is.Empty,
                $"Nothing else waits below: {string.Join(", ", ids)}");

            var rings = new HashSet<Vector2i>();
            foreach (var stair in Stairs(basement, BasementStairs))
            {
                var tile = TileOf(stair);
                for (var x = -1; x <= 1; x++)
                {
                    for (var y = -1; y <= 1; y++)
                        rings.Add(tile + new Vector2i(x, y));
                }
            }

            Assert.That(monsters.Select(TileOf).Where(rings.Contains), Is.Empty, "No monster waits in a stair's ring.");
            Assert.That(Monsters(planet.Map, null), Is.Not.Empty, "At least one encounter stays on the ground.");
        });
    }

    /// <summary>
    /// With two encounters, one stays on the ground and the other goes to the tavern's cellar, though the village has
    /// upper rooms that ask for two: a cellar comes before an upper floor.
    /// </summary>
    [Test]
    public async Task ABasementComesBeforeUpstairs()
    {
        var planet = await BuildVillage(site: CrowdedCellarVillage, mustRaise: false);

        await Server.WaitAssertion(() =>
        {
            Assert.That(planet.Network, Is.Not.Null, "The village is raised.");
            var levels = SEntMan.GetComponent<CFZMapNetworkComponent>(planet.Network!.Value).ZLevels;
            Assert.That(levels.Keys.Any(d => d > 0), "The houses have upper floors, which ask for encounters.");
            Assert.That(levels.ContainsKey(-1), "The tavern has its cellar.");
            Assert.That(Monsters(levels[-1], null), Is.Not.Empty, "The tavern's cellar gets its encounter.");
            foreach (var (depth, map) in levels.Where(kv => kv.Key > 0))
                Assert.That(Monsters(map, null), Is.Empty, $"Nothing is left for level {depth}.");
            Assert.That(Monsters(planet.Map, null), Is.Not.Empty, "One encounter stays on the ground.");
        });
    }

    /// <summary>
    /// The real village's procedural houses are split into three rooms or more on average, its homes hang paintings on
    /// walls and windows (never on a bare frame, which nothing can hang on), and every room layout is drawn in its
    /// legend's letters, each row as long as the first.
    /// </summary>
    [Test]
    public async Task RealHousesAreSplitSmallAndHangPaintings()
    {
        await Server.WaitAssertion(() =>
        {
            var gen = (CFHousesGenerator) SProtoMan.Index(Houses).Generator;
            var kinds = gen.Buildings.SelectMany(b => b.Rooms)
                .Concat(gen.UpperRooms)
                .Concat(gen.Buildings.Where(b => b.Basement != null).Select(b => b.Basement!.Value))
                .Distinct()
                .ToDictionary(id => id.Id, id => SProtoMan.Index(id));
            var legends = kinds.Values.Where(k => k.Layouts.Count > 0).Select(k => k.LayoutLegend).Distinct()
                .ToDictionary(id => id.Id, id => SProtoMan.Index(id));
            var house = gen.Buildings.Single(b => b.Name == "House");
            var walls = gen.Materials.SelectMany(m => new[] { m.Wall, m.Window, m.BrokenWindow })
                .Where(id => id != null).Select(id => id!.Value).ToHashSet();

            Assert.Multiple(() =>
            {
                foreach (var kind in kinds.Values)
                {
                    foreach (var layout in kind.Layouts)
                    {
                        var legend = legends[kind.LayoutLegend.Id];
                        Assert.That(layout.All(row => row.Length == layout[0].Length), $"{kind.ID}: every row of a layout is as long.");
                        Assert.That(layout.SelectMany(row => row).All(c => c == '.' || legend.Furniture.ContainsKey(c)),
                            $"{kind.ID}: a layout is drawn in its legend's letters.");
                    }
                }
            });

            var houses = 0;
            var rooms = 0;
            var paintings = 0;
            var noPrefabs = new Dictionary<string, IReadOnlyList<Vector2i>>();
            Assert.Multiple(() =>
            {
                for (var seed = 0; seed < 20; seed++)
                {
                    var shape = new CFSiteShape();
                    CFHouseShaper.Shape(gen, kinds, noPrefabs, seed, Vector2i.Zero, shape, legends: legends);
                    // A house's rooms: its front room, and those behind it, across its one dividing wall.
                    var fronts = shape.Rooms.Where(r => r.Kind == house.Rooms[0].Id).Select(r => r.Bounds).ToList();
                    houses += fronts.Count;
                    rooms += fronts.Count + shape.Rooms.Count(r => r.Kind != house.Rooms[0].Id && fronts.Any(f => Behind(f, r.Bounds)));
                    foreach (var painting in shape.Entities.Where(e => e.Id.Id.StartsWith("CFWallmountPainting")))
                    {
                        paintings++;
                        var angle = painting.Rotation.ToWorldVec();
                        var step = new Vector2i((int) MathF.Round(angle.X), (int) MathF.Round(angle.Y));
                        var wall = painting.Tile - step;
                        Assert.That(shape.Floor.Contains(painting.Tile), $"Seed {seed}: the painting at {painting.Tile} is in a room.");
                        Assert.That(shape.Entities.Any(e => e.Tile == wall && walls.Contains(e.Id)),
                            $"Seed {seed}: the painting at {painting.Tile} hangs on a wall or window at {wall}.");
                    }
                }
            });

            Assert.That(houses, Is.GreaterThan(20), "The villages have procedural houses.");
            Assert.That(rooms / (double) houses, Is.GreaterThanOrEqualTo(3), $"{rooms} rooms in {houses} houses.");
            Assert.That(paintings, Is.GreaterThan(0), "Some home hangs a painting.");
        });
    }

    /// <summary>
    /// Over the real village's seeds, every kind the House lists is given to some procedural house, and some house room
    /// is furnished from one of the catalog's room layouts.
    /// </summary>
    [Test]
    public async Task EveryHouseRoomKindAppearsAndSomeAreLaidOut()
    {
        await Server.WaitAssertion(() =>
        {
            var gen = (CFHousesGenerator) SProtoMan.Index(Houses).Generator;
            var kinds = gen.Buildings.SelectMany(b => b.Rooms)
                .Concat(gen.UpperRooms)
                .Distinct()
                .ToDictionary(id => id.Id, id => SProtoMan.Index(id));
            var legends = kinds.Values.Where(k => k.Layouts.Count > 0).Select(k => k.LayoutLegend).Distinct()
                .ToDictionary(id => id.Id, id => SProtoMan.Index(id));
            var house = gen.Buildings.Single(b => b.Name == "House");
            var seen = new Dictionary<string, int>();
            var laidOut = new Dictionary<string, int>();
            var noPrefabs = new Dictionary<string, IReadOnlyList<Vector2i>>();
            for (var seed = 0; seed < 20; seed++)
            {
                var shape = new CFSiteShape();
                CFHouseShaper.Shape(gen, kinds, noPrefabs, seed, Vector2i.Zero, shape, legends: legends);
                var fronts = shape.Rooms.Where(r => r.Kind == house.Rooms[0].Id).Select(r => r.Bounds).ToList();
                foreach (var room in shape.Rooms.Where(r => r.Kind != null
                             && (r.Kind == house.Rooms[0].Id || fronts.Any(f => Behind(f, r.Bounds)))))
                {
                    seen[room.Kind!] = seen.GetValueOrDefault(room.Kind!) + 1;
                    if (room.LaidOut)
                        laidOut[room.Kind!] = laidOut.GetValueOrDefault(room.Kind!) + 1;
                }
            }

            var counts = string.Join(", ", seen.Select(kv => $"{kv.Key} {kv.Value}"));
            Assert.Multiple(() =>
            {
                foreach (var id in house.Rooms)
                    Assert.That(seen.ContainsKey(id.Id), $"Some house has a {id.Id}: {counts}.");
            });

            Assert.That(laidOut, Is.Not.Empty, $"Some house room is laid out from the catalog: {counts}.");
            TestContext.Out.WriteLine($"Rooms: {counts}. Laid out: {string.Join(", ", laidOut.Select(kv => $"{kv.Key} {kv.Value}"))}.");
        });
    }

    /// <summary>
    /// The catalog's room blocks, by the kind that draws them and their place in its <c>layouts</c>: Dining Alcove,
    /// Twin Bunk Room, Master Suite, Galley Kitchen, Hearth &amp; Prep Room, Storage Closet, Washroom/Privy, Small Parlor,
    /// Cramped Single and Stairwell Core.
    /// </summary>
    private static readonly (string Kind, int Index)[] CatalogBlocks =
    {
        ("LivingRoom", 0), ("Bedroom", 0), ("Bedroom", 1), ("Kitchen", 0), ("Kitchen", 1),
        ("Pantry", 0), ("Washroom", 0), ("Parlor", 0), ("CrampedBedroom", 0), ("Stairwell", 0),
    };

    /// <summary>
    /// Over 40 seeds of the real raised village, every catalog room block is laid in some room, now that a block fits
    /// any room at least its size and a house's back rooms can be five across, or three for a small kind. The one
    /// exception is the Stairwell Core: no building lists the Stairwell kind, so it has no room to be laid in.
    /// </summary>
    [Test]
    public async Task EveryCatalogBlockAppears()
    {
        await Server.WaitAssertion(() =>
        {
            var gen = (CFHousesGenerator) SProtoMan.Index(Houses).Generator;
            var plans = new Dictionary<string, CFBuildingPlanEntry>();
            foreach (var planId in gen.Buildings.SelectMany(b => b.Plans).Distinct())
            {
                var plan = SProtoMan.Index(planId);
                plans[planId.Id] = new CFBuildingPlanEntry(plan, SProtoMan.Index(plan.Legend));
            }

            var kinds = gen.Buildings.SelectMany(b => b.Rooms)
                .Concat(gen.UpperRooms)
                .Concat(gen.Buildings.Where(b => b.Basement != null).Select(b => b.Basement!.Value))
                .Concat(plans.Values.SelectMany(e => e.Plan.RoomKinds.Values))
                .Distinct()
                .ToDictionary(id => id.Id, id => SProtoMan.Index(id));
            var legends = kinds.Values.Where(k => k.Layouts.Count > 0).Select(k => k.LayoutLegend).Distinct()
                .ToDictionary(id => id.Id, id => SProtoMan.Index(id));

            // Every block is where the list says, and the Stairwell is the only kind no building uses.
            foreach (var (kind, index) in CatalogBlocks)
                Assert.That(SProtoMan.Index<CFSiteRoomPrototype>(kind).Layouts.Count, Is.GreaterThan(index), $"{kind} draws block {index}.");

            Assert.That(kinds.ContainsKey("Stairwell"), Is.False, "No building lists the Stairwell, so its block cannot be laid.");

            var laid = new Dictionary<(string, int), int>();
            var sizes = new Dictionary<(string, int), HashSet<string>>();
            for (var seed = 0; seed < 40; seed++)
            {
                var shape = new CFSiteShape();
                CFHouseShaper.Shape(gen, kinds, new Dictionary<string, IReadOnlyList<Vector2i>>(), seed, Vector2i.Zero, shape,
                    raise: true, plans: plans, legends: legends);
                foreach (var room in shape.Rooms.Concat(shape.Levels.Values.SelectMany(l => l.Rooms)))
                {
                    if (room.Kind == null || room.Layout is not { } index)
                        continue;

                    var key = (room.Kind, index);
                    laid[key] = laid.GetValueOrDefault(key) + 1;
                    if (!sizes.TryGetValue(key, out var set))
                        sizes[key] = set = new HashSet<string>();

                    set.Add($"{room.Bounds.Width}x{room.Bounds.Height}");
                }
            }

            var report = string.Join("; ", CatalogBlocks.Select(b =>
                $"{b.Kind}[{b.Index}] {laid.GetValueOrDefault(b)} in {string.Join(" ", sizes.GetValueOrDefault(b) ?? new HashSet<string>())}"));
            TestContext.Out.WriteLine($"Blocks laid over 40 villages: {report}.");
            Assert.Multiple(() =>
            {
                foreach (var block in CatalogBlocks.Where(b => b.Kind != "Stairwell"))
                    Assert.That(laid.GetValueOrDefault(block), Is.GreaterThan(0), $"{block.Kind}[{block.Index}] is laid somewhere: {report}.");
            });
        });
    }

    /// <summary>Whether <paramref name="room"/> lies behind <paramref name="front"/>, one wall away and within its span.</summary>
    private static bool Behind(Box2i front, Box2i room)
    {
        var acrossX = room.Left >= front.Left && room.Right <= front.Right
            && (room.Bottom == front.Top + 1 || room.Top == front.Bottom - 1);
        var acrossY = room.Bottom >= front.Bottom && room.Top <= front.Top
            && (room.Left == front.Right + 1 || room.Right == front.Left - 1);
        return acrossX || acrossY;
    }

    /// <summary>
    /// The real village, raised, over many seeds and with hand-mapped buildings of every kind on offer: every tavern
    /// has its cellar and every temple its crypt. A raised tavern or temple takes no prefab, which has no basement; a
    /// flat village still does.
    /// </summary>
    [Test]
    public async Task EveryRealTavernAndTempleHasABasement()
    {
        await Server.WaitAssertion(() =>
        {
            var gen = (CFHousesGenerator) SProtoMan.Index(Houses).Generator;
            var plans = new Dictionary<string, CFBuildingPlanEntry>();
            foreach (var planId in gen.Buildings.SelectMany(b => b.Plans).Distinct())
            {
                var plan = SProtoMan.Index(planId);
                plans[planId.Id] = new CFBuildingPlanEntry(plan, SProtoMan.Index(plan.Legend));
            }

            var kinds = gen.Buildings.SelectMany(b => b.Rooms)
                .Concat(gen.UpperRooms)
                .Concat(gen.Buildings.Where(b => b.Basement != null).Select(b => b.Basement!.Value))
                .Concat(plans.Values.SelectMany(e => e.Plan.RoomKinds.Values))
                .Distinct()
                .ToDictionary(id => id.Id, id => SProtoMan.Index(id));

            // A hand-mapped building of every kind, in the sizes the real ones have.
            var prefabs = new Dictionary<string, IReadOnlyList<Vector2i>>();
            foreach (var type in gen.Buildings)
            {
                if (type.PrefabTag is { } tag)
                    prefabs[tag] = new List<Vector2i> { new(type.MinWidth, type.MinDepth), new(type.MaxWidth, type.MaxDepth) };
            }

            var tavern = gen.Buildings.Single(b => b.Name == "Tavern");
            var temple = gen.Buildings.Single(b => b.Name == "Temple");
            var flatPrefabs = 0;
            Assert.Multiple(() =>
            {
                for (var seed = 0; seed < 40; seed++)
                {
                    var shape = new CFSiteShape();
                    var stamps = CFHouseShaper.Shape(gen, kinds, prefabs, seed, Vector2i.Zero, shape, raise: true, plans: plans);
                    Assert.That(stamps.Where(s => s.Tag == tavern.PrefabTag || s.Tag == temple.PrefabTag), Is.Empty,
                        $"Seed {seed}: a raised tavern or temple is not hand-mapped.");

                    var under = shape.Levels.GetValueOrDefault(-1);
                    var taverns = shape.Plans.Count(p => tavern.Plans.Any(id => id.Id == p.Id))
                        + (shape.Rooms.Any(r => r.Kind == "TavernHall") ? 1 : 0);
                    var temples = shape.Plans.Count(p => temple.Plans.Any(id => id.Id == p.Id))
                        + (shape.Rooms.Any(r => r.Kind == "Nave") ? 1 : 0);
                    Assert.That(taverns, Is.GreaterThan(0), $"Seed {seed}: the village has a tavern.");
                    Assert.That(temples, Is.GreaterThan(0), $"Seed {seed}: the village has a temple.");
                    Assert.That(under?.Rooms.Any(r => r.Kind == "Cellar") ?? false, $"Seed {seed}: the tavern has its cellar.");
                    Assert.That(under?.Rooms.Any(r => r.Kind == "Crypt") ?? false, $"Seed {seed}: the temple has its crypt.");

                    var flat = new CFSiteShape();
                    flatPrefabs += CFHouseShaper.Shape(gen, kinds, prefabs, seed, Vector2i.Zero, flat, raise: false, plans: plans)
                        .Count(s => s.Tag == tavern.PrefabTag || s.Tag == temple.PrefabTag);
                }
            });

            Assert.That(flatPrefabs, Is.GreaterThan(0), "A flat village still takes hand-mapped taverns and temples.");
        });
    }

    /// <summary>
    /// The real village, raised, over many seeds with every drawn plan on offer: every basement room has a free floor
    /// tile outside the stair's ring for its encounter to wait on, the drawn cellars included. The Narrow Corner Inn's
    /// cellar and the Family Homestead's root cellar were once all ring and shelves, so nothing could wait in them.
    /// </summary>
    [Test]
    public async Task EveryRealBasementRoomHasRoomForItsEncounter()
    {
        await Server.WaitAssertion(() =>
        {
            var gen = (CFHousesGenerator) SProtoMan.Index(Houses).Generator;
            var plans = new Dictionary<string, CFBuildingPlanEntry>();
            foreach (var planId in gen.Buildings.SelectMany(b => b.Plans).Distinct())
            {
                var plan = SProtoMan.Index(planId);
                plans[planId.Id] = new CFBuildingPlanEntry(plan, SProtoMan.Index(plan.Legend));
            }

            var kinds = gen.Buildings.SelectMany(b => b.Rooms)
                .Concat(gen.UpperRooms)
                .Concat(gen.Buildings.Where(b => b.Basement != null).Select(b => b.Basement!.Value))
                .Concat(plans.Values.SelectMany(e => e.Plan.RoomKinds.Values))
                .Distinct()
                .ToDictionary(id => id.Id, id => SProtoMan.Index(id));
            var noPrefabs = new Dictionary<string, IReadOnlyList<Vector2i>>();
            var drawnWithBasement = plans.Values.Where(e => e.Plan.Floors.ContainsKey(-1)).Select(e => e.Plan.ID).ToHashSet();
            var seenPlans = new HashSet<string>();
            Assert.Multiple(() =>
            {
                for (var seed = 0; seed < 60; seed++)
                {
                    var shape = new CFSiteShape();
                    CFHouseShaper.Shape(gen, kinds, noPrefabs, seed, Vector2i.Zero, shape, raise: true, plans: plans);
                    seenPlans.UnionWith(shape.Plans.Select(p => p.Id));
                    if (!shape.Levels.TryGetValue(-1, out var under))
                        continue;

                    foreach (var room in under.Rooms.Where(r => r.Encounter))
                    {
                        var free = false;
                        for (var x = room.Bounds.Left; x < room.Bounds.Right && !free; x++)
                        {
                            for (var y = room.Bounds.Bottom; y < room.Bounds.Top && !free; y++)
                            {
                                var tile = new Vector2i(x, y);
                                free = under.Walkable.Contains(tile) && under.Tiles.ContainsKey(tile)
                                    && !under.Occupied.Contains(tile) && !under.KeepClear.Contains(tile);
                            }
                        }

                        Assert.That(free, $"Seed {seed}: the {room.Kind} at {room.Bounds} has free floor outside a stair's ring.");
                    }
                }
            });

            Assert.That(drawnWithBasement.Except(seenPlans), Is.Empty,
                $"Every plan with a drawn basement is built in some seed: {string.Join(", ", seenPlans)}");
        });
    }

    /// <summary>
    /// The real village, raised on a planet: its tavern's cellar and its temple's crypt both get an encounter, rats
    /// (giant rats or swarms) in the one and the undead in the other, and at least one encounter stays on the ground. Only the tavern's
    /// cellar and the root cellars take rats, and the first two basement rooms are the cellar and the crypt.
    /// </summary>
    [Test]
    public async Task TheRealVillageFillsItsCellarAndItsCrypt()
    {
        var rats = new HashSet<string>();
        await Server.WaitPost(() => rats = SEntMan.System<CFAdventureSiteSystem>().Pool("Rats").Select(p => p.Id).ToHashSet());
        Assert.That(rats, Is.EquivalentTo(new[] { "CFMobGiantRat", "CFMobRatSwarm" }), "A cellar's rats are giant rats and rat swarms.");

        foreach (var seed in new[] { 1, 2, 3 })
        {
            var planet = await BuildVillage(seed);
            await Server.WaitAssertion(() =>
            {
                var levels = SEntMan.GetComponent<CFZMapNetworkComponent>(planet.Network!.Value).ZLevels;
                Assert.That(levels.ContainsKey(-1), $"Seed {seed}: the village has its basements.");
                var undead = SEntMan.System<CFAdventureSiteSystem>().Pool("Undead");
                var ids = Monsters(levels[-1], null)
                    .Select(m => SEntMan.GetComponent<MetaDataComponent>(m).EntityPrototype!.ID).ToList();
                var list = string.Join(", ", ids);
                Assert.That(ids.Where(id => rats.Contains(id)), Is.Not.Empty, $"Seed {seed}: rats wait in the cellar: {list}");
                Assert.That(ids.Where(id => undead.Contains(id)), Is.Not.Empty, $"Seed {seed}: the undead wait in the crypt: {list}");
                Assert.That(ids.Where(id => !rats.Contains(id) && !undead.Contains(id)), Is.Empty,
                    $"Seed {seed}: nothing but rats and the undead waits below: {list}");
                Assert.That(Monsters(planet.Map, null), Is.Not.Empty, $"Seed {seed}: one encounter stays on the ground.");
            });
        }
    }

    /// <summary>
    /// A village with a basement links a level under the whole planet. A creature left out on the planet, far from the
    /// village, whose tile is emptied as a biome chunk unloading empties it, stays where it is: there is no floor under
    /// it on the basement level, so it does not fall into the void there. (Going down the stair is
    /// <see cref="ABasementIsBelowThePlanet"/>.)
    /// </summary>
    [Test]
    public async Task AnEmptiedPlanetTileDropsNothingIntoTheBasement()
    {
        var planet = await BuildVillage(site: CellarVillage, mustRaise: false);
        EntityUid mob = default;
        EntityUid item = default;
        Vector2i tile = default;

        await Server.WaitPost(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var ground = SEntMan.GetComponent<MapGridComponent>(planet.Map);
            tile = maps.CoordinatesToTile(planet.Map, ground, planet.Landing) + new Vector2i(3, 3);
            mob = SEntMan.SpawnAtPosition("CFBasementTestFaller", maps.GridTileToLocal(planet.Map, ground, tile));
            item = SEntMan.SpawnAtPosition("CFWoodenPlanks1", maps.GridTileToLocal(planet.Map, ground, tile));
        });

        await Pair.RunTicksSync(15);
        await Server.WaitPost(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var ground = SEntMan.GetComponent<MapGridComponent>(planet.Map);
            var basement = SEntMan.GetComponent<CFZMapNetworkComponent>(planet.Network!.Value).ZLevels[-1];
            var under = GridsOn(basement)[0];
            Assert.That(maps.TryGetTileRef(under, SEntMan.GetComponent<MapGridComponent>(under), maps.GridTileToWorldPos(planet.Map, ground, tile), out var below)
                && !below.Tile.IsEmpty, Is.False, "There is no basement floor under the tile.");
            maps.SetTile(planet.Map, ground, tile, Tile.Empty);
        });

        await Pair.RunTicksSync(300);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(mob), Is.False, "The creature is not lost in the void.");
            Assert.That(SEntMan.GetComponent<TransformComponent>(mob).MapUid, Is.EqualTo(planet.Map), "The creature stays on the planet.");
            Assert.That(SEntMan.Deleted(item), Is.False, "The item is not lost in the void.");
            Assert.That(SEntMan.GetComponent<TransformComponent>(item).MapUid, Is.EqualTo(planet.Map), "The item stays on the planet.");
        });
    }

    /// <summary>
    /// Earth lies under the whole planet once a player is below, so floor under an emptied planet tile is no reason to
    /// fall: only a hole the site dug on purpose (a basement's stair or ladder hole) is a way down. A creature and an
    /// item on a tile emptied far from the village stay on the planet, though the basement level has floor under them.
    /// </summary>
    [Test]
    public async Task AnEmptiedPlanetTileOverEarthDropsNothing()
    {
        var planet = await BuildVillage(site: CellarVillage, mustRaise: false);
        EntityUid mob = default;
        EntityUid item = default;
        Vector2i tile = default;

        await Server.WaitPost(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var ground = SEntMan.GetComponent<MapGridComponent>(planet.Map);
            tile = maps.CoordinatesToTile(planet.Map, ground, planet.Landing) + new Vector2i(3, 3);
            mob = SEntMan.SpawnAtPosition("CFBasementTestFaller", maps.GridTileToLocal(planet.Map, ground, tile));
            item = SEntMan.SpawnAtPosition("CFWoodenPlanks1", maps.GridTileToLocal(planet.Map, ground, tile));
        });

        await Pair.RunTicksSync(15);
        await Server.WaitPost(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var ground = SEntMan.GetComponent<MapGridComponent>(planet.Map);
            var basement = SEntMan.GetComponent<CFZMapNetworkComponent>(planet.Network!.Value).ZLevels[-1];

            // Earth floor under it, as the basement's ground is wherever a player has been near.
            var under = GridsOn(basement)[0];
            var underGrid = SEntMan.GetComponent<MapGridComponent>(under);
            var world = maps.GridTileToWorldPos(planet.Map, ground, tile);
            var dirt = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["CFFloorDirt"].TileId);
            maps.SetTile(under, underGrid, maps.TileIndicesFor(under, underGrid,
                new MapCoordinates(world, SEntMan.GetComponent<TransformComponent>(basement).MapID)), dirt);
            maps.SetTile(planet.Map, ground, tile, Tile.Empty);
        });

        await Pair.RunTicksSync(300);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(mob), Is.False, "The creature is not lost.");
            Assert.That(SEntMan.GetComponent<TransformComponent>(mob).MapUid, Is.EqualTo(planet.Map), "The creature stays on the planet.");
            Assert.That(SEntMan.Deleted(item), Is.False, "The item is not lost.");
            Assert.That(SEntMan.GetComponent<TransformComponent>(item).MapUid, Is.EqualTo(planet.Map), "The item stays on the planet.");
        });
    }

    /// <summary>The real village, raised on a planet, puts an encounter in its cellars and keeps one on the ground.</summary>
    /// <summary>
    /// The real village joins basements with dirt tunnels: over 20 seeds most of its villages dig one, under the
    /// streets and yards between two cellars.
    /// </summary>
    [Test]
    public async Task TheRealVillageDigsTunnels()
    {
        await Server.WaitAssertion(() =>
        {
            var gen = (CFHousesGenerator) SProtoMan.Index(Houses).Generator;
            Assert.That(gen.BasementTunnels, Is.EqualTo(2), "The village digs up to two tunnels.");
            var plans = new Dictionary<string, CFBuildingPlanEntry>();
            foreach (var planId in gen.Buildings.SelectMany(b => b.Plans).Distinct())
            {
                var plan = SProtoMan.Index(planId);
                plans[planId.Id] = new CFBuildingPlanEntry(plan, SProtoMan.Index(plan.Legend));
            }

            var kinds = gen.Buildings.SelectMany(b => b.Rooms)
                .Concat(gen.UpperRooms)
                .Concat(gen.Buildings.Where(b => b.Basement != null).Select(b => b.Basement!.Value))
                .Concat(plans.Values.SelectMany(e => e.Plan.RoomKinds.Values))
                .Distinct()
                .ToDictionary(id => id.Id, id => SProtoMan.Index(id));

            var withTunnel = 0;
            for (var seed = 0; seed < 20; seed++)
            {
                var shape = new CFSiteShape();
                CFHouseShaper.Shape(gen, kinds, new Dictionary<string, IReadOnlyList<Vector2i>>(), seed, Vector2i.Zero, shape,
                    raise: true, plans: plans);
                if (shape.Tunnels.Count > 0)
                    withTunnel++;
            }

            Assert.That(withTunnel, Is.GreaterThan(10), $"{withTunnel} of 20 real villages dig a tunnel.");
        });
    }

    /// <summary>
    /// The real village, raised on a planet, builds its tunnels on the basement level: dirt floor dug out of the earth,
    /// roofed, under the open ground between buildings, and a creature can walk along one from a cellar's way up to
    /// another cellar's, which are apart without it.
    /// </summary>
    [Test]
    public async Task ATunnelJoinsTwoCellarsOnTheEarthLevel()
    {
        var planet = await BuildVillage(seed: TunnelSeed);
        await Server.WaitAssertion(() =>
        {
            var basement = SEntMan.GetComponent<CFZMapNetworkComponent>(planet.Network!.Value).ZLevels[-1];
            var maps = SEntMan.System<SharedMapSystem>();
            var roofs = SEntMan.System<SharedRoofSystem>();
            var tiles = Server.ResolveDependency<ITileDefinitionManager>();
            var grids = GridsOn(basement);
            Assert.That(grids, Has.Count.EqualTo(1), "The basement level holds one grid.");
            var grid = grids[0];
            var gridComp = SEntMan.GetComponent<MapGridComponent>(grid);
            var roof = SEntMan.GetComponent<RoofComponent>(grid);
            var earth = SEntMan.GetComponent<MapGridComponent>(basement);
            var ground = (planet.Map, SEntMan.GetComponent<MapGridComponent>(planet.Map));

            var passable = new HashSet<Vector2i>();
            foreach (var tile in maps.GetAllTiles(grid, gridComp))
            {
                if (!BlocksWalking((grid, gridComp), tile.GridIndices))
                    passable.Add(tile.GridIndices);
            }

            // Every building on the ground is roofed by the floor or the roof above it: a tunnel's floor under ground that
            // is open to the sky is under a street or a yard.
            var groundRoof = SEntMan.GetComponent<RoofComponent>(planet.Map);
            var tunnel = passable.Where(t => !roofs.IsRooved((ground.Item1, ground.Item2, groundRoof), t)).ToHashSet();
            Assert.That(tunnel, Is.Not.Empty, $"Seed {TunnelSeed}: a tunnel runs under the open ground.");
            foreach (var tile in tunnel)
            {
                var id = tiles[maps.GetTileRef(grid, gridComp, tile).Tile.TypeId].ID;
                Assert.That(id, Is.EqualTo("CFFloorDirt"), $"The tunnel at {tile} is dirt floor.");
                Assert.That(maps.GetTileRef(basement, earth, tile).Tile.IsEmpty, $"The tunnel at {tile} is dug out of the earth.");
                Assert.That(roofs.IsRooved((grid, gridComp, roof), tile), $"The tunnel at {tile} is roofed.");
            }

            // The ways up out of the cellars, and the floor a creature reaches from each.
            var ways = Stairs(basement, BasementStairs).Concat(Stairs(basement, "CFWoodenLadder"))
                .Select(u => maps.CoordinatesToTile(grid, gridComp, SEntMan.GetComponent<TransformComponent>(u).Coordinates))
                .ToList();
            var joined = Flood(passable, tunnel.First());
            var apart = new HashSet<Vector2i>(passable);
            apart.ExceptWith(tunnel);
            var reached = ways
                .Select(w => Around(w).Where(t => apart.Contains(t) && joined.Contains(t)).Select(t => Flood(apart, t)).FirstOrDefault())
                .Where(r => r != null)
                .ToList();
            var pairs = reached.SelectMany((a, i) => reached.Skip(i + 1).Select(b => (a, b))).Count(p => !p.a!.Overlaps(p.b!));
            Assert.That(pairs, Is.GreaterThan(0),
                $"Seed {TunnelSeed}: the tunnel joins the ways up out of two cellars that are apart without it ({ways.Count} ways up).");
        });
    }

    /// <summary>The tile and the eight about it.</summary>
    private static IEnumerable<Vector2i> Around(Vector2i tile)
    {
        for (var x = -1; x <= 1; x++)
        {
            for (var y = -1; y <= 1; y++)
            {
                yield return tile + new Vector2i(x, y);
            }
        }
    }

    private static HashSet<Vector2i> Flood(HashSet<Vector2i> open, Vector2i from)
    {
        var reached = new HashSet<Vector2i> { from };
        var queue = new Queue<Vector2i>();
        queue.Enqueue(from);
        while (queue.Count > 0)
        {
            var at = queue.Dequeue();
            foreach (var step in CFSiteTiles.Cardinal)
            {
                if (open.Contains(at + step) && reached.Add(at + step))
                    queue.Enqueue(at + step);
            }
        }

        return reached;
    }

    /// <summary>Whether something anchored on the tile stops a creature walking: a wall, or a hard body that is not a door.</summary>
    private bool BlocksWalking(Entity<MapGridComponent> grid, Vector2i tile)
    {
        var maps = SEntMan.System<SharedMapSystem>();
        var anchored = maps.GetAnchoredEntities(grid, grid.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (SEntMan.HasComponent<WallComponent>(uid))
                return true;

            if (SEntMan.HasComponent<DoorComponent>(uid) || !SEntMan.TryGetComponent<FixturesComponent>(uid, out var fixtures))
                continue;

            if (fixtures.Fixtures.Values.Any(f => f.Hard && (f.CollisionLayer & (int) CollisionGroup.MobMask) != 0))
                return true;
        }

        return false;
    }

    [Test]
    public async Task TheVillagesCellarHasItsEncounter()
    {
        var planet = await BuildVillage();

        await Server.WaitAssertion(() =>
        {
            var levels = SEntMan.GetComponent<CFZMapNetworkComponent>(planet.Network!.Value).ZLevels;
            Assert.That(levels.ContainsKey(-1), "The village has a level below the ground.");
            Assert.That(Monsters(levels[-1], null), Is.Not.Empty, "Something waits below.");
            Assert.That(Monsters(planet.Map, null), Is.Not.Empty, "One encounter stays on the ground.");
        });
    }

    /// <summary>
    /// A party of level 5 is past what giant rats can make an encounter of, and the cellar still has one, made from rat
    /// swarms or the site's own creatures (which may be undead too, as the village's are).
    /// </summary>
    [Test]
    public async Task ACellarHasCreaturesForAPartyOfLevelFive()
    {
        var planet = await BuildVillage(site: CellarVillage, mustRaise: false, level: 5);

        await Server.WaitAssertion(() =>
        {
            var levels = SEntMan.GetComponent<CFZMapNetworkComponent>(planet.Network!.Value).ZLevels;
            var below = Monsters(levels[-1], null);
            Assert.That(below.Count, Is.GreaterThanOrEqualTo(2), $"Both the cellar and the crypt are occupied at level 5: {below.Count} monsters.");
            var sites = SEntMan.System<CFAdventureSiteSystem>();
            var undead = sites.Pool("Undead");
            var villagers = sites.Pool("Villagers");
            var rats = sites.Pool("Rats");
            var ids = below.Select(m => SEntMan.GetComponent<MetaDataComponent>(m).EntityPrototype!.ID).ToList();
            Assert.That(ids.Where(id => !undead.Contains(id) && !villagers.Contains(id) && !rats.Contains(id)), Is.Empty,
                $"The cellar's encounter is made from rats or the site's own creatures, the crypt's from the undead: {string.Join(", ", ids)}");
        });
    }

    /// <summary>
    /// Puts the creature on the level it is on, at <paramref name="tile"/> moved <paramref name="along"/> of a tile the
    /// way <paramref name="climb"/> points, as a walker would be there.
    /// </summary>
    private void StepTo(CFPlanet planet, EntityUid hero, Vector2i tile, Vector2i climb, float along)
    {
        var xform = SEntMan.GetComponent<TransformComponent>(hero);
        var map = xform.MapUid!.Value;
        var maps = SEntMan.System<SharedMapSystem>();
        var grid = map == planet.Map ? map : GridsOn(map)[0];
        var at = maps.GridTileToLocal(grid, SEntMan.GetComponent<MapGridComponent>(grid), tile)
            .Offset(new Vector2(climb.X, climb.Y) * along);
        SEntMan.System<SharedTransformSystem>().SetCoordinates(hero, at);
        SEntMan.System<SharedPhysicsSystem>().WakeBody(hero);
    }

    /// <summary>The entities of one prototype on a map.</summary>
    private List<EntityUid> Stairs(EntityUid map, EntProtoId id)
    {
        var found = new List<EntityUid>();
        var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var meta, out var xform))
        {
            if (xform.MapUid == map && meta.EntityPrototype?.ID == id.Id)
                found.Add(uid);
        }

        return found;
    }

    [Test]
    public async Task UpstairsMonstersStandOnUpperFloor()
    {
        var planet = await BuildVillage();
        await Pair.RunTicksSync(60);

        await Server.WaitAssertion(() =>
        {
            var levels = SEntMan.GetComponent<CFZMapNetworkComponent>(planet.Network!.Value).ZLevels;
            var first = levels[1];
            var grid = GridsOn(first)[0];
            var gridComp = SEntMan.GetComponent<MapGridComponent>(grid);
            var maps = SEntMan.System<SharedMapSystem>();

            var upstairs = new List<EntityUid>();
            var query = SEntMan.AllEntityQueryEnumerator<CFCombatantComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.MapUid != first || SEntMan.HasComponent<ActorComponent>(uid))
                    continue;

                var tile = maps.CoordinatesToTile(grid, gridComp, xform.Coordinates);
                if (!maps.GetTileRef(grid, gridComp, tile).Tile.IsEmpty)
                    upstairs.Add(uid);
            }

            Assert.That(upstairs, Is.Not.Empty, "Monsters wait on the first upper storey, standing on its floor.");
            Assert.That(Monsters(planet.Map, null), Is.Not.Empty, "Monsters wait on the ground as well.");
        });
    }

    [Test]
    public async Task GoingHomeDeletesEveryLevel()
    {
        var planet = await BuildVillage();
        List<EntityUid> maps = default!;

        await Server.WaitPost(() =>
        {
            maps = SEntMan.GetComponent<CFZMapNetworkComponent>(planet.Network!.Value).ZLevels.Values.ToList();
            SEntMan.System<CFPlanetSystem>().DeleteDestination(planet.Map, planet.Network);
        });

        await Pair.RunTicksSync(10);

        await Server.WaitAssertion(() =>
        {
            Assert.That(maps, Has.Count.GreaterThan(1));
            Assert.That(maps.Where(m => !SEntMan.Deleted(m)), Is.Empty, "Every level of the village is gone.");
            Assert.That(SEntMan.Deleted(planet.Network!.Value), "And its network.");
        });
    }

    [Test]
    public async Task ACreatureOnTheRoofStaysOnTheRoof()
    {
        var planet = await BuildVillage();
        EntityUid top = default;
        EntityUid hero = default;

        await Server.WaitPost(() =>
        {
            var levels = SEntMan.GetComponent<CFZMapNetworkComponent>(planet.Network!.Value).ZLevels;
            top = levels[levels.Keys.Max()];
            var ramp = Ramps(top).First();
            hero = SEntMan.SpawnAtPosition("MobHuman", SEntMan.GetComponent<TransformComponent>(ramp).Coordinates);
        });

        await Pair.RunTicksSync(60);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(hero), Is.False, "The hero is still there.");
            Assert.That(SEntMan.GetComponent<TransformComponent>(hero).MapUid, Is.EqualTo(top),
                "A ramp at the top of the stack lifts nobody into a level that is not there.");
        });
    }

    [Test]
    public async Task AShipRisesOnlyWhereNoUpperFloorIsInTheWay()
    {
        var planet = await BuildVillage();

        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var xforms = SEntMan.System<SharedTransformSystem>();
            var helm = SEntMan.System<CFAirshipHelmSystem>();
            var levels = SEntMan.GetComponent<CFZMapNetworkComponent>(planet.Network!.Value).ZLevels;
            var first = levels[1];
            var upper = GridsOn(first)[0];
            var upperComp = SEntMan.GetComponent<MapGridComponent>(upper);
            var floor = new HashSet<Vector2i>();
            foreach (var tile in maps.GetAllTiles(upper, upperComp))
            {
                floor.Add(tile.GridIndices);
            }

            maps.CreateMap(out var mapId);
            Assert.That(SEntMan.System<MapLoaderSystem>().TryLoadGrid(mapId, Ship, out var loaded), $"{Ship} loads.");
            var ship = loaded!.Value;
            var shipTiles = maps.GetAllTiles(ship, ship.Comp).Select(t => t.GridIndices).ToList();
            var anchor = shipTiles[0];

            // Sets the ship's first tile over the given tile of the upper level's grid.
            void Put(Vector2i over)
            {
                var target = maps.GridTileToWorldPos(upper, upperComp, over);
                var now = maps.GridTileToWorldPos(ship, ship.Comp, anchor);
                xforms.SetWorldPosition(ship, xforms.GetWorldPosition(ship) + (target - now));
            }

            Put(floor.First());
            Assert.That(helm.Blocked(ship, first), "A ship under an upper floor cannot rise into it.");

            // Open air beside the buildings: a spot where none of the ship's tiles has upper floor over it.
            var box = upperComp.LocalAABB;
            Vector2i? open = null;
            for (var x = (int) box.Left - 40; x < box.Right + 40 && open == null; x += 2)
            {
                for (var y = (int) box.Bottom - 40; y < box.Top + 40 && open == null; y += 2)
                {
                    var spot = new Vector2i(x, y);
                    if (shipTiles.All(t => !floor.Contains(spot + t - anchor)))
                        open = spot;
                }
            }

            Assert.That(open, Is.Not.Null, "There is open air near the village.");
            Put(open!.Value);
            Assert.That(helm.Blocked(ship, first), Is.False, "Over open yard the ship can rise.");
        });
    }

    /// <summary>Under a village is earth: no airship may sink from the planet into its basement level.</summary>
    [Test]
    public async Task NoShipSinksIntoTheEarth()
    {
        var planet = await BuildVillage(site: CellarVillage, mustRaise: false);

        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var basement = SEntMan.GetComponent<CFZMapNetworkComponent>(planet.Network!.Value).ZLevels[-1];
            maps.CreateMap(out var mapId);
            Assert.That(SEntMan.System<MapLoaderSystem>().TryLoadGrid(mapId, Ship, out var loaded), $"{Ship} loads.");
            Assert.That(SEntMan.System<CFAirshipHelmSystem>().Blocked(loaded!.Value, basement),
                "A ship cannot go down into the earth under a village, where the earth would grow through it.");
        });
    }

    /// <summary>
    /// A mega dungeon whose village raises buildings and whose next stage then comes out too small: it fails, and the
    /// village's upper levels go with it. The village stage is the real Houses site with the mega seed, which raises.
    /// </summary>
    [Test]
    public async Task AFailedVillageLeavesNoUpperMaps()
    {
        // First the same village stage alone: it must raise buildings, or the failure below proves nothing.
        Task<CFSiteLayout?> alone = default!;
        EntityUid aloneMap = default;
        await Server.WaitPost(() =>
        {
            aloneMap = PlanetMap(MegaSeed);
            alone = SEntMan.System<CFAdventureSiteSystem>().GenerateOn(SProtoMan.Index(Houses),
                (aloneMap, SEntMan.GetComponent<MapGridComponent>(aloneMap)), new Vector2i(80, 0), Vector2i.Zero, 3, 4,
                MegaSeed + 1009, upperLevels: true);
        });

        for (var i = 0; i < 600 && !alone.IsCompleted; i++)
        {
            await Pair.RunTicksSync(5);
        }

        var raised = await alone;
        await Server.WaitPost(() =>
        {
            Assert.That(raised?.LevelMaps, Is.Not.Null.And.Not.Empty, "The village stage raises buildings on its own.");
            SEntMan.System<CFAdventureSiteSystem>().DeleteLevels(raised!.Value.LevelMaps);
            SEntMan.DeleteEntity(aloneMap);
        });
        await Pair.RunTicksSync(10);

        var before = 0;
        Task<CFSiteLayout?> job = default!;

        await Server.WaitPost(() =>
        {
            before = AnchoredLevels();
            var map = PlanetMap(MegaSeed);
            job = SEntMan.System<CFAdventureSiteSystem>().GenerateOn(SProtoMan.Index(VillageThenTooSmall),
                (map, SEntMan.GetComponent<MapGridComponent>(map)), new Vector2i(80, 0), Vector2i.Zero, 3, 4, MegaSeed,
                upperLevels: true);
        });

        for (var i = 0; i < 600 && !job.IsCompleted; i++)
        {
            await Pair.RunTicksSync(5);
        }

        Assert.That(job.IsCompleted, "The mega dungeon gave up.");
        Assert.That(await job, Is.Null, "Its second stage is too small, so it fails.");
        await Pair.RunTicksSync(10);

        await Server.WaitAssertion(() =>
        {
            Assert.That(AnchoredLevels(), Is.EqualTo(before), "No upper level is left behind.");
        });
    }

    [Test]
    public async Task TheMegaVillageHasUpperFloorsOverItsBuildings()
    {
        EntityUid map = default;
        Task<CFSiteLayout?> job = default!;

        await Server.WaitPost(() =>
        {
            map = PlanetMap(MegaSeed);
            job = SEntMan.System<CFAdventureSiteSystem>().GenerateOn(SProtoMan.Index(Mega),
                (map, SEntMan.GetComponent<MapGridComponent>(map)), new Vector2i(80, 0), Vector2i.Zero, 3, 4, MegaSeed,
                upperLevels: true);
        });

        for (var i = 0; i < 2000 && !job.IsCompleted; i++)
        {
            await Pair.RunTicksSync(5);
        }

        Assert.That(job.IsCompleted, "The mega dungeon finished building.");
        var built = await job;

        await Server.WaitAssertion(() =>
        {
            Assert.That(built, Is.Not.Null, "The mega dungeon built.");
            var layout = built!.Value;
            Assert.That(layout.LevelMaps, Is.Not.Null.And.ContainKey(1), "Its village raised buildings.");
            var village = layout.Areas![0];

            var maps = SEntMan.System<SharedMapSystem>();
            var ground = SEntMan.GetComponent<MapGridComponent>(map);
            var upper = GridsOn(layout.LevelMaps![1])[0];
            var upperComp = SEntMan.GetComponent<MapGridComponent>(upper);

            var tiles = 0;
            var overBuildings = 0;
            var outside = new List<Vector2i>();
            foreach (var tile in maps.GetAllTiles(upper, upperComp))
            {
                var index = tile.GridIndices;
                tiles++;
                if (!village.Contains(index))
                    outside.Add(index);

                if (IsBuilding((map, ground), index))
                    overBuildings++;
            }

            Assert.That(tiles, Is.GreaterThan(0), "The first storey has floor.");
            Assert.That(outside, Is.Empty, $"Every upper floor tile is over the village: {string.Join(", ", outside.Take(5))}");

            // Bridges and balconies hang over the street; everything else stands on a building's walls and floor.
            Assert.That(overBuildings, Is.GreaterThanOrEqualTo(tiles * 7 / 10),
                $"Upper floors stand over buildings: {overBuildings} of {tiles}.");

            // The village's encounters are split: at least one stays on the ground, and some wait upstairs.
            Assert.That(Monsters(map, village), Is.Not.Empty, "Monsters wait on the village's ground.");
            Assert.That(layout.LevelMaps!.Values.SelectMany(m => Monsters(m, null)), Is.Not.Empty,
                "Monsters wait upstairs in the village.");

            SEntMan.System<CFAdventureSiteSystem>().DeleteLevels(layout.LevelMaps);
            SEntMan.DeleteEntity(map);
        });
    }

    [Test]
    public async Task AFlatRuinStaysFlat()
    {
        var before = 0;
        Task<Entity<MapGridComponent>?> job = default!;

        await Server.WaitPost(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            maps.CreateMap(out var mapId, runMapInit: false);

            // The dungeon atlases a village's hand-mapped buildings come from are maps too, made the first time
            // they are looked at: look first, so they are counted.
            var sites = SEntMan.System<CFAdventureSiteSystem>();
            foreach (var type in ((CFHousesGenerator) SProtoMan.Index(SkyRuinVillage).Generator).Buildings)
            {
                sites.PrefabRooms(type.PrefabTag);
            }

            before = MapCount();
            job = SEntMan.System<CFAdventureSiteSystem>().BuildRuin(SProtoMan.Index(SkyRuinVillage), 2, 3, mapId);
        });

        for (var i = 0; i < 600 && !job.IsCompleted; i++)
        {
            await Pair.RunTicksSync(5);
        }

        Assert.That(await job, Is.Not.Null, "The ruin builds.");
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapCount(), Is.EqualTo(before), "A ruin is built flat, with no upper levels.");
        });
    }

    /// <summary>
    /// Every stair keeps one tile of floor all round it, on its own storey and round its hole above: no treasure crate
    /// and no dungeon core is set there, on the ground or upstairs. The arrival is one of those tiles.
    /// </summary>
    [Test]
    public async Task NoCrateOrCoreStandsBesideAStair()
    {
        var stairsSeen = 0;
        var cratesSeen = 0;
        var wrong = new List<string>();
        foreach (var seed in RingSeeds)
        {
            var planet = await BuildVillage(seed, mustRaise: false);
            if (planet.Network == null)
                continue;

            await Server.WaitPost(() =>
            {
                var (stairs, crates, bad) = InStairRings(planet);
                stairsSeen += stairs;
                cratesSeen += crates;
                wrong.AddRange(bad.Select(b => $"seed {seed}: {b}"));
                SEntMan.System<CFPlanetSystem>().DeleteDestination(planet.Map, planet.Network);
            });
            await Pair.RunTicksSync(5);
        }

        Assert.That(stairsSeen, Is.GreaterThan(0), "The villages lay stairs.");
        Assert.That(cratesSeen, Is.GreaterThan(0), "The villages have treasure crates.");
        Assert.That(wrong, Is.Empty, $"Nothing stands in a stair's ring: {string.Join(", ", wrong)}");
    }

    /// <summary>
    /// The stairs, the treasure crates and what stands in a stair's ring (crates and the core) on a built village's
    /// levels.
    /// </summary>
    private (int Stairs, int Crates, List<string> Wrong) InStairRings(CFPlanet planet)
    {
        var maps = SEntMan.System<SharedMapSystem>();
        var levels = SEntMan.GetComponent<CFZMapNetworkComponent>(planet.Network!.Value).ZLevels;
        var village = (CFHousesGenerator) SProtoMan.Index(Houses).Generator;

        var stairIds = village.Materials.Where(m => m.Stairs != null).Select(m => m.Stairs!.Value.Id).ToHashSet();
        var crateIds = new HashSet<string> { SProtoMan.Index(Houses).LootCrate.Id };
        foreach (var room in SProtoMan.EnumeratePrototypes<CFSiteRoomPrototype>())
        {
            if (room.LootCrate is { } crate)
                crateIds.Add(crate.Id);
        }

        // Each level's grid: the planet is its own ground grid, an upper level holds one.
        var grids = new Dictionary<int, Entity<MapGridComponent>>();
        foreach (var (depth, map) in levels)
        {
            var uid = depth == 0 ? map : GridsOn(map)[0];
            grids[depth] = (uid, SEntMan.GetComponent<MapGridComponent>(uid));
        }

        Vector2i? TileOf(int depth, EntityUid uid)
        {
            var xform = SEntMan.GetComponent<TransformComponent>(uid);
            if (!grids.TryGetValue(depth, out var grid) || xform.MapUid != levels[depth])
                return null;

            return maps.CoordinatesToTile(grid, grid.Comp, xform.Coordinates);
        }

        // The ring round each stair, on its storey and on the one above, where its hole is.
        var ring = new Dictionary<int, HashSet<Vector2i>>();
        var stairs = 0;
        var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var meta, out _))
        {
            if (meta.EntityPrototype?.ID is not { } id || !stairIds.Contains(id))
                continue;

            foreach (var depth in levels.Keys)
            {
                if (TileOf(depth, uid) is not { } tile)
                    continue;

                stairs++;
                foreach (var level in new[] { depth, depth + 1 })
                {
                    if (!ring.TryGetValue(level, out var set))
                        ring[level] = set = new HashSet<Vector2i>();

                    for (var x = -1; x <= 1; x++)
                    {
                        for (var y = -1; y <= 1; y++)
                        {
                            if (x != 0 || y != 0)
                                set.Add(tile + new Vector2i(x, y));
                        }
                    }
                }
            }
        }

        var crates = 0;
        var wrong = new List<string>();
        query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var meta, out _))
        {
            var isCore = SEntMan.HasComponent<CFDungeonCoreComponent>(uid);
            var isCrate = meta.EntityPrototype?.ID is { } id && crateIds.Contains(id);
            if (!isCore && !isCrate)
                continue;

            foreach (var depth in levels.Keys)
            {
                if (TileOf(depth, uid) is not { } tile)
                    continue;

                if (isCrate)
                    crates++;

                if (ring.TryGetValue(depth, out var set) && set.Contains(tile))
                    wrong.Add($"{(isCore ? "core" : meta.EntityPrototype!.ID)} at {tile} on level {depth}");
            }
        }

        return (stairs, crates, wrong);
    }

    private async Task<CFPlanet> BuildVillage(int seed = VillageSeed, bool mustRaise = true, ProtoId<CFAdventureSitePrototype>? site = null, int level = 2)
    {
        Task<CFPlanet?> job = default!;
        await Server.WaitPost(() =>
            job = SEntMan.System<CFPlanetSystem>().Generate(SProtoMan.Index(Meadow), level, 4, seed, site ?? Houses));
        for (var i = 0; i < 600 && !job.IsCompleted; i++)
        {
            await Pair.RunTicksSync(5);
        }

        Assert.That(job.IsCompleted, "The village finished building.");
        var built = await job;
        Assert.That(built, Is.Not.Null, "The village built.");
        if (mustRaise)
        {
            Assert.That(built!.Value.Network, Is.Not.Null, $"Seed {seed} raises buildings.");

            // The ordinary village also lays a stair, not merely a network of levels. A site of one-storey houses
            // (a named site) raises only roofs and has none.
            if (site == null)
            {
                var stairs = 0;
                var village = (CFHousesGenerator) SProtoMan.Index(Houses).Generator;
                var stairIds = village.Materials.Where(m => m.Stairs != null).Select(m => m.Stairs!.Value.Id).ToHashSet();
                await Server.WaitPost(() =>
                {
                    var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent>();
                    while (query.MoveNext(out _, out var meta))
                    {
                        if (meta.EntityPrototype?.ID is { } id && stairIds.Contains(id))
                            stairs++;
                    }
                });
                Assert.That(stairs, Is.GreaterThan(0), $"Seed {seed} lays a stair.");
            }
        }
        return built.Value;
    }

    /// <summary>A planet map as <see cref="CFPlanetSystem.Generate"/> makes one, with nothing on it yet.</summary>
    private EntityUid PlanetMap(int seed)
    {
        var planet = SProtoMan.Index(Meadow);
        var map = SEntMan.System<SharedMapSystem>().CreateMap(out _);
        SEntMan.System<CFOutdoorsSystem>().ApplySkyWorld(map);
        SEntMan.System<BiomeSystem>().EnsurePlanet(map, SProtoMan.Index(planet.Biome), seed, mapLight: planet.Light);
        return map;
    }

    /// <summary>The monsters on a map with no player in them, inside <paramref name="area"/> if one is given.</summary>
    private List<EntityUid> Monsters(EntityUid map, Box2i? area)
    {
        var monsters = new List<EntityUid>();
        var query = SEntMan.AllEntityQueryEnumerator<CFCombatantComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid != map || SEntMan.HasComponent<ActorComponent>(uid) || SEntMan.HasComponent<CFDungeonCoreComponent>(uid))
                continue;

            var at = SEntMan.System<SharedTransformSystem>().GetWorldPosition(uid);
            if (area is { } box && !box.Contains(new Vector2i((int) System.MathF.Floor(at.X), (int) System.MathF.Floor(at.Y))))
                continue;

            monsters.Add(uid);
        }

        return monsters;
    }

    private List<EntityUid> GridsOn(EntityUid map)
    {
        var grids = new List<EntityUid>();
        var query = SEntMan.AllEntityQueryEnumerator<MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (uid != map && xform.MapUid == map)
                grids.Add(uid);
        }

        return grids;
    }

    /// <summary>How many maps hold an anchored grid, as upper levels do.</summary>
    private int AnchoredLevels()
    {
        var levels = new HashSet<EntityUid>();
        var query = SEntMan.AllEntityQueryEnumerator<CFAnchoredGridComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (!SEntMan.Deleted(uid) && xform.MapUid is { } owner && owner != uid)
                levels.Add(owner);
        }

        return levels.Count;
    }

    private int MapCount()
    {
        var count = 0;
        var query = SEntMan.AllEntityQueryEnumerator<MapComponent>();
        while (query.MoveNext(out _, out _))
        {
            count++;
        }

        return count;
    }

    private List<EntityUid> Ramps(EntityUid map)
    {
        var ramps = new List<EntityUid>();
        var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var meta, out var xform))
        {
            if (xform.MapUid == map && meta.EntityPrototype?.ID.StartsWith("CFZLevelStairsRoof") == true)
                ramps.Add(uid);
        }

        return ramps;
    }

    private IEnumerable<string> TileNames(EntityUid grid)
    {
        var maps = SEntMan.System<SharedMapSystem>();
        var tiles = Server.ResolveDependency<ITileDefinitionManager>();
        foreach (var tile in maps.GetAllTiles(grid, SEntMan.GetComponent<MapGridComponent>(grid)))
        {
            yield return tiles[tile.Tile.TypeId].ID;
        }
    }

    /// <summary>Whether a building stands on the ground tile: a wall on it, or a building's floor.</summary>
    private bool IsBuilding(Entity<MapGridComponent> ground, Vector2i index)
    {
        var maps = SEntMan.System<SharedMapSystem>();
        var tile = maps.GetTileRef(ground, ground.Comp, index).Tile;
        if (tile.IsEmpty)
            return false;

        var id = Server.ResolveDependency<ITileDefinitionManager>()[tile.TypeId].ID;
        if (id.Contains("Planks") || id.Contains("Stonebricks"))
            return true;

        var anchored = maps.GetAnchoredEntities(ground, ground.Comp, index);
        while (anchored.MoveNext(out var uid))
        {
            if (SEntMan.HasComponent<WallComponent>(uid))
                return true;
        }

        return false;
    }
}
