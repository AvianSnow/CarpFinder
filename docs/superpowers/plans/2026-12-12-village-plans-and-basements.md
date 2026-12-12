# Village Floor Plans, Basements and Smaller Rooms Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development. Steps use checkbox (`- [ ]`) syntax.

**Goal:** Village buildings may come from hand-drawn ASCII plans. Taverns get a cellar with rats, churches a crypt with
skeletons, and houses sometimes a root cellar. Houses get more, smaller rooms, and room kinds hang paintings.

**Architecture:**
- The shape's levels are generalized to any depth, so a basement is depth −1, linked below the planet.
- A `buildingPlan` prototype is parsed by a pure shared class into a building's levels. The shared passes (holes,
  ruin, roofs, keep-clear, dressing) then treat plan and procedural buildings alike.
- Basements are a level of their own, with themed room kinds and creature pools.

**Tech Stack:** C# on RobustToolbox ECS (CarpFinder, an SS14 fork), YAML prototypes, NUnit integration tests.

**Spec:** `docs/superpowers/specs/2026-12-12-village-plans-and-basements-design.md`. The user's catalog is
`docs/superpowers/specs/2026-12-12-mapprefabs.txt`. Background: "Storeys, balconies and bridges" in
`.agent/adventures.md`.

## Global Constraints

**Repository**
- Work on branch `Beta` in place, and commit by path (`git commit -- <paths>`). Never push or merge.
- The RobustToolbox submodule has an uncommitted change by the user. Never stage, commit, reset or edit it.
- Other workers have uncommitted edits in the tree, and new ones may appear. Never stage, commit, stash or revert
  anything you did not write. Their files today include:
  - `.agent/Projectinstructions.md`, `.agent/codebase.md`, `.agent/roadmap.md`;
  - `CFMapPenaltyTest.cs`, `CFActionPoolSystem.cs`, `CFManeuverSystem*.cs`, `CFConditionSystem.cs`, `CFUtilityEffects.cs`,
    `CFAttackMap.cs`;
  - `strikes.yml`, `Resources/mapprefabs.txt`.
- Do not edit those three `.agent` files. The controller adds their lines.

**Code style**
- CF code lives in `_CF` folders with `Content.*.CF.*` namespaces.
- New prototype kinds have plain camelCase names, such as `buildingPlan`. Check the name is not taken upstream.
- `[Dependency]` fields are not readonly, and their classes are partial. Subscribe with `[SubscribeLocalEvent]`, and
  check that a component+event pair is not already subscribed.
- No collection expressions that build a `List<T>`. No `stackalloc` or `Span<T>`.
- Use existing entity prototypes only. Find furniture, barrels, coffins and paintings in
  `Resources/Prototypes/_CF/Adventure/site_rooms.yml` and in `Resources/Prototypes/_CF/Entities/`.
  - Paintings: the wallmount paintings in `Entities/Structures/Ported/Decorations/painting.yml`.
  - Coffins: `CFCrateCoffin`, `CFCrateCoffinRemains`, `CFSarcophagus`.
  - Rats: `CFMobGiantRat`.
  - Undead: the `Undead` creature pool in `Adventure/creatures.yml`.
  - Where a needed prototype does not exist, leave it out and say so. Never invent an asset.

**Builds and tests**
- The user's game may be running. Build into your own folder, with forward slashes:
  `dotnet build Content.IntegrationTests/Content.IntegrationTests.csproj -c Tools -p:OutputPath=C:/project/CarpFinder/bin/Check/ -clp:ErrorsOnly -nologo`.
- Test with `dotnet test bin/Check/Content.IntegrationTests.dll --filter "FullyQualifiedName~X"`: one filter per call,
  in the foreground. Delete `bin/Check` when done.
- The Release build is the same command with `-c Release -p:OutputPath=C:/project/CarpFinder/bin/CheckRelease/`.
- Never run the YAML linter or `SpawnAndDirtyAllEntities`.
- The `CFZLevelTest` climb tests can fail on a natural 20. If they do, rerun that class once.

**Village rules that still hold**
- Every stair has a 3×3 ring of plain empty floor on its own level, and its hole above has a ring of floor.
- Crates and the dungeon core keep off those rings (`KeepClear`).
- No railings.
- Upward depth is at most 3, and downward at most −1.
- Sky ruins (`raise == false`) stay flat: no basements, no upper levels.
- At least one encounter stays on the ground.
- A village's encounter count and budget are unchanged by basements: an encounter moves down, it is never added.

## Review Focus

