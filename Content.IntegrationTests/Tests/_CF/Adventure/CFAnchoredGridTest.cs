using Content.Shared.CF.Adventure;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Adventure;
using Content.Server.Shuttles.Events;
using Content.Server.Shuttles.Systems;
using Content.Shared.Maps;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests.CF.Adventure;

/// <summary>
/// A grid that is part of the world (an island, a castle level, a sky ruin) is static: a ship that rams it stops
/// against it and does not shove it away, and FTL setting it down does not loosen it.
/// </summary>
[TestFixture]
[TestOf(typeof(CFAnchoredGridSystem))]
public sealed class CFAnchoredGridTest : GameTest
{
    private SharedMapSystem Maps => SEntMan.System<SharedMapSystem>();

    /// <summary>A grid with floor on tiles from <paramref name="from"/> to <paramref name="to"/> each way.</summary>
    private Entity<MapGridComponent> Grid(MapId map, int from, int to, Vector2 at)
    {
        var grid = Maps.CreateGridEntity(map);
        SEntMan.System<SharedTransformSystem>().SetWorldPosition(grid, at);
        var plating = Server.ResolveDependency<ITileDefinitionManager>()["Plating"];
        for (var x = from; x <= to; x++)
        {
            for (var y = from; y <= to; y++)
            {
                Maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), new Tile(plating.TileId));
            }
        }

        return grid;
    }

    [Test]
    public async Task ARammingShipStopsAgainstAnAnchoredGrid()
    {
        EntityUid island = default, ship = default;

        await Server.WaitPost(() =>
        {
            Maps.CreateMap(out var map);

            // The island covers x from -4 to 5, the ship x from its origin - 1 to its origin + 2.
            island = Grid(map, -4, 4, Vector2.Zero);
            SEntMan.System<CFAnchoredGridSystem>().Anchor(island);

            ship = Grid(map, -1, 1, new Vector2(-10f, 0f));
            SEntMan.System<SharedPhysicsSystem>().SetLinearVelocity(ship, new Vector2(10f, 0f));
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(island).BodyType, Is.EqualTo(BodyType.Static), "The island is static.");
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(ship).BodyType, Is.EqualTo(BodyType.Dynamic), "A ship is not.");
        });

        // The ship's furthest point east, checked as it goes, since it may bounce back.
        var furthest = float.MinValue;
        for (var i = 0; i < 12; i++)
        {
            await Pair.RunTicksSync(5);
            await Server.WaitPost(() =>
            {
                var x = SEntMan.System<SharedTransformSystem>().GetWorldPosition(ship).X;
                furthest = MathF.Max(furthest, x);
            });
        }

        await Server.WaitAssertion(() =>
        {
            var xforms = SEntMan.System<SharedTransformSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(xforms.GetWorldPosition(island).Length(), Is.LessThan(0.01f), "The island did not move.");
                Assert.That(MathF.Abs((float) xforms.GetWorldRotation(island).Theta), Is.LessThan(0.001f), "Nor turn.");
                Assert.That(furthest, Is.GreaterThan(-9f), "The ship flew at the island.");
                Assert.That(furthest, Is.LessThan(-5.7f), "And stopped against it, not inside it.");
            });
        });
    }

    [Test]
    public async Task FtlDoesNotLoosenAnAnchoredGrid()
    {
        await Server.WaitAssertion(() =>
        {
            var mapUid = Maps.CreateMap(out var map);
            var island = Grid(map, -2, 2, Vector2.Zero);
            SEntMan.System<CFAnchoredGridSystem>().Anchor(island);

            // Stock switches a shuttle back on as FTL sets it down over open sky.
            SEntMan.System<ShuttleSystem>().Enable(island);
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(island).BodyType, Is.EqualTo(BodyType.Dynamic));

            var ev = new FTLCompletedEvent(island, mapUid);
            SEntMan.EventBus.RaiseLocalEvent(island.Owner, ref ev, true);
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(island).BodyType, Is.EqualTo(BodyType.Static),
                "The anchor holds again once FTL is done.");
        });
    }

    /// <summary>
    /// A ship that rams a level hard breaks none of its tiles, and the level does not split: a roof that does not
    /// touch the rest of its grid once drifted off as a grid of its own.
    /// </summary>
    [Test]
    public async Task AHardRamBreaksNothingAndSplitsNothingOff()
    {
        EntityUid level = default, ship = default;
        MapId map = default;
        var tilesBefore = 0;

        await Server.WaitPost(() =>
        {
            Maps.CreateMap(out map);

            // A floor, and apart from it a strip of roof, on one grid, as a castle level has them.
            level = Grid(map, -2, 2, Vector2.Zero);
            var grid = SEntMan.GetComponent<MapGridComponent>(level);
            var plating = Server.ResolveDependency<ITileDefinitionManager>()["Plating"];
            for (var y = -2; y <= 2; y++)
            {
                Maps.SetTile(level, grid, new Vector2i(-6, y), new Tile(plating.TileId));
            }

            SEntMan.System<CFAnchoredGridSystem>().Anchor(level);
            tilesBefore = Maps.GetAllTiles(level, grid).Count();

            // A ship much heavier than the strip comes at it from the west, fast.
            ship = Grid(map, -4, 4, new Vector2(-24f, 0f));
            SEntMan.System<SharedPhysicsSystem>().SetLinearVelocity(ship, new Vector2(40f, 0f));
        });

        await Pair.RunTicksSync(60);

        var tilesAfterRam = 0;
        await Server.WaitPost(() =>
        {
            var grid = SEntMan.GetComponent<MapGridComponent>(level);
            tilesAfterRam = Maps.GetAllTiles(level, grid).Count();

            // A tile broken all the same, by a heavier ship or a bomb, sets off stock's check for a split.
            Maps.SetTile(level, grid, new Vector2i(2, 2), Tile.Empty);
        });

        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var grid = SEntMan.GetComponent<MapGridComponent>(level);
            Assert.Multiple(() =>
            {
                Assert.That(grid.CanSplit, Is.False, "An anchored grid never splits.");
                Assert.That(tilesAfterRam, Is.EqualTo(tilesBefore), "The ram broke no tile of it.");
                // The ship may break apart; a piece of the level would be anchored, by the split handler.
                Assert.That(Maps.GetAllGrids(map).Count(g => SEntMan.HasComponent<CFAnchoredGridComponent>(g)),
                    Is.EqualTo(1), "Nothing split off the level.");
                Assert.That(SEntMan.System<SharedTransformSystem>().GetWorldPosition(level).Length(), Is.LessThan(0.01f), "It did not move.");
            });
        });
    }
}
