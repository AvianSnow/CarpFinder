using Content.IntegrationTests.Tests.CF.Character;
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Character;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Items;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Overlays;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Classes;

/// <summary>The Barbarian's instincts and the feats that change what a Rage does.</summary>
[TestFixture]
[TestOf(typeof(CFActivitySystem))]
public sealed class CFBarbarianTest : GameTest
{
    private const int StartHp = 5000;

    private static readonly Box2i Footprint = new(-1, -1, 3, 2);

    private static readonly ProtoId<CFFeatPrototype> AcuteVision = "CFAcuteVision";
    private static readonly ProtoId<CFFeatPrototype> AdrenalineRush = "CFAdrenalineRush";
    private static readonly ProtoId<CFFeatPrototype> SupernaturalSenses = "CFSupernaturalSenses";
    private static readonly ProtoId<CFClassChoicePrototype> Fury = "InstinctFury";

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFBarbarianTestHero
  components:
  - type: CFCombatant
    level: 3
    armorClass: 1
    maxHp: 5000
    currentHp: 5000
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFActionPool
    maxActions: 30
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFBarbarianTestHero
  id: CFBarbarianTestFoe
  components:
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''

- type: entity
  parent: CFBarbarianTestFoe
  id: CFBarbarianTestFireproofFoe
  components:
  - type: CFResistances
    entries:
    - damageType: Fire
      amount: 999
";

    private CFDevMap _map = default!;

    private CFCharacterFeatureSystem Features => SEntMan.System<CFCharacterFeatureSystem>();

    private CFActivitySystem Activities => SEntMan.System<CFActivitySystem>();

    private EntityUid Spawn(string id = "CFBarbarianTestHero", int x = 0)
    {
        return SEntMan.SpawnAttachedTo(id, _map.Local(x, 0));
    }

    private CFCombatOptionsComponent Barbarian(string instinct, string pick, out EntityUid hero)
    {
        hero = SEntMan.SpawnAttachedTo("MobHuman", _map.Local(0, 0));
        var build = new CFCharacterBuildData { Class = "Barbarian" };
        build.ClassChoices.Add(instinct);
        if (pick != null)
            build.OptionPicks.Add(new CFOptionPick { Source = instinct, Slot = 0, Value = pick });

        SEntMan.System<CFCharacterSpawnSystem>().ApplyBuild(hero, HumanoidCharacterProfile.DefaultWithSpecies("Human").WithCFBuild(build));
        return SEntMan.GetComponent<CFCombatOptionsComponent>(hero);
    }

    /// <summary>The most one unarmed Strike took off a fresh foe, over several attempts.</summary>
    private int RageHit(EntityUid hero, string foeId)
    {
        var strikes = SEntMan.System<CFStrikeSystem>();
        var foe = Spawn(foeId, 1);
        var fist = strikes.UnarmedStats(hero) with { DamageDie = 1 };
        // Guarantee a hit even on a natural 1. Normalize the actual degree instead of fishing for a critical hit.
        var degree = CFDegree.Failure;
        strikes.PerformStrike(hero, foe, fist, hero, melee: true, attackPenalty: 100,
            resolved: (result, _) => degree = result);
        var damage = StartHp - SEntMan.GetComponent<CFCombatantComponent>(foe).CurrentHp;
        SEntMan.DeleteEntity(foe);
        Assert.That(degree.IsSuccess(), Is.True);
        var multiplier = degree == CFDegree.CriticalSuccess ? 2 : 1;
        Assert.That(damage % multiplier, Is.Zero);
        return damage / multiplier;
    }

    [Test]
    public async Task EachInstinctChangesTheRage()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        string ape = null, dragon = null, spirit = null;
        int dragonDamage = 0, caster = 0, oversized = 0;
        bool heals = false;
        await Server.WaitPost(() =>
        {
            ape = Barbarian("InstinctAnimal", "pick:AnimalApe", out _).RageAttackType;
            var diabolic = Barbarian("InstinctDragon", "pick:DragonDiabolic", out _);
            dragon = diabolic.RageDamageType;
            dragonDamage = diabolic.RageDamage;
            spirit = Barbarian("InstinctSpirit", null, out _).RageDamageType;
            var superstition = Barbarian("InstinctSuperstition", null, out _);
            caster = superstition.RageCasterDamage;
            heals = superstition.RageHeals;
            oversized = Barbarian("InstinctGiant", null, out _).RageOversizedDamage;
        });

