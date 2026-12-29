using Content.IntegrationTests.Tests.CF.Character;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Checks;
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.Actions;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Items;
using Content.Shared.CF.Spells;
using Content.Shared.CF.Traits;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Classes;

/// <summary>Thaumaturge implements, on the real data.</summary>
[TestFixture]
[TestOf(typeof(CFImplementSystem))]
public sealed class CFImplementTest : GameTest
{
    private static readonly ProtoId<CFClassPrototype> ThaumaturgeId = "Thaumaturge";

    private static readonly Box2i Footprint = new(-1, -1, 3, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFImplementHero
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
  parent: CFImplementHero
  id: CFImplementFoe
  components:
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''
";

    private CFDevMap _map = default!;

    private CFCharacterFeatureSystem Features => SEntMan.System<CFCharacterFeatureSystem>();

    private CFImplementSystem Implements => SEntMan.System<CFImplementSystem>();

    private SharedHandsSystem Hands => SEntMan.System<SharedHandsSystem>();

    private EntityUid Spawn(string id = "CFImplementHero", int x = 0)
    {
        return SEntMan.SpawnAttachedTo(id, _map.Local(x, 0));
    }

    private void Choose(EntityUid hero, string id)
    {
        Features.Apply(hero, Server.ProtoMan.Index<CFClassChoicePrototype>(id).Grants, id);
    }

    private void Upgrade(EntityUid hero, string implement)
    {
        SEntMan.GetComponent<CFCombatantComponent>(hero).Level = 7;
        var xp = SEntMan.EnsureComponent<CFExperienceComponent>(hero);
        var cls = Server.ProtoMan.Index(ThaumaturgeId);
        var feature = cls.Features.Single(f => f.Name == "Implement Adept");
        xp.OptionPicks.Add(new CFOptionPick
        {
            Source = CFOptionChoices.FeatureSource(cls, feature),
            Slot = 0,
            Value = "pick:Adept" + implement,
        });
        Features.Apply(hero, feature.Grants, $"class:{cls.ID}:7:{feature.Name}");
    }

    [Test]
    public async Task AdeptChoiceOnlyOffersTheTwoOwnedImplementsStartingAtSeven()
    {
        await Server.WaitAssertion(() =>
        {
            var build = new CFCharacterBuildData { Class = "Thaumaturge" };
            build.ClassChoices.Add("ImplementAmulet");
            build.ClassChoices.Add("SecondImplementWandCold");
            var prototypes = Server.ProtoMan;
            var early = CFOptionChoices.Slots(prototypes, build, null, 6);
            Assert.That(early.Any(s => s.Choice.Kind == CFOptionChoiceKind.Implement), Is.False);
            var slot = CFOptionChoices.Slots(prototypes, build, null, 7)
                .Single(s => s.Choice.Kind == CFOptionChoiceKind.Implement);
            var allowed = CFOptionChoices.Allowed(prototypes, slot.Choice, build);
            Assert.That(allowed, Is.EquivalentTo(new[] { "pick:AdeptAmulet", "pick:AdeptWandFire", "pick:AdeptWandElectricity" }));
            var pick = new CFOptionPick { Source = slot.Source, Slot = slot.Slot, Value = "pick:AdeptBell" };
            build.OptionPicks.Add(pick);
            Assert.That(CFOptionChoices.Valid(prototypes, build, null), Is.Empty);
            pick.Value = "pick:AdeptWandCold";
            Assert.That(CFOptionChoices.Valid(prototypes, build, null), Is.Empty);
            pick.Value = "pick:AdeptWandFire";
            Assert.That(CFOptionChoices.Valid(prototypes, build, null).Count, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task CenserMovesWithItsUserAndSmokeDoesNotStack()
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 8, 2), avoidStructures: true);
        EntityUid hero = default, item = default, near = default, far = default;
        var smoke = SEntMan.System<CFCenserSystem>();
        await Server.WaitAssertion(() =>
        {
            hero = Spawn();
            near = Spawn("CFImplementFoe", 1);
            far = Spawn("CFImplementFoe", 6);
            item = Spawn("CFImplementCenser");
            Choose(hero, "ImplementCenser");
            Assert.That(Hands.TryPickupAnyHand(hero, item));
            Assert.That(smoke.SetRadius(hero, 15), Is.False);
            Assert.That(smoke.InSmoke(near));
            Assert.That(smoke.InSmoke(far), Is.False);
            var conditions = SEntMan.System<CFConditionSystem>();
            Assert.That(conditions.CircumstanceAttackPenalty(far, near), Is.Zero);
            Assert.That(conditions.CircumstanceAttackPenalty(far, near, ranged: true), Is.EqualTo(-1));
            Assert.That(conditions.CircumstanceAttackPenalty(near, far, ranged: true), Is.Zero);
            Assert.That(smoke.PerceptionPenalty(far, near), Is.EqualTo(-1));
            var bonuses = SEntMan.System<CFBonusSystem>();
            bonuses.AddBonus(far, CFBonusStat.AttackRoll, CFBonusType.Circumstance, -2, 60f);
            bonuses.AddBonus(far, CFBonusStat.Perception, CFBonusType.Circumstance, -1, 60f);
            Assert.That(conditions.CircumstanceAttackPenalty(far, near, ranged: true), Is.Zero);
            Assert.That(smoke.PerceptionPenalty(far, near), Is.Zero);
            Assert.That(smoke.Conceals(near, far), Is.False);
            Assert.That(smoke.Swing(hero));
            Assert.That(smoke.Conceals(near, far));
            Assert.That(smoke.Conceals(far, near));
            Assert.That(conditions.TargetingDc(far, near), Is.EqualTo(5));
            SEntMan.System<CFCharacterFeatureSystem>().GrantSense(far, CFSense.Smokeworker);
            Assert.That(conditions.TargetingDc(far, near), Is.Zero);
            Assert.That(smoke.Swing(hero), Is.False);
        });
        await Pair.RunSeconds(0.3f);
        await Server.WaitAssertion(() =>
        {
            var state = SEntMan.GetComponent<CFCenserUserComponent>(hero);
            Assert.That(SEntMan.EntityExists(state.Smoke));
            Assert.That(state.ShownThick);
            Assert.That(Hands.TryDrop(hero, item, checkActionBlocker: false));
            Assert.That(smoke.InSmoke(near), Is.False);
        });
        await Pair.RunSeconds(6.1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<CFCenserUserComponent>(hero).Smoke, Is.Null);
            Assert.That(Hands.TryPickupAnyHand(hero, item));
            Assert.That(smoke.InSmoke(near));
            Assert.That(smoke.Conceals(far, near), Is.False);
            Assert.That(smoke.Swing(hero), Is.False);
            Assert.That(smoke.SetRadius(hero, 0));
            Assert.That(smoke.InSmoke(near), Is.False);
            Assert.That(smoke.SetRadius(hero, 10), Is.False);
        });
    }

