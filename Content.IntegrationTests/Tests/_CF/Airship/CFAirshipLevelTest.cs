using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF.Adventure;
using Content.Server.CF.Adventure;
using Content.Server.CF.Airship;
using Content.Server.CF.ZLevels.Core;
using Content.Shared.CF.Airship;
using Content.Shared.GameTicking;
using Content.Shared.Maps;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.Shuttles.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Content.IntegrationTests.Tests.CF.Airship;

/// <summary>
/// A helm takes its airship up and down the Sky Castle's levels after a short climb, refuses where it cannot,
/// and caps the ship's speed by the mode chosen.
/// </summary>
[TestFixture]
public sealed class CFAirshipLevelTest : GameTest
{
    private const string Dock = "CFAirshipDock";

    private static readonly ProtoId<GameMapPrototype> Castle = "CFSkyCastle";
    private static readonly ResPath Ship = new("/Maps/_CF/Airships/SmallAirShip.yml");

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task AHelmTakesItsShipUpTheCastlesLevels()
    {
        EntityUid mapUid = default;
        EntityUid first = default;
        EntityUid second = default;
        IReadOnlyList<EntityUid> fromFile = default!;
        var ships = new List<EntityUid>();
        var helms = new Dictionary<EntityUid, EntityUid>();
        EntityUid rider = default;

        await Server.WaitPost(() =>
        {
            var castle = Server.ProtoMan.Index(Castle);
            fromFile = SEntMan.System<GameTicker>().LoadGameMap(castle, out var mapId);
            mapUid = SEntMan.System<SharedMapSystem>().GetMap(mapId);
            SEntMan.System<SharedMapSystem>().InitializeMap(mapId);
        });

        await RunMarked("after loading", 120);

        await Server.WaitAssertion(() =>
        {
            var helm = SEntMan.System<CFAirshipHelmSystem>();
            var levels = SEntMan.System<CFZLevelsSystem>();

            Assert.That(levels.TryMapUp(mapUid, out var above), "There is a level above the island.");
            first = above.Owner;
            Assert.That(levels.TryMapUp(first, out var roof), "There is a level above that.");
            second = roof.Owner;

            var consoles = SEntMan.AllEntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
            while (consoles.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.MapUid != mapUid || xform.GridUid is not { } grid || fromFile.Contains(grid))
                    continue;

                if (helms.TryAdd(grid, uid))
                    ships.Add(grid);
            }

            Assert.That(ships, Has.Count.GreaterThanOrEqualTo(3), "The berths moored airships with helms.");

            // Nothing lies under the island.
            Assert.That(helm.TryBegin(helms[ships[0]], null, false, out var why), Is.False);
            Assert.That(why, Is.EqualTo(CFAirshipHelmSystem.NoneDown));

            // Two ships docked to each other stay where they are.
            var docking = SEntMan.System<DockingSystem>();
            var dockA = SpawnDock(ships[1]);
            var dockB = SpawnDock(ships[2]);
            docking.Dock((dockA, SEntMan.GetComponent<DockingComponent>(dockA)), (dockB, SEntMan.GetComponent<DockingComponent>(dockB)));
            Assert.That(helm.TryBegin(helms[ships[2]], null, true, out why), Is.False);
            Assert.That(why, Is.EqualTo(CFAirshipHelmSystem.Docked));
            docking.Undock((dockA, SEntMan.GetComponent<DockingComponent>(dockA)));

            // Someone stands at the helm of the first ship, and it begins to rise.
            rider = SEntMan.SpawnAttachedTo("MobHuman", OpenDeck(ships[0]));
            Assert.That(SEntMan.GetComponent<TransformComponent>(rider).GridUid, Is.EqualTo(ships[0]), "The rider stands on the deck.");

            // A player in the body: their eyes on the levels above and below are made anew as the map changes,
            // which once crashed the server by adding them to the ship in the middle of its move.
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, rider);
            Assert.That(helm.TryBegin(helms[ships[0]], null, true, out why), $"The moored ship can rise: {why}");
            Assert.That(SEntMan.HasComponent<CFAirshipClimbComponent>(ships[0]));
            Assert.That(SEntMan.GetComponent<ShuttleComponent>(ships[0]).Enabled, Is.False, "Nobody steers a climbing ship.");
            Assert.That(helm.TryBegin(helms[ships[0]], null, true, out _), Is.False, "One climb at a time.");
        });

        await RunMarked("first second of the climb", 30);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(ships[0]).MapUid, Is.EqualTo(mapUid),
                "A second into the climb the ship is still on its level.");
        });

        await RunMarked("seconds 1", 120);

        await Server.WaitAssertion(() =>
        {
            var helm = SEntMan.System<CFAirshipHelmSystem>();
            var xforms = SEntMan.System<SharedTransformSystem>();
            var maps = SEntMan.System<SharedMapSystem>();

            Mark($"block3 start; ship map {SEntMan.GetComponent<TransformComponent>(ships[0]).MapUid} first {first} rider grid {SEntMan.GetComponent<TransformComponent>(rider).GridUid} parent {SEntMan.GetComponent<TransformComponent>(rider).ParentUid} riderMap {SEntMan.GetComponent<TransformComponent>(rider).MapUid}");
            Mark($"climb comp {SEntMan.HasComponent<CFAirshipClimbComponent>(ships[0])}");
            Mark($"enabled {SEntMan.GetComponent<ShuttleComponent>(ships[0]).Enabled}");
            Mark($"rider z {SEntMan.GetComponent<CFZPhysicsComponent>(rider).CurrentZLevel}");
            Mark($"first depth {SEntMan.GetComponent<CFZMapComponent>(first).Depth}");
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<TransformComponent>(ships[0]).MapUid, Is.EqualTo(first), "The ship is a level up.");
                Assert.That(SEntMan.HasComponent<CFAirshipClimbComponent>(ships[0]), Is.False);
                Assert.That(SEntMan.GetComponent<ShuttleComponent>(ships[0]).Enabled, "The helm answers again.");
                Assert.That(SEntMan.GetComponent<TransformComponent>(rider).GridUid, Is.EqualTo(ships[0]), "Its rider came along.");
                Assert.That(SEntMan.GetComponent<CFZPhysicsComponent>(rider).CurrentZLevel,
                    Is.EqualTo(SEntMan.GetComponent<CFZMapComponent>(first).Depth), "And knows which level it is on.");
            });

            // A ship under the upper floor's tiles cannot rise into them.
            Mark("block3 asserts done");
            var floorGrid = LevelGrid(first);
            var floor = SEntMan.GetComponent<MapGridComponent>(floorGrid);
            var tile = maps.GetAllTiles(floorGrid, floor).First().GridIndices;
            Mark("block3 got tile");
            xforms.SetWorldPosition(ships[1], maps.GridTileToWorldPos(floorGrid, floor, tile));
            Mark("block3 moved ship 1");
            Assert.That(helm.TryBegin(helms[ships[1]], null, true, out var why), Is.False);
            Assert.That(why, Is.EqualTo(CFAirshipHelmSystem.BlockedUp));
            Mark("block3 blocked checked");

            Assert.That(helm.TryBegin(helms[ships[0]], null, true, out why), $"The ship can rise to the roof's level: {why}");
        });

        await RunMarked("seconds 2", 120);

        await Server.WaitAssertion(() =>
        {
            var helm = SEntMan.System<CFAirshipHelmSystem>();

            Assert.That(SEntMan.GetComponent<TransformComponent>(ships[0]).MapUid, Is.EqualTo(second), "The ship is on the top level.");
            Assert.That(helm.TryBegin(helms[ships[0]], null, true, out var why), Is.False);
            Assert.That(why, Is.EqualTo(CFAirshipHelmSystem.NoneUp), "Nothing lies above the roof.");
            Assert.That(helm.TryBegin(helms[ships[0]], null, false, out why), $"And it can sink again: {why}");

            // Sinking moves the ship at once: the climb that follows is drawn shrinking back to size on the level below.
            Assert.That(SEntMan.GetComponent<TransformComponent>(ships[0]).MapUid, Is.EqualTo(first),
                "A sinking ship is on the level below at once.");
            Assert.That(SEntMan.HasComponent<CFAirshipClimbComponent>(ships[0]), "Its climb still runs.");
            Assert.That(SEntMan.GetComponent<ShuttleComponent>(ships[0]).Enabled, Is.False, "Nobody steers it meanwhile.");
        });

        await RunMarked("seconds 3", 120);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(ships[0]).MapUid, Is.EqualTo(first), "The ship sank a level.");
            Assert.That(SEntMan.HasComponent<CFAirshipClimbComponent>(ships[0]), Is.False);
            Assert.That(SEntMan.GetComponent<ShuttleComponent>(ships[0]).Enabled, "The helm answers again.");
        });
    }

    [Test]
    public async Task AMapWithNoLevelsRefusesAndTheSpeedModeCapsTheShip()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<CFAirshipBerthSystem>().TryLoad(Ship, out var grid, out var scratch), $"Failed to load {Ship}");
            var ship = grid!.Value.Owner;
            var helm = SEntMan.System<CFAirshipHelmSystem>();

            EntityUid console = default;
            var consoles = SEntMan.AllEntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
            while (consoles.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.GridUid == ship)
                    console = uid;
            }

            Assert.That(console.IsValid(), "The small airship has a helm.");

            Assert.That(helm.TryBegin(console, null, true, out var why), Is.False);
            Assert.That(why, Is.EqualTo(CFAirshipHelmSystem.NoneUp));
            Assert.That(helm.TryBegin(console, null, false, out why), Is.False);
            Assert.That(why, Is.EqualTo(CFAirshipHelmSystem.NoneDown));
            Assert.That(SEntMan.HasComponent<CFAirshipClimbComponent>(ship), Is.False);

            var shuttle = SEntMan.GetComponent<ShuttleComponent>(ship);
            var own = shuttle.BaseMaxLinearVelocity;

            var comp = helm.EnsureHelm(ship);
            Assert.That(comp, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(comp!.Mode, Is.EqualTo(CFAirshipSpeedMode.Cruise), "A ship starts in Cruise.");
                Assert.That(comp.FullSpeed, Is.EqualTo(own));
                Assert.That(shuttle.BaseMaxLinearVelocity, Is.EqualTo(MathF.Min(comp.CruiseSpeed, own)));
            });

            Assert.That(helm.SetMode(ship, CFAirshipSpeedMode.Docking));
            Assert.That(shuttle.BaseMaxLinearVelocity, Is.EqualTo(MathF.Min(comp!.DockingSpeed, own)));

            Assert.That(helm.SetMode(ship, CFAirshipSpeedMode.Full));
            Assert.That(shuttle.BaseMaxLinearVelocity, Is.EqualTo(own), "Full gives the ship its own speed back.");

            Assert.That(helm.SetMode(ship, (CFAirshipSpeedMode) 200), Is.False, "A value that is no mode is ignored.");
            Assert.That(comp.Mode, Is.EqualTo(CFAirshipSpeedMode.Full));
            Assert.That(shuttle.BaseMaxLinearVelocity, Is.EqualTo(own));
        });
    }

    // TEMP-MARK: remove with every Mark call once the hang is found.
    private async Task RunMarked(string what, int ticks)
    {
        Mark($"before {what}");
        try
        {
            await Pair.RunTicksSync(ticks);
        }
        catch (System.Exception e)
        {
            Mark($"THREW in {what}: {e}");
            throw;
        }

        Mark($"after {what}; server alive {Server.IsAlive}, client alive {Client.IsAlive}");
        if (Server.UnhandledException is { } serverDied)
            Mark($"SERVER DIED in {what}: {serverDied}");
        if (Client.UnhandledException is { } clientDied)
            Mark($"CLIENT DIED in {what}: {clientDied}");
        Assert.That(Server.IsAlive && Client.IsAlive, $"An instance died in {what}.");
    }

    private static void Mark(string what)
    {
        // Written to the test's own output: a file path here only existed on one machine.
        TestContext.Progress.WriteLine($"{System.DateTime.Now:HH:mm:ss.fff} {what}");
    }

    /// <summary>A deck tile with nothing anchored on it and deck on all four sides.</summary>
    private EntityCoordinates OpenDeck(EntityUid ship)
    {
        var maps = SEntMan.System<SharedMapSystem>();
        var grid = SEntMan.GetComponent<MapGridComponent>(ship);
        foreach (var tile in maps.GetAllTiles(ship, grid))
        {
            var at = tile.GridIndices;
            var open = !maps.GetAnchoredEntities(ship, grid, at).Any();
            foreach (var side in new[] { Vector2i.Up, Vector2i.Down, Vector2i.Left, Vector2i.Right })
            {
                open &= !maps.GetTileRef(ship, grid, at + side).Tile.IsEmpty;
            }

            if (open)
                return maps.GridTileToLocal(ship, grid, at);
        }

        Assert.Fail("The airship has no open deck.");
        return default;
    }

    private EntityUid SpawnDock(EntityUid ship)
    {
        var maps = SEntMan.System<SharedMapSystem>();
        var grid = SEntMan.GetComponent<MapGridComponent>(ship);
        var tile = maps.GetAllTiles(ship, grid).First().GridIndices;
        return SEntMan.SpawnAttachedTo(Dock, maps.GridTileToLocal(ship, grid, tile));
    }

    /// <summary>The one grid on a level's map, or the map itself when the level is a map that is a grid.</summary>
    private EntityUid LevelGrid(EntityUid map)
    {
        if (SEntMan.HasComponent<MapGridComponent>(map))
            return map;

        var query = SEntMan.AllEntityQueryEnumerator<MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.ParentUid == map)
                return uid;
        }

        Assert.Fail($"{SEntMan.ToPrettyString(map)} holds no grid.");
        return default;
    }
}
