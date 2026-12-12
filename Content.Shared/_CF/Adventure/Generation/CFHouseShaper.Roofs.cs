using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure.Generation;

/// <summary>
/// The pitched roof of a raised building: a level of its own above the top storey, floored over the footprint, with
/// ramps round its edge that slope up to a flat ridge. Pure, like the rest of the shaper.
/// </summary>
public static partial class CFHouseShaper
{
    /// <summary>
    /// Roofs every raised building. The roof level is the one above its top storey, so depth <c>Storeys</c>. The whole
    /// footprint is floored with the material's roof tile (less a tile now and then over a hole in the top storey's
    /// floor), the ring of the footprint is ramped, each ramp standing on its own tile and climbing inward, and what is
    /// inside the ring is a flat, walkable ridge. A building that stayed one storey keeps its flat roof and is left alone.
    /// </summary>
    private static void PitchedRoofs(CFHousesGenerator gen, List<Building> buildings, CFSiteShape shape, System.Random random)
    {
        foreach (var building in buildings)
        {
            if (building.PrefabTag != null || building.Storeys <= 1)
                continue;

            var material = building.Material;
            if (material.RoofTile is not { } floor)
                continue;

            var depth = building.Storeys;
            if (!shape.Upper.TryGetValue(depth, out var roof))
                shape.Upper[depth] = roof = new CFSiteShape { WallIn = false };

            var top = shape.Upper.GetValueOrDefault(depth - 1);
            var box = building.Footprint;
            var ridge = new Box2i(box.Left + 1, box.Bottom + 1, box.Right - 1, box.Top - 1);

            // The footprint's right and top edges are exclusive, as everywhere in the shaper.
            bool InRidge(Vector2i t) => t.X >= ridge.Left && t.X < ridge.Right && t.Y >= ridge.Bottom && t.Y < ridge.Top;

            var rim = new List<Vector2i>();
            for (var x = box.Left; x < box.Right; x++)
            {
                for (var y = box.Bottom; y < box.Top; y++)
                {
                    var tile = new Vector2i(x, y);
                    if (!InRidge(tile))
                        rim.Add(tile);

                    // A hole in the top storey's floor may show through the roof as a gap in it.
                    var hole = top != null && building.Inside.Contains(tile) && !top.Floor.Contains(tile);
                    if (hole && random.NextDouble() < gen.RoofHoleChance)
                        continue;

                    roof.Tiles[tile] = floor;
                    roof.Floor.Add(tile);
                    if (InRidge(tile))
                        roof.Walkable.Add(tile);
                }
            }

            foreach (var piece in CFCliffRim.Pieces(InRidge, rim))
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

                // A corner stair's high point is its north-east at rotation 0, where the cliff's outer corner has its high
                // ground north-west and its inner corner south-east, so the cliff's turns are shifted a quarter each way.
                var turns = piece.Piece switch
                {
                    CFCliffPiece.OuterCorner => (piece.Turns + 1) % 4,
                    CFCliffPiece.InnerCorner => (piece.Turns + 3) % 4,
                    _ => piece.Turns,
                };

                roof.Place(tile, ramp, solid: true, new Angle(turns * Math.PI / 2));
            }
        }
    }
}
