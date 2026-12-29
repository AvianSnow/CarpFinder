using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Algorithms;
using Content.Shared.CF.Cover;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Effects.Areas;
using Content.Shared.Climbing.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Content.Shared.Placeable;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests.CF.Performance;

/// <summary>
/// The shared spatial queries against the slow way of asking the same thing: the engine's rays for sight lines, and a
/// look at every creature there is for who stands where.
/// </summary>
[TestFixture]
[TestOf(typeof(CFSpatialQuerySystem))]
[TestOf(typeof(CFSightLineSystem))]
public sealed class CFAlgorithmsTest : GameTest
{
    private const int WallMask = (int) (CollisionGroup.Impassable | CollisionGroup.HighImpassable | CollisionGroup.MidImpassable);

    public override PoolSettings PoolSettings => new() { Connected = false };

    private SharedTransformSystem Transforms => SEntMan.System<SharedTransformSystem>();
    private CFSpatialQuerySystem Space => SEntMan.System<CFSpatialQuerySystem>();
    private CFSightLineSystem Lines => SEntMan.System<CFSightLineSystem>();

    /// <summary>On a grid as it lies, and on one turned a little, as a moored airship is.</summary>
    [TestCase(0)]
    [TestCase(33)]
    public async Task SightLinesAgreeWithTheEnginesRays(int degrees)
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-3, -3, 4, 4));
        await Server.WaitAssertion(() =>
        {
            Transforms.SetWorldRotation(map.Grid, Angle.FromDegrees(degrees));
            var random = new System.Random(7);
            SEntMan.SpawnAtPosition("WallSolid", map.Local(2, 1));
            SEntMan.SpawnAtPosition("TableWood", map.Local(-2, 1));
            var self = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            SEntMan.SpawnAttachedTo("MobHuman", map.Local(1, -2));

            var seen = new Dictionary<CFCover, int>();
            var between = new List<EntityUid>();
            var bodies = 0;
            for (var i = 0; i < 4000; i++)
            {
                MapCoordinates Spot() => Transforms.ToMapCoordinates(map.Local(0, 0)
                    .Offset(new Vector2(random.NextSingle() * 24f - 12f, random.NextSingle() * 24f - 12f)));

                var from = Spot();
                var to = Spot();
                var expected = SlowCover(from, to.Position, self);
                Assert.That(Lines.Cover(from, to, self, between: between), Is.EqualTo(expected), $"{from} to {to}");
                Assert.That(Lines.HasLineOfEffect(from, to, self), Is.EqualTo(expected != CFCover.Greater), $"{from} to {to}");
                Assert.That(Lines.ClearLine(from, to, self), Is.EqualTo(SlowLine(from, to.Position, self) != CFCover.Greater), $"{from} to {to}");
                if (expected == CFCover.None)
                {
                    var slow = SlowBetween(from, to.Position, self);
                    Assert.That(between, Is.EquivalentTo(slow), $"{from} to {to}");
                    bodies += slow.Count;
                }

                seen[expected] = seen.GetValueOrDefault(expected) + 1;
            }

            Assert.That(seen.Keys, Is.SupersetOf(new[] { CFCover.None, CFCover.Standard, CFCover.Greater }), "Every answer came up.");
            Assert.That(bodies, Is.GreaterThan(0), "Creatures were in the way.");
        });
    }

    [Test]
    public async Task ACircleHoldsWhoeverStandsInIt()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-3, -3, 4, 4));
        await Server.WaitAssertion(() =>
        {
            var random = new System.Random(11);
            for (var i = 0; i < 40; i++)
            {
                SEntMan.SpawnAttachedTo(i % 3 == 0 ? "CFTrainingDummy" : "MobHuman",
                    map.Local(0, 0).Offset(new Vector2(random.NextSingle() * 16f - 8f, random.NextSingle() * 16f - 8f)));
            }

            // On another map, at the very same place.
            SEntMan.System<SharedMapSystem>().CreateMap(out var elsewhere);
            SEntMan.Spawn("MobHuman", new MapCoordinates(Transforms.ToMapCoordinates(map.Local(0, 0)).Position, elsewhere));

            var found = new List<Entity<MobStateComponent>>();
            foreach (var radius in new[] { 0.5f, 1f, 3f, 6f, 12f })
            {
                var center = Transforms.ToMapCoordinates(map.Local(0, 0));
                Space.GetEntitiesInRadius(center, radius, found);
                var expected = Everyone().Where(m => m.At.MapId == center.MapId && (m.At.Position - center.Position).Length() <= radius)
                    .Select(m => m.Uid).Order().ToList();
                Assert.That(found.Select(f => f.Owner), Is.EqualTo(expected), $"Within {radius}, each once, in order.");
            }

            Assert.That(found, Has.Count.GreaterThan(20));
        });
    }

    /// <summary>Areas have always reached into a closet. A creature let out again is found once, where it stands.</summary>
    [Test]
    public async Task ACreatureInAContainerIsFound()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-2, -2, 3, 3));
        await Server.WaitAssertion(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            var crate = SEntMan.SpawnAttachedTo("CrateGenericSteel", map.Local(0, 0));
            var mob = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var inside = containers.EnsureContainer<Container>(crate, "cf-test");
            var found = new List<Entity<MobStateComponent>>();
            var here = Transforms.ToMapCoordinates(map.Local(0, 0));

            Assert.That(containers.Insert(mob, inside));
            Space.GetEntitiesInRadius(here, 1f, found);
            Assert.That(found.Select(f => f.Owner), Is.EqualTo(new[] { mob }));

            Assert.That(containers.Remove(mob, inside));
            Assert.That(SEntMan.HasComponent<CFContainedCreatureComponent>(mob), Is.False);
            Space.GetEntitiesInRadius(here, 1f, found);
            Assert.That(found.Select(f => f.Owner), Is.EqualTo(new[] { mob }));
        });
    }

    [Test]
    public async Task ShapesHoldWhoeverStandsOnTheirTiles()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-3, -3, 4, 4));
        await Server.WaitAssertion(() =>
        {
            var random = new System.Random(5);
            for (var i = 0; i < 40; i++)
            {
                SEntMan.SpawnAttachedTo("MobHuman",
                    map.Local(0, 0).Offset(new Vector2(random.NextSingle() * 12f - 6f, random.NextSingle() * 12f - 6f)));
            }

            var maps = SEntMan.System<SharedMapSystem>();
            var grid = SEntMan.GetComponent<MapGridComponent>(map.Grid);
            var origin = Transforms.ToMapCoordinates(map.Local(0, 0));
            var found = new List<Entity<MobStateComponent>>();
            var hits = 0;
            foreach (var shape in Enum.GetValues<CFAreaShape>())
            {
                foreach (var aimed in new[] { new Vector2i(3, 0), new Vector2i(-2, 3), new Vector2i(-3, -3) })
                {
                    var aim = Transforms.ToMapCoordinates(map.Local(aimed.X, aimed.Y));
                    var tiles = CFAreaGrid.Collect(shape, 30, maps.WorldToLocal(map.Grid, grid, origin.Position),
                        maps.WorldToLocal(map.Grid, grid, aim.Position), grid.TileSize, false);
                    var expected = Everyone()
                        .Where(m => SEntMan.GetComponent<TransformComponent>(m.Uid).GridUid == map.Grid
                                    && tiles.Contains(CFAreaGrid.ToTile(maps.WorldToLocal(map.Grid, grid, m.At.Position), grid.TileSize)))
                        .Select(m => m.Uid).Order().ToList();

                    Space.GetEntitiesInShape(shape, origin, aim, 30, found);
                    Assert.That(found.Select(f => f.Owner), Is.EqualTo(expected), $"{shape} towards {aimed}");
                    hits += found.Count;
                }
            }

            Assert.That(hits, Is.GreaterThan(20));
        });
    }

    /// <summary>
    /// A diagonal line of 60 feet is 12 squares long, 17 tiles as the crow flies. The search used to stop at 15.
    /// </summary>
    [Test]
    public async Task ALongDiagonalLineReachesItsLastSquare()
    {
        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            maps.CreateMap(out var mapId);
            var grid = SEntMan.System<SharedMapSystem>().CreateGridEntity(mapId);
            // The whole square: tiles that only touch at their corners would each become a grid of their own.
            for (var i = 0; i < 14 * 14; i++)
            {
                maps.SetTile(grid, new Vector2i(i % 14, i / 14), new Tile(1));
            }

            EntityUid At(int tile) => SEntMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, tile + 0.5f, tile + 0.5f));
            var user = At(0);
            var last = At(12);
            At(13);
            var hit = SEntMan.System<CFEffectSystem>().CollectArea(user, CFAreaShape.Line, 60, Transforms.GetMapCoordinates(user),
                Transforms.GetMapCoordinates(last), false, false, false, CFTargetFilter.All);
            Assert.That(hit, Is.EqualTo(new[] { last }));
        });
    }

    [Test]
    public async Task CoverSourcesAreTheSolidThingsBesideACreature()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 3, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 1));
            var wall = SEntMan.SpawnAtPosition("WallSolid", map.Local(1, 1));
            var table = SEntMan.SpawnAtPosition("TableWood", map.Local(-1, 0));
            SEntMan.SpawnAtPosition("WallSolid", map.Local(2, 0));

            var found = new List<EntityUid>();
            Space.GetAdjacentCoverSources(hero, found);
            Assert.That(found, Is.EquivalentTo(new[] { wall, table }));
        });
    }

    /// <summary>These run for every Strike, spell and AI decision, so once warm they must leave nothing to collect.</summary>
    [Test]
    public async Task AskingMakesNoGarbage()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-3, -3, 4, 4));
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var foe = SEntMan.SpawnAttachedTo("MobHuman", map.Local(3, 2));
            var here = Transforms.GetMapCoordinates(hero);
            var there = Transforms.GetMapCoordinates(foe);
            var found = new List<Entity<MobStateComponent>>();
            var between = new List<EntityUid>();

            void Quiet(string what, Action ask)
            {
                for (var i = 0; i < 200; i++)
                    ask();
                var before = GC.GetAllocatedBytesForCurrentThread();
                for (var i = 0; i < 1000; i++)
                    ask();
                Assert.That((GC.GetAllocatedBytesForCurrentThread() - before) / 1000, Is.LessThan(8), $"Bytes for one {what}.");
            }

            Quiet("cover", () => Lines.Cover(here, there, hero, foe, between));
            Quiet("line of effect", () => Lines.HasLineOfEffect(here, there, hero, foe));
            Quiet("circle", () => Space.GetEntitiesInRadius(here, 6f, found));
            Quiet("cone", () => Space.GetEntitiesInCone(here, there, 30, found));
            Quiet("line", () => Space.GetEntitiesInLine(here, there, 60, found));
        });
    }

    [Test]
    public void NestedRentalsGetListsOfTheirOwn()
    {
        var pool = new CFBufferPool<int>();
        List<int> first;
        using (var outer = pool.Rent())
        {
            first = outer.List;
            outer.List.Add(1);
            using var inner = pool.Rent();
            Assert.That(inner.List, Is.Not.SameAs(outer.List));
            Assert.That(inner.List, Is.Empty);
        }

        using var again = pool.Rent();
        using var more = pool.Rent();
        Assert.That(new[] { again.List, more.List }, Has.Member(first), "Lists are used again.");
        Assert.That(again.List.Count + more.List.Count, Is.Zero, "And come back empty.");
    }

    #region The slow way

    private IEnumerable<(EntityUid Uid, MapCoordinates At)> Everyone()
    {
        var query = SEntMan.AllEntityQueryEnumerator<MobStateComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            yield return (uid, Transforms.GetMapCoordinates(uid));
        }
    }

    private CFCover SlowCover(MapCoordinates from, Vector2 to, EntityUid self)
    {
        var way = to - from.Position;
        var side = new Vector2(-way.Y, way.X) / way.Length() * 0.3f;
        var rays = new[] { 0f, 1f, -1f }.Select(o => SlowLine(from, to + side * o, self)).ToList();
        if (rays.All(r => r == CFCover.Greater))
            return CFCover.Greater;
        return rays.Any(r => r != CFCover.None) ? CFCover.Standard : CFCover.None;
    }

    private CFCover SlowLine(MapCoordinates from, Vector2 to, EntityUid self)
    {
        var way = to - from.Position;
        var cover = CFCover.None;
        foreach (var hit in SEntMan.System<SharedPhysicsSystem>().IntersectRayWithPredicate(from.MapId,
                     new CollisionRay(from.Position, way / way.Length(), WallMask), way.Length(), uid => uid == self, false))
        {
            if (!SEntMan.HasComponent<ClimbableComponent>(hit.HitEntity) || !SEntMan.HasComponent<PlaceableSurfaceComponent>(hit.HitEntity))
                return CFCover.Greater;
            cover = CFCover.Standard;
        }

        return cover;
    }

    private List<EntityUid> SlowBetween(MapCoordinates from, Vector2 to, EntityUid self)
    {
        var way = to - from.Position;
        return SEntMan.System<SharedPhysicsSystem>().IntersectRayWithPredicate(from.MapId,
                new CollisionRay(from.Position, way / way.Length(), (int) CollisionGroup.BulletImpassable), way.Length(), uid => uid == self, false)
            .Select(h => h.HitEntity).Where(SEntMan.HasComponent<MobStateComponent>).Distinct().ToList();
    }

    #endregion
}
