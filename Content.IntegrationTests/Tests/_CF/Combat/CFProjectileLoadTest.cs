using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared.CF;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Factions;
using Content.Shared.Projectiles;
using Robust.Shared;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests.CF.Combat;

/// <summary>Manual local server benchmark. Dummy sessions exercise PVS but have no wire traffic.</summary>
public sealed class CFProjectileLoadTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [Test, Explicit("Manual performance measurement")]
    public async Task CompareProjectileLoad()
    {
        const int ticks = 30;
        var map = await Pair.CreateTestMap();
        var players = new List<ICommonSession>();
        var shooters = new EntityUid[32];
        var bows = new EntityUid[32];
        var targets = new EntityUid[32];
        var arrows = new EntityUid[32];
        EntityCoordinates Lane(int i, int x) => new(map.Grid.Owner, x + 0.5f, 2 * i + 0.5f);
        var path = Path.Combine(Path.GetTempPath(), $"cf-projectile-{Guid.NewGuid():N}.csv");
        TestContext.Progress.WriteLine($"Samples: {path}");
        using var output = new StreamWriter(path) { AutoFlush = true };
        output.WriteLine("players,block,enabled,wave,tick,ms,allocated,gen0,gen1,gen2,hits");
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(CVars.NetTickrate, 60);
            Server.CfgMan.SetCVar(CVars.NetPVS, true);
            Server.CfgMan.SetCVar(CVars.NetPvsAsync, false);
            var tiles = new List<(Vector2i, Tile)>();
            for (var y = -2; y <= 64; y++)
            for (var x = -2; x <= 14; x++)
                tiles.Add((new Vector2i(x, y), map.Tile.Tile));
            SEntMan.System<SharedMapSystem>().SetTiles(map.Grid.Owner, map.Grid.Comp, tiles);
        });
        Assert.That(Server.Timing.TickRate, Is.EqualTo(60));

        foreach (var count in new[] { 8, 32 })
        {
            var old = players.Count;
            players.AddRange(await Server.AddDummySessions(count - old));
            await Server.WaitRunTicks(5);
            await Server.WaitAssertion(() =>
            {
                for (var i = old; i < count; i++)
                {
                    var player = players[i];
                    if (player.Status == SessionStatus.Connected)
                        Server.PlayerMan.JoinGame(player);
                    // The internal dummy session exposes a writable Ping, unlike the read-only interface.
                    player.GetType().GetProperty(nameof(ICommonSession.Ping))!.SetValue(player, (short)100);
                    shooters[i] = SEntMan.SpawnAttachedTo("MobHuman", Lane(i, 0));
                    Server.PlayerMan.SetAttachedEntity(player, shooters[i]);
                    SEntMan.EnsureComponent<CFCombatantComponent>(shooters[i]);
                    SEntMan.EnsureComponent<CFAbilityScoreComponent>(shooters[i]);
                    SEntMan.EnsureComponent<CFActionPoolComponent>(shooters[i]);
                    bows[i] = SEntMan.SpawnAttachedTo("CFLongbow", Lane(i, 0));
                    targets[i] = SEntMan.SpawnAttachedTo("MobHuman", Lane(i, 9));
                    var combat = SEntMan.EnsureComponent<CFCombatantComponent>(targets[i]);
                    combat.MaxHp = combat.CurrentHp = 100000;
                    SEntMan.EnsureComponent<CFAbilityScoreComponent>(targets[i]);
                    SEntMan.EnsureComponent<CFFactionComponent>(targets[i]).Faction = "Monster";
                }
            });
            await Server.WaitRunTicks(30);
            // Warm both paths, then alternate measurement order to reduce drift.
            var modes = new[] { false, true, false, true, true, false, true, false, false, true, false, true, true, false };
            for (var block = 0; block < modes.Length; block++)
            {
                var enabled = modes[block];
                await Server.WaitAssertion(() =>
                {
                    Server.CfgMan.SetCVar(CFCVars.ProjectileCompensation, enabled);
                    Assert.That(players.Count(p => p.Status == SessionStatus.InGame && p.AttachedEntity != null), Is.EqualTo(count));
                    Assert.That(players.All(p => p.Ping == 100), Is.True);
                });
                var waveCount = 10;
                var samples = new (double Ms, long Bytes, int G0, int G1, int G2)[ticks];
                var totalHits = 0;
                for (var wave = 0; wave < waveCount; wave++)
                {
                    await Server.WaitPost(() =>
                    {
                        var gun = SEntMan.System<GunSystem>();
                        for (var i = 0; i < count; i++)
                        {
                            arrows[i] = SEntMan.SpawnAttachedTo("CFArrow", Lane(i, 1));
                            gun.ShootProjectile(arrows[i], Vector2.UnitX, Vector2.Zero, bows[i], shooters[i]);
                        }
                    });
                    for (var tick = 0; tick < ticks; tick++)
                    {
                        // Move laterally across the line of fire. Sample input preparation separately
                        // from the server tick so both modes receive identical position updates.
                        var offset = new Vector2(0, 0.25f * MathF.Sin(tick * MathF.Tau / ticks));
                        await Server.WaitPost(() =>
                        {
                            var transform = SEntMan.System<SharedTransformSystem>();
                            for (var i = 0; i < count; i++)
                                transform.SetCoordinates(targets[i], Lane(i, 9).Offset(offset));
                        });
                        var bytes = GC.GetTotalAllocatedBytes();
                        var g0 = GC.CollectionCount(0);
                        var g1 = GC.CollectionCount(1);
                        var g2 = GC.CollectionCount(2);
                        var start = Stopwatch.GetTimestamp();
                        await Server.WaitRunTicks(1);
                        samples[tick] = (Stopwatch.GetElapsedTime(start).TotalMilliseconds,
                            GC.GetTotalAllocatedBytes() - bytes, GC.CollectionCount(0) - g0,
                            GC.CollectionCount(1) - g1, GC.CollectionCount(2) - g2);
                    }
                    var hits = 0;
                    await Server.WaitPost(() =>
                    {
                        for (var i = 0; i < count; i++)
                        {
                            if (SEntMan.TryGetComponent<EmbeddableProjectileComponent>(arrows[i], out var embedded)
                                && embedded.EmbeddedIntoUid == targets[i])
                                hits++;
                            SEntMan.DeleteEntity(arrows[i]);
                        }
                    });
                    totalHits += hits;
                    if (block < 2)
                        continue;
                    for (var tick = 0; tick < ticks; tick++)
                    {
                        var s = samples[tick];
                        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                            $"{count},{block},{enabled},{wave},{tick},{s.Ms:F6},{s.Bytes},{s.G0},{s.G1},{s.G2},{hits}"));
                    }
                }
                TestContext.Progress.WriteLine($"Players={count} block={block} enabled={enabled} hits={totalHits}/{count * waveCount}");
                Assert.That(totalHits, Is.GreaterThan(0));
            }
        }
    }
}
