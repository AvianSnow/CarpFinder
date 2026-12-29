using Content.Shared.CF.Adventure.Generation;
using Content.Server.CF.Planet;
using Content.IntegrationTests.Tests.CF.Adventure;
using Content.Server.CF.Airship;
using Content.Server.CF.Character;
using Content.Shared.CF.Airship;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Adventure;
using Content.Server.CF.Outdoors;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.CCVar;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Party;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Content.Shared.Decals;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Parallax.Biomes.Layers;
using Content.Shared.Shuttles.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Map.Components;
using Robust.Shared.GameStates;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.CF.Airship;

/// <summary>Planets built for a level, and an airship's voyage there and home.</summary>
[TestFixture]
public sealed class CFAirshipVoyageTest : GameTest
{
    private static readonly ResPath Ship = new("/Maps/_CF/Airships/CFTestAirship.yml");

    private static readonly ProtoId<CFAdventurePrototype> Wolfwood = "Wolfwood";
    private static readonly ProtoId<CFAdventurePrototype> MeadowWarren = "MeadowWarren";

    private static readonly ProtoId<CFAdventurePrototype> Hamlet = "AbandonedHamlet";

    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    /// <summary>An adventure with no world: a flat planet as voyages were built before, for tests of that planet.</summary>
    private const string FlatAdventure = "CFTestFlatAdventure";

    [TestPrototypes]
    private const string Prototypes = @"
- type: adventure
  id: CFTestFlatAdventure
  name: cf-adventure-meadow-warren
  description: cf-adventure-meadow-warren-desc
  level: 2
  planet: Meadow

- type: entity
  parent: MobHuman
  id: CFCrewTestHero
  components:
  - type: CFCombatant
    level: 1
  - type: CFAbilityScore
  - type: CFExperience
  - type: CFPlayerCharacter
  - type: SSDIndicator
    isSSD: false
";

    /// <summary>Every random adventure builds its planet, with a clear pad and creatures that fit its level.</summary>
    [Test]
    public async Task EveryRandomAdventureBuilds()
    {
        var adventures = SProtoMan.EnumeratePrototypes<CFAdventurePrototype>()
            .Where(a => a.Kind == CFAdventureKind.Random)
            .ToList();
        Assert.That(adventures, Is.Not.Empty);

        foreach (var adventure in adventures)
        {
            var level = adventure.Level;
            Task<CFPlanet?> job = default!;
            await Server.WaitPost(() =>
            {
                var site = SProtoMan.Index(adventure.Planet!.Value);
                job = SEntMan.System<CFPlanetSystem>().Generate(site, level, 4, 1234, adventure.Site);
            });
            await TickUntil(() => job.IsCompleted, 600);
            var built = await job;

            await Server.WaitAssertion(() =>
            {
                Assert.That(built, Is.Not.Null, $"{adventure.ID} built.");
                var planet = built!.Value;
                var grid = SEntMan.GetComponent<MapGridComponent>(planet.Map);
                var maps = SEntMan.System<SharedMapSystem>();

                var creatures = new List<int>();
                var query = SEntMan.AllEntityQueryEnumerator<CFCombatantComponent, TransformComponent>();
                while (query.MoveNext(out var uid, out var combat, out var xform))
                {
                    if (xform.MapUid == planet.Map && !SEntMan.HasComponent<CFDungeonCoreComponent>(uid))
                        creatures.Add(combat.Level);
                }

                var cores = new List<EntityUid>();
                var coreQuery = SEntMan.AllEntityQueryEnumerator<CFDungeonCoreComponent, TransformComponent>();
                while (coreQuery.MoveNext(out var uid, out _, out var xform))
                {
                    if (xform.MapUid == planet.Map)
                        cores.Add(uid);
                }

                Assert.Multiple(() =>
                {
                    Assert.That(SEntMan.HasComponent<BiomeComponent>(planet.Map), $"{adventure.ID} has a biome.");
                    Assert.That(maps.GetTileRef(planet.Map, grid, Vector2i.Zero).Tile.IsEmpty, Is.False,
                        $"{adventure.ID} has ground under the landing point.");
                    Assert.That(maps.GetAnchoredEntities(planet.Map, grid, Vector2i.Zero).Any(), Is.False,
                        $"{adventure.ID}'s landing point is clear.");
                    Assert.That(planet.Deepest, Is.Not.EqualTo(planet.Entrance), $"{adventure.ID}'s site has depth.");
                    Assert.That(cores, Has.Count.EqualTo(1), $"{adventure.ID} has one dungeon core.");

                    // The road may bend to come in down a village street, so walk it rather than look halfway.
                    var entrance = maps.CoordinatesToTile(planet.Map, grid, planet.Entrance);
                    Assert.That(CobblesReach(planet.Map, grid, maps, entrance), Is.True,
                        $"{adventure.ID} has a cobblestone road from the landing to the entrance.");
                    Assert.That(cores.Select(c => SEntMan.GetComponent<TransformComponent>(c).Coordinates.Position),
                        Has.Member(planet.Deepest.Position), $"{adventure.ID}'s core is at its deepest point.");
                    Assert.That(creatures, Is.Not.Empty, $"{adventure.ID} has encounters.");
                    Assert.That(creatures, Has.All.InRange(level - 4, level + 4),
                        $"{adventure.ID}'s creatures are within 4 levels of {level}.");
                });

                SEntMan.DeleteEntity(planet.Map);
            });
        }
    }

