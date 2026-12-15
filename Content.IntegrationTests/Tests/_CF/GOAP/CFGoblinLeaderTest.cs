using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.IntegrationTests.Tests.CF.GOAP.DecisionLog;
using Content.Server.CF.GOAP;
using Content.Server.CF.GOAP.DecisionLog;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Hazards;
using Content.Shared.CF.Character;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.GOAP;

/// <summary>
/// The goblin ambush leader: its phases (set a trap, lure, flee), drawing its blade when the arrows are gone, going
/// for a caster first, and every layer at once in its decision log.
/// </summary>
[TestFixture]
public sealed class CFGoblinLeaderTest : CFGOAPLoggedTest
{
    private static readonly Box2i Footprint = new(-1, -1, 7, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFGoblinLeaderTestHero
  components:
  - type: CFCombatant
    level: 1
    armorClass: 15
    maxHp: 900
    currentHp: 900
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFFaction
    faction: Neutral
";

    private CFDevMap _map = default!;

    private CFGOAPSystem Goap => SEntMan.System<CFGOAPSystem>();

    private EntityUid Mob(string id, int x, int y = 0) => SEntMan.SpawnAttachedTo(id, _map.Local(x, y));

    private Entity<CFGOAPComponent> Leader()
    {
        var uid = Mob("CFMobGoblinAmbushLeader", 0);
        var goap = SEntMan.GetComponent<CFGOAPComponent>(uid);
        Goap.Start((uid, goap));
        return (uid, goap);
    }

    [Test]
    public async Task TheLeaderLaysTrapsThenLuresThenFlees()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var leader = Leader();
            Mob("CFGoblinLeaderTestHero", 6);
            Goap.Think(leader);
            Assert.That(leader.Comp.Directive, Is.EqualTo("SetTrap"), "With a foe far off and traps to lay, it lays one.");
            Assert.That(leader.Comp.Goal?.Id, Is.EqualTo("LayTrap"));

            SEntMan.GetComponent<CFTrapLayerComponent>(leader).Charges = 0;
            Goap.Think(leader);
            Assert.That(leader.Comp.Directive, Is.EqualTo("Lure"), "Its traps laid, it shoots from where it stands.");

            Mob("CFGoblinLeaderTestHero", 4, 1);
            Goap.Think(leader);
            Assert.That(leader.Comp.Directive, Is.EqualTo("FleeOutnumbered"), "Two against it alone, it runs.");
            Assert.That(leader.Comp.Goal?.Id, Is.EqualTo("Withdraw"));
        });
    }

    [Test]
    public async Task TheLeaderRearmsWhenOutOfArrows()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var leader = Leader();
            Mob("CFGoblinLeaderTestHero", 6);
            SEntMan.GetComponent<CFTrapLayerComponent>(leader).Charges = 0;
            SEntMan.GetComponent<CFArrowSupplyComponent>(leader).Arrows = 0;

            Assert.That(SEntMan.System<SharedHandsSystem>().TryGetActiveItem(leader.Owner, out var bow));
            var containers = SEntMan.System<SharedContainerSystem>();
            foreach (var container in containers.GetAllContainers(bow!.Value).ToArray())
            {
                foreach (var arrow in container.ContainedEntities.ToArray())
                {
                    SEntMan.DeleteEntity(arrow);
                }
            }

            Goap.Think(leader);
            Assert.That(leader.Comp.Goal?.Id, Is.EqualTo("DrawSidearm"), "With no arrows left it takes out its blade.");
        });
    }

    [Test]
    public async Task TheLeaderPrefersTheCaster()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var leader = Leader();
            SEntMan.GetComponent<CFTrapLayerComponent>(leader).Charges = 0;
            Mob("CFGoblinLeaderTestHero", 5, 1);
            var caster = Mob("CFGoblinLeaderTestHero", 5, -1);
            SEntMan.EnsureComponent<CFSpellbookComponent>(caster);

            Goap.Think(leader);
            Assert.That(leader.Comp.Target, Is.EqualTo(caster), "Of two alike, it shoots the one who casts.");
        });
    }

    [Test]
    public async Task AllFiveLayersShowInTheLog()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid leader = default;
        await Server.WaitPost(() =>
        {
            leader = Leader();
            SEntMan.GetComponent<CFTrapLayerComponent>(leader).Charges = 0;
            Mob("CFGoblinLeaderTestHero", 5);
        });

        await Pair.RunSeconds(10);
        await Server.WaitAssertion(() =>
        {
            var entries = SEntMan.GetComponent<CFGOAPDecisionLogComponent>(leader).Entries;
            var log = string.Join("\n", entries);
            Assert.Multiple(() =>
            {
                Assert.That(log, Does.Contain("directive Lure"), "The phase it is in.");
                Assert.That(log, Does.Contain("CastTurn"), "A plan that fights in turns from range.");
                Assert.That(entries.Any(e => e.Contains(" turn ") && e.Contains(',')), "A burst of two or more parts.");
                Assert.That(log, Does.Contain("target "), "Who its considerations chose.");
            });
        });
    }
}
