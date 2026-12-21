using Content.Client.CF.Airship;
using Content.IntegrationTests.Tests.CF.Adventure;
using System;
using System.Collections.Generic;
using System.Linq;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Airship;

/// <summary>
/// Which cells a climbing airship's floor reaches, edge pieces included, and which edge pieces go where: the engine's
/// rule, so the floor drawn scaled keeps the border its tiles draw on the tiles round them.
/// </summary>
[TestFixture]
[TestOf(typeof(CFAirshipFloorTiles))]
public sealed class CFAirshipFloorTilesTest
{
    private const int Empty = 0;
    private const int Birch = 5;
    private const int Stone = 7;

    private static CFAirshipFloorTiles.TileEdgeInfo? Info(int type) => type switch
    {
        Empty => new CFAirshipFloorTiles.TileEdgeInfo(0, false),
        Birch => new CFAirshipFloorTiles.TileEdgeInfo(101, true),
        Stone => new CFAirshipFloorTiles.TileEdgeInfo(50, true),
        _ => null,
    };

    private static List<CFAirshipFloorTiles.EdgePiece> Pieces(Dictionary<Vector2i, int> floor)
    {
        int TypeAt(Vector2i at) => floor.GetValueOrDefault(at, Empty);
        var cells = new HashSet<Vector2i>();
        CFAirshipFloorTiles.Cells(floor.Keys, TypeAt, cells);
        var pieces = new List<CFAirshipFloorTiles.EdgePiece>();
        CFAirshipFloorTiles.Edges(cells, TypeAt, Info, pieces);
        return pieces;
    }

    [Test]
    public void ALoneTileReachesTheRingRoundIt()
    {
        var floor = new Dictionary<Vector2i, int> { [Vector2i.Zero] = Birch };
        var cells = new HashSet<Vector2i>();
        CFAirshipFloorTiles.Cells(floor.Keys, at => floor.GetValueOrDefault(at, Empty), cells);

        Assert.That(cells, Has.Count.EqualTo(9), "The tile and the eight empty tiles round it, where its edges are drawn.");
    }

    [Test]
    public void ALoneTileDrawsOneEdgePieceOnEachTileRoundIt()
    {
        var pieces = Pieces(new Dictionary<Vector2i, int> { [Vector2i.Zero] = Birch });

        Assert.Multiple(() =>
        {
            Assert.That(pieces, Has.Count.EqualTo(8));
            Assert.That(pieces.Any(p => p.Cell == Vector2i.Zero), Is.False, "Nothing is drawn on the tile itself.");
            Assert.That(pieces, Does.Contain(new CFAirshipFloorTiles.EdgePiece(new Vector2i(-1, 0), Birch, Direction.West)));
            Assert.That(pieces, Does.Contain(new CFAirshipFloorTiles.EdgePiece(new Vector2i(1, 1), Birch, Direction.NorthEast)));
        });
    }

    [Test]
    public void OnlyTheHigherPriorityTileDrawsOverItsNeighbour()
    {
        var pieces = Pieces(new Dictionary<Vector2i, int>
        {
            [Vector2i.Zero] = Birch,
            [new Vector2i(1, 0)] = Stone,
        });

        Assert.Multiple(() =>
        {
            Assert.That(pieces, Does.Contain(new CFAirshipFloorTiles.EdgePiece(new Vector2i(1, 0), Birch, Direction.East)),
                "Birch outranks stone, so its edge lies on the stone.");
            Assert.That(pieces.Any(p => p.Cell == Vector2i.Zero), Is.False, "Stone never draws on the birch.");
        });
    }

    [Test]
    public void TwoTilesOfOneKindDrawNoEdgeBetweenThem()
    {
        var pieces = Pieces(new Dictionary<Vector2i, int>
        {
            [Vector2i.Zero] = Birch,
            [new Vector2i(1, 0)] = Birch,
        });

        Assert.That(pieces.Any(p => p.Cell == Vector2i.Zero || p.Cell == new Vector2i(1, 0)), Is.False);
    }

    [TestCase(Direction.South, 0f)]
    [TestCase(Direction.SouthEast, 0f)]
    [TestCase(Direction.East, 0.5f)]
    [TestCase(Direction.NorthEast, 0.5f)]
    [TestCase(Direction.North, 1f)]
    [TestCase(Direction.NorthWest, 1f)]
    [TestCase(Direction.West, 1.5f)]
    [TestCase(Direction.SouthWest, 1.5f)]
    public void EachEdgePieceIsTurnedAsTheEngineTurnsIt(Direction direction, float halfTurns)
    {
        // The engine keeps every edge image drawn facing south (south-east for a corner) and turns it into place as
        // it loads the tile atlas (ClydeTileDefinitionManager), counterclockwise as the world is seen.
        Assert.That(CFAirshipFloorTiles.EdgeRotation(direction).Theta, Is.EqualTo(halfTurns * MathF.PI).Within(0.0001));
    }
}
