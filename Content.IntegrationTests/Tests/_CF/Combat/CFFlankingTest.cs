using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Combat;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests.CF.Combat;

/// <summary>Where two allies have to stand to flank. Plain math, no game.</summary>
[TestFixture]
[TestOf(typeof(CFFlanking))]
public sealed class CFFlankingAngleTest
{
    [TestCase(180f, 1f, true)]
    [TestCase(135f, 1f, true)]
    [TestCase(121f, 1f, true)]
    [TestCase(121f, 2.4f, true)]
    [TestCase(115f, 1f, false)]
    [TestCase(90f, 1f, false)]
    [TestCase(20f, 1f, false)]
    public void AlliesFlankFromRoughlyOppositeSides(float degrees, float distance, bool flanks)
    {
        var target = new Vector2(3f, -2f);
        var radians = degrees * MathF.PI / 180f;
        var a = target + new Vector2(1f, 0f);
        var b = target + new Vector2(MathF.Cos(radians), MathF.Sin(radians)) * distance;
        Assert.That(CFFlanking.LineFlanks(a, b, target), Is.EqualTo(flanks));
        Assert.That(CFFlanking.LineFlanks(b, a, target), Is.EqualTo(flanks));
    }

    [Test]
    public void StandingExactlyOnTheFoeIsNotASide()
    {
        Assert.That(CFFlanking.LineFlanks(Vector2.Zero, Vector2.UnitX, Vector2.Zero), Is.False);
    }
}

[TestFixture]
[TestOf(typeof(CFFlankingSystem))]
public sealed class CFFlankingTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFFlankingTestHero
  components:
  - type: CFCombatant
    level: 1
    maxHp: 200
    currentHp: 200
  - type: CFAbilityScore
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFFlankingTestHero
  id: CFFlankingTestFoe
  components:
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''
";

    private CFDevMap _map = default!;
    private EntityUid _hero;
    private EntityUid _foe;
    private EntityUid _ally;
    private EntityUid _bystander;

    private bool OffGuardTo(EntityUid attacker) => SEntMan.System<CFFlankingSystem>().IsOffGuardTo(_foe, attacker);

    private async Task Flank()
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 6, 2), avoidStructures: true);
        await Server.WaitPost(() =>
        {
            _hero = SEntMan.SpawnAttachedTo("CFFlankingTestHero", _map.Local(0, 0));
            _foe = SEntMan.SpawnAttachedTo("CFFlankingTestFoe", _map.Local(1, 0));
            _ally = SEntMan.SpawnAttachedTo("CFFlankingTestHero", _map.Local(2, 0));
            _bystander = SEntMan.SpawnAttachedTo("CFFlankingTestHero", _map.Local(5, 1));
        });
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() => Assert.That(OffGuardTo(_hero), Is.True));
    }

    private async Task MoveAlly(int x)
    {
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedTransformSystem>().SetCoordinates(_ally, _map.Local(x, 0));
            // Bodies at rest fall asleep and make no new contacts, which someone walking up never meets.
            var physics = SEntMan.System<SharedPhysicsSystem>();
            physics.WakeBody(_ally);
            physics.WakeBody(_foe);
        });
    }

    [Test]
    public async Task ABrokenFlankLastsTwoSecondsForThoseWhoFlanked()
    {
        await Flank();
        await MoveAlly(5);
        await Pair.RunSeconds(1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(OffGuardTo(_hero), Is.True);
            Assert.That(OffGuardTo(_ally), Is.True);
            Assert.That(OffGuardTo(_bystander), Is.False);
            Assert.That(SEntMan.GetComponent<CFOffGuardComponent>(_foe).Active, Is.True, "The icon stays as long as the penalty.");
        });
        await Pair.RunSeconds(1.5f);
        // Read before asking IsOffGuardTo, which would work it out again: it has to end with nobody moving.
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<CFOffGuardComponent>(_foe), Is.False);
            Assert.That(OffGuardTo(_hero), Is.False);
        });
    }

    [Test]
    public async Task FlankingAgainStartsTheTwoSecondsOver()
    {
        await Flank();
        await MoveAlly(5);
        await Pair.RunSeconds(1f);
        await MoveAlly(2);
        await Pair.RunSeconds(2.5f);
        await Server.WaitAssertion(() => Assert.That(OffGuardTo(_hero), Is.True, "A flank that holds does not run out."));
        await MoveAlly(5);
        await Pair.RunSeconds(1f);
        await Server.WaitAssertion(() => Assert.That(OffGuardTo(_hero), Is.True));
    }

    [Test]
    public async Task ItEndsAtOnceWhenTheFoeGoesDown()
    {
        await Flank();
        await MoveAlly(5);
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(OffGuardTo(_hero), Is.True);
            SEntMan.System<Content.Shared.Mobs.Systems.MobStateSystem>()
                .ChangeMobState(_foe, Content.Shared.Mobs.MobState.Dead);
            Assert.That(OffGuardTo(_hero), Is.False);
        });
    }
}