    /// <summary>
    /// Every adventure with a world builds as a small planet below: a core at its deepest point, creatures on its levels,
    /// and a cobblestone road on the ground from under the landing to the site's way in.
    /// </summary>
    [Test]
    public async Task EveryWorldAdventureBuildsItsWorld()
    {
        var adventures = SProtoMan.EnumeratePrototypes<CFAdventurePrototype>()
            .Where(a => a.Kind == CFAdventureKind.Random && a.World != null)
            .ToList();
        Assert.That(adventures, Has.Count.GreaterThanOrEqualTo(13), "Every generated adventure is a world.");

        foreach (var adventure in adventures)
        {
            Task<CFPlanet?> job = default!;
            await Server.WaitPost(() =>
            {
                var site = SProtoMan.Index(adventure.Planet!.Value);
                job = SEntMan.System<Content.Server.CF.Planet.CFPlanetBelowSystem>().BuildVoyage(adventure, site, 4, 1234);
            });
            await TickUntil(() => job.IsCompleted, 1200);
            var built = await job;

            await Server.WaitAssertion(() =>
            {
                Assert.That(built, Is.Not.Null, $"{adventure.ID} built.");
                var planet = built!.Value;
                Assert.That(planet.Network, Is.Not.Null, $"{adventure.ID}'s levels are linked.");
                var levels = SEntMan.GetComponent<CFZMapNetworkComponent>(planet.Network!.Value).ZLevelByEntity.Keys.ToHashSet();
                var maps = SEntMan.System<SharedMapSystem>();

                var creatures = new List<int>();
                var query = SEntMan.AllEntityQueryEnumerator<CFCombatantComponent, TransformComponent>();
                while (query.MoveNext(out var uid, out var combat, out var xform))
                {
                    if (xform.MapUid is { } map && levels.Contains(map) && !SEntMan.HasComponent<CFDungeonCoreComponent>(uid))
                        creatures.Add(combat.Level);
                }

                var cores = new List<EntityCoordinates>();
                var coreQuery = SEntMan.AllEntityQueryEnumerator<CFDungeonCoreComponent, TransformComponent>();
                while (coreQuery.MoveNext(out _, out _, out var xform))
                {
                    if (xform.MapUid is { } map && levels.Contains(map))
                        cores.Add(xform.Coordinates);
                }

                var surface = planet.Entrance.EntityId;
                var grid = SEntMan.GetComponent<MapGridComponent>(surface);
                var entrance = maps.CoordinatesToTile(surface, grid, planet.Entrance);
                Assert.Multiple(() =>
                {
                    Assert.That(levels, Contains.Item(planet.Map), $"{adventure.ID} arrives on one of its levels.");
                    Assert.That(cores, Has.Count.EqualTo(1), $"{adventure.ID} has one dungeon core.");
                    Assert.That(cores, Has.Member(planet.Deepest), $"{adventure.ID}'s core is at its deepest point.");
                    Assert.That(CobblesReach(surface, grid, maps, entrance), Is.True,
                        $"{adventure.ID} has a cobblestone road from under the landing to its way in.");
                    Assert.That(creatures, Is.Not.Empty, $"{adventure.ID} has encounters.");
                    Assert.That(creatures, Has.All.InRange(adventure.Level - 4, adventure.Level + 4),
                        $"{adventure.ID}'s creatures are within 4 levels of {adventure.Level}.");
                });

                SEntMan.System<CFPlanetSystem>().DeleteDestination(planet.Map, planet.Network);
            });
            await Pair.RunTicksSync(2);
        }
    }

    /// <summary>
    /// In a forest the cobblestone road from the landing pad ends where a dirt trail begins, and the trail leads to the
    /// clearing the dungeon core is in, so a party that keeps to the road and the trail cannot get lost.
    /// </summary>
    [Test]
    public async Task AForestTrailTakesTheRoadOnToTheCore()
    {
        var adventure = SProtoMan.Index(Wolfwood);
        Task<CFPlanet?> job = default!;
        await Server.WaitPost(() =>
        {
            var site = SProtoMan.Index(adventure.Planet!.Value);
            job = SEntMan.System<CFPlanetSystem>().Generate(site, adventure.Level, 4, 4321, adventure.Site);
        });
        await TickUntil(() => job.IsCompleted, 600);
        var built = await job;

        await Server.WaitAssertion(() =>
        {
            Assert.That(built, Is.Not.Null, "The forest built.");
            var planet = built!.Value;
            var grid = SEntMan.GetComponent<MapGridComponent>(planet.Map);
            var maps = SEntMan.System<SharedMapSystem>();
            var core = maps.CoordinatesToTile(planet.Map, grid, planet.Deepest);

            // Walk from the landing point over road and trail only.
            var seen = new HashSet<Vector2i> { Vector2i.Zero };
            var open = new Queue<Vector2i>();
            open.Enqueue(Vector2i.Zero);
            var reached = false;
            var dirt = 0;
            while (open.TryDequeue(out var tile))
            {
                if (Math.Abs(tile.X - core.X) + Math.Abs(tile.Y - core.Y) <= 8)
                {
                    reached = true;
                    break;
                }

                foreach (var step in new[] { new Vector2i(1, 0), new Vector2i(-1, 0), new Vector2i(0, 1), new Vector2i(0, -1) })
                {
                    var next = tile + step;
                    if (seen.Count > 20000 || !seen.Add(next))
                        continue;

                    var name = TileName(maps.GetTileRef(planet.Map, grid, next).Tile);
                    if (name is not ("CFFloorCobblestone" or "CFFloorDirt"))
                        continue;

                    if (name == "CFFloorDirt")
                        dirt++;
                    open.Enqueue(next);
                }
            }

            Assert.Multiple(() =>
            {
                Assert.That(dirt, Is.GreaterThan(50), "There is a dirt trail on from the road.");
                Assert.That(reached, Is.True, "Road and trail lead from the landing point to the core's clearing.");
            });

            SEntMan.DeleteEntity(planet.Map);
        });
    }

    /// <summary>
    /// In a village the cobblestone road from the landing pad comes in down one of its streets, so a party that keeps
    /// to the cobbles walks from the landing point to the well in the square.
    /// </summary>
    [Test]
    public async Task AVillageRoadJoinsItsStreets([Values(4321, 77)] int seed)
    {
        var adventure = SProtoMan.Index(Hamlet);
        Task<CFPlanet?> job = default!;
        await Server.WaitPost(() =>
        {
            var site = SProtoMan.Index(adventure.Planet!.Value);
            job = SEntMan.System<CFPlanetSystem>().Generate(site, adventure.Level, 4, seed, adventure.Site);
        });
        await TickUntil(() => job.IsCompleted, 600);
        var built = await job;

        await Server.WaitAssertion(() =>
        {
            Assert.That(built, Is.Not.Null, "The village built.");
            var planet = built!.Value;
            var grid = SEntMan.GetComponent<MapGridComponent>(planet.Map);
            var maps = SEntMan.System<SharedMapSystem>();
            Assert.That(ReachesWell(planet.Map, grid, maps), Is.True,
                $"Seed {seed}: road and street lead from the landing point to the well.");
            SEntMan.DeleteEntity(planet.Map);
        });
    }

    /// <summary>Whether a walk from the landing point over cobblestone alone reaches <paramref name="target"/>.</summary>
    private bool CobblesReach(EntityUid map, MapGridComponent grid, SharedMapSystem maps, Vector2i target)
    {
        var seen = new HashSet<Vector2i> { Vector2i.Zero };
        var open = new Queue<Vector2i>();
        open.Enqueue(Vector2i.Zero);
        while (open.TryDequeue(out var tile))
        {
            if (tile == target)
                return true;

            foreach (var step in new[] { new Vector2i(1, 0), new Vector2i(-1, 0), new Vector2i(0, 1), new Vector2i(0, -1) })
            {
                var next = tile + step;
                if (seen.Count > 40000 || !seen.Add(next))
                    continue;

                if (TileName(maps.GetTileRef(map, grid, next).Tile) == "CFFloorCobblestone")
                    open.Enqueue(next);
            }
        }

        return false;
    }

