using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Shared.Station.Components;
using Content.Shared.Gravity;
using Content.Shared.Maps;
using Content.Shared.Shuttles.Components;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.CF.Adventure;

/// <summary>
/// The home station is an island grid on a normal sky map, and the company's airship can fly beside it.
/// Stock treats an airship on a map-grid (a planet) as landed, so the station map must never be one.
/// </summary>
[TestFixture]
public sealed class CFSkyStationTest : GameTest
{
    private static readonly ProtoId<GameMapPrototype> Station = "CFSkyStation";
    private static readonly ResPath Ship = new("/Maps/_CF/Airships/CFTestAirship.yml");

    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [Test]
    public async Task TheAirshipFliesBesideTheStation()
    {
        var path = Server.ProtoMan.Index(Station).MapPath;
        Entity<MapComponent>? map = null;
        HashSet<Entity<MapGridComponent>> grids = default!;
        Entity<MapGridComponent>? ship = null;
        var start = Vector2.Zero;

        await Server.WaitPost(() =>
        {
            var loader = SEntMan.System<MapLoaderSystem>();
            var options = new DeserializationOptions { InitializeMaps = true };
            Assert.That(loader.TryLoadMap(path, out map, out grids, options), $"Failed to load {path}");
            Assert.That(loader.TryLoadGrid(map!.Value.Comp.MapId, Ship, out ship, offset: new Vector2(40f, 0f)),
                $"Failed to load {Ship}");
        });

        await Pair.RunTicksSync(30);

        await Server.WaitPost(() =>
        {
            var xforms = SEntMan.System<SharedTransformSystem>();
            start = xforms.GetWorldPosition(ship!.Value);
            SEntMan.System<SharedPhysicsSystem>().SetLinearVelocity(ship.Value, new Vector2(2f, 0f));
        });

        await Pair.RunTicksSync(60);

        await Server.WaitAssertion(() =>
        {
            var station = grids.Count == 1 ? grids.First() : default;
            var body = SEntMan.GetComponent<PhysicsComponent>(ship!.Value);
            var moved = SEntMan.System<SharedTransformSystem>().GetWorldPosition(ship.Value) - start;

            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<MapGridComponent>(map!.Value), Is.False,
                    "The station map is a normal map, not a map-grid.");
                Assert.That(grids, Has.Count.EqualTo(1), "The map holds one island.");
                Assert.That(SEntMan.HasComponent<BecomesStationComponent>(station), "The island becomes the station.");
                Assert.That(SEntMan.HasComponent<ShuttleComponent>(ship.Value), "The airship is a shuttle.");
                Assert.That(body.BodyType, Is.EqualTo(BodyType.Dynamic), "The airship is not switched off.");
                Assert.That(moved.X, Is.GreaterThan(1f), "The airship moved under its own velocity.");
            });
        });
    }

    /// <summary>The airship's helm, gyroscope, thrusters and gravity keep working with every power source on board gone.</summary>
    [Test]
    public async Task AirshipPartsNeedNoPower()
    {
        var thrusters = new List<EntityUid>();
        EntityUid console = default;
        EntityUid grid = default;
        var gravityEngines = 0;

        await Server.WaitPost(() =>
        {
            var mapUid = SEntMan.System<SharedMapSystem>().CreateMap(out var mapId);
            var loader = SEntMan.System<MapLoaderSystem>();
            Assert.That(loader.TryLoadGrid(mapId, Ship, out var ship), $"Failed to load {Ship}");

            grid = ship!.Value;
            var children = SEntMan.GetComponent<TransformComponent>(ship!.Value).ChildEnumerator;
            var power = new List<EntityUid>();
            while (children.MoveNext(out var child))
            {
                var id = SEntMan.GetComponent<MetaDataComponent>(child).EntityPrototype?.ID ?? string.Empty;
                if (id.StartsWith("Generator") || id.StartsWith("SMES") || id.StartsWith("APC")
                    || id.StartsWith("Substation"))
                {
                    power.Add(child);
                }
                else if (id is "CFAirshipThruster" or "CFAirshipGyroscope")
                    thrusters.Add(child);
                else if (id == "CFAirshipConsole")
                    console = child;
                else if (id == "CFAirshipGravity")
                    gravityEngines++;
            }

            Assert.That(power, Is.Not.Empty, "The test airship still carries stock power for its lights.");
            foreach (var uid in power)
            {
                SEntMan.DeleteEntity(uid);
            }
        });

        await Pair.RunTicksSync(30);

        await Server.WaitAssertion(() =>
        {
            Assert.That(thrusters, Has.Count.GreaterThan(1), "The airship has thrusters and a gyroscope.");
            Assert.That(SEntMan.EntityExists(console), "The airship has a helm.");
            Assert.That(gravityEngines, Is.EqualTo(1), "The airship has a gravity engine.");
            Assert.Multiple(() =>
            {
                foreach (var uid in thrusters)
                {
                    var thruster = SEntMan.GetComponent<ThrusterComponent>(uid);
                    Assert.That(thruster.IsOn, $"{SEntMan.ToPrettyString(uid)} is on without power.");
                }

                Assert.That(SEntMan.GetComponent<ApcPowerReceiverComponent>(console).Powered,
                    "The helm counts as powered without power.");
                Assert.That(SEntMan.GetComponent<GravityComponent>(grid).Enabled,
                    "The gravity engine keeps the deck's gravity on without power.");
            });
        });
    }
}
