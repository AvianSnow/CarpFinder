using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.CF.Alchemy;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Surfaces;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Fluids.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Surfaces;

/// <summary>What fire, cold and electricity do to a liquid on the floor, and what the floor does to whoever stands on it.</summary>
[TestFixture]
[TestOf(typeof(CFSurfaceReactionSystem))]
public sealed class CFSurfaceReactionTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 6, 2);
    private static readonly ProtoId<ReagentPrototype> Water = "Water";
    private static readonly ProtoId<ReagentPrototype> Blood = "Blood";
    private static readonly ProtoId<ReagentPrototype> Ice = "CFIce";
    private static readonly ProtoId<ReagentPrototype> FrozenBlood = "CFFrozenBlood";
    private static readonly ProtoId<ReagentPrototype> Grease = "CFGrease";
    private static readonly ProtoId<ReagentPrototype> Acid = "CFAcid";
    private static readonly ProtoId<ReagentPrototype> Poison = "CFPoison";

    public override PoolSettings PoolSettings => new() { Connected = false };

    // The clumsy one critically fails every save, so what it takes is never nothing. The nimble one always makes them.
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFSurfaceTestClumsy
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 100
    currentHp: 100
    printedFortitude: -60
    printedReflex: -60
    printedWill: -60
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFSurfaceTestClumsy
  id: CFSurfaceTestNimble
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 100
    currentHp: 100
    printedFortitude: 60
    printedReflex: 60
    printedWill: 60

- type: entity
  parent: CFSurfaceTestClumsy
  id: CFSurfaceTestFlyer
  components:
  - type: CFTrait
    traits: [ Flying ]
