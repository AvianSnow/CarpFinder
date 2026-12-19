using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Planet;
using Content.Server.CF.ZLevels.Core;
using Content.Shared.CF.Party;
using Content.Shared.Spawners.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Serialization;

namespace Content.IntegrationTests.Tests.CF.Planet;

/// <summary>
/// What a player is sent as they join the Sky Castle. A game state that does not fit in the engine's unreliable window
/// is never delivered (see "Game states have a size limit" in ss14rules.md), and on a slow line much less than the
/// window is free. Everything near the castle comes in view, a little at a time; the planet's ground is sent to every
/// client whatever it sees, and to one who joins all at once, so it must hold only what is near someone down there.
/// </summary>
[TestFixture]
public sealed class CFSkyCastleStateSizeTest : GameTest
{
    private static readonly Robust.Shared.Prototypes.ProtoId<Content.Shared.Maps.GameMapPrototype> Castle = "CFSkyCastle";

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    /// <summary>Half the view box the engine sends, a little more: <c>net.pvs_priority_range</c> is 32.5 tiles across.</summary>
    private const float ViewRange = 17f;

    /// <summary>What one grid may cost, compressed.</summary>
    private const int GridBudget = 20 * 1024;

    /// <summary>What everything in view of a spawn point may cost together, compressed.</summary>
    private const int ArrivalBudget = 60 * 1024;

    /// <summary>What the planet's ground may cost while nobody is on it, compressed.</summary>
    private const int EmptyGroundBudget = 8 * 1024;

    /// <summary>What the planet's ground may cost with one player down there, compressed.</summary>
    private const int OneVisitGroundBudget = 40 * 1024;

    private EntityUid _castleMap;

    private CFPlanetBelowSystem Planets => SEntMan.System<CFPlanetBelowSystem>();

