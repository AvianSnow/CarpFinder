using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Spells;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Combat;

/// <summary>The Multiple Attack Penalty the HUD shows for what is in hand.</summary>
[TestFixture]
[TestOf(typeof(CFStrikeSystem))]
public sealed class CFMapPenaltyTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 2, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFMapHero
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 20
    currentHp: 20
  - type: CFAbilityScore
  - type: CFCombatOptions

- type: entity
  parent: CFMapHero
  id: CFMapRegenHero
  components:
  - type: CFActionPool
    maxActions: 3
    npcRegenSeconds: 1
";

    private CFDevMap _map = default!;

    private CFStrikeSystem Strikes => SEntMan.System<CFStrikeSystem>();

    /// <summary>A hero that has already made <paramref name="attacks"/> attacks, holding <paramref name="item"/>.</summary>
    private EntityUid Hero(int attacks, string item = null)
    {
        var hero = SEntMan.SpawnAttachedTo("CFMapHero", _map.Local(0, 0));
        SEntMan.EnsureComponent<CFActionPoolComponent>(hero).MapAttacks = attacks;
        if (item == null)
            return hero;

        var uid = SEntMan.SpawnAttachedTo(item, _map.Local(0, 0));
        var hands = SEntMan.System<SharedHandsSystem>();
        Assert.That(hands.TryPickupAnyHand(hero, uid, checkActionBlocker: false));
        Assert.That(hands.TryGetActiveItem(hero, out var held) && held == uid, "The item has to be the one in use.");
        return hero;
    }

    [Test]
    public async Task PenaltyFollowsTheWeaponInHand()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Strikes.NextStrikeMapPenalty(Hero(0, "CFLongsword")), Is.Zero, "The first Strike has no penalty.");

            Assert.That(Strikes.NextStrikeMapPenalty(Hero(1, "CFLongsword")), Is.EqualTo(-5));
            Assert.That(Strikes.NextStrikeMapPenalty(Hero(2, "CFLongsword")), Is.EqualTo(-10));
            Assert.That(Strikes.NextStrikeMapPenalty(Hero(5, "CFLongsword")), Is.EqualTo(-10), "It stops at the third step.");

            Assert.That(Strikes.NextStrikeMapPenalty(Hero(1, "CFDagger")), Is.EqualTo(-4), "A dagger is agile.");
            Assert.That(Strikes.NextStrikeMapPenalty(Hero(2, "CFDagger")), Is.EqualTo(-8));

            Assert.That(Strikes.NextStrikeMapPenalty(Hero(1)), Is.EqualTo(-4), "Fists are agile.");
            Assert.That(Strikes.NextStrikeMapPenalty(Hero(1, "CFLongbow")), Is.EqualTo(-5), "A bow is not fists.");
        });
    }

    /// <summary>Shove, Trip, Grapple and Disarm take the penalty and count, as Strikes do.</summary>
    [Test]
    public async Task ManeuversCountTowardIt()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var pools = SEntMan.System<CFActionPoolSystem>();
            var maneuvers = SEntMan.System<CFManeuverSystem>();
            var hero = SEntMan.SpawnAttachedTo("CFMapRegenHero", _map.Local(0, 0));
            var foe = SEntMan.SpawnAttachedTo("CFMapHero", _map.Local(1, 0));
            var pool = SEntMan.GetComponent<CFActionPoolComponent>(hero);
            pool.MaxActions = 10;
            pool.Stamina = 10f;

            maneuvers.TryTrip(hero, foe);
            Assert.That(pool.MapAttacks, Is.EqualTo(1), "A Trip counts.");

            maneuvers.TryGrapple(hero, foe);
            Assert.That(pool.MapAttacks, Is.EqualTo(2), "A Grapple counts.");

            // An empty hand Shoves someone holding nothing, and Disarms someone holding something.
            Assert.That(maneuvers.TryManeuver(hero, foe), Is.EqualTo(CFManeuver.Shove));
            Assert.That(pool.MapAttacks, Is.EqualTo(3), "A Shove counts.");

            var sword = SEntMan.SpawnAttachedTo("CFLongsword", SEntMan.GetComponent<TransformComponent>(foe).Coordinates);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(foe, sword, checkActionBlocker: false));
            SEntMan.GetComponent<CFCombatantComponent>(hero).TrainedSkills.Add("Athletics");
            Assert.That(maneuvers.TryManeuver(hero, foe), Is.EqualTo(CFManeuver.Disarm));
            Assert.That(pool.MapAttacks, Is.EqualTo(4), "A Disarm counts.");

            // What each takes, from the stage it starts at.
            pool.MapAttacks = 0;
            Assert.Multiple(() =>
            {
                Assert.That(pools.TakeAttackMap(hero, CFAttackMap.Count), Is.Zero, "The first attack has no penalty.");
                Assert.That(pools.TakeAttackMap(hero, CFAttackMap.Count), Is.EqualTo(-5), "A maneuver is never agile.");
                Assert.That(pool.MapAttacks, Is.EqualTo(2));
                Assert.That(pools.TakeAttackMap(hero, CFAttackMap.WithStrike), Is.EqualTo(-5), "Slam Down's Trip takes its Strike's penalty...");
                Assert.That(pool.MapAttacks, Is.EqualTo(3), "...and still counts.");
                Assert.That(pools.TakeAttackMap(hero, CFAttackMap.AfterStrike), Is.EqualTo(-10), "A monster's Knockdown takes its Strike's...");
                Assert.That(pool.MapAttacks, Is.EqualTo(3), "...and does not count.");
                Assert.That(pools.TakeAttackMap(hero, CFAttackMap.None), Is.Zero, "A tactic's Shove takes none.");
                Assert.That(pool.MapAttacks, Is.EqualTo(3));
            });
        });
    }

    /// <summary>
    /// Attack, then a cantrip with no attack roll, then one action back: the cantrip leaves MAP alone,
    /// and the action regained takes its stage off.
    /// </summary>
    [Test]
    public async Task EachActionRegainedTakesAStageOff()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var pools = SEntMan.System<CFActionPoolSystem>();
        var actions = SEntMan.System<SharedActionsSystem>();
        EntityUid hero = default;

        await Server.WaitAssertion(() =>
        {
            hero = SEntMan.SpawnAttachedTo("CFMapRegenHero", _map.Local(0, 0));
            var sword = SEntMan.SpawnAttachedTo("CFLongsword", _map.Local(0, 0));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(hero, sword, checkActionBlocker: false));
            Assert.That(SEntMan.System<CFCharacterFeatureSystem>().GrantSpell(hero, "Shield"));

            // A Strike: one action, one stage.
            Assert.That(pools.TrySpendActions(hero, 1));
            pools.CountAttack(hero);
            Assert.That(Strikes.NextStrikeMapPenalty(hero), Is.EqualTo(-5));

            // Shield: one more action, and no attack roll.
            var shield = actions.GetActions(hero)
                .First(a => SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == "CFShield");
            actions.PerformAction(hero, shield, new CFSpellCastInstantEvent());

            var pool = SEntMan.GetComponent<CFActionPoolComponent>(hero);
            Assert.Multiple(() =>
            {
                Assert.That(pools.ReadyCount(hero), Is.EqualTo(1), "Shield cost an action.");
                Assert.That(pool.MapAttacks, Is.EqualTo(1), "Shield made no attack roll.");
                Assert.That(Strikes.NextStrikeMapPenalty(hero), Is.EqualTo(-5));
                Assert.That(pools.MapPenalty(hero, agile: true), Is.EqualTo(-4));
            });
        });

        // One action back, of three: not a full pool, and MAP is gone all the same.
        await Pair.RunSeconds(1.2f);
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(pools.ReadyCount(hero), Is.EqualTo(2));
                Assert.That(Strikes.NextStrikeMapPenalty(hero), Is.Zero);
            });

            // Three attacks and no actions left: one back is -5, not -10.
            var pool = SEntMan.GetComponent<CFActionPoolComponent>(hero);
            pool.Stamina = 0f;
            pool.RegenProgress = 0f;
            pool.MapAttacks = 3;
        });

        await Pair.RunSeconds(1.2f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(pools.ReadyCount(hero), Is.EqualTo(1));
            Assert.That(Strikes.NextStrikeMapPenalty(hero), Is.EqualTo(-5), "The third stage is the second.");
        });

        // A second action back clears the rest, still short of a full pool.
        await Pair.RunSeconds(1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(pools.ReadyCount(hero), Is.EqualTo(2));
            Assert.That(Strikes.NextStrikeMapPenalty(hero), Is.Zero);
        });
    }
}
