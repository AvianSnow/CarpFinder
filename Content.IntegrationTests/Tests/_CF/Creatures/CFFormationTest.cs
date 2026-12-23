using Content.IntegrationTests.Fixtures;
using Content.Server.CF.GOAP;
using Content.Server.CF.GOAP.Sensors;
using Content.Server.Ghost.Roles.Components;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Creatures;

[TestFixture]
[TestOf(typeof(CFFormationSystem))]
public sealed class CFFormationTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 6, 2);
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFFormationTestFoe
  components:
  - type: CFCombatant
    level: 1
    printedReflex: -50
    maxHp: 500
    currentHp: 500
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers
";

    private CFCombatantComponent Hp(EntityUid uid) => SEntMan.GetComponent<CFCombatantComponent>(uid);
    private CFFormationSystem Formations => SEntMan.System<CFFormationSystem>();
    private CFEffectSystem Effects => SEntMan.System<CFEffectSystem>();

    [TestCase("CFMobRatSwarm", 1, 2)]
    [TestCase("CFMobShamblerTroop", 3, 4)]
    public async Task AttackCoversEveryEnemyInReachAndLeavesAlliesAlone(string prototype, int inside, int outside)
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnAttachedTo(prototype, map.Local(0, 0));
            var group = SEntMan.GetComponent<CFFormationComponent>(uid);
            Assert.That(SEntMan.HasComponent<CFGOAPComponent>(uid));
            Assert.That(SEntMan.HasComponent<GhostRoleComponent>(uid));
            var one = SEntMan.SpawnAttachedTo("CFFormationTestFoe", map.Local(inside, 0));
            var two = SEntMan.SpawnAttachedTo("CFFormationTestFoe", map.Local(inside, 1));
            var far = SEntMan.SpawnAttachedTo("CFFormationTestFoe", map.Local(outside, 0));
            var ally = SEntMan.SpawnAttachedTo("CFMobGiantRat", map.Local(-1, 0));
            var sight = SEntMan.System<CFGOAPSightSensorSystem>();
            var here = SEntMan.System<SharedTransformSystem>().GetWorldPosition(uid);
            Assert.That(sight.InReach(uid, one, here));
            Assert.That(sight.InReach(uid, far, here), Is.False);
            Assert.That(Formations.Attack((uid, group), paid: false));
            Assert.That(Hp(one).CurrentHp, Is.LessThan(500));
            Assert.That(Hp(two).CurrentHp, Is.LessThan(500));
            Assert.That(Hp(far).CurrentHp, Is.EqualTo(500));
            Assert.That(Hp(ally).CurrentHp, Is.EqualTo(Hp(ally).MaxHp));
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(uid).MapAttacks, Is.Zero);
            if (group.Troop)
                Assert.That(Formations.Attack((uid, group), paid: false), Is.False);
        });
    }

    [Test]
    public async Task SwarmMindPhysicalResistanceAndAreaWeakness()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = SEntMan.SpawnAttachedTo("CFFormationTestFoe", map.Local(0, 0));
            var rats = SEntMan.SpawnAttachedTo("CFMobRatSwarm", map.Local(1, 0));
            var daze = SEntMan.SpawnAttachedTo("CFDaze", map.Local(0, 0));
            Assert.That(Effects.CanTarget(daze, user, rats), Is.False);
            var conditions = SEntMan.System<CFConditionSystem>();
            conditions.ApplyGrabbed(rats, user);
            conditions.KnockProne(rats);
            Assert.That(conditions.IsProne(rats), Is.False);
            Assert.That(SEntMan.TryGetComponent<CFConditionComponent>(rats, out var held) && held.Grabbed, Is.False);
            Assert.That(SEntMan.System<CFSizeSystem>().CanManeuver(user, rats), Is.False);
            Effects.DealDamage(user, rats, 7, "Piercing", critical: false);
            Assert.That(Hp(rats).CurrentHp, Is.EqualTo(13));
            Effects.DealDamage(user, rats, 2, "Bludgeoning", critical: false);
            Assert.That(Hp(rats).CurrentHp, Is.EqualTo(11));
            Effects.DealDamage(user, rats, 2, "Fire", critical: false, area: true);
            Assert.That(Hp(rats).CurrentHp, Is.EqualTo(6));
        });
    }

    [Test]
    public async Task TroopLosesOneSegmentPerSingleHitButSeveralToAnArea()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = SEntMan.SpawnAttachedTo("CFFormationTestFoe", map.Local(0, 0));
            var troop = SEntMan.SpawnAttachedTo("CFMobShamblerTroop", map.Local(1, 0));
            var group = SEntMan.GetComponent<CFFormationComponent>(troop);
            var hp = Hp(troop);
            Assert.That(hp.Size, Is.EqualTo(CFSize.Gargantuan));
            Assert.That(group.Segments, Is.EqualTo(4));
            Effects.DealDamage(user, troop, 120, "Fire", critical: false);
            Assert.That(hp.CurrentHp, Is.EqualTo(31));
            Assert.That(hp.MaxHp, Is.EqualTo(60));
            Assert.That(group.Segments, Is.EqualTo(3));
            Effects.DealDamage(user, troop, 120, "Fire", critical: false);
            Assert.That(hp.CurrentHp, Is.EqualTo(1));
            Assert.That(hp.MaxHp, Is.EqualTo(30));
            Assert.That(group.Segments, Is.EqualTo(2));

            var second = SEntMan.SpawnAttachedTo("CFMobShamblerTroop", map.Local(4, 0));
            Effects.DealDamage(user, second, 61, "Slashing", critical: false, area: true);
            Assert.That(Hp(second).CurrentHp, Is.EqualTo(24), "Weaknesses to slashing and area damage do not stack.");
            Assert.That(Hp(second).MaxHp, Is.EqualTo(30));
            Assert.That(SEntMan.GetComponent<CFFormationComponent>(second).Segments, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task FormUpChangesFootprintAndCostsOneAction()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -3, 2, 5), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var troop = SEntMan.SpawnAttachedTo("CFMobShamblerTroop", map.Local(0, 0));
            var group = SEntMan.GetComponent<CFFormationComponent>(troop);
            var pool = SEntMan.GetComponent<CFActionPoolComponent>(troop);
            var before = pool.Stamina;
            var target = SEntMan.SpawnAttachedTo("CFFormationTestFoe", map.Local(0, 4));
            Assert.That(Formations.CanReach((troop, group), target), Is.False);
            Assert.That(Formations.FormUp((troop, group)));
            Assert.That(pool.Stamina, Is.EqualTo(before - 1));
            Assert.That(Formations.CanReach((troop, group), target));
        });
    }
}
