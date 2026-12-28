using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Crafting;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Harvest;
using Content.Shared.CF.MonsterGear;
using Content.Shared.CF.Traits;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.MonsterGear;

/// <summary>Refining and imbuing weapons and armor with monster parts.</summary>
[TestFixture]
[TestOf(typeof(CFMonsterGearSystem))]
public sealed class CFMonsterGearTest : GameTest
{
    private const int Hp = 500;
    private static readonly Box2i Footprint = new(-1, -1, 3, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFGearTestSmith
  components:
  - type: CFCombatant
    level: 10
    armorFromEquipment: true
    trainedSkills: [ Crafting, Survival ]
    maxHp: 500
    currentHp: 500
  - type: CFAbilityScore

- type: entity
  parent: MobHuman
  id: CFGearTestBeast
  components:
  - type: CFCombatant
    level: 2
    maxHp: 500
    currentHp: 500
  - type: CFAbilityScore
  - type: CFTrait
    traits: [ Beast ]

- type: entity
  parent: CFMobBoar
  id: CFCreatureTestGearBoar
  components:
  - type: CFCombatant
    level: 2
  - type: CFHarvestable
    parts:
    - id: CFLeather1
      amount: 4
  - type: CFStrikeRider
    onHit:
    - !type:CFDamageEffect
      dice: 1
      damageType: Acid
";

    private CFDevMap _map = default!;

    private CFMonsterGearSystem Gear => SEntMan.System<CFMonsterGearSystem>();

    private EntityUid Smith(int level = 10, bool trained = true)
    {
        var mob = SEntMan.SpawnAttachedTo("CFGearTestSmith", _map.Local(1, 0));
        var combat = SEntMan.GetComponent<CFCombatantComponent>(mob);
        combat.Level = level;
        if (!trained)
            combat.TrainedSkills.Remove(CFCraftingRules.Skill);
        return mob;
    }

    private EntityUid Item(string id) => SEntMan.SpawnAttachedTo(id, _map.Local(0, 0));

    private EntityUid Parts(int copper, string damage = null, string trait = null)
    {
        var uid = Item("CFMonsterParts");
        var part = SEntMan.EnsureComponent<CFMonsterPartComponent>(uid);
        part.GearCopper = copper;
        SEntMan.EnsureComponent<CFPartsValueComponent>(uid).CopperPerUnit = copper;
        if (damage != null)
            part.Damage.Add(damage);
        if (trait != null)
            part.Traits.Add(trait);
        return uid;
    }

    private bool Gone(EntityUid uid) => SEntMan.Deleted(uid) || SEntMan.IsQueuedForDeletion(uid);

    private int Refine(EntityUid user, EntityUid item, params EntityUid[] parts) => Gear.Refine(user, item, parts);

    private int Imbue(EntityUid user, EntityUid item, string power, string against, params EntityUid[] parts)
    {
        return Gear.Imbue(user, item, power, against == null ? (ProtoId<CFTraitPrototype>?) null : new ProtoId<CFTraitPrototype>(against), parts);
    }

    [Test]
    public async Task AWeaponGrowsByWhatGoesIn()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var smith = Smith();
            var sword = Item("CFLongsword");
            var spent = Parts(2_000);
            Assert.That(Refine(smith, sword, spent), Is.EqualTo(2_000));
            Assert.That(Gone(spent));
            Assert.That(Gear.Level(sword), Is.EqualTo(1));

            Refine(smith, sword, Parts(1_500));
            var runes = SEntMan.GetComponent<CFWeaponRunesComponent>(sword);
            Assert.That((runes.Potency, runes.Striking), Is.EqualTo((1, 0)), "+1 for the 35 gp the rune costs.");

            Refine(smith, sword, Parts(3_000), Parts(3_500));
            Assert.That((runes.Potency, runes.Striking), Is.EqualTo((1, 1)), "Striking at 100 gp in all.");

            Refine(smith, sword, Parts(90_000));
            Assert.That((runes.Potency, runes.Striking), Is.EqualTo((2, 1)));
        });
    }

    [Test]
    public async Task ArmorGrowsAndHelpsItsWearer()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var smith = Smith();
            var armor = Item("CFLeatherArmor");
            Refine(smith, armor, Parts(50_000));
            var runes = SEntMan.GetComponent<CFArmorRunesComponent>(armor);
            Assert.That((runes.Potency, runes.Resilient), Is.EqualTo((1, 1)));

            Assert.That(Imbue(smith, armor, "FireWard", null, Parts(50_000, "Fire")), Is.EqualTo(50_000));
            var inventory = SEntMan.System<InventorySystem>();
            var bonuses = SEntMan.System<CFBonusSystem>();
            Assert.That(inventory.TryEquip(smith, armor, "outerClothing", force: true));
            Assert.That(bonuses.ModifyDamage(smith, "Fire", 10), Is.EqualTo(6), "Resistance 4 at level 8.");
            Assert.That(bonuses.ModifyDamage(smith, "Cold", 10), Is.EqualTo(10));

            Assert.That(inventory.TryUnequip(smith, "outerClothing", force: true));
            Assert.That(bonuses.ModifyDamage(smith, "Fire", 10), Is.EqualTo(10), "Off, it protects nobody.");
        });
    }

    [Test]
    public async Task NoHigherThanItsMakerAndTheRestIsKept()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var smith = Smith(level: 2);
            var sword = Item("CFLongsword");
            var parts = Parts(5_000);
            Assert.That(Refine(smith, sword, parts), Is.EqualTo(3_500));
            Assert.That(Gear.Level(sword), Is.EqualTo(2));
            Assert.That(Gone(parts), Is.False);
            Assert.That(SEntMan.GetComponent<CFMonsterPartComponent>(parts).GearCopper, Is.EqualTo(1_500));
            Assert.That(SEntMan.GetComponent<CFPartsValueComponent>(parts).CopperPerUnit, Is.EqualTo(1_500), "It sells for less too.");
            Assert.That(Refine(smith, sword, parts), Is.Zero);
        });
    }

    [Test]
    public async Task AnUntrainedHandWastesAQuarter()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var smith = Smith(trained: false);
            Assert.That(Refine(smith, Item("CFLongsword"), Parts(2_000)), Is.EqualTo(1_500));
        });
    }

    [Test]
    public async Task RunesAndPartsNeverMeet()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var smith = Smith();
            var runes = SEntMan.System<CFRuneSystem>();
            var potency = new CFRuneItemComponent { Kind = CFRuneItemKind.WeaponPotency, Value = 1 };

            var runed = Item("CFLongsword");
            Assert.That(runes.CanAttach(runed, potency));
            runes.Attach(runed, "CFRuneItemWeaponPotency1", smith);
            var parts = Parts(5_000);
            Assert.That(Refine(smith, runed, parts), Is.Zero);
            Assert.That(Gone(parts), Is.False, "Nothing is lost by trying.");

            var refined = Item("CFLongsword");
            Refine(smith, refined, Parts(2_000));
            Assert.That(runes.CanAttach(refined, potency), Is.False);
        });
    }

    [TestCase("CFSteelShield")]
    [TestCase("CFAlchemistsFireLesser")]
    [TestCase("CFLeather1")]
    public async Task OnlyWeaponsAndArmor(string id)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var item = Item(id);
            Assert.That(Gear.WhyNot(item), Is.Not.Null);
            Assert.That(Refine(Smith(), item, Parts(5_000)), Is.Zero);
        });
    }

    [Test]
    public async Task APowerNeedsTheRightMonster()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var smith = Smith();
            var sword = Item("CFLongsword");
            Assert.That(Imbue(smith, sword, "FireMight", null, Parts(10_000, "Fire")), Is.Zero, "No room for one yet.");

            Refine(smith, sword, Parts(10_000));
            var cold = Parts(10_000, "Cold");
            Assert.That(Imbue(smith, sword, "FireMight", null, cold), Is.Zero);
            Assert.That(Gone(cold), Is.False);

            var trait = Parts(2_000, trait: "Fire");
            Assert.That(Imbue(smith, sword, "FireMight", null, cold, trait), Is.EqualTo(2_000), "By the trait alone.");
            Assert.That(Gone(cold), Is.False, "Only what fits is used.");
            Assert.That(Imbue(smith, sword, "FireMight", null, Parts(50_000, "Fire")), Is.EqualTo(8_000), "No higher than the sword.");
            Assert.That(Imbue(smith, sword, "ColdMight", null, cold), Is.Zero, "One power until level 10.");
            Assert.That(Imbue(smith, sword, "FireWard", null, Parts(5_000, "Fire")), Is.Zero, "That is for armor.");

            Refine(smith, sword, Parts(90_000));
            Assert.That(Imbue(smith, sword, "ColdMight", null, cold), Is.EqualTo(10_000));
        });
    }

    [Test]
    public async Task AFieryBladeBurns()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var smith = Smith();
            var sword = Item("CFLongsword");
            Refine(smith, sword, Parts(10_000));
            Imbue(smith, sword, "FireMight", null, Parts(10_000, "Fire"));
            var beast = SEntMan.SpawnAttachedTo("CFGearTestBeast", _map.Local(2, 0));
            var combat = SEntMan.GetComponent<CFCombatantComponent>(beast);

            Gear.RunPowers(smith, beast, sword, CFDegree.Success);
            Assert.That(combat.CurrentHp, Is.EqualTo(Hp - 1));
            Gear.RunPowers(smith, beast, sword, CFDegree.CriticalSuccess);
            Assert.That(combat.CurrentHp, Is.EqualTo(Hp - 3), "Doubled on a critical hit.");
        });
    }

    /// <summary>Through a real Strike: only the technique path leaves persistent fire.</summary>
    [Test]
    public async Task AStrikeSetsItOff()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var smith = Smith();
            var sword = Item("CFLongsword");
            Refine(smith, sword, Parts(10_000));
            Imbue(smith, sword, "FireTechnique", null, Parts(10_000, "Fire"));
            var beast = SEntMan.SpawnAttachedTo("CFGearTestBeast", _map.Local(2, 0));
            SEntMan.GetComponent<CFCombatantComponent>(beast).ArmorClass = -50;

            Assert.That(SEntMan.System<CFWeaponSystem>().TryStats(sword, out var stats));
            Assert.That((stats.DamageDice, stats.Potency), Is.EqualTo((2, 1)));
            Assert.That(SEntMan.System<CFStrikeSystem>().PerformStrike(smith, beast, stats, sword, melee: true));
            Assert.That(SEntMan.GetComponent<CFPersistentDamageComponent>(beast).Entries.Select(e => e.DamageType.Id), Does.Contain("Fire"));
        });
    }

    [Test]
    public async Task ABaneKnowsItsQuarry()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var smith = Smith();
            var sword = Item("CFLongsword");
            Refine(smith, sword, Parts(3_500));
            Assert.That(Imbue(smith, sword, "BaneMight", null, Parts(3_500, trait: "Beast")), Is.Zero, "Against what?");
            Assert.That(Imbue(smith, sword, "BaneMight", "Undead", Parts(3_500, trait: "Beast")), Is.Zero);
            Assert.That(Imbue(smith, sword, "BaneMight", "Beast", Parts(3_500, trait: "Beast")), Is.EqualTo(3_500));

            var beast = SEntMan.SpawnAttachedTo("CFGearTestBeast", _map.Local(2, 0));
            var other = Smith();
            Gear.RunPowers(smith, beast, sword, CFDegree.Success);
            Gear.RunPowers(smith, other, sword, CFDegree.Success);
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(beast).CurrentHp, Is.EqualTo(Hp - 1));
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(other).CurrentHp, Is.EqualTo(Hp));
        });
    }

    [Test]
    public async Task SalvageGivesHalfBack()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var smith = Smith();
            var sword = Item("CFLongsword");
            Refine(smith, sword, Parts(10_000));
            Imbue(smith, sword, "FireMight", null, Parts(4_000, "Fire"));

            var back = Gear.Salvage(sword).Select(p => SEntMan.GetComponent<CFMonsterPartComponent>(p)).ToList();
            Assert.That(back.Select(p => p.GearCopper), Is.EquivalentTo(new[] { 5_000, 2_000 }));
            Assert.That(back.Count(p => p.Damage.Contains("Fire")), Is.EqualTo(1), "What the power was made of still fits it.");
            Assert.That(SEntMan.HasComponent<CFMonsterGearComponent>(sword), Is.False);
            Assert.That(SEntMan.HasComponent<CFWeaponRunesComponent>(sword), Is.False);
            Assert.That(SEntMan.System<CFRuneSystem>().CanAttach(sword,
                new CFRuneItemComponent { Kind = CFRuneItemKind.WeaponPotency, Value = 1 }), "Plain again.");
        });
    }

    [Test]
    public async Task TrophiesRememberTheMonster()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            CFMonsterPartComponent Harvest(string id)
            {
                var body = SEntMan.SpawnAttachedTo(id, _map.Local(0, 0));
                SEntMan.System<MobStateSystem>().ChangeMobState(body, MobState.Dead);
                var parts = SEntMan.System<CFHarvestSystem>().Harvest(Smith(),
                    (body, SEntMan.GetComponent<CFHarvestableComponent>(body)), CFDegree.Success);
                return parts.Select(p => SEntMan.GetComponentOrNull<CFMonsterPartComponent>(p)).Single(p => p != null);
            }

            var boar = Harvest("CFCreatureTestGearBoar");
            Assert.That(boar.GearCopper, Is.EqualTo(CFHarvestRules.Value(2)), "All of it, leather or not.");
            Assert.That(boar.Damage, Does.Contain("Acid"), "From what its hit adds.");
            Assert.That(Harvest("CFMobJuvenileHornedDragon").Damage, Does.Contain("Poison"), "From its breath.");
            Assert.That(Harvest("CFMobViper").Damage, Does.Contain("Poison"), "From its venom.");
        });
    }

    [Test]
    public async Task EveryPowerIsWhole()
    {
        await Server.WaitAssertion(() =>
        {
            var loc = Server.ResolveDependency<ILocalizationManager>();
            foreach (var power in Server.ProtoMan.EnumeratePrototypes<CFImbuedPowerPrototype>())
            {
                Assert.That(loc.HasString(power.Name), power.ID);
                Assert.That(power.DamageType != null, Is.Not.EqualTo(power.Against.Count > 0), $"{power.ID}: an energy or a bane.");
                Assert.That(power.Gear == CFGearKind.Armor || power.Tiers.Count > 0, power.ID);
                foreach (var tier in power.Tiers)
                {
                    Assert.That(loc.HasString(tier.Summary), $"{power.ID} {tier.Level}");
                    Assert.That(tier.OnHit, Is.Not.Empty, $"{power.ID} {tier.Level}");
                }
            }
        });
    }
}

/// <summary>The numbers, with no game.</summary>
[TestFixture]
[TestOf(typeof(CFMonsterGearRules))]
public sealed class CFMonsterGearRulesTest
{
    [TestCase(0, 0)]
    [TestCase(1_999, 0)]
    [TestCase(2_000, 1)]
    [TestCase(3_500, 2)]
    [TestCase(9_999, 3)]
    [TestCase(100_000, 10)]
    [TestCase(900_000, 10)]
    public void LevelsFollowTheTable(int copper, int level)
    {
        Assert.That(CFMonsterGearRules.LevelOf(copper), Is.EqualTo(level));
    }
}
