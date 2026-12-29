using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Quests;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Quests;

/// <summary>The walk quest hints follow: round walls, to the nearest goal by walking.</summary>
[TestFixture]
[TestOf(typeof(CFQuestRouteSystem))]
public sealed class CFQuestRouteTest : GameTest
{
    private static readonly Box2i Footprint = new(-3, -3, 3, 3);

    public override PoolSettings PoolSettings => new() { Connected = false };

    private CFDevMap _map = default!;

    private CFQuestRouteSystem Route => SEntMan.System<CFQuestRouteSystem>();

    /// <summary>The arena has no open floor this large, so whatever stands on the footprint is taken off it.</summary>
    private async Task Arena()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitPost(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var grid = SEntMan.GetComponent<MapGridComponent>(_map.Grid);
            for (var x = Footprint.Left; x < Footprint.Right; x++)
            {
                for (var y = Footprint.Bottom; y < Footprint.Top; y++)
                {
                    var anchored = maps.GetAnchoredEntities(_map.Grid, grid, _map.Origin + new Vector2i(x, y));
                    var doomed = new List<EntityUid>();
                    while (anchored.MoveNext(out var uid))
                    {
                        doomed.Add(uid.Value);
                    }

                    foreach (var uid in doomed)
                    {
                        SEntMan.DeleteEntity(uid);
                    }
                }
            }
        });
    }

    private void Wall(int x, int y)
    {
        SEntMan.SpawnAttachedTo("WallSolid", _map.Local(x, y));
    }

    [Test]
    [TestCase("FloorChasmEntity")]
    [TestCase("FloorLavaEntity")]
    public async Task ARouteNeverCrossesDangerousFloor(string danger)
    {
        await Arena();
        await Server.WaitAssertion(() =>
        {
            for (var y = -1; y <= 1; y++)
            {
                SEntMan.SpawnAttachedTo(danger, _map.Local(0, y));
            }

            var route = Route.Find(_map.Local(-2, 0), new List<EntityCoordinates> { _map.Local(2, 0) }, 100, out _);
            Assert.That(route, Is.Not.Null);
            foreach (var step in route!)
            {
                var tile = step.Tile - _map.Origin;
                Assert.That(tile.X == 0 && tile.Y >= -1 && tile.Y <= 1, Is.False, $"Step on {danger} at {tile}.");
            }
        });
    }

    /// <summary>A plank bridge lies on the chasm tile it spans, and is walked over like any floor.</summary>
    [Test]
    public async Task ARouteCrossesABridgeOverAChasm()
    {
        await Arena();
        await Server.WaitAssertion(() =>
        {
            for (var y = -1; y <= 1; y++)
            {
                SEntMan.SpawnAttachedTo("FloorChasmEntity", _map.Local(0, y));
            }

            SEntMan.SpawnAttachedTo("CFBridgeWooden", _map.Local(0, 0));
            var route = Route.Find(_map.Local(-2, 0), new List<EntityCoordinates> { _map.Local(2, 0) }, 100, out _);
            Assert.That(route, Is.Not.Null);
            Assert.That(route!.Select(step => step.Tile - _map.Origin), Does.Contain(new Vector2i(0, 0)));
        });
    }

    [Test]
    public async Task ARouteGoesRoundAWall()
    {
        await Arena();
        await Server.WaitAssertion(() =>
        {
            for (var y = -1; y <= 1; y++)
            {
                Wall(0, y);
            }

            var route = Route.Find(_map.Local(-2, 0), new List<EntityCoordinates> { _map.Local(2, 0) }, 100, out var goal);
            Assert.That(route, Is.Not.Null);
            Assert.That(goal, Is.EqualTo(0));
            Assert.That(route!, Has.Count.GreaterThan(5));
            foreach (var step in route)
            {
                var tile = step.Tile - _map.Origin;
                Assert.That(tile.X == 0 && tile.Y >= -1 && tile.Y <= 1, Is.False, $"Step on a wall at {tile}.");
            }

            var last = route[^1].Tile - _map.Origin;
            Assert.That(Math.Abs(last.X - 2) + Math.Abs(last.Y), Is.LessThanOrEqualTo(1));
        });
    }

    [Test]
    public async Task AWalledInGoalHasNoRoute()
    {
        await Arena();
        await Server.WaitAssertion(() =>
        {
            for (var x = -1; x <= 1; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    if (x != 0 || y != 0)
                        Wall(1 + x, y);
                }
            }

            var route = Route.Find(_map.Local(-2, 0), new List<EntityCoordinates> { _map.Local(1, 0) }, 60, out var goal);
            Assert.That(route, Is.Null);
            Assert.That(goal, Is.EqualTo(-1));
        });
    }

    [Test]
    public async Task TheNearestGoalByWalkingWins()
    {
        await Arena();
        await Server.WaitAssertion(() =>
        {
            for (var y = -2; y <= 2; y++)
            {
                Wall(0, y);
            }

            // Both are 2 tiles away as the crow flies; the first is behind the wall.
            var goals = new List<EntityCoordinates> { _map.Local(1, 0), _map.Local(-1, -2) };
            var route = Route.Find(_map.Local(-1, 0), goals, 100, out var goal);
            Assert.That(route, Is.Not.Null);
            Assert.That(goal, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task ARouteDoesNotCrossTheBackOfAStair()
    {
        await Arena();
        await Server.WaitAssertion(() =>
        {
            // It climbs north: its top edge is a thin wall on its own level.
            SEntMan.SpawnAttachedTo("CFZLevelStairsStone", _map.Local(0, 0));
            var route = Route.Find(_map.Local(0, 0), new List<EntityCoordinates> { _map.Local(0, 2) }, 100, out _);
            Assert.That(route, Is.Not.Null);
            Assert.That(route![1].Tile - _map.Origin, Is.Not.EqualTo(new Vector2i(0, 1)));
        });
    }
}
