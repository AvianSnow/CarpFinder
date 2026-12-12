using System.Collections.Generic;
using System.Linq;
using Content.Client.CF.Adventure;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Adventure;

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
}