1. **The hole down.** A basement stair's hole on the ground floor is an empty planet tile. A creature walking there must
   fall onto the basement stair's ring, not into nothing. Nothing may be built, furnished or crated on it. The biome
   must not regrow a tile there (Task 4 test).
2. **Plans out of line.** A catalog plan whose `^` and `v` do not line up, or whose stair lacks its ring, must fail at
   load in a test, not at generation (Task 2 test).
3. **Plans turned to face the street.** A plan rotated for a west-facing street must keep its stairs lined up and its
   door on the street (Task 3 test).
4. **Basement encounters.** They must take their creatures from the basement's own pool, rats or undead, at the moved
   encounter's budget, and never stand on a stair ring (Task 4 test).
5. **No basement on sky ruins**, and none in a village built with `raise == false` (Task 4 test).

---

### Task 1: Levels at any depth, and the review leftovers

**Files:**
- Rename, keeping behaviour: `CFSiteShape.Upper` → `Levels`, `CFSiteLayout.UpperMaps` → `LevelMaps`,
  `CFAdventureSiteSystem.BuildUpper` → `BuildLevels`, `DeleteUpper` → `DeleteLevels`, `UpperEncounterRooms` →
  `LevelEncounterRooms`, `CFPlanetSystem.LinkUpper` → `LinkLevels`.
  - Rename the file `CFAdventureSiteSystem.Upper.cs` → `CFAdventureSiteSystem.Levels.cs`.
  - Update every use in `Content.Server`, `Content.Shared` and the tests.
  - Update the doc text in `.agent/adventures.md` and `.agent/zlevels.md`.
- `LinkLevels` and `BuildLevels` accept negative depths, with no other change. A negative depth gets the same
  map-holding-grid treatment as an upper one: air, anchored grid, gravity, `RoofComponent`.
- The review leftovers:
  1. `CFVillageStoreyTest.BuildVillage(mustRaise: true)` asserts a stair exists, not merely a network.
  2. `.agent/adventures.md`, in the known gap about roof ramps: say it now covers every one-storey roof in a village
     with a taller building.
  3. The mega dungeon village's way on to the next stage starts at a gate. Use `PickGate` with `Out == along` before the
     `Toward(Edge(...))` fallback (`CFAdventureSiteSystem.cs` around line 250). Test it in
     `CFMegaDungeonTest.TheWayOnLeavesDownAStreet`: the exit tile is a gate tile facing `along`.

- [ ] **Step 1:** Write the two tests: the stair assertion, and `TheWayOnLeavesDownAStreet`. Run them and expect RED.
- [ ] **Step 2:** Rename, and make the exit change.
- [ ] **Step 3:** Run these classes: `CFHouseShaperTest`, `CFVillageStoreyTest`, `CFMegaDungeonTest`,
  `CFAdventureSiteTest`, `CFAirshipVoyageTest`, `CFZLevelRoofCastTest`.
- [ ] **Step 4:** Commit "Site levels go both ways, and the mega village leaves down a street".

### Task 2: The buildingPlan prototype and its parser

**Files:**
- Create: `Content.Shared/_CF/Adventure/Generation/CFBuildingPlanPrototype.cs` and
  `Content.Shared/_CF/Adventure/Generation/CFBuildingPlans.cs`. The second is a pure static parser with validation.
- Create: `Resources/Prototypes/_CF/Adventure/building_plan_legend.yml`, holding one default legend.
- Test: `Content.IntegrationTests/Tests/_CF/Adventure/CFBuildingPlanTest.cs`

**Interfaces it produces:**
- `[Prototype("buildingPlan")] CFBuildingPlanPrototype`, with these fields:
  - `ID`;
  - `Floors: Dictionary<int, List<string>>`, rows top to bottom, all floors the same width and height;
  - `Legend: ProtoId<CFBuildingPlanLegendPrototype>`, defaulting to `Default`;
  - `RoomKinds: Dictionary<char, ProtoId<CFSiteRoomPrototype>>`. This is optional: a room is named by a letter written
    on one of its floor tiles' rows, or the room-kind letters are left to Task 3's flood fill, whichever reads cleaner.
    Decide which and document it.
- `[Prototype("buildingPlanLegend")] CFBuildingPlanLegendPrototype`, with `Furniture: Dictionary<char, List<EntProtoId>>`
  and `Painting: List<EntProtoId>`, used for `P`.