    private async Task<Entity<CFPlanetBelowComponent>> LoadCastle()
    {
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(Content.Shared.CF.CFCVars.PlanetBelow, true);
            var castle = Server.ProtoMan.Index(Castle);
            SEntMan.System<Content.Shared.GameTicking.GameTicker>().LoadGameMap(castle, out var mapId);
            _castleMap = SEntMan.System<SharedMapSystem>().GetMap(mapId);
            SEntMan.System<SharedMapSystem>().InitializeMap(mapId);
            Server.CfgMan.SetCVar(Content.Shared.CF.CFCVars.PlanetBelow, false);
        });

        await Pair.RunTicksSync(30);

        Entity<CFPlanetBelowComponent> planet = default;
        await Server.WaitPost(() =>
        {
            Assert.That(SEntMan.System<CFZLevelsSystem>().TryGetMapNetwork(_castleMap, out var network));
            var query = SEntMan.AllEntityQueryEnumerator<CFPlanetBelowComponent>();
            while (query.MoveNext(out var uid, out var comp))
            {
                if (comp.Network == network.Owner)
                    planet = (uid, comp);
            }
        });

        Assert.That(planet.Comp, Is.Not.Null, "The castle has a planet below.");
        return planet;
    }

    private async Task Built(Entity<CFPlanetBelowComponent> planet)
    {
        for (var i = 0; i < 4000; i++)
        {
            var busy = false;
            await Server.WaitPost(() => busy = Planets.Busy(planet.Comp));
            if (!busy)
                return;

            await Pair.RunTicksSync(5);
        }

        Assert.Fail("The planet was still being built.");
    }

    private int Ground(Entity<CFPlanetBelowComponent> planet, string title)
    {
        var serializer = Server.ResolveDependency<IRobustSerializer>();
        var size = CFStateSize.Measure(SEntMan, serializer, planet.Comp.SurfaceMap!.Value);
        TestContext.Out.WriteLine($"{title}: the ground {size.Compressed / 1024f:0.0}KB, {size.Tiles} tiles, " +
                                  $"{planet.Comp.Started.Count} regions");
        return size.Compressed;
    }

    [Test]
    public async Task AJoiningPlayerIsSentLittle()
    {
        var planet = await LoadCastle();

        await Server.WaitAssertion(() =>
        {
            Assert.That(Ground(planet, "Round start"), Is.LessThan(EmptyGroundBudget),
                "Nobody is down there, so a player who joins is sent no ground.");

            var serializer = Server.ResolveDependency<IRobustSerializer>();
            var xforms = SEntMan.System<SharedTransformSystem>();
            Assert.That(SEntMan.System<CFZLevelsSystem>().TryGetMapNetwork(_castleMap, out var network));
            var depthOf = network.Comp.ZLevelByEntity;

            // Every grid on the castle's levels and round it: the island, its upper floors, the airships, the ruins.
            var grids = SEntMan.AllEntityQueryEnumerator<MapGridComponent, TransformComponent, MetaDataComponent>();
            while (grids.MoveNext(out var uid, out _, out var xform, out var meta))
            {
                if (xform.MapUid is not { } map || !depthOf.TryGetValue(map, out var depth) || depth < 0)
                    continue;

                var size = CFStateSize.Measure(SEntMan, serializer, uid);
                TestContext.Out.WriteLine($"   {size.Compressed / 1024f,6:0.0}KB depth {depth} {meta.EntityName} " +
                                          $"({size.Tiles} tiles, {size.Fixtures} fixtures)");
                Assert.That(size.Compressed, Is.LessThan(GridBudget), $"{meta.EntityName} is small enough to send.");
            }

            // Everything networked in view of each spawn point, on its level and the levels drawn from there.
            var spawns = SEntMan.AllEntityQueryEnumerator<SpawnPointComponent, TransformComponent>();
            while (spawns.MoveNext(out _, out _, out var spawnXform))
            {
                if (spawnXform.MapUid is not { } spawnMap || !depthOf.TryGetValue(spawnMap, out var spawnDepth))
                    continue;

                var at = xforms.GetWorldPosition(spawnXform);
                var view = Box2.CenteredAround(at, new System.Numerics.Vector2(ViewRange * 2, ViewRange * 2));
                var uids = new List<EntityUid>();
                var all = SEntMan.AllEntityQueryEnumerator<TransformComponent>();
                while (all.MoveNext(out var uid, out var xform))
                {
                    if (xform.MapUid is not { } map || !depthOf.TryGetValue(map, out var depth) ||
                        System.Math.Abs(depth - spawnDepth) > 2 || SEntMan.HasComponent<MapGridComponent>(uid) ||
                        !view.Contains(xforms.GetWorldPosition(xform)))
                    {
                        continue;
                    }

                    uids.Add(uid);
                }

                var compressed = CFStateSize.Compress(CFStateSize.Serialize(SEntMan, serializer, uids));
                TestContext.Out.WriteLine($"   in view at {at}: {uids.Count} entities, {compressed / 1024f:0.0}KB");
                Assert.That(compressed, Is.LessThan(ArrivalBudget), $"What is in view at {at} can be sent.");
            }
        });
    }

    /// <summary>
    /// Someone goes down and comes back up. While down, the ground round them is laid; once nobody is near, it goes
    /// again, so the next player to join is not sent it.
    /// </summary>
    [Test]
    public async Task TheGroundGoesOnceEveryoneIsBackUp()
    {
        var planet = await LoadCastle();
        EntityUid visitor = default;
        await Server.WaitPost(() =>
        {
            planet.Comp.UnloadAfter = System.TimeSpan.FromSeconds(1);
            visitor = SEntMan.SpawnEntity(null, new EntityCoordinates(planet.Comp.SurfaceMap!.Value, new System.Numerics.Vector2(300, 0)));
            SEntMan.AddComponent<CFPlayerCharacterComponent>(visitor);
            Planets.Queue(planet, new System.Numerics.Vector2(300, 0));
        });
        await Built(planet);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Ground(planet, "One player down there"), Is.LessThan(OneVisitGroundBudget),
                "The ground round one player is small enough to send.");
            SEntMan.System<SharedTransformSystem>().SetCoordinates(visitor, new EntityCoordinates(_castleMap, System.Numerics.Vector2.Zero));
        });

        // Two looks ten seconds apart, the wait, and the steps of taking it away.
        for (var i = 0; i < 300; i++)
        {
            var gone = false;
            await Server.WaitPost(() => gone = planet.Comp.Started.Count == 0 && planet.Comp.Unloading.Count == 0);
            if (gone)
                break;

            await Pair.RunTicksSync(10);
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(planet.Comp.Started, Is.Empty, "Every region went once the player was back on the castle.");
            Assert.That(Ground(planet, "Everyone back up"), Is.LessThan(EmptyGroundBudget),
                "So a player who joins now is sent no ground.");
        });
    }
}
