using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Character;
using Content.Shared.CF.Preferences;
using Content.Shared.CF.Spells;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Traits;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Combat;

/// <summary>Reactions from <c>CFGrantReaction</c>, using the real feats. The dice are passed in, so each result is exact.</summary>
[TestFixture]
[TestOf(typeof(CFReactionSystem))]
public sealed class CFReactionTest : GameTest
{
    private const int ArmorClass = 14;

    private static readonly Box2i Footprint = new(-1, -1, 3, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFReactionTestHero
  components:
  - type: CFCombatant
    level: 1
    armorClass: 12
    maxHp: 5000
    currentHp: 5000
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFReactionTestHero
  id: CFReactionTestFoe
  components:
  - type: CFCombatant
    printedAttack: 0
    printedDamage: 0
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''

- type: entity
  parent: CFReactionTestHero
  id: CFReactionTestMonster
  components:
  - type: CFCombatant
    diesAtZeroHp: true
";

    private CFDevMap _map = default!;

    private CFReactionSystem Reactions => SEntMan.System<CFReactionSystem>();

    private EntityUid Hero(params string[] feats)
    {
        var hero = SpawnHere("CFReactionTestHero");
        Learn(hero, feats);
        return hero;
    }

    private EntityUid SpawnHere(string id)
    {
        return SEntMan.SpawnAttachedTo(id, _map.Local(0, 0));
    }

    private void Learn(EntityUid mob, params string[] feats)
    {
        var features = SEntMan.System<CFCharacterFeatureSystem>();
        foreach (var id in feats)
        {
            features.Apply(mob, Server.ProtoMan.Index<CFFeatPrototype>(id).Grants, $"feat:{id}");
        }
    }

    private CFCombatOptionsComponent Options(EntityUid uid)
    {
        return SEntMan.GetComponent<CFCombatOptionsComponent>(uid);
    }

    /// <summary>Returns the result and the AC it was decided against.</summary>
    private (CFDegree Degree, int Ac) Attack(EntityUid target, EntityUid attacker, int total, bool ranged = false)
    {
        var ac = ArmorClass;
        var degree = CFDegrees.DegreeOfSuccess(10, total - 10, ac);
        return (Reactions.AnswerAttack(target, attacker, ranged, 10, total - 10, ref ac, degree), ac);
    }

    [Test]
    public async Task ASpellAttackCanBeDodgedButNotDeflected()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        CFDegree dodged = default, deflected = default;
        await Server.WaitPost(() =>
        {
            var effects = SEntMan.System<CFEffectSystem>();
            dodged = effects.AttackDegree(SpawnHere("CFReactionTestFoe"), Hero("CFNimbleDodge"), 10, 5, 15);
            deflected = effects.AttackDegree(SpawnHere("CFReactionTestFoe"), Hero("CFDeflectProjectile"), 10, 5, 15);
        });

        Assert.Multiple(() =>
        {
            Assert.That(dodged, Is.EqualTo(CFDegree.Failure), "A hit by 0 turns into a miss with +2 AC.");
            Assert.That(deflected, Is.EqualTo(CFDegree.Success), "A spell is not a projectile.");
        });
    }

    [Test]
    public async Task ADodgeFiresOnlyWhenItChangesTheResult()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        (CFDegree Degree, int Ac) tooStrong = default, turned = default, again = default;
        int spentAfterTooStrong = -1, spentAfterTurned = 0;
        await Server.WaitPost(() =>
        {
            var hero = Hero("CFNimbleDodge");
            var foe = SpawnHere("CFReactionTestFoe");

            tooStrong = Attack(hero, foe, 20);
            spentAfterTooStrong = Options(hero).ReactionSpent;

            turned = Attack(hero, foe, 15);
            spentAfterTurned = Options(hero).ReactionSpent;

            again = Attack(hero, foe, 15);
        });

