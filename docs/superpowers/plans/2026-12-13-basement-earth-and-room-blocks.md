# Basement Earth, Tunnels, Room Blocks and Ladders Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Village basements sit in solid, unbreakable earth with no void; some are joined by 3-wide dirt tunnels; the
catalog's room blocks fit any room at least their size without leaving rooms sparse; small houses rise by ladder.

**Architecture:** The basement level becomes a biome map of dirt floor and indestructible earth walls (as CP14's
`CP14CavesIndestructibleFill`), with cellars, crypts and tunnels reserved and dug out. Tunnels are shaped in the pure
shaper (`CFHouseShaper.Basements`). Room blocks move from exact-size to fit-within with best placement in
`CFRoomDresser`. Ladder spots are widened in `CFHouseShaper.Storeys`.

**Tech Stack:** C# on RobustToolbox ECS (CarpFinder, an SS14 fork), YAML prototypes, NUnit integration tests.

**Spec:** `docs/superpowers/specs/2026-12-13-basement-earth-and-room-blocks-design.md`. Background: "Floor plans and
basements" and "Storeys, balconies and bridges" in `.agent/adventures.md`, and `.agent/zlevels.md`.

## Global Constraints

**Repository**
- Work on branch `Beta` in place, and commit by path (`git commit -- <paths>`). Never push or merge.
- The RobustToolbox submodule has an uncommitted change by the user. Never stage, commit, reset or edit it.
- Other workers have uncommitted edits in the tree. Never stage, commit, stash or revert anything you did not write.
  Today: `.agent/Projectinstructions.md`, `.agent/codebase.md`, `.agent/roadmap.md`, `CFMapPenaltyTest.cs`,
  `CFActionPoolSystem.cs`, `CFManeuverSystem*.cs`, `CFConditionSystem.cs`, `CFUtilityEffects.cs`, `CFAttackMap.cs`,
  `strikes.yml`, `Resources/mapprefabs.txt`. Do not edit those three `.agent` files; the controller adds their lines.
- Those uncommitted maneuver edits make `CFZLevelTest.AGrabCarriedUpALevelHoldsWithoutANewRoll` fail about 2 runs in 3.
  It is not yours: report it, do not fix it.

**Code style**
- CF code in `_CF` folders, `Content.*.CF.*` namespaces, `CF` prefix on entity ids. `[Dependency]` non-readonly in
  partial classes; `[SubscribeLocalEvent]` on handlers, checking the component+event pair is not already taken.
- No collection expressions that build a `List<T>`. No `stackalloc` or `Span<T>`.
- A change in a CrystallEdge z-level file keeps its eshhhed credit header.
- Use existing prototypes; the only new entity is `CFWallDirtIndestructible`, and the only new biome template is the
  basement earth fill.

**Builds and tests**
- Build into `bin/Check` only:
  `dotnet build Content.IntegrationTests/Content.IntegrationTests.csproj -c Tools -p:OutputPath=C:/project/CarpFinder/bin/Check/ -clp:ErrorsOnly -nologo`.
- Test one filter per call, in the foreground: `dotnet test bin/Check/Content.IntegrationTests.dll --filter "FullyQualifiedName~X"`.
- Release: the same build with `-c Release -p:OutputPath=C:/project/CarpFinder/bin/CheckRelease/`, not at the same
  time as the Tools build. Delete both folders when done.
- Never run the YAML linter or `SpawnAndDirtyAllEntities`. Never weaken an existing assertion; if a pinned seed must
  change, keep the assertion and say which.

**Village rules that still hold**
- Every stair has a 3×3 ring of plain floor on its own level and round its hole above; crates and the core keep off
  rings (`KeepClear`). Ladders keep their front tile and step-off tile clear.
- Sky ruins (`raise == false`) stay flat. At least one encounter stays on the ground. A village's encounter count and
  budget are unchanged.
- Every tavern cellar has giant rats and every church crypt undead (`basementEncounters: 2`).

## Review Focus

1. **Breaking out.** A player who breaks a cellar wall (or strikes, picks or casts at the earth) meets indestructible
   earth, never the void (Task 1 test).
2. **Far-off ground.** A mob or item on the planet away from players, on a tile that unloads, must not fall into the
   earth level or be deleted (Task 1 test).
3. **Going down still works.** A body over a basement stair or ladder hole still reaches the basement (Task 1 test).
4. **A tunnel never cuts a stair ring, a ladder clearance or another basement**, and both ends open into their cellars
   through a doorway (Task 2 test).
