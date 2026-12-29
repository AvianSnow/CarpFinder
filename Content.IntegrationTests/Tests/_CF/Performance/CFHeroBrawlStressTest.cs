using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime;
using System.Text;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Pair;
using Content.Server.CF.Rest;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.CCVar;
using Content.Shared.CF;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Cover;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Effects.Areas;
using Content.Shared.CF.Party;
using Content.Shared.CF.Spells;
using Content.Shared.CombatMode;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Mobs.Components;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Client.Input;
using Robust.Client.Timing;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Profiling;
using Robust.UnitTesting;
using ClientInstance = Robust.UnitTesting.RobustIntegrationTest.ClientIntegrationInstance;

namespace Content.IntegrationTests.Tests.CF.Performance;

/// <summary>
/// Eight headless clients join a real round on the Sky Castle as premade heroes, are put in the arena with PvP on and a
/// pack of monsters, and fight for a minute of game time: they move, Strike, shoot, cast, aim areas and take cover, by
/// sending the server the same messages a player's client sends. Prints what each entity system and each cover and
/// ability zone cost the server a tick. It measures and does not judge, so it only runs when asked for:
/// <code>
/// CF_BRAWL=1 CF_BRAWL_OUT=brawl.md dotnet test Content.IntegrationTests/Content.IntegrationTests.csproj -c Tools --no-build \
///   --filter "FullyQualifiedName~CFHeroBrawlStressTest"
/// </code>
/// Everything runs inside the test process, so nothing is left behind. Clients only tick while the server's clock is
/// stopped, so they do not blur its times. The network is the test one: packets are serialized but not sent over UDP.
/// </summary>
[TestFixture]
public sealed class CFHeroBrawlStressTest : GameTest
{
    private const int Players = 8;
    private const int Seed = 20261229;
    private const int IdleTicks = 300;
    private const int WarmupTicks = 300;
    private const int FightTicks = 1800;

    /// <summary>A real server runs 30 ticks a second.</summary>
    private const double TickBudgetMs = 1000.0 / 30;

    /// <summary>Melee, shield, bow, gun, bombs, and four kinds of caster.</summary>
    private static readonly string[] Heroes = { "Corwin", "Solenne", "Aldous", "Torvald", "Pitchwick", "Briala", "Ysolde", "Brenna" };

    private static readonly string[] Monsters =
    {
        "CFMobGoblinWarriorMelee", "CFMobGoblinWarriorRanged", "CFMobWolf", "CFMobWolf", "CFGoblinPyro", "CFMobOwlbear",
    };

    private static readonly BoundKeyFunction[] Moves =
    {
        EngineKeyFunctions.MoveUp, EngineKeyFunctions.MoveDown, EngineKeyFunctions.MoveLeft, EngineKeyFunctions.MoveRight,
    };

    public override PoolSettings PoolSettings => new()
    {
        Connected = true, DummyTicker = false, InLobby = true, Dirty = true, ServerSeed = Seed, ClientSeed = Seed,
    };

    /// <summary>One headless client and what its hand on the keyboard is doing.</summary>
    private sealed class Bot
    {
        public required string Hero;
        public required ClientInstance Client;
        public required System.Random Random;
        public BoundKeyFunction? Held;
        public readonly Dictionary<string, int> Sent = new();

        public void Count(string what)
        {
            Sent[what] = Sent.GetValueOrDefault(what) + 1;
        }
    }

    private sealed record Phase(string Name, CFTickProfile Profile, List<double> Ticks, List<long> Bytes, int[] Collections,
        List<double> GcPause, List<double> Jit);

