# Village Storeys Fixes Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Fix the planet-deletion crash, make the z-level roof system remember what it roofed, and reorder the village
shaper so nothing is deleted to make room, with a ring of empty floor round every stair.

**Architecture:**
- Two deleted-grid guards.
- A server-only component on each lower grid holding the tiles the z-system roofed.
- `CFHouseShaper` split into shell, openings and dressing passes, so stairs, balconies and bridges are chosen before
  any room is furnished, and dressing keeps their tiles clear.

**Tech Stack:** C# on RobustToolbox ECS (CarpFinder, an SS14 fork), NUnit integration tests.

**Spec:** `docs/superpowers/specs/2026-12-12-village-storeys-fixes-design.md`. It builds on
`docs/superpowers/specs/2026-12-12-village-storeys-design.md` and `.agent/adventures.md` ("Storeys, balconies and
bridges").

## Global Constraints

**Code rules**
- Work on branch `Beta`, in place. Commit each task by path (`git commit -- <paths>`); never push or merge.
- The RobustToolbox submodule has an uncommitted change by the user: never stage, commit, reset or edit it.
- CF code lives in `_CF` folders with `Content.*.CF.*` namespaces (no underscore in a namespace).
- `[Dependency]` fields are never `readonly`, and their classes are `partial`.
- Subscribe with `[SubscribeLocalEvent]` on the handler. Check that a comp+event pair is not already subscribed.
- No collection expressions that build a `List<T>`. No `stackalloc` or `Span<T>` locals.
- Files ported from CrystallEdge keep their eshhhed credit header; add to its "CarpFinder changes" line when you change
  one.

**Build and test**
- Build: `dotnet build -c Tools -clp:ErrorsOnly -nologo 2>&1 | grep -E ': error |Build succeeded|FAILED|[0-9]+ Error' | sort -u`.
  If MSB3027 appears (files locked), stop and report: the user is running the game.
- Test: `dotnet test Content.IntegrationTests/Content.IntegrationTests.csproj -c Tools --no-build --filter "FullyQualifiedName~<Class>"`.
  - Run one filter per call; two in one call once hung the test host.
  - Never run `SpawnAndDirtyAllEntities` or filter on `EntityTest`.
  - In test output, `Skipped` with "dirty-disposed" is a failure.
- Repo-wide Grep times out: always pass a path such as `Content.Shared`, `Content.Server`, `Resources/Prototypes`.

**Village rules that must still hold**
- Monsters upstairs are allowed; they do not chase between levels.
- No railings anywhere. Holes in upper floors and missing bridge planks drop whoever stands there.
- Max depth is 3: four levels, the roof's included.
- Sky ruins stay flat.
- Stairs (`CFZLevelStairs*`) climb north at rotation 0. The rotation for climb `d` is `CFHouseShaper.Turn(-d)`. The
  arrival is `tile + climb` on the level above, and the stair's own tile on the level above is open (the hole).

## Review Focus

1. **Stair ring.** A stair beside a doorway, gap, window or furniture would be awkward again. Every stair must have all
   8 neighbours as plain empty floor on its own storey, and its low end (tile − climb) facing that floor (Task 3 tests).
2. **Stair hole on the storey above.** The ring round the hole must be floor and must not be cut as holes or furnished.
   A hole by the arrival drops a climber straight back down (Task 3 tests).
3. **Pre-existing roofs.** A roof a site laid itself on the planet (cave, crypt, a flat house roof) must survive a floor
   tile broken above it (Task 2 test).
4. **Recalculating twice.** Casting must not double up or leak: after a level is removed from a network, no tile it
   cast stays roofed (Task 2 test).
5. **Doorway insides.** The tile just inside a balcony or bridge doorway must be clear, and furniture behind it must
   never have been placed at all, not deleted (Task 3 and Task 4 tests).

---

### Task 1: Deleted-grid guards

**Files:**
- Modify: `Content.Shared/_CF/ZLevels/Core/EntitySystems/CFSharedZLevelsSystem.Movement.cs` (`OnTileChanged`, around
  line 45)
- Modify: `Content.Server/_CF/ZLevels/Roof/CFZLevelsRoofSystem.cs` (`OnTileChanged`)
- Test: `Content.IntegrationTests/Tests/_CF/ZLevels/CFZLevelTileChangeTest.cs` (new)

**Interfaces:** none new.

- [ ] **Step 1: Write the failing test** `ATileChangeOnADeletedGridIsIgnored`.
  - Load a map with `CFDevMap.Load`, or make a z-network of two maps as other z-level tests do; read
    `Content.IntegrationTests/Tests/_CF/ZLevels/` for the helper they use.
  - Spawn a grid with one tile. Capture `Entity<MapGridComponent>` for it, then `Del` the grid.
  - Build a `TileChangedEvent` for that stale entity with one change from a floor tile to empty, and raise it as a
    broadcast: `SEntMan.EventBus.RaiseEvent(EventSource.Local, ref ev)`.
  - Assert that no exception is thrown.
  - Do the same once more with the grid's map deleted instead of the grid.
- [ ] **Step 2: Run it**, and expect it to fail with an exception from one of the two handlers.
- [ ] **Step 3: Guard both handlers.**
  - At the top of each handler, return when `TerminatingOrDeleted(args.Entity)`.
  - In Movement.cs, read the transform with `TryComp` and return when the map id is `MapId.Nullspace`.
  - In the roof system, also return when the grid's map is terminating or deleted.
- [ ] **Step 4: Run** the new test, then `CFZLevelTest`. Both pass.
- [ ] **Step 5: Commit** "Z-level tile handlers ignore grids and maps being deleted". In `.agent/roadmap.md`, Known
  bugs, remove the line "Found on 12 December 2026 and not fixed: deleting a planet …" and replace it with "Fixed on
  12 December 2026: …" in one line.

### Task 2: The roof system remembers what it cast

**Files:**
- Create: `Content.Server/_CF/ZLevels/Roof/CFZLevelCastRoofComponent.cs`
- Modify: `Content.Server/_CF/ZLevels/Roof/CFZLevelsRoofSystem.cs`
- Test: `Content.IntegrationTests/Tests/_CF/ZLevels/CFZLevelRoofCastTest.cs` (new)

**Interfaces:**
- Produces: `[RegisterComponent] public sealed partial class CFZLevelCastRoofComponent : Component { public HashSet<Vector2i> Cast = new(); }`,
  in namespace `Content.Server.CF.ZLevels.Roof`. It is server-only and not networked, keyed by grid tile index.

- [ ] **Step 1: Write the failing tests.** Build a two-level network with a grid on each level, from the same helpers as
  `CFZLevelTest` or `CFVillageStoreyTest`. All three tests use `SharedRoofSystem.IsRooved`.
  - `ARoofLaidBelowSurvivesAHoleAbove`:
    - The lower grid has tile T, roofed directly with `SharedRoofSystem.SetRoof(..., true)` before the upper grid
      exists.
    - The upper grid has a floor tile over T. Recalculate, then set the upper tile to empty.
    - Assert T is still roofed.
  - `ACastRoofGoesWhenItsCasterGoes`:
    - The upper floor tile over the lower tile U roofs U.
    - Set the upper tile to empty: assert U is not roofed.
    - Lay it again, then delete the whole upper grid and raise a recalculation through `CFZLevelMapNetworkUpdatedEvent`
      on the network: assert U is not roofed.
  - `AFarGridGetsNoRoof`:
    - A second grid on the lower level lies 500 tiles away from the upper grid.
    - After recalculation and after a tile change above, that grid has no `RoofComponent`, or one with nothing
      roofed.
- [ ] **Step 2: Run them.** The first and third fail.
- [ ] **Step 3: Change `CFZLevelsRoofSystem`.**
  - Add a private helper `CastRoof(Entity<MapGridComponent> grid, Vector2i index)`. When the tile is not already
    roofed, it roofs it and adds it to `CFZLevelCastRoofComponent.Cast` (`EnsureComp`). When it is already roofed, it
    does nothing.
  - Add a private helper `UncastRoof(Entity<MapGridComponent> grid, Vector2i index)`. It un-roofs only when the index is
    in `Cast`, and removes it from `Cast`.
  - `OnTileChanged`: use `CastRoof` when `cover.Shadow` is true and `UncastRoof` when it is false.
  - `RecalculateMapRoofs`:
    - Before casting, for every grid of every level, un-roof each tile in its `Cast` and empty the set.
    - Then cast with `CastRoof`.
    - Weather keeps its current behaviour.
  - Both paths skip a grid whose `grid.Comp.LocalAABB`, moved to world by the grid's transform, does not contain the
    world tile's centre. Weather follows the same rule.
  - Update the summary comments, and add this change to the file's "CarpFinder changes" header.
- [ ] **Step 4: Run the new tests**, then `CFVillageStoreyTest`, `CFZLevelTest`, `CFSkyCastleTest` and
  `CFAdventureSiteTest`, one call each. All pass.
- [ ] **Step 5: Commit** "Z-level roofs remember what they cast, and leave site roofs and far grids alone".

### Task 3: Shell, openings, dressing, and a ring round every stair

**Files:**
- Modify: `Content.Shared/_CF/Adventure/Generation/CFHouseShaper.cs` (`Shape`, `Build`)
- Modify: `Content.Shared/_CF/Adventure/Generation/CFHouseShaper.Storeys.cs`
- Modify: `Content.Shared/_CF/Adventure/Generation/CFHouseShaper.Bridges.cs` (`OpenDoorway`, `CanOpen`)
- Test: `Content.IntegrationTests/Tests/_CF/Adventure/CFHouseShaperTest.cs`

**Interfaces:**
- Consumes: `CFRoomDresser.Dress(shape, room, kind, doorways, hung, random, keepClear)` (exists).
- Produces, on `CFHouseShaper.Building`, two fields Task 4 uses:
  - `public readonly HashSet<Vector2i> Gaps = new();`: the ground walls that fell.
  - `public readonly Dictionary<int, HashSet<Vector2i>> Clear = new();`: per depth, the tiles dressing and rubble must
    leave empty. Depth 0 is the ground.
- Produces a private helper `KeepClear(Building building, int depth, IEnumerable<Vector2i> tiles)` that adds to `Clear`.
- `OpenDoorway(Building building, CFSiteShape up, int depth, Vector2i wall, System.Random random)` deletes nothing. It
  adds the wall tile and the tile just inside it to `KeepClear` at that depth.

The new order in `Shape`:
1. Shell every non-prefab building with the floor, door, walls, gaps, inner walls and roll of `Build`. It does not
   furnish and does not lay a roof.
2. If `raise`: `Storeys`, `Balconies`, `Bridges`.
3. Lay the flat roof of every building whose `Storeys` is 1, with the gap-aware logic `Build` has today. `Reroof` is
   deleted.
4. Dress every room of every level, ground and upper, with `keepClear` from `Building.Clear` at that depth.
5. Lay rubble on the ground floor, skipping `Clear[0]`.
6. If `raise`: `PitchedRoofs`, then the well, yard and scatter as before.

- [ ] **Step 1: Write the failing tests** in `CFHouseShaperTest`, each `[Range(0, 19)] int seed` on `BuildRaised(seed)`.
  - `EveryStairHasARingOfFloor`: for every `CFHouseStair` on its own level (ground or `Level(ground, depth)`), all 8
    neighbours satisfy all of these:
    - in that level's `Floor` and `Walkable`;
    - not `Occupied`;
    - not a doorway or door tile;
    - no entity of any kind on them.
  - `TheLowEndOfEveryStairFacesOpenFloor`: `stair.Tile - stair.Climb` is walkable and unoccupied floor on the stair's
    level.
  - `TheHoleAboveEveryStairIsRingedWithFloor`: on level `stair.Depth + 1`:
    - the stair tile is not floor;
    - all 8 neighbours of the hole are in `Floor` and unoccupied, `stair.Tile + stair.Climb` included.
  - `NoChairWithoutATable`: on every level, every entity that the test kinds place with `beside` has its partner
    entity on a neighbouring tile. Read `Kinds()` in the test and `CFRoomDresser` for how `beside` items are placed.
    If the test kinds have no `beside` item, add one to a test kind (a `TestChair` beside a `TestTable`).
  - `NothingWasDeletedToMakeRoom`:
    - Add a test-only counter or none: assert instead that every tile just inside a balcony or bridge doorway is empty
      and walkable.
    - Assert that the number of entities per room is at least the kind's `min` for every item the room could fit.
    - If that is hard to state, keep the doorway-inside half and drop the count; say so in the report.
  - `AFailedBuildingHasARuinedRoofLikeItsNeighbours`:
    - Use a generator where `UpperRooms` is set and no material has `Stairs`. Every building wants to rise and none
      can.
    - Assert at least one of 20 seeds has a building with a fallen wall, and over all such buildings the roof is
      missing more often on tiles within 1 of a gap than elsewhere.
- [ ] **Step 2: Run** `CFHouseShaperTest`. The new tests fail.
- [ ] **Step 3: Restructure.**
  - Split `Build` into a shell method and a dress method in the order above. Store `Gaps` on the building.
  - Move the roof into a method called after `Storeys` for `Storeys == 1`.
  - In `Raise`:
    - Remove the entity and `Occupied` removal block.
    - Put each stair's `Around(tile)` and `Around(tile + climb)` into `KeepClear` at its own depth.
    - Put `Around(tile)` into `KeepClear` at the depth above.
    - Dress upper rooms in the new dressing pass, not inside `Raise`.
  - Rewrite `StairSpots` and `Fits`:
    - Consider every room (`r` from 0) and all four climbs.
    - Drop the inner-wall requirement.
    - On the lower storey, require that all 8 neighbours of the tile are in `lo.Inside`, not in `lo.Doorways`, not in
      `Gaps`, and not in the lower storey's existing `Clear` (the hole and arrival of the stair below).
    - On the upper storey, require that the tile and all 8 neighbours are in `hi.Inside` and not in `hi.Doorways`.
    - Keep the doorway and `loClear` checks that already exist.
  - `CutHoles` already protects `Around(stair)` and `Around(arrival)`. Keep it.
  - `OpenDoorway` loses its deletions and takes `depth`. Update its callers in Bridges.cs.
  - `CanOpen` no longer needs `up.Walkable.Contains(inside)` to stand in for "no furniture", because nothing is dressed
    yet. Keep it, since walkable means floor.
- [ ] **Step 4: Run** `CFHouseShaperTest`.
  - Existing tests that pinned a seed-specific layout may fail now that the stream changed. Find seeds that still prove
    them, and say which in the report. A test that expects at least one of something over a range of seeds should
    still pass; widen the range rather than weaken it.
  - Then run `CFVillageStoreyTest` and `CFAdventureSiteTest`. If `CFVillageStoreyTest`'s `VillageSeed` or `MegaSeed`
    no longer gives a raised building, pick a new one and say so.
- [ ] **Step 5: Commit** "Villages are shelled, opened and then furnished, and every stair has a ring of floor".

### Task 4: Bridges may end on balconies

**Files:**
- Modify: `Content.Shared/_CF/Adventure/Generation/CFHouseShaper.Bridges.cs`
- Test: `Content.IntegrationTests/Tests/_CF/Adventure/CFHouseShaperTest.cs`

**Interfaces:**
- Consumes: `OpenDoorway(building, up, depth, wall, random)` from Task 3, and `shape.Balconies` as
  `List<(int Depth, List<Vector2i> Tiles)>`.

- [ ] **Step 1: Write the failing tests.**
  - `SomeBridgeEndsOnABalcony`: over seeds 0 to 59 of `BuildRaised`, at least one bridge's tile just past its last tile
    (in the bridge's direction) is a balcony tile of the same depth. Read the bridge's direction from its first two
    tiles, or from a one-tile bridge's neighbours.
  - `EveryBridgeEndLandsSomewhere`: for every bridge on every seed 0 to 19, both ends land somewhere you can stand. Each
    end's next tile outward is either a doorway (`Walkable` or `Crossable` wall gap on that level) or a balcony tile of
    the same depth.
- [ ] **Step 2: Run them.** The first fails.
- [ ] **Step 3: Add balcony options to `Bridges`.**
  - For each raised building `lo` at depth `d` and each wall of `lo`'s level where `CanOpen` holds, walk outward up to
    `BridgeMaxLength` tiles.
  - Stop at the first tile that is a balcony tile of depth `d` belonging to a different building. That walk is an
    option when at least 2 open tiles lie before it, and none of them is taken, another balcony, used, or outside the
    area.
  - Sort these options with the doorway options by length, and take them under the same count.
  - A balcony bridge opens a doorway only on `lo`.
  - The missing plank rule is unchanged.
  - Update the summary comment on `Bridges`.
- [ ] **Step 4: Run** `CFHouseShaperTest` and `CFVillageStoreyTest`, one call each. Both pass.
- [ ] **Step 5: Commit** "A bridge may end on another building's balcony".

### Task 5: Docs and checks

**Files:**
- Modify: `.agent/adventures.md` ("Storeys, balconies and bridges")
- Modify: `.agent/zlevels.md` (the roof row and its gaps)
- Modify: `.agent/roadmap.md` ("Village storeys, 12 December 2026" under Loose ends)

- [ ] **Step 1: Update the docs** in the project's plain style: short sentences, the dates written out.
  - `adventures.md`: the shell, openings and dressing order; the stair ring; bridges to balconies.
  - `zlevels.md`: cast roofs (`CFZLevelCastRoofComponent`), site roofs kept, a full recalculation clearing what was
    cast, the far-grid rule. Remove the gaps these fix.
  - `roadmap.md`: in the village storeys entry, drop "Roofs are never cleared by a full recalculation, and a hole in an
    upper floor un-roofs whatever is below, even a roof a site laid itself" and "bridges never land on balconies" from
    "Left out". Add a line that these and the stair ring were fixed on 12 December 2026, not played yet.
- [ ] **Step 2: Release build.** Run `dotnet build -c Release -clp:ErrorsOnly -nologo 2>&1 | grep -E ': error |Build succeeded|FAILED' | sort -u`.
  Expect `Build succeeded`.
- [ ] **Step 3: Final test run**, one call each, all passing:
  - `CFHouseShaperTest`
  - `CFVillageStoreyTest`
  - `CFAdventureSiteTest`
  - `CFMegaDungeonTest`
  - `CFZLevelTest`
  - `CFZLevelTileChangeTest`
  - `CFZLevelRoofCastTest`
  - `CFSkyCastleTest`
  - `CFAnchoredGridTest`
  - `CFAirshipVoyageTest`

  Rebuild Tools first if Step 2 left Tools stale.
- [ ] **Step 4: Commit** "Docs: village storeys fixes".