5. **A room laid from a block is never sparse**: it gets at least three quarters of the block's pieces, or its normal
   `items` (Task 3 test).

---

### Task 1: Solid earth round basements

**Files:**
- `Resources/Prototypes/_CF/Entities/Structures/Walls/natural.yml`: `CFWallDirtIndestructible` (earth wall sprite,
  `CFBaseWall` parent, no `Destructible`, no `CFWorkable`). Check `CFCombatBridgeSystem`, `CFStrikeSystem` and
  `CFObjectBreakSystem` so a Strike or spell cannot reduce it to nothing; give it whatever marker those already honour
  for unbreakable things, or add the smallest one.
- A `biomeTemplate` `CFBasementEarthFill` (in `Resources/Prototypes/_CF/Adventure/planet_biomes.yml` or beside it):
  `CFFloorDirt` floor, `CFWallDirtIndestructible` entity layer, threshold −1, as `CP14CavesIndestructibleFill` in
  `C:\project\crystall-punk-14\Resources\Prototypes\_CP14\Procedural\fill.yml`.
- `Content.Server/_CF/Adventure/CFAdventureSiteSystem.Levels.cs` (`BuildLevels`): the depth −1 level gets the biome and
  no `CFVoid`; every tile the basement shape uses (floor, walls, stair rings, holes, and Task 2's tunnels) is reserved
  so the biome never grows into it. It stays roofed and dark. Look at `CFPlanetSystem.Reserve` and
  `BiomeSystem.ReserveTiles` for the pattern.
- `Content.Shared/_CF/ZLevels/CFSharedZLevelsSystem.Movement.cs`: on a map with a `Biome`, an empty tile is an opening
  only where the site dug a hole on purpose (the basement stair and ladder holes it reserved and emptied), not wherever
  the level below has floor. Keep storey holes on maps without a biome unchanged.

**Tests** (in `CFVillageStoreyTest` or `CFBasementHoleTest`):
- `TheBasementSitsInUnbreakableEarth`: in a raised village, next to a cellar wall on the basement level a player stands
  near, there is earth floor and a `CFWallDirtIndestructible`; striking it, working it with a pick and calling
  `CFObjectBreakSystem.Break` on it leave it standing; there is no `CFVoid` on the basement map.
- `BrokenCellarWallsShowEarth`: delete a cellar's outer wall; the tile behind it is earth wall, not empty.
- `AnEmptiedPlanetTileDropsNothingIntoTheBasement` (exists): still passes with earth below.
- `ABasementIsBelowThePlanet` (exists): a body over the stair hole still goes down.

- [ ] **Step 1:** Write the tests, show RED.
- [ ] **Step 2:** Implement.
- [ ] **Step 3:** GREEN on `CFVillageStoreyTest`, `CFBasementHoleTest`, `CFAdventureSiteTest`, `CFVoidTest`,
  `CFZLevelTest` (see the known grab failure), `CFAirshipVoyageTest`, `CFMegaDungeonTest`.
- [ ] **Step 4:** Commit "Basements are dug out of unbreakable earth, with no void round them".

### Task 2: Tunnels between basements

**Files:** `Content.Shared/_CF/Adventure/Generation/CFHouseShaper.Basements.cs` (and the generator data in
`CFSiteGenerator.cs` / `sites.yml` if a count is configurable: `basementTunnels`, default 0, Houses 2).
- After basements are dug, pick up to `basementTunnels` pairs of basements whose doorways are nearest each other, each
  basement in at most one tunnel. A tunnel is 3 tiles wide, dirt floor (`CFFloorDirt`), straight or with one bend, and
  ends at a doorway cut in each cellar's outer wall (a plain gap, or the material's door). It must not cross another
  basement's footprint, a stair ring, a ladder clearance or a hole; if no route fits, that pair gets no tunnel.
- Tunnel tiles are part of the basement level's shape, so Task 1 reserves them and they are roofed and dark.
- Tunnels hold no encounter and no crate (`KeepClear` or their own set); a little rubble or a cobweb is allowed.

**Tests** (in `CFHouseShaperTest`, pure):
- `BasementsAreJoinedByTunnels`: over 20 seeds of a village with `basementTunnels: 2` and at least two basements, most
  villages have a tunnel; every tunnel is 3 wide, its tiles are dirt floor, and its two ends reach the two cellars'
  floors through a doorway (flood fill).
