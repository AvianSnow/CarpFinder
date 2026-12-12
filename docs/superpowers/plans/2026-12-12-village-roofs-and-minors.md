# Pitched Roofs on Every Building, and the Deferred Minors

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development. Steps use checkbox (`- [ ]`) syntax.

**Goal:** In villages that have upper levels, every building gets the pitched roof (roof tiles and roof ramps) on the
level above its top storey, one-storey buildings included. Then fix the minor findings left over from the review of
the village storeys fixes.

**Architecture:**
- `CFHouseShaper.PitchedRoofs` stops skipping one-storey buildings. In raise mode the flat roof entity is laid only for
  a material that has no `RoofTile`.
- The minors are local fixes in the shaper, the z-level roof system and their tests.

**Tech Stack:** C# on RobustToolbox ECS (CarpFinder, an SS14 fork), NUnit integration tests.

**Spec:** the user's request of 12 December 2026:
- "buildings with just 1 floor dont spawn with our fancy roof tiles, or the stair roof, we should add them ontop of all
  buildings";
- "fix the deferred minors too".

Background: `docs/superpowers/specs/2026-12-12-village-storeys-design.md`,
`docs/superpowers/specs/2026-12-12-village-storeys-fixes-design.md`, and "Storeys, balconies and bridges" in
`.agent/adventures.md`.

## Global Constraints

- **Git**
  - Work on branch `Beta`, in place, and commit by path (`git commit -- <paths>`). Never push or merge.
  - The RobustToolbox submodule has an uncommitted change by the user: never stage, commit, reset or edit it.
- **Code**
  - CF code lives in `_CF` folders with `Content.*.CF.*` namespaces.
  - `[Dependency]` fields are not readonly, and their classes are partial.
  - No collection expressions that build a `List<T>`. No `stackalloc` or `Span<T>`.
  - Files ported from CrystallEdge keep their eshhhed header, and get their change added to the "CarpFinder changes"
    line.
- **Builds**
  - The user may be running the game, which locks `bin/`. Always build into a folder of your own, with forward
    slashes:
    `dotnet build Content.IntegrationTests/Content.IntegrationTests.csproj -c Tools -p:OutputPath=C:/project/CarpFinder/bin/Check/ -clp:ErrorsOnly -nologo`.
  - Run tests from that folder: `dotnet test bin/Check/Content.IntegrationTests.dll --filter "FullyQualifiedName~X"`.
    Run one filter per call, in the foreground. Delete `bin/Check` when done.
  - Do not run the YAML linter or `SpawnAndDirtyAllEntities`.
  - The `CFZLevelTest` climb tests can fail on a natural 20; rerun that class once.
  - Release build: the same command with `-c Release -p:OutputPath=C:/project/CarpFinder/bin/CheckRelease/`.
- **Villages**
  - Sky ruins (`raise == false`) stay flat and keep their flat roof entities.
  - Max depth is 3: four levels, the roof's included.
  - There are no railings.
  - Every stair has a ring of empty floor on its own storey, and round its hole above.

## Review Focus

1. **One-storey buildings get a pitched roof level.** A village with only one-storey buildings now has an upper level
   (depth 1) of roofs alone. Upstairs encounters, airship rising and the roof cast must cope with a level that has no
   rooms (Task 1 tests).
2. **No double roof.** A building with a pitched roof must not also have the flat roof entity on its ground tiles
   (Task 1 test).
3. **The ruin rule over a one-storey building.** The roof falls in more often within a tile of a fallen wall, as the
   flat roof did (Task 1 test).
4. **A detached lower level.** When a level leaves a network, the roofs cast on it go (Task 2 test).
5. **Bridge ownership.** A bridge never ends on a balcony of the building it starts from, decided by who owns the
   balcony, not by what it touches (Task 2 test).

---

### Task 1: A pitched roof on every building