- `CFBuildingPlans.Parse(CFBuildingPlanPrototype plan, CFBuildingPlanLegendPrototype legend) -> CFParsedPlan`. It holds,
  per depth: walls, windows, doors, open doorways, floor, holes (`v`), stairs (`^`, with the climb worked out), and
  furniture spots (tile, char, entity list), with painting walls marked.
- `CFBuildingPlans.Validate(...) -> List<string>`, the problems found; empty means valid. It checks:
  - every `^` at depth d has a `v` at depth d+1 on the same tile, and every `v` a `^` below it;
  - the 3×3 ring rule round each stair on its own level, and round each hole on the level above;
  - the stair has a climb whose low end and arrival are floor;
  - every floor tile reaches a door, or a stair or hole;
  - every floor has the same size;
  - depths lie in −1..3, and ground row 0 from the bottom has at least one `+`, the front door.

The legend is as in the spec. A space means nothing on that level.

- [ ] **Step 1: Write the tests.**
  - `ParsesALittlePlan`: an inline test plan with one stair. Assert the walls, door, stair climb and furniture spots.
  - `RejectsAPlanWhoseStairsDoNotLineUp` and `RejectsAStairWithoutItsRing`: inline plans; Validate returns a problem.
  - `EveryBuildingPlanIsValid`: every `buildingPlan` prototype validates. It passes vacuously until Task 3 adds plans.
- [ ] **Step 2:** Run them and expect RED. Implement the prototypes, the parser and the default legend, mapping each
  furniture letter to existing prototypes taken from `site_rooms.yml`. Run them and expect GREEN.
- [ ] **Step 3:** Commit "Building plans: a prototype for hand-drawn floors, and its parser".

### Task 3: Plans in the village, and the catalog imported

**Files:**
- Modify: `CFSiteGenerator.cs`. Add `Plans: List<ProtoId<CFBuildingPlanPrototype>>` and `PlanChance: float` to
  `CFBuildingType`.
- Modify: `CFHouseShaper*.cs`. A building that rolls a plan gets its footprint from the plan, turned so row 0's front
  door faces the street. Its levels, rooms (by flood fill between walls and doors), stairs, holes, furniture and
  paintings come from the parsed plan.
  - It then goes through the same holes, ruin (gaps, broken windows, rubble), pitched roof above its top floor,
    keep-clear, balconies, bridges and encounters as a procedural building.
  - `Storeys` is the plan's number of floors at depth 0 and up.
  - A plan building is laid only when `raise` is true or the plan has depth 0 alone.
- Create: `Resources/Prototypes/_CF/Adventure/building_plans.yml`, holding the catalog's 13 buildings (3 taverns,
  3 houses, 3 churches) adapted:
  - stairs lined up;
  - rings round every stair;
  - every floor the same size, padded with spaces;
  - the front door on the bottom row;
  - depth −1 kept as drawn, apart from those fixes. Task 4 makes depth −1 real; until then the shaper ignores
    negative depths.
  - A comment above each plan says what changed from the catalog, and where.
  - Add `P` paintings in fitting rooms: taproom, parlor, bedrooms, chapel.
- Modify: `sites.yml`. List the plans on Tavern, Temple and House, with `planChance: 0.5`.
- Tests in `CFHouseShaperTest`:
  - `PlansAreTurnedToFaceTheStreet` (`[Range(0, 19)]`, a generator with `planChance: 1`): for every plan building, its
    front door lies on the street side. Every stair has its arrival floor on the level above and its ring.
  - `PlanBuildingsPassTheSharedChecks`: run the existing ring, keep-clear, roof and reachability assertions over plan
    villages. Reuse the helpers.
  - `EveryBuildingPlanIsValid` from Task 2 now has the catalog to check.

- [ ] **Step 1:** Write the tests and expect RED.
- [ ] **Step 2:** Implement the change and import the catalog.
- [ ] **Step 3:** Run `CFHouseShaperTest`, `CFBuildingPlanTest`, `CFVillageStoreyTest`, `CFAdventureSiteTest` and
  `CFMegaDungeonTest`, and expect GREEN.
- [ ] **Step 4:** Commit "Villages build some taverns, houses and churches from hand-drawn plans".

### Task 4: Basements

**Files:**
- `CFSiteGenerator.cs`:
  - `CFBuildingType` gets `BasementChance: float` (default 0) and `Basement: ProtoId<CFSiteRoomPrototype>?`, the room
    kind of its basement.
  - `CFHousesGenerator` gets `BasementMaterial`, a `CFHouseMaterial` for the basement's walls and floors (stone or
    dirt), and `BasementEncounters: int`, the most encounters moved down per village.