- `ATunnelCutsNoRingOrOtherCellar`: no tunnel tile lies on a stair ring, ladder clearance, hole, or a third basement.
- A game test in `CFVillageStoreyTest`: the real raised village builds its tunnels on the earth level and a creature
  can path from one cellar to the other.

- [ ] Steps: RED, implement, GREEN on `CFHouseShaperTest`, `CFVillageStoreyTest`, `CFBasementHoleTest`, commit
  "Some village basements are joined by dirt tunnels".

### Task 3: Room blocks fit within, and never leave a room sparse

**Files:** `Content.Shared/_CF/Adventure/Generation/CFRoomDresser.cs` (`TryLayout`), `CFHouseShaper.cs` (`Lay`,
`BackKind`), `Resources/Prototypes/_CF/Adventure/site_rooms.yml`.
- `TryLayout` takes a room at least the block's interior size in either orientation, places it against the back wall,
  and tries every offset along the back wall (centred first). The placement landing the most pieces wins. If fewer than
  three quarters of the block's pieces land (KeepClear, doorways, `SafeToBlock`), the block is not used and the room
  falls back to `items` (or another block that does better).
- `Lay`/`BackKind`: when a House back row is wide enough, a back room may take a 5-wide slot (so a 5×3 block such as
  Master Suite, Hearth & Prep Room or Dining Alcove fits a Bedroom, Kitchen or Parlor), and a small kind (Pantry,
  Washroom, CrampedBedroom) may take a 3-wide slot when one of its blocks is 3×3. Keep `HousesHaveMoreSmallerRooms`
  (average ≥ 3 rooms) passing.

**Tests** (in `CFHouseShaperTest` and `CFVillageStoreyTest`):
- `ABlockFitsALargerRoom`: a 3×3 block in a 5×4 room lands all its pieces against the back wall, the rest plain floor.
- `ASparseBlockFallsBackToItems`: a room where a KeepClear ring covers half the block's tiles gets its `items`, not a
  half-laid block.
- `EveryCatalogBlockAppears`: over 40 seeds of the real raised village, every catalog block (all 10, by its layout
  index) is laid at least once. If one cannot fit any real room even so, say which and why rather than forcing it.

- [ ] Steps: RED, implement, GREEN on `CFHouseShaperTest`, `CFVillageStoreyTest`, `CFBuildingPlan`, commit
  "Room blocks fit any room big enough, at their best placement, and never leave a room sparse".

### Task 4: Small houses rise by ladder

**Files:** `Content.Shared/_CF/Adventure/Generation/CFHouseShaper.Storeys.cs` (`LadderSpots`, the stair-then-ladder
fallback), `CFHouseShaper.cs` if the choice of which buildings may rise excludes small ones.
- Measure first: over 40 seeds of the real raised village, count buildings chosen to rise, how many got a stair, a
  ladder, or neither, and why the ladder failed (no inner wall, no open floor above, ring overlap). Put the numbers in
  the report.
- Widen ladder spots within the ladder rule: an inner wall or any wall that never falls; front tile and step-off tile
  clear; no overlap with stair rings. A building too small for a stair ring that is chosen to rise must get a ladder
  whenever its material has one.

**Tests** (in `CFHouseShaperTest`):
- `SmallHousesRiseByLadder`: over 40 seeds, at least three quarters of the buildings that are chosen to rise and have
  no stair spot rise by ladder; every ladder hangs on a wall that does not fall, with its front and step-off clear.
- The existing ladder tests (`ALadderOnlyMaterialRisesByLadder` and the ladder rule tests) still pass.

- [ ] Steps: RED, implement, GREEN on `CFHouseShaperTest`, `CFVillageStoreyTest`, `CFBuildingPlan`, commit
  "Small houses that have no room for a stair rise by ladder".

### Task 5: Docs and checks

**Files:** `.agent/adventures.md` and `.agent/zlevels.md` only.
- [ ] **Step 1:** Update "Floor plans and basements": the earth fill (and why: CP14's method, cost bounded by chunk
  loading), the falling rule, tunnels, room blocks fit-within and the sparse rule, ladders for small houses. Remove
  gaps that are now closed.
- [ ] **Step 2:** Release build and every class named above. Expect all to pass (apart from the known grab test).
- [ ] **Step 3:** Commit "Docs: basement earth, tunnels, room blocks and ladders".
