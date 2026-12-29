using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.ZLevels.Flight;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.CF.Magic;

/// <summary>A client draws the wings of a creature that flies for a while, and takes them off again.</summary>
[TestFixture]
[TestOf(typeof(CFBorrowedFlightSystem))]
public sealed class CFBorrowedWingsTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task TheWingsShowWhileItFlies()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        var hero = EntityUid.Invalid;
        await Server.WaitPost(() => hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0)));
        await Pair.RunTicksSync(10);

        var before = 0;
        await Client.WaitPost(() => before = Layers());

        await Server.WaitPost(() => SEntMan.System<CFBorrowedFlightSystem>().Give(hero, 30, 600f, wings: Wings("bat_wings_tone_1", "bat_wings_tone_2")));
        await Pair.RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Layers(), Is.EqualTo(before + 2));
            Assert.That(CEntMan.System<CFCreatureFlightSystem>().CanFly(ToClientUid(hero)));
        });

        // Another pair in its place, and then none.
        await Server.WaitPost(() => SEntMan.System<CFBorrowedFlightSystem>().Give(hero, 30, 600f, wings: Wings("whitescale_harpy")));
        await Pair.RunTicksSync(10);
        await Client.WaitAssertion(() => Assert.That(Layers(), Is.EqualTo(before + 1)));

        await Server.WaitPost(() => SEntMan.System<CFBorrowedFlightSystem>().End(hero));
        await Pair.RunTicksSync(10);
        await Client.WaitAssertion(() => Assert.That(Layers(), Is.EqualTo(before)));

        int Layers() => CEntMan.GetComponent<SpriteComponent>(ToClientUid(hero)).AllLayers.Count();
    }

    private static List<SpriteSpecifier.Rsi> Wings(params string[] states)
    {
        return states.Select(state => new SpriteSpecifier.Rsi(new ResPath("_CF/Effects/borrowed_wings.rsi"), state)).ToList();
    }
}