    [Test]
    public async Task CenserAdeptChecksSpellsAndSpeechOncePerEnemy()
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 8, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn();
            Choose(hero, "ImplementCenser");
            var item = Spawn("CFImplementCenser");
            Assert.That(Hands.TryPickupAnyHand(hero, item));
            var smoke = SEntMan.System<CFCenserSystem>();
            var foe = Spawn("CFImplementFoe", 4);
            var immune = Spawn("CFImplementFoe", 1);
            var ally = Spawn(x: 1);
            var second = Spawn("CFImplementFoe", 2);
            SEntMan.EnsureComponent<CFConditionImmunityComponent>(immune).Traits.Add("Inhaled");
            Assert.That(smoke.InSmoke(foe), Is.False);
            Upgrade(hero, "Censer");
            Assert.That(smoke.SetRadius(hero, 20));
            Assert.That(smoke.InSmoke(foe));
            var state = SEntMan.GetComponent<CFCenserUserComponent>(hero);
            var action = Spawn("CFActBonMot");
            foreach (var actor in new[] { foe, immune, ally, second })
            {
                SEntMan.System<CFBonusSystem>().AddBonus(actor, CFBonusStat.Fortitude, CFBonusType.Untyped, -100, 60f);
                if (actor == second)
                {
                    var speech = new ActionPerformedEvent(actor, hero);
                    SEntMan.EventBus.RaiseLocalEvent(action, ref speech);
                    continue;
                }

                var cast = new CFSpellCastEvent(action);
                SEntMan.EventBus.RaiseLocalEvent(actor, ref cast);
            }

