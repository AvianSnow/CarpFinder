using Content.IntegrationTests.Tests.CF.Character;
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Character.Grants;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Checks;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Effects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Classes;

/// <summary>The Thaumaturge: Ring Bell's save, the Chalice's sip, the Tome's skills and Esoteric Warden.</summary>
[TestFixture]
[TestOf(typeof(CFSaveOrEffect))]
public sealed class CFThaumaturgeTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 3, 2);

    private static readonly ProtoId<CFClassChoicePrototype> Bell = "ImplementBell";
    private static readonly ProtoId<CFClassChoicePrototype> Tome = "ImplementTome";
    private static readonly EntProtoId Sip = "CFActSipChalice";

    public override PoolSettings PoolSettings => new() { Connected = false };

    // A thrall fails every check, so the bell's save always fails against it.
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFThaumaturgeTestHero
  components:
  - type: CFCombatant
    level: 1
    maxHp: 500
    currentHp: 500
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFActionPool
    maxActions: 30
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFThaumaturgeTestHero
  id: CFThaumaturgeTestFoe
  components:
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''
  - type: CFThrall
";

    private CFDevMap _map = default!;

    private EntityUid Spawn(string id = "CFThaumaturgeTestHero", int x = 0)
    {
        return SEntMan.SpawnAttachedTo(id, _map.Local(x, 0));
    }

    [TestCase(CFDegree.Success, 1)]
    [TestCase(CFDegree.CriticalSuccess, 2)]
    public async Task WardenStopsOneAttackAndOneSaveAgainstJustThisFoe(CFDegree degree, int amount)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn();
            var foe = Spawn("CFThaumaturgeTestFoe", 1);
            var other = Spawn("CFThaumaturgeTestFoe", 2);
            var bonuses = SEntMan.System<CFBonusSystem>();
            bonuses.SetEsotericWard(hero, foe, degree);
            Assert.That(bonuses.TakeArmorWard(hero, other, 0), Is.Zero);
            Assert.That(bonuses.TakeEsotericSave(hero, other), Is.Zero);
            Assert.That(bonuses.TakeArmorWard(hero, foe, 0), Is.EqualTo(amount));
            Assert.That(bonuses.TakeArmorWard(hero, foe, 0), Is.Zero);
            Assert.That(bonuses.TakeEsotericSave(hero, foe), Is.EqualTo(amount));
            Assert.That(bonuses.TakeEsotericSave(hero, foe), Is.Zero);
            bonuses.SetEsotericWard(hero, other, degree);
            bonuses.SetEsotericWard(hero, foe, degree);
            Assert.That(bonuses.TakeArmorWard(hero, other, 0), Is.Zero);
            Assert.That(bonuses.TakeEsotericSave(hero, foe), Is.Zero);
        });
    }

    [TestCase(1, 5, 5)]
    [TestCase(10, 7, 0)]
    public async Task ExploitUsesTheStrongerWeaknessOnce(int level, int expected, int kin)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn();
            var foe = Spawn("CFMobZombieShambler", 1);
            var other = Spawn("CFMobZombieShambler", 2);
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(hero);
            options.EsotericWarden = true;
            options.PointMark = CFPointMark.Exploit;
            var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);
            combat.Level = level;
            combat.PrintedSkills["EsotericLore"] = 100;
            var maneuvers = SEntMan.System<CFManeuverSystem>();
            Assert.That(maneuvers.TryMark((hero, options), foe), Is.False);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(hero, Spawn("CFImplementBell")));
            Assert.That(maneuvers.TryMark((hero, options), foe));
            Assert.That(maneuvers.TryMark((hero, options), other), Is.False);
            var bonuses = SEntMan.System<CFBonusSystem>();
            Assert.That(bonuses.TakeArmorWard(hero, foe, 0), Is.InRange(1, 2));
            Assert.That(bonuses.ExploitedWeakness(options, foe), Is.EqualTo(expected));
            Assert.That(bonuses.ExploitedWeakness(options, other), Is.EqualTo(kin));
            Assert.That(bonuses.ModifyDamage(foe, "Slashing", 20, true, expected), Is.EqualTo(20 + expected));
            Assert.That(bonuses.ModifyDamage(foe, "Fire", 10, true, expected), Is.EqualTo(10 + expected));
        });
    }

    [Test]
    public async Task ImplementsHaveWhatTheySay()
    {
        await Server.WaitAssertion(() =>
        {
            var bell = Server.ProtoMan.Index(Bell).Grants.OfType<CFGrantReaction>().Single().Reaction;
            Assert.That(bell.OnEnemy.Single(), Is.TypeOf<CFSaveOrEffect>());
            Assert.That(bell.RangeFeet, Is.EqualTo(30));

            var tome = Server.ProtoMan.Index(Tome).Choices.Single();
            Assert.That(tome.Kind, Is.EqualTo(CFOptionChoiceKind.Skill));
            Assert.That(tome.Count, Is.EqualTo(2));
            Assert.That(tome.Daily, Is.True);
        });
    }

    [Test]
    public async Task TheBellEnfeeblesOnAFailedSaveAndTheSipGivesAtLeastThree()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        int enfeebled = 0, temp = 0;
        await Server.WaitPost(() =>
        {
            var hero = Spawn();
            var foe = Spawn("CFThaumaturgeTestFoe", 1);
            var effects = SEntMan.System<CFEffectSystem>();
            var bell = Server.ProtoMan.Index(Bell).Grants.OfType<CFGrantReaction>().Single().Reaction;
            effects.Run(bell.OnEnemy, new CFEffectArgs { User = hero, Source = hero, Target = foe });
            enfeebled = SEntMan.System<CFConditionSystem>().Value(foe, CFConditionKind.Enfeebled);

            if (Server.ProtoMan.Index(Sip).TryComp<CFDegreeEffectsComponent>(out var sip, SEntMan.ComponentFactory))
                effects.Run(sip.Effects, new CFEffectArgs { User = hero, Source = hero, Target = hero });

            temp = SEntMan.GetComponent<CFCombatantComponent>(hero).TemporaryHp;
        });

        Assert.Multiple(() =>
        {
            Assert.That(enfeebled, Is.EqualTo(1));
            Assert.That(temp, Is.EqualTo(3), "Level 1: the least a sip gives");
        });
    }
}