**Files:**
- Modify: `Content.Shared/_CF/Adventure/Generation/CFHouseShaper.cs` (`Shape`)
- Modify: `Content.Shared/_CF/Adventure/Generation/CFHouseShaper.Roofs.cs` (`PitchedRoofs`)
- Test: `Content.IntegrationTests/Tests/_CF/Adventure/CFHouseShaperTest.cs`
- Test: `Content.IntegrationTests/Tests/_CF/Adventure/CFVillageStoreyTest.cs`, only if a test there assumes that only
  raised buildings have upper levels.
- Docs: `.agent/adventures.md` ("Storeys, balconies and bridges"), and the village storeys entry in `.agent/roadmap.md`.

**Interfaces:** none new.

**Behaviour:**
- With `raise`:
  - Every non-prefab building whose material has a `RoofTile` gets `PitchedRoofs` at depth `building.Storeys`, which is
    1 for a one-storey building. It gets no flat roof entity.
  - A material with no `RoofTile` keeps the flat roof when it has one storey.
- Without `raise`: unchanged. Flat roofs, no upper levels.
- Over a one-storey building, a roof tile is left out with chance 0.6 within one tile (8-neighbourhood) of a
  `Building.Gaps` tile, and with `gen.RoofHoleChance` elsewhere. That is the rule `FlatRoof` uses.
- Over a raised building the current rule stays: a gap only over a hole in the top storey's floor.
- Ramps keep their current rule.

- [ ] **Step 1: Write the failing tests** in `CFHouseShaperTest`.
  - `EveryBuildingHasAPitchedRoofAbove` (`[Range(0, 19)] int seed`, on `BuildRaised`): every non-prefab building's
    footprint has roof-tile floor on `Level(ground, storeys)`, where `storeys` is the building's storey count. One-storey
    buildings must be among them over the range. Read the storey count the way the existing roof test does, or from
    the levels.
  - `NoFlatRoofUnderAPitchedOne` (`[Range(0, 19)]`): no `Roof` (the flat roof test entity) stands on the ground inside
    any footprint of a building with a pitched roof.
  - `AOneStoreyRoofFallsInByAFallenWall`: over 20 seeds, one-storey roofs are missing more often within 1 of a gap than
    elsewhere. Rewrite `AFailedBuildingHasARuinedRoofLikeItsNeighbours` this way, measured per building and only on
    buildings of one storey, which also settles that test's deferred minor.
  - `FlatUnlessAsked` must still pass unchanged.
- [ ] **Step 2: Run** `CFHouseShaperTest`. The new tests fail.
- [ ] **Step 3: Implement it.** Update the `PitchedRoofs` summary, which now says one-storey buildings are left alone.
- [ ] **Step 4: Run** these classes, one call each, and fix what they show:
  - `CFHouseShaperTest`
  - `CFVillageStoreyTest`
  - `CFAdventureSiteTest`
  - `CFMegaDungeonTest`
  - `CFAirshipVoyageTest`
  - `CFZLevelRoofCastTest`
- [ ] **Step 5: Update the docs.**
  - In `adventures.md`, every building has a pitched roof, and sky ruins keep flat ones.
  - Add a line to the roadmap's village storeys entry: done on 12 December 2026, not played yet.
- [ ] **Step 6: Commit** "Every village building has a pitched roof, one storey or three".

### Task 2: The deferred minors

**Files:**
- Modify: `Content.Server/_CF/ZLevels/Roof/CFZLevelsRoofSystem.cs`
- Modify: `Content.Shared/_CF/Adventure/Generation/CFHouseShaper.Storeys.cs`, `CFHouseShaper.Bridges.cs`,
  `CFHouseShaper.cs` (the `Building` class)
- Test: `Content.IntegrationTests/Tests/_CF/ZLevels/CFZLevelTileChangeTest.cs`, `CFZLevelRoofCastTest.cs`
- Test: `Content.IntegrationTests/Tests/_CF/Adventure/CFHouseShaperTest.cs`

**Interfaces:**
- Produces: `public readonly Dictionary<int, HashSet<Vector2i>> Balconies = new();` on `CFHouseShaper.Building`. These
  are the balcony tiles that building hung, per depth.
- `CFSiteShape.Balconies` is unchanged.

