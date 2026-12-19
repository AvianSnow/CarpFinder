using System.Collections.Generic;
using System.IO;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF.Planet;
using Content.Shared.CF.Character;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Station.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Maths;
using Robust.Shared.Serialization;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.Net;

/// <summary>
/// What a fight costs to send: built heroes, monsters and a dragon that breathes, left to fight for a while, with every
/// networked component counted each tick it changes, by the bytes of the state that would go out for it. And what a
/// hero costs to a client that first sees it. Measures only; it fails nothing.
/// </summary>
[TestFixture]
public sealed class CFNetTrafficTest : GameTest
{
    private static readonly Box2i Footprint = new(-6, -3, 7, 4);

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private static readonly string[] Heroes = { "Corwin", "Solenne", "Aldous", "Sylvaine" };

    private static readonly string[] Monsters =
    {
        "CFMobGoblinWarriorMelee", "CFMobGoblinWarriorRanged", "CFMobWolf", "CFMobWolf", "CFMobJuvenileHornedDragon",
    };

    [Test]
    public async Task MeasureAFight()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        var heroes = new List<EntityUid>();

        await Server.WaitPost(() =>
        {
            var prototypes = Server.ProtoMan;
            for (var i = 0; i < Heroes.Length; i++)
            {
                var hero = prototypes.Index<CFPremadeHeroPrototype>(Heroes[i]);
                var profile = CFPremadeHeroes.CreateProfile(prototypes, Server.ResolveDependency<MarkingManager>(), hero);
                profile.EnsureValid(ServerSession!, IoCManager.Instance!);
                var mob = SEntMan.System<StationSpawningSystem>().SpawnPlayerMob(map.Local(-5 + i, 0), hero.Job, profile, null);
                var spawned = new PlayerSpawnCompleteEvent(mob, ServerSession!, hero.Job, false, true, 0, EntityUid.Invalid, profile);
                SEntMan.EventBus.RaiseLocalEvent(mob, spawned, true);
                heroes.Add(mob);
            }

            for (var i = 0; i < Monsters.Length; i++)
            {
                SEntMan.SpawnAtPosition(Monsters[i], map.Local(2 + i, 1));
            }
        });

        await Pair.RunTicksSync(5);

        var serializer = Server.ResolveDependency<IRobustSerializer>();
        await Server.WaitPost(() =>
        {
            var hero = heroes[0];
            var parts = new Dictionary<string, int>();
            var raw = CFStateSize.Serialize(SEntMan, serializer, new[] { hero }, parts);
            TestContext.Out.WriteLine($"== A hero first seen: {CFStateSize.Compress(raw) / 1024f:0.0}KB compressed, " +
                                      $"{raw.Length / 1024f:0.0}KB raw");
            foreach (var (name, size) in parts.OrderByDescending(p => p.Value).Take(15))
            {
                TestContext.Out.WriteLine($"   {size,6} B  {name}");
            }
        });

        // An area spell's tiles: a 20-foot burst is about 50 tiles, each an entity a client is sent whole.
        await Server.WaitPost(() =>
        {
            foreach (var proto in new[] { "CFFillFlame", "CFFillSparks", "CFFillSnowdrift", "CFBreathCloudPoison" })
            {
                var uid = SEntMan.SpawnAtPosition(proto, map.Local(0, 2));
                var size = CFStateSize.Measure(SEntMan, serializer, uid);
                TestContext.Out.WriteLine($"== One tile of {proto}: {size.Compressed} B compressed, {size.Raw} B raw; " +
                                          string.Join(", ", size.ByComponent.OrderByDescending(p => p.Value).Take(4)
                                              .Select(p => $"{p.Key} {p.Value}")));
                SEntMan.DeleteEntity(uid);
            }
        });

        // Each tick, every component changed this tick, and the bytes of the state sent for it since the tick before.
        var bytes = new Dictionary<string, long>();
        var counts = new Dictionary<string, int>();
        var timing = Server.ResolveDependency<IGameTiming>();
        const int ticks = 600;
        var last = GameTick.Zero;
        await Server.WaitPost(() => last = timing.CurTick);
        for (var t = 0; t < ticks; t++)
        {
            await Pair.RunTicksSync(1);
            await Server.WaitPost(() =>
            {
                var now = timing.CurTick;
                var from = last;
                last = now;
                var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent>();
                while (query.MoveNext(out var uid, out _))
                {
                    foreach (var (_, comp) in SEntMan.GetNetComponents(uid))
                    {
                        if (!comp.NetSyncEnabled || comp.LastModifiedTick < from)
                            continue;

                        var state = SEntMan.GetComponentState(SEntMan.EventBus, comp, null, new GameTick(from.Value - 1));
                        if (state == null)
                            continue;

                        using var stream = new MemoryStream();
                        serializer.Serialize(stream, state);
                        var name = SEntMan.ComponentFactory.GetComponentName(comp.GetType());
                        bytes[name] = bytes.GetValueOrDefault(name) + stream.Length;
                        counts[name] = counts.GetValueOrDefault(name) + 1;
                    }
                }
            });
        }

        var seconds = ticks / 30f;
        TestContext.Out.WriteLine($"== Changes over {seconds:0} seconds of a fight, raw bytes a second to each viewer");
        TestContext.Out.WriteLine($"   all: {bytes.Values.Sum() / seconds / 1024f:0.0}KB/s");
        foreach (var (name, total) in bytes.OrderByDescending(p => p.Value).Take(20))
        {
            TestContext.Out.WriteLine($"   {total / seconds,8:0} B/s  {counts[name] / seconds,6:0.0}/s  {total / counts[name],6} B each  {name}");
        }
    }
}
