using Content.IntegrationTests.Tests.CF.Adventure;
using Content.Server.CF.Airship;
using Content.Shared.CF.Airship;
using System.Collections.Generic;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Adventure;
using Content.Shared.CF.Adventure;
using Content.Shared.Shuttles.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.CF.Airship;

/// <summary>Airship wings push their ship all four ways and turn it, with no power.</summary>
[TestFixture]
public sealed class CFAirshipWingTest : GameTest
{
    private static readonly ResPath Ship = new("/Maps/_CF/Airships/SmallAirShip.yml");

    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [Test]
    public async Task WingsPushEveryWayAndTurnTheShip()
    {
        EntityUid airship = default;
        var wings = new List<EntityUid>();

        await Server.WaitPost(() =>
        {
            // Saved as a map: load it as the airship yard does.
            Assert.That(SEntMan.System<CFAirshipBerthSystem>().TryLoad(Ship, out var grid, out _), $"Failed to load {Ship}");
            airship = grid!.Value;
        });

        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var query = SEntMan.AllEntityQueryEnumerator<CFAirshipWingComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.GridUid == airship)
                    wings.Add(uid);
            }

            Assert.That(wings, Has.Count.GreaterThanOrEqualTo(2), "The small airship has wings.");

            var shuttle = SEntMan.GetComponent<ShuttleComponent>(airship);
            var thrust = SEntMan.GetComponent<CFAirshipWingComponent>(wings[0]).Thrust;
            for (var i = 0; i < 4; i++)
            {
                Assert.That(shuttle.LinearThrust[i], Is.GreaterThanOrEqualTo(thrust * wings.Count),
                    $"The wings push the ship in direction {i}.");
            }

            // The small airship has no gyroscope: only its wings turn it.
            Assert.That(shuttle.AngularThrust, Is.GreaterThan(0f), "The wings turn the ship.");

            var wing = SEntMan.GetComponent<CFAirshipWingComponent>(wings[0]);
            Assert.That(wing.AppliedAngular, Is.GreaterThan(0f));

            var linearBefore = (float[]) shuttle.LinearThrust.Clone();
            var angularBefore = shuttle.AngularThrust;

            SEntMan.System<SharedTransformSystem>().Unanchor(wings[0]);

            for (var i = 0; i < 4; i++)
            {
                Assert.That(shuttle.LinearThrust[i], Is.EqualTo(linearBefore[i] - thrust).Within(1f),
                    $"An unanchored wing stops pushing in direction {i}.");
            }

            // Not an exact amount: the ship's inertia changes with the wing, and with it the other wings' share.
            Assert.That(shuttle.AngularThrust, Is.LessThan(angularBefore), "An unanchored wing stops turning the ship.");
        });
    }
}
