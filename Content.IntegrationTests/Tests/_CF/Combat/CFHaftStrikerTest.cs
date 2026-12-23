using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Combat;

[TestFixture]
[TestOf(typeof(CFStanceSystem))]
public sealed class CFHaftStrikerTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFHaftTestHero
  components:
  - type: CFCombatant
    level: 4
    armorClass: 1
    maxHp: 3000
    currentHp: 3000
  - type: CFAbilityScore
    abilityModifiers:
      Strength: 50
      Dexterity: 50
  - type: CFCombatOptions
  - type: CFActionPool
    maxActions: 12
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFHaftTestHero
  id: CFHaftTestFoe
  components:
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''

- type: entity
  parent: CFLongspear
  id: CFHaftTestHammer
  components:
  - type: CFWeapon
    group: Hammer
    hands: Two
    damageType: Bludgeoning
";

    private SharedActionsSystem Actions => SEntMan.System<SharedActionsSystem>();

    private Entity<ActionComponent> Action(EntityUid hero, string id) =>
        Actions.GetActions(hero).Single(a => SEntMan.GetComponent<MetaDataComponent>(a.Owner).EntityPrototype?.ID == id);

    private bool CanUse(EntityUid hero, EntityUid action, EntityUid? target = null)
    {
        var attempt = new ActionAttemptEvent(hero, target);
        SEntMan.EventBus.RaiseLocalEvent(action, ref attempt);
        return !attempt.Cancelled;
    }

    [TestCase("Fighter", "CFLongspear")]
    [TestCase("Ranger", "CFHalberd")]
    [TestCase("Rogue", "CFHaftTestHammer")]
    public async Task HaftIsASecondWeaponOnlyWhileWielding(string role, string prototype)
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 4, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("CFHaftTestHero", map.Local(0, 0));
            var foe = SEntMan.SpawnAttachedTo("CFHaftTestFoe", map.Local(1, 0));
            var far = SEntMan.SpawnAttachedTo("CFHaftTestFoe", map.Local(2, 0));
            var features = SEntMan.System<CFCharacterFeatureSystem>();
            var feat = Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>("CFHaftStrikerStance" + role));
            features.ApplyFeat(hero, feat);
            var stance = Action(hero, "CFActHaftStrikerStance");
            var weapon = SEntMan.SpawnAttachedTo(prototype, map.Local(0, 0));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(hero, weapon, animate: false));
            Assert.That(CanUse(hero, stance.Owner), Is.False);
            var wield = SEntMan.GetComponent<WieldableComponent>(weapon);
            var grips = SEntMan.System<SharedWieldableSystem>();
            Assert.That(grips.TryWield((weapon, wield), hero));
            Assert.That(CanUse(hero, stance.Owner));

            features.GrantAction(hero, "CFActTwinParry");
            features.GrantAction(hero, "CFActRaiseHaft");
            features.GrantAction(hero, "CFActBrutishShove");
            var parry = Action(hero, "CFActTwinParry");
            var raise = Action(hero, "CFActRaiseHaft");
            Assert.That(CanUse(hero, parry.Owner), Is.False);
            Assert.That(CanUse(hero, raise.Owner));
            var pool = SEntMan.GetComponent<CFActionPoolComponent>(hero);
            var before = pool.Stamina;
            Actions.PerformAction(hero, stance, new CFActivityInstantEvent());
            Assert.That(pool.Stamina, Is.EqualTo(before - pool.StaminaPerAction));
            Assert.That(CanUse(hero, parry.Owner));
            Assert.That(CanUse(hero, raise.Owner), Is.False);

            var strike = Action(hero, "CFActHaftStrike");
            var strikes = SEntMan.System<CFStrikeSystem>();
            var runes = SEntMan.EnsureComponent<CFWeaponRunesComponent>(weapon);
            runes.Potency = 2;
            runes.Striking = 1;
            runes.Property.Add("Flaming");
            Assert.That(strikes.TryOffHandWeapon(hero, weapon, out var haft, out var off));
            Assert.That(off, Is.EqualTo(strike.Owner));
            Assert.That(haft.Item, Is.EqualTo(off));
            Assert.That(haft.Agile && haft.Finesse);
            Assert.That(haft.Traits.Reach, Is.Zero);
            Assert.That(haft.Proficiency, Is.EqualTo("SimpleWeapons"));
            Assert.That(haft.DamageType, Is.EqualTo("Bludgeoning"));
            Assert.That((haft.DamageDice, haft.DamageDie, haft.Potency, haft.Striking), Is.EqualTo((2, 4, 2, 1)));
            Assert.That(SEntMan.System<CFWeaponSystem>().PropertyRunes(off), Is.Empty);
            Assert.That(SEntMan.System<CFCriticalSpecializationSystem>().GroupOf(haft), Is.EqualTo(CFWeaponGroup.Club));
            var fighter = SEntMan.GetComponent<CFCombatantComponent>(hero);
            fighter.ProficiencyRanks["Club"] = CFProficiencyRank.Master;
            Assert.That(SEntMan.System<CFWeaponSystem>().Rank(fighter, haft), Is.EqualTo(CFProficiencyRank.Master));
            Assert.That(CanUse(hero, off, far), Is.False);
            Assert.That(CanUse(hero, off, foe));
            Actions.PerformAction(hero, strike, new CFActivityTargetEvent { Target = foe });
            Assert.That(pool.MapAttacks, Is.EqualTo(1));
            Assert.That(CanUse(hero, Action(hero, "CFActBrutishShove").Owner, foe), Is.False);
            var stats = SEntMan.GetComponent<CFCombatantComponent>(foe);
            Assert.That(stats.CurrentHp, Is.LessThan(3000));
            var hp = stats.CurrentHp;
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(hero);
            if (role == "Ranger")
            {
                features.GrantAction(hero, "CFActTwinTakedown");
                var takedown = Action(hero, "CFActTwinTakedown");
                options.Prey = far;
                Assert.That(CanUse(hero, takedown.Owner, far), Is.False);
                options.Prey = foe;
                Assert.That(CanUse(hero, takedown.Owner, foe));
                Actions.PerformAction(hero, takedown, new CFActivityTargetEvent { Target = foe });
            }
            else
            {
                options.DoubleSlice = role == "Fighter";
                options.TwinFeint = role == "Rogue";
                Assert.That(strikes.TryFeatStrike(hero, far), Is.False);
                Assert.That(strikes.TryFeatStrike(hero, foe));
            }

            Assert.That(stats.CurrentHp, Is.LessThan(hp));
            Assert.That(pool.MapAttacks, Is.EqualTo(3));
            Assert.That(grips.TryUnwield((weapon, wield), hero, force: true));
            Assert.That(SEntMan.System<CFStanceSystem>().Current(hero), Is.Null);
            Assert.That(Actions.GetActions(hero).Any(a => a.Owner == off), Is.False);
            Assert.That(strikes.TryOffHandWeapon(hero, weapon, out _, out _), Is.False);
            Assert.That(CanUse(hero, parry.Owner), Is.False);
        });
    }

    [TestCase("CFWarhammer", false)]
    [TestCase("CFGreatsword", true)]
    public async Task WrongGripOrWeaponGroupCannotEnter(string prototype, bool wield)
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 3, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("CFHaftTestHero", map.Local(0, 0));
            var item = SEntMan.SpawnAttachedTo(prototype, map.Local(0, 0));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(hero, item, animate: false));
            if (wield)
                Assert.That(SEntMan.System<SharedWieldableSystem>().TryWield((item, SEntMan.GetComponent<WieldableComponent>(item)), hero));
            SEntMan.System<CFCharacterFeatureSystem>().GrantAction(hero, "CFActHaftStrikerStance");
            Assert.That(CanUse(hero, Action(hero, "CFActHaftStrikerStance").Owner), Is.False);
        });
    }
}
