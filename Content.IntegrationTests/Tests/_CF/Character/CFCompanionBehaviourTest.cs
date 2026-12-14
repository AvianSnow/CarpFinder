using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Companions;
using Content.Server.CF.GOAP;
using Content.Server.CF.GOAP.Sensors;
using Content.Shared.CF.Companions;
using Content.Shared.Movement.Systems;
using Content.Shared.Verbs;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Medicine;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.Character;

/// <summary>
/// How a companion behaves around its master: it holds still while a friend treats it, it keeps a leash on what it
/// chases, and its master sets a stance.
/// </summary>
[TestFixture]
[TestOf(typeof(CFCompanionSystem))]
public sealed class CFCompanionBehaviourTest : GameTest
{
    private const int TicksPerSecond = 30;

    private static readonly Box2i Footprint = new(-1, -1, 9, 3);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFBehaviourTestHero
  components:
  - type: CFCombatant
    level: 1
    maxHp: 500
    currentHp: 500
  - type: CFAbilityScore
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFBehaviourTestHero
  id: CFBehaviourTestFoe
  components:
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''

# Small fixed numbers, so the arena fits them and retuning real companions breaks nothing here.
- type: entity
  parent: CFSummon
  id: CFBehaviourTestCompanion
  components:
  - type: CFGOAPLair
    engageTiles: 12
    leashTiles: 6
    chaseTime: 60
    orderLeashTiles: 4
    giveUpSeconds: 2
    ignoreGivenUpFor: 10

# A monster that keeps a lair and none of the new fields, as the dragon does.
- type: entity
  parent: CFMobGiantRat
  id: CFBehaviourTestLairRat
  components:
  - type: CFGOAPLair
    engageTiles: 12
    leashTiles: 12
    chaseTime: 60
";

    private CFDevMap _map = default!;

    private EntityUid Spawn(string id, int x, int y = 0) => SEntMan.SpawnAttachedTo(id, _map.Local(x, y));

    private EntityUid Companion(EntityUid hero, int x, string id = "CFSummon")
    {
        var companion = Spawn(id, x);
        SEntMan.System<CFCompanionSystem>().Bind(hero, companion);
        return companion;
    }

    private CFConditionComponent Condition(EntityUid mob) => SEntMan.EnsureComponent<CFConditionComponent>(mob);

    private EntityUid? BrainTarget(EntityUid mob) => SEntMan.GetComponent<CFGOAPComponent>(mob).Target;

    private bool IsGivenUp(EntityUid mob, EntityUid target) =>
        SEntMan.System<CFGOAPLairSensorSystem>().IsGivenUp(mob, target);

    private void Move(EntityUid mob, int x) =>
        SEntMan.System<SharedTransformSystem>().SetCoordinates(mob, _map.Local(x, 0));

    /// <summary>Roots a creature where it stands, so whatever it chases can outrun it.</summary>
    private void Root(EntityUid mob)
    {
        var condition = Condition(mob);
        condition.Immobilized = true;
        condition.ImmobilizedUntil = Server.ResolveDependency<IGameTiming>().CurTime + TimeSpan.FromMinutes(5);
        SEntMan.System<MovementSpeedModifierSystem>().RefreshMovementSpeedModifiers(mob);
    }

    /// <summary>The foe walks off a tile at a time, every <paramref name="every"/> ticks, out to <paramref name="to"/>.</summary>
    private async Task RunAway(EntityUid foe, int from, int to, int every)
    {
        for (var x = from; x <= to; x++)
        {
            var step = x;
            await Server.WaitPost(() => Move(foe, step));
            await Pair.RunTicksSync(every);
        }
    }

