using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.ZLevels.Core;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Character;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Content.Shared.CF.Terrain;
using Content.Shared.CF.Traits;
using Content.Shared.CF.ZLevels.Ledge;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Flight;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Gravity;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.ZLevels;

/// <summary>
/// An opening in a floor is a hazard: a creature that comes over one rolls a Reflex save at once. On a success it is
/// put back on the floor it came from; on a failure it falls a level, with no time hanging over the drop. A creature
/// in the air crosses with no save, one that cannot act or means to drop falls, and a Flying creature never falls.
/// Reflex is extreme either way, so a natural 1 or 20 cannot change the outcome.
/// </summary>
[TestFixture]
[TestOf(typeof(CFLedgeGraceSystem))]
public sealed class CFLedgeGraceTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFLedgeTestFaller
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 500
    currentHp: 500
    printedReflex: -60
  - type: CFAbilityScore

- type: entity
  parent: CFLedgeTestFaller
  id: CFLedgeTestCatcher
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 500
    currentHp: 500
    printedReflex: 60

- type: entity
  parent: CFLedgeTestFaller
  id: CFLedgeTestFlyer
  components:
  - type: CFTrait
    traits: [ Flying ]

- type: entity
  parent: CFLedgeTestFlyer
  id: CFLedgeAirMover
  components:
  - type: CanMoveInAir
