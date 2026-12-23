using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Actions;
using Content.Server.CF.Rest;
using Content.Shared.Bed.Sleep;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Detection;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Character;

[TestFixture]
public sealed class CFSpriteDreamsTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };
    private static readonly Box2i Footprint = new(-1, -1, 4, 2);

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFSpriteDreamsTestHero
  components:
  - type: CFCombatant
    level: 5
    armorClass: 18
    maxHp: 50
    currentHp: 50
  - type: CFAbilityScore
";

    private void Learn(EntityUid uid, string feat)
    {
        SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(uid, Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>(feat)));
    }

    [Test]
    public async Task CoinCanBeCarriedAndWakingReleasesTheSprite()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("CFSpriteDreamsTestHero", map.Local(0, 0));
            var carrier = SEntMan.SpawnAttachedTo("CFSpriteDreamsTestHero", map.Local(1, 0));
            var original = SEntMan.GetComponent<MetaDataComponent>(hero).EntityName;
            Learn(hero, "CFCharmedSleep");
            SEntMan.EnsureComponent<SleepingComponent>(hero);
            var charm = SEntMan.GetComponent<CFCharmedObjectComponent>(hero);
            var disguise = SEntMan.System<CFCharmedSleepSystem>();
            Assert.That(disguise.Bonus(hero, SEntMan.GetComponent<CFCombatantComponent>(hero)), Is.EqualTo(9));
            var fooled = disguise.Fooled(hero, charm, carrier);
            Assert.That(disguise.Fooled(hero, charm, carrier), Is.EqualTo(fooled));
            Assert.That(charm.Fooled, Has.Count.EqualTo(1));
            Assert.That(SEntMan.GetComponent<ItemComponent>(hero).Size.Id, Is.EqualTo("Tiny"));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(carrier, hero, animate: false));
            SEntMan.RemoveComponent<SleepingComponent>(hero);
            Assert.That(SEntMan.HasComponent<CFCharmedObjectComponent>(hero), Is.False);
            Assert.That(SEntMan.HasComponent<ItemComponent>(hero), Is.False);
            Assert.That(SEntMan.GetComponent<TransformComponent>(hero).ParentUid, Is.Not.EqualTo(carrier));
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(hero).EntityName, Is.EqualTo(original));
        });
    }

    [Test]
    public async Task HeldObjectRemembersAnAttackAndAnswersOncePerRest()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid hero = default;
        EntityUid coin = default;
        await Server.WaitAssertion(() =>
        {
            hero = SEntMan.SpawnAttachedTo("CFSpriteDreamsTestHero", map.Local(0, 0));
            coin = SEntMan.SpawnAttachedTo("CFCopperCoin1", map.Local(0, 0));
            var attacker = SEntMan.SpawnAttachedTo("CFGoblinCommando", map.Local(2, 0));
            var reading = SEntMan.System<CFObjectReadingSystem>();
            Assert.That(reading.Ask(hero, coin, true), Is.False);
            Learn(hero, "CFSpeakwiththeSleeping");
            Assert.That(reading.Ask(hero, attacker, true), Is.False);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(hero, coin, animate: false));
            var hurt = new CFDamagedEvent(attacker, 3);
            SEntMan.EventBus.RaiseLocalEvent(hero, ref hurt);
            Assert.That(reading.Ask(hero, coin, true));
            var pending = SEntMan.GetComponent<CFSpiritAnswerComponent>(hero);
            Assert.That(pending.Answer, Does.Contain(SEntMan.GetComponent<MetaDataComponent>(attacker).EntityName));
            Assert.That(pending.Due, Is.EqualTo(SGameTiming.CurTime + TimeSpan.FromMinutes(1)));
            pending.Due = SGameTiming.CurTime;
        });
        await Server.WaitRunTicks(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<CFSpiritAnswerComponent>(hero), Is.False);
            var reading = SEntMan.System<CFObjectReadingSystem>();
            Assert.That(reading.Ask(hero, coin, false), Is.False);
            SEntMan.System<CFLongRestSystem>().LongRest(hero);
            Assert.That(reading.Ask(hero, coin, false));
            Assert.That(SEntMan.GetComponent<CFSpiritAnswerComponent>(hero).Answer,
                Does.Contain(SEntMan.GetComponent<MetaDataComponent>(hero).EntityName));
        });
    }
}