    [Test]
    public async Task ACompanionHealedByItsMasterHoldsStillAndIsHealed()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default, companion = default;
        var escapeBefore = TimeSpan.Zero;
        await Server.WaitPost(() =>
        {
            hero = Spawn("CFBehaviourTestHero", 0);
            SEntMan.GetComponent<CFCombatantComponent>(hero).TrainedSkills.Add("Medicine");
            var toolkit = Spawn("CFHealersToolkit", 0);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(hero, toolkit));
            companion = Companion(hero, 1);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(companion);
            combat.CurrentHp = Math.Max(1, combat.MaxHp - 5);

            // A foe in sight, so the companion would rather be fighting.
            Spawn("CFBehaviourTestFoe", 6);

            Assert.That(SEntMan.System<CFMedicineSystem>().TryStartTreatment(toolkit, hero, companion));
            escapeBefore = Condition(companion).NextEscape;
        });

        await Pair.RunTicksSync(7 * TicksPerSecond);
        await Server.WaitAssertion(() =>
        {
            var condition = Condition(companion);
            Assert.That(condition.Grabbed && condition.Grabber == hero, "Still held by its master.");
            Assert.That(condition.NextEscape, Is.EqualTo(escapeBefore), "It never tried to break free.");
        });

        await Pair.RunTicksSync(7 * TicksPerSecond);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<CFTreatingComponent>(hero), Is.False, "The treatment ran its course.");
            Assert.That(SEntMan.GetComponent<CFPatientComponent>(companion).TreatWoundsUntil, Is.GreaterThan(TimeSpan.Zero),
                "Treat Wounds was rolled at the end.");
            Assert.That(Condition(companion).Grabbed, Is.False, "Let go once done.");
        });
    }

    [Test]
    public async Task AFoesGrabIsStillEscaped()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid companion = default;
        var escapeBefore = TimeSpan.Zero;
        await Server.WaitPost(() =>
        {
            var hero = Spawn("CFBehaviourTestHero", 0);
            companion = Companion(hero, 1);
            var foe = Spawn("CFBehaviourTestFoe", 2);
            SEntMan.System<CFConditionSystem>().ApplyGrabbed(companion, foe);
            escapeBefore = Condition(companion).NextEscape;
        });

        await Pair.RunTicksSync(7 * TicksPerSecond);
        await Server.WaitAssertion(() =>
            Assert.That(Condition(companion).NextEscape, Is.GreaterThan(escapeBefore), "It tried to Escape a foe."));
    }

    [Test]
    public async Task AnOrderedCompanionTurnsBackPastItsOrderLeash()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid companion = default, foe = default;
        await Server.WaitPost(() =>
        {
            var hero = Spawn("CFBehaviourTestHero", 0);
            companion = Companion(hero, 1, "CFBehaviourTestCompanion");
            foe = Spawn("CFBehaviourTestFoe", 2);
            SEntMan.System<CFCompanionSystem>().OrderAttack(companion, foe);
        });

        await RunAway(foe, 3, 8, 15);
        await Pair.RunTicksSync(4 * TicksPerSecond);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<CFCompanionComponent>(companion).Target.IsValid(), Is.False,
                "The order was dropped past the order leash.");
            Assert.That(IsGivenUp(companion, foe), "It gave the foe up.");
            Assert.That(BrainTarget(companion), Is.Not.EqualTo(foe));
        });
    }

    [Test]
    public async Task ARunawayIsGivenUpAfterItsSeconds()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid companion = default, foe = default;
        await Server.WaitPost(() =>
        {
            var hero = Spawn("CFBehaviourTestHero", 0);
            companion = Companion(hero, 1, "CFBehaviourTestCompanion");
            Root(companion);
            foe = Spawn("CFBehaviourTestFoe", 3);
        });

        await Pair.RunTicksSync(TicksPerSecond);
        await Server.WaitAssertion(() => Assert.That(BrainTarget(companion), Is.EqualTo(foe), "It went for the foe first."));

        await RunAway(foe, 4, 8, 20);
        await Pair.RunTicksSync(TicksPerSecond);
        await Server.WaitAssertion(() =>
        {
            Assert.That(IsGivenUp(companion, foe), "It gave up on a foe that kept getting away.");
            Assert.That(BrainTarget(companion), Is.Not.EqualTo(foe));
        });
    }

    [Test]
    public async Task AnEnemyThatStopsRunningIsNotGivenUp()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid companion = default, foe = default;
        await Server.WaitPost(() =>
        {
            var hero = Spawn("CFBehaviourTestHero", 0);
            companion = Companion(hero, 1, "CFBehaviourTestCompanion");
            Root(companion);
            foe = Spawn("CFBehaviourTestFoe", 3);
        });

        await Pair.RunTicksSync(TicksPerSecond);
        await RunAway(foe, 4, 4, TicksPerSecond);
        await Pair.RunTicksSync(3 * TicksPerSecond);
        await Server.WaitAssertion(() =>
        {
            Assert.That(IsGivenUp(companion, foe), Is.False);
            Assert.That(BrainTarget(companion), Is.EqualTo(foe), "A foe that stopped is still its target.");
        });
    }

    [Test]
    public async Task AGivenUpEnemyIsLeftAloneForAWhile()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid companion = default, foe = default;
        await Server.WaitPost(() =>
        {
            var hero = Spawn("CFBehaviourTestHero", 0);
            companion = Companion(hero, 1, "CFBehaviourTestCompanion");
            Root(companion);
            foe = Spawn("CFBehaviourTestFoe", 3);
        });

        await Pair.RunTicksSync(TicksPerSecond);
        await RunAway(foe, 4, 8, 20);
        var gaveUp = false;
        for (var i = 0; i < 20 && !gaveUp; i++)
        {
            await Pair.RunTicksSync(10);
            await Server.WaitPost(() => gaveUp = IsGivenUp(companion, foe));
        }

        await Server.WaitAssertion(() => Assert.That(IsGivenUp(companion, foe), "It gave up."));

        // The foe stands still in plain sight.
        await Server.WaitPost(() => Move(foe, 4));
        await Pair.RunTicksSync(5 * TicksPerSecond);
        await Server.WaitAssertion(() =>
            Assert.That(BrainTarget(companion), Is.Not.EqualTo(foe), "Left alone inside the window."));

        await Pair.RunTicksSync(6 * TicksPerSecond);
        await Server.WaitAssertion(() =>
            Assert.That(BrainTarget(companion), Is.EqualTo(foe), "Fought again once the window is over."));
    }

    [Test]
    public async Task ALairWithoutGiveUpStillChases()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid rat = default, hero = default;
        await Server.WaitPost(() =>
        {
            rat = Spawn("CFBehaviourTestLairRat", 0);
            Root(rat);
            hero = Spawn("CFBehaviourTestHero", 2);
        });

        await Pair.RunTicksSync(TicksPerSecond);
        await Server.WaitAssertion(() => Assert.That(BrainTarget(rat), Is.EqualTo(hero), "It went for the hero."));

        await RunAway(hero, 3, 8, 20);
        await Pair.RunTicksSync(TicksPerSecond);
        await Server.WaitAssertion(() =>
            Assert.That(BrainTarget(rat), Is.EqualTo(hero), "A lair with no give-up keeps after a runner."));
    }

    [Test]
    public async Task OnlyTheMasterSeesStanceVerbs()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn("CFBehaviourTestHero", 0);
            var stranger = Spawn("CFBehaviourTestHero", 2);
            var companion = Companion(hero, 1, "CFBehaviourTestCompanion");
            var verbs = SEntMan.System<SharedVerbSystem>();

            int Stances(EntityUid user)
            {
                var count = 0;
                foreach (var verb in verbs.GetLocalVerbs(companion, user, typeof(Verb)))
                {
                    if (verb.Category == CFCompanionSystem.StanceCategory)
                        count++;
                }

                return count;
            }

            Assert.That(Stances(hero), Is.EqualTo(3), "Defensive, Aggressive and Guard for its master.");
            Assert.That(Stances(stranger), Is.Zero, "Nothing for anyone else.");
        });
    }

    [Test]
    public async Task SettingAStanceWritesTheLeash()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn("CFBehaviourTestHero", 0);
            var companion = Companion(hero, 1);
            SEntMan.System<CFCompanionSystem>().SetStance(companion, "Aggressive");

            var lair = SEntMan.GetComponent<CFGOAPLairComponent>(companion);
            Assert.That(lair.LeashTiles, Is.EqualTo(15f));
            Assert.That(lair.OrderLeashTiles, Is.EqualTo(30f));
            Assert.That(SEntMan.GetComponent<CFCompanionComponent>(companion).Stance.Id, Is.EqualTo("Aggressive"));
        });
    }

    [Test]
    public async Task AGuardStanceOnlyFightsWhatComesClose()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid companion = default, foe = default;
        await Server.WaitPost(() =>
        {
            var hero = Spawn("CFBehaviourTestHero", 0);
            companion = Companion(hero, 1);
            Root(companion);
            SEntMan.System<CFCompanionSystem>().SetStance(companion, "Guard");
            foe = Spawn("CFBehaviourTestFoe", 5);
        });

        await Pair.RunTicksSync(2 * TicksPerSecond);
        await Server.WaitAssertion(() => Assert.That(BrainTarget(companion), Is.Null, "A foe 4 tiles off is left alone."));

        await Server.WaitPost(() => Move(foe, 2));
        await Pair.RunTicksSync(2 * TicksPerSecond);
        await Server.WaitAssertion(() => Assert.That(BrainTarget(companion), Is.EqualTo(foe), "One beside the master is fought."));
    }

    /// <summary>
    /// A rooted companion at 1, its master at 0, and a foe that runs from 3 to 8 until the companion gives it up. The foe
    /// is left at 8.
    /// </summary>
    private async Task<(EntityUid Hero, EntityUid Companion, EntityUid Foe)> GiveUpARunaway()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default, companion = default, foe = default;
        await Server.WaitPost(() =>
        {
            hero = Spawn("CFBehaviourTestHero", 0);
            companion = Companion(hero, 1, "CFBehaviourTestCompanion");
            Root(companion);
            foe = Spawn("CFBehaviourTestFoe", 3);
        });

        await Pair.RunTicksSync(TicksPerSecond);
        await RunAway(foe, 4, 8, 20);
        var gaveUp = false;
        for (var i = 0; i < 20 && !gaveUp; i++)
        {
            await Pair.RunTicksSync(10);
            await Server.WaitPost(() => gaveUp = IsGivenUp(companion, foe));
        }

        await Server.WaitAssertion(() => Assert.That(gaveUp, "It gave the runaway up."));
        return (hero, companion, foe);
    }

    [Test]
    public async Task PointingAgainAtAGivenUpFoeSendsItBack()
    {
        var (_, companion, foe) = await GiveUpARunaway();
        await Server.WaitPost(() => SEntMan.System<CFCompanionSystem>().OrderAttack(companion, foe));
        await Pair.RunTicksSync(TicksPerSecond);
        await Server.WaitAssertion(() =>
        {
            Assert.That(IsGivenUp(companion, foe), Is.False, "An order clears the give-up.");
            Assert.That(BrainTarget(companion), Is.EqualTo(foe), "It goes for the creature it was sent at.");
        });
    }

    [Test]
    public async Task AGivenUpFoeThatComesAtTheMasterIsFoughtAgain()
    {
        var (_, companion, foe) = await GiveUpARunaway();

        // Beside the master, two tiles from the companion: out of its reach.
        await Server.WaitPost(() => Move(foe, -1));
        await Pair.RunTicksSync(TicksPerSecond);
        await Server.WaitAssertion(() =>
            Assert.That(BrainTarget(companion), Is.EqualTo(foe), "A foe at its master is fought, given up or not."));
    }

    [Test]
    public async Task AGiveUpTimerDoesNotCarryToANewTarget()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid companion = default, foe = default;
        await Server.WaitPost(() =>
        {
            var hero = Spawn("CFBehaviourTestHero", 0);
            companion = Companion(hero, 1, "CFBehaviourTestCompanion");
            Root(companion);
            foe = Spawn("CFBehaviourTestFoe", 3);
        });

        await Pair.RunTicksSync(TicksPerSecond);
        await Server.WaitPost(() =>
        {
            Assert.That(BrainTarget(companion), Is.EqualTo(foe));

            // What chasing another creature that ran off for almost the whole time would have left behind.
            var now = Server.ResolveDependency<IGameTiming>().CurTime;
            var lair = SEntMan.GetComponent<CFGOAPLairComponent>(companion);
            lair.TrackedTarget = new EntityUid(int.MaxValue);
            lair.LastTargetPosition = new System.Numerics.Vector2(1000f, 0f);
            lair.OutpacedSince = now - TimeSpan.FromSeconds(1.9);
            lair.LastFledAt = now;
        });

        await Pair.RunTicksSync(2 * TicksPerSecond);
        await Server.WaitAssertion(() =>
        {
            Assert.That(IsGivenUp(companion, foe), Is.False, "A foe standing still is never given up.");
            Assert.That(BrainTarget(companion), Is.EqualTo(foe));
        });
    }

    [Test]
    public async Task GivingUpAnotherFoeKeepsTheOrder()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn("CFBehaviourTestHero", 0);
            var companion = Companion(hero, 1, "CFBehaviourTestCompanion");
            var ordered = Spawn("CFBehaviourTestFoe", 4);
            var other = Spawn("CFBehaviourTestFoe", 6);
            SEntMan.System<CFCompanionSystem>().OrderAttack(companion, ordered);

            var brain = SEntMan.GetComponent<CFGOAPComponent>(companion);
            SEntMan.System<CFGOAPLairSensorSystem>().GiveUp((companion, brain),
                SEntMan.GetComponent<CFGOAPLairComponent>(companion), other);

            Assert.That(SEntMan.GetComponent<CFCompanionComponent>(companion).Target, Is.EqualTo(ordered),
                "Giving up one creature leaves the order on another.");
        });
    }

    [Test]
    public async Task AGuardCompanionWithNoMasterKeepsThinking()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitPost(() =>
        {
            var hero = Spawn("CFBehaviourTestHero", 0);
            var companion = Companion(hero, 1);
            SEntMan.System<CFCompanionSystem>().SetStance(companion, "Guard");
            Spawn("CFBehaviourTestFoe", 5);
            SEntMan.DeleteEntity(hero);
        });

        // A throw in the sight sensor fails the run.
        await Pair.RunTicksSync(2 * TicksPerSecond);
    }
}
