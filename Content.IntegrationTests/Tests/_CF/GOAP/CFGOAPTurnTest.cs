using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.GOAP;
using Content.Server.CF.GOAP.Steps;
using Content.Server.CF.GOAP.Tactics;
using Content.Server.CF.Outdoors;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.Gravity;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.GOAP;

/// <summary>
/// Turn chaining: a creature whose tactics fight in turns waits for a full pool and spends it in one burst, drops the
/// rest of a burst when its target is gone, and a creature without it fights as before.
/// </summary>
[TestFixture]
public sealed class CFGOAPTurnTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: goapTactics
  id: CFTestTurns
  turnChaining: true
  discipline: 0

- type: goapTactics
  id: CFTestNoTurns
  discipline: 0

- type: entity
  parent: CFMobGiantRat
  id: CFTurnTestRat
  components:
  - type: CFGOAP
    tactics: CFTestTurns
    goals: [ KillTarget ]
    actions: [ FightTurn, Strike, HoldBack, Close ]
  - type: CFCombatant
    level: 1
    maxHp: 500
    currentHp: 500
  - type: CFAbilityScore

- type: entity
  parent: MobHuman
  id: CFTurnTestHero
  components:
  - type: CFCombatant
    level: 1
    maxHp: 900
    currentHp: 900
  - type: CFAbilityScore
  - type: CFFaction
    faction: Neutral

- type: entity
  parent: CFTurnTestRat
  id: CFTurnTestGrabbingRat
  components:
  - type: CFCombatant
    level: 1
    maxHp: 500
    currentHp: 500
    printedSkills: { Athletics: 60 }
  - type: CFMonsterAttacks
    attacks:
    - name: bite
      attack: 60
      die: 4
      damageType: Piercing
      followUp: Grab

- type: entity
  parent: CFTurnTestHero
  id: CFTurnTestFrailHero
  components:
  - type: CFCombatant
    level: 1
    armorClass: 5
    maxHp: 900
    currentHp: 900
    printedFortitude: -60
