using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Combat;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Creatures;

[TestFixture]
[TestOf(typeof(CFBeastTechniqueSystem))]
public sealed class CFBeastTechniqueTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 7, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFBeastTechniqueTestFoe
  components:
  - type: CFCombatant
    level: 1
    armorClass: -40
    maxHp: 1000
    currentHp: 1000
    printedFortitude: -50
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers
";

    private CFBeastTechniqueSystem Techniques => SEntMan.System<CFBeastTechniqueSystem>();

    [Test]
    public async Task CoilEndsAfterStriking()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var viper = SEntMan.SpawnAttachedTo("CFMobGiantViper", map.Local(0, 0));
            var foe = SEntMan.SpawnAttachedTo("CFBeastTechniqueTestFoe", map.Local(2, 0));
            var combat = SEntMan.GetComponent<CFCombatantComponent>(viper);
            var strikes = SEntMan.System<CFStrikeSystem>();
            Assert.That(Techniques.Prepare(viper));
            Assert.That(Techniques.Prepare(viper), Is.False);
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(viper).Stamina, Is.EqualTo(2));
            Assert.That(combat.NaturalReachFeet, Is.EqualTo(10));
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(viper);
            Assert.That(options.ReactiveStrike);
            strikes.PerformStrike(viper, foe, strikes.UnarmedStats(viper), viper, melee: true);
            Assert.That(options.ReactiveStrike, Is.False);
            Assert.That(combat.NaturalReachFeet, Is.EqualTo(5));
        });
    }

    [Test]
    public async Task WorryRequiresOwnGrabAndCountsAsAttack()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var wolf = SEntMan.SpawnAttachedTo("CFMobDireWolf", map.Local(0, 0));
            var foe = SEntMan.SpawnAttachedTo("CFBeastTechniqueTestFoe", map.Local(1, 0));
            var combat = SEntMan.GetComponent<CFCombatantComponent>(foe);
            Assert.That(Techniques.FinishSwing(wolf, foe), Is.False);
            SEntMan.System<CFConditionSystem>().ApplyGrabbed(foe, wolf, 6f);
            var before = combat.CurrentHp;
            Assert.That(Techniques.FinishSwing(wolf, foe));
            Assert.That(before - combat.CurrentHp, Is.InRange(3, 24));
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(wolf).MapAttacks, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task FrenzyCostsTwoActionsAndTailUsesReactionWithoutMap()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var dragon = SEntMan.SpawnAttachedTo("CFMobJuvenileHornedDragon", map.Local(0, 0));
            var foe = SEntMan.SpawnAttachedTo("CFBeastTechniqueTestFoe", map.Local(1, 0));
            var pool = SEntMan.GetComponent<CFActionPoolComponent>(dragon);
            Assert.That(SEntMan.System<CFActionPoolSystem>().TrySpendActions(dragon, 1));
            Assert.That(Techniques.FinishSwing(dragon, foe));
            Assert.That(pool.MapAttacks, Is.EqualTo(3));
            Assert.That(pool.Stamina, Is.EqualTo(1));
            Assert.That(Techniques.TryTail(dragon, foe));
            var conditions = SEntMan.System<CFConditionSystem>();
            Assert.That(conditions.Has(foe, CFConditionKind.Immobilized));
            Assert.That(conditions.EndCondition(foe, CFConditionKind.Immobilized));
            Assert.That(conditions.Has(foe, CFConditionKind.Immobilized), Is.False);
            Assert.That(pool.MapAttacks, Is.EqualTo(3));
            Assert.That(Techniques.TryTail(dragon, foe), Is.False);
        });
    }

    [TestCase("CFMobBoar", 3, false, 2)]
    [TestCase("CFMobBoar", 4, true, 2)]
    [TestCase("CFMobGiantMonitorLizard", 4, true, 2)]
    [TestCase("CFMobVelociraptor", 2, true, 3)]
    [TestCase("CFMobVelociraptor", 3, false, 3)]
    [TestCase("CFMobGrizzlyBear", 2, false, 2)]
    public async Task ChargeDistanceAndCost(string prototype, int tiles, bool enhancedStrike, int remaining)
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var beast = SEntMan.SpawnAttachedTo(prototype, map.Local(0, 0));
            var foe = SEntMan.SpawnAttachedTo("CFBeastTechniqueTestFoe", map.Local(tiles + 1, 0));
            var bonuses = SEntMan.System<CFBonusSystem>();
            Assert.That(Techniques.Prepare(beast));
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(beast).Stamina, Is.EqualTo(remaining));
            if (prototype == "CFMobGrizzlyBear")
            {
                Assert.That(bonuses.Total(beast, CFBonusStat.Speed), Is.EqualTo(10));
                Assert.That(SEntMan.GetComponent<CFMaulerComponent>(beast).Bonus, Is.EqualTo(2));
            }
            SEntMan.System<SharedTransformSystem>().SetCoordinates(beast, map.Local(tiles, 0));
            Assert.That(Techniques.FinishSwing(beast, foe), Is.EqualTo(enhancedStrike));
            Assert.That(bonuses.Total(beast, CFBonusStat.Speed), Is.Zero);
            Assert.That(bonuses.Total(beast, CFBonusStat.AttackRoll), Is.Zero);
        });
    }

    [Test]
    public async Task ScreechingAdvancePaysForBothActionsAndTracksListeners()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var bear = SEntMan.SpawnAttachedTo("CFMobOwlbear", map.Local(0, 0));
            var foe = SEntMan.SpawnAttachedTo("CFBeastTechniqueTestFoe", map.Local(2, 0));
            Assert.That(Techniques.Prepare(bear));
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(bear).Stamina, Is.EqualTo(1));
            Assert.That(SEntMan.GetComponent<CFBeastAdvanceComponent>(bear).Heard, Does.Contain(foe));
            Assert.That(Techniques.Prepare(bear), Is.False);
        });
    }
}
