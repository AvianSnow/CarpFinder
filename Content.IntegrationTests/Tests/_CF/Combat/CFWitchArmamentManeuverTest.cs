using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Character;
using Content.Shared.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Spells;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Combat;

[TestFixture]
[TestOf(typeof(CFManeuverSystem))]
public sealed class CFWitchArmamentManeuverTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFWitchManeuverHero
  components:
  - type: CFCombatant
    level: 4
    maxHp: 5000
    currentHp: 5000
  - type: CFAbilityScore
    abilityModifiers:
      Strength: 60
      Dexterity: 0
  - type: CFCombatOptions
  - type: CFActionPool
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFWitchManeuverHero
  id: CFWitchManeuverEnemy
  components:
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''
";

    private EntityUid _user;
    private EntityUid _foe;
    private EntityUid _item;
    private EntityUid _held;
    private SharedHandsSystem Hands => SEntMan.System<SharedHandsSystem>();
    private CFManeuverSystem Maneuvers => SEntMan.System<CFManeuverSystem>();
    private CFActionPoolSystem Actions => SEntMan.System<CFActionPoolSystem>();
    private CFCharacterFeatureSystem Features => SEntMan.System<CFCharacterFeatureSystem>();

    private EntityUid Hold(EntityUid uid, string id)
    {
        var item = SEntMan.SpawnAttachedTo(id, SEntMan.GetComponent<TransformComponent>(uid).Coordinates);
        Assert.That(Hands.TryPickupAnyHand(uid, item, checkActionBlocker: false), Is.True);
        return item;
    }

    private async Task Prepare(string choice = "ArmamentHair", string weapon = "CFDagger", bool stronger = false)
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 4, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            _user = SEntMan.SpawnAttachedTo("CFWitchManeuverHero", map.Local(0, 0));
            _foe = SEntMan.SpawnAttachedTo("CFWitchManeuverEnemy", map.Local(1, 0));
            Actions.Ensure(_user);
            if (stronger)
                Features.GrantUnarmedAttack(_user, 1, 6, "Piercing", false, false);
            var xp = SEntMan.EnsureComponent<CFExperienceComponent>(_user);
            xp.OptionPicks.Add(new CFOptionPick { Source = "CFWitchsArmaments", Slot = 0, Value = "pick:" + choice });
            Features.ApplyFeat(_user, Server.ProtoMan.Index<CFFeatPrototype>("CFWitchsArmaments"));
            _item = Hold(_foe, "CFDagger");
            _held = Hold(_user, weapon);
            Hold(_user, "CFDagger");
            Assert.That(Hands.CountFreeHands(_user), Is.Zero);
            SEntMan.GetComponent<CFCombatantComponent>(_user).TrainedSkills.Add("Athletics");
            SEntMan.System<CFBonusSystem>().AddBonus(_user, CFBonusStat.UnarmedPotency, CFBonusType.Item, 1, 30f);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task HairUsesAgileAthleticsAndTypedPotencyEvenWhenSecondary(bool stronger)
    {
        await Prepare(stronger: stronger);
        await Server.WaitAssertion(() =>
        {
            var pool = SEntMan.GetComponent<CFActionPoolComponent>(_user);
            pool.MapAttacks = 1;
            var attacks = SEntMan.System<CFStrikeSystem>().UnarmedStats(_user);
            Assert.That(attacks.Traits.Trip, Is.EqualTo(!stronger));
            Assert.That(attacks.Traits.Disarm, Is.EqualTo(!stronger));
            Assert.That(Maneuvers.CanUse(_user, CFBasicAction.Trip, _foe), Is.True);
            Assert.That(Maneuvers.CanDisarm(_user, _foe), Is.True);
            Assert.That(Maneuvers.CanDisarm(_user, _foe, 5), Is.False, "Hair cannot extend a weapon Lunge.");
            Assert.That(Maneuvers.TripBonus(_user, _foe, out var trip, out var agileTrip), Is.EqualTo(1));
            Assert.That(Maneuvers.DisarmAttackBonus(_user, out var disarm, out var agileDisarm), Is.EqualTo(1));
            Assert.That(trip, Is.Null);
            Assert.That(disarm, Is.Null);
            Assert.That(Actions.MapPenalty(_user, agileTrip), Is.EqualTo(-4));
            Assert.That(Actions.MapPenalty(_user, agileDisarm), Is.EqualTo(-4));
            SEntMan.System<CFBonusSystem>().AddBonus(_user, CFBonusStat.SkillChecks, CFBonusType.Item, 2, 30f, skill: "Athletics");
            Assert.That(Maneuvers.TripBonus(_user, _foe, out _, out _), Is.Zero);
            Assert.That(Maneuvers.DisarmAttackBonus(_user, out _, out _), Is.Zero);

            var before = Actions.ReadyCount(_user);
            Assert.That(Maneuvers.TryDisarm(_user, _foe), Is.True);
            var conditions = SEntMan.System<CFConditionSystem>();
            Assert.That(!Hands.IsHolding(_foe, _item) || conditions.GripPenalty(_foe, _item) == -2, Is.True);
            Assert.That(Maneuvers.TryUse(_user, CFBasicAction.Trip, _foe), Is.True);
            Assert.That(conditions.IsProne(_foe), Is.True);
            Assert.That(Actions.ReadyCount(_user), Is.EqualTo(before - 2));
            Assert.That(pool.MapAttacks, Is.EqualTo(3));
        });
    }

    [TestCase("ArmamentNails")]
    [TestCase("ArmamentTeeth")]
    public async Task OtherArmamentsCannotReplaceAFreeHand(string choice)
    {
        await Prepare(choice);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Maneuvers.CanTrip(_user, _foe), Is.False);
            Assert.That(Maneuvers.CanDisarm(_user, _foe), Is.False);
        });
    }

    [TestCase("CFSickle", true)]
    [TestCase("CFOrcKnuckleDagger", false)]
    public async Task HeldWeaponTakesPriorityForItsOwnManeuver(string weapon, bool trips)
    {
        await Prepare(weapon: weapon);
        await Server.WaitAssertion(() =>
        {
            var tripBonus = Maneuvers.TripBonus(_user, _foe, out var trip, out _);
            var disarmBonus = Maneuvers.DisarmAttackBonus(_user, out var disarm, out _);
            Assert.That(trip, Is.EqualTo(trips ? _held : (EntityUid?) null));
            Assert.That(disarm, Is.EqualTo(trips ? (EntityUid?) null : _held));
            Assert.That(tripBonus, Is.EqualTo(trips ? 0 : 1));
            Assert.That(disarmBonus, Is.EqualTo(trips ? 1 : 0));
        });
    }

    [Test]
    public async Task HairCannotBypassTrainingOrWolfStance()
    {
        await Prepare();
        await Server.WaitAssertion(() =>
        {
            var combat = SEntMan.GetComponent<CFCombatantComponent>(_user);
            combat.TrainedSkills.Remove("Athletics");
            Assert.That(Maneuvers.CanDisarm(_user, _foe), Is.False);
            combat.TrainedSkills.Add("Athletics");
            Features.ApplyFeat(_user, Server.ProtoMan.Index<CFFeatPrototype>("CFWolfStance"));
            var actions = SEntMan.System<SharedActionsSystem>();
            var stance = actions.GetActions(_user).Single(a =>
                SEntMan.GetComponent<MetaDataComponent>(a.Owner).EntityPrototype?.ID == "CFActWolfStance");
            actions.PerformAction(_user, stance);
            Assert.That(SEntMan.System<CFStanceSystem>().Current(_user), Is.Not.Null);
            Assert.That(Maneuvers.CanTrip(_user, _foe), Is.False);
            Assert.That(Maneuvers.CanDisarm(_user, _foe), Is.False);
        });
    }

    private static HumanoidCharacterProfile Witch(string armament)
    {
        var build = new CFCharacterBuildData { Class = "Witch", ClassFeat = "CFWitchsArmaments" };
        build.OptionPicks.Add(new CFOptionPick { Source = "CFWitchsArmaments", Slot = 0, Value = "pick:" + armament });
        return HumanoidCharacterProfile.DefaultWithSpecies("Human").WithCFBuild(build);
    }

    /// <summary>Changing the pick retires the old armament, also while a form holds a copy of it.</summary>
    [TestCase("None")]
    [TestCase("BattleForm")]
    [TestCase("Apparition")]
    public async Task ChangingTheArmamentRetiresTheOldOne(string form)
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var spawn = SEntMan.System<CFCharacterSpawnSystem>();
            var forms = SEntMan.System<CFBattleFormSystem>();
            var apparitions = SEntMan.System<CFApparitionSystem>();
            spawn.ApplyBuild(hero, Witch("ArmamentHair"));
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(hero);

            void AssertArmament(int die, bool hair)
            {
                Assert.That(options.NaturalDie, Is.EqualTo(die));
                Assert.That(options.NaturalTrip, Is.EqualTo(hair));
                Assert.That(options.NaturalDisarm, Is.EqualTo(hair));
                Assert.That(Features.HasLivingHair(hero), Is.EqualTo(hair));
            }

            void StartForm()
            {
                if (form == "BattleForm")
                {
                    var action = SEntMan.SpawnAttachedTo("CFAnimalForm", map.Local(0, 0));
                    var spell = SEntMan.GetComponent<CFBattleFormSpellComponent>(action);
                    forms.Apply(hero, spell, spell.Forms[0], 2);
                }
                else if (form == "Apparition")
                    apparitions.StartForm(hero, new CFFormAttackEffect { Die = 10, DamageType = "Piercing" });
            }

            AssertArmament(4, true);
            if (form != "None")
            {
                StartForm();
                Assert.That(options.NaturalTrip, Is.False, "The form's own attack has no hair.");
                Assert.That(Features.HasLivingHair(hero), Is.False);
                forms.End(hero);
                apparitions.EndForm(hero);
                AssertArmament(4, true);
                StartForm();
            }

            spawn.ApplyBuild(hero, Witch("ArmamentTeeth"));
            AssertArmament(8, false);
            forms.End(hero);
            apparitions.EndForm(hero);
            AssertArmament(8, false);

            spawn.ApplyBuild(hero, Witch("ArmamentHair"));
            AssertArmament(4, true);
            spawn.ApplyBuild(hero, HumanoidCharacterProfile.DefaultWithSpecies("Human")
                .WithCFBuild(new CFCharacterBuildData { Class = "Witch" }));
            Assert.That(options.NaturalTrip, Is.False);
            Assert.That(options.NaturalDisarm, Is.False);
            Assert.That(Features.HasLivingHair(hero), Is.False);
        });
    }
}
