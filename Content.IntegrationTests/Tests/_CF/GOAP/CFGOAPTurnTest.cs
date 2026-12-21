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
using Content.Shared.CF.Cover;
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

- type: entity
  parent: CFMobGoblinWarriorRanged
  id: CFTurnTestArcher
  components:
  - type: CFGOAP
    tactics: CFTestTurns
    goals: [ KillTarget ]
    actions: [ CastTurn, FightTurn, Shoot, Strike, HoldBack, Close ]
  - type: CFCombatant
    level: 1
    maxHp: 500
    currentHp: 500
    printedAttack: 7
    strikeAdjustment: 40
  - type: CFArrowSupply
    arrows: 30

- type: entity
  parent: CFTurnTestHero
  id: CFTurnTestArmouredHero
  components:
  - type: CFCombatant
    level: 1
    armorClass: 20
    maxHp: 900
    currentHp: 900

- type: entity
  parent: CFTurnTestArmouredHero
  id: CFTurnTestWatchfulHero
  components:
  - type: CFCombatOptions
    reactiveStrike: true

- type: entity
  parent: CFTurnTestArcher
  id: CFTurnTestPlainArcher
  components:
  - type: CFCombatant
    level: 1
    maxHp: 500
    currentHp: 500
    printedAttack: 7

- type: goapTactics
  id: CFTestTurnsStep
  turnChaining: true
  discipline: 0
  turnStep: 1

- type: goapTactics
  id: CFTestTurnsCover
  turnChaining: true
  discipline: 0
  turnCover: 0.6
