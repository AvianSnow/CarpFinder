using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.GOAP;
using Content.Server.CF.GOAP.Tactics;
using Content.Server.CF.Outdoors;
using Content.Server.CF.ZLevels.Core;
using Content.Shared.CF.Character;
using Content.Shared.CF.Preferences;
using Content.Shared.CF.Combat;
using Content.Shared.CF.GOAP;
using Content.Shared.Gravity;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Random;

namespace Content.IntegrationTests.Tests.CF.GOAP;

/// <summary>
/// Intelligence by the Intelligence modifier: a dim creature walks through fire but never lava, a sharp one goes round
/// it, and only a creature with the wit for it weighs casters. Noise is seeded, and Wisdom reads armor.
/// </summary>
[TestFixture]
[TestOf(typeof(CFGOAPIntelligencePrototype))]
public sealed class CFGOAPIntelligenceTest : GameTest
{
    private const int TicksPerSecond = 30;

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: goapTactics
  id: CFTestReadsArmor
  considerations:
  - input: LowAc
    weight: 1

- type: goapTactics
  id: CFTestHatesCasters
  casters: 5

- type: entity
  parent: CFMobGiantRat
  id: CFWitTestRat
  components:
  - type: CFGOAP
    tactics: Beast
    intelligence: Default
    goals: [ KillTarget, HuntTarget, Investigate ]
    actions: [ Strike, Close, FollowScent, GoToLkp, CheckNode, LookAround ]
  - type: CFCombatant
    level: 1
    maxHp: 500
    currentHp: 500
  - type: CFAbilityScore

- type: entity
  parent: MobHuman
  id: CFWitTestHero
  components:
  - type: CFCombatant
    level: 1
    maxHp: 500
    currentHp: 500
  - type: CFAbilityScore
  - type: CFFaction
    faction: Neutral
";

    private readonly List<(MapId Map, Entity<MapGridComponent> Grid)> _levels = new();

    private SharedMapSystem Maps => SEntMan.System<SharedMapSystem>();
    private SharedTransformSystem Xform => SEntMan.System<SharedTransformSystem>();

    [SetUp]
    public void Reset()
    {
        _levels.Clear();
    }

