using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.GOAP.Encounters;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Party;
using Content.Shared.CF.Templates;
using Content.Shared.CF.Terrain;
using Content.Shared.Mobs.Systems;
using Content.Shared.CF.Traits;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Templates;

/// <summary>
/// Templates on a creature: they stack and come off in any order, and the creature underneath is always the one it
/// was, with its wounds, conditions and spell effects kept. On test creatures and test templates with fixed numbers.
/// </summary>
[TestFixture]
[TestOf(typeof(CFMonsterTemplateSystem))]
public sealed class CFMonsterTemplateTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 4, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFTemplateTestBeast
  name: test beast
  components:
  - type: CFCombatant
    level: 1
    armorClass: 15
    maxHp: 200
    currentHp: 200
    printedAttack: 6
    printedDamage: 1
    printedFortitude: 5
    printedReflex: 4
    printedWill: 3
    printedPerception: 6
    printedSkills: { Athletics: 60 }
    thinkingTimer: 0
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''
  - type: CFTrait
    traits: [ Animal ]
  - type: CFMonsterAttacks
    attacks:
    - name: jaws
      attack: 6
      die: 8
      damageType: Piercing

- type: entity
  parent: CFTemplateTestBeast
  id: CFTemplateTestFrail
  name: frail beast
  components:
  - type: CFCombatant
    level: 1
    armorClass: 15
    maxHp: 20
    currentHp: 20
    printedAttack: 6
    printedDamage: 1
    printedSkills: { Athletics: 60 }
    thinkingTimer: 0

- type: monsterTemplate
  id: TemplateTestBlue
  name: cf-template-elite
  adjective: cf-template-test-blue
  description: cf-template-elite-desc
  priority: 0
  numbers: 1
  resistances:
  - damageType: Fire
    amount: 5
  look:
    color: '#0000FF'

- type: monsterTemplate
  id: TemplateTestRed
  name: cf-template-weak
  adjective: cf-template-test-red
  description: cf-template-weak-desc
  priority: 10
  levelStep: 1
  resistances:
  - damageType: Void
    weakness: true
    byLevel: true