    [Test]
    public async Task EightHeroesBrawl()
    {
        if (Environment.GetEnvironmentVariable("CF_BRAWL") != "1")
            Assert.Ignore("A benchmark. Set CF_BRAWL=1 to run it.");

        var extra = new List<ClientInstance>();
        try
        {
            await Server.WaitPost(() =>
            {
                Server.CfgMan.SetCVar(CCVars.GameMap, "CFSkyCastle");
                Server.CfgMan.SetCVar(CVars.NetPVS, true);
                Server.CfgMan.SetCVar(CCVars.PathfindingEnabled, true);
                Server.CfgMan.SetCVar(CFCVars.GoapSleep, true);
                Server.CfgMan.SetCVar(CFCVars.LightRules, true);
                Server.CfgMan.SetCVar(CVars.ProfBufferSize, 1 << 17);
            });

            var bots = new List<Bot>();
            for (var i = 0; i < Players; i++)
            {
                var client = Client;
                if (i > 0)
                {
                    client = await StartClient(i);
                    extra.Add(client);
                }

                bots.Add(new Bot { Hero = Heroes[i], Client = client, Random = new System.Random(Seed + i) });
            }

            await RunAll(bots, 30);
            var mobs = await JoinAsHeroes(bots);
            var monsters = await SetOut(bots, mobs);
            await RunAll(bots, 60);

            await Server.WaitPost(() => Server.CfgMan.SetCVar(CVars.ProfEnabled, true));
            using var jitted = new CFJitListener();
            var idle = await Measure("Standing still", bots, mobs, IdleTicks, act: false);
            await Fight(bots, mobs, WarmupTicks);
            foreach (var bot in bots)
                bot.Sent.Clear();

            var fight = await Measure("Brawl", bots, mobs, FightTicks, act: true);
            await Server.WaitPost(() => Server.CfgMan.SetCVar(CVars.ProfEnabled, false));
            var micro = await Microbenchmarks(mobs.Concat(monsters).ToList());

            // If a question gets dearer with creatures on another map, it looks at every creature on the server.
            await Crowd(300);
            var crowded = await Microbenchmarks(mobs.Concat(monsters).ToList());

            var report = await Report(bots, mobs, monsters, idle, fight, micro, crowded, jitted);
            TestContext.Out.WriteLine(report);
            if (Environment.GetEnvironmentVariable("CF_BRAWL_OUT") is { Length: > 0 } path)
                await File.WriteAllTextAsync(path, report);

            // A brawl nobody took part in would make a lovely table.
            foreach (var bot in bots)
                Assert.That(bot.Sent.Values.Sum(), Is.GreaterThan(50), $"{bot.Hero} hardly did anything.");
            Assert.That(fight.Profile.Rows["CF.Strike"].TotalCalls, Is.GreaterThan(50), "Strikes were made.");
            Assert.That(fight.Profile.Rows["CF.Cover"].TotalCalls, Is.GreaterThan(50), "Cover was checked.");
            Assert.That(fight.Profile.Rows["CF.CanTakeCover"].TotalCalls, Is.GreaterThan(10), "Heroes took cover.");
            Assert.That(fight.Profile.Rows["CF.ResolveTarget"].TotalCalls, Is.GreaterThan(20), "Spells landed.");
        }
        finally
        {
            foreach (var client in extra)
            {
                client.Stop();
                client.Dispose();
            }
        }
    }

    #region Setting up

