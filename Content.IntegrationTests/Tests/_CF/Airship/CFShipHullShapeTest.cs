using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.CF.Airship;
using Content.Shared.CF.Airship;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Airship;

/// <summary>
/// The shape of an airship's hull, worked out from its floor. The ships are drawn bow up, A for deck, as they lie in the
/// map files. There is no game here: a headless client never draws.
/// </summary>
[TestFixture]
[TestOf(typeof(CFShipHullShape))]
public sealed class CFShipHullShapeTest
{
    private static readonly string[] Small =
    {
        "...A...",
        "..AAA..",
        "..AAA..",
        "..AAA..",
        ".AAAAA.",
        ".AAAAA.",
        "..AAA..",
        "..AAA..",
        "..AAA..",
    };

    private static readonly string[] Twin =
    {
        ".A.....A.",
        "AAA...AAA",
        "AAA...AAA",
        "AAAAAAAAA",
        "AAAAAAAAA",
        "AAA...AAA",
        "AAA...AAA",
        "AAA...AAA",
    };

    private static readonly string[] Lopsided =
    {
        "..A......",
        ".AAA.....",
        ".AAAAA...",
        ".AAAAAAA.",
        ".AAAAAAA.",
        ".AAAAA...",
        ".AAA.....",
    };

    private static readonly string[] Tanker = Enumerable.Repeat("AAAAAAAAAAA", 16).ToArray();

    private static readonly string[][] Ships = { new[] { "A" }, Small, Twin, Lopsided, Tanker };

    private static HashSet<Vector2i> Floor(string[] ship)
    {
        var floor = new HashSet<Vector2i>();
        for (var y = 0; y < ship.Length; y++)
        {
            for (var x = 0; x < ship[y].Length; x++)
            {
                if (ship[y][x] == 'A')
                    floor.Add(new Vector2i(x, ship.Length - 1 - y));
            }
        }

        return floor;
    }

    private static CFShipHullShape Only(IEnumerable<Vector2i> floor)
    {
        var shapes = CFShipHullShape.Build(floor, new CFShipHullPrototype());
        Assert.That(shapes, Has.Count.EqualTo(1), "The ship is one piece.");
        return shapes[0];
    }

    private static bool Inside(Vector2[] outline, Vector2 at)
    {
        var inside = false;
        for (var i = 0; i < outline.Length; i++)
        {
            var (a, b) = (outline[i], outline[(i + 1) % outline.Length]);
            if (a.Y > at.Y != b.Y > at.Y && at.X < a.X + (at.Y - a.Y) / (b.Y - a.Y) * (b.X - a.X))
                inside = !inside;
        }

        return inside;
    }

    /// <summary>Rounding the corners never leaves a piece of floor hanging outside the ship.</summary>
    [Test]
    public void EveryFloorTileIsInsideTheOutline([ValueSource(nameof(Ships))] string[] ship)
    {
        var floor = Floor(ship);
        var shape = Only(floor);
        Assert.Multiple(() =>
        {
            foreach (var tile in floor)
            {
                foreach (var corner in new[] { new Vector2(0.01f, 0.01f), new Vector2(0.99f, 0.01f), new Vector2(0.99f, 0.99f), new Vector2(0.01f, 0.99f) })
                {
                    Assert.That(Inside(shape.Points, tile + corner), $"The corner {corner} of {tile} is inside.");
                }
            }
        });
    }

    /// <summary>
    /// The outline is the rim's width out from the floor, and a quarter of the corner rounding more where it bends across
    /// an inner corner, so nobody takes it for deck.
    /// </summary>
    [Test]
    public void TheOutlineKeepsCloseToTheFloor([ValueSource(nameof(Ships))] string[] ship)
    {
        var floor = Floor(ship);
        var limit = CFShipHullShape.RimWidth + new CFShipHullPrototype().CornerRound / 4f + 0.01f;
        foreach (var point in Only(floor).Points)
        {
            var away = floor.Min(tile => Vector2.Distance(point, Vector2.Clamp(point, tile, tile + Vector2.One)));
            Assert.That(away * 32f, Is.LessThan(limit), $"{point} is close to the floor.");
        }
    }

