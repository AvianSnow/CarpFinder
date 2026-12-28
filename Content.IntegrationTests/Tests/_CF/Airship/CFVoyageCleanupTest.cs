using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Airship;
using Content.Server.CF.Planet;
using Content.Shared.Buckle.Components;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Airship;
using Content.Shared.CF.Party;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Shuttles.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.CF.Airship;

/// <summary>
/// A voyage's world goes when nobody is on the voyage any more, whatever became of its airship. Every world left
/// standing is kept in memory and sent to every player who joins.
/// </summary>
[TestFixture]
[TestOf(typeof(CFVoyageCleanupSystem))]
public sealed class CFVoyageCleanupTest : GameTest
{
    private static readonly ResPath Ship = new("/Maps/_CF/Airships/CFTestAirship.yml");
    private static readonly ProtoId<CFAdventurePrototype> Adventure = "Wolfwood";

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private EntityUid _home;
    private EntityUid _ship;
    private Entity<CFAirshipNavigatorComponent> _navigator;

    /// <summary>Every map but the one hyperspace map, which stock makes for the first jump and keeps for the round.</summary>
    private int Maps() => SEntMan.AllEntities<MapComponent>().Count(m => !SEntMan.HasComponent<FTLMapComponent>(m));

    private int Grids() => SEntMan.AllEntities<MapGridComponent>().Count();

    /// <summary>An airship in an empty sky, sent on a voyage and landed there.</summary>
    private async Task<Entity<CFVoyageWorldComponent>> Voyage()
    {
        Task<bool> launch = default!;
        await Server.WaitAssertion(() =>
        {
            _home = SEntMan.System<SharedMapSystem>().CreateMap(out _);
            Assert.That(SEntMan.System<CFAirshipBerthSystem>().TryLoad(Ship, out var grid, out var scratch));
            _ship = grid!.Value.Owner;
            SEntMan.System<SharedTransformSystem>().SetCoordinates(_ship, new EntityCoordinates(_home, 0, 0));
            SEntMan.System<SharedMapSystem>().DeleteMap(scratch);

            var console = SEntMan.AllEntities<CFAirshipNavigatorComponent>()
                .FirstOrDefault(c => SEntMan.GetComponent<TransformComponent>(c).GridUid == _ship);
            if (console.Comp == null)
            {
                var maps = SEntMan.System<SharedMapSystem>();
                var tile = maps.GetAllTiles(_ship, grid.Value.Comp).First().GridIndices;
                var uid = SEntMan.SpawnEntity("CFAirshipNavigator", maps.GridTileToLocal(_ship, grid.Value.Comp, tile));
                console = (uid, SEntMan.GetComponent<CFAirshipNavigatorComponent>(uid));
            }

            _navigator = console;
        });

        await Pair.RunTicksSync(5);
        await Server.WaitPost(() => launch = SEntMan.System<CFAirshipNavigatorSystem>().Launch(_navigator, SProtoMan.Index(Adventure), _navigator));
        for (var i = 0; i < 1000 && !launch.IsCompleted; i++)
            await Pair.RunTicksSync(5);

        Assert.That(await launch, "The airship left.");
        for (var i = 0; i < 1500 && _navigator.Comp.Voyage != CFVoyage.Landed; i++)
            await Pair.RunTicksSync(5);

        Assert.That(_navigator.Comp.Voyage, Is.EqualTo(CFVoyage.Landed), "The airship arrived.");
        var planet = _navigator.Comp.Planet!.Value;
        var world = SEntMan.GetComponent<CFVoyageWorldComponent>(planet);
        world.AbandonAfter = TimeSpan.FromSeconds(1);
        world.FallenAfter = TimeSpan.FromSeconds(1);
        return (planet, world);
    }

    private async Task<EntityUid> Character(EntityCoordinates at)
    {
        EntityUid body = default;
        await Server.WaitPost(() =>
        {
            body = SEntMan.SpawnEntity("MobHuman", at);
            SEntMan.EnsureComponent<CFPlayerCharacterComponent>(body);
        });
        return body;
    }

    private async Task<bool> Gone(EntityUid world, int ticks)
    {
        for (var i = 0; i < ticks / 10 && !SEntMan.Deleted(world); i++)
            await Pair.RunTicksSync(10);

        await Pair.RunTicksSync(5);
        return SEntMan.Deleted(world);
    }

