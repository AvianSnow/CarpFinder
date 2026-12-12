# Village buildings with upper storeys, balconies and bridges

Date: 12 December 2026. Status: approved in conversation, awaiting sign-off of this document.

## Intent

Generated villages (the `Houses` site, `CFHousesGenerator` / `CFHouseShaper`) are flat: every building is one storey on one map. The user wants them to feel vertical and lived in: some buildings 2 or 3 storeys tall, balconies on some upper storeys, and a few rickety wooden bridges joining upper storeys across a street, which in the lore the goblins and kobolds living there knocked together. A party should climb, fight upstairs, cross a bridge and look down on the street.

## Goals

- Some village buildings get a second storey, a few a third. Never more than 3 storeys.
- Stairs inside lead up a storey. Upper storeys are walled, have rooms with furniture, and the top one is roofed.
- Some upper storeys get a balcony on the street side, open at the edge.
- Ruined upper floors and bridges have holes a creature can fall through (the user's choice, 12 December 2026: these are ruins).
- Raised buildings get a pitched roof on the level above their top storey, so a village can have a fourth level (the user's choice, 12 December 2026).
- 2 to 4 bridges per village join the upper storeys of two buildings facing each other across a street or alley.
- Monsters spawn on second (and third) storeys as well as on the ground, with the treasure their encounter brings.
- It works wherever a village is generated onto a planet: the Houses adventures and the village stage of the mega dungeon.

## Non-goals

- Monsters chasing players between levels. The user accepted that they will not, for now (GOAP stops at stairs: roadmap 6e). Add a note to `roadmap.md` (Step 5, 6e) and to the Houses section of `adventures.md` that this is to be patched later.
- Sky ruins. The sky village is one saved grid (`cf_saveruin`, `GridSpawn`), which cannot carry levels. `BuildRuin` builds villages flat, as today.
- Cellars, or any level below the ground.

## Anti-goals

- A site that cannot be finished: the core and the way to it stay on the ground, and every upper storey can be reached by stairs from the ground. Balcony and bridge edges are open on purpose (the user chose no railings, 12 December 2026); walking off one, or into a hole, is the ledge grace, Grab an Edge and a fall.
- Holes that cut a storey off: every room of every upper storey stays reachable on foot from its stair's arrival tile, so a hole can be walked round. A bridge is an extra way, so a hole may break one.
- Airships flying through upper storeys: each upper level is a map holding a grid, never a map that is a grid (`zlevels.md`).

## Constraints

- Shapers are pure and testable without a map (`CFSiteShape` holds no game state). Upper storeys must be too.
- Code goes under `_CF`, class and prototype names per `Projectinstructions.md`. No upstream edits are expected.
- An upper level needs the sky world's air (`CFOutdoorsSystem.ApplySkyWorld`), a grid with `Gravity` `inherent: True`, and `CFAnchoredGrid` so a ship cannot shove it. Time of day and weather are shared by the z-network already.
- Every level of a destination is deleted when the airship goes home: `CFDestination.Network` and `CFPlanetSystem.DeleteDestination` do that once the network is set.
- `CFZLevelStairs*` is one tile, climbs toward its north at rotation 0 (height curve), and carries a creature up when its height passes 1 with nothing overhead. The tile above the stair on the level above must be open, with floor beyond it on the climbing side.

## Approaches

1. **Layers on the shape (chosen).** `CFSiteShape` gains upper levels: a `CFSiteShape` per depth (1 to 3), filled by `CFHouseShaper` beside the ground. The server makes one map with one grid per upper depth, lays each with the existing `Lay`, populates upper encounters with the existing `Populate`-style code, and links the planet map and the upper maps into a z-network (as `CFPlanetSystem.LinkLevels` does for loaded floors). Variety comes from the generator, like the rest of the village; everything stays testable as pure shapes.
2. **Hand-mapped multi-storey buildings.** Map a few two- and three-storey houses as stock `dungeonRoom` prefabs per level and stamp them. Less code, but each needs mapping per level per material, varies little, and bridges between two prefabs still need generated code.
3. **Fake height on one map** (high ground and roofs on the ground map). Rejected: no real second floor, nothing to stand on above a room.

The user handed over how it is built; approach 1 is our call, because it reuses `Lay`, `Populate`, the room dresser and the network code that already exist.

## The design

### Shape

- `CFSiteShape.Upper`: depth (1 to 3) to a `CFSiteShape` for that level, in the same grid coordinates as the ground. Empty for every site but villages. An upper shape has `WallIn = false` and no `Ground`; tiles it does not list stay empty (open air).
- `CFHouseShaper`, after the ground is shaped, picks buildings to raise. Per building type, new data on `CFBuildingType`: `storeys` chances (for example `[ 0.6, 0.3, 0.1 ]` for 1, 2 or 3 storeys), defaulting to always 1. Taverns and temples keep 1 in the shipped data; houses, stores and workshops can rise. Prefab-stamped buildings never rise.
- For each raised building, each upper storey:
  - Floor on its whole footprint (the material's floor), walls round it as on the ground, windows, the same ruin rules, and holes: with chance `floorHoleChance` (generator field, raised by how ruined the site is) a floor tile is left out, never the stair's arrival tile or the tiles beside the stair hole, and never where it would cut a room off from the arrival tile (check with the shape's connectivity, as `CFSiteShape.SafeToBlock` does). Below a hole the storey under it is open to the sky (the z-level roof system roofs only under floor), so light and rain come in. Holes sit under no furniture. Inner walls split it into 1 to 3 rooms of new `siteRoom` kinds for upper storeys (bedroom, storeroom, loft; new entries in `site_rooms.yml`), dressed by `CFRoomDresser`.
  - The stair: a back room on the storey below gets a `CFZLevelStairsWooden` (stone for stone buildings) against an inner wall, rotated so it climbs into the room's interior. On the storey above, the tile over the stair is left out of the floor, with no railing round it (our call, following the user's no-railings choice): a creature that walks into the hole drops onto the stair below. Furniture is kept off the arrival tile and off the tiles beside the hole on both levels.
  - The ground storey's roof entities are dropped under a raised storey (the floor above roofs it: `Roof/` in z-levels). The top storey gets none either: its roof is the pitched roof on the level above.
- Pitched roofs: on the level above a raised building's top storey (depth 2 to 4, hence a fourth level for a 3-storey building), the footprint gets the roof tile of the building's colour (`CFRoofRed`, `CFRoofGreen`, `CFRoofBlue` in `Tiles/roofs.yml`; the material says which, stone buildings pick one) and the roof ramps of that colour (`CFZLevelStairsRoof*`, straight, corner and inner corner) along its edges, sloping down outward, with a flat ridge where the footprint is wider than two ramps. The roof tile roofs the storey below through the z-level roof system. The roof follows the ruin rules too: some roof tiles missing over holes in the top storey's ceiling, a few ramps gone. Nothing walks onto a roof but by airship or a jump, and that is fine. A single-storey building keeps today's flat roof entities. The builder checks that a ramp at the top of the stack does not try to lift a creature to a level that does not exist.
- Balconies: on an upper storey, with chance `balconyChance` (generator field), a strip 1 to 2 tiles deep and 3 to 5 long outside the street-side wall, over the street (open air on that level). Plank floor and a door or doorway in the wall to it. No railings (our call, following the user's choice for bridges). Never over another building's footprint.
- Bridges: after storeys are chosen, pair raised buildings whose upper storeys at the same depth face each other across a street or alley in a straight line, 2 to `bridgeMaxLength` (generator field, around 8) tiles apart. Pick `bridgeCount` (min/max, generator field, 2 to 4) of them, nearest first. A bridge is a 1-tile-wide line of plank floor at that depth with a doorway in each wall it meets, and no railings (the user's choice, 12 December 2026). With chance `bridgeHoleChance` a plank is missing, which makes that bridge a jump or a fall (an extra way only, see Anti-goals). Look: mismatched planks (oak and birch tiles, or `CFBridgeWooden`'s plank sprite over the floor). A bridge may land on a balcony. If no pair fits, a village has no bridge; that is fine.
- Every upper tile a creature can stand on goes in that level's `Walkable`, solid things in its `Occupied`, rooms in its `Rooms`.

### Encounters

- New generator field `upperEncounters` (default 0, shipped as 1 to 2 on the village sites): of the site's existing `encounters` (encounter groups), that many are placed on upper storeys instead of the ground, so the XP budget does not change. The builder places them in upper rooms spread across buildings. One that finds no upper room (no building rose, or the rooms are too small) goes on the ground as usual (our call), so the shaper does not have to guarantee raised buildings.
- Each upper encounter brings its treasure on its own level (`SpawnTreasure` on that level's grid). Hazards stay on the ground.
- The core stays on the ground, in the deepest ground room as today.
- Upper monsters do not chase players down, and ground monsters do not follow up: noted as known and to be patched (see Non-goals).

### Server

- `CFAdventureSiteSystem.BuildStage`, when the shape has upper levels: for each depth, create a map, `ApplySkyWorld`, give it the planet's light, create a grid at the same origin as the ground grid with inherent `Gravity` and `CFAnchoredGrid`, `Lay` the upper shape on it, then place that level's encounters. Return the upper maps with the stage.
- The planet map and the upper maps are linked into a z-network (ground at 0), like `CFPlanetSystem.LinkLevels`. `CFPlanet` / `CFDestination` carry the network so `DeleteDestination` removes every level.
- The mega dungeon's village stage gets the same (our call): its upper maps span the whole planet's coordinates but hold floor only over the village, and every stage sits in the one network.
- The airship may rise to an upper level at a village (the user's choice, 12 December 2026): a party can fly up beside a balcony or bridge and step off. Nothing in `CFAirshipHelmSystem` changes; its `Blocked` check already refuses where the hull would overlap floor on that level.
- `BuildRuin` and the blank-map `Generate` (a rift) skip upper levels: the generator is told not to raise buildings there.

### Docs and notes

- `adventures.md`: the Houses row and a short section on storeys, balconies and bridges, with the known gap that monsters do not chase between levels.
- `roadmap.md`: an entry under Loose ends (village storeys, built, not played) and under Step 5, 6e, a line that village upper storeys have monsters that do not chase across levels, to be patched.
- `codebase.md`: a row in the table of shared building blocks for "A building with upper storeys in a generated site".

### Tests

- Pure shaper (`CFHouseShaperTest`): no building above 3 storeys, and its roof on the level above its top storey; every upper storey has a stair below it whose tile is open above, with floor beyond it on the climbing side and nothing furnished beside the hole; every room of every upper storey is reachable on foot from its stair's arrival tile despite holes; no hole under furniture or beside the stair hole; every bridge is straight, joins two upper storeys at the same depth, and has a doorway at each end; balconies are only over street or yard; `upperEncounters` fit in upper rooms.
- Real site (`CFAdventureSiteTest` or a new `CFVillageStoreyTest`): a Houses site on a planet makes linked upper levels in one network with the planet map at depth 0, the highest holding roof tiles and ramps; at least one creature stands on level 1; deleting the destination deletes every level. Use a fixed seed known to raise buildings.

## Left to the builder

- Exact chances and sizes (storey chances, balcony and bridge numbers), as long as villages usually have a few raised buildings and at least one bridge when a pair fits.
- How the stair's rotation and arrival side are worked out, and which wall it stands against.
- The upper room kinds and their furniture.
- Whether a bridge is plank floor tiles alone or tiles with `CFBridgeWooden` over them.
- A railing prototype is not needed: there are none in this design.
- How the upper levels travel from `BuildStage` to `CFPlanetSystem` (`CFSiteLayout`, the stage record or the planet record).