    /// <summary>
    /// The tiles and the fills in the inner corners cover all there is inside the rim. A sliver left out shows the sky.
    /// </summary>
    [Test]
    public void NothingIsLeftOpenInsideTheRim([ValueSource(nameof(Ships))] string[] ship)
    {
        var floor = Floor(ship);
        var shape = Only(floor);
        var open = 0f;
        for (var i = 0; i < shape.RimInner.Length; i++)
        {
            var (a, b) = (shape.RimInner[i], shape.RimInner[(i + 1) % shape.RimInner.Length]);
            open += (a.X * b.Y - a.Y * b.X) / 2f;
        }

        // What the rounded outer corners cut off the tiles counts the other way, so those are measured by the points.
        var filled = shape.Fills.Sum(f => MathF.Abs((f.B.X - f.A.X) * (f.C.Y - f.A.Y) - (f.B.Y - f.A.Y) * (f.C.X - f.A.X)) / 2f);
        var cut = 0f;
        foreach (var tile in floor)
        {
            const int steps = 64;
            for (var x = 0; x < steps; x++)
            {
                for (var y = 0; y < steps; y++)
                {
                    if (!Inside(shape.RimInner, new Vector2(tile.X + (x + 0.5f) / steps, tile.Y + (y + 0.5f) / steps)))
                        cut += 1f / (steps * steps);
                }
            }
        }

        Assert.That(floor.Count - cut + filled, Is.EqualTo(open).Within(0.01f * ship.Length));
    }

    [Test]
    public void TheOutlineRunsCounterclockwiseInPiecesOfOnePlankVariant([ValueSource(nameof(Ships))] string[] ship)
    {
        var shape = Only(Floor(ship));
        var area = 0f;
        Assert.Multiple(() =>
        {
            for (var i = 0; i < shape.Points.Length; i++)
            {
                var (a, b) = (shape.Points[i], shape.Points[(i + 1) % shape.Points.Length]);
                area += a.X * b.Y - a.Y * b.X;
                Assert.That(shape.Along[i + 1], Is.GreaterThan(shape.Along[i]), "Each point is further along.");

                var sheet = MathF.Floor(shape.Along[i] / 32f + 0.01f);
                Assert.That(shape.Along[i + 1], Is.LessThan((sheet + 1f) * 32f + 0.35f), "No piece runs into the next variant.");
            }
        });

        Assert.That(area, Is.GreaterThan(0f), "The floor is on the left all the way round.");
    }

    /// <summary>The user's numbers for a small ship, and the tanker's at the other end.</summary>
    [Test]
    [TestCase(3, 0f, 60f, 10f, 0.8f, 0.6f)]
    [TestCase(5, 0f, 60f, 10f, 0.8f, 0.6f)]
    [TestCase(8, 0.7071f, 51f, 19.025f, 0.5f, 0.405f)]
    [TestCase(11, 1f, 42f, 23.1f, 0.2f, 0.21f)]
    [TestCase(20, 1f, 42f, 23.1f, 0.2f, 0.21f)]
    public void AWiderShipIsShallowerFlatterAndRounder(int beam, float round, float depth, float wall, float taper, float rise)
    {
        var section = CFShipHullSection.For(beam, new CFShipHullPrototype());
        Assert.Multiple(() =>
        {
            Assert.That(section.Round, Is.EqualTo(round).Within(0.01f));
            Assert.That(section.Depth, Is.EqualTo(depth).Within(0.1f));
            Assert.That(section.Wall, Is.EqualTo(wall).Within(0.1f));
            Assert.That(section.Taper, Is.EqualTo(taper).Within(0.01f));
            Assert.That(section.Rise, Is.EqualTo(rise).Within(0.01f));
        });
    }

