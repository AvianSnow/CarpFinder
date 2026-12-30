using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.Ghost;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Party;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Combat;

/// <summary>A character at 0 Hit Points always gets out of it, one way or the other.</summary>
[TestFixture]
[TestOf(typeof(CFDyingSystem))]
public sealed class CFDownedTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 2, 1);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFDownedTestHero
  components:
  - type: CFCombatant
    level: 1
    armorClass: 1
    maxHp: 20
    currentHp: 20
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFFaction
    faction: Neutral
  - type: CFPlayerCharacter
";

    private CFDevMap _map = default!;

    private MobStateSystem Mobs => SEntMan.System<MobStateSystem>();
    private CFDyingSystem Dying => SEntMan.System<CFDyingSystem>();

    private CFCombatantComponent Combat(EntityUid uid) => SEntMan.GetComponent<CFCombatantComponent>(uid);

    private EntityUid Hero(int x = 0) => SEntMan.SpawnAttachedTo("CFDownedTestHero", _map.Local(x, 0));

    private void Hurt(EntityUid uid, int amount)
    {
        SEntMan.System<CFEffectSystem>().DealDamage(uid, uid, amount, "Slashing", false);
    }

    [TestCase("CFMobZombieShambler")]
    [TestCase("CFMobPlagueZombie")]
    public async Task AZombiesBlowStartsDeathSaves(string zombieId)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default;
        await Server.WaitAssertion(() =>
        {
            hero = Hero();
            Combat(hero).Wounded = 1;
            var zombie = SEntMan.SpawnAttachedTo(zombieId, _map.Local(1, 0));
            var strikes = SEntMan.System<CFStrikeSystem>();
            for (var i = 0; i < 100 && Combat(hero).CurrentHp > 0; i++)
            {
                strikes.ReactionStrike(zombie, hero);
            }

            SEntMan.DeleteEntity(zombie);
            Assert.That(Mobs.IsCritical(hero));
            Assert.That(Combat(hero).Dying, Is.GreaterThan(0));
            Assert.That(SEntMan.HasComponent<CFDyingTrackerComponent>(hero));
        });

        await Pair.RunSeconds(90);
        await Server.WaitAssertion(() => Assert.That(Mobs.IsCritical(hero), Is.False, "Fifteen checks settle it."));
    }

    [Test]
    public async Task AFistKnocksOutAndTheVictimWakes()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default;
        await Server.WaitAssertion(() =>
        {
            hero = Hero();
            var brawler = Hero(1);
            // Two players cannot hurt each other with PvP off.
            SEntMan.RemoveComponent<CFPlayerCharacterComponent>(brawler);
            var strikes = SEntMan.System<CFStrikeSystem>();
            for (var i = 0; i < 200 && Combat(hero).CurrentHp > 0; i++)
            {
                strikes.ReactionStrike(brawler, hero);
            }

            SEntMan.DeleteEntity(brawler);
            Assert.That(Mobs.IsCritical(hero));
            Assert.That(Combat(hero).Dying, Is.Zero, "Fists are nonlethal.");
        });

        await Pair.RunSeconds(70);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Mobs.IsAlive(hero));
            Assert.That(Combat(hero).CurrentHp, Is.EqualTo(1));
            Assert.That(Combat(hero).Wounded, Is.Zero, "It was never dying.");
        });
    }

    [Test]
    public async Task SuccumbingKills()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero();
            var minds = SEntMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(null, "Mira");
            minds.TransferTo(mind, hero);
            Hurt(hero, 100);
            Assert.That(Mobs.IsCritical(hero));

            Assert.That(SEntMan.System<GhostSystem>().OnGhostAttempt(mind, true, mind: mind.Comp));
            Assert.That(Mobs.IsDead(hero));
            Assert.That(Combat(hero).Dying, Is.Zero);
        });
    }

    [Test]
    public async Task HurtingABodyDoesNotBringItBackToDying()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero();
            Dying.Kill(hero);
            Assert.That(Mobs.IsDead(hero));

            Hurt(hero, 5);
            Assert.That(Mobs.IsDead(hero));
            Assert.That(Combat(hero).Dying, Is.Zero);
        });
    }

    /// <summary>The time limit holds even for one whose checks never end it, as regeneration keeps it from dying.</summary>
    [Test]
    public async Task FiveMinutesCriticalIsDeath()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default;
        await Server.WaitPost(() =>
        {
            hero = Hero();
            Hurt(hero, 100);
        });

        await Pair.RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Mobs.IsCritical(hero));
            SEntMan.GetComponent<CFDownedComponent>(hero).Since -= TimeSpan.FromSeconds(CFDyingSystem.MaxDownedSeconds);
        });

        await Pair.RunSeconds(1);
        await Server.WaitAssertion(() => Assert.That(Mobs.IsDead(hero)));
    }

    /// <summary>However a character came to be critical without dying, its checks start.</summary>
    [Test]
    public async Task CriticalWithNoDyingValueStartsDying()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default;
        await Server.WaitPost(() =>
        {
            hero = Hero();
            Hurt(hero, 100);
            Combat(hero).Dying = 0;
            SEntMan.RemoveComponent<CFDyingTrackerComponent>(hero);
        });

        await Pair.RunSeconds(7);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Combat(hero).Dying, Is.GreaterThan(0));
            Assert.That(SEntMan.HasComponent<CFDyingTrackerComponent>(hero));
        });
    }
}
