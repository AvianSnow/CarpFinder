using System.Linq;
using Content.Shared.Maps;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure.Generation;

/// <summary>
/// The pitched roof of a building in a village that has upper levels: a level of its own above the top storey, floored
/// over the footprint, with ramps round its edge that slope up to a flat ridge. Pure, like the rest of the shaper.
/// </summary>
public static partial class CFHouseShaper
{
    /// <summary>
    /// Roofs every building whose material has a roof tile, one storey or three. The roof level is the one above its top
    /// storey, so depth <c>Storeys</c>: 1 for a building of one storey. The whole footprint is floored with the
    /// material's roof tile, the ring of the footprint is ramped, each ramp standing on its own tile and climbing inward,
    /// and what is inside the ring is a flat, walkable ridge. Over a raised building a tile is left out now and then over
    /// a hole in the top storey's floor. Over a building of one storey the roof falls in as its flat roof would have:
    /// mostly within a tile of a fallen wall. A material with no roof tile keeps its flat roof and is left alone. A
    /// building from a plan is roofed tile by tile over its highest floor (<see cref="PlanRoofs"/>).
    /// </summary>
    private static void PitchedRoofs(CFHousesGenerator gen, List<Building> buildings, CFSiteShape shape, System.Random random)
    {
        foreach (var building in buildings)
        {
            if (building.PrefabTag != null)
                continue;

            if (building.PlanId != null)
            {
                PlanRoofs(gen, building, shape, random);
                continue;
            }

            var material = building.Material;
            if (material.RoofTile is not { } floor)
                continue;

            var depth = building.Storeys;
            if (!shape.Levels.TryGetValue(depth, out var roof))
                shape.Levels[depth] = roof = new CFSiteShape { WallIn = false };

            var top = shape.Levels.GetValueOrDefault(depth - 1);
            var box = building.Footprint;
            var ridge = new Box2i(box.Left + 1, box.Bottom + 1, box.Right - 1, box.Top - 1);

            // The footprint's right and top edges are exclusive, as everywhere in the shaper.
            bool InRidge(Vector2i t) => t.X >= ridge.Left && t.X < ridge.Right && t.Y >= ridge.Bottom && t.Y < ridge.Top;

            var tiles = new List<Vector2i>();
            for (var x = box.Left; x < box.Right; x++)
            {
                for (var y = box.Bottom; y < box.Top; y++)
                {
                    tiles.Add(new Vector2i(x, y));
                }
            }

            var rim = LayRoof(gen, building, roof, floor, tiles, InRidge, building, top, random);
            PlaceRoofRamps(gen, material, roof, InRidge, rim, random);
        }
    }

    /// <summary>
    /// Roofs a building from a plan as <see cref="PitchedRoofs"/> roofs any: each tile it covers gets roof on the level
    /// above the highest floor drawn over it, so a shrine's nave is roofed above the ground and its belfry a level higher.
    /// Each such stretch of roof is ramped round its edge, with a flat ridge inside, and loses tiles by the same rules
    /// (<see cref="LayRoof"/>): by a fallen wall over the ground floor, and higher up over a hole in the floor below it.
    /// A hole drawn as <c>v</c> in the top floor counts as such a hole, as the hole a procedural stair arrives through
    /// does.
    /// </summary>
    private static void PlanRoofs(CFHousesGenerator gen, Building building, CFSiteShape shape, System.Random random)
    {
        var material = building.Material;
        if (material.RoofTile is not { } floor)
            return;

        var tops = new Dictionary<Vector2i, int>();
        for (var depth = 0; depth < building.Storeys; depth++)
        {
            var level = depth == 0 ? building : building.Levels.GetValueOrDefault(depth);
            if (level == null)
                continue;

            foreach (var tile in level.Built)
            {
                tops[tile] = depth;
            }
        }

        foreach (var top in tops.Values.Distinct().OrderBy(d => d).ToList())
        {
            var covered = tops.Where(kv => kv.Value == top).Select(kv => kv.Key).ToHashSet();
            var depth = top + 1;
            if (!shape.Levels.TryGetValue(depth, out var roof))
                shape.Levels[depth] = roof = new CFSiteShape { WallIn = false };

            var under = top == 0 ? null : shape.Levels.GetValueOrDefault(top);
            var underLevel = top == 0 ? building : building.Levels.GetValueOrDefault(top) ?? building;

            bool InRidge(Vector2i t)
            {
                if (!covered.Contains(t))
                    return false;

                foreach (var near in Around(t))
                {
                    if (!covered.Contains(near))
                        return false;
                }

                return true;
            }

            var rim = LayRoof(gen, building, roof, floor, CFSiteTiles.Sorted(covered), InRidge, underLevel, under, random);
            PlaceRoofRamps(gen, material, roof, InRidge, rim, random);
        }
    }