            Assert.That(state.Checked.Keys, Is.EquivalentTo(new[] { foe, second }));
            Assert.That(SEntMan.GetComponent<CFConditionComponent>(foe).SickenedValue, Is.Positive);
            Assert.That(SEntMan.GetComponent<CFConditionComponent>(second).SickenedValue, Is.Positive);
            SEntMan.GetComponent<CFConditionComponent>(foe).SickenedValue = 0;
            var repeated = new ActionPerformedEvent(foe, hero);
            SEntMan.EventBus.RaiseLocalEvent(action, ref repeated);
            Assert.That(SEntMan.GetComponent<CFConditionComponent>(foe).SickenedValue, Is.Zero);
        });
    }

    [TestCase("ImplementShield")]
    [TestCase("SecondImplementShield")]
    public async Task WardingShieldSurvivesAndExploitRaisesItAtFive(string choice)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn();
            var target = Spawn("CFImplementFoe", 1);
            var pick = Server.ProtoMan.Index<CFClassChoicePrototype>(choice);
            if (choice == "ImplementShield")
                Choose(hero, choice);
            else
                Features.Apply(hero, pick.Features.Single(f => f.Level == 5).Grants, choice);

            var uid = Spawn("CFImplementShield");
            Assert.That(Hands.TryPickupAnyHand(hero, uid));
            var item = SEntMan.GetComponent<CFShieldComponent>(uid);
            var shields = SEntMan.System<CFShieldSystem>();
            var actions = SEntMan.System<CFActivitySystem>();
            var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);
            combat.Level = 4;
            actions.Mark(hero, target, prey: false);
            Assert.That(item.Raised, Is.False);
            combat.Level = 5;
            actions.Mark(hero, target, prey: true);
            Assert.That(item.Raised, Is.False);
            actions.Mark(hero, target, prey: false);
            Assert.That(shields.RaisedBonus(hero), Is.EqualTo(2));

            Assert.That(shields.Block(hero, (uid, item), 40), Is.EqualTo(35));
            Assert.That(item.CurrentHp, Is.EqualTo(1));
            Assert.That(item.Broken);
            Assert.That(shields.RaisedBonus(hero), Is.EqualTo(1));
            Assert.That(shields.Block(hero, (uid, item), 5), Is.EqualTo(5));
            shields.SetRaised((uid, item), false);
            actions.Mark(hero, target, prey: false);
            Assert.That(item.Raised);
            shields.ChangeHitPoints(hero, (uid, item), 9);
            Assert.That(shields.RaisedBonus(hero), Is.EqualTo(1));
            shields.ChangeHitPoints(hero, (uid, item), 1);
            Assert.That(shields.RaisedBonus(hero), Is.EqualTo(2));
            Assert.That(shields.Block(hero, (uid, item), 5), Is.Zero);
        });
    }

    [TestCase("CFImplementShield", true, true, true)]
    [TestCase("CFSteelShield", true, true, false)]
    [TestCase("CFImplementShield", false, true, false)]
    [TestCase("CFImplementShield", true, false, false)]
    public async Task OnlyRaisedAdeptShieldBlocksMagic(string prototype, bool adept, bool raised, bool wards)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn();
            var foe = Spawn("CFImplementFoe", 1);
            Choose(hero, "ImplementShield");
            if (adept)
                Upgrade(hero, "Shield");
            var uid = Spawn(prototype);
            Assert.That(Hands.TryPickupAnyHand(hero, uid));
            var item = SEntMan.GetComponent<CFShieldComponent>(uid);
            SEntMan.System<CFShieldSystem>().SetRaised((uid, item), raised);
            var conditions = SEntMan.System<CFConditionSystem>();
            var magic = new HashSet<ProtoId<CFTraitPrototype>> { "Magical" };
            int Save(CFDefenseType defense, bool magical = true) =>
                conditions.DefenseModifier(hero, defense, magical ? magic : null);

            foreach (var defense in new[] { CFDefenseType.Fortitude, CFDefenseType.Reflex, CFDefenseType.Will })
                Assert.That(Save(defense) - Save(defense, false), Is.EqualTo(wards ? 2 : 0));
            Assert.That(Save(CFDefenseType.Perception), Is.EqualTo(Save(CFDefenseType.Perception, false)));
            var will = Save(CFDefenseType.Will, false);
            SEntMan.System<CFBonusSystem>().AddBonus(hero, CFBonusStat.Saves, CFBonusType.Status, 1, 6f);
            Assert.That(Save(CFDefenseType.Will) - will, Is.EqualTo(wards ? 2 : 1));

            var attack = new CFDamageEffect { Flat = 9, DamageType = "Fire", ScaleByDegree = false };
            var args = new CFEffectArgs { User = foe, Target = hero, Source = foe };
            var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);
            attack.Apply(SEntMan, args);
            Assert.That(combat.CurrentHp, Is.EqualTo(491));
            args.Traits = magic;
            attack.Apply(SEntMan, args);
            Assert.That(combat.CurrentHp, Is.EqualTo(wards ? 487 : 482));
            Assert.That(item.CurrentHp, Is.EqualTo(wards ? 16 : 20));
            attack.Apply(SEntMan, args);
            Assert.That(combat.CurrentHp, Is.EqualTo(wards ? 478 : 473), "Only one reaction");
        });
    }

    [Test]
    public async Task AdeptAmuletLeavesResistanceOnlyForTheDamageItIntercepted()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid ally = default;
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn();
            Choose(hero, "ImplementAmulet");
            Upgrade(hero, "Amulet");
            var foe = Spawn("CFImplementFoe", 1);
            ally = Spawn(x: 1);
            SEntMan.GetComponent<CFCombatOptionsComponent>(hero).Exploited = foe;
            Assert.That(Hands.TryPickupAnyHand(hero, Spawn("CFImplementAmulet")));
            var remaining = SEntMan.System<CFReactionSystem>().AnswerDamage(ally, foe, 20, "Slashing");
            Assert.That(remaining, Is.EqualTo(11));
            var bonuses = SEntMan.System<CFBonusSystem>();
            Assert.That(bonuses.ModifyDamage(ally, "Slashing", 10), Is.EqualTo(5));
            Assert.That(bonuses.ModifyDamage(ally, "Fire", 10), Is.EqualTo(10));
        });
        await Pair.RunSeconds(6.5f);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<CFBonusSystem>().ModifyDamage(ally, "Slashing", 10), Is.EqualTo(10)));
    }

    [TestCase(15, true, 1)]
    [TestCase(40, true, 0)]
    [TestCase(15, false, 0)]
    public async Task WeaponInterruptionDealsOneOnlyOnAnOrdinaryFailure(int armor, bool adept, int expected)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn();
            var foe = Spawn("CFImplementFoe", 1);
            Assert.That(Hands.TryPickupAnyHand(hero, Spawn("CFLongsword")));
            SEntMan.GetComponent<CFCombatantComponent>(hero).PrintedAttack = 0;
            var target = SEntMan.GetComponent<CFCombatantComponent>(foe);
            target.ArmorClass = armor;
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(hero);
            options.StratagemTarget = foe;
            options.StratagemRoll = 10;
            SEntMan.System<CFStrikeSystem>().ReactionStrike(hero, foe, adeptInterruption: adept);
            Assert.That(500 - target.CurrentHp, Is.EqualTo(expected));
        });
    }

    [TestCase("Piercing", true, false, 14)]
    [TestCase("Slashing", true, false, 14)]
    [TestCase("Piercing", false, false, 7)]
    [TestCase("Bludgeoning", true, false, 7)]
    [TestCase("Bleed", false, true, 14)]
    [TestCase("Bleed", false, false, 7)]
    public async Task ChaliceEnhancesOnlyQualifyingInjuries(string damage, bool critical, bool persistent, int expected)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn();
            Upgrade(hero, "Chalice");
            var ally = Spawn(x: 1);
            var foe = Spawn("CFImplementFoe", 1);
            SEntMan.System<CFEffectSystem>().DealDamage(foe, ally, 50, damage, critical, attackRoll: true, persistent: persistent);
            var chalice = SEntMan.System<CFChaliceSystem>();
            chalice.Drink(hero, ally, hero, drain: false);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(ally);
            Assert.That(combat.TemporaryHp, Is.EqualTo(expected));
            Assert.That(chalice.Ready(hero), Is.False);
            chalice.Drink(hero, ally, hero, drain: true);
            Assert.That(combat.CurrentHp, Is.EqualTo(450));
        });
    }

    [Test]
    public async Task ChaliceDrainChecksThePatientsIdentityRangeAndTimeOfInjury()
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 10, 2), avoidStructures: true);
        EntityUid hero = default, ally = default;
        await Server.WaitAssertion(() =>
        {
            hero = Spawn();
            Upgrade(hero, "Chalice");
            ally = Spawn(x: 1);
            var far = Spawn(x: 8);
            var foe = Spawn("CFImplementFoe", 1);
            var effects = SEntMan.System<CFEffectSystem>();
            effects.DealDamage(foe, ally, 100, "Slashing", critical: true, attackRoll: true);
            effects.DealDamage(foe, far, 100, "Slashing", critical: true, attackRoll: true);
            var injuries = SEntMan.GetComponent<CFChaliceAdeptComponent>(hero).Injuries;
            Assert.That(injuries.Keys, Is.EquivalentTo(new[] { ally }));
            SEntMan.System<CFChaliceSystem>().Drink(hero, ally, hero, drain: true);
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(ally).CurrentHp, Is.EqualTo(435));
        });
        await Pair.RunSeconds(12.5f);
        await Server.WaitAssertion(() =>
        {
            var chalice = SEntMan.System<CFChaliceSystem>();
            Assert.That(chalice.Ready(hero));
            chalice.Drink(hero, ally, hero, drain: false);
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(ally).TemporaryHp, Is.EqualTo(7));
        });
    }

    [Test]
    public async Task WandOffersTwoElementsAtDoubleRangeSharingOneBoost()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn();
            var foe = Spawn("CFImplementFoe", 1);
            Choose(hero, "ImplementWandCold");
            Upgrade(hero, "WandFire");
            Assert.That(SEntMan.GetComponent<CFCombatOptionsComponent>(hero).AdeptImplement, Is.EqualTo(CFImplementKind.Wand));
            var actions = SEntMan.System<SharedActionsSystem>().GetActions(hero)
                .Where(a => SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID.StartsWith("CFActFlingMagic") == true)
                .ToDictionary(a => SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype!.ID, a => a.Owner);
            Assert.That(actions.Keys, Is.EquivalentTo(new[]
            {
                "CFActFlingMagicAdeptFire", "CFActFlingMagicAdeptCold",
                "CFActFlingMagicAdeptBoostedFire", "CFActFlingMagicAdeptBoostedCold",
            }));
            foreach (var action in actions.Values)
                Assert.That(SEntMan.GetComponent<Content.Shared.Actions.Components.TargetActionComponent>(action).Range, Is.EqualTo(24.25f));

            var boosted = actions["CFActFlingMagicAdeptBoostedFire"];
            var effects = SEntMan.GetComponent<CFDegreeEffectsComponent>(boosted).Effects;
            SEntMan.System<CFEffectSystem>().Run(effects, new CFEffectArgs
            {
                User = hero, Target = foe, Source = boosted, Defense = CFDefenseType.Reflex,
                Degree = CFDegree.CriticalFailure, BasicSave = true,
            });
            var burn = SEntMan.GetComponent<CFPersistentDamageComponent>(foe).Entries.Single();
            Assert.That(burn.Dice, Is.EqualTo(2));
            Assert.That(burn.Die, Is.EqualTo(10));
            foreach (var (id, action) in actions)
            {
                var cooldown = SEntMan.GetComponent<Content.Shared.Actions.Components.ActionComponent>(action).Cooldown;
                Assert.That(cooldown.HasValue, Is.EqualTo(id.Contains("Boosted")));
            }
        });
    }

    [TestCase("Cold", CFDegree.Failure, false, true)]
    [TestCase("Cold", CFDegree.CriticalFailure, true, false)]
    [TestCase("Cold", CFDegree.Success, false, false)]
    [TestCase("Electricity", CFDegree.Failure, false, true)]
    [TestCase("Electricity", CFDegree.CriticalSuccess, false, false)]
    public async Task WandEffectsRequireFailedSaveAndDamage(string element, CFDegree degree, bool resist, bool expected)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn();
            var foe = Spawn("CFImplementFoe", 1);
            var bonuses = SEntMan.System<CFBonusSystem>();
            if (resist)
                bonuses.AddResistance(foe, element, 100, false, 12f);
            var wand = new CFWandEffect { DamageType = element };
            wand.Apply(SEntMan, new CFEffectArgs
            {
                User = hero, Target = foe, Source = hero, Defense = CFDefenseType.Reflex,
                Degree = degree, BasicSave = true,
            });
            if (element == "Cold")
                Assert.That(bonuses.Total(foe, CFBonusStat.Speed), Is.EqualTo(expected ? -10 : 0));
            else
                Assert.That(SEntMan.System<CFConditionSystem>().IsOffGuardTo(foe, hero), Is.EqualTo(expected));
        });
    }

    [Test]
    public async Task BellUpgradeOnlyChangesTheOwnersReaction()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var adept = Spawn();
            Choose(adept, "ImplementBell");
            Upgrade(adept, "Bell");
            var initiate = Spawn(x: 1);
            Choose(initiate, "ImplementBell");
            foreach (var owner in new[] { adept, initiate })
            {
                var reaction = SEntMan.GetComponent<CFReactionsComponent>(owner).Known.Single().Reaction;
                var save = (CFSaveOrEffect) reaction.OnEnemy.Single();
                var duration = owner == adept ? 18f : 6f;
                foreach (var effect in save.Failure.Concat(save.CriticalFailure).Cast<CFApplyConditionEffect>())
                {
                    Assert.That(effect.DurationSeconds, Is.EqualTo(duration));
                }
            }
        });
    }

    [TestCase(false, CFConditionKind.Enfeebled, CFConditionKind.Clumsy)]
    [TestCase(true, CFConditionKind.Clumsy, CFConditionKind.Enfeebled)]
    public async Task RingBellAnswersTheExploitedEnemysSpell(bool clumsy, CFConditionKind given, CFConditionKind not)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn();
            Choose(hero, "ImplementBell");
            var bell = Spawn("CFImplementBell");
            Assert.That(Hands.TryPickupAnyHand(hero, bell));
            SEntMan.GetComponent<CFBellComponent>(bell).Clumsy = clumsy;
            var foe = Spawn("CFImplementFoe", 1);
            SEntMan.EnsureComponent<CFThrallComponent>(foe);
            SEntMan.GetComponent<CFCombatOptionsComponent>(hero).Exploited = foe;

            SEntMan.System<CFReactionSystem>().AnswerExploitedCast(foe);

            var conditions = SEntMan.System<CFConditionSystem>();
            var state = SEntMan.GetComponent<CFConditionComponent>(foe);
            int Of(CFConditionKind kind) => kind == CFConditionKind.Clumsy ? state.ClumsyValue : conditions.Value(foe, kind);
            Assert.That(Of(given), Is.Positive);
            Assert.That(Of(not), Is.Zero);
        });
    }

    [Test]
    public async Task RegaliaAdeptHelpsNearbyAlliesOnlyWhileHeld()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default, ally = default, item = default;
        await Server.WaitAssertion(() =>
        {
            hero = Spawn();
            ally = Spawn(x: 1);
            Choose(hero, "ImplementRegalia");
            Upgrade(hero, "Regalia");
            foreach (var skill in new[] { "Deception", "Diplomacy", "Intimidation" })
                Features.RaiseProficiency(hero, skill, CFProficiencyRank.Master);
            item = Spawn("CFImplementRegalia");
            Assert.That(Hands.TryPickupAnyHand(hero, item));
        });
        await Pair.RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            var bonuses = SEntMan.System<CFBonusSystem>();
            Assert.That(bonuses.Total(hero, CFBonusStat.SkillChecks, skill: "Diplomacy"), Is.EqualTo(2));
            var mental = new HashSet<ProtoId<CFTraitPrototype>> { "Mental" };
            foreach (var recipient in new[] { hero, ally })
            {
                Assert.That(bonuses.Total(recipient, CFBonusStat.Saves, traits: mental), Is.EqualTo(1));
                Assert.That(bonuses.Total(recipient, CFBonusStat.Damage), Is.EqualTo(2));
            }
            Assert.That(Hands.TryDrop(hero, item, checkActionBlocker: false));
        });
        await Pair.RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<CFBonusSystem>().Total(ally, CFBonusStat.Damage), Is.Zero));
    }

    [Test]
    public async Task EmpowermentNeedsAnImplementAndFreeHands()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        bool nothing = true, implement = false, withPistol = false, pistolAlone = true, withMusket = true;
        await Server.WaitPost(() =>
        {
            var hero = Spawn();
            nothing = Implements.Empowers(hero);
            var amulet = Spawn("CFImplementAmulet");
            Hands.TryPickupAnyHand(hero, amulet);
            implement = Implements.Empowers(hero);
            var pistol = Spawn("CFFlintlockPistol");
            Hands.TryPickupAnyHand(hero, pistol);
            withPistol = Implements.Empowers(hero);
            Hands.TryDrop(hero, amulet);
            pistolAlone = Implements.Empowers(hero);
            Hands.TryDrop(hero, pistol);

            Hands.TryPickupAnyHand(hero, Spawn("CFImplementAmulet"));
            Hands.TryPickupAnyHand(hero, Spawn("CFFlintlockMusket"));
            withMusket = Implements.Empowers(hero);
        });

        Assert.Multiple(() =>
        {
            Assert.That(nothing, Is.False);
            Assert.That(implement, Is.True);
            Assert.That(withPistol, Is.True);
            Assert.That(pistolAlone, Is.False);
            Assert.That(withMusket, Is.False, "A two-handed weapon leaves no room.");
        });
    }

    [Test]
    public async Task AWeaponImplementIsAnyOneHandedWeapon()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        bool before = true, after = false, empowered = false;
        await Server.WaitPost(() =>
        {
            var hero = Spawn();
            Hands.TryPickupAnyHand(hero, Spawn("CFFlintlockPistol"));
            before = Implements.IsHolding(hero, CFImplementKind.Weapon);
            Choose(hero, "ImplementWeapon");
            after = Implements.IsHolding(hero, CFImplementKind.Weapon);
            empowered = Implements.Empowers(hero);
        });

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.False);
            Assert.That(after, Is.True);
            Assert.That(empowered, Is.True);
        });
    }

    [Test]
    public async Task EveryImplementIsTheKindItsNameSays()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            foreach (var kind in new[] { "Amulet", "Bell", "Censer", "Chalice", "Lantern", "Mirror", "Regalia", "Shield", "Tome", "Wand" })
            {
                var item = Spawn("CFImplement" + kind);
                Assert.That(SEntMan.GetComponent<CFImplementComponent>(item).Kind.ToString(), Is.EqualTo(kind));
            }
        });
    }

    [Test]
    public async Task AmuletsAbeyanceNeedsTheAmuletAndTheExploit()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        int noExploit = 0, noAmulet = 0, both = 0;
        await Server.WaitPost(() =>
        {
            var reactions = SEntMan.System<CFReactionSystem>();
            var hero = Spawn();
            Choose(hero, "ImplementAmulet");
            var ally = Spawn(x: 1);
            var foe = Spawn("CFImplementFoe", 1);
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(hero);

            noAmulet = (options.Exploited = foe) == foe ? reactions.AnswerDamage(ally, foe, 20, "Slashing") : 0;
            Hands.TryPickupAnyHand(hero, Spawn("CFImplementAmulet"));
            options.Exploited = null;
            noExploit = reactions.AnswerDamage(ally, foe, 20, "Slashing");
            options.Exploited = foe;
            both = reactions.AnswerDamage(ally, foe, 20, "Slashing");
        });

        Assert.Multiple(() =>
        {
            Assert.That(noAmulet, Is.EqualTo(20));
            Assert.That(noExploit, Is.EqualTo(20));
            Assert.That(both, Is.EqualTo(17), "2 + level 1 comes off.");
        });
    }

    [Test]
    public async Task RegaliaHelpsAlliesWhileHeld()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default, ally = default;
        var fear = new HashSet<ProtoId<CFTraitPrototype>> { "Fear" };
        int without = 1, with = 0, own = 0;
        await Server.WaitPost(() =>
        {
            hero = Spawn();
            Features.Apply(hero, Server.ProtoMan.Index(new ProtoId<CFClassPrototype>("Champion")).Features.First(f => f.Name == "Champion's Aura").Grants, "aura");
            Choose(hero, "ImplementRegalia");
            ally = Spawn(x: 1);
        });
        await Pair.RunSeconds(0.5f);
        await Server.WaitPost(() =>
        {
            without = SEntMan.System<CFBonusSystem>().Total(ally, CFBonusStat.Saves, traits: fear);
            Hands.TryPickupAnyHand(hero, Spawn("CFImplementRegalia"));
        });
        await Pair.RunSeconds(0.5f);
        await Server.WaitPost(() =>
        {
            with = SEntMan.System<CFBonusSystem>().Total(ally, CFBonusStat.Saves, traits: fear);
            own = SEntMan.System<CFBonusSystem>().Total(hero, CFBonusStat.Saves, traits: fear);
        });

        Assert.Multiple(() =>
        {
            Assert.That(without, Is.EqualTo(0));
            Assert.That(with, Is.EqualTo(1));
            Assert.That(own, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task AWandActionNeedsTheWand()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        bool empty = true, held = false;
        await Server.WaitPost(() =>
        {
            var hero = Spawn();
            var action = SEntMan.Spawn("CFActFlingMagicFire", Robust.Shared.Map.MapCoordinates.Nullspace);
            var first = new ActionAttemptEvent(hero, null);
            SEntMan.EventBus.RaiseLocalEvent(action, ref first);
            empty = !first.Cancelled;
            Hands.TryPickupAnyHand(hero, Spawn("CFImplementWand"));
            var second = new ActionAttemptEvent(hero, null);
            SEntMan.EventBus.RaiseLocalEvent(action, ref second);
            held = !second.Cancelled;
        });

        Assert.Multiple(() =>
        {
            Assert.That(empty, Is.False);
            Assert.That(held, Is.True);
        });
    }

    [Test]
    public async Task EveryOptionCanBeApplied()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var count = 0;
        await Server.WaitPost(() =>
        {
            foreach (var choice in Server.ProtoMan.EnumeratePrototypes<CFClassChoicePrototype>().Where(c => c.Class.Id == "Thaumaturge"))
            {
                var hero = Spawn();
                Features.Apply(hero, choice.Grants, choice.ID);
                foreach (var feature in choice.Features)
                {
                    Features.Apply(hero, feature.Grants, choice.ID);
                }

                count++;
            }
        });

        Assert.That(count, Is.EqualTo(26));
    }
}