    /// <summary>With its airship destroyed the world stays for whoever is alive there, and goes once they are dead.</summary>
    [Test]
    public async Task AWorldWithNoAirshipGoesOnceNobodyLivesThere()
    {
        var world = await Voyage();
        var body = await Character(new EntityCoordinates(world, 40, 40));
        await Server.WaitPost(() => SEntMan.DeleteEntity(_ship));

        Assert.That(await Gone(world, 600), Is.False, "Someone is still alive there.");

        await Server.WaitPost(() => SEntMan.System<MobStateSystem>().ChangeMobState(body, MobState.Dead));
        Assert.That(await Gone(world, 900), "Nobody is alive there, so the world goes.");
        Assert.Multiple(() =>
        {
            Assert.That(Maps(), Is.EqualTo(1), "Every level of it went, and only the sky it left from is there.");
            Assert.That(Grids(), Is.Zero, "No grid of it is left behind.");
            Assert.That(SEntMan.Deleted(body), Is.False, "The dead are sent home, not deleted with the world.");
            Assert.That(SEntMan.GetComponent<TransformComponent>(body).MapUid, Is.EqualTo(_home));
        });
    }

    /// <summary>Whether a body is buckled in aboard, or on deck with deck on every side of it.</summary>
    private void AssertSafeAboard(EntityUid body, string who)
    {
        var xform = SEntMan.GetComponent<TransformComponent>(body);
        Assert.That(xform.GridUid, Is.EqualTo(_ship), $"{who} is aboard.");
        if (SEntMan.GetComponent<BuckleComponent>(body).Buckled)
            return;

        var maps = SEntMan.System<SharedMapSystem>();
        var grid = SEntMan.GetComponent<MapGridComponent>(_ship);
        var tile = maps.TileIndicesFor(_ship, grid, xform.Coordinates);
        for (var x = -1; x <= 1; x++)
        {
            for (var y = -1; y <= 1; y++)
            {
                Assert.That(maps.TryGetTileRef(_ship, grid, tile + new Vector2i(x, y), out var beside) && !beside.Tile.IsEmpty,
                    $"{who} is not at the edge of the deck.");
            }
        }
    }

    private void Kill(EntityUid body) => SEntMan.System<MobStateSystem>().ChangeMobState(body, MobState.Dead);

