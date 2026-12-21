using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.Atmos.EntitySystems;
using Content.Server.CF.Combat;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Combat;

/// <summary>Stock damage and healing have to land on CF hit points, or a creature dies with all of them left.</summary>
[TestFixture]
[TestOf(typeof(CFStockDamageSystem))]
public sealed class CFStockDamageTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 2, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFStockDamageTestMob
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 100
    currentHp: 100
  - type: CFAbilityScore
  - type: CFCombatOptions

- type: entity
  parent: CFStockDamageTestMob
  id: CFStockDamageTestFrail
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 2
    currentHp: 2
    diesAtZeroHp: true
";

    private CFDevMap _map = default!;

    private EntityUid Burning(string id, float stacks = 10f)
    {
        var mob = SEntMan.SpawnAttachedTo(id, _map.Local(0, 0));
        SEntMan.System<ServerFlammableSystem>().AdjustFireStacks(mob, stacks, ignite: true);
        return mob;
    }

    private int Hp(EntityUid mob)
    {
        return SEntMan.GetComponent<CFCombatantComponent>(mob).CurrentHp;
    }

    [Test]
    public async Task BurningTakesHitPoints()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid mob = default;
        var hp = 0;
        await Server.WaitPost(() => mob = Burning("CFStockDamageTestMob"));

        await Pair.RunSeconds(13);

        await Server.WaitPost(() => hp = Hp(mob));
        Assert.That(hp, Is.LessThan(100));
    }

    /// <summary>What used to happen: dead on the damage bar with every hit point left.</summary>
    [Test]
    public async Task FireKillsThroughHitPoints()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid mob = default;
        var hp = -1;
        var dead = false;
        await Server.WaitPost(() => mob = Burning("CFStockDamageTestFrail"));

        await Pair.RunSeconds(20);

        await Server.WaitPost(() =>
        {
            hp = Hp(mob);
            dead = SEntMan.System<MobStateSystem>().IsDead(mob);
        });
        Assert.That(dead);
        Assert.That(hp, Is.EqualTo(0));
    }

    [Test]
    public async Task FireResistanceCounts()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid mob = default;
        var hp = 0;
        await Server.WaitPost(() =>
        {
            mob = Burning("CFStockDamageTestMob");
            SEntMan.System<CFBonusSystem>().AddResistance(mob, "Fire", 9999, false, 60f);
        });

        await Pair.RunSeconds(13);

        await Server.WaitPost(() => hp = Hp(mob));
        Assert.That(hp, Is.EqualTo(100));
    }

    private void Stock(EntityUid mob, string type, float amount)
    {
        var damage = new DamageSpecifier();
        damage.DamageDict[type] = amount;
        SEntMan.System<DamageableSystem>().TryChangeDamage(mob, damage);
    }

    /// <summary>Suffocation and a blow from nobody both come off the hit points, at 5 to 1, and not off the bar.</summary>
    [TestCase("Blunt")]
    [TestCase("Asphyxiation")]
    public async Task StockDamageTakesHitPoints(string type)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid mob = default;
        var hp = 0;
        await Server.WaitPost(() =>
        {
            mob = SEntMan.SpawnAttachedTo("CFStockDamageTestMob", _map.Local(0, 0));
            Stock(mob, type, 50);
        });

        await Pair.RunSeconds(7);

        await Server.WaitPost(() => hp = Hp(mob));
        Assert.That(hp, Is.EqualTo(90));
    }

    /// <summary>
    /// Suffocation is about 1 a breath: too little for a hit point in one round, so what is left of a round is kept
    /// for as long as more keeps coming.
    /// </summary>
    [Test]
    public async Task SmallAmountsAddUp()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid mob = default;
        var hp = 0;
        await Server.WaitPost(() => mob = SEntMan.SpawnAttachedTo("CFStockDamageTestMob", _map.Local(0, 0)));

        // 3 stock damage a round, where a hit point is 5.
        for (var i = 0; i < 24; i++)
        {
            await Server.WaitPost(() => Stock(mob, "Asphyxiation", 0.5f));
            await Pair.RunSeconds(1);
        }

        await Pair.RunSeconds(7);
        await Server.WaitPost(() => hp = Hp(mob));
        Assert.That(hp, Is.InRange(97, 98), "12 stock damage over four rounds is 2 hit points.");
    }

    [Test]
    public async Task ResistanceToTheTypeCounts()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid mob = default;
        var hp = 0;
        await Server.WaitPost(() =>
        {
            mob = SEntMan.SpawnAttachedTo("CFStockDamageTestMob", _map.Local(0, 0));
            SEntMan.System<CFBonusSystem>().AddResistance(mob, "Cold", 9999, false, 60f);
            Stock(mob, "Cold", 50);
        });

        await Pair.RunSeconds(7);

        await Server.WaitPost(() => hp = Hp(mob));
        Assert.That(hp, Is.EqualTo(100));
    }

    /// <summary>A stock bruise pack heals hit points. The body getting its breath back does not.</summary>
    [TestCase("Blunt", 96)]
    [TestCase("Asphyxiation", 90)]
    public async Task StockHealingRestoresHitPoints(string type, int expected)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid mob = default;
        var hp = 0;
        await Server.WaitPost(() =>
        {
            mob = SEntMan.SpawnAttachedTo("CFStockDamageTestMob", _map.Local(0, 0));
            SEntMan.System<CFEffectSystem>().DealDamage(mob, mob, 10, "Bludgeoning", false);
            Stock(mob, type, -30);
        });

        await Pair.RunSeconds(7);

        await Server.WaitPost(() => hp = Hp(mob));
        Assert.That(hp, Is.EqualTo(expected));
    }

    /// <summary>A creature at 0 hit points is dying by our rules. Stock's "cannot breathe while critical" must not add to it.</summary>
    [Test]
    public async Task ADyingCreatureDoesNotSuffocate()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid mob = default;
        var pending = true;
        await Server.WaitPost(() =>
        {
            mob = SEntMan.SpawnAttachedTo("CFStockDamageTestMob", _map.Local(0, 0));
            SEntMan.System<CFEffectSystem>().DealDamage(mob, mob, 100, "Bludgeoning", false);
            Stock(mob, "Asphyxiation", 50);
            pending = SEntMan.HasComponent<CFStockDamageComponent>(mob);
        });

        Assert.That(pending, Is.False);
    }

    /// <summary>Healing writes the bar again from the hit points, so stock damage left on it goes.</summary>
    [Test]
    public async Task HealingClearsStockDamageLeftOnTheBar()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var left = true;
        await Server.WaitPost(() =>
        {
            var mob = SEntMan.SpawnAttachedTo("CFStockDamageTestMob", _map.Local(0, 0));
            var damageable = SEntMan.System<DamageableSystem>();
            var old = new DamageSpecifier();
            old.DamageDict["Asphyxiation"] = 40;
            damageable.SetDamage(mob, old);

            SEntMan.System<CFDyingSystem>().RestoreHitPoints(mob, 1);
            left = !damageable.GetPositiveDamage((mob, SEntMan.GetComponent<DamageableComponent>(mob))).Empty;
        });

        Assert.That(left, Is.False);
    }
}
