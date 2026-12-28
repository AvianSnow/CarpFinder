using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Adventure;
using Content.Server.CF.Planet;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Adventure.Generation;
using Content.Shared.CF.Combat;
using Content.Shared.Physics;
using Robust.Shared.Physics;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Adventure;

/// <summary>A cave adventure as it is flown to: where the party comes down, and where the monsters wait.</summary>
[TestFixture]
[TestOf(typeof(CFCaveTunnels))]
public sealed class CFCaveVoyageTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    /// <summary>
    /// A cave walked into from the surface, as on the planet below the Sky Castle, has a way in facing where the party
    /// comes from, and nothing waits at it.
    /// </summary>
    [Test]
    public async Task ACaveWalkedIntoIsOpenAndQuietAtItsMouth(
        [Values(5, 8)] int seed,
        [Values(0, 1, 2, 3)] int side)
    {
        var approach = new[] { new Vector2i(400, 30), new Vector2i(-20, 400), new Vector2i(-400, -10), new Vector2i(25, -400) }[side];
        Task<CFSiteLayout?> job = default!;
        EntityUid gridUid = default;
        await Server.WaitPost(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            maps.CreateMap(out var mapId);
            var grid = maps.CreateGridEntity(mapId);
            gridUid = grid;
            job = SEntMan.System<CFAdventureSiteSystem>()
                .GenerateOn(SProtoMan.Index<CFAdventureSitePrototype>("Cave"), grid, Vector2i.Zero, approach, 1, 4, seed);
        });
        for (var i = 0; i < 1000 && !job.IsCompleted; i++)
            await Pair.RunTicksSync(5);

        var layout = (await job)!.Value;
        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var grid = SEntMan.GetComponent<MapGridComponent>(gridUid);
            var map = SEntMan.GetComponent<TransformComponent>(gridUid).MapUid;

            bool Blocked(Vector2i tile)
            {
                var anchored = maps.GetAnchoredEntities(gridUid, grid, tile);
                while (anchored.MoveNext(out var uid))
                {
                    if (!SEntMan.TryGetComponent<FixturesComponent>(uid.Value, out var fixtures))
                        continue;

                    if (fixtures.Fixtures.Values.Any(f => f.Hard && (f.CollisionLayer & (int) CollisionGroup.Impassable) != 0))
                        return true;
                }

                return false;
            }

            var bounds = layout.Bounds;
            var seen = new HashSet<Vector2i> { layout.Entrance };
            var open = new Queue<Vector2i>();
            open.Enqueue(layout.Entrance);
            var out_ = false;
            while (!out_ && open.TryDequeue(out var tile))
            {
                foreach (var step in CFSiteTiles.Cardinal)
                {
                    var next = tile + step;
                    if (!seen.Add(next) || Blocked(next))
                        continue;

                    out_ |= next.X < bounds.Left - 2 || next.X > bounds.Right + 2
                        || next.Y < bounds.Bottom - 2 || next.Y > bounds.Top + 2;
                    // The way out is straight from the mouth, not the long way through the fights.
                    if ((next - layout.Entrance).Length < 8f)
                        open.Enqueue(next);
                    else if (maps.TryGetTileRef(gridUid, grid, next, out var there) && there.Tile.IsEmpty || !maps.TryGetTileRef(gridUid, grid, next, out _))
                        out_ = true;
                }
            }

            var monsters = new List<Vector2i>();
            var query = SEntMan.EntityQueryEnumerator<CFCombatantComponent, TransformComponent>();
            while (query.MoveNext(out _, out var combat, out var xform))
            {
                if (xform.MapUid == map && combat.DiesAtZeroHp)
                    monsters.Add(maps.TileIndicesFor(gridUid, grid, xform.Coordinates));
            }

            var toward = ((Vector2) layout.Entrance).Normalized();
            Assert.Multiple(() =>
            {
                Assert.That(out_, "The cave has an opening to walk in by.");
                Assert.That(Vector2.Dot(toward, ((Vector2) approach).Normalized()), Is.GreaterThan(0.5f), "It faces the party.");
                Assert.That(monsters.Min(t => (t - layout.Entrance).Length), Is.GreaterThan(12f), "Nothing waits at it.");
            });
        });
    }

    [Test]
    public async Task ThePartyComesDownAwayFromEveryMonsterAndTheyAreSpread([Values(3, 11, 27)] int seed)
    {
        Task<CFPlanet?> job = default!;
        EntityUid sky = default;
        await Server.WaitPost(() =>
        {
            sky = SEntMan.System<SharedMapSystem>().CreateMap(out _);
            var adventure = SProtoMan.Index<CFAdventurePrototype>("OvergrownHollow");
            job = SEntMan.System<CFPlanetBelowSystem>()
                .BuildVoyage(adventure, SProtoMan.Index(adventure.Planet!.Value), 4, seed, paced: true);
        });
        for (var i = 0; i < 3000 && !job.IsCompleted; i++)
            await Pair.RunTicksSync(5);

        var destination = await job;
        Assert.That(destination, Is.Not.Null, "The world was built.");

        await Server.WaitAssertion(() =>
        {
            var world = SEntMan.GetComponent<CFPlanetBelowComponent>(destination!.Value.Map);
            var descent = world.Descents.Single();
            var floor = descent.Floors[0];
            var maps = SEntMan.System<SharedMapSystem>();
            var grid = SEntMan.GetComponent<MapGridComponent>(floor);
            var map = SEntMan.GetComponent<TransformComponent>(floor).MapUid;

            var monsters = new List<Vector2i>();
            var query = SEntMan.EntityQueryEnumerator<CFCombatantComponent, TransformComponent>();
            while (query.MoveNext(out _, out var combat, out var xform))
            {
                if (xform.MapUid == map && combat.DiesAtZeroHp)
                    monsters.Add(maps.TileIndicesFor(floor, grid, xform.Coordinates));
            }

            var nearest = monsters.Min(t => (t - descent.Entry.Tile).Length);
            Assert.Multiple(() =>
            {
                Assert.That(monsters, Has.Count.GreaterThanOrEqualTo(5), "Five fights at least.");
                Assert.That(nearest, Is.GreaterThan(12f), "Nothing waits where the party comes down.");
                Assert.That(monsters.Distinct().Count(), Is.GreaterThan(monsters.Count * 3 / 4), "They do not stand in heaps.");
            });
        });
    }
}
