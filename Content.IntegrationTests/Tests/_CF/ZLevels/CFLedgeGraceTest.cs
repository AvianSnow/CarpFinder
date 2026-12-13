using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.ZLevels.Core;
using Content.Shared.CF.ZLevels.Ledge;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.ZLevels;

/// <summary>
/// A creature over an opening to the level below hangs at floor height for a second before it falls, so it can
/// get across or back, and then spends its reaction on Grab an Edge. Items fall at once, and a Flying creature never.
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

    /// <summary>Two levels with a hole at the middle of the upper one, and a creature stepped into it.</summary>
    private async Task<(MapId Low, MapId High, EntityUid Creature)> IntoTheHole(string proto, bool knockedOut = false)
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
            creature = SEntMan.SpawnAtPosition(proto, At(high, 3, 3));
            if (knockedOut)
                SEntMan.System<MobStateSystem>().ChangeMobState(creature, MobState.Critical);

            SEntMan.System<SharedTransformSystem>().SetCoordinates(creature, At(high, 0, 0));
            SEntMan.System<SharedPhysicsSystem>().WakeBody(creature);
        });

        return (low, high, creature);
    }

    [Test]
    public async Task ACreatureHangsOverAHoleBeforeItFalls()
    {
        var (low, high, faller) = await IntoTheHole("CFLedgeTestFaller");

        await Seconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(faller), Is.EqualTo(high), "For a second it stays on its level.");
            Assert.That(SEntMan.HasComponent<CFLedgeGraceComponent>(faller), "It is on its grace.");
        });

        await Seconds(3f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(faller), Is.EqualTo(low), "Once the grace is over and the grab fails, it falls.");
        });
    }

    [Test]
    public async Task GettingBackOntoFloorEndsTheGrace()
    {
        var (_, high, faller) = await IntoTheHole("CFLedgeTestFaller");

        await Seconds(0.5f);
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedTransformSystem>().SetCoordinates(faller, At(high, 1, 0));
        });

        await Seconds(3f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(faller), Is.EqualTo(high), "Back on floor it never falls.");
            Assert.That(SEntMan.GetComponent<Content.Shared.CF.Combat.CFCombatantComponent>(faller).CurrentHp,
                Is.EqualTo(500), "It never dropped a level, so it took no fall damage.");
            Assert.That(SEntMan.HasComponent<CFLedgeGraceComponent>(faller), Is.False, "And the grace is over.");
        });
    }

    [Test]
    public async Task GrabbingTheEdgePullsItOntoTheFloor()
    {
        var (_, high, catcher) = await IntoTheHole("CFLedgeTestCatcher");

        await Seconds(4f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(catcher), Is.EqualTo(high), "A successful Reflex save keeps it on its level.");
            var grid = GridOf(high);
            var tile = Maps.LocalToTile(grid.Owner, grid.Comp, SEntMan.GetComponent<TransformComponent>(catcher).Coordinates);
            Assert.That(tile, Is.Not.EqualTo(Vector2i.Zero), "It is pulled out of the hole onto the floor beside it.");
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
        });
    }

    [Test]
    public async Task ACreatureThatCannotActFallsAtOnce()
    {
        var (low, _, faller) = await IntoTheHole("CFLedgeTestFaller", knockedOut: true);

        await Seconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(faller), Is.EqualTo(low), "Unconscious, it gets no grace.");
        });
    }
}