";

    private readonly List<(MapId Map, Entity<MapGridComponent> Grid)> _levels = new();

    private CFZLevelsSystem Levels => SEntMan.System<CFZLevelsSystem>();
    private SharedMapSystem Maps => SEntMan.System<SharedMapSystem>();
    private IGameTiming Timing => Server.ResolveDependency<IGameTiming>();

    private Task Seconds(float seconds) => Pair.RunTicksSync((int) (Timing.TickRate * seconds));

    private MapId Level()
    {
        Maps.CreateMap(out var id);
        var grid = Maps.CreateGridEntity(id);
        var plating = Server.ResolveDependency<ITileDefinitionManager>()["Plating"];
        for (var x = -4; x <= 4; x++)
        {
            for (var y = -4; y <= 4; y++)
            {
                Maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), new Tile(plating.TileId));
            }
        }

        _levels.Add((id, grid));
        return id;
    }

    private void Combine(MapId low, MapId high)
    {
        var network = Levels.CreateMapNetwork();
        Assert.That(Levels.TryAddMapsIntoNetwork(network, new Dictionary<EntityUid, int>
        {
            [Maps.GetMapOrInvalid(low)] = 0,
            [Maps.GetMapOrInvalid(high)] = 1,
        }));
    }

    private Entity<MapGridComponent> GridOf(MapId map) => _levels.Find(l => l.Map == map).Grid;

    private void Open(MapId map, int x, int y)
    {
        var grid = GridOf(map);
        Maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), Tile.Empty);
    }

    private EntityCoordinates At(MapId map, int x, int y)
    {
        var grid = GridOf(map);
        return Maps.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(x, y));
    }

    private MapId MapOf(EntityUid uid) => SEntMan.GetComponent<TransformComponent>(uid).MapID;

    /// <summary>
    /// Two levels with a hole at the middle of the upper one, and a creature stepped into it. With <paramref name="from"/>
    /// it stands on that tile first, long enough for it to be the last floor it stood on. With
    /// <paramref name="openAir"/> the level below has no floor under the hole either.
    /// </summary>
    private async Task<(MapId Low, MapId High, EntityUid Creature)> IntoTheHole(string proto, bool knockedOut = false,
        Vector2i? from = null, bool meansTo = false, bool openAir = false)
    {
        MapId low = default;
        MapId high = default;
        EntityUid creature = default;
        await Server.WaitPost(() =>
        {
            _levels.Clear();
            low = Level();
            high = Level();
            Combine(low, high);
            Open(high, 0, 0);

            // Open air: nothing under the opening on the level below either, as past an island's edge.
            if (openAir)
                Open(low, 0, 0);

            creature = SEntMan.SpawnAtPosition(proto, At(high, 3, 3));
            if (knockedOut)
                SEntMan.System<MobStateSystem>().ChangeMobState(creature, MobState.Critical);

            if (meansTo)
                SEntMan.AddComponent<CFDropOnPurposeComponent>(creature);

            if (from is { } stood)
            {
                SEntMan.System<SharedTransformSystem>().SetCoordinates(creature, At(high, stood.X, stood.Y));
                SEntMan.System<SharedPhysicsSystem>().WakeBody(creature);
            }
        });

        if (from != null)
            await Seconds(0.5f);

        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedTransformSystem>().SetCoordinates(creature, At(high, 0, 0));
            SEntMan.System<SharedPhysicsSystem>().WakeBody(creature);
        });

        return (low, high, creature);
    }

    private Vector2i TileOf(MapId map, EntityUid uid)
    {
        var grid = GridOf(map);
        return Maps.LocalToTile(grid.Owner, grid.Comp, SEntMan.GetComponent<TransformComponent>(uid).Coordinates);
    }

    private int Health(EntityUid uid) => SEntMan.GetComponent<Content.Shared.CF.Combat.CFCombatantComponent>(uid).CurrentHp;

    [Test]
    public async Task AFailedSaveFallsAtOnce()
    {
        var (low, _, faller) = await IntoTheHole("CFLedgeTestFaller");

        // No second hanging over the drop: a few ticks on, the save is rolled and lost.
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(!SEntMan.TryGetComponent(faller, out CFLedgeGraceComponent grace) || grace.Expired,
                "It is falling already, or has landed.");
        });

        await Seconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(faller), Is.EqualTo(low), "It fell a level.");
            Assert.That(Health(faller), Is.LessThan(500), "And took the fall.");
        });
    }

    [Test]
    public async Task ASuccessfulSavePutsItBackOnTheFloor()
    {
        var from = new Vector2i(1, 0);
        var (_, high, catcher) = await IntoTheHole("CFLedgeTestCatcher", from: from);

        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(catcher), Is.EqualTo(high), "A successful Reflex save keeps it on its level.");
            Assert.That(TileOf(high, catcher), Is.EqualTo(from), "It is back on the floor tile it last stood on.");
            Assert.That(SEntMan.HasComponent<CFLedgeGraceComponent>(catcher), Is.False, "Nothing holds it over the drop.");
        });

        await Seconds(2f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(catcher), Is.EqualTo(high), "And there it stays.");
            Assert.That(Health(catcher), Is.EqualTo(500), "It never dropped a level, so it took no fall damage.");
        });
    }

    [Test]
    public async Task WithNoFloorStoodOnItCatchesTheNearest()
    {
        // Set straight into the hole from afar: the last floor it stood on is too far off to be where it came from.
        var (_, high, catcher) = await IntoTheHole("CFLedgeTestCatcher");

        await Seconds(1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(catcher), Is.EqualTo(high), "A successful Reflex save keeps it on its level.");
            var tile = TileOf(high, catcher);
            Assert.That(tile, Is.Not.EqualTo(Vector2i.Zero), "It is out of the hole.");
            Assert.That(System.Math.Max(System.Math.Abs(tile.X), System.Math.Abs(tile.Y)), Is.LessThanOrEqualTo(2), "On floor beside it.");
        });
    }

    private void StepIn(MapId high, EntityUid creature)
    {
        SEntMan.System<SharedTransformSystem>().SetCoordinates(creature, At(high, 0, 0));
        SEntMan.System<SharedPhysicsSystem>().WakeBody(creature);
    }

    private void SetReflex(EntityUid creature, int reflex)
    {
        SEntMan.GetComponent<Content.Shared.CF.Combat.CFCombatantComponent>(creature).PrintedReflex = reflex;
    }

    /// <summary>
    /// A held move key walks a caught creature straight back onto the hole. For a short while after a catch it is
    /// simply held at the edge, with no new roll: one success is not followed by a roll every step until one fails.
    /// </summary>
    [Test]
    public async Task AfterACatchItIsHeldAtTheEdgeForAWhile()
    {
        var from = new Vector2i(1, 0);
        var (low, high, creature) = await IntoTheHole("CFLedgeTestCatcher", from: from);
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() => Assert.That(TileOf(high, creature), Is.EqualTo(from), "Caught and put back."));

        // Any roll from here on would fail: only being held keeps it up.
        await Server.WaitPost(() => SetReflex(creature, -60));
        for (var i = 0; i < 3; i++)
        {
            await Server.WaitPost(() => StepIn(high, creature));
            await Pair.RunTicksSync(5);
            await Server.WaitAssertion(() =>
            {
                Assert.That(MapOf(creature), Is.EqualTo(high), "Steady at the edge, it does not roll again.");
                Assert.That(TileOf(high, creature), Is.EqualTo(from), "It is held back on the floor.");
            });
        }

        // Once it has had time to step away, the hole is a hazard again.
        await Seconds(CFLedgeGraceSystem.SteadySeconds + 0.5f);
        await Server.WaitPost(() => StepIn(high, creature));
        await Seconds(1.5f);
        await Server.WaitAssertion(() => Assert.That(MapOf(creature), Is.EqualTo(low), "Later it rolls again, and this roll fails."));
    }

    /// <summary>The Drop down verb: a creature that says it means to go down makes no save at the next hole, once.</summary>
    [Test]
    public async Task ACreatureThatChoosesToDropGoesDownOnce()
    {
        var from = new Vector2i(1, 0);
        var (low, high, creature) = await IntoTheHole("CFLedgeTestCatcher", from: from);
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() => Assert.That(TileOf(high, creature), Is.EqualTo(from), "It would catch itself every time."));

        await Server.WaitPost(() =>
        {
            Assert.That(SEntMan.System<CFLedgeGraceSystem>().HoleNear(creature), "It stands beside a hole, so the verb is offered.");
            SEntMan.System<CFLedgeGraceSystem>().MeanToDrop(creature);
            StepIn(high, creature);
        });
        await Seconds(1.5f);
        await Server.WaitAssertion(() => Assert.That(MapOf(creature), Is.EqualTo(low), "Meaning to drop, it made no save."));

        // The choice was for that one drop.
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedTransformSystem>().SetCoordinates(creature, At(high, 1, 0));
            SEntMan.System<SharedPhysicsSystem>().WakeBody(creature);
        });
        await Seconds(CFLedgeGraceSystem.SteadySeconds + 0.5f);
        await Server.WaitPost(() => StepIn(high, creature));
        await Seconds(1f);
        await Server.WaitAssertion(() => Assert.That(MapOf(creature), Is.EqualTo(high), "At the next hole it catches itself again."));
    }

    [Test]
    public async Task NoHoleNearNoDropVerb()
    {
        EntityUid creature = default;
        await Server.WaitPost(() =>
        {
            _levels.Clear();
            var low = Level();
            var high = Level();
            Combine(low, high);
            creature = SEntMan.SpawnAtPosition("CFLedgeTestCatcher", At(high, 3, 3));
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() => Assert.That(SEntMan.System<CFLedgeGraceSystem>().HoleNear(creature), Is.False));
    }

    /// <summary>
    /// Past an island's edge or a flying ship's deck there is no floor on the level below: that is open air, not a
    /// hole in a floor. There the creature hangs a second and then tries Grab an Edge, as before the hazard came.
    /// </summary>
    [Test]
    public async Task OverOpenAirItHangsASecondThenGrabsAnEdge()
    {
        var (_, high, catcher) = await IntoTheHole("CFLedgeTestCatcher", openAir: true);

        await Seconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(catcher), Is.EqualTo(high));
            Assert.That(TileOf(high, catcher), Is.EqualTo(Vector2i.Zero), "Half a second in, it still hangs over the drop: no roll yet.");
            Assert.That(SEntMan.TryGetComponent(catcher, out CFLedgeGraceComponent grace) && !grace.Expired, "Held up for its second.");
        });

        await Seconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(catcher), Is.EqualTo(high), "Then Grab an Edge, which it makes.");
            Assert.That(TileOf(high, catcher), Is.Not.EqualTo(Vector2i.Zero), "It is on the floor beside the drop.");
            Assert.That(SEntMan.HasComponent<CFLedgeGraceComponent>(catcher), Is.False);
        });
    }

    [Test]
    public async Task OverOpenAirAFailedGrabFallsAfterTheSecond()
    {
        var (low, high, faller) = await IntoTheHole("CFLedgeTestFaller", openAir: true);

        await Seconds(0.5f);
        await Server.WaitAssertion(() => Assert.That(MapOf(faller), Is.EqualTo(high), "It has its second over open air, even with no hope of the grab."));

        await Seconds(2.5f);
        await Server.WaitAssertion(() => Assert.That(MapOf(faller), Is.EqualTo(low), "Then it fails Grab an Edge and falls."));
    }

    [Test]
    public async Task ArrestPreservesTheReactionOnAShortDropAndProtectsTheCreatureBelow()
    {
        await Server.WaitAssertion(() =>
        {
            _levels.Clear();
            var tile = At(Level(), 0, 0);
            var user = SEntMan.SpawnAttachedTo("CFLedgeTestFlyer", tile);
            var below = SEntMan.SpawnAttachedTo("CFLedgeTestFaller", tile);
            SetReflex(user, 60);
            var options = SEntMan.EnsureComponent<CFCombatOptionsComponent>(user);
            var step = new CFZLevelHitEvent(1f);
            SEntMan.EventBus.RaiseLocalEvent(user, ref step);
            Assert.That(options.ReactionSpent, Is.Zero);

            var impact = new CFZLevelHitEvent(10f);
            SEntMan.EventBus.RaiseLocalEvent(user, ref impact);
            Assert.That(options.ReactionSpent, Is.EqualTo(CFReactions.Edge));
            Assert.That(Health(below), Is.EqualTo(500));

            SEntMan.EventBus.RaiseLocalEvent(user, ref impact);
            Assert.That(Health(below), Is.LessThan(500));
        });
    }

    [TestCase(60, -60, true, true)]
    [TestCase(-60, 60, true, true)]
    [TestCase(-60, -60, true, false)]
    [TestCase(60, 60, false, false)]
    public async Task ArrestUsesTheBetterCheckOnlyWithFlight(int reflex, int dexterity, bool flies, bool safe)
    {
        await Server.WaitAssertion(() =>
        {
            _levels.Clear();
            var level = Level();
            var user = SEntMan.SpawnAttachedTo(flies ? "CFLedgeTestFlyer" : "CFLedgeTestFaller", At(level, 0, 0));
            SEntMan.GetComponent<CFCombatantComponent>(user).PrintedReflex = reflex;
            SEntMan.GetComponent<CFAbilityScoreComponent>(user).AbilityModifiers[CFAbility.Dexterity] = dexterity;
            var options = SEntMan.EnsureComponent<CFCombatOptionsComponent>(user);
            var before = Health(user);
            var impact = new CFZLevelHitEvent(10f);
            SEntMan.EventBus.RaiseLocalEvent(user, ref impact);
            Assert.That(Health(user) == before, Is.EqualTo(safe));
            Assert.That(options.ReactionSpent, Is.EqualTo(flies ? CFReactions.Edge : 0));
            if (!safe)
                return;

            SEntMan.EventBus.RaiseLocalEvent(user, ref impact);
            Assert.That(Health(user), Is.LessThan(before), "The first landing spent the reaction.");
        });
    }

    [Test]
    public async Task AFlyingCreatureThatIsKnockedOutFalls()
    {
        var (low, high, flyer) = await IntoTheHole("CFLedgeTestFlyer");
        await Seconds(1f);
        await Server.WaitAssertion(() => Assert.That(MapOf(flyer), Is.EqualTo(high), "Flying, it stays up."));

        await Server.WaitPost(() => SEntMan.System<MobStateSystem>().ChangeMobState(flyer, MobState.Critical));
        await Seconds(2f);
        await Server.WaitAssertion(() => Assert.That(MapOf(flyer), Is.EqualTo(low), "Out cold, it flies no more."));
    }

    [TestCase(true, false)]
    [TestCase(true, true)]
    [TestCase(false, false)]
    public async Task SwanDiveThroughAHoleRequiresAnOpenWaterLanding(bool water, bool bridge)
    {
        MapId low = default;
        EntityUid diver = default;
        await Server.WaitPost(() =>
        {
            _levels.Clear();
            low = Level();
            var high = Level();
            Combine(low, high);
            Open(high, 2, 0);
            if (water)
                SEntMan.SpawnAttachedTo("FloorWaterEntity", At(low, 2, 0));
            if (bridge)
                SEntMan.SpawnAttachedTo("CFBridgeWooden", At(low, 2, 0));

            // A high Reflex modifier would normally leave this creature on the upper floor.
            diver = SEntMan.SpawnAtPosition("CFLedgeTestCatcher", At(high, 0, 0));
            SEntMan.System<SharedTransformSystem>().SetWorldRotation(diver, new System.Numerics.Vector2(1f, 0f).ToWorldAngle());
            SEntMan.System<SharedPhysicsSystem>().WakeBody(diver);
            SEntMan.System<CFActivitySystem>().SwanDive(diver);
        });

        await Seconds(3f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(diver), Is.EqualTo(low));
            var walker = SEntMan.GetComponent<CFTerrainWalkerComponent>(diver);
            Assert.That(walker.DiveUntil, Is.EqualTo(System.TimeSpan.Zero));
            Assert.That(Health(diver), Is.EqualTo(water && !bridge ? 500 : 495));
            Assert.That(walker.DiveSwimUntil > Timing.CurTime, Is.EqualTo(water && !bridge));
            if (water && !bridge)
                Assert.That(walker.Multiplier, Is.EqualTo(1f));
        });
    }

    [Test]
    public async Task ALeapCrossesWithoutASave()
    {
        MapId high = default;
        EntityUid leaper = default;
        await Server.WaitPost(() =>
        {
            _levels.Clear();
            var low = Level();
            high = Level();
            Combine(low, high);
            Open(high, 1, 0);

            // It would fail any save: only the leap keeps it up.
            leaper = SEntMan.SpawnAtPosition("CFLedgeTestFaller", At(high, 0, 0));
            SEntMan.System<SharedTransformSystem>().SetWorldRotation(leaper, new System.Numerics.Vector2(1f, 0f).ToWorldAngle());
            SEntMan.System<SharedPhysicsSystem>().WakeBody(leaper);
            SEntMan.System<Content.Shared.CF.Actions.CFActivitySystem>().Leap(leaper);
        });

        await Seconds(4f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(leaper), Is.EqualTo(high), "Leaping over a one-tile hole, it lands beyond it on its level.");
            Assert.That(TileOf(high, leaper).X, Is.GreaterThan(1), "Past the hole.");
            Assert.That(Health(leaper), Is.EqualTo(500));
        });
    }

    [Test]
    public async Task LosingTheFlyingTraitResumesTheLedgeCheck()
    {
        var (low, high, flyer) = await IntoTheHole("CFLedgeTestFlyer");
        await Seconds(1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(flyer), Is.EqualTo(high));
            var traits = SEntMan.GetComponent<CFTraitComponent>(flyer);
            traits.Traits.Remove("Flying");
            SEntMan.Dirty(flyer, traits);
        });
        await Seconds(2f);
        await Server.WaitAssertion(() => Assert.That(MapOf(flyer), Is.EqualTo(low)));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task AHoveringCreatureCanSteerOutOfTheHole(bool priorAirMovement)
    {
        var (_, high, flyer) = await IntoTheHole(priorAirMovement ? "CFLedgeAirMover" : "CFLedgeTestFlyer", from: new Vector2i(-1, 0));
        await Seconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            var gravity = SEntMan.EnsureComponent<GravityComponent>(GridOf(high));
            gravity.Inherent = gravity.Enabled = true;
            SEntMan.Dirty(GridOf(high), gravity);
            var mover = SEntMan.GetComponent<InputMoverComponent>(flyer);
            Assert.That(SEntMan.HasComponent<CanMoveInAirComponent>(flyer));
            Assert.That(SEntMan.System<SharedGravitySystem>().IsWeightless(flyer), Is.False);
            SEntMan.EnsureComponent<ActiveInputMoverComponent>(flyer);
            SEntMan.System<SharedMoverController>().SetVelocityDirection((flyer, mover), Direction.East, 0, true);
            SEntMan.System<SharedPhysicsSystem>().WakeBody(flyer);
        });
        await Seconds(0.55f);
        await Server.WaitAssertion(() =>
        {
            var mover = SEntMan.GetComponent<InputMoverComponent>(flyer);
            SEntMan.System<SharedMoverController>().SetVelocityDirection((flyer, mover), Direction.East, 0, false);
            Assert.That(MapOf(flyer), Is.EqualTo(high));
            Assert.That(TileOf(high, flyer).X, Is.GreaterThan(0));
            Assert.That(SEntMan.HasComponent<CFLedgeGraceComponent>(flyer), Is.False);
            Assert.That(SEntMan.HasComponent<CanMoveInAirComponent>(flyer), Is.EqualTo(priorAirMovement));
        });
    }

    [TestCase(CFActivityKind.LeshyGlide, false, 0.5f)]
    [TestCase(CFActivityKind.TripkeeGlide, false, 0.5f)]
    [TestCase(CFActivityKind.TripkeeGlide, true, 1f)]
    public async Task GlidingThroughAnOpeningDescendsAtTheChosenRate(CFActivityKind kind, bool occupied, float levels)
    {
        MapId low = default;
        EntityUid hero = default;
        await Server.WaitPost(() =>
        {
            _levels.Clear();
            low = Level();
            var high = Level();
            Combine(low, high);
            Open(high, 0, 0);
            hero = SEntMan.SpawnAtPosition("CFLedgeTestCatcher", At(high, -1, 0));
            if (occupied)
            {
                var item = SEntMan.SpawnAtPosition("Crowbar", At(high, -1, 0));
                SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(hero, item, checkActionBlocker: false);
            }

            var transform = SEntMan.System<SharedTransformSystem>();
            transform.SetWorldRotation(hero, System.Numerics.Vector2.UnitX.ToWorldAngle());
            SEntMan.System<CFGlideSystem>().Begin(hero, kind);
            transform.SetCoordinates(hero, At(high, 0, 0));
            SEntMan.System<SharedPhysicsSystem>().WakeBody(hero);
        });

        await Seconds(2f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(hero), Is.EqualTo(low));
            var z = SEntMan.GetComponent<CFZPhysicsComponent>(hero);
            Assert.That(z.LocalPosition, Is.EqualTo(1f - levels / 3f).Within(0.08f));
            Assert.That(TileOf(low, hero).X, Is.InRange(1, 2));
            Assert.That(Health(hero), Is.EqualTo(500));
        });
    }

    [Test]
    public async Task AFlyingCreatureNeverFalls()
    {
        var (_, high, flyer) = await IntoTheHole("CFLedgeTestFlyer");

        await Seconds(5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(flyer), Is.EqualTo(high), "A creature with the Flying trait stays up over the hole.");
            Assert.That(TileOf(high, flyer), Is.EqualTo(Vector2i.Zero), "Over the hole itself: it made no save and was not moved.");
        });

        // Back over floor, nothing marks it any more.
        await Server.WaitPost(() => SEntMan.System<SharedTransformSystem>().SetCoordinates(flyer, At(high, 1, 0)));
        await Seconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<CFLedgeGraceComponent>(flyer), Is.False, "Over floor again, the marker is gone.");
        });
    }

    [Test]
    public async Task ACreatureThatCannotActFallsAtOnce()
    {
        // It would pass any save, were it awake to make one.
        var (low, _, sleeper) = await IntoTheHole("CFLedgeTestCatcher", knockedOut: true);

        await Seconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(sleeper), Is.EqualTo(low), "Unconscious, it makes no save.");
        });
    }

    [Test]
    public async Task ACreatureThatMeansToDropMakesNoSave()
    {
        var (low, _, dropper) = await IntoTheHole("CFLedgeTestCatcher", meansTo: true);

        await Seconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(dropper), Is.EqualTo(low), "It meant to go down, so it does not catch itself.");
        });
    }
}
