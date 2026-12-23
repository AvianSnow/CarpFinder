using System.Linq;
using Content.Client.CF.Combat;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Combat;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Creatures;

[TestFixture]
[TestOf(typeof(CFFormationVisualsSystem))]
public sealed class CFSwarmVisualsTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task RatSwarmUsesOneTileAndOneVisibleLayer()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        var swarm = EntityUid.Invalid;
        await Server.WaitPost(() => swarm = SEntMan.SpawnAttachedTo("CFMobRatSwarm", map.Local(0, 0)));
        await Pair.RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            var uid = ToClientUid(swarm);
            Assert.That(CEntMan.GetComponent<CFFormationComponent>(uid).Troop, Is.False);
            var visuals = CEntMan.System<CFFormationVisualsSystem>();
            visuals.FrameUpdate(0.016f);
            visuals.FrameUpdate(0.016f);
            var layer = CEntMan.GetComponent<SpriteComponent>(uid).AllLayers.Single(l => l.Visible);
            Assert.That(layer.ActualRsi?.Path.ToString(), Does.EndWith("/rat-swarm.rsi"));
            Assert.That(layer.ActualRsi?.Size, Is.EqualTo(new Vector2i(32, 32)));
            Assert.That(layer.RsiState.Name, Is.EqualTo("rat"));
        });
    }
}
