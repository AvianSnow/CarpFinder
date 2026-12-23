using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.CF.Actions;
using Content.Server.CF.GOAP.Sensors;
using Content.Shared.CF.Terrain;
using Content.Shared.CF.Combat;
using Content.Shared.Movement.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Creatures;

/// <summary>
/// A monster's ranged attack as an action, and one that deals no damage: a web that sticks what it hits until it
/// Escapes. On a test web with fixed numbers, because the real spider gets rebalanced.
/// </summary>
[TestFixture]
[TestOf(typeof(CFMonsterShotSystem))]
public sealed class CFMonsterShotTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 7, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    // An attack of +60 against AC 10 always hits. The test web's Escape DC is out of reach, because a creature with no
    // player tries to Escape by itself at once, and the test lowers it when it wants the prey out.
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: CFActMonsterShotBase
  id: CFMonsterShotTestWeb
  components:
  - type: CFTargeting
    rangeFeet: 30
  - type: CFProjectileDelivery
    boltPrototype: CFWebBolt
    speed: 30
  - type: CFCheck
    fixedDc: 70
  - type: CFDegreeEffects
    landed:
    - !type:CFStickEffect
      holder: CFWebTrap
      escapeDc: 70

# A tongue: 15 feet, at once, no damage, and a leash nobody gets off by themselves.
- type: entity
  parent: CFActMonsterShotBase
  id: CFMonsterShotTestTongue
  components:
  - type: CFMonsterShot
    tongue: true
  - type: CFTargeting
    delivery: Creature
    rangeFeet: 15
  - type: CFCheck
    fixedDc: 70
  - type: CFDegreeEffects
    landed:
    - !type:CFTetherEffect
      reachFeet: 15
      escapeDc: 70

- type: entity
  parent: MobHuman
  id: CFMonsterShotTestFrog
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 200
    currentHp: 200
    thinkingTimer: 0
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''
  - type: ActionGrant
    actions:
    - CFMonsterShotTestTongue

- type: entity
  parent: MobHuman
  id: CFMonsterShotTestSpinner
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 200
    currentHp: 200
    thinkingTimer: 0
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''
  - type: ActionGrant
    actions:
    - CFMonsterShotTestWeb