        Assert.Multiple(() =>
        {
            Assert.That(tooStrong.Degree, Is.EqualTo(CFDegree.Success));
            Assert.That(tooStrong.Ac, Is.EqualTo(ArmorClass));
            Assert.That(spentAfterTooStrong, Is.Zero, "+2 would not have helped, so it is kept.");
            Assert.That(turned.Degree, Is.EqualTo(CFDegree.Failure));
            Assert.That(turned.Ac, Is.EqualTo(ArmorClass + 2));
            Assert.That(spentAfterTurned, Is.Not.Zero);
            Assert.That(again.Degree, Is.EqualTo(CFDegree.Success), "One reaction until the pool is next full.");
        });
    }

    private int Used(EntityUid uid, string feat)
    {
        return SEntMan.GetComponent<CFReactionsComponent>(uid).Known.First(known => known.Key == $"feat:{feat}").UsedToday;
    }

    [Test]
    public async Task AHigherLevelReactionComesFirstAndTheOrderCanBeChanged()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        List<string> before = default!, after = default!;
        var refused = true;
        await Server.WaitPost(() =>
        {
            var hero = Hero("CFNimbleDodge", "CFScarsofSteel");
            var order = SEntMan.GetComponent<CFReactionOrderComponent>(hero);
            before = order.Entries.Select(entry => entry.Key).ToList();

            refused = !Reactions.Reorder(hero, new List<string> { "feat:CFNimbleDodge", "feat:NoSuchFeat" });
            Reactions.Reorder(hero, new List<string> { "feat:CFNimbleDodge", "feat:CFScarsofSteel" });
            after = order.Entries.Select(entry => entry.Key).ToList();
        });

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.EqualTo(new[] { "feat:CFScarsofSteel", "feat:CFNimbleDodge" }), "Level 4 goes above level 1.");
            Assert.That(refused, Is.True, "Only the same reactions in a new order are taken.");
            Assert.That(after, Is.EqualTo(new[] { "feat:CFNimbleDodge", "feat:CFScarsofSteel" }));
        });
    }

    [Test]
    public async Task TheFirstReactionThatHelpsIsTheOneThatFires()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        int deflectByDefault = 0, dodgeWhenMoved = 0, deflectWhenMoved = 0;
        await Server.WaitPost(() =>
        {
            // Both would turn this shot into a miss, so only the order decides. Deflect Projectile is level 4, so it is first.
            var first = Hero("CFNimbleDodge", "CFDeflectProjectile");
            Attack(first, SpawnHere("CFReactionTestFoe"), ArmorClass, ranged: true);
            deflectByDefault = Used(first, "CFDeflectProjectile");

            var second = Hero("CFNimbleDodge", "CFDeflectProjectile");
            Reactions.Reorder(second, new List<string> { "feat:CFNimbleDodge", "feat:CFDeflectProjectile" });
            Attack(second, SpawnHere("CFReactionTestFoe"), ArmorClass, ranged: true);
            dodgeWhenMoved = Used(second, "CFNimbleDodge");
            deflectWhenMoved = Used(second, "CFDeflectProjectile");
        });

        Assert.Multiple(() =>
        {
            Assert.That(deflectByDefault, Is.EqualTo(1));
            Assert.That(dodgeWhenMoved, Is.EqualTo(1));
            Assert.That(deflectWhenMoved, Is.Zero, "One reaction, and the first in line had it.");
        });
    }

    [Test]
    public async Task CounterspellSpendsTheSameSpellToCounterIt()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        bool countered = false, again = true;
        var charges = -1;
        await Server.WaitPost(() =>
        {
            var wizard = Hero("CFCounterspellPreparedWizard");
            var book = CFCastingEntries.EnsureMain(SEntMan.EnsureComponent<CFSpellbookComponent>(wizard));
            book.Prepared = true;
            book.Slots = new List<int> { 5, 2 };
            book.Expended = new List<int> { 0, 0 };
            book.Repertoire.Add("Fear");
            book.PreparedSlots.Add(new CFPreparedSlot("Fear", 1));

            var foe = SpawnHere("CFReactionTestFoe");
            var fear = SEntMan.GetComponent<CFSpellComponent>(SEntMan.Spawn("CFFear", Robust.Shared.Map.MapCoordinates.Nullspace));
            countered = Reactions.TryCounterspell(foe, fear, d20: 20);
            charges = CFPreparedSpells.Charges(book, "Fear").Ready;

            Options(wizard).ReactionSpent = 0;
            again = Reactions.TryCounterspell(foe, fear, d20: 20);
        });

        Assert.Multiple(() =>
        {
            Assert.That(countered, Is.True);
            Assert.That(charges, Is.Zero, "The prepared Fear is spent.");
            Assert.That(again, Is.False, "With no Fear left prepared, it cannot counter another.");
        });
    }

    [Test]
    public async Task CounterThoughtSpendsASlotAgainstAMentalSpellOnly()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        bool mental = false, other = true, dry = true;
        int afterMental = -1, afterOther = -1;
        await Server.WaitPost(() =>
        {
            var psychic = Hero("CFCounterThought");
            var book = CFCastingEntries.EnsureMain(SEntMan.EnsureComponent<CFSpellbookComponent>(psychic));
            book.Slots = new List<int> { 5, 1 };
            book.Expended = new List<int> { 0, 0 };

            var foe = SpawnHere("CFReactionTestFoe");
            var barrage = SEntMan.GetComponent<CFSpellComponent>(SEntMan.Spawn("CFForceBarrage", Robust.Shared.Map.MapCoordinates.Nullspace));
            other = Reactions.TryCounterspell(foe, barrage, d20: 20);
            afterOther = book.Expended[1];

            var fear = SEntMan.GetComponent<CFSpellComponent>(SEntMan.Spawn("CFFear", Robust.Shared.Map.MapCoordinates.Nullspace));
            mental = Reactions.TryCounterspell(foe, fear, d20: 20);
            afterMental = book.Expended[1];

            Options(psychic).ReactionSpent = 0;
            dry = Reactions.TryCounterspell(foe, fear, d20: 20);
        });

        Assert.Multiple(() =>
        {
            Assert.That(other, Is.False, "Force Barrage is not a mental spell.");
            Assert.That(afterOther, Is.Zero);
            Assert.That(mental, Is.True);
            Assert.That(afterMental, Is.EqualTo(1), "It costs the slot the spell would have.");
            Assert.That(dry, Is.False, "No slot left to spend.");
        });
    }

    [Test]
    public async Task AllysShelterBorrowsABetterSave()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        CFDegree alone = CFDegree.Success, sheltered = CFDegree.Failure, again = CFDegree.Success;
        await Server.WaitPost(() =>
        {
            var kobold = Hero("CFAllysShelter");
            var total = 0;

            // A natural 10 with no modifier fails against DC 12. The ally's own Will modifier is above 2, which is enough.
            alone = Reactions.AnswerSave(kobold, CFDefenseType.Will, 10, 0, 12, ref total, CFDegree.Failure);

            Hero();
            sheltered = Reactions.AnswerSave(kobold, CFDefenseType.Will, 10, 0, 12, ref total, CFDegree.Failure);

            Options(kobold).ReactionSpent = 0;
            again = Reactions.AnswerSave(kobold, CFDefenseType.Will, 10, 0, 12, ref total, CFDegree.Failure);
        });

        Assert.Multiple(() =>
        {
            Assert.That(alone, Is.EqualTo(CFDegree.Failure), "No ally beside it.");
            Assert.That(sheltered.IsSuccess(), Is.True, "The ally's Will modifier is better, and enough to pass.");
            Assert.That(again, Is.EqualTo(CFDegree.Failure), "Once a day.");
        });
    }

    [Test]
    public async Task HuntersDefenseUsesNatureAgainstAnAnimalOnly()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        (CFDegree Degree, int Ac) person = default, animal = default, again = default;
        await Server.WaitPost(() =>
        {
            var tripkee = Hero("CFHuntersDefense");
            SEntMan.GetComponent<CFAbilityScoreComponent>(tripkee).AbilityModifiers[CFAbility.Wisdom] = 30;

            person = Attack(tripkee, SpawnHere("CFReactionTestFoe"), 15);

            var beast = SpawnHere("CFReactionTestFoe");
            SEntMan.EnsureComponent<CFTraitComponent>(beast).Traits.Add("Animal");
            animal = Attack(tripkee, beast, 15);

            Options(tripkee).ReactionSpent = 0;
            again = Attack(tripkee, beast, 15);
        });

        Assert.Multiple(() =>
        {
            Assert.That(person.Degree.IsSuccess(), Is.True, "Not an animal, so the hit stands.");
            Assert.That(animal.Degree.IsSuccess(), Is.False, "The attack met the Nature DC and missed.");
            Assert.That(animal.Ac, Is.GreaterThan(ArmorClass));
            Assert.That(again.Degree.IsSuccess(), Is.True, "Once an hour.");
        });
    }

    [Test]
    public async Task NobleBloomKeepsAnAllyUpAndWoundsBoth()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        bool saved = false, again = true;
        int hp = 0, allyWounded = 0, ownWounded = 0;
        await Server.WaitPost(() =>
        {
            var leshy = Hero("CFNobleBloom");
            var ally = Hero();
            var combat = SEntMan.GetComponent<CFCombatantComponent>(ally);
            combat.CurrentHp = 0;
            saved = Reactions.TrySurviveDrop(ally, combat);
            hp = combat.CurrentHp;
            allyWounded = combat.Wounded;
            ownWounded = SEntMan.GetComponent<CFCombatantComponent>(leshy).Wounded;

            Options(leshy).ReactionSpent = 0;
            combat.CurrentHp = 0;
            again = Reactions.TrySurviveDrop(ally, combat);
        });

        Assert.Multiple(() =>
        {
            Assert.That(saved, Is.True);
            Assert.That(hp, Is.EqualTo(1));
            Assert.That(allyWounded, Is.EqualTo(1));
            Assert.That(ownWounded, Is.EqualTo(1));
            Assert.That(again, Is.False, "Once a day.");
        });
    }

    [Test]
    public async Task ShedTailSlipsAGrabAndVomitStomachEasesSickness()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        bool firstGrab = true, secondGrab = false, offGuard = false;
        int sickened = -1, sickenedAgain = -1;
        await Server.WaitPost(() =>
        {
            var conditions = SEntMan.System<CFConditionSystem>();
            var foe = SpawnHere("CFReactionTestFoe");

            var lizard = Hero("CFShedTail");
            conditions.ApplyGrabbed(lizard, foe);
            firstGrab = SEntMan.TryGetComponent(lizard, out CFConditionComponent cond) && cond.Grabbed;
            Options(lizard).ReactionSpent = 0;
            conditions.ApplyGrabbed(lizard, foe);
            secondGrab = SEntMan.GetComponent<CFConditionComponent>(lizard).Grabbed;

            var tripkee = Hero("CFVomitStomach");
            conditions.ApplyCondition(tripkee, CFConditionKind.Sickened, 3, 60f, foe, 0);
            sickened = SEntMan.GetComponent<CFConditionComponent>(tripkee).SickenedValue;
            offGuard = conditions.IsOffGuardTo(tripkee, foe);

            var other = Hero("CFVomitStomach");
            conditions.ApplyCondition(other, CFConditionKind.Sickened, 2, 60f, foe, 0);
            sickenedAgain = SEntMan.TryGetComponent(other, out CFConditionComponent none) ? none.SickenedValue : 0;
        });

        Assert.Multiple(() =>
        {
            Assert.That(firstGrab, Is.False, "The tail comes off and the grab does not hold.");
            Assert.That(secondGrab, Is.True, "Once a day.");
            Assert.That(sickened, Is.EqualTo(1), "Sickened 3 less 2.");
            Assert.That(offGuard, Is.True);
            Assert.That(sickenedAgain, Is.Zero, "Sickened 2 is gone altogether.");
        });
    }

    [Test]
    public async Task StrixVengeanceMarksWhoeverCriticallyHitsAStrix()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        int ownDie = 0, forAlly = 0, forStranger = -1;
        var waits = false;
        await Server.WaitPost(() =>
        {
            var foe = SpawnHere("CFReactionTestFoe");

            var strix = Hero("CFStrixVengeance");
            Reactions.AnswerCriticalHit(strix, foe, 20, "Slashing");
            ownDie = Options(strix).MarkedTarget == foe ? Options(strix).MarkedDamageDie : 0;
            Options(strix).ReactionSpent = 0;
            Options(strix).MarkedTarget = null;
            Reactions.AnswerCriticalHit(strix, foe, 20, "Slashing");
            waits = Options(strix).MarkedTarget == null;

            var watcher = Hero("CFStrixVengeance");
            var stranger = Hero();
            Reactions.AnswerCriticalHit(stranger, foe, 20, "Slashing");
            forStranger = Options(watcher).MarkedTarget == foe ? 1 : 0;

            var kin = Hero();
            SEntMan.EnsureComponent<CFTraitComponent>(kin).Traits.Add("Strix");
            Reactions.AnswerCriticalHit(kin, foe, 20, "Slashing");
            forAlly = Options(watcher).MarkedTarget == foe ? Options(watcher).MarkedDamageDie : 0;
        });

        Assert.Multiple(() =>
        {
            Assert.That(ownDie, Is.EqualTo(6), "1d6 more against whoever critically hit it.");
            Assert.That(waits, Is.True, "Once per 10 minutes.");
            Assert.That(forStranger, Is.Zero, "Only for another strix.");
            Assert.That(forAlly, Is.EqualTo(6));
        });
    }

    [Test]
    public async Task ScarsOfSteelTakesThePhysicalPartOfACriticalHit()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        int fire = 0, slash = 0;
        await Server.WaitPost(() =>
        {
            var hero = Hero("CFScarsofSteel");
            SEntMan.GetComponent<CFAbilityScoreComponent>(hero).AbilityModifiers[CFAbility.Constitution] = 3;
            var foe = SpawnHere("CFReactionTestFoe");

            fire = Reactions.AnswerCriticalHit(hero, foe, 20, "Fire");
            slash = Reactions.AnswerCriticalHit(hero, foe, 20, "Slashing");
        });

        Assert.Multiple(() =>
        {
            Assert.That(fire, Is.EqualTo(20), "Only physical damage.");
            Assert.That(slash, Is.EqualTo(17), "Constitution 3 plus half of level 1.");
        });
    }

    [Test]
    public async Task GuardiansDeflectionTurnsAHitOnAnAllyIntoAMiss()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        (CFDegree Degree, int Ac) result = default;
        var used = 0;
        await Server.WaitPost(() =>
        {
            var guardian = Hero("CFGuardiansDeflectionSwashbuckler");
            var ally = Hero();
            result = Attack(ally, SpawnHere("CFReactionTestFoe"), ArmorClass);
            used = Used(guardian, "CFGuardiansDeflectionSwashbuckler");
        });

        Assert.Multiple(() =>
        {
            Assert.That(result.Degree, Is.EqualTo(CFDegree.Failure));
            Assert.That(result.Ac, Is.EqualTo(ArmorClass + 2));
            Assert.That(used, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task ACriticalThatBecomesAHitStillCounts()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        (CFDegree Degree, int Ac) result = default;
        await Server.WaitPost(() => result = Attack(Hero("CFNimbleDodge"), SpawnHere("CFReactionTestFoe"), 24));

        Assert.That(result.Degree, Is.EqualTo(CFDegree.Success));
    }

    [Test]
    public async Task ItPicksTheReactionThatHelps()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        (CFDegree Degree, int Ac) shot = default, swing = default;
        await Server.WaitPost(() =>
        {
            shot = Attack(Hero("CFNimbleDodge", "CFDeflectProjectile"), SpawnHere("CFReactionTestFoe"), 17, ranged: true);
            swing = Attack(Hero("CFNimbleDodge", "CFDeflectProjectile"), SpawnHere("CFReactionTestFoe"), 17);
        });

        Assert.Multiple(() =>
        {
            Assert.That(shot.Degree, Is.EqualTo(CFDegree.Failure), "Only Deflect Projectile's +4 is enough.");
            Assert.That(shot.Ac, Is.EqualTo(ArmorClass + 4));
            Assert.That(swing.Degree, Is.EqualTo(CFDegree.Success), "Deflect Projectile is for ranged attacks.");
            Assert.That(swing.Ac, Is.EqualTo(ArmorClass));
        });
    }

    [Test]
    public async Task CircumstanceBonusesDoNotStack()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        (CFDegree Degree, int Ac) equal = default, smaller = default;
        await Server.WaitPost(() =>
        {
            var covered = Hero("CFNimbleDodge");
            SEntMan.System<CFBonusSystem>().AddBonus(covered, CFBonusStat.ArmorClass, CFBonusType.Circumstance, 2, 60f);
            equal = Attack(covered, SpawnHere("CFReactionTestFoe"), 15);

            var slight = Hero("CFNimbleDodge");
            SEntMan.System<CFBonusSystem>().AddBonus(slight, CFBonusStat.ArmorClass, CFBonusType.Circumstance, 1, 60f);
            smaller = Attack(slight, SpawnHere("CFReactionTestFoe"), 14);
        });

        Assert.Multiple(() =>
        {
            Assert.That(equal.Ac, Is.EqualTo(ArmorClass), "A +2 already there leaves nothing to add.");
            Assert.That(smaller.Ac, Is.EqualTo(ArmorClass + 1), "Only the part above a +1 counts.");
            Assert.That(smaller.Degree, Is.EqualTo(CFDegree.Failure));
        });
    }

    [Test]
    public async Task DeflectProjectileNeedsAFreeHand()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        (CFDegree Degree, int Ac) result = default;
        await Server.WaitPost(() =>
        {
            var hero = Hero("CFDeflectProjectile");
            var hands = SEntMan.System<SharedHandsSystem>();
            hands.TryPickupAnyHand(hero, SpawnHere("CFDagger"));
            hands.TryPickupAnyHand(hero, SpawnHere("CFDagger"));
            result = Attack(hero, SpawnHere("CFReactionTestFoe"), 15, ranged: true);
        });

        Assert.That(result.Degree, Is.EqualTo(CFDegree.Success));
    }

    [Test]
    public async Task FlashyDodgeGivesPanacheOnlyOnAMiss()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        bool afterMiss = false, afterGraze = true;
        await Server.WaitPost(() =>
        {
            var hero = Hero("CFFlashyDodge");
            Attack(hero, SpawnHere("CFReactionTestFoe"), 15);
            afterMiss = Options(hero).Panache;

            var grazed = Hero("CFFlashyDodge");
            Attack(grazed, SpawnHere("CFReactionTestFoe"), 24);
            afterGraze = Options(grazed).Panache;
        });

        Assert.Multiple(() =>
        {
            Assert.That(afterMiss, Is.True);
            Assert.That(afterGraze, Is.False, "The dodge turned a critical into a hit, and the attack still landed.");
        });
    }

    [Test]
    public async Task CharmedLifeImprovesASaveAndKeepsItsReactionOtherwise()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        CFDegree helped = default, hopeless = default, perception = default;
        int total = 14, keptSpent = -1;
        var panache = false;
        await Server.WaitPost(() =>
        {
            var hero = Hero("CFCharmedLife");
            helped = Reactions.AnswerSave(hero, CFDefenseType.Will, 10, 4, 15, ref total, CFDegree.Failure);
            panache = Options(hero).Panache;

            var other = Hero("CFCharmedLife");
            var ignored = 11;
            hopeless = Reactions.AnswerSave(other, CFDefenseType.Will, 10, 1, 15, ref ignored, CFDegree.Failure);
            perception = Reactions.AnswerSave(other, CFDefenseType.Perception, 10, 4, 15, ref ignored, CFDegree.Failure);
            keptSpent = Options(other).ReactionSpent;
        });

        Assert.Multiple(() =>
        {
            Assert.That(helped, Is.EqualTo(CFDegree.Success));
            Assert.That(total, Is.EqualTo(16));
            Assert.That(panache, Is.True);
            Assert.That(hopeless, Is.EqualTo(CFDegree.Failure));
            Assert.That(perception, Is.EqualTo(CFDegree.Failure), "Perception is not a saving throw.");
            Assert.That(keptSpent, Is.Zero);
        });
    }

    [Test]
    public async Task OrcFerocityWorksOncePerLongRest()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        int hpFirst = 0, woundedFirst = 0, dyingFirst = -1, dyingSecond = 0, hpRested = 0;
        var alive = false;
        await Server.WaitPost(() =>
        {
            var hero = Hero("CFOrcFerocity");
            var foe = SpawnHere("CFReactionTestFoe");
            var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);
            var effects = SEntMan.System<CFEffectSystem>();

            effects.DealDamage(foe, hero, 10000, "Slashing", false);
            hpFirst = combat.CurrentHp;
            woundedFirst = combat.Wounded;
            dyingFirst = combat.Dying;
            alive = SEntMan.System<MobStateSystem>().IsAlive(hero);

            Options(hero).ReactionSpent = 0;
            effects.DealDamage(foe, hero, 10000, "Slashing", false);
            dyingSecond = combat.Dying;

            var rester = Hero("CFOrcFerocity");
            var rested = SEntMan.GetComponent<CFCombatantComponent>(rester);
            effects.DealDamage(foe, rester, 10000, "Slashing", false);
            SEntMan.System<CFLongRestSystem>().LongRest(rester);
            Options(rester).ReactionSpent = 0;
            effects.DealDamage(foe, rester, 10000, "Slashing", false);
            hpRested = rested.CurrentHp;
        });

        Assert.Multiple(() =>
        {
            Assert.That(hpFirst, Is.EqualTo(1));
            Assert.That(woundedFirst, Is.EqualTo(1));
            Assert.That(dyingFirst, Is.Zero);
            Assert.That(alive, Is.True);
            Assert.That(dyingSecond, Is.GreaterThan(0), "It has been used today.");
            Assert.That(hpRested, Is.EqualTo(1), "A long rest gives it back.");
        });
    }

    [Test]
    public async Task OrcFerocityCannotSaveWhatDiesOutright()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var dead = false;
        await Server.WaitPost(() =>
        {
            var monster = SpawnHere("CFReactionTestMonster");
            Learn(monster, "CFOrcFerocity");
            SEntMan.System<CFEffectSystem>().DealDamage(SpawnHere("CFReactionTestFoe"), monster, 10000, "Slashing", false);
            dead = SEntMan.System<MobStateSystem>().IsDead(monster);
        });

        Assert.That(dead, Is.True);
    }

    [Test]
    public async Task WoundedRageNeedsToBeAbleToRage()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        bool raging = false, plain = true;
        var plainSpent = -1;
        await Server.WaitPost(() =>
        {
            var effects = SEntMan.System<CFEffectSystem>();
            var foe = SpawnHere("CFReactionTestFoe");

            var barbarian = Hero("CFWoundedRage");
            Options(barbarian).CanRage = true;
            effects.DealDamage(foe, barbarian, 5, "Slashing", false);
            raging = Options(barbarian).Raging;

            var other = Hero("CFWoundedRage");
            effects.DealDamage(foe, other, 5, "Slashing", false);
            plain = Options(other).Raging;
            plainSpent = Options(other).ReactionSpent;
        });

        Assert.Multiple(() =>
        {
            Assert.That(raging, Is.True);
            Assert.That(plain, Is.False);
            Assert.That(plainSpent, Is.Zero);
        });
    }

    /// <summary>
    /// A real Strike reaches the reaction. Attack +0 against AC 12: a 12 or 13 on the die is the only roll a +2 can turn, so
    /// it is bound to come up within this many swings.
    /// </summary>
    [Test]
    public async Task ARealStrikeCanBeDodged()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var spent = 0;
        await Server.WaitPost(() =>
        {
            var hero = Hero("CFNimbleDodge");
            var foe = SpawnHere("CFReactionTestFoe");
            var strikes = SEntMan.System<CFStrikeSystem>();
            var stats = strikes.UnarmedStats(foe);
            for (var i = 0; i < 400 && spent == 0; i++)
            {
                strikes.PerformStrike(foe, hero, stats, foe, melee: true, countMap: false);
                spent = Options(hero).ReactionSpent;
            }
        });

        Assert.That(spent, Is.Not.Zero);
    }
}