Fix each item. Use a test where one is named.

1. **Tile-change tests reach distinct guards.** `CFZLevelTileChangeTest`'s map test repeats the grid test, because
   deleting a map deletes its grid.
   - Replace it with a test that reaches a guard of its own. For example, a live grid on the upper map whose lower map
     in the network is being deleted, which exercises the `TerminatingOrDeleted(mapBelow)` skip in the roof handler.
   - If a guard cannot be reached from a test, say so in the report.
2. **`Reaches` once per grid.** It is computed for every tile. Work out each grid's world box once, per grid per pass,
   in both `OnTileChanged` and `RecalculateMapRoofs`.
3. **A detached lower level loses its cast roofs.**
   - Handle `CFMapRemovedFromZNetworkEvent`: un-roof every tile in `Cast` on the grids of the removed map, and empty
     `Cast`. Check the event's signature and that this pair is not already subscribed.
   - Test `ALevelLeavingTheNetworkLosesItsCastRoofs` in `CFZLevelRoofCastTest`. Remove the lower map through the network
     API the z-level system offers, then assert the tile it had cast is no longer roofed.
4. **One spelling of `Vector2`.** `CFZLevelsRoofSystem` adds `using Vector2 = System.Numerics.Vector2;` but `GridTile`
   still writes `System.Numerics.Vector2`. Use one form throughout the file.
5. **`NothingWasDeletedToMakeRoom` must fail on the old code.**
   - Check it against the shaper at commit `e5d0538ad5`, the one before the restructure. Copy those files to a scratch
     place, or use `git stash`/`git show` on the shaper files only, and restore them afterwards.
   - If it passes there, make it a test that would fail. For example: on every level, every row and every `beside` pair
     a room kind places is whole. Or: the tile just inside every balcony and bridge doorway holds nothing, and the
     room behind it still has every item the kind's `min` asks for that fits.
   - Record the RED run against the old shaper in the report.
6. **Narrow the stair rings to the spec.** Today both rings are kept clear at both depths.
   - At the stair's own depth, keep `Around(tile)`.
   - At the depth above, keep `Around(tile)` and `Around(tile + climb)`. The ring round the hole, and room to walk off
     the arrival.
   - `CutHoles`' protection stays as it is.
   - The stair tests must still pass.
7. **Who owns a balcony.**
   - `Balconies` records each balcony's tiles on its building (`Building.Balconies[depth]`).
   - The balcony bridges in `Bridges` land only on a balcony owned by a different building than `lo`. Drop `AdjacentTo`.
   - Test `ABridgeNeverEndsOnItsOwnBuildingsBalcony`: over seeds 0 to 59, for every bridge ending on a balcony, find the
     balcony's entry in `shape.Balconies`. Its building, the one whose footprint holds the balcony's doorway (the wall
     tile next to the balcony that is now open), is not the building whose doorway starts the bridge.
   - Update the `.agent/adventures.md` line to say ownership is recorded, not inferred.
8. **One bridge option type.**
   - Replace the `(Gap, Which)` dispatch in `Bridges` with one small private record or struct for both kinds of option,
     sorted by length.
   - Build the balcony `depths` set once, not once per building.
9. **The core falls back within its building.** `OffKeepClear` in `CFAdventureSiteSystem.cs` falls back to the
   nearest free walkable tile anywhere when the last room has none free. Make it first try the nearest such tile inside
   any room of the same site, and only then anywhere.

- [ ] **Step 1:** Write the new and changed tests for items 1, 3, 5 and 7. Run them and record each RED, against the
  old shaper for item 5.
- [ ] **Step 2:** Make the changes.
- [ ] **Step 3: Run** these classes, one call each:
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

  Then run the Release build and expect `Build succeeded`. Delete the build folders.
- [ ] **Step 4: Commit** "Village storeys: the leftover minor fixes", in one or two commits.

### Task 3: The landing road joins the village's streets

The user's report, 12 December 2026: "the cobble stone street should connect to the airship cobblestone street, at
this moment they dont".