        Assert.Multiple(() =>
        {
            Assert.That(ape, Is.EqualTo("Bludgeoning"));
            Assert.That(dragon, Is.EqualTo("Fire"));
            Assert.That(dragonDamage, Is.EqualTo(4));
            Assert.That(spirit, Is.EqualTo("Spirit"));
            Assert.That(caster, Is.EqualTo(4));
            Assert.That(heals, Is.True);
            Assert.That(oversized, Is.EqualTo(6));
        });
    }

    [Test]
    public async Task ADragonsRageDamageIsItsOwnType()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        int plain = 0, typed = 0, resisted = 0;
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn();
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(hero);
            options.Raging = true;
            options.RageDamage = 100;
            plain = RageHit(hero, "CFBarbarianTestFireproofFoe");

            options.RageDamageType = "Fire";
            typed = RageHit(hero, "CFBarbarianTestFoe");
            resisted = RageHit(hero, "CFBarbarianTestFireproofFoe");
        });

        Assert.Multiple(() =>
        {
            Assert.That(plain, Is.EqualTo(51), "Agile halves the Rage bonus before adding it to the fist.");
            Assert.That(typed, Is.EqualTo(51), "An unprotected target takes both the fist and the fire.");
            Assert.That(resisted, Is.EqualTo(1), "Fire resistance leaves only the fist.");
        });
    }

    [Test]
    public async Task SuperstitionHitsCastersHarderAndHealsOnRage()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        bool before = true, after = false;
        int healed = 0;
        await Server.WaitPost(() =>
        {
            var conditions = SEntMan.System<CFConditionSystem>();
            var foe = Spawn("CFBarbarianTestFoe", 1);
            before = conditions.CastRecently(foe);
            conditions.NoteCast(foe);
            after = conditions.CastRecently(foe);

            var hero = Spawn();
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(hero);
            options.CanRage = true;
            options.RageHeals = true;
            var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);
            combat.CurrentHp = 1000;
            Activities.SetRaging(hero, true);
            healed = combat.CurrentHp - 1000;
        });

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.False);
            Assert.That(after, Is.True);
            Assert.That(healed, Is.EqualTo(3), "Level 3 and Constitution +0");
        });
    }

    [Test]
    public async Task AGiantStartsWithAnOversizedWeaponThatMakesItClumsy()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        string name = null;
        int empty = -1, holding = -1;
        await Server.WaitPost(() =>
        {
            Barbarian("InstinctGiant", "pick:GiantGreatsword", out var hero);
            var conditions = SEntMan.System<CFConditionSystem>();
            empty = conditions.Clumsy(hero);
            var query = SEntMan.AllEntityQueryEnumerator<CFOversizedWeaponComponent, MetaDataComponent>();
            while (query.MoveNext(out var uid, out _, out var meta))
            {
                name = meta.EntityName;
                var transform = SEntMan.System<SharedTransformSystem>();
                transform.SetCoordinates(uid, SEntMan.GetComponent<TransformComponent>(hero).Coordinates);
                SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(hero, uid, checkActionBlocker: false);
            }

            holding = conditions.Clumsy(hero);
        });

        Assert.Multiple(() =>
        {
            Assert.That(name, Does.StartWith("oversized"));
            Assert.That(empty, Is.EqualTo(0));
            Assert.That(holding, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task RagingBringsDarkvisionAndMoreBulk()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        bool calm = true, raging = false, ended = true;
        int strengthCalm = 0, strengthRaging = 0;
        await Server.WaitPost(() =>
        {
            var hero = Spawn();
            var encumbrance = SEntMan.System<CFEncumbranceSystem>();
            SEntMan.GetComponent<CFCombatOptionsComponent>(hero).CanRage = true;
            Features.ApplyFeat(hero, Server.ProtoMan.Index(AcuteVision));
            Features.ApplyFeat(hero, Server.ProtoMan.Index(AdrenalineRush));
            calm = SEntMan.HasComponent<NightVisionComponent>(hero);
            strengthCalm = encumbrance.Strength(hero);

            Activities.SetRaging(hero, true);
            raging = SEntMan.HasComponent<NightVisionComponent>(hero);
            strengthRaging = encumbrance.Strength(hero);

            Activities.SetRaging(hero, false);
            ended = SEntMan.HasComponent<NightVisionComponent>(hero);
        });

        Assert.Multiple(() =>
        {
            Assert.That(calm, Is.False);
            Assert.That(raging, Is.True);
            Assert.That(ended, Is.False);
            Assert.That(strengthRaging - strengthCalm, Is.EqualTo(2));
        });
    }

    [TestCase(false, 5, 3)]
    [TestCase(true, 11, 9)]
    public async Task SupernaturalSensesEaseTheFlatCheckWhileRaging(bool hidden, int normalDc, int ragingDc)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn();
            var foe = Spawn("CFBarbarianTestFoe", 1);
            var conditions = SEntMan.System<CFConditionSystem>();
            Features.ApplyFeat(hero, Server.ProtoMan.Index(SupernaturalSenses));

            // Isolate the target's condition from ambient light on the test map.
            SEntMan.EnsureComponent<CFSensesComponent>(hero).Darkvision = true;
            if (hidden)
            {
                var stealth = SEntMan.EnsureComponent<CFStealthComponent>(foe);
                stealth.Active = true;
                stealth.Detection[hero] = CFDetection.Hidden;
            }
            else
            {
                var cond = SEntMan.EnsureComponent<CFConditionComponent>(foe);
                cond.Concealed = true;
                cond.FlatCheckDc = CFConditionSystem.ConcealedFlatCheck;
            }

            void CheckThreshold(int dc)
            {
                Assert.That(conditions.TargetingDc(hero, foe), Is.EqualTo(dc));
                Assert.That(conditions.PassFlatCheck(hero, foe, d20: dc - 1), Is.False);
                Assert.That(conditions.PassFlatCheck(hero, foe, d20: dc), Is.True);
            }

            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(hero);
            CheckThreshold(normalDc);
            options.Raging = true;
            CheckThreshold(ragingDc);
            options.Raging = false;
            CheckThreshold(normalDc);
        });
    }

    [Test]
    public async Task FuryOffersABonusFeatAndShakeItOffNeedsARage()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        List<string> offered = null;
        bool calm = true, raging = false;
        var frightened = 0;
        await Server.WaitPost(() =>
        {
            var build = new CFCharacterBuildData { Class = "Barbarian" };
            build.ClassChoices.Add("InstinctFury");
            offered = CFOptionChoices.Allowed(Server.ProtoMan, Server.ProtoMan.Index(Fury).Choices[0], build, "Human");

            var hero = Spawn();
            Features.GrantAction(hero, "CFActShakeItOff");
            var actions = SEntMan.System<SharedActionsSystem>();
            var action = actions.GetActions(hero)
                .First(a => SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == "CFActShakeItOff");
            var conditions = SEntMan.System<CFConditionSystem>();
            conditions.ApplyFrightened(hero, 2);

            var attempt = new ActionAttemptEvent(hero, null);
            SEntMan.EventBus.RaiseLocalEvent(action.Owner, ref attempt);
            calm = !attempt.Cancelled;

            SEntMan.GetComponent<CFCombatOptionsComponent>(hero).Raging = true;
            attempt = new ActionAttemptEvent(hero, null);
            SEntMan.EventBus.RaiseLocalEvent(action.Owner, ref attempt);
            raging = !attempt.Cancelled;
            if (raging)
                actions.PerformAction(hero, action);

            frightened = conditions.Frightened(hero);
        });

        Assert.Multiple(() =>
        {
            Assert.That(offered, Does.Contain("CFAcuteVision"));
            Assert.That(offered, Does.Not.Contain("CFScarsofSteel"), "A feat of another level");
            Assert.That(calm, Is.False, "The rage trait");
            Assert.That(raging, Is.True);
            Assert.That(frightened, Is.EqualTo(1));
        });
    }
}
