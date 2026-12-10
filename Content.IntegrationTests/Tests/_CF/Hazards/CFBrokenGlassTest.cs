using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Hazards;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;

namespace Content.IntegrationTests.Tests.CF.Hazards;

/// <summary>
/// A smashed window's frame, and a smashed door's. Broken glass trips only a creature that stays on it for two seconds
/// and fails Reflex. An empty door frame lets anyone through.
/// </summary>
[TestFixture]
[TestOf(typeof(CFBrokenGlassSystem))]
public sealed class CFBrokenGlassTest : GameTest
{
    private const int StartHp = 200;

    private static readonly Box2i Footprint = new(-1, -1, 4, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFBrokenGlassTestHuman
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 200
    currentHp: 200
  - type: CFAbilityScore

- type: entity
  parent: CFWindowWoodenBroken
  id: CFBrokenGlassTestSure
  components:
  - type: CFBrokenGlass
    dc: 1000

- type: entity
  parent: CFWindowWoodenBroken
  id: CFBrokenGlassTestHarmless
  components:
  - type: CFBrokenGlass
    dc: -1000
";

    private CFDevMap _map = default!;

    private bool Prone(EntityUid mob)
    {
        return SEntMan.System<CFConditionSystem>().IsProne(mob);
    }

    [Test]
    public async Task OnlyLingeringOnTheGlassTripsACreature()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid inside = default, beside = default;
        await Server.WaitPost(() =>
        {
            SEntMan.SpawnAttachedTo("CFBrokenGlassTestSure", _map.Local(0, 0));
            inside = SEntMan.SpawnAttachedTo("CFBrokenGlassTestHuman", _map.Local(0, 0));

            SEntMan.SpawnAttachedTo("CFBrokenGlassTestSure", _map.Local(3, 0));
            beside = SEntMan.SpawnAttachedTo("CFBrokenGlassTestHuman", _map.Local(2, 0));
        });

        await Pair.RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Prone(inside), Is.False, "Touching the glass for a moment does nothing.");
        });

        await Pair.RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(Prone(inside), Is.True, "Two seconds on the glass and a failed Reflex save trip it.");
                Assert.That(Prone(beside), Is.False, "Standing a tile away is not touching it.");
            });
        });
    }

    [Test]
    public async Task ASavedCreatureKeepsItsFooting()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid mob = default;
        await Server.WaitPost(() =>
        {
            SEntMan.SpawnAttachedTo("CFBrokenGlassTestHarmless", _map.Local(0, 0));
            mob = SEntMan.SpawnAttachedTo("CFBrokenGlassTestHuman", _map.Local(0, 0));
        });

        await Pair.RunSeconds(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Prone(mob), Is.False);
        });
    }

    [Test]
    public async Task ACriticalFailureCutsAsWell()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        var hp = 0;
        var prone = false;
        await Server.WaitPost(() =>
        {
            var glass = SEntMan.SpawnAttachedTo("CFBrokenGlassTestSure", _map.Local(0, 0));
            var mob = SEntMan.SpawnAttachedTo("CFBrokenGlassTestHuman", _map.Local(3, 0));
            var system = SEntMan.System<CFBrokenGlassSystem>();
            var comp = SEntMan.GetComponent<CFBrokenGlassComponent>(glass);

            // A natural 20 makes a critical failure a plain one, so roll a few times.
            for (var i = 0; i < 5; i++)
            {
                system.Roll((glass, comp), mob);
            }

            hp = SEntMan.GetComponent<CFCombatantComponent>(mob).CurrentHp;
            prone = Prone(mob);
        });

        Assert.Multiple(() =>
        {
            Assert.That(prone, Is.True);
            Assert.That(hp, Is.LessThan(StartHp), "A critical failure deals 1 slashing damage.");
            Assert.That(hp, Is.GreaterThanOrEqualTo(StartHp - 5));
        });
    }

    [Test]
    public async Task ASmashedDoorLeavesAFrameAnyoneWalksThrough()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid frame = default;
        await Server.WaitPost(() =>
        {
            var door = SEntMan.SpawnAttachedTo("CFWoodenDoor", _map.Local(0, 0));
            SEntMan.System<CFObjectBreakSystem>().Break(null, door);
        });

        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out var uid, out var meta))
            {
                if (meta.EntityPrototype?.ID == "CFWoodenDoorFrame")
                    frame = uid;
            }

            Assert.That(frame, Is.Not.EqualTo(EntityUid.Invalid), "The door breaks into its frame.");
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(frame).Hard, Is.False, "Nothing bumps into the frame.");
        });
    }
}