**Why the road misses:** on a planet, `CFAdventureSiteSystem` picks a village's entrance with no axis. It takes
`Nearest(main, approach)`, the walkable tile nearest the landing pad, which is usually a yard corner and not a street.
`CFPlanetSystem.ClearPath` then lays a straight 3-wide cobblestone road from the pad to that tile. In the mega
dungeon, the village is stage 0 and its entrance comes from `Toward(...)` on the edge, which has the same problem.

**Files:**
- Modify: `Content.Shared/_CF/Adventure/Generation/CFSiteShape.cs`
- Modify: `Content.Shared/_CF/Adventure/Generation/CFHouseShaper.cs` (`Streets`/`Shape`)
- Modify: `Content.Server/_CF/Adventure/CFAdventureSiteSystem.cs` (entrance choice)
- Modify: `Content.Server/_CF/Adventure/CFPlanetSystem.cs` (`ClearPath`)
- Test: `Content.IntegrationTests/Tests/_CF/Adventure/CFAirshipVoyageTest.cs`, `CFHouseShaperTest.cs`

**Interfaces:**
- Produces `public readonly List<(Vector2i Tile, Vector2i Out)> Gates = new();` on `CFSiteShape`. Each gate is a
  street's mouth: the middle tile of a street where it meets the village's edge, and the way out of the village there.

**Behaviour:**
- **Gates:** `CFHouseShaper` records a gate at the end of each main street (four) and of each side street, where the
  street meets the area's edge.
- **Picking the entrance:** when a shape has gates and no `shape.Entrance`, the server uses a gate.
  - With no axis (a planet), it takes the gate nearest the approach.
  - With an axis (a mega dungeon stage), it takes the gate whose `Out` is `-along`, or the best by the existing
    `Toward` scoring.
  - The chosen tile must be in `main`. Otherwise it falls back to today's rule.
- **The road comes in straight down the street.** `ClearPath` takes an optional `Vector2i? arriveFrom`, the gate's
  `Out`.
  - With it, the road goes from the pad to a point a fixed number of tiles outside the gate along `Out`, then straight
    in to the gate. Use `RoadLeadIn = 8`; the name and value are the builder's call, as a const.
  - So the cobblestone joins the street end to end, 3 wide on 3 wide.
- **The road keeps off the site.** It never lays a tile on the site's own floor: buildings, streets and yards stay as
  the site laid them. The road stops where it meets them. This needs the site's floor or bounds on `CFSiteLayout`, or
  a skip set passed in; that choice is the builder's.
- **Everything else is unchanged.** Caves, dungeons, crypts and forests have no gates and keep their entrance rule as
  it is.

- [ ] **Step 1: Write the failing tests.**
  - `CFHouseShaperTest.EveryMainStreetEndsInAGate` (`[Range(0, 9)]`): the shape has at least 4 gates. Each gate tile is
    a street tile on the area's edge, and `tile + Out` lies outside the area.
  - `CFAirshipVoyageTest.AVillageRoadJoinsItsStreets`, modelled on `AForestTrailTakesTheRoadOnToTheCore`. Generate the
    adventure that builds the Houses site on a planet, then flood-fill from the landing point over tiles of the road's
    and the street's tile types only. Assert it reaches the village's well or plaza: the village's `middle`, or the
    tiles next to the well entity.
  - If the mega dungeon's village needs its own check, add `CFMegaDungeonTest` coverage the same way, from the landing
    point to the first stage's plaza.
- [ ] **Step 2: Run them.** They fail.
- [ ] **Step 3: Implement** as above.
- [ ] **Step 4: Run** these classes, one call each: `CFHouseShaperTest`, `CFAirshipVoyageTest`, `CFMegaDungeonTest`,
  `CFVillageStoreyTest`, `CFAdventureSiteTest`.
- [ ] **Step 5: Update the docs.** In `.agent/adventures.md`, a village's road comes in down one of its streets. Add the
  same as a line in the roadmap's village storeys entry.
- [ ] **Step 6: Commit** "The landing road comes in down a village street".