";

    private SharedMapSystem Maps => SEntMan.System<SharedMapSystem>();

    /// <summary>A walled room with a rat whose pool is empty, and a hero beside it.</summary>
    private (EntityUid Rat, EntityUid Hero) Scene(string tactics, string rat = "CFTurnTestRat", string hero = "CFTurnTestHero")
    {
        var mapUid = Maps.CreateMap(out var id);
        SEntMan.System<CFOutdoorsSystem>().ApplySkyWorld(mapUid);
        var grid = Maps.CreateGridEntity(id);
        var gravity = SEntMan.EnsureComponent<GravityComponent>(grid);
        gravity.Inherent = true;
        gravity.Enabled = true;
        SEntMan.Dirty(grid, gravity);
        var plating = Server.ResolveDependency<ITileDefinitionManager>()["Plating"];
        const int half = 4;
        for (var x = -half; x <= half; x++)
        {
            for (var y = -half; y <= half; y++)
            {
                Maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), new Tile(plating.TileId));
                if (Math.Abs(x) == half || Math.Abs(y) == half)
                    SEntMan.SpawnAtPosition("WallSolid", Maps.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(x, y)));
            }
        }

        var heroUid = SEntMan.SpawnAtPosition(hero, Maps.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(1, 0)));
        var ratUid = SEntMan.SpawnAtPosition(rat, Maps.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(0, 0)));
        SEntMan.GetComponent<CFGOAPComponent>(ratUid).Tactics = tactics;
        var pool = SEntMan.EnsureComponent<CFActionPoolComponent>(ratUid);
        pool.Stamina = 0f;
        pool.RegenProgress = 0f;
        pool.MapAttacks = 0;
        return (ratUid, heroUid);
    }

    /// <summary>The rat's stamina each tick for <paramref name="seconds"/>, and when it was read.</summary>
    private async Task<List<(TimeSpan Time, float Stamina)>> Watch(EntityUid rat, float seconds, Func<List<(TimeSpan, float)>, bool> stop = null)
    {
        var samples = new List<(TimeSpan, float)>();
        var timing = Server.ResolveDependency<IGameTiming>();
        var ticks = (int) (seconds * 30);
        for (var i = 0; i < ticks; i++)
        {
            await Pair.RunTicksSync(1);
            var done = false;
            await Server.WaitPost(() =>
            {
                samples.Add((timing.CurTime, SEntMan.GetComponent<CFActionPoolComponent>(rat).Stamina));
                done = stop != null && stop(samples);
            });

            if (done)
                break;
        }

        return samples;
    }

    private static int FirstFull(List<(TimeSpan Time, float Stamina)> samples, float max)
    {
        return samples.FindIndex(s => s.Stamina >= max - 0.01f);
    }

    private static int FirstDropAfter(List<(TimeSpan Time, float Stamina)> samples, int from)
    {
        for (var i = Math.Max(1, from + 1); i < samples.Count; i++)
        {
            if (samples[i].Stamina < samples[i - 1].Stamina - 0.01f)
                return i;
        }

        return -1;
    }

    [Test]
    public async Task ABurstWaitsForAFullPoolThenSpendsItAll()
    {
        EntityUid rat = default;
        var max = 0f;
        await Server.WaitPost(() =>
        {
            (rat, _) = Scene("CFTestTurns");
            max = CFActionPoolSystem.MaxStamina(SEntMan.GetComponent<CFActionPoolComponent>(rat));
        });

        var samples = await Watch(rat, 12f);
        var full = FirstFull(samples, max);
        Assert.That(full, Is.GreaterThan(0), "The pool fills.");
        Assert.That(FirstDropAfter(samples, 0), Is.GreaterThan(full), "Nothing is spent while the pool refills.");

        var first = FirstDropAfter(samples, full);
        Assert.That(first, Is.GreaterThan(0), "Once full, it attacks.");
        var empty = samples.FindIndex(first, s => s.Stamina <= 0.05f);
        Assert.That(empty, Is.GreaterThan(0), "It spends the whole pool.");
        Assert.That((samples[empty].Time - samples[first - 1].Time).TotalSeconds, Is.LessThan(1.3),
            "All three go in one burst, faster than a single action comes back.");
    }

    [Test]
    public async Task ABurstStopsWhenTheTargetIsGone()
    {
        EntityUid rat = default;
        EntityUid hero = default;
        var max = 0f;
        await Server.WaitPost(() =>
        {
            (rat, hero) = Scene("CFTestTurns");
            max = CFActionPoolSystem.MaxStamina(SEntMan.GetComponent<CFActionPoolComponent>(rat));
        });

        // Watch until the first part of the first burst has been paid.
        var samples = await Watch(rat, 12f, s =>
        {
            var full = FirstFull(s, max);
            return full >= 0 && FirstDropAfter(s, full) > 0;
        });
        Assert.That(FirstFull(samples, max), Is.GreaterThanOrEqualTo(0), "The pool fills and a burst begins.");

        await Server.WaitPost(() => SEntMan.DeleteEntity(hero));
        var after = await Watch(rat, 1.5f);
        Assert.That(FirstDropAfter(after, 0), Is.EqualTo(-1), "With its target gone it spends nothing more.");
    }

    [Test]
    public async Task AGrabReplansTheRest()
    {
        EntityUid rat = default;
        EntityUid hero = default;
        var max = 0f;
        await Server.WaitPost(() =>
        {
            (rat, hero) = Scene("CFTestTurns", "CFTurnTestGrabbingRat", "CFTurnTestFrailHero");
            max = CFActionPoolSystem.MaxStamina(SEntMan.GetComponent<CFActionPoolComponent>(rat));
        });

        // A full pool, then the burst: the bite, its Grab for an action, and one more bite empty it.
        var samples = await Watch(rat, 12f, s =>
        {
            var full = FirstFull(s, max);
            return full >= 0 && s.FindIndex(full, x => x.Item2 <= 0.05f) > 0;
        });
        Assert.That(samples[^1].Stamina, Is.LessThanOrEqualTo(0.05f), "The burst empties the pool.");
        var first = FirstDropAfter(samples, FirstFull(samples, max));
        Assert.That((samples[^1].Time - samples[first - 1].Time).TotalSeconds, Is.LessThan(0.8),
            "The re-planned rest still comes back to back, with no thinking timer or swing cooldown between. "
            + string.Join(" ", samples.Skip(Math.Max(0, first - 2)).Select(x => $"{x.Time.TotalSeconds:0.0}:{x.Stamina:0.0}")));

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<CFConditionComponent>(hero).Grabbed, Is.True, "The bite grabbed.");
        });

        await Pair.RunTicksSync(15);
        await Server.WaitAssertion(() =>
        {
            var turn = SEntMan.GetComponent<CFGOAPTurnComponent>(rat);
            Assert.That(turn.Index, Is.GreaterThanOrEqualTo(turn.Parts.Count),
                "With the Grab's action spent, the rest was planned again, so no Strike waits on an action it has not got.");
        });
    }

    [Test]
    public async Task OnlyASwingPaysForAStrike()
    {
        await Server.WaitAssertion(() =>
        {
            var (rat, _) = Scene("CFTestTurns");
            var pool = SEntMan.GetComponent<CFActionPoolComponent>(rat);
            pool.Stamina = CFActionPoolSystem.MaxStamina(pool);
            var turn = SEntMan.EnsureComponent<CFGOAPTurnComponent>(rat);
            turn.Parts.Add(new CFGOAPTurnOption(CFGOAPTurnPart.Strike, 1f, 1f, 1f, Attack: true));
            turn.PartStarted = true;

            // Standing up, Escape or a monster's Grab after its hit all spend an action, and none of them is the Strike.
            SEntMan.System<CFActionPoolSystem>().TrySpendActions(rat, 1);
            Assert.That(turn.Paid, Is.False);
        });
    }

    [Test]
    public async Task WithoutTurnChainingNothingChanges()
    {
        EntityUid rat = default;
        var max = 0f;
        await Server.WaitPost(() =>
        {
            (rat, _) = Scene("CFTestNoTurns");
            max = CFActionPoolSystem.MaxStamina(SEntMan.GetComponent<CFActionPoolComponent>(rat));
        });

        var samples = await Watch(rat, 8f);
        var drop = FirstDropAfter(samples, 0);
        var full = FirstFull(samples, max);
        Assert.That(drop, Is.GreaterThan(0), "It attacks.");
        Assert.That(full < 0 || drop < full, "It spends an action as soon as it has one, as before.");
    }

    [Test]
    public async Task OutOfReachItClosesForATurn()
    {
        await Server.WaitAssertion(() =>
        {
            var (rat, hero) = Scene("CFTestTurns");
            var xform = SEntMan.System<SharedTransformSystem>();
            xform.SetWorldPosition(hero, xform.GetWorldPosition(rat) + new Vector2(3f, 0f));
            var brain = new Entity<CFGOAPComponent>(rat, SEntMan.GetComponent<CFGOAPComponent>(rat));
            var goap = SEntMan.System<CFGOAPSystem>();
            goap.Start(brain);
            goap.Think(brain);
            Assert.That(brain.Comp.Plan.Select(p => p.Id), Is.EqualTo(new[] { "Close", "FightTurn" }),
                "A turn's Strikes are counted before it is in reach, so it walks in to make them. The plan: "
                + string.Join(", ", brain.Comp.Plan.Select(p => p.Id)));
        });
    }
}