    /// <summary>A walled level of plating with gravity and air.</summary>
    private MapId Level(int half = 5)
    {
        var mapUid = Maps.CreateMap(out var id);
        SEntMan.System<CFOutdoorsSystem>().ApplySkyWorld(mapUid);
        var grid = Maps.CreateGridEntity(id);
        var gravity = SEntMan.EnsureComponent<GravityComponent>(grid);
        gravity.Inherent = true;
        gravity.Enabled = true;
        SEntMan.Dirty(grid, gravity);
        var plating = Server.ResolveDependency<ITileDefinitionManager>()["Plating"];
        for (var x = -half; x <= half; x++)
        {
            for (var y = -half; y <= half; y++)
            {
                Maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), new Tile(plating.TileId));
                if (Math.Abs(x) == half || Math.Abs(y) == half)
                    SEntMan.SpawnAtPosition("WallSolid", Maps.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(x, y)));
            }
        }

        _levels.Add((id, grid));
        return id;
    }

    private EntityCoordinates At(MapId map, int x, int y)
    {
        var (_, grid) = _levels.Find(l => l.Map == map);
        return Maps.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(x, y));
    }

    private Vector2 World(MapId map, int x, int y) => Xform.ToMapCoordinates(At(map, x, y)).Position;

    private EntityUid Rat(MapId map, int x, int y, int intelligence)
    {
        var rat = SEntMan.SpawnAtPosition("CFWitTestRat", At(map, x, y));
        SEntMan.GetComponent<CFAbilityScoreComponent>(rat).AbilityModifiers[CFAbility.Intelligence] = intelligence;
        return rat;
    }

    /// <summary>
    /// A wall of <paramref name="hazard"/> across the room at y = 0 with a gap at the east end, and a rat sent from the
    /// south side to the north. Returns whether it ever stood on the hazard, and whether it got there.
    /// </summary>
    private async Task<(bool OnHazard, bool Arrived)> Cross(string hazard, int intelligence)
    {
        MapId map = default;
        EntityUid rat = default;
        var tiles = new HashSet<Vector2i>();
        await Server.WaitPost(() =>
        {
            map = Level();
            for (var x = -4; x <= 2; x++)
            {
                SEntMan.SpawnAtPosition(hazard, At(map, x, 0));
                tiles.Add(new Vector2i(x, 0));
            }

            rat = Rat(map, -2, -3, intelligence);
            var goap = SEntMan.GetComponent<CFGOAPComponent>(rat);
            goap.Lkp = new MapCoordinates(World(map, -2, 3), map);
        });

        var onHazard = false;
        var arrived = false;
        for (var i = 0; i < 20 * TicksPerSecond / 3 && !arrived; i++)
        {
            await Pair.RunTicksSync(3);
            await Server.WaitPost(() =>
            {
                var at = Xform.GetMapCoordinates(rat).Position;
                var tile = new Vector2i((int) MathF.Floor(at.X), (int) MathF.Floor(at.Y));
                onHazard |= tiles.Contains(tile);
                arrived = Vector2.Distance(at, World(map, -2, 3)) <= 1.5f;
            });
        }

        return (onHazard, arrived);
    }

    [Test]
    public async Task ADimCreatureWalksThroughFire()
    {
        var (onFire, _) = await Cross("CFFire", -4);
        Assert.That(onFire, "With Intelligence -4 it charges straight through the flames.");
    }

    [Test]
    public async Task ADimCreatureStillAvoidsLava()
    {
        var (onLava, arrived) = await Cross("FloorLavaEntity", -4);
        Assert.That(onLava, Is.False, "Lava is instinct, not wit.");
        Assert.That(arrived, "It goes round by the gap.");
    }

    [Test]
    public async Task ASharpCreatureGoesRoundTheFire()
    {
        var (onFire, arrived) = await Cross("CFFire", 2);
        Assert.That(onFire, Is.False);
        Assert.That(arrived, "It goes round by the gap.");
    }

    private (EntityUid Rat, EntityUid Plain, EntityUid Other) Scene(int intelligence, int wisdom = 0)
    {
        var map = Level();
        var rat = Rat(map, 0, 0, intelligence);
        SEntMan.GetComponent<CFAbilityScoreComponent>(rat).AbilityModifiers[CFAbility.Wisdom] = wisdom;
        var plain = SEntMan.SpawnAtPosition("CFWitTestHero", At(map, 1, 0));
        var other = SEntMan.SpawnAtPosition("CFWitTestHero", At(map, -1, 0));
        return (rat, plain, other);
    }

    private float Score(EntityUid rat, EntityUid target, int seed)
    {
        Server.ResolveDependency<IRobustRandom>().SetSeed(seed);
        return SEntMan.System<CFGOAPTacticsSystem>().ScoreTarget((rat, SEntMan.GetComponent<CFGOAPComponent>(rat)), target, 1f);
    }

    [Test]
    public async Task NoiseIsSeeded()
    {
        await Server.WaitAssertion(() =>
        {
            var (dim, hero, _) = Scene(-4);
            var first = Score(dim, hero, 7);
            var again = Score(dim, hero, 7);
            Assert.That(again, Is.EqualTo(first), "The same seed, the same score.");

            var scores = new HashSet<float>();
            for (var seed = 0; seed < 8; seed++)
            {
                scores.Add(Score(dim, hero, seed));
            }

            Assert.That(scores, Has.Count.GreaterThan(1), "A dim creature's scores wander with the dice.");

            var steady = SEntMan.SpawnAtPosition("CFWitTestRat", SEntMan.GetComponent<TransformComponent>(dim).Coordinates);
            SEntMan.GetComponent<CFGOAPComponent>(steady).Intelligence = null;
            Assert.That(Score(steady, hero, 1), Is.EqualTo(Score(steady, hero, 2)), "No intelligence, no noise.");
        });
    }

    [Test]
    public async Task ADimCreatureDoesNotWeighCasters()
    {
        await Server.WaitAssertion(() =>
        {
            var (dim, plain, caster) = Scene(-4);
            SEntMan.EnsureComponent<CFSpellbookComponent>(caster);
            SEntMan.GetComponent<CFGOAPComponent>(dim).Tactics = "CFTestHatesCasters";
            Assert.That(Score(dim, caster, 3), Is.EqualTo(Score(dim, plain, 3)).Within(0.001f), "A caster is just another foe to it.");

            var (sharp, plainToo, casterToo) = Scene(0);
            SEntMan.EnsureComponent<CFSpellbookComponent>(casterToo);
            SEntMan.GetComponent<CFGOAPComponent>(sharp).Tactics = "CFTestHatesCasters";
            Assert.That(Score(sharp, casterToo, 3), Is.GreaterThan(Score(sharp, plainToo, 3) + 4f));
        });
    }

    [Test]
    public async Task WisdomReadsArmor()
    {
        await Server.WaitAssertion(() =>
        {
            var (wise, soft, hard) = Scene(0, wisdom: 3);
            SEntMan.GetComponent<CFGOAPComponent>(wise).Tactics = "CFTestReadsArmor";
            SEntMan.GetComponent<CFCombatantComponent>(soft).ArmorClass = 10;
            SEntMan.GetComponent<CFCombatantComponent>(hard).ArmorClass = 30;
            Assert.That(Score(wise, soft, 1) - Score(wise, hard, 1), Is.GreaterThan(0.9f), "It reads armor.");

            var (unwise, softToo, hardToo) = Scene(0, wisdom: 0);
            SEntMan.GetComponent<CFGOAPComponent>(unwise).Tactics = "CFTestReadsArmor";
            SEntMan.GetComponent<CFCombatantComponent>(softToo).ArmorClass = 10;
            SEntMan.GetComponent<CFCombatantComponent>(hardToo).ArmorClass = 30;
            Assert.That(Score(unwise, softToo, 1) - Score(unwise, hardToo, 1), Is.LessThan(0.5f), "It takes armor to be average.");
        });
    }
}