- type: entity
  parent: MobHuman
  id: CFMonsterShotTestPrey
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 200
    currentHp: 200
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers
";

    private CFDevMap _map = default!;

    private CFMonsterShotSystem Shots => SEntMan.System<CFMonsterShotSystem>();
    private CFConditionSystem Conditions => SEntMan.System<CFConditionSystem>();

    [Test]
    public async Task AWebSticksWhatItHitsUntilItEscapes()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        var spinner = default(EntityUid);
        var prey = default(EntityUid);
        await Server.WaitAssertion(() =>
        {
            spinner = SEntMan.SpawnAttachedTo("CFMonsterShotTestSpinner", _map.Local(0, 0));
            prey = SEntMan.SpawnAttachedTo("CFMonsterShotTestPrey", _map.Local(4, 0));
        });

        // The action is granted as the creature appears.
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Shots.TryGetReady(spinner, out var shot), "The monster has its ranged attack.");
            Assert.That(Shots.Worthwhile(spinner, shot, prey));
            Assert.That(Shots.TryShoot(spinner, shot, prey));
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(spinner).Stamina, Is.EqualTo(2f), "The web is 1 action.");
        });

        // The web flies, then lands.
        await Pair.RunTicksSync(60);
        var web = default(EntityUid);
        await Server.WaitAssertion(() =>
        {
            var cond = SEntMan.GetComponent<CFConditionComponent>(prey);
            Assert.That(cond.Grabbed, "The prey is stuck.");
            Assert.That(cond.Grabber, Is.Not.Null);
            web = cond.Grabber!.Value;
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<CFStickyHoldComponent>(web), "A web holds it, not the spider.");
                Assert.That(SEntMan.GetComponent<MovementSpeedModifierComponent>(prey).CurrentWalkSpeed, Is.Zero);
                Assert.That(Conditions.IsOffGuardTo(prey, spinner), Is.False, "Stuck is immobilized, not off-guard.");
                Assert.That(SEntMan.GetComponent<CFCombatantComponent>(prey).CurrentHp, Is.EqualTo(200), "The web deals no damage.");
                Assert.That(Shots.TryGetReady(spinner, out var again) && Shots.Worthwhile(spinner, again, prey), Is.False,
                    "The AI does not web what is already stuck.");
            });

            // Against the web's own DC, not anyone's Athletics: this low, even a natural 1 gets out.
            SEntMan.GetComponent<CFStickyHoldComponent>(web).EscapeDc = -20;
            Assert.That(SEntMan.System<CFManeuverSystem>().TryEscape((prey, cond), free: true), "It Escapes against the web's DC.");
            Assert.That(cond.Grabbed, Is.False);
            Assert.That(SEntMan.GetComponent<MovementSpeedModifierComponent>(prey).CurrentWalkSpeed, Is.GreaterThan(0f));
        });

        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() => Assert.That(SEntMan.Deleted(web), "The torn web is gone."));
    }

    [Test]
    public async Task TheAiKeepsItsWebForPreyOutOfReach()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        var spinner = default(EntityUid);
        var near = default(EntityUid);
        var far = default(EntityUid);
        await Server.WaitAssertion(() =>
        {
            spinner = SEntMan.SpawnAttachedTo("CFMonsterShotTestSpinner", _map.Local(0, 0));
            near = SEntMan.SpawnAttachedTo("CFMonsterShotTestPrey", _map.Local(1, 0));
            far = SEntMan.SpawnAttachedTo("CFMonsterShotTestPrey", _map.Local(7, 1));
        });

        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Shots.TryGetReady(spinner, out var shot));
            Assert.That(Shots.Worthwhile(spinner, shot, near), Is.False, "Within reach its fangs are better.");
            Assert.That(Shots.Worthwhile(spinner, shot, far), Is.False, "Thirty-five feet is past the web's 30.");
        });
    }

    [Test]
    public async Task ATongueHoldsOnALeashWithoutPinning()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        var frog = default(EntityUid);
        var prey = default(EntityUid);
        await Server.WaitAssertion(() =>
        {
            frog = SEntMan.SpawnAttachedTo("CFMonsterShotTestFrog", _map.Local(0, 0));
            prey = SEntMan.SpawnAttachedTo("CFMonsterShotTestPrey", _map.Local(2, 0));
        });

        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Shots.TryGetReady(frog, out var tongue));
            Assert.That(Shots.Worthwhile(frog, tongue, prey), "Ten feet away is out of its jaws' reach and inside the tongue's.");
            Assert.That(Shots.TryShoot(frog, tongue, prey));

            var cond = SEntMan.GetComponent<CFConditionComponent>(prey);
            Assert.Multiple(() =>
            {
                Assert.That(cond.Grabbed && cond.Grabber == frog, "The frog has it.");
                Assert.That(SEntMan.HasComponent<CFTetheredComponent>(prey));
                Assert.That(Conditions.IsOffGuardTo(prey, frog), "Grabbed is off-guard.");
                Assert.That(SEntMan.GetComponent<MovementSpeedModifierComponent>(prey).CurrentWalkSpeed, Is.GreaterThan(0f), "But it can still move.");
                Assert.That(SEntMan.GetComponent<CFCombatantComponent>(prey).CurrentHp, Is.EqualTo(200), "The tongue deals no damage.");
            });

            // Dragged six tiles off, twice the leash.
            SEntMan.System<SharedTransformSystem>().SetCoordinates(prey, _map.Local(6, 0));
        });

        await Pair.RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            var xform = SEntMan.System<SharedTransformSystem>();
            var apart = (xform.GetWorldPosition(prey) - xform.GetWorldPosition(frog)).Length();
            Assert.That(apart, Is.LessThanOrEqualTo(3.05f), "The leash is 15 feet: three tiles.");

            Conditions.ReleaseGrab(prey);
            Assert.That(SEntMan.HasComponent<CFTetheredComponent>(prey), Is.False, "Free of the grab is free of the leash.");
        });
    }

    [Test]
    public async Task CuttingTargetsTheHoldAndConsumesAStrike()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var frog = SEntMan.SpawnAttachedTo("CFMonsterShotTestFrog", _map.Local(0, 0));
            var prey = SEntMan.SpawnAttachedTo("CFMonsterShotTestPrey", _map.Local(2, 0));
            var cutter = SEntMan.SpawnAttachedTo("CFMonsterShotTestSpinner", _map.Local(3, 0));
            var far = SEntMan.SpawnAttachedTo("CFMonsterShotTestSpinner", _map.Local(6, 0));
            foreach (var actor in new[] { cutter, far })
            {
                var combat = SEntMan.GetComponent<CFCombatantComponent>(actor);
                combat.PrintedAttack = 60;
                combat.PrintedDamage = 10;
                var options = SEntMan.GetComponent<CFCombatOptionsComponent>(actor);
                options.NaturalDice = 1;
                options.NaturalDie = 4;
                options.NaturalType = "Slashing";
            }

            var pool = SEntMan.GetComponent<CFActionPoolComponent>(cutter);
            Shots.Stick(prey, "CFWebTrap", 70);
            var held = SEntMan.GetComponent<CFConditionComponent>(prey);
            var web = held.Grabber!.Value;
            Assert.That(Shots.TryCut(far, prey, web), Is.False);
            Assert.That(Shots.TryCut(prey, prey, web), Is.False, "Fists cannot cut a web.");
            Assert.That(Shots.TryCut(cutter, prey, web));
            Assert.That(held.Grabbed, Is.False);
            Assert.That(pool.Stamina, Is.EqualTo(2));
            Assert.That(pool.MapAttacks, Is.EqualTo(1));
            Assert.That(Shots.TryGetReady(frog, out _));

            Shots.Tether(prey, frog, 15, 70);
            Assert.That(Shots.TryCut(cutter, prey, web), Is.False, "An old verb cannot sever a new hold.");
            Assert.That(Shots.TryCut(cutter, prey, frog));
            Assert.That(held.Grabbed, Is.False);
            Assert.That(SEntMan.HasComponent<CFTetheredComponent>(prey), Is.False);
            Assert.That(pool.Stamina, Is.EqualTo(1));
            Assert.That(pool.MapAttacks, Is.EqualTo(2));
            Assert.That(Shots.TryGetReady(frog, out _), Is.False, "A severed tongue has to regrow.");
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(prey).CurrentHp, Is.EqualTo(200));
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(frog).CurrentHp, Is.EqualTo(200));
        });
    }

    [Test]
    public async Task TentacleCanStrikeBeyondBodyThreat()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var fungus = SEntMan.SpawnAttachedTo("CFMobVioletFungus", _map.Local(0, 0));
            var prey = SEntMan.SpawnAttachedTo("CFMonsterShotTestPrey", _map.Local(2, 0));
            var here = SEntMan.System<SharedTransformSystem>().GetWorldPosition(fungus);
            SEntMan.System<CFFlankingSystem>().RefreshReach(fungus);
            var threat = SEntMan.GetComponent<CFFlankSensorComponent>(fungus);
            Assert.That(threat.ReachFeet, Is.EqualTo(5));
            Assert.That(SEntMan.System<CFSizeSystem>().InReach(fungus, prey, threat.ReachFeet), Is.False);
            Assert.That(SEntMan.System<CFGOAPSightSensorSystem>().InReach(fungus, prey, here));
        });
    }

    [Test]
    public async Task AnimalMovementAndNaturalWeapons()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var animals = new (string Name, int Climb, int Swim)[]
            {
                ("CFMobGiantRat", 10, 0), ("CFMobHuntingSpider", 25, 0), ("CFMobGiantTarantula", 30, 0),
                ("CFMobViper", 20, 20), ("CFMobGiantViper", 20, 20), ("CFMobGiantFrog", 0, 25),
                ("CFMobGiantMonitorLizard", 0, 30), ("CFMobGiantCentipede", 30, 0),
            };
            for (var i = 0; i < animals.Length; i++)
            {
                var (name, climb, swim) = animals[i];
                var uid = SEntMan.SpawnAttachedTo(name, _map.Local(i, 0));
                Assert.That(SEntMan.GetComponent<CFCombatOptionsComponent>(uid).ClimbFeet, Is.EqualTo(climb), name);
                if (swim > 0)
                    Assert.That(SEntMan.GetComponent<CFTerrainWalkerComponent>(uid).ActiveSwimFeet, Is.EqualTo(swim), name);
                if (name == "CFMobGiantCentipede")
                {
                    Assert.That(SEntMan.HasComponent<CFStrikeRiderComponent>(uid));
                    Assert.That(SEntMan.System<CFStrikeSystem>().UnarmedStats(uid).DamageDie, Is.EqualTo(4));
                }
            }

            var bear = SEntMan.SpawnAttachedTo("CFMobBlackBear", _map.Local(0, 2));
            Assert.That(SEntMan.GetComponent<CFMaulerComponent>(bear).Bonus, Is.EqualTo(1));
            var attacks = SEntMan.GetComponent<CFMonsterAttacksComponent>(bear);
            Assert.That(attacks.Attacks[0].Die, Is.EqualTo(8));
            Assert.That(attacks.Attacks[1].FollowUp, Is.EqualTo(CFFollowUp.Grab));
        });
    }
}
