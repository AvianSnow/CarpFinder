using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Combat;

[TestFixture]
[TestOf(typeof(CFManeuverSystem))]
public sealed class CFCrashingSlamTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFSlamTestHero
  components:
  - type: CFCombatant
    level: 10
    armorClass: 1
    maxHp: 5000
    currentHp: 5000
  - type: CFAbilityScore
    abilityModifiers:
      Strength: 40
  - type: CFCombatOptions
  - type: CFActionPool
    maxActions: 30
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFSlamTestHero
  id: CFSlamTestFoe
  components:
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''
";

    private Entity<ActionComponent> Grant(EntityUid hero, bool crashing)
    {
        var features = SEntMan.System<CFCharacterFeatureSystem>();
        features.ApplyFeat(hero, Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>("CFSlamDown")));
        if (crashing)
            features.ApplyFeat(hero, Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>("CFCrashingSlam")));

        return SEntMan.System<SharedActionsSystem>().GetActions(hero)
            .Single(a => SEntMan.GetComponent<MetaDataComponent>(a.Owner).EntityPrototype?.ID == "CFActSlamDown");
    }

    private bool Attempt(EntityUid hero, EntityUid action, EntityUid target)
    {
        var attempt = new ActionAttemptEvent(hero, target);
        SEntMan.EventBus.RaiseLocalEvent(action, ref attempt);
        return !attempt.Cancelled;
    }

    [TestCase(false, false, "CFLongsword", 6)]
    [TestCase(true, false, "CFLongsword", 6)]
    [TestCase(true, false, "CFGreatsword", 12)]
    [TestCase(true, true, "CFGreatsword", 12)]
    public async Task OnlyTheUpgradeTripsAgainstImpossibleReflex(bool crashing, bool miss, string weapon, int die)
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 4, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("CFSlamTestHero", map.Local(0, 0));
            var foe = SEntMan.SpawnAttachedTo("CFSlamTestFoe", map.Local(1, 0));
            var combat = SEntMan.GetComponent<CFCombatantComponent>(foe);
            combat.PrintedReflex = 1000;
            if (miss)
                combat.ArmorClass = 1000;
            var hands = SEntMan.System<SharedHandsSystem>();
            var item = SEntMan.SpawnAttachedTo(weapon, map.Local(0, 0));
            Assert.That(hands.TryPickupAnyHand(hero, item));
            if (weapon == "CFGreatsword")
            {
                var wield = SEntMan.GetComponent<WieldableComponent>(item);
                Assert.That(wield.Wielded || SEntMan.System<SharedWieldableSystem>().TryWield((item, wield), hero));
            }
            var action = Grant(hero, crashing);
            Assert.That(Attempt(hero, action.Owner, foe));
            Assert.That(SEntMan.System<CFManeuverSystem>().SlamDownTripDie(hero), Is.EqualTo(die));
            var pool = SEntMan.GetComponent<CFActionPoolComponent>(hero);
            var before = pool.Stamina;
            SEntMan.System<SharedActionsSystem>().PerformAction(hero, action, new CFActivityTargetEvent { Target = foe });
            Assert.That(pool.Stamina, Is.EqualTo(before - 2f));
            Assert.That(pool.MapAttacks, Is.EqualTo(miss ? 1 : 2));
            Assert.That(combat.CurrentHp < 5000, Is.EqualTo(!miss));
            Assert.That(SEntMan.System<CFConditionSystem>().IsProne(foe), Is.EqualTo(crashing && !miss));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task OnlyTheUpgradeTripsWhenResistanceStopsTheStrike(bool crashing)
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 4, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("CFSlamTestHero", map.Local(0, 0));
            var foe = SEntMan.SpawnAttachedTo("CFSlamTestFoe", map.Local(1, 0));
            var bonuses = SEntMan.System<CFBonusSystem>();
            bonuses.AddResistance(foe, "Slashing", 1000, false, 60f);
            bonuses.AddResistance(foe, "Piercing", 1000, false, 60f);
            var sword = SEntMan.SpawnAttachedTo("CFLongsword", map.Local(0, 0));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(hero, sword));
            var action = Grant(hero, crashing);
            Assert.That(Attempt(hero, action.Owner, foe));
            SEntMan.System<SharedActionsSystem>().PerformAction(hero, action, new CFActivityTargetEvent { Target = foe });
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(hero).MapAttacks, Is.EqualTo(crashing ? 2 : 1));
            Assert.That(SEntMan.System<CFConditionSystem>().IsProne(foe), Is.EqualTo(crashing));
            var damage = 5000 - SEntMan.GetComponent<CFCombatantComponent>(foe).CurrentHp;
            Assert.That(damage, Is.InRange(crashing ? 1 : 0, crashing ? 6 : 0));
        });
    }

    [Test]
    public async Task UpgradeStillRequiresALegalTripBeforeSpendingActions()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 5, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            EntityUid Spawn(string id, int x = 0) => SEntMan.SpawnAttachedTo(id, map.Local(x, 0));
            var foe = Spawn("CFSlamTestFoe", 1);
            var hero = Spawn("CFSlamTestHero");
            var action = Grant(hero, true);
            var pool = SEntMan.GetComponent<CFActionPoolComponent>(hero);
            var before = pool.Stamina;
            Assert.That(Attempt(hero, action.Owner, Spawn("CFSlamTestHero", 1)), Is.False);
            Assert.That(Attempt(hero, action.Owner, Spawn("CFSlamTestFoe", 3)), Is.False);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(foe);
            combat.Size = CFSize.Huge;
            Assert.That(Attempt(hero, action.Owner, foe), Is.False);
            SEntMan.GetComponent<CFCombatOptionsComponent>(hero).TitanWrestler = true;
            Assert.That(Attempt(hero, action.Owner, foe));
            combat.Size = CFSize.Medium;
            var conditions = SEntMan.System<CFConditionSystem>();
            conditions.ApplyCondition(hero, CFConditionKind.Restrained, 1, 60f, foe, 0);
            Assert.That(Attempt(hero, action.Owner, foe), Is.False);
            conditions.EndCondition(hero, CFConditionKind.Restrained);
            conditions.KnockProne(foe);
            Assert.That(Attempt(hero, action.Owner, foe), Is.False);
            Assert.That(pool.MapAttacks, Is.Zero);
            Assert.That(pool.Stamina, Is.EqualTo(before));
        });
    }

    [TestCase("CFLongsword", true, false)]
    [TestCase("CFGreatsword", false, false)]
    [TestCase("CFSickle", true, true)]
    [TestCase("CFShortbow", false, false)]
    public async Task NeedsAnAppropriateGrip(string weapon, bool full, bool allowed)
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 4, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("CFSlamTestHero", map.Local(0, 0));
            var foe = SEntMan.SpawnAttachedTo("CFSlamTestFoe", map.Local(1, 0));
            var hands = SEntMan.System<SharedHandsSystem>();
            Assert.That(hands.TryPickupAnyHand(hero, SEntMan.SpawnAttachedTo(weapon, map.Local(0, 0))));
            if (full)
                Assert.That(hands.TryPickupAnyHand(hero, SEntMan.SpawnAttachedTo(weapon, map.Local(0, 0))));
            Assert.That(Attempt(hero, Grant(hero, true).Owner, foe), Is.EqualTo(allowed));
        });
    }
}
