using System.Collections.Generic;
using System.Numerics;
using Content.Shared.CF.ZLevels.Core;
using Content.Shared.CF.ZLevels.Core.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.ZLevels;

/// <summary>The shape of a ramp, with the numbers of the stairs' prototype. No game runs.</summary>
[TestFixture]
public sealed class CFRampShapeTest
{
    private static CFZLevelHighGroundComponent Ramp(bool corner = false, bool inner = false) => new()
    {
        HeightCurve = new List<float> { 1.05f, 0f },
        Foot = 0.15f,
        Head = 0.52f,
        Corner = corner,
        Inner = inner,
    };

    private static float Height(CFZLevelHighGroundComponent ramp, Direction dir, float x, float y) =>
        CFRampShape.Height(ramp, dir, new Vector2(x, y), out _);

    [Test]
    public void AnEdgeBrushedIsStillThePath()
    {
        var height = CFRampShape.Height(Ramp(), Direction.South, new Vector2(0.5f, 0.15f), out var slow);
        Assert.That(height, Is.Zero);
        Assert.That(slow, Is.Zero);
    }

    /// <summary>A creature's centre stops short of the middle by its own radius: it has to be up a level before that.</summary>
    [Test]
    public void TheMiddleOfARampIsAWholeLevelUp()
    {
        Assert.That(Height(Ramp(), Direction.South, 0.5f, 0.48f), Is.GreaterThan(1f));
    }

    /// <summary>
    /// A corner is unturned when it rises to the north-east. The outside of a bend has a ramp climbing north to its east
    /// and one climbing east to its north. The inside has them to its west and its south.
    /// </summary>
    [Test]
    public void ACornerMeetsTheRampsBesideIt()
    {
        var climbsNorth = Direction.South;
        var climbsEast = Direction.West; // turned a quarter clockwise
        for (var at = 0f; at <= 1f; at += 0.05f)
        {
            Assert.That(Height(Ramp(true), Direction.South, 1f, at), Is.EqualTo(Height(Ramp(), climbsNorth, 0f, at)).Within(0.001f));
            Assert.That(Height(Ramp(true), Direction.South, at, 1f), Is.EqualTo(Height(Ramp(), climbsEast, at, 0f)).Within(0.001f));
            Assert.That(Height(Ramp(true, true), Direction.South, 0f, at), Is.EqualTo(Height(Ramp(), climbsNorth, 1f, at)).Within(0.001f));
            Assert.That(Height(Ramp(true, true), Direction.South, at, 0f), Is.EqualTo(Height(Ramp(), climbsEast, at, 1f)).Within(0.001f));

            // And the outside of a bend starts from the ground on both its low sides.
            Assert.That(Height(Ramp(true), Direction.South, at, 0f), Is.Zero);
            Assert.That(Height(Ramp(true), Direction.South, 0f, at), Is.Zero);
        }
    }

    /// <summary>Turning a piece turns its shape: the same point, turned with it, is as high.</summary>
    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void ATurnedPieceIsTheSameShape(bool corner, bool inner)
    {
        var ramp = Ramp(corner, inner);
        for (var x = 0.05f; x < 1f; x += 0.1f)
        {
            for (var y = 0.05f; y < 1f; y += 0.1f)
            {
                var height = Height(ramp, Direction.South, x, y);
                for (var turns = 1; turns < 4; turns++)
                {
                    var angle = new Angle(turns * System.Math.PI / 2);
                    var turned = angle.RotateVec(new Vector2(x - 0.5f, y - 0.5f)) + new Vector2(0.5f, 0.5f);
                    Assert.That(Height(ramp, angle.GetCardinalDir(), turned.X, turned.Y), Is.EqualTo(height).Within(0.001f),
                        $"({x}, {y}) turned {turns} times");
                }
            }
        }
    }
}