";

    private SharedMapSystem Maps => SEntMan.System<SharedMapSystem>();

    /// <summary>A walled room with a rat whose pool is empty, and a hero beside it.</summary>
    private (EntityUid Rat, EntityUid Hero) Scene(string tactics, string rat = "CFTurnTestRat", string hero = "CFTurnTestHero", int heroX = 1)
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

        var heroUid = SEntMan.SpawnAtPosition(hero, Maps.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(heroX, 0)));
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
    public async Task AnArcherLoosesItsTurnInABurst()
    {
        EntityUid archer = default;
        var max = 0f;
        await Server.WaitPost(() =>
        {
            (archer, _) = Scene("CFTestTurns", "CFTurnTestArcher", heroX: 3);
            max = CFActionPoolSystem.MaxStamina(SEntMan.GetComponent<CFActionPoolComponent>(archer));
        });

        var samples = await Watch(archer, 12f);
        var full = FirstFull(samples, max);
        Assert.That(full, Is.GreaterThan(0), "It lets the pool fill rather than shooting with each action.");
        Assert.That(FirstDropAfter(samples, 0), Is.GreaterThan(full), "Nothing is spent while the pool refills.");

        // Three shots, back to back as fast as the bow looses them: a shot a second.
        var first = FirstDropAfter(samples, full);
        Assert.That(first, Is.GreaterThan(0), "Then it shoots.");
        var shots = 0;
        for (var i = first; i < samples.Count && (samples[i].Time - samples[first].Time).TotalSeconds <= 2.4; i++)
        {
            if (samples[i].Stamina < samples[i - 1].Stamina - 0.01f)
                shots++;
        }

        Assert.That(shots, Is.EqualTo(3), "The whole pool goes in one burst. "
            + string.Join(" ", samples.Skip(Math.Max(0, first - 2)).Take(80).Select(x => $"{x.Time.TotalSeconds:0.0}:{x.Stamina:0.0}")));
    }

    private float Distance(EntityUid a, EntityUid b)
    {
        var xform = SEntMan.System<SharedTransformSystem>();
        return (xform.GetWorldPosition(a) - xform.GetWorldPosition(b)).Length();
    }

    [Test]
    public async Task AnArcherStepsOutOfReachFirst()
    {
        EntityUid archer = default, hero = default;
        await Server.WaitPost(() =>
        {
            (archer, hero) = Scene("CFTestTurnsStep", "CFTurnTestPlainArcher", "CFTurnTestArmouredHero", heroX: 1);
            SEntMan.GetComponent<CFActionPoolComponent>(archer).Stamina = 3f;
        });

        var farthest = 0f;
        for (var i = 0; i < 10 * 30 && farthest <= 1.6f; i++)
        {
            await Pair.RunTicksSync(1);
            await Server.WaitPost(() => farthest = Math.Max(farthest, Distance(archer, hero)));
        }

        var plan = "";
        await Server.WaitPost(() =>
        {
            var brain = new Entity<CFGOAPComponent>(archer, SEntMan.GetComponent<CFGOAPComponent>(archer));
            var tactics = SEntMan.System<CFGOAPTacticsSystem>();
            var options = new List<CFGOAPTurnOption>();
            tactics.TurnOptions(brain, options);
            plan = string.Join(", ", brain.Comp.Plan.Select(p => p.Id)) + " foeInReach " + tactics.TryFoeInReach(archer, out _)
                   + " options " + string.Join(", ", options.Select(o => $"{o.Part}:{o.Stage0:0.00}/{o.Stage1:0.00}/{o.Stage2:0.00}"));
            var parts = new List<CFGOAPTurnOption>();
            tactics.PlanTurn(brain, parts, out var score);
            plan += " planned " + string.Join(", ", parts.Select(o => o.Part)) + $" {score:0.00}";
        });
        Assert.That(farthest, Is.GreaterThan(1.6f), "It steps back out of the hero's reach before it shoots. Plan: " + plan);
    }

    [Test]
    public async Task AStepOutOfReachIsPaidAndProvokesNothing()
    {
        EntityUid archer = default, hero = default;
        await Server.WaitPost(() =>
        {
            (archer, hero) = Scene("CFTestTurnsStep", "CFTurnTestPlainArcher", "CFTurnTestWatchfulHero", heroX: 1);
            SEntMan.GetComponent<CFActionPoolComponent>(archer).Stamina = 3f;
        });

        var farthest = 0f;
        for (var i = 0; i < 10 * 30 && farthest <= 1.6f; i++)
        {
            await Pair.RunTicksSync(1);
            await Server.WaitPost(() => farthest = Math.Max(farthest, Distance(archer, hero)));
        }

        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(farthest, Is.GreaterThan(1.6f), "It steps back out of reach.");
            Assert.That(SEntMan.GetComponent<CFCombatOptionsComponent>(hero).ReactionSpent, Is.Zero,
                "A Step sets off no Reactive Strike.");
        });
    }

    [Test]
    public async Task ArcherDucksBehindTheTableAfterShooting()
    {
        EntityUid archer = default, hero = default;
        var cover = SEntMan.System<CFCoverSystem>();
        await Server.WaitAssertion(() =>
        {
            (archer, hero) = Scene("CFTestTurnsCover", "CFTurnTestPlainArcher", "CFTurnTestArmouredHero", heroX: 3);
            // The test archer's guaranteed hits would be worth more than ducking.
            SEntMan.GetComponent<CFCombatantComponent>(archer).StrikeAdjustment = 0;
            var grid = Transform(archer).GridUid!.Value;
            var gridComp = SEntMan.GetComponent<MapGridComponent>(grid);
            SEntMan.SpawnAtPosition("CFTableWooden", Maps.GridTileToLocal(grid, gridComp, new Vector2i(1, 0)));
            Assert.That(cover.Cover(archer, hero), Is.EqualTo(CFCover.Standard));
            SEntMan.GetComponent<CFActionPoolComponent>(archer).Stamina = 3f;
        });

        var sheltered = false;
        var plans = new HashSet<string>();
        for (var i = 0; i < 10 * 30 && !sheltered; i++)
        {
            await Pair.RunTicksSync(1);
            await Server.WaitAssertion(() =>
            {
                if (SEntMan.TryGetComponent<CFGOAPTurnComponent>(archer, out var turn))
                    plans.Add(string.Join(",", turn.Parts.Select(p => p.Part)));
                if (!cover.TookCover(archer))
                    return;

                Assert.That(cover.Cover(archer, hero), Is.EqualTo(CFCover.Greater));
                Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(archer).MapAttacks, Is.Positive);
                sheltered = true;
            });
        }
        Assert.That(sheltered, Is.True, "Use a remaining action to Take Cover after firing. Plans " + string.Join(" / ", plans));
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() => Assert.That(cover.TookCover(archer), "Arrows already in flight must not end cover."));
    }

    [Test]
    public async Task AnArcherTakesCoverBeforeItShoots()
    {
        EntityUid archer = default, hero = default;
        var cover = SEntMan.System<CFCoverSystem>();
        var xform = SEntMan.System<SharedTransformSystem>();
        await Server.WaitPost(() =>
        {
            (archer, hero) = Scene("CFTestTurnsCover", "CFTurnTestArcher", heroX: 3);

            var grid = Transform(archer).GridUid!.Value;
            var gridComp = SEntMan.GetComponent<MapGridComponent>(grid);
            // A pillar north-west of the hero: from tile (-1, 1) it covers one of the hero's side lines.
            SEntMan.SpawnAtPosition("WallSolid", Maps.GridTileToLocal(grid, gridComp, new Vector2i(2, 1)));
            SEntMan.GetComponent<CFActionPoolComponent>(archer).Stamina = 3f;
            Assert.That(SEntMan.System<CFGOAPTacticsSystem>().TryCoverSpot(archer, hero, out _, out _), "There is a tile with cover to go to.");
        });

        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(cover.WallsBetween(xform.GetMapCoordinates(hero), xform.GetMapCoordinates(archer), archer, hero), Is.EqualTo(CFCover.None),
                "It starts in the open.");
        });

        var best = CFCover.None;
        for (var i = 0; i < 10 * 30 && best < CFCover.Standard; i++)
        {
            await Pair.RunTicksSync(1);
            await Server.WaitPost(() =>
            {
                var from = xform.GetMapCoordinates(hero);
                var at = xform.GetMapCoordinates(archer);
                if (cover.ClearLine(from, at, archer, hero))
                    best = (CFCover) Math.Max((int) best, (int) cover.WallsBetween(from, at, archer, hero));
            });
        }

        var plan = "";
        await Server.WaitPost(() => plan = string.Join(", ", SEntMan.GetComponent<CFGOAPComponent>(archer).Plan.Select(p => p.Id))
            + " at " + xform.GetWorldPosition(archer) + " hero " + xform.GetWorldPosition(hero));
        Assert.That(best, Is.GreaterThanOrEqualTo(CFCover.Standard), "It walks to where the pillar covers it, and can still shoot from there. Plan: " + plan);
    }

    private TransformComponent Transform(EntityUid uid) => SEntMan.GetComponent<TransformComponent>(uid);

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