    /// <summary>
    /// With every hero dead the airship fetches their bodies from wherever they fell, the ground included, and carries
    /// them home. While one lives it stays.
    /// </summary>
    [Test]
    public async Task TheFallenAreCarriedHome()
    {
        var world = await Voyage();
        var ground = SEntMan.GetComponent<CFPlanetBelowComponent>(world).SurfaceMap!.Value;
        var bodies = new List<EntityUid>
        {
            await Character(new EntityCoordinates(world, 40, 40)),
            await Character(new EntityCoordinates(ground, 0, 0)),
            await Character(new EntityCoordinates(ground, 2, 0)),
        };
        await Server.WaitPost(() =>
        {
            Kill(bodies[0]);
            Kill(bodies[1]);
        });
        await Pair.RunTicksSync(600);
        Assert.That(_navigator.Comp.Voyage, Is.EqualTo(CFVoyage.Landed), "One hero is alive, so the adventure goes on.");

        await Server.WaitPost(() => Kill(bodies[2]));
        Assert.That(await Gone(world, 6000), "The world went.");
        Assert.Multiple(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(_ship).MapUid, Is.EqualTo(_home), "The airship is home.");
            foreach (var body in bodies)
            {
                AssertSafeAboard(body, "Each of the dead");
            }

            Assert.That(bodies.Count(b => SEntMan.GetComponent<BuckleComponent>(b).Buckled), Is.GreaterThan(0), "The seats are used.");
        });
    }

    /// <summary>The living who are not aboard when it leaves are put there too, and get the seats before the dead.</summary>
    [Test]
    public async Task StraysAreSeatedAsTheAirshipLeaves()
    {
        var world = await Voyage();
        var ground = SEntMan.GetComponent<CFPlanetBelowComponent>(world).SurfaceMap!.Value;
        var dead = await Character(new EntityCoordinates(ground, 0, 0));
        var living = await Character(new EntityCoordinates(ground, 2, 0));
        await Server.WaitPost(() => Kill(dead));

        for (var i = 0; i < 200; i++)
        {
            var left = false;
            await Server.WaitPost(() => left = SEntMan.System<CFAirshipNavigatorSystem>().TryReturn(_navigator, null));
            if (left)
                break;
            await Pair.RunTicksSync(10);
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(_navigator.Comp.Voyage, Is.EqualTo(CFVoyage.Returning));
            Assert.That(SEntMan.GetComponent<BuckleComponent>(living).Buckled, "The living hero has a seat.");
            AssertSafeAboard(living, "The living hero");
            AssertSafeAboard(dead, "The dead hero");
        });
    }

    /// <summary>A new body of that prototype with the test's player in it.</summary>
    private async Task<EntityUid> Possessed(string prototype, EntityCoordinates at)
    {
        EntityUid body = default;
        await Server.WaitPost(() =>
        {
            body = SEntMan.SpawnEntity(prototype, at);
            Server.PlayerMan.SetAttachedEntity(Server.PlayerMan.Sessions.Single(), body);
        });
        return body;
    }

    private async Task Leave()
    {
        for (var i = 0; i < 200; i++)
        {
            var left = false;
            await Server.WaitPost(() => left = SEntMan.System<CFAirshipNavigatorSystem>().TryReturn(_navigator, null));
            if (left)
                return;
            await Pair.RunTicksSync(10);
        }
    }

    /// <summary>A player who has taken over a monster after dying is that monster, not one of the crew.</summary>
    [Test]
    public async Task APlayerInAMonsterIsNotBroughtAboard()
    {
        var world = await Voyage();
        var ground = SEntMan.GetComponent<CFPlanetBelowComponent>(world).SurfaceMap!.Value;
        await Character(new EntityCoordinates(ground, 2, 0));
        var monster = await Possessed("CFKoboldWarrior", new EntityCoordinates(ground, 6, 0));

        await Leave();

        await Server.WaitAssertion(() =>
        {
            Assert.That(_navigator.Comp.Voyage, Is.EqualTo(CFVoyage.Returning));
            var xform = SEntMan.GetComponent<TransformComponent>(monster);
            Assert.That(xform.GridUid, Is.Not.EqualTo(_ship), "The monster is not aboard.");
            Assert.That(xform.MapUid, Is.EqualTo(ground), "It is where it was.");
        });
    }

    /// <summary>A ghost watching the adventure still comes along.</summary>
    [Test]
    public async Task AGhostIsBroughtAboard()
    {
        var world = await Voyage();
        var ground = SEntMan.GetComponent<CFPlanetBelowComponent>(world).SurfaceMap!.Value;
        await Character(new EntityCoordinates(ground, 2, 0));
        var ghost = await Possessed("MobObserver", new EntityCoordinates(ground, 6, 0));

        await Leave();

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<TransformComponent>(ghost).GridUid, Is.EqualTo(_ship)));
    }

    /// <summary>As a world goes, a monster with a player in it goes with it, not to where the newcomers arrive.</summary>
    [Test]
    public async Task APlayerInAMonsterIsNotSentHome()
    {
        var world = await Voyage();
        var body = await Character(new EntityCoordinates(world, 40, 40));
        var monster = await Possessed("CFKoboldWarrior", new EntityCoordinates(world, 44, 40));
        await Server.WaitPost(() =>
        {
            SEntMan.DeleteEntity(_ship);
            Kill(body);
        });

        Assert.That(await Gone(world, 900), "The world goes.");
        Assert.That(SEntMan.Deleted(monster), "The monster went with it.");
    }

    /// <summary>Out of time to break the core, the airship takes a living crew home.</summary>
    [Test]
    public async Task OutOfTimeForTheCoreTheAirshipGoesHome()
    {
        var world = await Voyage();
        var body = await Character(new EntityCoordinates(world, 40, 40));
        await Server.WaitAssertion(() =>
        {
            Assert.That(_navigator.Comp.CoreBy, Is.Not.Null, "The time to find the core runs from arriving.");
            _navigator.Comp.CoreBy = TimeSpan.Zero;
        });

        Assert.That(await Gone(world, 6000), "The world went.");
        Assert.Multiple(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(_ship).MapUid, Is.EqualTo(_home));
            AssertSafeAboard(body, "The hero");
        });
    }

    /// <summary>With the airship still there and its crew gone, the airship comes home, ready to go again.</summary>
    [Test]
    public async Task AnAbandonedAirshipComesHome()
    {
        var world = await Voyage();
        Assert.That(await Gone(world, 6000), "The world went.");
        Assert.Multiple(() =>
        {
            Assert.That(SEntMan.Deleted(_ship), Is.False, "The airship did not go with it.");
            Assert.That(SEntMan.GetComponent<TransformComponent>(_ship).MapUid, Is.EqualTo(_home), "It is home.");
            Assert.That(_navigator.Comp.Voyage, Is.EqualTo(CFVoyage.Home), "It can go on another voyage.");
            Assert.That(Grids(), Is.EqualTo(1), "The airship is the only grid left.");
        });
    }
}