";

    private CFDevMap _map = default!;

    private CFSurfaceReactionSystem Surfaces => SEntMan.System<CFSurfaceReactionSystem>();

    private int Hp(EntityUid uid) => SEntMan.GetComponent<CFCombatantComponent>(uid).CurrentHp;

    private EntityUid Creature(int x, int y = 0, string id = "CFSurfaceTestClumsy") => SEntMan.SpawnAttachedTo(id, _map.Local(x, y));

    private EntityUid Spill(int x, ProtoId<ReagentPrototype> reagent, int units, int y = 0)
    {
        SEntMan.System<SharedPuddleSystem>().TrySpillAt(_map.Local(x, y), new Solution(reagent, FixedPoint2.New(units)), out var puddle, sound: false);
        return puddle;
    }

    private Entity<MapGridComponent> Grid => (_map.Grid, SEntMan.GetComponent<MapGridComponent>(_map.Grid));

    private Vector2i Tile(int x, int y = 0) => SEntMan.System<SharedMapSystem>().TileIndicesFor(Grid.Owner, Grid.Comp, _map.Local(x, y));

    private void Touch(int x, string element, EntityUid? cause = null) => Surfaces.Touch(Grid, Tile(x), element, cause);

    private float Amount(int x, ProtoId<ReagentPrototype> reagent, int y = 0)
    {
        var total = 0f;
        var anchored = SEntMan.System<SharedMapSystem>().GetAnchoredEntities(Grid.Owner, Grid.Comp, Tile(x, y));
        while (anchored.MoveNext(out var uid))
        {
            if (SEntMan.HasComponent<PuddleComponent>(uid.Value))
                total += SEntMan.System<CFSurfaceLiquidSystem>().Amount(uid.Value, reagent).Float();
        }

        return total;
    }

    private EntityUid PuddleAt(int x)
    {
        var anchored = SEntMan.System<SharedMapSystem>().GetAnchoredEntities(Grid.Owner, Grid.Comp, Tile(x));
        while (anchored.MoveNext(out var uid))
        {
            if (SEntMan.HasComponent<PuddleComponent>(uid.Value))
                return uid.Value;
        }

        return EntityUid.Invalid;
    }

    private bool Burning(int x)
    {
        var anchored = SEntMan.System<SharedMapSystem>().GetAnchoredEntities(Grid.Owner, Grid.Comp, Tile(x));
        while (anchored.MoveNext(out var uid))
        {
            if (SEntMan.HasComponent<CFSurfaceFireComponent>(uid.Value))
                return true;
        }

        return false;
    }

    private async Task Load()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
    }

    [Test]
    public async Task FireBurnsGreaseAwayAndHurtsWhoeverStepsIn()
    {
        await Load();
        EntityUid late = default;
        await Server.WaitAssertion(() =>
        {
            Spill(1, Grease, 40);
            Touch(1, "Fire");
            Assert.Multiple(() =>
            {
                Assert.That(Amount(1, Grease), Is.Zero, "The grease is the fuel.");
                Assert.That(Burning(1));
                Assert.That(Burning(2), Is.False, "It does not spread.");
            });
            late = Creature(1);
        });

        await RunSeconds(1f);
        await Server.WaitAssertion(() => Assert.That(Hp(late), Is.LessThan(100)));
        await RunSeconds(20f);
        await Server.WaitAssertion(() => Assert.That(Burning(1), Is.False, "It burns out."));
    }

    [Test]
    public async Task FireDoesNotCatchUnderWaterAndWaterPutsItOut()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            Spill(1, Water, 30);
            Spill(1, Grease, 10);
            Touch(1, "Fire");
            Assert.That(Burning(1), Is.False, "More water than grease.");

            Spill(3, Grease, 30);
            Touch(3, "Fire");
            Assert.That(Burning(3));
            Spill(3, Blood, 20);
        });

        await RunSeconds(0.5f);
        await Server.WaitAssertion(() => Assert.That(Burning(3), Is.False));
    }

    [Test]
    public async Task ColdFreezesWaterAndBloodAndFireThawsThem()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            Spill(1, Water, 20);
            Spill(1, Blood, 10);
            Touch(1, "Cold");
            Assert.Multiple(() =>
            {
                Assert.That(Amount(1, Water), Is.Zero);
                Assert.That(Amount(1, Ice), Is.EqualTo(20f).Within(0.5f));
                Assert.That(Amount(1, FrozenBlood), Is.EqualTo(10f).Within(0.1f));
            });

            Touch(1, "Fire");
            Assert.Multiple(() =>
            {
                Assert.That(Amount(1, Ice), Is.Zero);
                Assert.That(Amount(1, FrozenBlood), Is.Zero);
                Assert.That(Amount(1, Water), Is.EqualTo(30f).Within(0.5f), "Frozen blood melts to water.");
            });
        });
    }

    [Test]
    public async Task IceIsDifficultTerrain()
    {
        await Load();
        EntityUid creature = default;
        await Server.WaitPost(() =>
        {
            Spill(1, "Water", 20);
            Touch(1, "Cold");
            creature = Creature(1);
        });

        await RunSeconds(1f);
        var slow = false;
        await Server.WaitPost(() => slow = SEntMan.System<Content.Shared.CF.Terrain.CFTerrainSystem>().InDifficultTerrain(creature));
        Assert.That(slow, "Ice halves Speed.");
    }

    [Test]
    public async Task IceMeltsByItself()
    {
        await Load();
        await Server.WaitPost(() =>
        {
            Spill(1, Blood, 20);
            Touch(1, "Cold");
        });

        await RunSeconds(50f);
        await Server.WaitAssertion(() => Assert.That(Amount(1, FrozenBlood), Is.EqualTo(20f).Within(0.1f)));
        await RunSeconds(15f);
        await Server.WaitAssertion(() => Assert.That(Amount(1, Water), Is.GreaterThan(10f)));
    }

    [Test]
    public async Task IceTripsARunnerButNotAWalker()
    {
        await Load();
        EntityUid runner = default;
        EntityUid walker = default;
        await Server.WaitPost(() =>
        {
            foreach (var x in new[] { 1, 4 })
            {
                Spill(x, Water, 40);
                Touch(x, "Cold");
            }

            runner = Creature(1);
            walker = Creature(4);
            var physics = SEntMan.System<SharedPhysicsSystem>();
            physics.SetLinearVelocity(runner, new Vector2(0f, 4.5f));
            physics.SetLinearVelocity(walker, new Vector2(0f, 0.8f));
        });

        // Long enough for a check while the runner is still on its tile.
        await RunTicksSync(4);
        await Server.WaitAssertion(() =>
        {
            var conditions = SEntMan.System<CFConditionSystem>();
            Assert.That(conditions.IsProne(runner), "A failed Reflex save at a run.");
            Assert.That(conditions.IsProne(walker), Is.False);
        });
    }

    [Test]
    public async Task ElectricityRunsThroughPuddlesThatTouch()
    {
        await Load();
        EntityUid far = default;
        EntityUid apart = default;
        await Server.WaitPost(() =>
        {
            Spill(0, Water, 30);
            Spill(1, Blood, 30);
            Spill(2, Water, 30);
            Spill(4, Water, 30);
            Touch(0, "Electricity");
            far = Creature(2);
            apart = Creature(4);
        });

        await RunSeconds(0.6f);
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(Hp(far), Is.LessThan(100), "Water, then blood, then water.");
                Assert.That(SEntMan.GetComponent<CFConditionComponent>(far).OffGuardAll);
                Assert.That(Hp(apart), Is.EqualTo(100), "Dry floor between them.");
            });
        });

        await RunSeconds(13f);
        await Server.WaitAssertion(() => Assert.That(SEntMan.Count<CFElectrifiedSurfaceComponent>(), Is.Zero, "It dies away."));
    }

    /// <summary>On stepping in and then once a round, friend or foe, however many of its tiles are crossed.</summary>
    [Test]
    public async Task AcidBurnsOnSteppingInAndEveryRound()
    {
        await Load();
        EntityUid hero = default;
        EntityUid nimble = default;
        var first = 0;
        await Server.WaitPost(() =>
        {
            Spill(1, Acid, 45);
            Spill(3, Acid, 45);
            hero = Creature(1);
            nimble = Creature(3, id: "CFSurfaceTestNimble");
        });

        await RunSeconds(1f);
        await Server.WaitAssertion(() =>
        {
            first = Hp(hero);
            Assert.That(first, Is.InRange(92, 99), "1d4, doubled by a critical failure. A natural 20 makes it a failure.");
            Assert.That(Hp(nimble), Is.GreaterThanOrEqualTo(98), "A critical success takes nothing, and a natural 1 only half.");
        });

        await RunSeconds(3f);
        await Server.WaitAssertion(() => Assert.That(Hp(hero), Is.EqualTo(first)));
        await RunSeconds(3f);
        await Server.WaitAssertion(() => Assert.That(Hp(hero), Is.LessThan(first)));
    }

    /// <summary>A flask that has just hit someone does not burn them again through the puddle at once.</summary>
    [Test]
    public async Task ANewPuddleGivesWhoeverIsThereARound()
    {
        await Load();
        EntityUid hero = default;
        await Server.WaitPost(() =>
        {
            hero = Creature(1);
            Spill(1, Poison, 45);
        });

        await RunSeconds(3f);
        await Server.WaitAssertion(() => Assert.That(Hp(hero), Is.EqualTo(100)));
        await RunSeconds(4f);
        await Server.WaitAssertion(() => Assert.That(Hp(hero), Is.LessThan(100)));
    }

    [Test]
    public async Task ASurfaceSparesTheDying()
    {
        await Load();
        EntityUid down = default;
        await Server.WaitPost(() =>
        {
            Spill(1, Acid, 45);
            down = Creature(1);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(down);
            SEntMan.System<CFDyingSystem>().KnockOut(down, combat, fromCriticalHit: false);
        });

        await RunSeconds(1f);
        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<CFCombatantComponent>(down).Dying, Is.EqualTo(1)));
    }

    /// <summary>Fire that hurts a creature reaches what it stands in, but persistent fire does not.</summary>
    [Test]
    public async Task AFireHitLightsTheGreaseUnderItsTarget()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var effects = SEntMan.System<CFEffectSystem>();
            var user = Creature(0);
            var lit = Creature(1);
            var smouldering = Creature(3);
            Spill(1, Grease, 30);
            Spill(3, Grease, 30);
            effects.DealDamage(user, lit, 3, "Fire", critical: false);
            effects.DealDamage(user, smouldering, 3, "Fire", critical: false, persistent: true);
            Assert.That(Burning(1));
            Assert.That(Burning(3), Is.False);
        });
    }

    [Test]
    public async Task AFireSpellsAreaLightsGreaseWithNobodyOnIt()
    {
        await Load();
        await Server.WaitPost(() =>
        {
            var user = Creature(0);
            Spill(3, Grease, 30);
            var spell = SEntMan.SpawnAttachedTo("CFFireball", _map.Local(0, 0));
            var aim = SEntMan.System<SharedTransformSystem>().ToMapCoordinates(_map.Local(3, 0));
            SEntMan.System<CFEffectSystem>().ResolveArea(spell, user, aim);
        });

        await RunSeconds(0.6f);
        await Server.WaitAssertion(() => Assert.That(Burning(3)));
    }

    [Test]
    public async Task ABrokenFlaskOfAlchemistsFireBurns()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var bomb = SEntMan.SpawnAttachedTo("CFAlchemistsFireLesser", _map.Local(2, 0));
            SEntMan.System<CFShatterSystem>().Shatter((bomb, SEntMan.GetComponent<CFShatterComponent>(bomb)), null);
            Assert.That(Burning(2));
        });
    }

    /// <summary>The Grease spell has a DC and rolls of its own.</summary>
    [Test]
    public async Task TheGreaseSpellsPatchIsLeftToTheSpell()
    {
        await Load();
        await Server.WaitPost(() =>
        {
            var user = Creature(0);
            var spell = SEntMan.SpawnAttachedTo("CFGrease", _map.Local(0, 0));
            var aim = SEntMan.System<SharedTransformSystem>().ToMapCoordinates(_map.Local(3, 0));
            SEntMan.System<CFEffectSystem>().ResolveArea(spell, user, aim);
        });

        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            var fills = SEntMan.System<CFAreaFillSystem>();
            Assert.That(fills.Holds(PuddleAt(3)), "The puddle there is the spell's.");
        });
    }

    [Test]
    public async Task AFlyerIsOverIt()
    {
        await Load();
        EntityUid flyer = default;
        await Server.WaitPost(() =>
        {
            Spill(1, Acid, 45);
            flyer = Creature(1, id: "CFSurfaceTestFlyer");
        });

        await RunSeconds(1f);
        await Server.WaitAssertion(() => Assert.That(Hp(flyer), Is.EqualTo(100)));
    }

    [Test]
    public async Task AGustPutsTheFloorOut()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var bird = Creature(0);
            Spill(1, Grease, 30);
            Touch(1, "Fire");
            Assert.That(Burning(1));
            var gust = new CFGustEvent(10);
            SEntMan.EventBus.RaiseLocalEvent(bird, ref gust);
            Assert.That(Burning(1), Is.False);
        });
    }

    [Test]
    public async Task ACriticalCutBleedsOnTheFloor()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var user = Creature(0);
            var cut = Creature(1);
            var nicked = Creature(2);
            var bruised = Creature(3);
            Raise(cut, "Slashing", true);
            Raise(nicked, "Slashing", false);
            Raise(bruised, "Bludgeoning", true);
            Assert.Multiple(() =>
            {
                Assert.That(Amount(1, Blood), Is.EqualTo(5f).Within(0.1f));
                Assert.That(Amount(2, Blood), Is.Zero);
                Assert.That(Amount(3, Blood), Is.Zero);
            });

            void Raise(EntityUid target, string type, bool critical)
            {
                var ev = new CFDamagedEvent(user, 5, type, critical);
                SEntMan.EventBus.RaiseLocalEvent(target, ref ev);
            }
        });
    }

    [Test]
    public async Task DroppingToZeroLeavesAPoolThatDoesNotFloodTheRoom()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var user = Creature(0);
            var effects = SEntMan.System<CFEffectSystem>();
            effects.DealDamage(user, Creature(2), 200, "Bludgeoning", critical: false);
            Assert.That(Amount(2, Blood), Is.EqualTo(15f).Within(0.1f));

            for (var i = 0; i < 4; i++)
            {
                effects.DealDamage(user, Creature(2), 200, "Bludgeoning", critical: false);
            }

            Assert.That(Amount(2, Blood), Is.InRange(20f, 45f));
        });
    }

    /// <summary>A surface that names a liquid nobody has would silently do nothing.</summary>
    [Test]
    public async Task EverySurfaceLiquidIsALiquid()
    {
        await Server.WaitAssertion(() =>
        {
            foreach (var liquid in SProtoMan.EnumeratePrototypes<CFSurfaceLiquidPrototype>())
            {
                Assert.That(SProtoMan.HasIndex<ReagentPrototype>(liquid.ID), liquid.ID);
                if (liquid.FreezesInto is { } ice)
                    Assert.That(SProtoMan.Index<CFSurfaceLiquidPrototype>(ice.Id).MeltsInto, Is.Not.Null, $"{liquid.ID} never thaws.");
            }
        });
    }
}