";

    private static readonly ProtoId<CFMonsterTemplatePrototype> Elite = "Elite";
    private static readonly ProtoId<CFMonsterTemplatePrototype> Weak = "Weak";
    // Properties, not fields: the YAML linter checks ProtoId fields, and test prototypes are not in Resources.
    private static ProtoId<CFMonsterTemplatePrototype> Blue => "TemplateTestBlue";
    private static ProtoId<CFMonsterTemplatePrototype> Red => "TemplateTestRed";

    private CFDevMap _map = default!;

    private CFMonsterTemplateSystem Templates => SEntMan.System<CFMonsterTemplateSystem>();

    private EntityUid Spawn(string id = "CFTemplateTestBeast", int x = 0)
    {
        return SEntMan.SpawnAttachedTo(id, _map.Local(x, 0));
    }

    private CFCombatantComponent Combat(EntityUid uid) => SEntMan.GetComponent<CFCombatantComponent>(uid);

    private int Weakness(EntityUid uid, string type)
    {
        if (!SEntMan.TryGetComponent(uid, out CFResistancesComponent res))
            return 0;

        return res.Entries.Where(e => e.Weakness && e.DamageType == type).Select(e => e.Amount).DefaultIfEmpty(0).Max();
    }

    private (int Level, int Ac, int MaxHp, int Attack, int Void, int Fort, int Athletics) Numbers(EntityUid uid)
    {
        var combat = Combat(uid);
        var attack = SEntMan.GetComponent<CFMonsterAttacksComponent>(uid).Attacks[0].Attack;
        return (combat.Level, combat.ArmorClass, combat.MaxHp, attack, Weakness(uid, "Void"),
            combat.PrintedFortitude ?? 0, combat.PrintedSkills["Athletics"]);
    }

    private static IEnumerable<List<ProtoId<CFMonsterTemplatePrototype>>> Permutations()
    {
        var all = new[] { Elite, Blue, Red };
        foreach (var a in all)
        foreach (var b in all)
        foreach (var c in all)
        {
            if (a != b && b != c && a != c)
                yield return new List<ProtoId<CFMonsterTemplatePrototype>> { a, b, c };
        }
    }

    [Test]
    public async Task TicksInAnyOrderGiveTheSameCreature()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var reference = Spawn();
            Assert.That(Templates.Set(reference, new List<ProtoId<CFMonsterTemplatePrototype>> { Elite, Blue, Red }));
            var expected = Numbers(reference);

            // Red goes first (priority 0 vs 10 puts Blue first, then Red), Elite last: level 1 +1 = 2, then elite
            // +1 = 3. Red's weakness reads the level it applies at, 2: 3. Elite HP reads level 2: +15.
            Assert.That(expected, Is.EqualTo((3, 15 + 1 + 2, 215, 6 + 1 + 2, 3, 5 + 1 + 2, 60 + 1 + 2)));

            foreach (var order in Permutations())
            {
                var beast = Spawn();
                foreach (var template in order)
                    Assert.That(Templates.Add(beast, template), $"{template} in {string.Join(", ", order)}");

                Assert.That(Numbers(beast), Is.EqualTo(expected), string.Join(", ", order));
                SEntMan.DeleteEntity(beast);
            }
        });
    }

    [Test]
    public async Task RemovingAllRestoresTheCreature()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var beast = Spawn();
            var before = Numbers(beast);
            var name = SEntMan.GetComponent<MetaDataComponent>(beast).EntityName;
            var traits = SEntMan.GetComponent<CFTraitComponent>(beast).Traits.ToList();

            Assert.That(Templates.Add(beast, Red));
            Assert.That(Templates.Add(beast, Elite));
            Assert.That(Templates.Add(beast, Blue));
            Assert.That(Numbers(beast), Is.Not.EqualTo(before));

            Assert.That(Templates.Remove(beast, Blue));
            Assert.That(Templates.Remove(beast, Elite));
            Assert.That(Templates.Remove(beast, Red));

            Assert.Multiple(() =>
            {
                Assert.That(Numbers(beast), Is.EqualTo(before));
                Assert.That(Combat(beast).CurrentHp, Is.EqualTo(200));
                Assert.That(Weakness(beast, "Void"), Is.Zero);
                Assert.That(SEntMan.GetComponent<MetaDataComponent>(beast).EntityName, Is.EqualTo(name));
                Assert.That(SEntMan.GetComponent<CFTraitComponent>(beast).Traits, Is.EquivalentTo(traits));
                Assert.That(SEntMan.HasComponent<CFMonsterTemplateComponent>(beast), Is.False);
            });
        });
    }

    [Test]
    public async Task DamageAndConditionsSurviveAndHitPointsKeepTheirShare()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var beast = Spawn();
            var combat = Combat(beast);
            combat.CurrentHp = 100;
            var conditions = SEntMan.System<CFConditionSystem>();
            conditions.ApplyCondition(beast, CFConditionKind.Frightened, 2, 60f, beast, 0);

            Assert.That(Templates.Add(beast, Elite));
            Assert.Multiple(() =>
            {
                Assert.That(combat.MaxHp, Is.EqualTo(210));
                Assert.That(combat.CurrentHp, Is.EqualTo(105), "Half its Hit Points before, half after.");
                Assert.That(SEntMan.GetComponent<CFConditionComponent>(beast).Frightened, Is.EqualTo(2));
            });

            Assert.That(Templates.Remove(beast, Elite));
            Assert.That(combat.CurrentHp, Is.EqualTo(100));
        });
    }

    [Test]
    public async Task ASpellsResistanceSurvives()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var beast = Spawn();
            SEntMan.System<CFBonusSystem>().AddResistance(beast, "Cold", 5, false, 60f);
            var res = SEntMan.GetComponent<CFResistancesComponent>(beast);
            var cold = res.Entries.Single(e => e.DamageType == "Cold");
            var expires = cold.Expires;

            Assert.That(Templates.Add(beast, Blue));
            Assert.That(res.Entries.Count(e => e.DamageType == "Fire" && !e.Weakness), Is.EqualTo(1));
            Assert.That(Templates.Remove(beast, Blue));

            Assert.Multiple(() =>
            {
                Assert.That(res.Entries, Does.Contain(cold));
                Assert.That(cold.Amount, Is.EqualTo(5));
                Assert.That(cold.Expires, Is.EqualTo(expires));
                Assert.That(res.Entries.Any(e => e.DamageType == "Fire"), Is.False);
            });
        });
    }

    [Test]
    public async Task TheWerewolfKeepsItsForm()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var wolf = Spawn("CFMobWerewolf");
            // It starts in hybrid form; human is the one it has to change into.
            SEntMan.System<CFWoodlandMonsterSystem>().SetShape(wolf, SEntMan.GetComponent<CFWerewolfComponent>(wolf), CFWerewolfShape.Human);
            var attacks = SEntMan.GetComponent<CFMonsterAttacksComponent>(wolf);
            var current = attacks.Current;
            var bonus = attacks.Attacks[current].Attack;

            Assert.That(Templates.Add(wolf, Elite));
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<CFWerewolfComponent>(wolf).Shape, Is.EqualTo(CFWerewolfShape.Human));
                Assert.That(attacks.Current, Is.EqualTo(current));
                Assert.That(attacks.Attacks[current].Attack, Is.EqualTo(bonus + 2));
            });
        });
    }

    [Test]
    public async Task TheWrongCreaturesAreRefused()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn();
            SEntMan.EnsureComponent<CFPlayerCharacterComponent>(hero);
            var pet = Spawn();
            SEntMan.EnsureComponent<CFCompanionComponent>(pet);
            var summon = Spawn();
            SEntMan.EnsureComponent<CFSummonedComponent>(summon);
            var beast = Spawn();

            Assert.Multiple(() =>
            {
                Assert.That(Templates.Fits(hero, Elite, out var heroReason), Is.False);
                Assert.That(heroReason, Is.Not.Null);
                Assert.That(Templates.Fits(pet, Elite, out _), Is.False);
                Assert.That(Templates.Fits(summon, Elite, out _), Is.False);
                Assert.That(Templates.Add(hero, Elite), Is.False);
            });

            Assert.That(Templates.Add(beast, Elite));
            Assert.Multiple(() =>
            {
                Assert.That(Templates.Fits(beast, Elite, out _), Is.False, "Already on.");
                Assert.That(Templates.Fits(beast, Weak, out var reason), Is.False, "Weak excludes Elite.");
                Assert.That(reason, Is.Not.Null);
                Assert.That(Templates.Add(beast, Weak), Is.False);
                Assert.That(Templates.Of(beast), Is.EquivalentTo(new[] { Elite }));
            });
        });
    }

    [Test]
    public async Task TheNameShowsItsTemplates()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var beast = Spawn();
            Assert.That(Templates.Add(beast, Blue));
            Assert.That(Templates.Add(beast, Elite));
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(beast).EntityName, Is.EqualTo("elite blue test beast"));
        });
    }

    [Test]
    public async Task ADyingCreatureIsNotHealed()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var beast = Spawn();
            var combat = Combat(beast);
            combat.CurrentHp = 0;
            combat.Dying = 2;

            Assert.That(Templates.Add(beast, Elite));
            Assert.Multiple(() =>
            {
                Assert.That(combat.CurrentHp, Is.Zero);
                Assert.That(combat.Dying, Is.EqualTo(2));
            });
        });
    }

    [Test]
    public async Task WeakAtLevelOneIsLevelMinusOne()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var beast = Spawn();
            SEntMan.System<CFAdjustmentSystem>().Adjust(beast, CFAdjustmentKind.Weak);
            Assert.Multiple(() =>
            {
                Assert.That(Combat(beast).Level, Is.EqualTo(-1), "Monster Core: weak at level 1 goes down 2.");
                Assert.That(Templates.Of(beast), Is.EquivalentTo(new[] { Weak }));
            });
        });
    }

    [Test]
    public async Task EliteAtLevelZeroGainsTwo()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var beast = Spawn();
            Combat(beast).Level = 0;
            SEntMan.System<CFAdjustmentSystem>().Adjust(beast, CFAdjustmentKind.Elite);
            Assert.That(Combat(beast).Level, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task ASpawnerTemplatesEveryMember()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnAttachedTo("CFEncounterSpawner", _map.Local(0, 0));
            var spawner = SEntMan.GetComponent<CFGOAPEncounterSpawnerComponent>(uid);
            spawner.Mobs = "CFTemplateTestBeast";
            spawner.Amount = 2;
            spawner.Templates = "TemplateTestBlue, Elite, NotATemplate";

            SEntMan.System<CFGOAPEncounterSystem>().Spawn((uid, spawner));

            Assert.That(spawner.Members, Has.Count.EqualTo(2));
            foreach (var member in spawner.Members)
                Assert.That(Templates.Of(member), Is.EquivalentTo(new[] { Blue, Elite }));
        });
    }

    [Test]
    public async Task AGroupSpawnedAgainIsTemplatedToo()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnAttachedTo("CFEncounterSpawner", _map.Local(0, 0));
            var spawner = SEntMan.GetComponent<CFGOAPEncounterSpawnerComponent>(uid);
            spawner.Mobs = "CFTemplateTestBeast";
            spawner.Amount = 1;
            spawner.Templates = "Weak";
            var encounters = SEntMan.System<CFGOAPEncounterSystem>();

            encounters.Spawn((uid, spawner));
            var first = spawner.Members.Single();
            SEntMan.DeleteEntity(first);
            encounters.Spawn((uid, spawner));

            var second = spawner.Members.Single();
            Assert.That(second, Is.Not.EqualTo(first));
            Assert.That(Templates.Of(second), Is.EquivalentTo(new[] { Weak }));
        });
    }

    [Test]
    public async Task AHurtCreatureLosingHitPointsStaysStanding()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var dying = SEntMan.System<CFDyingSystem>();
            var mobs = SEntMan.System<MobStateSystem>();

            // The stock bar mirrors the wound, as a Strike leaves it.
            var beast = Spawn("CFTemplateTestFrail");
            var combat = Combat(beast);
            combat.CurrentHp = 8;
            dying.SyncHealthBar(beast, combat);
            Assert.That(Templates.Add(beast, Weak));
            Assert.Multiple(() =>
            {
                Assert.That(combat.MaxHp, Is.EqualTo(10));
                Assert.That(combat.CurrentHp, Is.EqualTo(4));
                Assert.That(mobs.IsAlive(beast), "Weak must not knock a wounded creature down.");
            });

            var elite = Spawn("CFTemplateTestFrail", 1);
            var eliteCombat = Combat(elite);
            Assert.That(Templates.Add(elite, Elite));
            eliteCombat.CurrentHp = 10;
            dying.SyncHealthBar(elite, eliteCombat);
            Assert.That(Templates.Remove(elite, Elite));
            Assert.Multiple(() =>
            {
                Assert.That(eliteCombat.MaxHp, Is.EqualTo(20));
                Assert.That(mobs.IsAlive(elite), "Taking Elite off must not knock it down either.");
            });
        });
    }

    [Test]
    public async Task ATimedConditionSurvivesATemplateChange()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var conditions = SEntMan.System<CFConditionSystem>();

            var zombie = Spawn();
            Assert.That(Templates.Add(zombie, "Zombie"));
            conditions.ApplyCondition(zombie, CFConditionKind.Slowed, 2, 60f, zombie, 0);
            Assert.That(Templates.Add(zombie, Elite));
            Assert.That(conditions.Value(zombie, CFConditionKind.Slowed), Is.EqualTo(2), "The spell's slowed 2 stays.");

            var slowed = Spawn(x: 1);
            conditions.ApplyCondition(slowed, CFConditionKind.Slowed, 1, 60f, slowed, 0);
            Assert.That(Templates.Add(slowed, "Zombie"));
            Assert.That(Templates.Remove(slowed, "Zombie"));
            Assert.Multiple(() =>
            {
                Assert.That(conditions.Value(slowed, CFConditionKind.Slowed), Is.EqualTo(1), "The spell's slowed 1 stays.");
                Assert.That(SEntMan.GetComponent<CFConditionComponent>(slowed).ValueUntil.ContainsKey(CFConditionKind.Slowed),
                    "And keeps its end.");
            });
        });
    }

    [Test]
    public async Task WhatOtherSystemsChangeIsKept()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var beast = Spawn();
            var combat = Combat(beast);
            Assert.That(Templates.Add(beast, Elite));

            // A troop losing segments lowers its maximum; a battle form sets its own AC.
            combat.MaxHp -= 50;
            combat.CurrentHp = 80;
            combat.ArmorClass = 30;
            Assert.That(Templates.Add(beast, Blue));
            Assert.Multiple(() =>
            {
                Assert.That(combat.MaxHp, Is.EqualTo(160));
                Assert.That(combat.ArmorClass, Is.EqualTo(31));
            });

            Assert.That(Templates.Remove(beast, Elite));
            Assert.Multiple(() =>
            {
                Assert.That(combat.MaxHp, Is.EqualTo(150), "Only Elite's own 10 come off.");
                Assert.That(combat.ArmorClass, Is.EqualTo(29), "Only Elite's own 2 come off.");
            });
        });
    }

    [Test]
    public async Task AWadingCreatureKeepsItsTerrainState()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var beast = Spawn();
            Assert.That(Templates.Add(beast, Blue));
            var walker = SEntMan.EnsureComponent<CFTerrainWalkerComponent>(beast);
            walker.InTerrain = true;
            walker.Multiplier = 0.5f;

            Assert.That(Templates.Remove(beast, Blue));
            Assert.That(SEntMan.TryGetComponent(beast, out CFTerrainWalkerComponent kept), "The walker stays.");
            Assert.Multiple(() =>
            {
                Assert.That(kept.InTerrain);
                Assert.That(kept.Multiplier, Is.EqualTo(0.5f));
            });
        });
    }
}