    /// <summary>Another client like the pair's own, connected to the same server under a name of its own.</summary>
    private async Task<ClientInstance> StartClient(int index)
    {
        // The pair builds its options in a protected method. Its log handler belongs to its own client.
        var method = typeof(TestPair).GetMethod("ClientOptions", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var options = (RobustIntegrationTest.ClientIntegrationOptions) method.Invoke(Pair, null)!;
        options.OverrideLogHandler = null;
        options.FailureLogLevel = null;

        var client = new ClientInstance(options);
        await client.WaitIdleAsync();
        client.SetConnectTarget(Server);
        await client.WaitPost(() => ((IClientNetManager) client.NetMan).ClientConnect(null!, 0, $"Brawler{index}"));
        for (var i = 0; i < 10; i++)
        {
            await Server.WaitRunTicks(1);
            await client.WaitRunTicks(1);
        }

        Assert.That(client.User, Is.Not.Null, $"Client {index} connected.");
        return client;
    }

    private async Task<List<EntityUid>> JoinAsHeroes(List<Bot> bots)
    {
        var ticker = Server.System<ServerGameTicker>();
        await Server.WaitPost(() =>
        {
            var preferences = Server.ResolveDependency<IServerPreferencesManager>();
            foreach (var bot in bots)
            {
                var hero = Server.ProtoMan.Index<CFPremadeHeroPrototype>(bot.Hero);
                var profile = CFPremadeHeroes.CreateProfile(Server.ProtoMan, Server.ResolveDependency<MarkingManager>(), hero);
                preferences.SetProfile(bot.Client.User!.Value, 0, profile).Wait();
            }

            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });

        await RunAll(bots, 60);
        var mobs = new List<EntityUid>();
        await Server.WaitPost(() =>
        {
            foreach (var bot in bots)
            {
                var user = bot.Client.User!.Value;
                if (ticker.PlayerGameStatuses.GetValueOrDefault(user) == PlayerGameStatus.JoinedGame
                    && Server.PlayerMan.SessionsDict[user].AttachedEntity is { } mob
                    && SEntMan.HasComponent<CFPlayerCharacterComponent>(mob))
                    mobs.Add(mob);
            }
        });

        Assert.That(mobs, Has.Count.EqualTo(Players), "Every client is in the round as its hero.");
        return mobs;
    }

    /// <summary>Puts the heroes in the arena, each for itself with PvP on, and a pack of monsters among them.</summary>
    private async Task<List<EntityUid>> SetOut(List<Bot> bots, List<EntityUid> mobs)
    {
        var arena = await CFDevMap.Load(Pair, new Box2i(-3, -3, 4, 4));
        var monsters = new List<EntityUid>();
        await Server.WaitPost(() =>
        {
            var parties = SEntMan.System<CFPartySystem>();
            var transform = SEntMan.System<SharedTransformSystem>();
            for (var i = 0; i < mobs.Count; i++)
            {
                parties.Leave(mobs[i]);
                parties.SetPvp(mobs[i], true);
                transform.SetCoordinates(mobs[i], arena.Local(i % 4 * 2 - 3, i / 4 * 4 - 2));
                Toughen(mobs[i]);
                SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(mobs[i], true);
            }

            for (var i = 0; i < Monsters.Length; i++)
            {
                var monster = SEntMan.SpawnAttachedTo(Monsters[i], arena.Local(i - 3, 0));
                Toughen(monster);
                monsters.Add(monster);
            }
        });

        await RunAll(bots, 5);
        return monsters;
    }

    /// <summary>Nobody drops, so the fight is as heavy at the end as at the start.</summary>
    private void Toughen(EntityUid uid)
    {
        var combat = SEntMan.GetComponent<CFCombatantComponent>(uid);
        combat.MaxHp = 1_000_000;
        combat.CurrentHp = 1_000_000;
        SEntMan.Dirty(uid, combat);
    }

    #endregion

    #region Running

    private async Task RunAll(List<Bot> bots, int ticks)
    {
        for (var i = 0; i < ticks; i++)
        {
            await Server.WaitRunTicks(1);
            await Task.WhenAll(bots.Select(b => b.Client.WaitRunTicks(1)));
        }
    }

    private async Task Fight(List<Bot> bots, List<EntityUid> mobs, int ticks)
    {
        for (var i = 0; i < ticks; i++)
        {
            await Upkeep(mobs, i);
            await Act(bots, i);
            await RunAll(bots, 1);
        }
    }

    private async Task<Phase> Measure(string name, List<Bot> bots, List<EntityUid> mobs, int ticks, bool act)
    {
        var prof = Server.ResolveDependency<ProfManager>();
        var profile = new CFTickProfile();
        var times = new List<double>(ticks);
        var bytes = new List<long>(ticks);
        var collections = new int[3];
        var pauses = new List<double>(ticks);
        var jits = new List<double>(ticks);
        for (var i = 0; i < ticks; i++)
        {
            if (act)
            {
                await Upkeep(mobs, i);
                await Act(bots, i);
            }

            var allocated = 0L;
            var before = new[] { GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2) };
            var pause = GC.GetTotalPauseDuration();
            var jit = TimeSpan.Zero;
            var messages = 0.0;
            var start = Stopwatch.GetTimestamp();
            await Server.WaitPost(() =>
            {
                // The tick would do this first anyway. Done here it can be timed apart from sending states.
                profile.Begin(prof);
                allocated = GC.GetAllocatedBytesForCurrentThread();
                jit = JitInfo.GetCompilationTime(currentThread: true);
                var begun = Stopwatch.GetTimestamp();
                Server.NetMan.ProcessPackets();
                messages = Stopwatch.GetElapsedTime(begun).TotalMilliseconds;
            });
            await Server.WaitRunTicks(1);
            times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            pauses.Add((GC.GetTotalPauseDuration() - pause).TotalMilliseconds);
            for (var g = 0; g < 3; g++)
                collections[g] += GC.CollectionCount(g) - before[g];

            await Server.WaitPost(() =>
            {
                bytes.Add(GC.GetAllocatedBytesForCurrentThread() - allocated);
                jits.Add((JitInfo.GetCompilationTime(currentThread: true) - jit).TotalMilliseconds);
                profile.EndTick(prof);
            });
            profile.Add("(client messages)", messages);
            var inside = messages + new[] { "Systems", "Events", "QueueDel", "ComponentCull" }
                .Sum(n => profile.Rows.TryGetValue(n, out var row) ? row.Ms[^1] : 0);
            profile.Add("(sending states and the rest)", Math.Max(0, times[^1] - inside));
            await Task.WhenAll(bots.Select(b => b.Client.WaitRunTicks(1)));
        }

        return new Phase(name, profile, times, bytes, collections, pauses, jits);
    }