    [Test]
    public void ATwinHullIsAsDeepAsOneOfItsHullsIsWide()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Only(Floor(Small)).Beam, Is.EqualTo(5));
            Assert.That(Only(Floor(Twin)).Beam, Is.EqualTo(3));
            Assert.That(Only(Floor(Tanker)).Beam, Is.EqualTo(11));
        });
    }

    [Test]
    public void AHoleInTheDeckChangesNothing()
    {
        var floor = Floor(Tanker);
        var whole = Only(floor);
        floor.Remove(new Vector2i(5, 8));
        floor.Remove(new Vector2i(6, 8));
        // Two holes that touch at a corner.
        floor.Remove(new Vector2i(2, 2));
        floor.Remove(new Vector2i(3, 3));
        var holed = Only(floor);

        Assert.That(holed.Beam, Is.EqualTo(whole.Beam));
        Assert.That(Bounds(holed), Is.EqualTo(Bounds(whole)));
        Assert.That(holed.Along[^1], Is.EqualTo(whole.Along[^1]).Within(1f));
    }

    private static Box2 Bounds(CFShipHullShape shape)
    {
        return new Box2(MathF.Round(shape.Points.Min(p => p.X), 2), MathF.Round(shape.Points.Min(p => p.Y), 2),
            MathF.Round(shape.Points.Max(p => p.X), 2), MathF.Round(shape.Points.Max(p => p.Y), 2));
    }

    /// <summary>A plank knocked out of the stern does not turn a tanker into a twin hull with two V keels.</summary>
    [Test]
    public void ANotchInTheSternKeepsTheBottomFlat()
    {
        var floor = Floor(Tanker);
        floor.Remove(new Vector2i(5, 0));
        Assert.That(Only(floor).Beam, Is.EqualTo(11));
    }

    [Test]
    public void PiecesThatDoNotTouchByAnEdgeHaveHullsOfTheirOwn()
    {
        var hull = new CFShipHullPrototype();
        var corner = CFShipHullShape.Build(new[] { new Vector2i(0, 0), new Vector2i(1, 1) }, hull);
        var apart = CFShipHullShape.Build(new[] { new Vector2i(0, 0), new Vector2i(-7, 3), new Vector2i(-7, 4) }, hull);
        Assert.Multiple(() =>
        {
            Assert.That(corner, Has.Count.EqualTo(2));
            Assert.That(apart, Has.Count.EqualTo(2));
            Assert.That(CFShipHullShape.Build(Array.Empty<Vector2i>(), hull), Is.Empty);
        });
    }

    /// <summary>
    /// From every side something of the hull is seen, it hangs no further than the keel is deep, and only faces turned to
    /// the viewer are drawn, which keeps a hole in the deck open to the level below.
    /// </summary>
    [Test]
    public void AHullHangsDownTheScreenFromEveryAngle([ValueSource(nameof(Ships))] string[] ship)
    {
        var shapes = CFShipHullShape.Build(Floor(ship), new CFShipHullPrototype());
        var mesh = new CFShipHullMesh();
        Assert.Multiple(() =>
        {
            for (var turn = 0; turn < 16; turn++)
            {
                var down = new Angle(Math.Tau * turn / 16).RotateVec(new Vector2(0f, -1f));
                mesh.Build(shapes, down);
                Assert.That(mesh.Indices, Is.Not.Empty, $"Turn {turn} shows the hull.");
                Assert.That(mesh.Indices.Count % 3, Is.Zero);

                var deck = shapes[0].Points.Max(p => Vector2.Dot(p, down));
                var lowest = mesh.Vertices.Max(v => Vector2.Dot(v.Position, down));
                Assert.That(lowest, Is.GreaterThan(deck + 0.2f), $"Turn {turn}: it shows below the deck.");
                Assert.That(lowest, Is.LessThan(deck + shapes[0].Section.Depth / 32f + 0.01f), $"Turn {turn}: no deeper than the keel.");

                foreach (var vertex in mesh.Vertices)
                {
                    Assert.That(vertex.UV.X, Is.InRange(0f, 1f));
                    Assert.That(vertex.UV.Y, Is.InRange(0f, 1f));
                    Assert.That(vertex.Color.R, Is.GreaterThan(0f));
                }

                for (var i = 0; i < mesh.Vertices.Count; i += 4)
                {
                    var ac = mesh.Vertices[i + 2].Position - mesh.Vertices[i].Position;
                    var bd = mesh.Vertices[i + 3].Position - mesh.Vertices[i + 1].Position;
                    Assert.That(ac.X * bd.Y - ac.Y * bd.X, Is.LessThan(0f));
                }
            }
        });
    }

    /// <summary>The way down the screen follows both the camera and the ship.</summary>
    [Test]
    public void DownTheScreenTurnsWithTheShipAndTheCamera()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Vector2.Distance(CFShipHullOverlay.ScreenDown(Angle.Zero, Angle.Zero), new Vector2(0, -1)), Is.LessThan(0.001f));
            // A ship turned a quarter left has its own west at the bottom of the screen.
            Assert.That(Vector2.Distance(CFShipHullOverlay.ScreenDown(Angle.Zero, Angle.FromDegrees(90)), new Vector2(-1, 0)), Is.LessThan(0.001f));
            // Aboard, the camera undoes the ship's turn.
            Assert.That(Vector2.Distance(CFShipHullOverlay.ScreenDown(Angle.FromDegrees(-37), Angle.FromDegrees(37)), new Vector2(0, -1)), Is.LessThan(0.001f));
        });
    }
}
