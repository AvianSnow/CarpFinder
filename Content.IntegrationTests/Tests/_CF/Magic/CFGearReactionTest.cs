#nullable enable

using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Items;
using Content.Shared.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Items;
using Content.Shared.CF.Spells;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Weapons.Melee;
using Content.Shared.Wieldable.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Magic;

/// <summary>Magic gear that reacts: reactions lent by a worn item, and shields and weapons that answer a blow.</summary>
[TestFixture]
public sealed class CFGearReactionTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 4, 2);

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFGearTestHero
  components:
  - type: CFCombatant
    level: 5
    maxHp: 500
    currentHp: 500
    thinkingTimer: 0
    armorFromEquipment: true
  - type: CFAbilityScore
  - type: CFCombatOptions
    shieldBlock: true
  - type: CFActionPool
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFGearTestHero
  id: CFGearTestFoe
  components:
  - type: CFCombatant
    printedAttack: 60
    printedFortitude: -60
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''

- type: entity
  parent: CFRetributionAxe
  id: CFGearTestAxe
  components:
  - type: CFWeapon
    damageDie: 1
";

    private CFDevMap _map = default!;

    private T Sys<T>() where T : IEntitySystem => SEntMan.System<T>();
    private T Get<T>(EntityUid uid) where T : IComponent => SEntMan.GetComponent<T>(uid);

    private async Task Run(Action test)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitPost(() => Sys<SharedMapSystem>().SetPaused(_map.MapId, false));
        await Server.WaitAssertion(test);
    }

    private EntityUid Put(string prototype, int x = 0) => SEntMan.SpawnAttachedTo(prototype, _map.Local(x, 0));

    private EntityUid Wear(EntityUid mob, string item, string slot)
    {
        var uid = Put(item);
        Assert.That(Sys<InventorySystem>().TryEquip(mob, uid, slot, silent: true, force: true));
        return uid;
    }

    private EntityUid Hold(EntityUid mob, string item)
    {
        var uid = Put(item);
        Assert.That(Sys<SharedHandsSystem>().TryForcePickupAnyHand(mob, uid, checkActionBlocker: false));
        return uid;
    }

    private void Drop(EntityUid mob, EntityUid item)
    {
        Assert.That(Sys<SharedHandsSystem>().TryDrop(mob, item, checkActionBlocker: false));
    }

    /// <summary>The creature has its reaction again, as after a turn.</summary>
    private void Ready(EntityUid mob)
    {
        Get<CFCombatOptionsComponent>(mob).ReactionSpent = 0;
    }

    private CFDegree Attack(EntityUid target, EntityUid attacker, int total, bool ranged)
    {
        var ac = 14;
        var degree = CFDegrees.DegreeOfSuccess(10, total - 10, ac);
        return Sys<CFReactionSystem>().AnswerAttack(target, attacker, ranged, 10, total - 10, ref ac, degree);
    }

    private int Reactions(EntityUid mob)
    {
        return SEntMan.TryGetComponent(mob, out CFReactionOrderComponent? order)
            ? order.Entries.Count(entry => entry.Key.StartsWith("worn:"))
            : 0;
    }

    private Entity<CFSpellComponent> Spell(string action)
    {
        var uid = Put(action);
        return (uid, Get<CFSpellComponent>(uid));
    }

    [Test]
    public async Task BracersTurnOneMissileADay()
    {
        await Run(() =>
        {
            var hero = Put("CFGearTestHero");
            var foe = Put("CFGearTestFoe", 1);
            Assert.That(Attack(hero, foe, 15, true), Is.EqualTo(CFDegree.Success));

            var bracers = Wear(hero, "CFBracersOfMissileDeflection", "gloves");
            Assert.That(Reactions(hero), Is.EqualTo(1), "It is on the Reactions tab.");
            Assert.That(Attack(hero, foe, 15, false), Is.EqualTo(CFDegree.Success), "Only against a ranged attack.");
            Assert.That(Attack(hero, foe, 16, true), Is.EqualTo(CFDegree.Success), "+2 is not enough, so it is not wasted.");
            Assert.That(Attack(hero, foe, 24, true), Is.EqualTo(CFDegree.CriticalSuccess), "Never against a critical hit.");
            Assert.That(Attack(hero, foe, 15, true), Is.EqualTo(CFDegree.Failure));

            Ready(hero);
            Assert.That(Attack(hero, foe, 15, true), Is.EqualTo(CFDegree.Success), "Once a day.");

            // Taking them off and putting them on does not make them ready.
            Assert.That(Sys<InventorySystem>().TryUnequip(hero, "gloves", silent: true, force: true));
            Assert.That(Reactions(hero), Is.Zero);
            Assert.That(Sys<InventorySystem>().TryEquip(hero, bracers, "gloves", silent: true, force: true));
            Assert.That(Attack(hero, foe, 15, true), Is.EqualTo(CFDegree.Success));

            Sys<CFReactionSystem>().RestoreDaily(hero);
            Assert.That(Attack(hero, foe, 15, true), Is.EqualTo(CFDegree.Failure));
        });
    }

    [Test]
    public async Task BandsOfForceShoveBackAndDoNotWorkOverArmor()
    {
        var hero = EntityUid.Invalid;
        await Run(() =>
        {
            hero = Put("CFGearTestHero");
            var foe = Put("CFGearTestFoe", 1);
            var bonuses = Sys<CFBonusSystem>();
            Wear(hero, "CFBandsOfForce", "gloves");
            Assert.That(bonuses.Total(hero, CFBonusStat.ArmorClass), Is.EqualTo(1));
            Assert.That(bonuses.Total(hero, CFBonusStat.Saves), Is.EqualTo(1));

            var reactions = Sys<CFReactionSystem>();
            reactions.AnswerCriticalMiss(hero, foe, ranged: true);
            Assert.That(Get<CFCombatOptionsComponent>(hero).ReactionSpent, Is.Zero, "Not for an arrow.");
            reactions.AnswerCriticalMiss(hero, foe);
            Assert.That(Get<CFCombatOptionsComponent>(hero).ReactionSpent, Is.Not.Zero);
            Assert.That(Get<Robust.Shared.Physics.Components.PhysicsComponent>(foe).LinearVelocity.X, Is.GreaterThan(1f), "It is shoved away.");

            Wear(hero, "CFLeatherArmor", "outerClothing");
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Sys<CFBonusSystem>().Total(hero, CFBonusStat.Saves), Is.Zero, "They do not work with armor.");
            Assert.That(Reactions(hero), Is.EqualTo(1));
            Assert.That(Sys<InventorySystem>().TryUnequip(hero, "outerClothing", silent: true, force: true));
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() => Assert.That(Sys<CFBonusSystem>().Total(hero, CFBonusStat.Saves), Is.EqualTo(1)));
    }

    [Test]
    public async Task ARingKeepsASpellAndCountersTheSameOne()
    {
        await Run(() =>
        {
            var hero = Put("CFGearTestHero");
            var foe = Put("CFGearTestFoe", 1);
            var ring = Wear(hero, "CFRingOfCounterspells", "gloves");
            var stored = Get<CFStoredSpellComponent>(ring);
            var store = Sys<CFStoredSpellSystem>();
            var reactions = Sys<CFReactionSystem>();
            var fear = Spell("CFFear");
            var barrage = Spell("CFForceBarrage");

            Assert.That(store.TryStore(hero, fear), Is.False, "Only when it has been made ready.");
            store.SetReady((ring, stored), hero, true);
            Assert.That(store.TryStore(hero, fear));
            Assert.That(stored.Spell, Is.EqualTo(fear.Comp.Spell));
            Assert.That(stored.Rank, Is.EqualTo(1));
            Assert.That(store.TryStore(hero, barrage), Is.False, "It holds one.");
            store.SetReady((ring, stored), hero, true);
            Assert.That(stored.Ready, Is.False);

            Assert.That(reactions.TryCounterspell(foe, barrage, d20: 20), Is.False);
            Assert.That(stored.Spell, Is.Not.Null, "Another spell leaves it alone.");
            Assert.That(reactions.TryCounterspell(foe, fear, d20: 20));
            Assert.That(stored.Spell, Is.Null);

            Ready(hero);
            Assert.That(reactions.TryCounterspell(foe, fear, d20: 20), Is.False, "It is empty now.");
        });
    }

    [Test]
    public async Task ASpellCastIntoARingDoesNothingElse()
    {
        await Run(() =>
        {
            var hero = Put("CFGearTestHero");
            var books = Sys<CFSpellbookSystem>();
            books.AddEntry(hero, "class:Cleric", CFSpellTradition.Primal, CFAbility.Wisdom, true);
            books.SetSlots(hero, "class:Cleric", new List<int> { 2, 2, 2 });
            var ring = Wear(hero, "CFRingOfCounterspells", "gloves");
            Hold(hero, "CFWandOfTailwind");
            Sys<CFStoredSpellSystem>().SetReady((ring, Get<CFStoredSpellComponent>(ring)), hero, true);

            var actions = Sys<SharedActionsSystem>();
            actions.PerformAction(hero, actions.GetActions(hero).Single(a => Get<MetaDataComponent>(a).EntityPrototype?.ID == "CFTailwind"));
            Assert.That(Get<CFStoredSpellComponent>(ring).Spell?.Id, Is.EqualTo("Tailwind"));
            Assert.That(Sys<CFBonusSystem>().Total(hero, CFBonusStat.Speed), Is.Zero);
        });
    }

    [Test]
    public async Task ASpellguardShieldGuardsAgainstSpellsAimedAtIt()
    {
        await Run(() =>
        {
            var hero = Put("CFGearTestHero");
            var foe = Put("CFGearTestFoe", 1);
            var shield = Hold(hero, "CFSpellguardShield");
            var effects = Sys<CFEffectSystem>();
            var shields = Sys<CFShieldSystem>();
            var spell = Spell("CFFear");
            var combat = Get<CFCombatantComponent>(hero);

            Assert.That(effects.GearSaveBonus(spell, foe, hero, CFDefenseType.Will, false), Is.Zero, "It is not raised.");
            effects.DealDamage(foe, hero, 10, "Fire", false, magical: true, spell: true);
            Assert.That(combat.CurrentHp, Is.EqualTo(490));

            shields.SetRaised((shield, Get<CFShieldComponent>(shield)), true);
            Assert.That(effects.GearSaveBonus(spell, foe, hero, CFDefenseType.Will, false), Is.EqualTo(2));
            Assert.That(effects.GearSaveBonus(spell, foe, hero, CFDefenseType.Reflex, true), Is.Zero, "An area is aimed at nobody.");
            Assert.That(effects.GearSaveBonus(foe, foe, hero, CFDefenseType.Will, false), Is.Zero, "Not a spell.");

            effects.DealDamage(foe, hero, 10, "Fire", false, magical: true, area: true, spell: true);
            Assert.That(combat.CurrentHp, Is.EqualTo(480));
            effects.DealDamage(foe, hero, 10, "Fire", false, magical: true, spell: true);
            Assert.That(combat.CurrentHp, Is.EqualTo(476), "Hardness 6 stops 6 of 10.");
            Assert.That(Get<CFShieldComponent>(shield).CurrentHp, Is.EqualTo(20));
        });
    }

    [Test]
    public async Task AForgeWardenShedsFireAndAnswersABlow()
    {
        await Run(() =>
        {
            var hero = Put("CFGearTestHero");
            var friend = Put("CFGearTestHero", 1);
            var foe = Put("CFGearTestFoe", 1);
            var shield = Hold(hero, "CFForgeWarden");
            var comp = Get<CFShieldComponent>(shield);
            var shields = Sys<CFShieldSystem>();
            var bonuses = Sys<CFBonusSystem>();
            var auras = Sys<CFAuraSystem>();

            int Fire(EntityUid mob) => bonuses.ModifyDamage(mob, "Fire", 10);

            shields.SetRaised((shield, comp), true);
            auras.RefreshNow(hero);
            Assert.That(Fire(hero), Is.EqualTo(5));
            Assert.That(Fire(friend), Is.EqualTo(5));
            Assert.That(Fire(foe), Is.EqualTo(10));

            shields.SetRaised((shield, comp), false);
            Assert.That(Fire(hero), Is.EqualTo(10));
            Assert.That(Fire(friend), Is.EqualTo(10));

            shields.SetRaised((shield, comp), true);
            auras.RefreshNow(hero);
            Drop(hero, shield);
            Assert.That(Fire(hero), Is.EqualTo(10), "It ends as the shield is let go of.");
            Assert.That(Fire(friend), Is.EqualTo(10));

            Assert.That(Sys<SharedHandsSystem>().TryForcePickupAnyHand(hero, shield, checkActionBlocker: false));
            shields.SetRaised((shield, comp), true);
            var health = Get<CFCombatantComponent>(foe);
            shields.Block(hero, (shield, comp), 8, foe);
            Assert.That(health.CurrentHp, Is.EqualTo(500), "The shield took no damage.");
            shields.Block(hero, (shield, comp), 10, foe);
            Assert.That(health.CurrentHp, Is.InRange(488, 498));

            var archer = Put("CFGearTestFoe", 3);
            shields.Block(hero, (shield, comp), 10, archer);
            Assert.That(Get<CFCombatantComponent>(archer).CurrentHp, Is.EqualTo(500), "Only an attacker beside its holder.");

            shields.DamageShield(hero, (shield, comp), 40);
            Assert.That(comp.Broken);
            Assert.That(Fire(friend), Is.EqualTo(10), "It ends as the shield breaks.");
        });
    }

    [Test]
    public async Task SpinesSnapOffFlyAndGrowBack()
    {
        await Run(() =>
        {
            var hero = Put("CFGearTestHero");
            var foe = Put("CFGearTestFoe", 3);
            var shield = Hold(hero, "CFSpinedShield");
            var comp = Get<CFShieldComponent>(shield);
            var spines = Get<CFSpinesComponent>(shield);
            var shields = Sys<CFShieldSystem>();

            Assert.That(shields.Block(hero, (shield, comp), 20), Is.EqualTo(14), "The holder takes all that Hardness 6 leaves.");
            Assert.That(spines.Spines, Is.EqualTo(3), "Two spines take 12 of the 14.");
            Assert.That(comp.CurrentHp, Is.EqualTo(22));

            var actions = Sys<SharedActionsSystem>();
            var shoot = actions.GetActions(hero).Single(a => Get<MetaDataComponent>(a).EntityPrototype?.ID == "CFActShootSpine");
            var ev = new CFActivityTargetEvent { Performer = hero, Target = foe };
            SEntMan.EventBus.RaiseLocalEvent(shoot, ev);
            Assert.That(ev.Handled);
            Assert.That(spines.Spines, Is.EqualTo(2));

            Sys<CFSpinesSystem>().Break((shield, spines), 5);
            var attempt = new Content.Shared.Actions.Events.ActionAttemptEvent(hero, foe);
            SEntMan.EventBus.RaiseLocalEvent(shoot, ref attempt);
            Assert.That(attempt.Cancelled, "None are left.");

            Sys<CFSpellItemServerSystem>().Rest(hero);
            Assert.That(spines.Spines, Is.EqualTo(5));
        });
    }

    [Test]
    public async Task ABackfireMantleGuardsAgainstItsOwnSide()
    {
        await Run(() =>
        {
            var hero = Put("CFGearTestHero");
            var friend = Put("CFGearTestHero", 1);
            var foe = Put("CFGearTestFoe", 1);
            Wear(hero, "CFBackfireMantleGreater", "neck");
            var effects = Sys<CFEffectSystem>();
            var fireball = Spell("CFFireball");
            Assert.That(effects.GearSaveBonus(fireball, friend, hero, CFDefenseType.Reflex, true), Is.EqualTo(2));
            Assert.That(effects.GearSaveBonus(fireball, hero, hero, CFDefenseType.Reflex, true), Is.EqualTo(2));
            Assert.That(effects.GearSaveBonus(fireball, foe, hero, CFDefenseType.Reflex, true), Is.Zero);
            Assert.That(effects.GearSaveBonus(fireball, friend, hero, CFDefenseType.Will, true), Is.Zero);

            var backfire = Sys<CFBackfireSystem>();
            Assert.That(backfire.SplashResistance(hero, friend), Is.EqualTo(10));
            Assert.That(backfire.SplashResistance(hero, foe), Is.Zero);
            Assert.That(backfire.SplashResistance(friend, hero), Is.Zero);
        });
    }

    [Test]
    public async Task AFightersForkLengthensAndShortens()
    {
        await Run(() =>
        {
            var hero = Put("CFGearTestHero");
            var fork = Hold(hero, "CFFightersFork");
            var mode = Get<CFReachModeComponent>(fork);
            var weapons = Sys<CFWeaponSystem>();
            var modes = Sys<CFReachModeSystem>();
            var pool = Get<CFActionPoolComponent>(hero);
            var range = Get<MeleeWeaponComponent>(fork).Range;
            Assert.That(weapons.Traits(fork).Thrown, Is.EqualTo(20));
            Assert.That(weapons.ReachFeet(fork), Is.EqualTo(5));

            var full = Hold(hero, "CFSteelShield");
            Drop(hero, full);
            var before = pool.Stamina;
            Assert.That(modes.Use((fork, mode), hero));
            Assert.That(pool.Stamina, Is.EqualTo(before - pool.StaminaPerAction).Within(0.01f));
            Assert.That(weapons.Traits(fork).Thrown, Is.Zero);
            Assert.That(weapons.ReachFeet(fork), Is.EqualTo(10));
            Assert.That(Get<WieldableComponent>(fork).Wielded);
            Assert.That(Get<MeleeWeaponComponent>(fork).Range, Is.GreaterThan(range));

            Assert.That(modes.Use((fork, mode), hero));
            Assert.That(weapons.Traits(fork).Thrown, Is.EqualTo(20));
            Assert.That(weapons.ReachFeet(fork), Is.EqualTo(5));
            Assert.That(Get<WieldableComponent>(fork).Wielded, Is.False);
            Assert.That(Get<MeleeWeaponComponent>(fork).Range, Is.EqualTo(range));
        });
    }

    [Test]
    public async Task ARetributionAxeRemembersOneBlow()
    {
        await Run(() =>
        {
            var hero = Put("CFGearTestHero");
            var foe = Put("CFGearTestFoe", 1);
            var axe = Hold(hero, "CFGearTestAxe");
            var grudge = Get<CFRetributionComponent>(axe);
            var strikes = Sys<CFStrikeSystem>();

            var burn = new CFDamagedEvent(foe, 3, "Fire", Persistent: true);
            SEntMan.EventBus.RaiseLocalEvent(hero, ref burn);
            Assert.That(grudge.Foe, Is.Null, "Burning is no attack.");

            while (grudge.Foe == null)
            {
                strikes.PerformStrike(foe, hero, strikes.UnarmedStats(foe), foe, melee: true, countMap: false, fixedMap: 0);
            }

            Assert.That(grudge.Foe, Is.EqualTo(foe));
            Get<CFCombatantComponent>(foe).ArmorClass = -40;
            Assert.That(Sys<CFWeaponSystem>().TryStats(axe, out var stats));
            var health = Get<CFCombatantComponent>(foe);
            strikes.PerformStrike(hero, foe, stats, axe, melee: true, countMap: false, fixedMap: 0);
            Assert.That(500 - health.CurrentHp, Is.AnyOf(3, 6), "1, and 2 more.");
            Assert.That(grudge.Foe, Is.Null);

            health.CurrentHp = 500;
            strikes.PerformStrike(hero, foe, stats, axe, melee: true, countMap: false, fixedMap: 0);
            Assert.That(500 - health.CurrentHp, Is.AnyOf(1, 2), "Only once.");
        });
    }
}
