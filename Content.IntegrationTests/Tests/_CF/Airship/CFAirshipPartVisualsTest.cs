using Content.IntegrationTests.Tests.CF.Adventure;
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Airship;

/// <summary>What a client draws of the airship's parts: their own sprites, not stock's.</summary>
[TestFixture]
public sealed class CFAirshipPartVisualsTest : GameTest
{
    private static readonly Box2i Footprint = new(-4, -2, 5, 3);

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task EachPartIsDrawnWithItsOwnSprite()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        EntityUid helm = default, navigator = default, gravity = default, thruster = default;
        EntityUid leftWing = default, rightWing = default;
        await Server.WaitPost(() =>
        {
            helm = SEntMan.SpawnAttachedTo("CFAirshipConsole", map.Local(-1, 0));
            navigator = SEntMan.SpawnAttachedTo("CFAirshipNavigator", map.Local(0, 0));
            gravity = SEntMan.SpawnAttachedTo("CFAirshipGravity", map.Local(1, 0));
            thruster = SEntMan.SpawnAttachedTo("CFAirshipThruster", map.Local(2, 0));
            leftWing = SEntMan.SpawnAttachedTo("CFAirshipWingLeft", map.Local(-2, 2));
            rightWing = SEntMan.SpawnAttachedTo("CFAirshipWingRight", map.Local(2, 2));
        });
        await Pair.RunTicksSync(30);

        List<string> helmStates = null, navigatorStates = null, gravityStates = null, thrusterStates = null;
        List<string> leftStates = null, rightStates = null;
        await Client.WaitPost(() =>
        {
            helmStates = Shown(helm);
            navigatorStates = Shown(navigator);
            gravityStates = Shown(gravity);
            thrusterStates = Shown(thruster);
            leftStates = Shown(leftWing);
            rightStates = Shown(rightWing);
        });

        Assert.Multiple(() =>
        {
            Assert.That(helmStates, Is.EqualTo(new[] { "base" }), "The helm is the ship's wheel alone.");
            Assert.That(navigatorStates, Is.EqualTo(new[] { "base", "holo", "island" }),
                "The navigator is the map projector: its base, the hologram, and the island on top.");
            Assert.That(gravityStates, Does.Contain("base"), "The gravity engine is the capacitor.");
            Assert.That(thrusterStates, Does.Contain("base"), "The thruster is the crystal engine.");
            Assert.That(leftStates, Is.EqualTo(new[] { "left" }));
            Assert.That(rightStates, Is.EqualTo(new[] { "right" }));
        });
    }

    private List<string> Shown(EntityUid server)
    {
        var sprite = CEntMan.GetComponent<SpriteComponent>(ToClientUid(server));
        return sprite.AllLayers
            .Where(layer => layer.Visible && layer.RsiState.IsValid && layer.Color.A > 0)
            .Select(layer => layer.RsiState.Name)
            .ToList();
    }
}
