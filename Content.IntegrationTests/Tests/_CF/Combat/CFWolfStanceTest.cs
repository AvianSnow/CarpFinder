using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Combat;

[TestFixture]
[TestOf(typeof(CFStanceSystem))]
public sealed class CFWolfStanceTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFWolfStanceMonk
  components:
  - type: CFCombatant
    level: 1
    maxHp: 200
    currentHp: 200
    armorFromEquipment: true
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFActionPool
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFWolfStanceMonk
  id: CFWolfStanceFoe
  components:
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''
";

    private CFDevMap _map = default!;
    private EntityUid _monk;
    private EntityUid _foe;
    private EntityUid _ally;

    private async Task Flank()
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 6, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            _monk = SEntMan.SpawnAttachedTo("CFWolfStanceMonk", _map.Local(0, 0));
            SEntMan.GetComponent<CFAbilityScoreComponent>(_monk).AbilityModifiers[CFAbility.Strength] = 60;
            _foe = SEntMan.SpawnAttachedTo("CFWolfStanceFoe", _map.Local(1, 0));
            _ally = SEntMan.SpawnAttachedTo("CFWolfStanceMonk", _map.Local(2, 0));
            var feat = Server.ProtoMan.Index<CFFeatPrototype>("CFWolfStance");
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(_monk, feat);
            var actions = SEntMan.System<SharedActionsSystem>();
            var stance = actions.GetActions(_monk).Single(a =>
                SEntMan.GetComponent<MetaDataComponent>(a.Owner).EntityPrototype?.ID == "CFActWolfStance");
            actions.PerformAction(_monk, stance);
            Assert.That(SEntMan.System<CFStanceSystem>().Current(_monk), Is.Not.Null);
            SEntMan.System<CFBonusSystem>().AddBonus(_monk, CFBonusStat.UnarmedPotency, CFBonusType.Item, 1, 30f);
        });
        // The reach sensors have to meet in a physics update before the flank exists.
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<CFFlankingSystem>().IsOffGuardTo(_foe, _monk), Is.True));
    }

    [Test]
    public async Task JawTripFollowsTheFlankRatherThanOrdinaryOffGuard()
    {
        await Flank();
        await Server.WaitAssertion(() =>
        {
            var strikes = SEntMan.System<CFStrikeSystem>();
            var jaws = strikes.UnarmedStats(_monk, _foe);
            Assert.That(jaws.DamageDie, Is.EqualTo(8));
            Assert.That(jaws.DamageType, Is.EqualTo("Piercing"));
            Assert.That(jaws.Traits.Trip, Is.True);
            Assert.That(strikes.UnarmedStats(_monk).Traits.Trip, Is.False);
            Assert.That(strikes.UnarmedStats(_monk, _ally).Traits.Trip, Is.False);
            SEntMan.System<SharedTransformSystem>().SetCoordinates(_ally, _map.Local(5, 0));
        });
        // A broken flank still counts for a moment.
        await Pair.RunSeconds(CFFlanking.LingerSeconds + 0.5f);
        await Server.WaitAssertion(() =>
        {
            var conditions = SEntMan.System<CFConditionSystem>();
            conditions.SetOffGuardTo(_foe, _monk, 6f);
            Assert.That(conditions.IsOffGuardTo(_foe, _monk), Is.True);
            Assert.That(SEntMan.System<CFFlankingSystem>().IsOffGuardTo(_foe, _monk), Is.False);
            Assert.That(SEntMan.System<CFStrikeSystem>().UnarmedStats(_monk, _foe).Traits.Trip, Is.False);
            var maneuvers = SEntMan.System<CFManeuverSystem>();
            Assert.That(maneuvers.CanTrip(_monk, _foe), Is.True, "An ordinary free-hand Trip is still legal.");
            Assert.That(maneuvers.TripBonus(_monk, _foe, out _, out var agile), Is.Zero);
            Assert.That(agile, Is.False);
        });
    }

    [TestCase(CFBonusStat.SkillChecks)]
    [TestCase(CFBonusStat.Maneuvers)]
    public async Task AgileTripUsesOnlyTheBestItemBonusAndSpendsOneAction(CFBonusStat stat)
    {
        await Flank();
        await Server.WaitAssertion(() =>
        {
            var maneuvers = SEntMan.System<CFManeuverSystem>();
            var bonuses = SEntMan.System<CFBonusSystem>();
            var actions = SEntMan.System<CFActionPoolSystem>();
            var pool = SEntMan.GetComponent<CFActionPoolComponent>(_monk);
            pool.MapAttacks = 1;
            bonuses.AddBonus(_monk, CFBonusStat.SkillChecks, CFBonusType.Status, 1, 30f, skill: "Athletics");
            Assert.That(maneuvers.TripBonus(_monk, _foe, out var item, out var agile), Is.EqualTo(1));
            Assert.That(item, Is.Null);
            Assert.That(agile, Is.True);
            Assert.That(actions.MapPenalty(_monk, agile), Is.EqualTo(-4));
            bonuses.AddBonus(_monk, stat, CFBonusType.Item, 2, 30f,
                skill: stat == CFBonusStat.SkillChecks ? "Athletics" : null);
            Assert.That(maneuvers.TripBonus(_monk, _foe, out _, out _), Is.Zero);
            var before = actions.ReadyCount(_monk);
            Assert.That(maneuvers.TryTrip(_monk, _foe), Is.True);
            Assert.That(actions.ReadyCount(_monk), Is.EqualTo(before - 1));
            Assert.That(pool.MapAttacks, Is.EqualTo(2));
            Assert.That(SEntMan.System<CFConditionSystem>().IsProne(_foe), Is.True);
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task OccupiedHandsRequireAnActualTripWeapon(bool sickle)
    {
        await Flank();
        await Server.WaitAssertion(() =>
        {
            var hands = SEntMan.System<SharedHandsSystem>();
            var maneuvers = SEntMan.System<CFManeuverSystem>();
            var weapon = SEntMan.SpawnAttachedTo(sickle ? "CFSickle" : "CFDagger", _map.Local(0, 0));
            Assert.That(hands.TryPickupAnyHand(_monk, weapon, checkActionBlocker: false), Is.True);
            if (sickle)
            {
                Assert.That(maneuvers.TripBonus(_monk, _foe, out var used, out _), Is.Zero);
                Assert.That(used, Is.EqualTo(weapon), "The held Trip weapon takes priority over wolf jaws.");
            }
            var dagger = SEntMan.SpawnAttachedTo("CFDagger", _map.Local(0, 0));
            Assert.That(hands.TryPickupAnyHand(_monk, dagger, checkActionBlocker: false), Is.True);
            Assert.That(hands.CountFreeHands(_monk), Is.Zero);
            Assert.That(maneuvers.CanTrip(_monk, _foe), Is.EqualTo(sickle));
            Assert.That(maneuvers.TripBonus(_monk, _foe, out var held, out var agile), Is.Zero);
            Assert.That(held, Is.EqualTo(sickle ? weapon : (EntityUid?) null));
            Assert.That(agile, Is.EqualTo(sickle));
        });
    }
}