    /// <summary>Every 10 seconds, between measured ticks, everyone gets their spell slots and Focus Points back.</summary>
    private async Task Upkeep(List<EntityUid> mobs, int tick)
    {
        if (tick % 300 != 0)
            return;

        await Server.WaitPost(() =>
        {
            foreach (var mob in mobs)
                SEntMan.System<CFLongRestSystem>().LongRest(mob);
        });
    }

    private static Task Act(List<Bot> bots, int tick)
    {
        // Players do not press keys on the same tick.
        return Task.WhenAll(bots.Select((bot, i) => (tick + i) % 4 == 0 ? bot.Client.WaitPost(() => Act(bot)) : Task.CompletedTask));
    }

    #endregion

    #region Bots

    private static void Act(Bot bot)
    {
        if (bot.Client.AttachedEntity is not { } me)
            return;

        var entities = bot.Client.EntMan;
        var transform = entities.System<SharedTransformSystem>();
        var here = transform.GetMapCoordinates(me);
        EntityUid? foe = null;
        var nearest = float.MaxValue;
        var query = entities.EntityQueryEnumerator<MobStateComponent, CFCombatantComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out _, out _))
        {
            var there = transform.GetMapCoordinates(uid);
            if (uid == me || there.MapId != here.MapId)
                continue;

            var distance = (there.Position - here.Position).Length();
            if (distance < nearest)
            {
                nearest = distance;
                foe = uid;
            }
        }

        if (foe is not { } target)
            return;

        var offset = transform.GetMapCoordinates(target).Position - here.Position;
        var roll = bot.Random.Next(100);
        if (roll < 30)
            Move(bot, offset);
        else if (roll < 40)
            Perform(bot, me, target, "CFActTakeCover");
        else if (roll < 65)
            Attack(bot, me, target, nearest);
        else
            Perform(bot, me, target, null);
    }

    /// <summary>Holds one direction at a time: at the foe as often as not, or anywhere.</summary>
    private static void Move(Bot bot, Vector2 towards)
    {
        if (bot.Held is { } held)
            Key(bot, held, BoundKeyState.Up);

        BoundKeyFunction next;
        if (bot.Random.Next(2) == 0)
            next = Moves[bot.Random.Next(Moves.Length)];
        else if (MathF.Abs(towards.X) > MathF.Abs(towards.Y))
            next = towards.X > 0 ? EngineKeyFunctions.MoveRight : EngineKeyFunctions.MoveLeft;
        else
            next = towards.Y > 0 ? EngineKeyFunctions.MoveUp : EngineKeyFunctions.MoveDown;

        Key(bot, next, BoundKeyState.Down);
        bot.Held = next;
        bot.Count("move");
    }

    private static void Key(Bot bot, BoundKeyFunction key, BoundKeyState state)
    {
        var input = bot.Client.ResolveDependency<IInputManager>();
        var timing = bot.Client.ResolveDependency<IClientGameTiming>();
        var message = new ClientFullInputCmdMessage(timing.CurTick, timing.TickFraction, input.NetworkBindMap.KeyFunctionID(key))
        {
            State = state,
        };
        bot.Client.EntMan.System<Robust.Client.GameObjects.InputSystem>().HandleInputCommand(bot.Client.Session!, key, message);
    }

    private static void Attack(Bot bot, EntityUid me, EntityUid target, float distance)
    {
        var entities = bot.Client.EntMan;
        var at = entities.GetNetCoordinates(entities.GetComponent<TransformComponent>(target).Coordinates);
        var held = entities.System<SharedHandsSystem>().GetActiveItem(me);
        if (held is { } gun && entities.HasComponent<GunComponent>(gun))
        {
            entities.RaisePredictiveEvent(new RequestShootEvent
            {
                Gun = entities.GetNetEntity(gun),
                Coordinates = at,
                Target = entities.GetNetEntity(target),
            });
            bot.Count("shoot");
            return;
        }

        if (distance > 2f || !entities.System<SharedMeleeWeaponSystem>().TryGetWeapon(me, out var weapon, out _))
        {
            Move(bot, Vector2.Zero);
            return;
        }

        entities.RaisePredictiveEvent(new LightAttackEvent(entities.GetNetEntity(target), entities.GetNetEntity(weapon), at));
        bot.Count("strike");
    }

    /// <summary>Uses one action, as a click on its button and then on the foe does. With no id, any of its own.</summary>
    private static void Perform(Bot bot, EntityUid me, EntityUid target, string id)
    {
        var entities = bot.Client.EntMan;
        var choices = new List<EntityUid>();
        foreach (var action in entities.System<SharedActionsSystem>().GetActions(me))
        {
            var proto = entities.GetComponent<MetaDataComponent>(action).EntityPrototype?.ID;
            if (id != null ? proto == id : proto != null && proto.StartsWith("CF") && proto != "CFActTakeCover" && !action.Comp.ClientExclusive)
                choices.Add(action);
        }

        // Half the time a spell, for those who have any, so the areas get used.
        var spells = id == null && bot.Random.Next(2) == 0 ? choices.Where(c => entities.HasComponent<CFSpellComponent>(c)).ToList() : choices;
        if (spells.Count > 0)
            choices = spells;
        if (choices.Count == 0)
            return;

        var chosen = choices[bot.Random.Next(choices.Count)];
        var net = entities.GetNetEntity(chosen);
        var at = entities.GetNetCoordinates(entities.GetComponent<TransformComponent>(target).Coordinates);
        RequestPerformActionEvent request;
        if (entities.HasComponent<WorldTargetActionComponent>(chosen))
            request = new RequestPerformActionEvent(net, at);
        else if (entities.HasComponent<EntityTargetActionComponent>(chosen))
            request = new RequestPerformActionEvent(net, entities.GetNetEntity(target));
        else
            request = new RequestPerformActionEvent(net);

        if (entities.TryGetComponent(chosen, out CFModeChoiceComponent modes) && modes.Modes.Count > 0)
            request.CFMode = (byte) (1 + bot.Random.Next(modes.Modes.Count));

        entities.RaisePredictiveEvent(request);
        bot.Count(id != null ? "take cover" : entities.HasComponent<CFAreaEffectComponent>(chosen) ? "area"
            : entities.HasComponent<CFSpellComponent>(chosen) ? "spell" : "action");
    }

    #endregion

    #region Microbenchmarks

    private sealed record Micro(string Name, double Us, double Bytes);

    /// <summary>Creatures on a map of their own, where nothing in the arena can matter to them.</summary>
    private async Task Crowd(int count)
    {
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedMapSystem>().CreateMap(out var map);
            for (var i = 0; i < count; i++)
                SEntMan.Spawn("CFTrainingDummy", new MapCoordinates(i % 20 * 3, i / 20 * 3, map));
        });
    }

    /// <summary>The same questions asked many times over, where everyone stood when the brawl ended.</summary>
    private async Task<List<Micro>> Microbenchmarks(List<EntityUid> mobs)
    {
        var results = new List<Micro>();
        await Server.WaitPost(() =>
        {
            var cover = SEntMan.System<CFCoverSystem>();
            var effects = SEntMan.System<CFEffectSystem>();
            var transform = SEntMan.System<SharedTransformSystem>();
            var at = mobs.Select(m => transform.GetMapCoordinates(m)).ToList();
            var pairs = (from a in Enumerable.Range(0, mobs.Count) from b in Enumerable.Range(0, mobs.Count) where a != b select (a, b)).ToList();

            void Time(string name, Action<int, int> body)
            {
                for (var warm = 0; warm < 20; warm++)
                    foreach (var (a, b) in pairs)
                        body(a, b);

                const int rounds = 50;
                var bytes = GC.GetAllocatedBytesForCurrentThread();
                var start = Stopwatch.GetTimestamp();
                for (var round = 0; round < rounds; round++)
                    foreach (var (a, b) in pairs)
                        body(a, b);

                var count = rounds * pairs.Count;
                results.Add(new Micro(name, Stopwatch.GetElapsedTime(start).TotalMicroseconds / count,
                    (GC.GetAllocatedBytesForCurrentThread() - bytes) / (double) count));
            }

            Time("Cover between two creatures", (a, b) => cover.Cover(mobs[a], mobs[b]));
            Time("Line of effect", (a, b) => cover.HasLineOfEffect(at[b], at[a], mobs[a], mobs[b]));
            Time("Can take cover", (a, _) => cover.CanTakeCover(mobs[a]));
            var maps = SEntMan.System<SharedMapSystem>();
            Time("Outline of an aimed 30-foot burst, one frame of a client", (a, b) =>
            {
                // What CFAreaOverlaySystem asks each frame: the tiles, then whether each can be reached.
                if (!maps.TryFindGridAt(at[a], out var grid, out var comp))
                    return;

                var aim = maps.WorldToLocal(grid, comp, at[b].Position);
                foreach (var tile in CFAreaGrid.Collect(CFAreaShape.Burst, 30, maps.WorldToLocal(grid, comp, at[a].Position), aim, comp.TileSize, false))
                {
                    cover.HasLineOfEffect(at[b], new MapCoordinates(maps.LocalToWorld(grid, comp, maps.TileCenterToVector(grid, comp, tile)), at[b].MapId), mobs[a]);
                }
            });
            Time("20-foot burst, targets", (a, b) => effects.CollectArea(mobs[a], CFAreaShape.Burst, 20, at[a], at[b], true, false, false, CFTargetFilter.Enemies));
            Time("30-foot cone, targets", (a, b) => effects.CollectArea(mobs[a], CFAreaShape.Cone, 30, at[a], at[b], false, false, false, CFTargetFilter.Enemies));
            Time("60-foot line, targets", (a, b) => effects.CollectArea(mobs[a], CFAreaShape.Line, 60, at[a], at[b], false, false, false, CFTargetFilter.Enemies));
        });
        return results;
    }

    #endregion

    #region Report

    private async Task<string> Report(List<Bot> bots, List<EntityUid> mobs, List<EntityUid> monsters, Phase idle, Phase fight, List<Micro> micro, List<Micro> crowded, CFJitListener jitted)
    {
        var text = new StringBuilder();
        void Line(FormattableString line) => text.AppendLine(FormattableString.Invariant(line));

        var entities = 0;
        var creatures = 0;
        await Server.WaitPost(() =>
        {
            entities = SEntMan.EntityCount;
            creatures = SEntMan.Count<MobStateComponent>();
        });

        Line($"# Brawl: {bots.Count} clients, {monsters.Count} monsters, {entities} entities and {creatures} creatures on the server");
        Line($"");
        Line($"| Phase | Ticks | Avg ms | p95 ms | p99 ms | Max ms | Over {TickBudgetMs:F1} ms | KB per tick | Gen 0 / 1 / 2 |");
        Line($"|---|---|---|---|---|---|---|---|---|");
        foreach (var p in new[] { idle, fight })
        {
            // The server thread's own garbage. The clients share the process, so its collections are partly theirs.
            Line($"| {p.Name} | {p.Ticks.Count} | {p.Ticks.Average():F2} | {CFTickProfile.Percentile(p.Ticks, 0.95):F2} | {CFTickProfile.Percentile(p.Ticks, 0.99):F2} | {p.Ticks.Max():F2} | {p.Ticks.Count(t => t > TickBudgetMs)} | {p.Bytes.Average() / 1024:F0} | {p.Collections[0]} / {p.Collections[1]} / {p.Collections[2]} |");
        }

        Line($"");
        Line($"| Phase | Ticks with a collection | Pause total ms | Pause max ms | Max ms without a collection | Server-thread JIT total ms | Max ms with neither collection nor JIT | GC |");
        Line($"|---|---|---|---|---|---|---|---|");
        foreach (var p in new[] { idle, fight })
        {
            var quiet = Enumerable.Range(0, p.Ticks.Count).Where(t => p.GcPause[t] <= 0 && p.Jit[t] < 0.05).Select(t => p.Ticks[t]).ToList();
            var clean = Enumerable.Range(0, p.Ticks.Count).Where(t => p.GcPause[t] <= 0).Select(t => p.Ticks[t]).ToList();
            Line($"| {p.Name} | {p.GcPause.Count(t => t > 0)} | {p.GcPause.Sum():F1} | {p.GcPause.Max():F2} | {clean.Max():F2} | {p.Jit.Sum():F1} | {quiet.Max():F2} | {(GCSettings.IsServerGC ? "server" : "workstation")} |");
        }

        foreach (var p in new[] { idle, fight })
        {
            Line($"");
            Line($"## {p.Name}: systems and zones");
            Line($"");
            Line($"| System or zone | Avg ms | p95 ms | Max ms | KB per tick | Calls per tick | us per call |");
            Line($"|---|---|---|---|---|---|---|");
            var rows = p.Profile.Rows.OrderByDescending(r => r.Value.Average).ToList();
            var shown = rows.Take(45).Concat(rows.Skip(45).Where(r => r.Key.StartsWith("CF.") || r.Value.Max > 1)).ToList();
            foreach (var (name, row) in shown)
                Line($"| {name} | {row.Average:F4} | {row.P95:F3} | {row.Max:F3} | {row.BytesPerTick / 1024:F1} | {row.CallsPerTick:F2} | {row.UsPerCall:F1} |");
        }

        Line($"");
        Line($"## The ten slowest ticks of the brawl, and what filled them");
        Line($"");
        foreach (var tick in Enumerable.Range(0, fight.Ticks.Count).OrderByDescending(t => fight.Ticks[t]).Take(10))
        {
            var top = fight.Profile.Rows.OrderByDescending(r => r.Value.Ms[tick]).Take(7).Select(r => FormattableString.Invariant($"{r.Key} {r.Value.Ms[tick]:F2}"));
            Line($"- tick {tick}: {fight.Ticks[tick]:F2} ms, {fight.Bytes[tick] / 1024} KB, garbage collection {fight.GcPause[tick]:F2} ms, JIT {fight.Jit[tick]:F2} ms on the server thread: {string.Join(", ", top)}");
        }

        Line($"");
        Line($"## Methods that took longest to compile while measuring, on any thread");
        Line($"");
        foreach (var (ms, method, thread) in jitted.Slowest(15))
            Line($"- {ms:F1} ms: {method} (thread {thread})");

        Line($"");
        Line($"## One call at a time");
        Line($"");
        Line($"| Question | us | Bytes | us with 300 more creatures on another map |");
        Line($"|---|---|---|---|");
        for (var i = 0; i < micro.Count; i++)
            Line($"| {micro[i].Name} | {micro[i].Us:F2} | {micro[i].Bytes:F0} | {crowded[i].Us:F2} |");

        Line($"");
        Line($"## What the clients sent");
        Line($"");
        foreach (var bot in bots)
            Line($"- {bot.Hero}: {string.Join(", ", bot.Sent.OrderByDescending(s => s.Value).Select(s => $"{s.Key} {s.Value}"))}");

        await Server.WaitPost(() =>
        {
            Line($"");
            foreach (var mob in mobs.Concat(monsters))
            {
                if (SEntMan.TryGetComponent(mob, out CFCombatantComponent combat))
                    Line($"- {SEntMan.GetComponent<MetaDataComponent>(mob).EntityName}: {combat.MaxHp - combat.CurrentHp} damage since the last rest");
            }
        });
        return text.ToString();
    }

    #endregion
}