- `site_rooms.yml`:
  - new kinds `Cellar` (barrels, small barrels, shelves, crates), `Crypt` (coffins, coffins with remains, sarcophagi,
    a torch or brazier if one exists) and `RootCellar` (sacks or crates, barrels, shelves);
  - `CFSiteRoomPrototype` gets `Creatures: ProtoId<creaturePool>?`. When an encounter is placed in a room with one, its
    monsters come from that pool;
  - `Cellar` and `RootCellar` use a new `Rats` pool (`CFMobGiantRat`) in `creatures.yml`; `Crypt` uses `Undead`.
- `CFHouseShaper`: depth −1.
  - A plan with a −1 floor uses it.
  - A procedural building that rolls a basement gets a one-room cellar under its footprint's inside: walls of
    `BasementMaterial` round it, and the basement kind furnished.
  - The stair stands on −1 and climbs to the ground. Its hole is on the ground floor, as an upper stair's hole is on
    the level above.
  - Stair spots follow the same ring rules on both levels. The ground's ring is kept clear.
  - The hole tile is taken out of the ground shape's `Floor` and `Tiles`.
- `CFAdventureSiteSystem`:
  - Depth −1 becomes a map below the planet (`BuildLevels`). Its grid is roofed all over, with no daylight.
  - Basement encounters move from the village's list. At most `BasementEncounters` move, and at least one encounter
    stays on the ground. Tavern and temple basements come first.
  - Each moved encounter spawns from the room's `Creatures` pool at its own budget. Crates follow the existing rules.
- `CFPlanetSystem`: link −1 below the planet. Reserve the hole tile so the biome leaves it empty.
- `sites.yml`: Tavern gets `basementChance: 1` and `basement: Cellar`; Temple `1` and `Crypt`; House `0.3` and
  `RootCellar`. Set the generator's `basementMaterial` from existing walls (`CFWallDirt` or `CFWallStonebrickOld`) and
  floors.

**Tests**, in `CFVillageStoreyTest` (live) and `CFHouseShaperTest` (pure):
- `TavernsAndTemplesHaveBasements` (pure, `[Range(0, 19)]`): every tavern and temple has a −1 floor with a stair whose
  hole is on the ground, and both rings hold.
- `HousesSometimesHaveACellar` (pure): over 40 seeds, between 10% and 60% of procedural houses have one.
- `ABasementIsBelowThePlanet` (live): the network has depth −1, and its grid is roofed. Walking onto the hole tile on
  the planet puts a body on the −1 map. Use the z-physics as `CFZLevelTest` does.
- `CellarRatsAndCryptSkeletons` (live): a moved encounter in a cellar is made of `CFMobGiantRat`; one in a crypt
  comes from the `Undead` pool. None stands on a stair ring.
- `NoBasementsOnSkyRuins` (pure, `raise: false`): no −1 level.

- [ ] **Step 1:** Write the tests and expect RED.
- [ ] **Step 2:** Implement.
- [ ] **Step 3:** Run `CFHouseShaperTest`, `CFVillageStoreyTest`, `CFAdventureSiteTest`, `CFMegaDungeonTest`,
  `CFAirshipVoyageTest`, `CFZLevelRoofCastTest` and `CFZLevelTest`, and expect GREEN.
- [ ] **Step 4:** Commit "Taverns have cellars with rats, churches crypts with skeletons, and some houses a root cellar".

### Task 5: Smaller rooms and paintings

**Files:**
- `site_rooms.yml`:
  - new kinds `Pantry`, `Washroom`, `Parlor`, `CrampedBedroom` and `Stairwell`;
  - wallmount paintings (`spot: WallMount`) added to `TavernHall`, `Parlor`, `Bedroom`, `CrampedBedroom`, `LivingRoom`
    and `Nave`, with low counts (0–1, or 0–2 in big rooms).
- `CFSiteRoomPrototype` gets an optional `Layout: List<string>`, an interior ASCII in the buildingPlan legend.
  - `CFRoomDresser` uses it when the room's interior is exactly that size, in either orientation, turned so its top row
    is the back wall. Otherwise it falls back to `items`.
  - The catalog's 11 modular room blocks become layouts on the matching kinds: bedrooms, kitchens, parlor, dining,
    washroom, closet and stairwell. Use only their interiors.
- `CFBuildingType` gets `SmallestRoom: int`, defaulting to today's constant. `CFHouseShaper.Lay` uses it. House gets 3,
  and its `rooms` list grows to `[ LivingRoom, Kitchen, Bedroom, Pantry, Parlor, Washroom, CrampedBedroom ]`, or what
  fits the splitter's front and back rows. Read `Lay` before you choose.

