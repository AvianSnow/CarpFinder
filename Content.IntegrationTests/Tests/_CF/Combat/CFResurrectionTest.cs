using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Character;
using Content.Server.CF.Rest;
using Content.Server.CF.Resurrection;
using Content.Server.CF.Shop;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Resurrection;
using Content.Shared.CF.Shop;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Combat;

/// <summary>
/// The Resurrection Gem: used on a dead player character, worn by one who dies, and conjured by the Resurrect spell.
/// The test hero rolls Religion at +3 against the gem's DC 12, and the dice are passed in, so each result is exact:
/// 20 is a critical success, 10 a success, 5 a failure and 1 a critical failure.
/// </summary>
[TestFixture]
[TestOf(typeof(CFResurrectionSystem))]
public sealed class CFResurrectionTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 2, 1);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFResurrectionTestHero
  components:
  - type: CFCombatant
    level: 1
    armorClass: 12
    maxHp: 20
    currentHp: 20
    trainedSkills: [Religion]
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFFaction
    faction: Neutral
  - type: CFPlayerCharacter

- type: entity
  parent: CFResurrectionTestHero
  id: CFResurrectionTestLayman
  components:
  - type: CFCombatant
    trainedSkills: [Athletics]

- type: entity
  parent: CFResurrectionTestHero
  id: CFResurrectionTestScholar
  components:
  - type: CFCombatant
    trainedSkills: [Society]

- type: entity
  parent: CFResurrectionTestHero
  id: CFResurrectionTestArchmage
  components:
  - type: CFCombatant
    level: 8

- type: entity
  parent: MobHuman
  id: CFResurrectionTestBeast
  components:
  - type: CFCombatant
    level: 1
    armorClass: 12
    maxHp: 20
    currentHp: 20
  - type: CFAbilityScore