    /// <summary>
    /// Floors <paramref name="tiles"/> of a roof with <paramref name="floor"/>, the ridge walkable, and returns the rim:
    /// the tiles not in the ridge. Over a raised floor (<paramref name="top"/>, whose building level is
    /// <paramref name="topLevel"/>) a tile is left out now and then where that floor has a hole inside the walls. Over
    /// the ground floor the roof falls in as a flat roof does: mostly within a tile of a fallen wall.
    /// </summary>
    private static List<Vector2i> LayRoof(
        CFHousesGenerator gen,
        Building building,
        CFSiteShape roof,
        ProtoId<ContentTileDefinition> floor,
        IEnumerable<Vector2i> tiles,
        Func<Vector2i, bool> inRidge,
        Building topLevel,
        CFSiteShape? top,
        System.Random random)
    {
        var rim = new List<Vector2i>();
        foreach (var tile in tiles)
        {
            if (!inRidge(tile))
                rim.Add(tile);

            if (top != null)
            {
                // A hole in the top storey's floor may show through the roof as a gap in it.
                // A plan's drawn holes are kept apart from its inside; a procedural building has none.
                var hole = topLevel.Inside.Contains(tile) && !top.Floor.Contains(tile) || topLevel.Holes.Contains(tile);
                if (hole && random.NextDouble() < gen.RoofHoleChance)
                    continue;
            }
            else
            {
                // Over the ground floor the roof has fallen in, mostly by a fallen wall, as a flat roof does.
                var nearGap = building.Gaps.Any(gap => Math.Abs(gap.X - tile.X) <= 1 && Math.Abs(gap.Y - tile.Y) <= 1);
                if (random.NextDouble() < (nearGap ? FallenRoofByGap : gen.RoofHoleChance))
                    continue;
            }

            roof.Tiles[tile] = floor;
            roof.Floor.Add(tile);
            if (inRidge(tile))
                roof.Walkable.Add(tile);
        }

        return rim;
    }

    /// <summary>
    /// Sets the material's ramps round a roof's ridge, each on its own rim tile and climbing inward, now and then one
    /// missing.
    /// </summary>
    private static void PlaceRoofRamps(
        CFHousesGenerator gen,
        CFHouseMaterial material,
        CFSiteShape roof,
        Func<Vector2i, bool> inRidge,
        List<Vector2i> rim,
        System.Random random)
    {
        foreach (var piece in CFCliffRim.Pieces(inRidge, rim))
        {
            var id = piece.Piece switch
            {
                CFCliffPiece.Straight => material.RoofRamp,
                CFCliffPiece.OuterCorner => material.RoofRampCorner,
                _ => material.RoofRampInnerCorner,
            };

            // A ramp stands on its own rim tile, so the sprite's offset is not used.
            var tile = CFCliffRim.DrawnOn(piece);
            if (id is not { } ramp || !roof.Floor.Contains(tile) || random.NextDouble() < gen.RoofHoleChance)
                continue;

            var turns = RampTurns(piece);

            roof.Place(tile, ramp, solid: true, new Angle(turns * Math.PI / 2));
        }
    }

    /// <summary>
    /// The quarter turns a roof slope is set with for a rim piece. A corner stair's high point is its north-east at
    /// rotation 0, where the cliff's outer corner has its high ground north-west and its inner corner south-east, so
    /// the cliff's turns are shifted a quarter each way.
    /// </summary>
    public static int RampTurns(CFCliffPlacement piece)
    {
        return piece.Piece switch
        {
            CFCliffPiece.OuterCorner => (piece.Turns + 1) % 4,
            CFCliffPiece.InnerCorner => (piece.Turns + 3) % 4,
            _ => piece.Turns,
        };
    }
}