**Tests**, in `CFHouseShaperTest`:
- `HousesHaveMoreSmallerRooms`: over 20 seeds, procedural houses average at least 3 rooms on the ground.
- `ALayoutIsUsedWhereItFits`: a room kind with a layout, in a room of exactly that size, gets the layout's furniture
  on the layout's tiles, turned.
- `PaintingsHangInHomes`: over 20 seeds, at least one painting entity appears in the village, mounted on a wall tile.
- The existing ring, reachability and doorway tests still pass.

- [ ] **Step 1:** Write the tests and expect RED.
- [ ] **Step 2:** Implement.
- [ ] **Step 3:** Run `CFHouseShaperTest`, `CFVillageStoreyTest` and `CFAdventureSiteTest`, and expect GREEN.
- [ ] **Step 4:** Commit "Houses have more, smaller rooms, laid from the catalog's room blocks, with paintings".

### Task 6: Docs and checks

**Files:** `.agent/adventures.md` and `.agent/zlevels.md` only. Leave `.agent/roadmap.md`, `.agent/codebase.md` and
`.agent/Projectinstructions.md` to the controller.

- [ ] **Step 1:** In `adventures.md`, add a section "Floor plans and basements". Cover:
  - the plan legend, and how a plan is turned and validated;
  - basements and their encounters;
  - the room layouts;
  - what was adapted from the user's catalog;
  - the gaps.
- [ ] **Step 2:** Run the Release build and every class named in this plan, and expect them all to pass.
- [ ] **Step 3:** Commit "Docs: village floor plans and basements".

---

## Addendum: ladders, at the user's request (12 December 2026)

The user asked: "could we include Ladders aswell for a couple of the buildings structures, like the belltower and attic".

**The ladder.** The game has CrystallEdge's wall ladder (`CFWoodenLadder`, `Resources/Prototypes/_CF/ZLevels/ladders.yml`;
`CFLadderSystem` in `Content.Shared/_CF/ZLevels/Ladder/`; how it works is in `.agent/zlevels.md`):
- It stands on a floor tile and hangs on the wall its rotation points at (north at rotation 0).
- The tile straight above it on the level above is left open.
- A creature walks into the wall to climb, and steps into the opening from above to climb down.

**Ladder rules.** A ladder needs a wall, so it cannot have the stair's full ring. Its own rules:
- **Lower level:** the ladder tile is plain floor with a wall at `tile + facing`. `tile - facing` and the two side tiles
  are plain floor, kept clear. That is the way up to it.
- **Upper level:** the tile above the ladder is open (the hole). The tile you step off onto is floor, kept clear. Read
  `CFLadderSystem` to find which tile that is, and its two neighbours on the hole's open side. No hole is cut beside it.

These amend the tasks above:

- **Task 2:**
  - The legend gets `L`, "a ladder here, on the wall it faces, climbing to the level above". Its hole on the level above
    is `v`, as for a stair. `facing` is worked out as the side with a wall, and a plan with no wall beside the `L` is
    invalid.
  - `Validate` applies the ladder rules above instead of the stair ring.
  - `CFParsedPlan` lists ladders with their facing.
  - Add `ParsesALadder` and `RejectsALadderWithNoWall`.
- **Task 3:**
  - The Wayside Shrine's bell tower and the Peasant Cottage's attic loft use `L` in place of `^`.
  - The Parish Church's choir loft may use one too, if it fits better than a stair.
  - Plan buildings place `CFWoodenLadder` turned to face its wall, with `KeepClear` from the ladder rules.
  - **Procedural fallback:** a procedural building that finds no stair spot for a storey tries a ladder spot by the
    ladder rules before giving that storey up. That is a ladder on an inner or outer wall, in any room. So a small
    house can still rise, by a ladder, to an attic or loft.
  - Ladders live in `CFSiteShape` beside the stairs: `Ladders`, a list of `(Tile, Facing, Depth)`.
  - Add these tests in `CFHouseShaperTest`:
    - `SmallBuildingsRiseByLadder`: over 20 seeds at least one ladder appears, and every ladder has its wall, its
      approach and its upper step-off.
    - `PlanLaddersFaceTheirWall`.
- **Task 4:** a basement may use a ladder only where a stair does not fit. Tavern cellars, crypts and root cellars try a
  stair first.
- **Task 6:** the docs cover ladders.
