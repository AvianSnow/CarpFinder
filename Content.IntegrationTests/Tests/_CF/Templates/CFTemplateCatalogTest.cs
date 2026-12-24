using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.Actions.Components;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Templates;
using Content.Shared.CF.Terrain;
using Content.Shared.CF.Traits;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Templates;

/// <summary>
/// Each template does what its own YAML says on a test creature, and comes off again. Read from the prototype, so a
/// rebalanced template does not break the test.
/// </summary>
[TestFixture]
[TestOf(typeof(CFMonsterTemplateSystem))]
public sealed class CFTemplateCatalogTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 2, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    private static readonly string[] Ten =
    {
        "Air", "Earth", "Fire", "Metal", "Water", "Wood", "Zombie", "Skeleton", "Ghoul", "Ghost",
    };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFTemplateCatalogTestBeast
  name: catalog beast
  components:
  - type: CFCombatant
    level: 1
    armorClass: 15
    maxHp: 200
    currentHp: 200
    speedFeet: 30
    printedAttack: 6
    printedDamage: 1
    printedFortitude: 5
    printedReflex: 4
    printedWill: 3
    printedPerception: 6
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
      dice: 2
      die: 8
      damageType: Piercing
";

    [Test]
    [TestCaseSource(nameof(Ten))]
    public async Task EachTemplateDoesWhatItsYamlSays(string id)
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var template = SProtoMan.Index<CFMonsterTemplatePrototype>(id);
            var beast = SEntMan.SpawnAttachedTo("CFTemplateCatalogTestBeast", map.Local(0, 0));
            var templates = SEntMan.System<CFMonsterTemplateSystem>();
            Assert.That(templates.Add(beast, id), $"{id} goes on a level 1 animal.");

            var combat = SEntMan.GetComponent<CFCombatantComponent>(beast);
            var level = combat.Level;
            var row = CFTemplateRules.Row(template.LevelTable, level);
            Assert.Multiple(() =>
            {
                var traits = SEntMan.GetComponent<CFTraitComponent>(beast).Traits;
                foreach (var trait in template.AddTraits)
                    Assert.That(traits, Does.Contain(trait), $"{id} adds {trait}.");

                SEntMan.TryGetComponent(beast, out CFConditionImmunityComponent? immunity);
                foreach (var condition in template.ImmuneConditions)
                    Assert.That(immunity?.Conditions, Does.Contain(condition), $"{id} is immune to {condition}.");
                foreach (var trait in template.ImmuneTraits)
                    Assert.That(immunity?.Traits, Does.Contain(trait), $"{id} is immune to {trait} effects.");
                if (template.ImmunePrecision)
                    Assert.That(immunity?.Precision, Is.True);

                SEntMan.TryGetComponent(beast, out CFResistancesComponent? res);
                foreach (var entry in template.Resistances)
                {
                    var amount = entry.Immunity ? 9999
                        : entry.ByLevel ? row?.Amount ?? CFTemplateRules.GhostTable(level)
                        : entry.Amount;
                    Assert.That(res?.Entries.Any(e => e.Source == CFMonsterTemplateSystem.ResistanceSource
                        && e.DamageType == entry.DamageType && e.Weakness == entry.Weakness && e.Amount == amount),
                        Is.True, $"{id}: {(entry.Weakness ? "weakness" : "resistance")} {amount} to {entry.DamageType}.");
                }

                Assert.That(combat.MaxHp, Is.EqualTo(200 + (row?.Hp ?? 0)), $"{id}'s Hit Points by its table.");
                Assert.That(combat.PrintedFortitude, Is.EqualTo(5 + template.Numbers + template.Saves));
                Assert.That(combat.PrintedWill, Is.EqualTo(3 + template.Numbers + template.Saves));

                SEntMan.TryGetComponent(beast, out CFSensesComponent? senses);
                if (template.Darkvision)
                    Assert.That(senses?.Darkvision, Is.True, $"{id} has darkvision.");
                if (template.ImpreciseFeet > 0)
                    Assert.That(senses?.ImpreciseFeet, Is.GreaterThanOrEqualTo(template.ImpreciseFeet));

                var fly = template.FlyFromHighestSpeed ? 30 : 0;
                if (template.FlyFeet > 0 && level >= template.FlyFromLevel)
                    fly = Math.Max(fly, template.FlyFeet);
                Assert.That(combat.FlySpeedFeet, Is.EqualTo(fly), $"{id}'s fly Speed.");

                var swim = level >= 8 && template.SwimFeetFromEight > 0 ? template.SwimFeetFromEight : template.SwimFeet;
                if (swim > 0)
                    Assert.That(SEntMan.GetComponent<CFTerrainWalkerComponent>(beast).SwimFeet, Is.EqualTo(swim));

                var jaws = SEntMan.GetComponent<CFMonsterAttacksComponent>(beast).Attacks[0];
                if (template.Strikes?.ReplaceType is { } type)
                    Assert.That(jaws.DamageType, Is.EqualTo(type.Id), $"{id}'s Strikes deal {type}.");
                if (template.Strikes?.ElementType is { } element)
                {
                    Assert.That(jaws.Dice, Is.EqualTo(1), "One of the two dice became the element's.");
                    Assert.That(jaws.OnHit.OfType<CFDamageEffect>().Any(e => e.DamageType == element), $"{id} adds {element}.");
                }

                Assert.That(SEntMan.HasComponent<CFVoidHealingComponent>(beast), Is.EqualTo(template.VoidHealing),
                    $"{id}'s void healing.");
                if (template.NoReactions)
                    Assert.That(SEntMan.GetComponent<CFCombatOptionsComponent>(beast).NoReactions, Is.True);

                foreach (var (kind, value) in template.InnateConditions)
                    Assert.That(SEntMan.GetComponent<CFInnateConditionsComponent>(beast).Conditions[kind], Is.EqualTo(value));

                var actions = SEntMan.TryGetComponent(beast, out ActionsComponent? held)
                    ? held.Actions.Select(a => SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID).ToList()
                    : new();
                foreach (var action in template.Actions)
                    Assert.That(actions, Does.Contain(action.Id), $"{id} grants {action}.");
            });

            Assert.That(templates.Remove(beast, id));
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<CFTraitComponent>(beast).Traits, Is.EquivalentTo(new[] { new ProtoId<CFTraitPrototype>("Animal") }));
                Assert.That(SEntMan.GetComponent<CFCombatantComponent>(beast).MaxHp, Is.EqualTo(200));
                Assert.That(SEntMan.GetComponent<CFCombatantComponent>(beast).FlySpeedFeet, Is.Zero);
                Assert.That(SEntMan.HasComponent<CFVoidHealingComponent>(beast), Is.False);
                Assert.That(SEntMan.GetComponent<CFCombatOptionsComponent>(beast).NoReactions, Is.False);
                Assert.That(SEntMan.GetComponent<CFMonsterAttacksComponent>(beast).Attacks[0].DamageType, Is.EqualTo("Piercing"));
            });
        });
    }

    [Test]
    public async Task EveryTemplateHasItsText()
    {
        var loc = Server.ResolveDependency<ILocalizationManager>();
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var template in SProtoMan.EnumeratePrototypes<CFMonsterTemplatePrototype>())
                {
                    if (template.ID.Contains("Test"))
                        continue;

                    foreach (var key in new[] { template.Name, template.Adjective, template.Description })
                        Assert.That(loc.HasString(key.Id), $"{template.ID}: {key}");
                }

                foreach (var id in Ten)
                    Assert.That(SProtoMan.HasIndex<CFMonsterTemplatePrototype>(id), $"{id} exists.");
            });
        });
    }

    [Test]
    public async Task UndeadTemplatesDoNotGoOnTheUndead()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var beast = SEntMan.SpawnAttachedTo("CFTemplateCatalogTestBeast", map.Local(0, 0));
            var templates = SEntMan.System<CFMonsterTemplateSystem>();
            Assert.That(templates.Add(beast, "Zombie"));
            Assert.Multiple(() =>
            {
                Assert.That(templates.Fits(beast, "Skeleton", out _), Is.False, "One undead template at a time.");
                Assert.That(templates.Fits(beast, "Fire", out _), Is.True, "A zombie can still be a fire zombie.");
            });
        });
    }
}
