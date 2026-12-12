# Village Storeys Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Generated villages on planets get buildings of 2 or 3 storeys with stairs, ruined upper floors with holes, balconies, 1-tile bridges between upper storeys, monsters upstairs, and pitched roofs on a level of their own, all linked as z-levels.

**Architecture:** `CFHouseShaper` (pure) fills `CFSiteShape.Upper`, one `CFSiteShape` per depth 1 to 4, beside the ground shape. `CFAdventureSiteSystem.BuildStage` makes one sky map with one anchored grid per depth, lays each with the existing `Lay`, puts the upstairs encounters there, and hands the maps back on `CFSiteLayout`. `CFPlanetSystem.Generate` links the planet map and those maps into a z-network that the navigator already deletes on the way home.

**Tech Stack:** C# on RobustToolbox ECS, YAML prototypes, NUnit integration tests (`Content.IntegrationTests`).

**Spec:** `docs/superpowers/specs/2026-12-12-village-storeys-design.md`

## Global Constraints

- At most 3 storeys. The pitched roof sits on the level above the top storey, so depths run 1 to 4.
- No railings anywhere: balconies, bridges and the hole over a stair are open at the edge (the user's choice, 12 December 2026).
- Upper floors and bridges may have holes. Every room of every upper storey stays reachable on foot from its stair's arrival tile. A bridge may be broken.
- Each upper level is a map holding a grid, never a map that is a grid. The grid gets inherent `Gravity` and `CFAnchoredGrid`, and the map `CFOutdoorsSystem.ApplySkyWorld`.
- Upper storeys are only built when the caller asks: planets and the mega dungeon's village stage do; `BuildRuin` and the rift's blank-map `Generate` do not.
- Upstairs encounters are taken from the site's own `encounters`, so the XP budget stays the same. One with no upper room goes on the ground. Hazards and the core stay on the ground.
- Monsters do not chase between levels. This is known, and noted in `roadmap.md` and `adventures.md` as to be patched.
- The airship may rise at a village. `CFAirshipHelmSystem` is not changed.
- `CFZLevelStairs*` climbs north at rotation 0, and the creature arrives on the tile north of the stair, one level up. The tile above the stair is left open. For a climb direction `d`, the rotation is `CFHouseShaper.Turn(-d)`.
- CF code goes in `_CF` folders, with `CF` names and the `Content.*.CF.*` namespace. `[Dependency]` fields are never `readonly`.
- Never build `Content.Shared` alone. Build with `dotnet build -c Tools -clp:ErrorsOnly -nologo`. Run tests with `dotnet test Content.IntegrationTests/Content.IntegrationTests.csproj -c Tools --no-build --filter "FullyQualifiedName~<Name>"`.

## Review Focus

1. **A planet that fails after its upper maps were made** (its layout comes out too small, or its map is deleted mid-build) must not leave orphan maps behind. Expected: `BuildStage` and `CFPlanetSystem.Generate` delete every upper map they made on any failure path. Test in Task 5: `AFailedVillageLeavesNoUpperMaps`.
2. **Mega dungeon offsets.** The village stage is built at a stage position, not the origin, so its upper floors must line up over its buildings. Test in Task 5: `TheMegaVillageHasUpperFloorsOverItsBuildings`.
3. **A roof ramp at the top of the stack** must not lift a creature into a level that does not exist, or throw. Test in Task 5: `ACreatureOnTheRoofStaysOnTheRoof`.
4. **An airship rising beside a raised building.** Expected: refused where its hull would overlap upper floor, allowed over open air. Test in Task 5: `AShipRisesOnlyWhereNoUpperFloorIsInTheWay`.
5. **Monsters placed on a hole** would fall the moment they spawn. Expected: upstairs encounters only stand on upper `Walkable` tiles that are not `Occupied`. Test in Task 5: `UpstairsMonstersStandOnUpperFloor`.

---

## File Structure

| File | Change |
|---|---|
| `Content.Shared/_CF/Adventure/Generation/CFSiteShape.cs` | Add `Upper` |
| `Content.Shared/_CF/Adventure/Generation/CFSiteGenerator.cs` | New fields on `CFHousesGenerator`, `CFBuildingType`, `CFHouseMaterial` |
| `Content.Shared/_CF/Adventure/Generation/CFHouseShaper.cs` | Becomes `static partial`. `Shape` takes `bool raise`. `Build` stops placing roof entities on raised buildings |
| `Content.Shared/_CF/Adventure/Generation/CFHouseShaper.Storeys.cs` | New: upper storeys, stairs, holes, upper rooms |
| `Content.Shared/_CF/Adventure/Generation/CFHouseShaper.Roofs.cs` | New: pitched roofs |
| `Content.Shared/_CF/Adventure/Generation/CFHouseShaper.Bridges.cs` | New: balconies and bridges |
| `Content.Server/_CF/Adventure/CFAdventureSiteSystem.cs` | `GenerateOn` and `BuildStage` take `upperLevels`. New `CFAdventureSiteSystem.Upper.cs` for the maps and upstairs encounters. `CFSiteLayout.UpperMaps` |
| `Content.Server/_CF/Adventure/CFAdventureSiteSystem.Mega.cs` | Passes `upperLevels` to the village stage and gathers its maps |
| `Content.Server/_CF/Adventure/CFPlanetSystem.cs` | Links the levels. `CFPlanet.Network` |
| `Content.Server/_CF/Adventure/CFAirshipNavigatorSystem.cs` | Passes `built.Network` into `CFDestination` |
| `Resources/Prototypes/_CF/Adventure/sites.yml`, `site_rooms.yml` | Village data, upper room kinds |
| `Content.IntegrationTests/Tests/_CF/Adventure/CFHouseShaperTest.cs` | Shaper tests |
| `Content.IntegrationTests/Tests/_CF/Adventure/CFVillageStoreyTest.cs` | New: game tests |
| `.agent/adventures.md`, `.agent/roadmap.md`, `.agent/codebase.md` | Docs |

---

### Task 1: Upper storeys with stairs and rooms

**Files:**
- Modify: `Content.Shared/_CF/Adventure/Generation/CFSiteShape.cs`, `CFSiteGenerator.cs`, `CFHouseShaper.cs`
- Create: `Content.Shared/_CF/Adventure/Generation/CFHouseShaper.Storeys.cs`
- Modify: `Content.Server/_CF/Adventure/CFAdventureSiteSystem.cs` (call site only: pass `raise: false` for now)
- Test: `Content.IntegrationTests/Tests/_CF/Adventure/CFHouseShaperTest.cs`

**Interfaces:**
- Produces:
  - `CFSiteShape.Upper : Dictionary<int, CFSiteShape>`: depth to that level's shape, in ground grid coordinates. An upper shape has `WallIn = false` and no `Ground`.
  - `CFBuildingType.Storeys : List<float>` (`[DataField]`): weights for 1, 2 and 3 storeys. Empty means always 1.
  - `CFHouseMaterial.Stairs : EntProtoId?` (`[DataField]`).
  - `CFHousesGenerator.UpperRooms : List<ProtoId<CFSiteRoomPrototype>>` (`[DataField]`): room kinds for upper storeys.
  - `CFHousesGenerator.UpperEncounters : int` (`[DataField]`, default 0). Read by the server in Task 5.
  - `CFHouseShaper.Shape(gen, kinds, prefabs, seed, middle, shape, bool raise = false)`. `kinds` must also hold the `UpperRooms` kinds.
  - `public readonly record struct CFHouseStair(Vector2i Tile, Vector2i Climb, int Depth)`, where `Depth` is the storey the stair stands on (0 for the ground). Exposed as `CFSiteShape.Stairs : List<CFHouseStair>` so tests and Task 2 can find each stair.
  - The `Building` class gets `int Storeys` and `CFHouseMaterial Material`, the latter set in `Build`.

- [ ] **Step 1: Write the failing tests** in `CFHouseShaperTest`. Add a `Storeys = [0, 1, 1]` House type and `UpperRooms = ["Upper"]` to a new `RaisedGenerator()`. Build with `raise: true` over seeds 0 to 19:
  - `FlatUnlessAsked`: `raise: false` on the same generator gives an empty `Upper`, and the ground shape equals the `raise: false` build of the old generator (same `Tiles` and `Entities`).
  - `NoBuildingRisesAboveThreeStoreys`: every `CFHouseStair` has `Depth` 0 or 1 (so at most 3 storeys), and some seed has a stair at depth 1. Do not test `Upper.Keys` here: Task 3 adds roof levels above the storeys.
  - `EveryStoreyHasAStairUpToIt`: for each depth `n` in `Upper`, each raised building's footprint on level `n` has exactly one `CFHouseStair` with `Depth == n - 1` inside it. On level `n` the stair tile is not in `Floor`, and `stair.Tile + stair.Climb` is in level `n`'s `Walkable`. On level `n - 1` the stair tile has a placement of `Stairs` with rotation `CFHouseShaper.Turn(-stair.Climb)`.
  - `NothingStandsBesideTheStairHole`: on both levels, nothing is in `Occupied` within one tile (8-neighbours) of the stair tile or the arrival tile.
  - `RaisedBuildingsLoseTheirGroundRoof`: no `Roof` placement on a raised building's ground footprint.
  - `UpperRoomsAreWalledWithDoors`: each level's `Rooms` lie inside raised footprints, and every room is reachable from the arrival tile over `Walkable` and `Crossable`.

- [ ] **Step 2: Run them and see them fail**

Run: `dotnet build -c Tools -clp:ErrorsOnly -nologo` then `dotnet test ... --filter "FullyQualifiedName~CFHouseShaperTest"`
Expected: compile errors on `Upper`, `Storeys`, `Stairs`, `raise`.

- [ ] **Step 3: Implement.** Add the fields. Make `CFHouseShaper` a `static partial class`. In `Shape`, when `raise` is true, roll each built (non-prefab) building's storeys from `Type.Storeys` before `Build`. `Build` skips the roof entities when `building.Storeys > 1`. After every building is built, call `private static void Storeys(CFHousesGenerator gen, IReadOnlyDictionary<string, CFSiteRoomPrototype> kinds, List<Building> buildings, CFSiteShape shape, System.Random random)` in `CFHouseShaper.Storeys.cs`. For each storey from 1 up to `Storeys - 1`, it:
  - floors the inside, walls the footprint's edge, and puts in windows and frames as `Build` does (reuse `Straight`). There is no front door and there are no gaps facing out.
  - splits the inside into 1 to 3 rooms from `UpperRooms`. Reuse the split in `Lay(Building, Random)` by giving it the upper rooms.
  - dresses the rooms with `CFRoomDresser`, as `Build` does.
  - picks the stair on the storey below: a back room's free floor tile against an inner wall, climbing away from that wall, with its arrival tile free on the storey above. If no tile fits, that storey and the ones above it are dropped from the building.

  Mark the stair, arrival and neighbouring tiles as taken before dressing, so nothing is placed there.

- [ ] **Step 4: Run the tests and see them pass**

Run: `dotnet test ... --filter "FullyQualifiedName~CFHouseShaperTest"`
Expected: all pass, the old ones too.

- [ ] **Step 5: Commit**

```bash
git add -- Content.Shared/_CF/Adventure/Generation Content.Server/_CF/Adventure/CFAdventureSiteSystem.cs Content.IntegrationTests/Tests/_CF/Adventure/CFHouseShaperTest.cs
git commit -m "Village buildings can rise two or three storeys, with stairs and rooms upstairs"
```

### Task 2: Holes in ruined upper floors

**Files:**
- Modify: `CFSiteGenerator.cs`, `CFHouseShaper.Storeys.cs`
- Test: `CFHouseShaperTest.cs`

**Interfaces:**
- Consumes: `CFSiteShape.Upper`, `CFSiteShape.Stairs` (Task 1).
- Produces: `CFHousesGenerator.FloorHoleChance : float` (`[DataField]`, default 0.06).

- [ ] **Step 1: Write the failing tests** (`RaisedGenerator()` with `FloorHoleChance = 0.3f`, seeds 0 to 19):
  - `UpperFloorsHaveHoles`: across the seeds, some raised footprint tile on an upper level that is neither wall nor stair hole is not in `Floor`.
  - `HolesNeverCutARoomOff`: every room on every level is still reachable on foot from its stair's arrival tile (BFS over `Walkable` and `Crossable`).
  - `NoHoleUnderFurnitureOrByTheStairs`: no upper placement stands on a tile outside `Floor`, and no hole is within one tile of a stair hole or an arrival tile.

- [ ] **Step 2: Run them and see them fail.** Expected: `UpperFloorsHaveHoles` fails.

- [ ] **Step 3: Implement** in `Storeys` after the stair is placed and before dressing. For each candidate inside tile, roll `FloorHoleChance`. Remove the tile from `Floor`, `Walkable` and `Tiles` only if a BFS from the arrival tile still reaches every room's floor without it (or use `CFSiteShape.SafeToBlock`, if it gives the same answer for removing a tile).

- [ ] **Step 4: Run the tests and see them pass.**

- [ ] **Step 5: Commit** with the message "Ruined upper floors have holes to fall through, never cutting a room off".

### Task 3: Pitched roofs on the level above

**Files:**
- Modify: `CFSiteGenerator.cs`
- Create: `Content.Shared/_CF/Adventure/Generation/CFHouseShaper.Roofs.cs`
- Test: `CFHouseShaperTest.cs`

**Interfaces:**
- Consumes: Task 1's `Building.Storeys`, `Building.Material`, and the upper shapes.
- Produces: on `CFHouseMaterial` (all `[DataField]`), `RoofTile : ProtoId<ContentTileDefinition>?`, `RoofRamp : EntProtoId?`, `RoofRampCorner : EntProtoId?` and `RoofRampInnerCorner : EntProtoId?`. Also `CFHousesGenerator.RoofHoleChance` is reused for missing roof tiles over the top storey's holes.

- [ ] **Step 1: Write the failing tests:**
  - `RaisedBuildingsHaveAPitchedRoofAbove`: for each raised building with `s` storeys, level `s` (one above its top storey, depth `s` since the ground is 0) has `RoofTile` on the footprint (bar holes), straight ramps on its edge tiles, and corner ramps on its corners. Nothing above level `s` covers that footprint.
  - `RampsSlopeDownOutward`: a straight ramp on the footprint's south edge has rotation `Turn(new Vector2i(0, -1))`, which climbs north, inward. Check one per side.
  - `MaxDepthIsFour`: no `Upper` key above 4.
  - `NoRoofOverAMissingCeiling`: where the top storey has a hole, the roof tile above it may be missing, but a ramp never stands on a tile with no `RoofTile`.

- [ ] **Step 2: Run them and see them fail.**

- [ ] **Step 3: Implement** `private static void PitchedRoofs(CFHousesGenerator gen, List<Building> buildings, CFSiteShape shape, System.Random random)`, called at the end of `Shape` when `raise` is true. Pick the pieces with `CFCliffRim.Pieces(high: interior shrunk by one, low: footprint rim)`. Map `CFCliffPiece.Straight`, `OuterCorner` and `InnerCorner` to `RoofRamp`, `RoofRampCorner` and `RoofRampInnerCorner`. Each piece stands on its low (rim) tile with the piece's `Rotation`. The stairs have no sprite offset, so do not use `DrawnOn`. Lay the roof tile on the whole footprint first, then drop roof tiles over the top storey's holes by `RoofHoleChance`, then leave out a ramp now and then by the same chance.

- [ ] **Step 4: Run the tests and see them pass.**

- [ ] **Step 5: Commit** with the message "Raised village buildings get a pitched roof on the level above".

### Task 4: Balconies and bridges

**Files:**
- Modify: `CFSiteGenerator.cs`
- Create: `Content.Shared/_CF/Adventure/Generation/CFHouseShaper.Bridges.cs`
- Test: `CFHouseShaperTest.cs`

**Interfaces:**
- Consumes: Task 1's upper shapes and `Building.Front`, `Building.Footprint` and `Building.Storeys`.
- Produces: on `CFHousesGenerator` (all `[DataField]`), `BalconyChance : float` (0.35), `MinBridges : int` (2), `MaxBridges : int` (4), `BridgeMaxLength : int` (8), `BridgeHoleChance : float` (0.15) and `BridgeTiles : List<ProtoId<ContentTileDefinition>>` (mismatched planks). Also `CFSiteShape.Bridges : List<(int Depth, List<Vector2i> Tiles)>` for tests.

- [ ] **Step 1: Write the failing tests** (`RaisedGenerator()` with the defaults above, seeds 0 to 29):
  - `BalconiesHangOverTheStreet`: some seed has a balcony. Each balcony tile on level `n` is outside every footprint and over ground `Floor` or `GroundTiles`. Each balcony touches its building's street-side wall at a doorway (a floor tile in that wall, with a door placement or none).
  - `BridgesAreStraightAndJoinTwoStoreys`: each bridge is 1 tile wide in a straight line, and its two ends are doorways in the walls of two different raised buildings at that depth (or a balcony tile).
  - `MostVillagesHaveABridge`: at least 70% of seeds have one or more bridges, and none has more than `MaxBridges`.
  - `BridgesStayOffOtherBuildings`: no bridge or balcony tile is inside a footprint.

- [ ] **Step 2: Run them and see them fail.**

- [ ] **Step 3: Implement** `private static void Balconies(...)` and `private static void Bridges(...)`, called from `Shape` after `Storeys` and before `PitchedRoofs`.
  - **Balconies:** 1 to 2 tiles deep and 3 to 5 long, centred on the street-side wall. Open a doorway in the wall (a door from `Material.Doors` half the time).
  - **Bridges:** pair raised buildings at the same depth whose facing walls are straight across, 2 to `BridgeMaxLength` apart, with no footprint between them. Take pairs nearest first, up to a random count in `MinBridges..MaxBridges`. Open a doorway at each end. Each tile is from `BridgeTiles`. With `BridgeHoleChance`, leave one middle tile out. Bridge tiles go in `Crossable`, not `Walkable`, so nothing is placed on them.

- [ ] **Step 4: Run the tests and see them pass.**

- [ ] **Step 5: Commit** with the message "Villages get balconies, and goblin-built bridges between upper storeys".

### Task 5: Building the levels in the game, with monsters upstairs

**Files:**
- Create: `Content.Server/_CF/Adventure/CFAdventureSiteSystem.Upper.cs`
- Modify: `CFAdventureSiteSystem.cs`, `CFAdventureSiteSystem.Mega.cs`, `CFPlanetSystem.cs`, `CFAirshipNavigatorSystem.cs`
- Modify: `Resources/Prototypes/_CF/Adventure/sites.yml`, `site_rooms.yml`
- Test: create `Content.IntegrationTests/Tests/_CF/Adventure/CFVillageStoreyTest.cs`

**Interfaces:**
- Consumes: `CFSiteShape.Upper`, `CFHousesGenerator.UpperEncounters`, `CFZLevelsSystem.CreateMapNetwork`, `TryAddMapsIntoNetwork` and `DeleteMapNetwork`.
- Produces:
  - `GenerateOn(site, grid, position, approach, partyLevel, partySize, seed, bool upperLevels = false)` and the same parameter on the private `BuildStage` and `Shape`, which pass `raise: upperLevels` to `CFHouseShaper.Shape`.
  - `CFSiteLayout.UpperMaps : Dictionary<int, EntityUid>?` (an init property), depth to map.
  - `private Dictionary<int, EntityUid> BuildUpper(CFAdventureSitePrototype site, Entity<MapGridComponent> ground, CFSiteShape shape, List<CFThreat> upstairs, int partyLevel, int partySize)` in `.Upper.cs`. It returns the maps it made.
  - `public void DeleteUpper(Dictionary<int, EntityUid>? maps)`.
  - `CFPlanet` gains `EntityUid? Network = null`.

- [ ] **Step 1: Add the data.**
  - `site_rooms.yml`: `CFSiteRoomPrototype`s `UpperBedroom`, `UpperStoreroom` and `UpperLoft`, with existing furniture such as beds, chests, crates and shelves (copy what the house's back rooms use).
  - `sites.yml`, on `Houses`:
    - `upperRooms`, `upperEncounters: 2`, `floorHoleChance`, `balconyChance`, the bridge fields, and `bridgeTiles: [ CFFloorOakWoodPlanks, CFFloorBirchWoodPlanks ]`.
    - `storeys: [ 0.55, 0.3, 0.15 ]` on House, Store and Workshop. Tavern and Temple get none.
    - Per material: `stairs` (`CFZLevelStairsWooden` for Wood and Birch, `CFZLevelStairsStone` for Stone), `roofTile` and the three ramp ids: Wood red, Birch green, Stone blue.

  `SkyRuinVillage` gets no new fields. It is never raised anyway.

- [ ] **Step 2: Write the failing tests** in `CFVillageStoreyTest` (a `GameTest`, on a planet built through `CFPlanetSystem.Generate` with the `Houses` site, party level 2, a fixed seed found while writing the test to raise buildings and make a bridge):
  - `AVillageLinksItsUpperLevels`: `CFPlanet.Network` is set. Its maps are the planet map at depth 0 and maps at 1 and above. Each upper map has one grid with `CFAnchoredGrid` and `Gravity` `Inherent`. The highest holds `RoofTile` tiles and a ramp entity.
  - `UpstairsMonstersStandOnUpperFloor`: at least one mob with `CFCombatant` and no player is on map 1, on a tile that has floor.
  - `GoingHomeDeletesEveryLevel`: `DeleteDestination(planet.Map, planet.Network)`, run ticks, every map is deleted.
  - `ACreatureOnTheRoofStaysOnTheRoof`: a hero spawned on a ramp on the top map, after 60 ticks, is still on the top map and has not crashed the server.
  - `AShipRisesOnlyWhereNoUpperFloorIsInTheWay`: `CFAirshipHelmSystem.Blocked(ship, map1)` is true with a test airship grid placed over a raised building, and false over open yard.
  - `AFailedVillageLeavesNoUpperMaps`: call `GenerateOn` with `upperLevels: true` on a grid deleted before the call returns, or on a site small enough to fail `MinimumTiles`. Afterwards, no map holds a grid with `CFAnchoredGrid` from it. Count maps before and after.
  - `TheMegaVillageHasUpperFloorsOverItsBuildings`: build `MegaDungeon` with `upperLevels: true`. Map 1 has floor tiles, and each has a ground wall or floor of a building under it, inside the village stage's area.
  - `AFlatRuinStaysFlat`: `BuildRuin` on `SkyRuinVillage` makes no extra maps.

- [ ] **Step 3: Run them and see them fail.** Expected: compile errors on `upperLevels` and `Network`.

- [ ] **Step 4: Implement:**
  - **`BuildUpper`:** for each depth in `shape.Upper`, ascending:
    1. `_maps.CreateMap(out _)`, `ApplySkyWorld`, then copy the planet map's `MapLightComponent` colour.
    2. Make a grid at the origin, then add `Gravity` with `Inherent = true` and `Enabled = true`. Anchor it with `CFAnchoredGridSystem.Anchor`, give it a `RoofComponent`, and remove `ImplicitRoofComponent`.
    3. `Lay(grid, upperShape)`.
    4. Place that level's share of `upstairs` in its encounter rooms, as `Populate` does: spots on `Walkable` minus `Occupied`, `PlanEncounter`, `SpawnTreasure`.
  - **`BuildStage`:** when `upperLevels` is set and the shape has upper levels, count the encounter rooms across them. Take `min(UpperEncounters, rooms)` threats off the end of the stage's threat list as `upstairs`, and pass the rest to `Populate`. Call `BuildUpper` after `Populate`. Put the maps on the returned layout. On every `return null` after `BuildUpper`, call `DeleteUpper`.
  - **`GenerateMega`:** pass `upperLevels` to every stage (only the Houses generator acts on it). Merge each stage's `UpperMaps` by depth. Two stages never both raise, but if they did, keep the first and delete the other's.
  - **`CFPlanetSystem.Generate`:** pass `upperLevels: true`. If the layout has `UpperMaps`, create a network named `Adventure z-network: <planet name>` and add the planet map at depth 0 plus every upper map. On a failure, delete the network or the upper maps before returning null. Set `CFPlanet.Network`.
  - **`CFAirshipNavigatorSystem`** line 197: `new CFDestination(built.Map, built.Landing, null, built.Network)`.

- [ ] **Step 5: Run the tests and see them pass**, then run the existing site tests.

Run: `dotnet test ... --filter "FullyQualifiedName~CFVillageStoreyTest|FullyQualifiedName~CFAdventureSiteTest|FullyQualifiedName~CFMegaDungeonTest|FullyQualifiedName~CFAirshipVoyageTest|FullyQualifiedName~CFHouseShaperTest"`
Expected: all pass.

- [ ] **Step 6: Commit** with the message "Village storeys, bridges and roofs are built as linked z-levels, with monsters upstairs".

### Task 6: Docs and the Release build

**Files:**
- Modify: `.agent/adventures.md`, `.agent/roadmap.md`, `.agent/codebase.md`

- [ ] **Step 1: Write the docs.**
  - `adventures.md`: extend the `CFHousesGenerator` row and add a section "Storeys, balconies and bridges". It says how storeys, stairs, holes, roofs, balconies and bridges are shaped, that only planets and the mega village get them, and that **monsters do not chase between levels yet; this is to be patched**.
  - `roadmap.md`: under "Loose ends", "Village storeys, 12 December 2026", built and not played yet, with what was left out (sky ruins stay flat, no railings by choice, no cellars) and a checkbox to play it. Under Step 5, 6e, a line saying that village upper storeys hold monsters that do not follow across levels, to be patched.
  - `codebase.md`: under Shared building blocks, a row "A building with upper storeys in a generated site": `CFSiteShape.Upper`, `CFHouseShaper.Storeys`, `upperLevels` on `GenerateOn`, `CFSiteLayout.UpperMaps`.

- [ ] **Step 2: Build in Release.**

Run: `dotnet build -c Release -clp:ErrorsOnly -nologo`
Expected: `Build succeeded`, with no `CS0108`, `CS8632` or `RA0033`.

- [ ] **Step 3: Run the YAML linter** to check that the new prototype fields are known.

Run: `dotnet run --project Content.YAMLLinter -c Tools`
Expected: no errors that name `sites.yml` or `site_rooms.yml`. 190 other errors were there before this work.

- [ ] **Step 4: Commit** with the message "Docs: village storeys, and the known gap that monsters do not chase between levels".
