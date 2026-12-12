# Village storeys: fixes after the first build

A short design. The user approved it on 12 December 2026, after the village storeys landed on Beta
(`2026-12-12-village-storeys-design.md`). The user asked for these fixes before they playtest.

## Intent

Fix the planet-deletion crash, the roof system's three gaps and the four layout gaps left by the village storeys, and
make stairs comfortable to climb: the user saw stairs whose entrance faced a wall. Their rule: every stair has one tile
of empty floor all round it (`xxx / xox / xxx`).

## Goals

1. **Crash.** `CFSharedZLevelsSystem.OnTileChanged` (Movement.cs) and `CFZLevelsRoofSystem.OnTileChanged` ignore a
   grid that is being deleted or is already gone, or whose map is. Stock's dungeon job writes tiles to a planet grid
   after the planet started deleting.
2. **Roofs the z-system cast are remembered.** Each lower grid keeps the set of tiles the z-level roof system roofed
   that were not roofed already (server-only component).
   - A floor tile taken away above only un-roofs tiles in that set. A roof a site laid itself (cave, crypt, flat house
     roof) stays.
   - A full recalculation first clears every tile in every grid's set, empties the sets, then casts again. A removed
     level's roofs therefore go away.
   - A roof is only written to a lower grid whose own area (its local bounds) covers that tile. Far-away grids, such
     as sky ruins, are left alone.
3. **Nothing is ever deleted to make room.** The shaper lays every building's shell first (floor, walls, doors, gaps),
   then picks stairs, balconies and bridges, then furnishes every room of every level with those spots kept clear,
   then lays rubble. No stray chairs without tables, no furniture removed for a doorway.
4. **A building that failed to rise gets the same ruined roof as its neighbours**, more holes beside a fallen wall
   included.
5. **A bridge may end on a balcony** of another building at the same depth instead of in a doorway.
6. **Stairs have a ring of empty floor.**
   - On the storey the stair stands on, all 8 tiles round it are floor of that building: no wall, no doorway, no gap,
     no furniture, no rubble. So the low end (tile − climb) always faces open floor.
   - On the storey above, the 8 tiles round the stair's hole are floor, and the arrival (tile + climb) is one of them.
     None of them is cut away as a hole or furnished.
   - Any room of the lower storey may hold the stair, not only back rooms. A building with no room big enough stays
     lower.

## Non-goals

Monsters chasing between levels (roadmap 6e). Railings. Changes to sky ruins, which are saved files.

## Approaches

- **Chosen: restructure the shaper into shell, then openings, then dressing.** One pass; nothing is removed after it is
  placed, so every gap of this kind goes at once.
- Keep dressing first and re-dress a room after clearing it. Rejected: re-dressing changes what else is in the room
  and keeps the delete-then-patch shape that caused the bugs.
- Patch each case (remove the table with its chair, skip a doorway with furniture behind it). Rejected: four special
  cases instead of one order.

## Costs the user accepted

Dressing later changes the random stream, so every seed lays a different village. Tests pick new seeds where they
asserted a specific layout. Some small buildings no longer find room for a stair and stay one storey.

## Left to the builder

How the shell, opening and dressing steps are split into methods; where the per-level clear sets live; how a bridge to
a balcony is found; the test seeds.