    /// <summary>Whether a walk from the landing point over cobblestone alone reaches a tile beside a village's well.</summary>
    private bool ReachesWell(EntityUid map, MapGridComponent grid, SharedMapSystem maps)
    {
        var wells = new HashSet<Vector2i>();
        var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out _, out var meta, out var xform))
        {
            if (xform.MapUid == map && meta.EntityPrototype?.ID == "CFStoneWellBroken")
                wells.Add(maps.CoordinatesToTile(map, grid, xform.Coordinates));
        }

        Assert.That(wells, Is.Not.Empty, "The village has its well.");

        var seen = new HashSet<Vector2i> { Vector2i.Zero };
        var open = new Queue<Vector2i>();
        open.Enqueue(Vector2i.Zero);
        while (open.TryDequeue(out var tile))
        {
            if (wells.Any(w => Math.Abs(w.X - tile.X) + Math.Abs(w.Y - tile.Y) <= 1))
                return true;

            foreach (var step in new[] { new Vector2i(1, 0), new Vector2i(-1, 0), new Vector2i(0, 1), new Vector2i(0, -1) })
            {
                var next = tile + step;
                if (seen.Count > 40000 || !seen.Add(next))
                    continue;

                if (TileName(maps.GetTileRef(map, grid, next).Tile) == "CFFloorCobblestone")
                    open.Enqueue(next);
            }
        }

        return false;
    }

    /// <summary>
    /// The biome grows nothing and lays no decals on the ground kept clear for the landing pad, so each planet strews
    /// its own decals over it: only decals from its set, and none under the site's roof.
    /// </summary>
    [Test]
    public async Task ThePadIsStrewnWithThePlanetsDecals()
    {
        var planets = SProtoMan.EnumeratePrototypes<CFPlanetSitePrototype>().Where(p => p.Decals != null).ToList();
        Assert.That(planets, Is.Not.Empty);

        foreach (var site in planets)
        {
            Task<CFPlanet?> job = default!;
            await Server.WaitPost(() => job = SEntMan.System<CFPlanetSystem>().Generate(site, 2, 4, 77));
            await TickUntil(() => job.IsCompleted, 600);
            var built = await job;

            await Server.WaitAssertion(() =>
            {
                Assert.That(built, Is.Not.Null, $"{site.ID} built.");
                var map = built!.Value.Map;
                var grid = SEntMan.GetComponent<MapGridComponent>(map);
                var roofs = SEntMan.System<SharedRoofSystem>();
                SEntMan.TryGetComponent(map, out RoofComponent roof);
                var set = SProtoMan.Index(site.Decals!.Value).Layers.SelectMany(l => l.Decals).Select(d => d.Id).ToHashSet();

                var onPad = 0;
                var foreign = new List<string>();
                var underRoof = 0;
                var chunks = SEntMan.AllEntityQueryEnumerator<ChunkEntityComponent, DecalChunkComponent>();
                while (chunks.MoveNext(out _, out var chunk, out var decals))
                {
                    if (chunk.Root != map)
                        continue;

                    foreach (var decal in decals.Decals.Values)
                    {
                        var tile = new Vector2i((int) MathF.Round(decal.Coordinates.X), (int) MathF.Round(decal.Coordinates.Y));
                        if (roof != null && roofs.IsRooved((map, grid, roof), tile) && !SProtoMan.Index(SProtoMan.Index(site.Site).Decals!.Value)
                                .Layers.SelectMany(l => l.Decals).Any(d => d.Id == decal.Id))
                            underRoof++;

                        if (Math.Abs(tile.X) >= CFPlanetSystem.LandingRadius || Math.Abs(tile.Y) >= CFPlanetSystem.LandingRadius)
                            continue;

                        onPad++;
                        if (!set.Contains(decal.Id))
                            foreign.Add(decal.Id);
                    }
                }

                Assert.Multiple(() =>
                {
                    Assert.That(onPad, Is.GreaterThan(20), $"{site.ID}'s landing pad is strewn with decals.");
                    Assert.That(foreign, Is.Empty, $"{site.ID}'s pad has only its own decals: {string.Join(", ", foreign.Distinct().Take(5))}");
                    Assert.That(underRoof, Is.Zero, $"{site.ID} lays none of its own under the site's roof.");
                });

                SEntMan.DeleteEntity(map);
            });
        }
    }

    /// <summary>
    /// Every planet's ground is made of CF terrain: CF walls, trees, rocks and plants, with ore in it.
    /// Stock water is the one exception, as CF maps already use it.
    /// </summary>
    [Test]
    public async Task EveryPlanetsGroundIsCFTerrainWithOre()
    {
        await Server.WaitAssertion(() =>
        {
            foreach (var planet in SProtoMan.EnumeratePrototypes<CFPlanetSitePrototype>())
            {
                var entities = new List<string>();
                Collect(SProtoMan.Index(planet.Biome), entities, new HashSet<string>());

                Assert.Multiple(() =>
                {
                    Assert.That(entities, Is.Not.Empty, $"{planet.ID}'s ground has terrain.");
                    Assert.That(entities.Where(e => !e.StartsWith("CF") && e != "FloorWaterEntity"), Is.Empty,
                        $"{planet.ID}'s ground uses only CF terrain.");
                    Assert.That(entities.Any(e => e.EndsWith("Ore")), $"{planet.ID}'s ground has ore.");
                    Assert.That(entities.Any(e => e.StartsWith("CFFloraTree")), $"{planet.ID}'s ground has trees.");
                });
            }
        });
    }

    /// <summary>Every entity a biome template can place, through its nested templates too.</summary>
    private void Collect(BiomeTemplatePrototype template, List<string> entities, HashSet<string> seen)
    {
        if (!seen.Add(template.ID))
            return;

        foreach (var layer in template.Layers)
        {
            switch (layer)
            {
                case BiomeEntityLayer entityLayer:
                    entities.AddRange(entityLayer.Entities.Select(e => e.Id));
                    break;
                case BiomeMetaLayer meta:
                    Collect(SProtoMan.Index(meta.Template), entities, seen);
                    break;
            }
        }
    }

    private string TileName(Tile tile)
    {
        return Server.ResolveDependency<ITileDefinitionManager>()[tile.TypeId].ID;
    }

    /// <summary>Every player-made adventure's map loads, with somewhere for the airship to arrive.</summary>
    [Test]
    public async Task EveryPlayerMadeAdventureLoads()
    {
        var adventures = SProtoMan.EnumeratePrototypes<CFAdventurePrototype>()
            .Where(a => a.Kind == CFAdventureKind.PlayerMade)
            .ToList();
        Assert.That(adventures, Is.Not.Empty);

        foreach (var adventure in adventures)
        {
            await Server.WaitAssertion(() =>
            {
                var loaded = SEntMan.System<CFPlanetSystem>().LoadMade(adventure);
                Assert.That(loaded, Is.Not.Null, $"{adventure.ID} loads.");
                var destination = loaded!.Value;

                if (destination.Landing is { } landing)
                {
                    var grid = SEntMan.GetComponent<MapGridComponent>(destination.Map);
                    var maps = SEntMan.System<SharedMapSystem>();
                    var tile = maps.CoordinatesToTile(destination.Map, grid, landing);
                    Assert.That(maps.GetTileRef(destination.Map, grid, tile).Tile.IsEmpty, Is.False,
                        $"{adventure.ID} has ground where the airship lands.");
                }
                else
                {
                    Assert.That(destination.Beside, Is.Not.Null, $"{adventure.ID} has an island to arrive beside.");
                }

                var floors = 1 + adventure.MapsAbove.Count + adventure.MapsBelow.Count;
                if (floors > 1)
                {
                    Assert.That(destination.Network, Is.Not.Null, $"{adventure.ID}'s floors are linked.");
                    var network = SEntMan.GetComponent<CFZMapNetworkComponent>(destination.Network!.Value);
                    Assert.That(network.ZLevelByEntity, Has.Count.EqualTo(floors), $"{adventure.ID} has all {floors} floors.");
                    Assert.That(network.ZLevelByEntity[destination.Map], Is.Zero, $"{adventure.ID}'s ground is depth 0.");

                    var zLevels = SEntMan.System<CFSharedZLevelsSystem>();
                    Assert.That(zLevels.TryMapUp(destination.Map, out _), Is.EqualTo(adventure.MapsAbove.Count > 0),
                        $"{adventure.ID}'s ground knows the floor above.");
                    Assert.That(zLevels.TryMapDown(destination.Map, out _), Is.EqualTo(adventure.MapsBelow.Count > 0),
                        $"{adventure.ID}'s ground knows the floor below.");
                }

                SEntMan.System<CFPlanetSystem>().DeleteDestination(destination.Map, destination.Network);
            });
        }
    }

    /// <summary>Setting course jumps the airship to a new planet, and returning jumps it home and deletes the planet.</summary>
    [Test]
    public async Task TheAirshipJumpsToAPlanetAndHome()
    {
        await QuickJumps();
        var (navigator, airship, home) = await LoadAirship();

        await Server.WaitPost(() => Pick(navigator, "MeadowWarren"));
        await WaitFor(navigator, CFVoyage.Landed);

        EntityUid planet = default;
        var levels = new List<EntityUid>();
        await Server.WaitAssertion(() =>
        {
            var comp = SEntMan.GetComponent<CFAirshipNavigatorComponent>(navigator);
            planet = comp.Planet!.Value;
            Assert.Multiple(() =>
            {
                Assert.That(comp.Adventure?.Id, Is.EqualTo("MeadowWarren"));
                Assert.That(SEntMan.GetComponent<TransformComponent>(airship).MapUid, Is.EqualTo(planet),
                    "The airship arrives in the world's sky.");
                Assert.That(SEntMan.HasComponent<Content.Server.CF.Planet.CFPlanetBelowComponent>(planet),
                    "The world is a small planet below.");
                Assert.That(comp.Network, Is.Not.Null, "Its levels are linked.");
                levels = SEntMan.GetComponent<CFZMapNetworkComponent>(comp.Network!.Value).ZLevelByEntity.Keys.ToList();
                var layers = SProtoMan.Index(MeadowWarren).World!;
                Assert.That(levels, Has.Count.EqualTo(1 + layers.Above + 1 + layers.Below),
                    "It has sky, its layers above, the ground and its earth below.");
            });
        });

        // Stock holds a shuttle in its FTL cooldown for a moment after it lands.
        await TickUntil(() => !SEntMan.HasComponent<FTLComponent>(airship), 600);

        await Server.WaitPost(() =>
        {
            var message = new CFAirshipNavigatorReturnMessage { Actor = navigator };
            SEntMan.EventBus.RaiseLocalEvent(navigator, message);
        });
        await WaitFor(navigator, CFVoyage.Home);
        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<TransformComponent>(airship).MapUid, Is.EqualTo(home),
                    "The airship is back on the home map.");
                Assert.That(SEntMan.Deleted(planet), "The planet was deleted.");
                Assert.That(levels.Where(l => !SEntMan.Deleted(l)), Is.Empty, "Every level of the world was deleted.");
                Assert.That(SEntMan.GetComponent<CFAirshipNavigatorComponent>(navigator).Planet, Is.Null);
            });
        });
    }

    /// <summary>
    /// Whoever is aboard is the crew, one who climbs on during the jump's countdown included, and whoever is
    /// left behind is not, though all are in the one party every Adventurer starts in.
    /// </summary>
    [Test]
    public async Task TheCrewIsWhoeverIsAboard()
    {
        await QuickJumps();
        var (navigator, airship, home) = await LoadAirship();
        var aboard = new List<EntityUid>();
        EntityUid late = default, left = default;
        var before = new List<EntityUid>();
        await Server.WaitPost(() =>
        {
            var parties = SEntMan.System<CFPartySystem>();
            var transform = SEntMan.System<SharedTransformSystem>();
            var deck = SEntMan.GetComponent<TransformComponent>(navigator).Coordinates;
            var ashore = new EntityCoordinates(home, new Vector2(200, 200));
            for (var i = 0; i < 2; i++)
                aboard.Add(SEntMan.SpawnEntity("CFCrewTestHero", deck));

            late = SEntMan.SpawnEntity("CFCrewTestHero", ashore);
            left = SEntMan.SpawnEntity("CFCrewTestHero", ashore);
            foreach (var hero in aboard.Append(late).Append(left))
                parties.Join(hero, "Adventurers");

            // A level 1 crew of two is sized; a third boards before the jump.
            SEntMan.EventBus.RaiseLocalEvent(navigator, new CFAirshipNavigatorPickMessage("OvergrownHollow") { Actor = aboard[0] });
            Assert.That(SEntMan.GetComponent<CFAirshipNavigatorComponent>(navigator).Voyage, Is.EqualTo(CFVoyage.Outbound), "Ordered, not yet gone.");
            transform.SetCoordinates(late, deck);
            before = Monsters(navigator);
        });
        await WaitFor(navigator, CFVoyage.Landed);

        await Server.WaitAssertion(() =>
        {
            var experience = SEntMan.System<CFExperienceSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(experience.Party(aboard[0]).Size, Is.EqualTo(3));
                Assert.That(experience.Recipients(aboard[0]), Does.Contain(late), "Boarded during the countdown.");
                Assert.That(experience.Recipients(aboard[0]), Does.Not.Contain(left));
                Assert.That(experience.Party(left).Size, Is.EqualTo(1), "Alone ashore is a party of one.");
                Assert.That(before, Is.Not.Empty);
                Assert.That(before.All(SEntMan.Deleted), "The fights made for two are gone.");
                Assert.That(Monsters(navigator), Is.Not.Empty, "Set out again for three.");
            });
        });
    }

    /// <summary>
    /// What a player found: after a voyage to a planet and home, the helm could no longer take the airship up or down
    /// the levels of its home.
    /// </summary>
    [Test]
    public async Task AfterAVoyageTheHelmStillChangesLevel()
    {
        await QuickJumps();
        var (navigator, airship, home) = await LoadAirship();

        await Server.WaitPost(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var levels = SEntMan.System<Content.Server.CF.ZLevels.Core.CFZLevelsSystem>();
            var above = maps.CreateMap(out _);
            var network = levels.CreateMapNetwork();
            Assert.That(levels.TryAddMapsIntoNetwork(network, new Dictionary<EntityUid, int> { [home] = 0, [above] = 1 }));
        });

        await Server.WaitPost(() => Pick(navigator, "MeadowWarren"));
        await WaitFor(navigator, CFVoyage.Landed);
        await TickUntil(() => !SEntMan.HasComponent<FTLComponent>(airship), 600);

        // Home with stock's own cooldown: the ship keeps its FTL component for a minute after it lands.
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(CCVars.FTLCooldown, 60f);
            var message = new CFAirshipNavigatorReturnMessage { Actor = navigator };
            SEntMan.EventBus.RaiseLocalEvent(navigator, message);
        });
        await WaitFor(navigator, CFVoyage.Home);
        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(airship).MapUid, Is.EqualTo(home), "The airship is home.");
            Assert.That(SEntMan.GetComponent<FTLComponent>(airship).State, Is.EqualTo(Content.Shared.Shuttles.Systems.FTLState.Cooldown),
                "It is cooling down after the jump.");
            var began = SEntMan.System<CFAirshipHelmSystem>().TryBegin(navigator, null, true, out var refusal);
            Assert.That(began, $"The helm takes it up a level after the voyage. Refusal: {refusal ?? "none given"}; " +
                $"climbing {SEntMan.HasComponent<CFAirshipClimbComponent>(airship)}, ftl {SEntMan.HasComponent<FTLComponent>(airship)}");
        });
    }

    /// <summary>
    /// What used to happen: stock sets a ship down as a static body when it jumps onto a planet, and a climb never
    /// changed that, so a ship that rose a level above a planet could not be steered there.
    /// </summary>
    [Test]
    public async Task AboveAPlanetTheShipCanBeSteered()
    {
        await QuickJumps();
        var (navigator, airship, _) = await LoadAirship();
        var planet = await LandWithALevelAbove(navigator, airship);

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<Robust.Shared.Physics.Components.PhysicsComponent>(airship).BodyType,
                Is.EqualTo(Robust.Shared.Physics.BodyType.Static), "Stock sets the ship down on the planet."));

        await Server.WaitAssertion(() =>
        {
            var began = SEntMan.System<CFAirshipHelmSystem>().TryBegin(navigator, null, true, out var refusal);
            Assert.That(began, $"The helm takes it up off the planet. Refusal: {refusal ?? "none given"}");
        });
        await Pair.RunSeconds(4);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(airship).MapUid, Is.Not.EqualTo(planet),
                "The ship rose a level.");
            Assert.That(SEntMan.GetComponent<Robust.Shared.Physics.Components.PhysicsComponent>(airship).BodyType,
                Is.EqualTo(Robust.Shared.Physics.BodyType.Dynamic), "Above the planet the ship flies again.");
        });
    }

    /// <summary>
    /// What used to happen: the planet's ground is the map's own grid, which counted as floor in the way, so a ship
    /// that rose off a planet could never sink back onto it.
    /// </summary>
    [Test]
    public async Task AShipSinksBackOntoThePlanetAndLands()
    {
        await QuickJumps();
        var (navigator, airship, _) = await LoadAirship();
        var planet = await LandWithALevelAbove(navigator, airship);

        await Server.WaitPost(() => Assert.That(
            SEntMan.System<CFAirshipHelmSystem>().TryBegin(navigator, null, true, out _), "The ship rises."));
        await Pair.RunSeconds(4);

        await Server.WaitAssertion(() =>
        {
            var began = SEntMan.System<CFAirshipHelmSystem>().TryBegin(navigator, null, false, out var refusal);
            Assert.That(began, $"The helm takes it back down onto the planet. Refusal: {refusal ?? "none given"}");
        });
        await Pair.RunSeconds(4);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(airship).MapUid, Is.EqualTo(planet),
                "The ship is back on the planet.");
            Assert.That(SEntMan.GetComponent<Robust.Shared.Physics.Components.PhysicsComponent>(airship).BodyType,
                Is.EqualTo(Robust.Shared.Physics.BodyType.Static), "It is set down on the ground, as after a jump.");
        });
    }

    /// <summary>Sails to a planet, waits out the jump's cooldown, and makes sure there is a level above it.</summary>
    private async Task<EntityUid> LandWithALevelAbove(EntityUid navigator, EntityUid airship)
    {
        await Server.WaitPost(() => Pick(navigator, FlatAdventure));
        await WaitFor(navigator, CFVoyage.Landed);
        await TickUntil(() => !SEntMan.HasComponent<FTLComponent>(airship), 600);

        var planet = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            planet = SEntMan.GetComponent<CFAirshipNavigatorComponent>(navigator).Planet!.Value;
            var levels = SEntMan.System<Content.Server.CF.ZLevels.Core.CFZLevelsSystem>();
            if (levels.TryMapOffset(planet, 1, out _))
                return;

            var above = SEntMan.System<SharedMapSystem>().CreateMap(out _);
            SEntMan.System<CFOutdoorsSystem>().ApplySkyWorld(above);
            var network = levels.CreateMapNetwork();
            Assert.That(levels.TryAddMapsIntoNetwork(network, new Dictionary<EntityUid, int> { [planet] = 0, [above] = 1 }),
                "The planet gets a level above it.");
        });

        return planet;
    }

    /// <summary>
    /// What used to happen: the map a ship crosses during a jump had no air, the open deck leaked into it, and the
    /// crew suffocated on the way.
    /// </summary>
    [Test]
    public async Task TheDeckKeepsItsAirDuringTheJump()
    {
        await QuickJumps();
        await Server.WaitPost(() => Server.CfgMan.SetCVar(CCVars.FTLTravelTime, 10f));
        var (navigator, airship, _) = await LoadAirship(sky: true);
        await Pair.RunTicksSync(60);
        await AssertDeckHasAir(airship, "before the jump");

        await Server.WaitPost(() => Pick(navigator, FlatAdventure));
        await TickUntil(() => SEntMan.HasComponent<FTLMapComponent>(SEntMan.GetComponent<TransformComponent>(airship).MapUid), 600);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.HasComponent<FTLMapComponent>(SEntMan.GetComponent<TransformComponent>(airship).MapUid),
                "The airship is on the jump map."));

        await Pair.RunSeconds(8);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.HasComponent<FTLMapComponent>(SEntMan.GetComponent<TransformComponent>(airship).MapUid),
                "The airship is still jumping."));
        await AssertDeckHasAir(airship, "during the jump");

        await WaitFor(navigator, CFVoyage.Landed);
        await Pair.RunTicksSync(60);
        await AssertDeckHasAir(airship, "after landing");
    }

    private async Task AssertDeckHasAir(EntityUid airship, string when)
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.TryGetComponent(airship, out GridAtmosphereComponent air), "The airship has its own air.");
            var floor = 0;
            var thin = new List<Vector2i>();
            foreach (var (indices, tile) in air.Tiles)
            {
                if (tile.Air == null || tile.MapAtmosphere)
                    continue;

                floor++;
                if (tile.Air.GetMoles(Gas.Oxygen) < 15f)
                    thin.Add(indices);
            }

            Assert.That(floor, Is.GreaterThan(0), "The airship has a deck with air on it.");
            Assert.That(thin, Is.Empty, $"Deck with too little oxygen {when}: {string.Join(" ", thin.Take(10))}");
        });
    }

    /// <summary>Setting down on a player-made planet map crushes whatever is anchored under the hull.</summary>
    [Test]
    public async Task LandingOnAPlayerMadeMapClearsTheSpot()
    {
        await QuickJumps();
        var (navigator, airship, _) = await LoadAirship();

        await Server.WaitPost(() => Pick(navigator, "DragonDungeon"));
        await WaitFor(navigator, CFVoyage.Landed);
        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var planet = SEntMan.GetComponent<CFAirshipNavigatorComponent>(navigator).Planet!.Value;
            var maps = SEntMan.System<SharedMapSystem>();
            var ground = SEntMan.GetComponent<MapGridComponent>(planet);
            var hull = SEntMan.GetComponent<MapGridComponent>(airship);
            var matrix = SEntMan.System<SharedTransformSystem>().GetWorldMatrix(airship);

            var left = new List<string>();
            var tiles = maps.GetAllTiles(airship, hull);
            while (tiles.MoveNext(out var tile))
            {
                var centre = Vector2.Transform(new Vector2(tile!.Value.GridIndices.X + 0.5f, tile.Value.GridIndices.Y + 0.5f), matrix);
                var below = maps.WorldToTile(planet, ground, centre);
                foreach (var uid in maps.GetAnchoredEntities(planet, ground, below))
                {
                    if (!SEntMan.IsQueuedForDeletion(uid))
                        left.Add(SEntMan.ToPrettyString(uid).ToString());
                }
            }

            Assert.That(left, Is.Empty, "Nothing is left anchored under the airship.");
        });
    }

    /// <summary>
    /// DragonDungeon has a floor above its ground. Both arrive linked, a creature can move up between them,
    /// and both are deleted when the airship gets home.
    /// </summary>
    [Test]
    public async Task AMultiFloorAdventureLinksItsFloorsAndDeletesThemAll()
    {
        await QuickJumps();
        var (navigator, airship, _) = await LoadAirship();

        await Server.WaitPost(() => Pick(navigator, "DragonDungeon"));
        await WaitFor(navigator, CFVoyage.Landed);

        var floors = new List<EntityUid>();
        EntityUid climber = default;
        EntityUid upstairs = default;
        await Server.WaitPost(() =>
        {
            var comp = SEntMan.GetComponent<CFAirshipNavigatorComponent>(navigator);
            var zLevels = SEntMan.System<CFSharedZLevelsSystem>();
            Assert.That(zLevels.TryMapUp(comp.Planet!.Value, out var above), "The ground has a floor above it.");
            upstairs = above.Owner;
            floors.AddRange(SEntMan.GetComponent<CFZMapNetworkComponent>(comp.Network!.Value).ZLevelByEntity.Keys);

            // Off the airship, on the ground of the adventure, then up one floor as stairs or a ladder would take it.
            var hull = SEntMan.GetComponent<TransformComponent>(airship);
            var ground = new EntityCoordinates(comp.Planet!.Value, SEntMan.System<SharedTransformSystem>().GetWorldPosition(hull) + new Vector2(0f, 20f));
            climber = SEntMan.SpawnAttachedTo("MobHuman", ground);
            Assert.That(zLevels.TryMove(climber, 1), "A creature on the ground can move up a floor.");
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(floors, Has.Count.EqualTo(2), "DragonDungeon arrives with both floors.");
            Assert.That(SEntMan.GetComponent<TransformComponent>(climber).MapUid, Is.EqualTo(upstairs),
                "The creature is on the floor above.");
            SEntMan.DeleteEntity(climber);
        });

        await TickUntil(() => !SEntMan.HasComponent<FTLComponent>(airship), 600);
        await Server.WaitPost(() =>
            SEntMan.EventBus.RaiseLocalEvent(navigator, new CFAirshipNavigatorReturnMessage { Actor = navigator }));
        await WaitFor(navigator, CFVoyage.Home);
        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            foreach (var floor in floors)
            {
                Assert.That(SEntMan.Deleted(floor), $"{floor} was deleted with the adventure.");
            }
        });
    }

    /// <summary>Breaking the dungeon core starts the countdown, and the airship jumps home by itself when it runs out.</summary>
    [Test]
    public async Task BreakingTheCoreSendsTheAirshipHome()
    {
        await QuickJumps();
        var (navigator, airship, home) = await LoadAirship();

        await Server.WaitPost(() => Pick(navigator, "OvergrownHollow"));
        await WaitFor(navigator, CFVoyage.Landed);

        EntityUid planet = default;
        await Server.WaitPost(() =>
        {
            var comp = SEntMan.GetComponent<CFAirshipNavigatorComponent>(navigator);
            comp.ReturnSeconds = 1f;
            planet = comp.Planet!.Value;

            // The core is at the site's deepest point, which may be on a level under the ground.
            var levels = SEntMan.GetComponent<CFZMapNetworkComponent>(comp.Network!.Value).ZLevelByEntity.Keys.ToHashSet();
            EntityUid? core = null;
            var query = SEntMan.AllEntityQueryEnumerator<CFDungeonCoreComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.MapUid is { } map && levels.Contains(map))
                    core = uid;
            }

            Assert.That(core, Is.Not.Null, "The world has a dungeon core.");
            SEntMan.System<CFObjectBreakSystem>().Break(null, core!.Value);
            Assert.That(comp.ReturnAt, Is.Not.Null, "Breaking the core started the countdown.");
        });

        await WaitFor(navigator, CFVoyage.Home);
        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(airship).MapUid, Is.EqualTo(home),
                "The airship went home by itself.");
            Assert.That(SEntMan.Deleted(planet), "The planet was deleted.");
            Assert.That(SEntMan.GetComponent<CFAirshipNavigatorComponent>(navigator).ReturnAt, Is.Null);
        });
    }

    /// <summary>An adventure that does not exist is refused, and nothing is built.</summary>
    [Test]
    public async Task AnUnknownAdventureIsRefused()
    {
        var (navigator, _, _) = await LoadAirship();

        await Server.WaitPost(() =>
        {
            Pick(navigator, "NoSuchAdventure");
        });
        await Pair.RunTicksSync(10);

        await Server.WaitAssertion(() =>
        {
            var comp = SEntMan.GetComponent<CFAirshipNavigatorComponent>(navigator);
            Assert.That(comp.Voyage, Is.EqualTo(CFVoyage.Home));
            Assert.That(comp.Planet, Is.Null);
        });
    }

    /// <summary>A second pick while a voyage is under way is refused.</summary>
    [Test]
    public async Task ASecondPickWhileAwayIsRefused()
    {
        await QuickJumps();
        var (navigator, _, _) = await LoadAirship();

        await Server.WaitPost(() => Pick(navigator, "OvergrownHollow"));
        await WaitFor(navigator, CFVoyage.Landed);

        EntityUid planet = default;
        await Server.WaitPost(() =>
        {
            planet = SEntMan.GetComponent<CFAirshipNavigatorComponent>(navigator).Planet!.Value;
            Pick(navigator, "FrostbittenDen");
        });
        await Pair.RunTicksSync(10);

        await Server.WaitAssertion(() =>
        {
            var comp = SEntMan.GetComponent<CFAirshipNavigatorComponent>(navigator);
            Assert.That(comp.Voyage, Is.EqualTo(CFVoyage.Landed));
            Assert.That(comp.Planet, Is.EqualTo(planet), "No second planet was built.");
            Assert.That(comp.Adventure?.Id, Is.EqualTo("OvergrownHollow"));
        });
    }

    /// <summary>Every monster on any floor of the navigator's adventure.</summary>
    private List<EntityUid> Monsters(EntityUid navigator)
    {
        var comp = SEntMan.GetComponent<CFAirshipNavigatorComponent>(navigator);
        var floors = SEntMan.System<CFAirshipNavigatorSystem>().Floors(comp.Planet!.Value, comp.Network);
        return Monsters(floors);
    }

    private List<EntityUid> Monsters(HashSet<EntityUid> floors)
    {
        var found = new List<EntityUid>();
        var query = SEntMan.AllEntityQueryEnumerator<CFCombatantComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var combat, out var xform))
        {
            if (xform.MapUid is { } map && floors.Contains(map) && combat.DiesAtZeroHp)
                found.Add(uid);
        }

        return found;
    }

    /// <summary>
    /// Every fight of a world is in its muster, whatever floor, cellar or lair it is on: set out again for a crew of
    /// six, none of those made for one is left and there are more of them.
    /// </summary>
    [Test]
    public async Task EveryFightOfAWorldIsSetOutAgainForABiggerCrew(
        [Values("OvergrownHollow", "AbandonedHamlet", "DragonsDescent")] string id)
    {
        var muster = new CFMuster();
        Task<CFPlanet?> job = default!;
        await Server.WaitPost(() =>
        {
            var adventure = SProtoMan.Index<CFAdventurePrototype>(id);
            job = SEntMan.System<CFPlanetBelowSystem>()
                .BuildVoyage(adventure, SProtoMan.Index(adventure.Planet!.Value), 1, 7, queue: false, paced: true,
                    muster: muster);
        });
        await TickUntil(() => job.IsCompleted, 3000);
        var built = await job;

        await Server.WaitAssertion(() =>
        {
            var floors = SEntMan.System<CFAirshipNavigatorSystem>().Floors(built!.Value.Map, built.Value.Network);
            var alone = Monsters(floors);
            muster.Again(1, 6, mob => SEntMan.DeleteEntity(mob));
            var six = Monsters(floors);

            Assert.Multiple(() =>
            {
                Assert.That(alone, Is.Not.Empty);
                Assert.That(alone.Where(m => !SEntMan.Deleted(m)), Is.Empty, "A fight not in the muster.");
                Assert.That(six.Count, Is.GreaterThan(alone.Count * 2));
            });
        });
    }

    /// <summary>
    /// What players found: a ship parked where another had left from, and the one coming home landed inside it. With a
    /// station there it comes in alongside it instead, and with none, in clear sky.
    /// </summary>
    [Test]
    public async Task AShipComingHomeKeepsOutOfOneParkedInItsPlace([Values(false, true)] bool station)
    {
        await QuickJumps();
        var (navigator, airship, home) = await LoadAirship();
        EntityUid floor = default;
        if (station)
            floor = await Station(home, airship);

        var left = await Depart(navigator, airship);
        EntityUid parked = default;
        await Server.WaitPost(() => parked = ParkShip(home, left.Position, left.Rotation));
        await ComeHome(navigator, airship);

        await Server.WaitAssertion(() =>
        {
            var taken = TileSpots(parked);
            var mine = TileSpots(airship);
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<TransformComponent>(airship).MapUid, Is.EqualTo(home));
                Assert.That(mine.Where(t => taken.Contains(t)), Is.Empty, "The two ships overlap.");
                if (!station)
                    return;

                var ground = TileSpots(floor);
                Assert.That(mine.Where(t => ground.Contains(t)), Is.Empty, "The ship is in the station.");
                Assert.That(mine.Any(t => CFSiteTiles.Cardinal.Any(side => ground.Contains(t + side))), Is.True,
                    "It lies flush against the station, so the crew can step off.");
            });
        });
    }

    /// <summary>The dock's console does not call a ship into the place one that is away will come back to.</summary>
    [Test]
    public async Task ADockConsoleHoldsTheBerthOfAShipThatIsAway()
    {
        await QuickJumps();
        var (navigator, airship, home) = await LoadAirship();
        var floor = await Station(home, airship);
        var was = new HashSet<Vector2i>();
        await Server.WaitPost(() => was = TileSpots(airship));
        await Depart(navigator, airship);

        await Server.WaitAssertion(() =>
        {
            var berths = SEntMan.System<CFAirshipBerthSystem>();
            Assert.That(berths.TryLoad(Ship, out var spare, out var scratch));
            var grid = SEntMan.GetComponent<MapGridComponent>(floor);
            var maps = SEntMan.System<SharedMapSystem>();
            var console = was.OrderBy(t => t.X).ThenBy(t => t.Y).First();
            var at = maps.WorldToTile(floor, grid, new Vector2(console.X + 0.5f, console.Y + 0.5f));
            var mapId = SEntMan.GetComponent<TransformComponent>(floor).MapID;

            Assert.That(SEntMan.System<CFAirshipYardSystem>().TryFindBerth((floor, grid), mapId, at, spare!.Value, 40,
                out var position, out var rotation));
            var there = TileSpots(spare.Value, position, rotation);
            Assert.That(there.Where(t => was.Contains(t)), Is.Empty, "A ship was called into another's berth.");
            maps.DeleteMap(scratch);
        });
    }

    /// <summary>A floor along the airship's south side, held still, as a station is.</summary>
    private async Task<EntityUid> Station(EntityUid home, EntityUid airship)
    {
        EntityUid floor = default;
        await Server.WaitPost(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var mapId = SEntMan.GetComponent<MapComponent>(home).MapId;
            var mine = TileSpots(airship);
            var grid = maps.CreateGridEntity(mapId);
            var south = mine.Min(t => t.Y);
            var tiles = new List<(Vector2i, Tile)>();
            var plate = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            for (var x = mine.Min(t => t.X) - 20; x <= mine.Max(t => t.X) + 20; x++)
            {
                for (var y = south - 6; y < south; y++)
                    tiles.Add((new Vector2i(x, y), plate));
            }

            maps.SetTiles(grid, tiles);
            SEntMan.System<CFAnchoredGridSystem>().Anchor(grid);
            floor = grid;
        });
        await Pair.RunTicksSync(5);
        return floor;
    }

    private async Task<(Vector2 Position, Angle Rotation)> Depart(EntityUid navigator, EntityUid airship)
    {
        (Vector2, Angle) left = default;
        await Server.WaitPost(() =>
        {
            var transform = SEntMan.System<SharedTransformSystem>();
            left = (transform.GetWorldPosition(airship), transform.GetWorldRotation(airship));
            Pick(navigator, "MeadowWarren");
        });
        await WaitFor(navigator, CFVoyage.Landed);
        await TickUntil(() => !SEntMan.HasComponent<FTLComponent>(airship), 600);
        return left;
    }

    private async Task ComeHome(EntityUid navigator, EntityUid airship)
    {
        await Server.WaitPost(() =>
            SEntMan.EventBus.RaiseLocalEvent(navigator, new CFAirshipNavigatorReturnMessage { Actor = navigator }));
        await WaitFor(navigator, CFVoyage.Home);
        await Pair.RunTicksSync(5);
    }

    private EntityUid ParkShip(EntityUid home, Vector2 position, Angle rotation)
    {
        var berths = SEntMan.System<CFAirshipBerthSystem>();
        var transform = SEntMan.System<SharedTransformSystem>();
        Assert.That(berths.TryLoad(Ship, out var grid, out var scratch));
        var uid = grid!.Value.Owner;
        transform.SetCoordinates(uid, SEntMan.GetComponent<TransformComponent>(uid), new EntityCoordinates(home, position), rotation);
        SEntMan.System<SharedMapSystem>().DeleteMap(scratch);
        return uid;
    }

    /// <summary>The world tiles the middle of each of a grid's tiles lies in, where it is.</summary>
    private HashSet<Vector2i> TileSpots(EntityUid uid)
    {
        var transform = SEntMan.System<SharedTransformSystem>();
        var grid = SEntMan.GetComponent<MapGridComponent>(uid);
        return TileSpots((uid, grid), transform.GetWorldPosition(uid), transform.GetWorldRotation(uid));
    }

    private HashSet<Vector2i> TileSpots(Entity<MapGridComponent> grid, Vector2 position, Angle rotation)
    {
        var spots = new HashSet<Vector2i>();
        var tiles = SEntMan.System<SharedMapSystem>().GetAllTiles(grid, grid.Comp);
        while (tiles.MoveNext(out var tile))
        {
            var centre = new Vector2(tile.Value.GridIndices.X + 0.5f, tile.Value.GridIndices.Y + 0.5f) * grid.Comp.TileSize;
            var world = position + rotation.RotateVec(centre);
            spots.Add(new Vector2i((int) MathF.Floor(world.X), (int) MathF.Floor(world.Y)));
        }

        return spots;
    }

    private void Pick(EntityUid navigator, string adventure)
    {
        var message = new CFAirshipNavigatorPickMessage(adventure) { Actor = navigator };
        SEntMan.EventBus.RaiseLocalEvent(navigator, message);
    }

    /// <summary>Stock jumps take half a minute and then cool down for a minute; a test has no time for that.</summary>
    private async Task QuickJumps()
    {
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(CCVars.FTLStartupTime, 0.5f);
            Server.CfgMan.SetCVar(CCVars.FTLTravelTime, 1f);
            Server.CfgMan.SetCVar(CCVars.FTLArrivalTime, 0.5f);
            Server.CfgMan.SetCVar(CCVars.FTLCooldown, 0.5f);
        });
    }

    /// <summary>Loads the test airship on a new sky map. Returns its navigator, its grid and the map.</summary>
    /// <param name="sky">The home map gets the sky world's air and void, as a real one has.</param>
    private async Task<(EntityUid Navigator, EntityUid Airship, EntityUid Home)> LoadAirship(bool sky = false)
    {
        EntityUid navigator = default;
        EntityUid airship = default;
        EntityUid home = default;

        await Server.WaitPost(() =>
        {
            home = SEntMan.System<SharedMapSystem>().CreateMap(out var mapId);
            if (sky)
                SEntMan.System<CFOutdoorsSystem>().ApplySkyWorld(home);

            Assert.That(SEntMan.System<MapLoaderSystem>().TryLoadGrid(mapId, Ship, out var grid), $"Failed to load {Ship}");
            airship = grid!.Value;

            var query = SEntMan.AllEntityQueryEnumerator<CFAirshipNavigatorComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.GridUid == airship)
                    navigator = uid;
            }

            Assert.That(navigator, Is.Not.EqualTo(EntityUid.Invalid), "The test airship has a navigator.");
        });

        await Pair.RunTicksSync(5);
        return (navigator, airship, home);
    }

    private async Task WaitFor(EntityUid navigator, CFVoyage voyage)
    {
        await TickUntil(() => SEntMan.GetComponent<CFAirshipNavigatorComponent>(navigator).Voyage == voyage, 600);

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<CFAirshipNavigatorComponent>(navigator).Voyage, Is.EqualTo(voyage),
                $"The voyage reached {voyage}."));
    }

    /// <summary>Runs ticks 5 at a time until <paramref name="done"/>, at most <paramref name="rounds"/> times.</summary>
    private async Task TickUntil(System.Func<bool> done, int rounds)
    {
        for (var i = 0; i < rounds; i++)
        {
            var finished = false;
            await Server.WaitPost(() => finished = done());
            if (finished)
                return;

            await Pair.RunTicksSync(5);
        }
    }
}