";

    private static readonly EntProtoId SpellId = "CFResurrect";
    private static readonly EntProtoId GemId = "CFResurrectionGem";

    private CFDevMap _map = default!;

    private CFResurrectionSystem Resurrection => SEntMan.System<CFResurrectionSystem>();

    private CFDyingSystem Dying => SEntMan.System<CFDyingSystem>();

    private MobStateSystem Mobs => SEntMan.System<MobStateSystem>();

    private CFConditionSystem Conditions => SEntMan.System<CFConditionSystem>();

    private EntityUid SpawnHere(string id)
    {
        return SEntMan.SpawnAttachedTo(id, _map.Local(0, 0));
    }

    private CFCombatantComponent Combat(EntityUid uid)
    {
        return SEntMan.GetComponent<CFCombatantComponent>(uid);
    }

    private Entity<CFResurrectionGemComponent> Gem()
    {
        var uid = SpawnHere("CFResurrectionGem");
        return (uid, SEntMan.GetComponent<CFResurrectionGemComponent>(uid));
    }

    private EntityUid Dead(string id = "CFResurrectionTestHero")
    {
        var body = SpawnHere(id);
        Dying.Kill(body);
        Assert.That(Mobs.IsDead(body), "The test needs a dead body.");
        return body;
    }

    /// <summary>A hero who dies with a gem round the neck that will roll <paramref name="roll"/>.</summary>
    private (EntityUid Hero, EntityUid Gem) DieWearing(int roll, string id = "CFResurrectionTestHero")
    {
        var hero = SpawnHere(id);
        var gem = Gem();
        gem.Comp.NextRoll = roll;
        Assert.That(SEntMan.System<InventorySystem>().TryEquip(hero, gem, CFResurrectionSystem.WornSlot, force: true));
        Dying.Kill(hero);
        return (hero, gem);
    }

    [Test]
    public async Task ADeadCreatureComesBack()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var weak = Dead();
            Dying.Resurrect(weak, fullHp: false);
            var whole = Dead();
            Dying.Resurrect(whole, fullHp: true);

            Assert.Multiple(() =>
            {
                Assert.That(Mobs.IsAlive(weak));
                Assert.That(Combat(weak).CurrentHp, Is.EqualTo(1));
                Assert.That(Combat(weak).Dying, Is.Zero);
                Assert.That(Mobs.IsAlive(whole));
                Assert.That(Combat(whole).CurrentHp, Is.EqualTo(20));
            });
        });
    }

    [Test]
    public async Task TheGemRaisesByDegree()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid critGem = default, successGem = default, failGem = default, critFailGem = default;
        EntityUid raisedWeak = default;
        await Server.WaitAssertion(() =>
        {
            var user = SpawnHere("CFResurrectionTestHero");

            var full = Dead();
            var gem = Gem();
            critGem = gem;
            Assert.That(Resurrection.Apply(gem, user, full, 20), Is.EqualTo(CFDegree.CriticalSuccess));
            Assert.That(Mobs.IsAlive(full));
            Assert.That(Combat(full).CurrentHp, Is.EqualTo(20));
            Assert.That(Conditions.Value(full, CFConditionKind.Drained), Is.Zero);

            raisedWeak = Dead();
            gem = Gem();
            successGem = gem;
            Assert.That(Resurrection.Apply(gem, user, raisedWeak, 10), Is.EqualTo(CFDegree.Success));
            Assert.That(Mobs.IsAlive(raisedWeak));
            Assert.That(Combat(raisedWeak).CurrentHp, Is.EqualTo(1));
            Assert.That(Conditions.Value(raisedWeak, CFConditionKind.Drained), Is.EqualTo(1));
            Assert.That(Conditions.Value(raisedWeak, CFConditionKind.Enfeebled), Is.EqualTo(1));
            Assert.That(Conditions.Clumsy(raisedWeak), Is.EqualTo(1));

            var still = Dead();
            gem = Gem();
            failGem = gem;
            Assert.That(Resurrection.Apply(gem, user, still, 5), Is.EqualTo(CFDegree.Failure));
            Assert.That(Mobs.IsDead(still));

            var lost = Dead();
            gem = Gem();
            critFailGem = gem;
            Assert.That(Resurrection.Apply(gem, user, lost, 1), Is.EqualTo(CFDegree.CriticalFailure));
            Assert.That(Mobs.IsDead(lost));
        });

        await Server.WaitRunTicks(5);
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.Deleted(critGem), "A critical success spends the gem.");
                Assert.That(SEntMan.Deleted(successGem), "A success spends the gem.");
                Assert.That(SEntMan.Deleted(failGem), Is.False, "A failure keeps the gem.");
                Assert.That(SEntMan.Deleted(critFailGem), "A critical failure shatters the gem.");
            });

            SEntMan.System<CFLongRestSystem>().LongRest(raisedWeak);
            Assert.That(Conditions.Value(raisedWeak, CFConditionKind.Drained), Is.Zero);
            Assert.That(Conditions.Value(raisedWeak, CFConditionKind.Enfeebled), Is.Zero);
        });

        await Server.WaitRunTicks(120);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Conditions.Clumsy(raisedWeak), Is.Zero, "A long rest ends the sickness.");
        });
    }

    [Test]
    public async Task OnlyTheTrainedRaiseOnlyDeadPlayers()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var layman = SpawnHere("CFResurrectionTestLayman");
            var scholar = SpawnHere("CFResurrectionTestScholar");
            var priest = SpawnHere("CFResurrectionTestHero");
            var gem = Gem();
            var body = Dead();

            Assert.Multiple(() =>
            {
                Assert.That(Resurrection.TryBestSkill(layman, out _, out _), Is.False);
                Assert.That(Resurrection.TryBestSkill(scholar, out var society, out var bonus) && society == "Society" && bonus == 3);
                Assert.That(Resurrection.TryBestSkill(priest, out var religion, out _) && religion == "Religion");
                Assert.That(Resurrection.TryBegin(gem, layman, body), Is.False, "An untrained user cannot begin.");
                Assert.That(Resurrection.CanRaise(body));
                Assert.That(Resurrection.CanRaise(priest), Is.False, "The living are not raised.");
                Assert.That(Resurrection.CanRaise(Dead("CFResurrectionTestBeast")), Is.False, "Only player characters are raised.");
                Assert.That(Resurrection.TryBegin(gem, priest, body), "A trained user begins the ritual.");
            });
        });
    }

    [Test]
    public async Task WornItRollsBeforeDeath()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        (EntityUid Hero, EntityUid Gem) saved = default, weak = default, failed = default, shattered = default, layman = default;
        await Server.WaitAssertion(() =>
        {
            saved = DieWearing(20);
            weak = DieWearing(10);
            failed = DieWearing(5);
            shattered = DieWearing(1);
            layman = DieWearing(20, "CFResurrectionTestLayman");
        });

        await Server.WaitRunTicks(5);
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(Mobs.IsAlive(saved.Hero));
                Assert.That(Combat(saved.Hero).CurrentHp, Is.EqualTo(20));
                Assert.That(SEntMan.Deleted(saved.Gem));

                Assert.That(Mobs.IsAlive(weak.Hero));
                Assert.That(Combat(weak.Hero).CurrentHp, Is.EqualTo(1));
                Assert.That(Conditions.Value(weak.Hero, CFConditionKind.Drained), Is.EqualTo(1));
                Assert.That(SEntMan.Deleted(weak.Gem));

                Assert.That(Mobs.IsDead(failed.Hero));
                Assert.That(SEntMan.Deleted(failed.Gem), Is.False, "A failure leaves the gem on the body.");

                Assert.That(Mobs.IsDead(shattered.Hero));
                Assert.That(SEntMan.Deleted(shattered.Gem));

                Assert.That(Mobs.IsDead(layman.Hero), "A wearer trained in none of the skills gets no roll.");
                Assert.That(SEntMan.Deleted(layman.Gem), Is.False);
            });
        });
    }

    [Test]
    public async Task ItSavesAWearerBeatenDown()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = SpawnHere("CFResurrectionTestHero");
            var foe = SpawnHere("CFResurrectionTestBeast");
            var gem = Gem();
            gem.Comp.NextRoll = 20;
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(hero, gem, CFResurrectionSystem.WornSlot, force: true));

            var effects = SEntMan.System<Content.Shared.CF.Effects.CFEffectSystem>();
            for (var i = 0; i < 8 && SEntMan.HasComponent<CFResurrectionGemComponent>(gem) && !SEntMan.IsQueuedForDeletion(gem); i++)
            {
                effects.DealDamage(foe, hero, 100, "Slashing", false);
            }

            Assert.Multiple(() =>
            {
                Assert.That(Mobs.IsAlive(hero), "The gem caught the blow that would have killed.");
                Assert.That(Combat(hero).CurrentHp, Is.EqualTo(20));
                Assert.That(Combat(hero).Dying, Is.Zero);
                Assert.That(SEntMan.IsQueuedForDeletion(gem));
            });
        });
    }

    [Test]
    public async Task TheSpellMakesAGemForItsPrice()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var coins = SEntMan.System<CFCoinSystem>();
            var hands = SEntMan.System<SharedHandsSystem>();

            EntityUid Caster(string id, int copper)
            {
                var mob = SpawnHere(id);
                var wallet = SpawnHere("CFWallet");
                Assert.That(hands.TryPickupAnyHand(mob, wallet));
                coins.PayInto(wallet, mob, copper);
                return mob;
            }

            bool HoldsGem(EntityUid mob)
            {
                foreach (var held in hands.EnumerateHeld(mob))
                {
                    if (SEntMan.HasComponent<CFResurrectionGemComponent>(held))
                        return true;
                }

                return false;
            }

            var archmage = Caster("CFResurrectionTestArchmage", 7500);
            var poor = Caster("CFResurrectionTestArchmage", 7400);
            var novice = Caster("CFResurrectionTestHero", 7500);

            var spell = Server.ProtoMan.Index(SpellId);
            Assert.That(spell.TryComp<Content.Shared.CF.Effects.CFDegreeEffectsComponent>(out var effects, SEntMan.ComponentFactory));
            var conjure = (Content.Shared.CF.Effects.CFConjureItemEffect) effects!.Effects[0];

            Assert.Multiple(() =>
            {
                Assert.That(conjure.Copper, Is.EqualTo(7500));
                Assert.That(conjure.MinLevel, Is.EqualTo(8));
                Assert.That(Resurrection.TryConjure(archmage, conjure.Prototype, conjure.Copper, conjure.MinLevel));
                Assert.That(HoldsGem(archmage));
                Assert.That(coins.Total(archmage), Is.Zero);

                Assert.That(Resurrection.TryConjure(poor, conjure.Prototype, conjure.Copper, conjure.MinLevel), Is.False);
                Assert.That(coins.Total(poor), Is.EqualTo(7400));

                Assert.That(Resurrection.TryConjure(novice, conjure.Prototype, conjure.Copper, conjure.MinLevel), Is.False);
                Assert.That(coins.Total(novice), Is.EqualTo(7500));
                Assert.That(HoldsGem(novice), Is.False);
            });
        });
    }

    [Test]
    public async Task TheGemCostsAHundredGold()
    {
        await Server.WaitAssertion(() =>
        {
            var gem = Server.ProtoMan.Index(GemId);
            Assert.That(gem.TryComp<CFItemPriceComponent>(out var price, SEntMan.ComponentFactory));
            Assert.That(price!.Copper, Is.EqualTo(10000));
        });
    }
}
