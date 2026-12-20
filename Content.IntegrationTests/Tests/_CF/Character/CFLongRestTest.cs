using Content.Server.CF.Rest;
using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Character;
using Content.Shared.Bed.Sleep;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.StatusEffectNew;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Character;

/// <summary>Falling asleep in a bed restores a character. Falling asleep anywhere else does not.</summary>
[TestFixture]
[TestOf(typeof(CFLongRestSystem))]
public sealed class CFLongRestTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 2, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFRestHero
  components:
  - type: CFCombatant
    level: 1
    maxHp: 20
    currentHp: 5
    wounded: 2
  - type: CFAbilityScore
  - type: CFSpellbook
    entries:
    - id: main
      slots: [ 5, 2, 1 ]
      expended: [ 0, 2, 1 ]
  - type: CFFocusPool
    focusPoints: 1
    focusSpent: 1
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: MobHuman
  id: CFRestFoe
  components:
  - type: CFCombatant
    level: 1
    maxHp: 20
    currentHp: 20
  - type: CFAbilityScore
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''
";

    private CFDevMap _map = default!;

    private void AssertTired(EntityUid hero)
    {
        var book = CFCastingEntries.EnsureMain(SEntMan.GetComponent<CFSpellbookComponent>(hero));
        Assert.That(SEntMan.GetComponent<CFCombatantComponent>(hero).CurrentHp, Is.EqualTo(5));
        Assert.That(book.Expended, Is.EqualTo(new List<int> { 0, 2, 1 }));
    }

    [Test]
    public async Task SleepingInABedIsALongRest()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("CFRestHero", _map.Local(0, 0));
            var bed = SEntMan.SpawnAttachedTo("CFWoodenBed", _map.Local(0, 0));
            var sleeping = SEntMan.System<SleepingSystem>();

            Assert.That(SEntMan.System<SharedBuckleSystem>().TryBuckle(hero, hero, bed));
            AssertTired(hero);

            Assert.That(sleeping.TrySleeping(hero));

            var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);
            var book = CFCastingEntries.EnsureMain(SEntMan.GetComponent<CFSpellbookComponent>(hero));
            Assert.Multiple(() =>
            {
                Assert.That(combat.CurrentHp, Is.EqualTo(20));
                Assert.That(combat.Wounded, Is.Zero);
                Assert.That(book.Expended, Is.EqualTo(new List<int> { 0, 0, 0 }));
                Assert.That(SEntMan.GetComponent<Content.Shared.CF.Spells.CFFocusPoolComponent>(hero).FocusSpent, Is.Zero);
                Assert.That(SEntMan.HasComponent<SleepingComponent>(hero), "A rest does not wake them.");
            });
        });
    }

    private EntityUid HeroInBed()
    {
        var hero = SEntMan.SpawnAttachedTo("CFRestHero", _map.Local(0, 0));
        var bed = SEntMan.SpawnAttachedTo("CFWoodenBed", _map.Local(0, 0));
        Assert.That(SEntMan.System<SharedBuckleSystem>().TryBuckle(hero, hero, bed));
        return hero;
    }

    [Test]
    public async Task WakingEarlyCancelsAutomaticUnbuckling()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default;
        await Server.WaitAssertion(() =>
        {
            hero = HeroInBed();
            var sleeping = SEntMan.System<SleepingSystem>();
            Assert.That(sleeping.TrySleeping(hero));
            Assert.That(sleeping.TryWaking(hero));
            Assert.That(SEntMan.HasComponent<CFBedSleepComponent>(hero), Is.False);
        });

        await Pair.RunSeconds(16);
        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<BuckleComponent>(hero).Buckled));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task BedTimerCannotEndForcedSleep(bool startedVoluntarily)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default;
        await Server.WaitAssertion(() =>
        {
            hero = HeroInBed();
            if (startedVoluntarily)
                Assert.That(SEntMan.System<SleepingSystem>().TrySleeping(hero));

            var effects = SEntMan.System<StatusEffectsSystem>();
            Assert.That(effects.TryAddStatusEffectDuration(hero, SleepingSystem.StatusEffectForcedSleeping, null));
            Assert.That(SEntMan.HasComponent<CFBedSleepComponent>(hero), Is.EqualTo(startedVoluntarily));
        });

        await Pair.RunSeconds(16);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<SleepingComponent>(hero));
            Assert.That(SEntMan.GetComponent<BuckleComponent>(hero).Buckled);
        });
    }

    [Test]
    public async Task AnEnemyCloseByStopsTheRestUntilItIsDead()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = HeroInBed();
            var foe = SEntMan.SpawnAttachedTo("CFRestFoe", _map.Local(1, 0));
            var sleeping = SEntMan.System<SleepingSystem>();

            Assert.That(sleeping.TrySleeping(hero), Is.False);
            AssertTired(hero);
            Assert.That(SEntMan.HasComponent<SleepingComponent>(hero), Is.False);

            SEntMan.System<MobStateSystem>().ChangeMobState(foe, MobState.Dead);

            Assert.That(sleeping.TrySleeping(hero));
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(hero).CurrentHp, Is.EqualTo(20));
        });
    }

    [Test]
    public async Task AnEnemyDoesNotStopSleepingOnTheFloor()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("CFRestHero", _map.Local(0, 0));
            SEntMan.SpawnAttachedTo("CFRestFoe", _map.Local(1, 0));

            Assert.That(SEntMan.System<SleepingSystem>().TrySleeping(hero));
        });
    }

    [Test]
    public async Task ARestHasToWaitForItsCooldown()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = HeroInBed();
            var sleeping = SEntMan.System<SleepingSystem>();
            var rest = SEntMan.System<CFLongRestSystem>();
            var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);

            Assert.That(sleeping.TrySleeping(hero));
            Assert.That(rest.MinutesLeft(hero), Is.EqualTo(15));

            SEntMan.RemoveComponent<SleepingComponent>(hero);
            combat.CurrentHp = 5;

            Assert.That(sleeping.TrySleeping(hero), Is.False, "Too soon.");
            Assert.That(combat.CurrentHp, Is.EqualTo(5));

            SEntMan.GetComponent<CFRestCooldownComponent>(hero).ReadyAt = SGameTiming.CurTime;

            Assert.That(sleeping.TrySleeping(hero));
            Assert.That(combat.CurrentHp, Is.EqualTo(20));
        });
    }

    [Test]
    public async Task SleepingOnTheFloorRestoresNothing()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("CFRestHero", _map.Local(0, 0));

            Assert.That(SEntMan.System<SleepingSystem>().TrySleeping(hero));
            Assert.That(SEntMan.HasComponent<CFBedSleepComponent>(hero), Is.False);

            AssertTired(hero);
        });
    }

    [Test]
    public async Task ARestDoesNotReviveTheDying()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("CFRestHero", _map.Local(0, 0));
            var dying = SEntMan.System<CFDyingSystem>();
            var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);
            SEntMan.System<Content.Shared.CF.Effects.CFEffectSystem>().DealDamage(hero, hero, 1000, "Slashing", false);
            Assert.That(SEntMan.System<MobStateSystem>().IsAlive(hero), Is.False);

            dying.RestoreFully(hero);

            Assert.That(combat.CurrentHp, Is.Zero);
        });
    }
}
