using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.GOAP;
using Content.Server.CF.GOAP.Tactics;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Creatures;

/// <summary>
/// The owlbear: it screeches only with foes on two sides, gnaws what its talons hold, and fights in turns. Its own
/// numbers are not pinned here: the heroes are made to fail, so any DC the owlbear has will do.
/// </summary>
[TestFixture]
public sealed class CFOwlbearTest : GameTest
{
    private static readonly Box2i Footprint = new(-2, -2, 3, 3);

    private static readonly Box2i WideFootprint = new(-6, -1, 3, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFOwlbearTestHero
  components:
  - type: CFCombatant
    level: 1
    armorClass: 5
    maxHp: 900
    currentHp: 900
    printedWill: -60
    printedFortitude: -60
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFFaction
    faction: Neutral

- type: entity
  parent: CFOwlbearTestHero
  id: CFOwlbearTestStalwart
  components:
  - type: CFCombatant
    level: 1
    armorClass: 5
    maxHp: 900
    currentHp: 900
    printedWill: 100
";

    private CFDevMap _map = default!;

    private CFConditionSystem Conditions => SEntMan.System<CFConditionSystem>();

    private EntityUid Spawn(string id, int x, int y = 0)
    {
        return SEntMan.SpawnAttachedTo(id, _map.Local(x, y));
    }

    private bool PlansAScreech(EntityUid owlbear, EntityUid target)
    {
        var brain = new Entity<CFGOAPComponent>(owlbear, SEntMan.GetComponent<CFGOAPComponent>(owlbear));
        brain.Comp.Target = target;
        var parts = new List<CFGOAPTurnOption>();
        SEntMan.System<CFGOAPTacticsSystem>().PlanTurn(brain, parts, out _, inReach: true);
        return parts.Any(p => p.Part == CFGOAPTurnPart.Ability);
    }

    [Test]
    public async Task TheOwlbearScreechesOnlyWhenSurrounded()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid first = default;
        EntityUid second = default;
        await Server.WaitAssertion(() =>
        {
            var owlbear = Spawn("CFMobOwlbear", 0);
            first = Spawn("CFOwlbearTestHero", 1);
            Assert.That(PlansAScreech(owlbear, first), Is.False, "One foe beside it is not worth a screech.");

            second = Spawn("CFOwlbearTestHero", -1);
            Assert.That(PlansAScreech(owlbear, first), Is.True, "With a foe on each side it screeches.");
        });

        // Then it does: both heroes are frightened.
        for (var i = 0; i < 20; i++)
        {
            await Pair.RunTicksSync(15);
            var both = false;
            await Server.WaitPost(() =>
            {
                both = SEntMan.TryGetComponent(first, out CFConditionComponent one) && one.Frightened > 0
                       && SEntMan.TryGetComponent(second, out CFConditionComponent other) && other.Frightened > 0;
            });

            if (both)
                break;
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EnsureComponent<CFConditionComponent>(first).Frightened, Is.GreaterThan(0), "The screech reached the first.");
            Assert.That(SEntMan.EnsureComponent<CFConditionComponent>(second).Frightened, Is.GreaterThan(0), "And the second.");
        });
    }

    [Test]
    public async Task GnawSickensAndSlows()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var owlbear = Spawn("CFMobOwlbear", 0);
            var hero = Spawn("CFOwlbearTestHero", 1);
            var attacks = SEntMan.System<CFMonsterAttackSystem>();
            var strikes = SEntMan.System<CFStrikeSystem>();

            Conditions.ApplyGrabbed(hero, owlbear, 6f);
            attacks.PickFor(owlbear, hero);
            Assert.That(attacks.TryCurrent(owlbear, out var attack) && attack.Name == "gnaw", "What its talons hold, it gnaws.");

            for (var i = 0; i < 6 && SEntMan.EnsureComponent<CFConditionComponent>(hero).SickenedValue == 0; i++)
            {
                strikes.PerformStrike(owlbear, hero, strikes.UnarmedStats(owlbear), owlbear, melee: true);
                attacks.PickFor(owlbear, hero);
            }

            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<CFConditionComponent>(hero).SickenedValue, Is.GreaterThan(0), "A gnaw sickens.");
                Assert.That(Conditions.Value(hero, CFConditionKind.Slowed), Is.GreaterThan(0), "And a failed save slows.");
            });
        });
    }

    /// <summary>A save at a printed DC, with effects on a success: the class DC would let this hero shrug it off.</summary>
    [Test]
    public async Task ASaveCanHaveItsOwnDcAndASuccess()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var owlbear = Spawn("CFMobOwlbear", 0);
            var hero = Spawn("CFOwlbearTestStalwart", 1);
            var args = new CFEffectArgs { User = owlbear, Source = owlbear, Target = hero };

            new CFSaveOrEffect
            {
                Defense = CFDefenseType.Will,
                Dc = 140,
                Failure = { new CFApplyConditionEffect { Condition = CFConditionKind.Dazzled, DurationSeconds = 60f } },
            }.Apply(SEntMan, args);
            Assert.That(Conditions.Value(hero, CFConditionKind.Dazzled), Is.GreaterThan(0), "At DC 140 even Will +100 fails.");

            // DC = Will + 9: a plain success on 9 rolls in 20, so forty tries all but surely see one.
            var save = new CFSaveOrEffect
            {
                Defense = CFDefenseType.Will,
                Dc = Conditions.DefenseModifier(hero, CFDefenseType.Will) + 9,
                Success = { new CFApplyConditionEffect { Condition = CFConditionKind.Enfeebled, DurationSeconds = 60f } },
            };
            for (var i = 0; i < 40 && Conditions.Value(hero, CFConditionKind.Enfeebled) == 0; i++)
            {
                save.Apply(SEntMan, args);
            }

            Assert.That(Conditions.Value(hero, CFConditionKind.Enfeebled), Is.GreaterThan(0), "A success runs its own list.");
        });
    }

    /// <summary>
    /// It goes for whoever is nearest, not for the one that is hurt: the far hero is all but down, which a Beast's
    /// tactics would chase.
    /// </summary>
    [Test]
    public async Task TheOwlbearMaulsTheNearest()
    {
        _map = await CFDevMap.Load(Pair, WideFootprint);
        await Server.WaitAssertion(() =>
        {
            var owlbear = Spawn("CFMobOwlbear", 0);
            var near = Spawn("CFOwlbearTestHero", 2);
            var far = Spawn("CFOwlbearTestHero", -5);
            SEntMan.GetComponent<CFCombatantComponent>(far).CurrentHp = 5;

            var brain = new Entity<CFGOAPComponent>(owlbear, SEntMan.GetComponent<CFGOAPComponent>(owlbear));
            var goap = SEntMan.System<CFGOAPSystem>();
            goap.Start(brain);
            goap.Think(brain);
            Assert.That(brain.Comp.Target, Is.EqualTo(near), "The nearer hero, though the far one is nearly down.");
        });
    }

    /// <summary>Gnaw bites only what the owlbear holds: picked from a player's menu, or left over once a grab ends, it is a plain beak.</summary>
    [Test]
    public async Task GnawOnlyBitesWhatItHolds()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var owlbear = Spawn("CFMobOwlbear", 0);
            var hero = Spawn("CFOwlbearTestHero", 1);
            var attacks = SEntMan.System<CFMonsterAttackSystem>();
            var strikes = SEntMan.System<CFStrikeSystem>();
            var comp = SEntMan.GetComponent<CFMonsterAttacksComponent>(owlbear);
            var gnaw = comp.Attacks.FindIndex(a => a.NeedsGrabbed);
            var hp = SEntMan.GetComponent<CFCombatantComponent>(hero).CurrentHp;

            for (var i = 0; i < 6; i++)
            {
                attacks.Select((owlbear, comp), gnaw);
                strikes.PerformStrike(owlbear, hero, strikes.UnarmedStats(owlbear), owlbear, melee: true);
            }

            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(hero).CurrentHp, Is.LessThan(hp), "The beak still lands.");
            Assert.That(SEntMan.EnsureComponent<CFConditionComponent>(hero).SickenedValue, Is.Zero, "But what it does not hold is not gnawed.");
        });
    }
}
