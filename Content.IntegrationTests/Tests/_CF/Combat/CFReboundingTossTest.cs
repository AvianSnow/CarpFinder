using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Actions;
using Content.Server.Hands.Systems;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Detection;
using Content.Shared.Projectiles;
using Content.Shared.Throwing;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Combat;

[TestFixture]
[TestOf(typeof(CFReboundingTossSystem))]
public sealed class CFReboundingTossTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFTossHero
  components:
  - type: CFCombatant
    level: 2
    armorClass: 1
    maxHp: 5000
    currentHp: 5000
  - type: CFAbilityScore
    abilityModifiers:
      Dexterity: 60
      Strength: 10
  - type: CFCombatOptions
  - type: CFActionPool
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFTossHero
  id: CFTossFoe
  components:
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''
";

    private CFDevMap _map = default!;
    private SharedActionsSystem Actions => SEntMan.System<SharedActionsSystem>();
    private HandsSystem Hands => SEntMan.System<HandsSystem>();

    private EntityUid Spawn(string id, int x, int y = 0) => SEntMan.SpawnAttachedTo(id, _map.Local(x, y));
    private CFCombatantComponent Stats(EntityUid mob) => SEntMan.GetComponent<CFCombatantComponent>(mob);
    private CFActionPoolComponent Pool(EntityUid mob) => SEntMan.GetComponent<CFActionPoolComponent>(mob);

    private Entity<ActionComponent> Grant(EntityUid hero)
    {
        Pool(hero).NpcRegenSeconds = 100000f;
        SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(hero,
            Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>("CFReboundingToss")));
        return Actions.GetActions(hero).Single(a => SEntMan.HasComponent<CFReboundingTossComponent>(a.Owner));
    }

    private bool Attempt(EntityUid hero, EntityUid action, EntityUid target)
    {
        var attempt = new ActionAttemptEvent(hero, target);
        SEntMan.EventBus.RaiseLocalEvent(action, ref attempt);
        return !attempt.Cancelled;
    }

    private CFStealthComponent HideFrom(EntityUid hero, EntityUid foe)
    {
        var stealth = SEntMan.EnsureComponent<CFStealthComponent>(hero);
        stealth.Active = true;
        stealth.Detection[foe] = CFDetection.Hidden;
        return stealth;
    }

    [TestCase(CFCombatOption.DoubleSlice)]
    [TestCase(CFCombatOption.TwinFeint)]
    [TestCase(CFCombatOption.ViciousSwing)]
    public async Task PaidSwingRevealsAfterTheOpeningStrike(CFCombatOption feat)
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 3, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn("CFTossHero", 0);
            var foe = Spawn("CFTossFoe", 1);
            Assert.That(Hands.TryPickupAnyHand(hero, Spawn("CFLongsword", 0)));
            if (feat != CFCombatOption.ViciousSwing)
                Assert.That(Hands.TryPickupAnyHand(hero, Spawn("CFDagger", 0)));
            SEntMan.System<CFCharacterFeatureSystem>().SetOption(hero, feat, "test");
            var stealth = HideFrom(hero, foe);
            var strikes = SEntMan.System<CFStrikeSystem>();
            Pool(hero).Stamina = 1f;
            Assert.That(strikes.TryFeatStrike(hero, foe), Is.False);
            Assert.That(stealth.Active, Is.True);
            Pool(hero).Stamina = 3f;
            Assert.That(strikes.TryFeatStrike(hero, foe), Is.True);
            Assert.That(SEntMan.System<CFConditionSystem>().IsOffGuardTo(foe, hero), Is.True);
            Assert.That(stealth.Active, Is.False);
            Assert.That(Pool(hero).Stamina, Is.EqualTo(1f));
            Assert.That(Pool(hero).MapAttacks, Is.EqualTo(2));
        });
    }

    [TestCase(4, false)]
    [TestCase(5, false)]
    [TestCase(4, true)]
    public async Task OriginalSpearEmbedsOnlyAtFinalHit(int secondX, bool miss)
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 7, 2), avoidStructures: true);
        EntityUid hero = default, first = default, second = default, ally = default, third = default, spear = default;
        await Server.WaitAssertion(() =>
        {
            hero = Spawn("CFTossHero", 0);
            first = Spawn("CFTossFoe", 2);
            second = Spawn("CFTossFoe", secondX);
            third = Spawn("CFTossFoe", 6);
            ally = Spawn("CFTossHero", 2, 1);
            if (miss)
                Stats(first).ArmorClass = 1000;
            var action = Grant(hero);
            spear = Spawn("CFSpear", 0);
            Assert.That(Hands.TryPickupAnyHand(hero, spear));
            Pool(hero).MapAttacks = 1;
            Assert.That(Attempt(hero, action.Owner, first));
            Actions.PerformAction(hero, action, new CFActivityTargetEvent { Target = first });
            Assert.That(Hands.IsHolding(hero, spear), Is.False);
            Assert.That(SEntMan.GetComponent<ThrownItemComponent>(spear).Thrower, Is.EqualTo(hero));
            Assert.That(SEntMan.GetComponent<CFReboundingFlightComponent>(spear).MapPenalty, Is.EqualTo(CFMelee.MapPenalty(1, false)));
            Assert.That(Pool(hero).Stamina, Is.EqualTo(1f));
            Assert.That(Pool(hero).Flourished);
        });

        await Pair.RunSeconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            var rebound = !miss && secondX == 4;
            Assert.That(Stats(first).CurrentHp < 5000, Is.EqualTo(!miss));
            Assert.That(Stats(second).CurrentHp < 5000, Is.EqualTo(rebound));
            Assert.That(Stats(ally).CurrentHp, Is.EqualTo(5000));
            Assert.That(Stats(third).CurrentHp, Is.EqualTo(5000));
            Assert.That(Pool(hero).MapAttacks, Is.EqualTo(rebound ? 3 : 2));
            Assert.That(Pool(hero).Stamina, Is.EqualTo(1f).Within(0.001f));
            Assert.That(SEntMan.HasComponent<ThrownItemComponent>(spear), Is.False);
            Assert.That(SEntMan.HasComponent<CFReboundingFlightComponent>(spear), Is.False);
            EntityUid? expected = miss ? null : rebound ? second : first;
            Assert.That(SEntMan.GetComponent<EmbeddableProjectileComponent>(spear).EmbeddedIntoUid, Is.EqualTo(expected));
        });
    }

    [Test]
    public async Task DuplicateContactsCannotSpendAnotherAttackOrTransferTheRebound()
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 6, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn("CFTossHero", 0);
            var first = Spawn("CFTossFoe", 2);
            var second = Spawn("CFTossFoe", 3);
            var other = Spawn("CFTossFoe", 4);
            var spear = Spawn("CFSpear", 0);
            var action = Grant(hero);
            Assert.That(Hands.TryPickupAnyHand(hero, spear));
            var stealth = HideFrom(hero, first);
            Actions.PerformAction(hero, action, new CFActivityTargetEvent { Target = first });
            Assert.That(stealth.Active, Is.True);
            Assert.That(stealth.RevealAt, Is.Not.Null);
            var thrown = SEntMan.GetComponent<ThrownItemComponent>(spear);
            var flight = SEntMan.GetComponent<CFReboundingFlightComponent>(spear);
            void Contact(EntityUid mob)
            {
                var hit = new ThrowDoHitEvent(spear, mob, thrown);
                SEntMan.EventBus.RaiseLocalEvent(spear, ref hit);
            }
            Contact(first);
            Assert.That(stealth.Active, Is.False);
            Assert.That(SEntMan.System<CFConditionSystem>().IsOffGuardTo(first, hero), Is.True);
            Assert.That(flight.Second, Is.EqualTo(second));
            Assert.That(SEntMan.GetComponent<ThrownItemComponent>(spear), Is.SameAs(thrown));
            Assert.That(SEntMan.GetComponent<EmbeddableProjectileComponent>(spear).EmbeddedIntoUid, Is.Null);
            Contact(first);
            Contact(other);
            Assert.That(Pool(hero).MapAttacks, Is.EqualTo(1));
            Assert.That(flight.MapPenalty, Is.Zero);
            Contact(second);
            Assert.That(Pool(hero).MapAttacks, Is.EqualTo(2));
            Assert.That(SEntMan.GetComponent<EmbeddableProjectileComponent>(spear).EmbeddedIntoUid, Is.EqualTo(second));
            Contact(second);
            Assert.That(Pool(hero).MapAttacks, Is.EqualTo(2));
            Assert.That(Stats(other).CurrentHp, Is.EqualTo(5000));
        });
    }

    [Test]
    public async Task InvalidLaunchKeepsTheWeaponAndActions()
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 5, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn("CFTossHero", 0);
            var foe = Spawn("CFTossFoe", 2);
            var ally = Spawn("CFTossHero", 3);
            var action = Grant(hero);
            Assert.That(Attempt(hero, action.Owner, foe), Is.False);
            var sword = Spawn("CFLongsword", 0);
            Assert.That(Hands.TryPickupAnyHand(hero, sword));
            Assert.That(Attempt(hero, action.Owner, foe), Is.False);
            Actions.PerformAction(hero, action, new CFActivityTargetEvent { Target = foe });
            Assert.That(Hands.IsHolding(hero, sword));
            Assert.That(Pool(hero).Stamina, Is.EqualTo(3f));
            Assert.That(Pool(hero).Flourished, Is.False);
            Assert.That(Hands.TryDrop(hero, sword));
            var spear = Spawn("CFSpear", 0);
            Assert.That(Hands.TryPickupAnyHand(hero, spear));
            Assert.That(Attempt(hero, action.Owner, ally), Is.False);
            Pool(hero).Flourished = true;
            Assert.That(Attempt(hero, action.Owner, foe), Is.False);
            Assert.That(Hands.IsHolding(hero, spear));
        });
    }
}
