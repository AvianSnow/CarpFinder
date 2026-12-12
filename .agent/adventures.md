# Adventures: airships, planets and generated sites

How a party flies to an adventure, and how a random adventure's site is built. Code is in `Content.Shared/_CF/Adventure/` (data, and the pure layout code under `Generation/`) and `Content.Server/_CF/Adventure/` (building it on a map). Prototypes are in `Resources/Prototypes/_CF/Adventure/`.

## From the helm to the site

1. The airship's navigator (`CFAirshipNavigator`, `CFAirshipNavigatorSystem`) lists every `adventure` prototype (`adventures.yml`). Picking one jumps the airship there; breaking the dungeon core sends it home after a countdown. The jump is stock FTL, and the map a ship crosses on the way gets the sky's air from `CFFtlAirSystem`: stock makes it with none, and an open deck leaked into it until the crew suffocated (fixed 3 December 2026, `CFAirshipVoyageTest.TheDeckKeepsItsAirDuringTheJump`). Someone who walks off the deck during a jump is left floating on that map.
2. A player-made adventure names a `map` (and `mapsAbove`, `mapsBelow` for more floors). `CFPlanetSystem.LoadMade` loads it.
3. A random adventure names a `planet` (`planetSite` in `planets.yml`: a biome for the ground) and, optionally, a `site` (`adventureSite` in `sites.yml`) to build on it in place of the planet's own. `CFPlanetSystem.Generate` makes the planet map, clears a landing pad (30 by 30 tiles, `LandingRadius` 15), and calls `CFAdventureSiteSystem.GenerateOn` some way off, then lays a cobblestone road from the pad to the site's entrance and puts the `CFDungeonCore` at its deepest point. The pad, the ground either side of the road and the box round the site are reserved from the biome, which then grows no plants or rocks and lays no decals there, so the planet's `decals` set (`Forest` on the meadow, `SnowForest` on the tundra, `Badlands`) is strewn over them instead, leaving out what is under the site's roof and the inside of an open site that decorates itself. The airship crushes whatever is anchored under its hull as it lands (`ClearLanding`).
4. `CFAdventureSiteSystem.Generate` builds a site alone on a new map, for rifts (`CFAdventureRift`) and tests.

## Building a site

`GenerateOn` runs the site's `generator` to get a `CFSiteShape`, lays it, and populates it:

| Step | What happens |
|---|---|
| Shape | The generator (`CFSiteGenerator`, written `!type:` in YAML) fills a `CFSiteShape`: tiles to lay, which tiles are floor, walkable, crossable (water, bridges, doors, climbs) and taken, what to spawn where, the rooms, and whether the site is walled in. The shapers are pure: no game state, the same seed gives the same layout, and they are tested without a game |
| Lay | Tiles the site gave up go back to the map's ground (`Cleared`), open ground gets the map's own tile or the biome's (`GroundTiles`, falling back to `Ground` on a bare map), the shape's tiles are laid in one batch, and its entities spawned. Hand-mapped rooms are then stamped in (`Stamp`) |
| Wall in | A cave, dungeon or crypt is walled round with the site's `wall`, with `WallOverrides` (ore) and `Rock` (enclosed pockets) filled too, and a doorway left towards the approach. A village or forest is not walled in: its `Extent` is what the planet keeps its own trees off |
| Roof | A site with `roofed: true` (Cave, Dungeon, Crypt, and the sky cave and crypt) that is walled in gets stock's `RoofComponent` on its grid, set over every floor tile and the wall round it (`Roof`). See "Roofs" below |
| Decorate | The site's `decals` (a `siteDecals`) are strewn over its walkable tiles by `Decorate`: each layer is rolled per tile, on the tiles it lists, with a chance, and in patches when it has a `clumpFrequency`. Decals are only drawn, so they never block anything |
| Populate | The entrance, the encounters and the core keep out of anything dug off the site (`CFSiteShape.Annexed`), unless there is nothing else. Encounters from GM Core's XP budget, by `CFEncounterRules`, from the site's `creatures` within 4 levels of the party. With rooms enough, one per room in walking order from the entrance, the last in the deepest room, where the core goes. Without, spread along the walk. Hazards go where people walk between rooms |
| Treasure | Each encounter's treasure (GM Core's Treasure by Encounter) is split: `coinPercent` (40) as coins where the monsters stand, the rest in a crate nearby: the room kind's `lootCrate`, else the site's. `FillCrate` puts in up to 4 items the party can use (item level at most party level + 1) whose price fits, each an art object `artPercent` of the time and otherwise from `loot`, then coins for what is left. Coins and items always add up to the treasure exactly |

## The generators

| Generator | Shaper | Builds |
|---|---|---|
| `CFCaveGenerator` | `CFCaveShaper` | A stock noise blob (`layout`) smoothed by cellular automata, pools of shallow water, sometimes a chasm cut across with `CFBridgeWooden` at the shortest crossing (a cave whose parts cannot all be bridged gets no chasm), dressing by where it stands (`Wall`, `Open`, `Narrow`, `Shore`, `Water`), ore in the walls. The stone floor (`floor`) has patches of earth (`patchFloor`); with `patchCliff`, `patchCliffOuterCorner` and `patchCliffInnerCorner` the patches are smoothed (`SmoothPatches`: no notch, spur or one-wide channel, none under 5 tiles) and ringed by an earth bank (`CFEarthBank*`), so they look a step higher. Only dry floor counts on either side, and a bank has no body. Then its `annexes` are dug off it: see "Mines off a cave" |
| `CFRoomsGenerator` | `CFRoomsShaper` | Rooms and corridors after Bob Nystrom's Rooms and Mazes (written fresh; Hauberk is MIT): rooms placed at random on a grid of cells, mazes between, joined into one with a few loops, dead ends filled. Odd cells are `corridorWidth` tiles, even cells one. Doors (some locked), torches, room floors, pillars in big rooms, hand-mapped rooms by `prefabTag`. The Dungeon and Crypt sites |
| `CFHousesGenerator` | `CFHouseShaper` | A village: streets three wide in a cross through a square with a well, sometimes side streets, buildings in rows along them with their doors on the street. Each building is a `CFBuildingType` (Tavern, Temple, Store, Workshop, House) whose `rooms` are its front room and the rooms behind it, walled off with a door each. Materials by name, ruin (gaps, frames, broken windows and floors, roof holes), roofs that hide. On a planet or in the mega village a building may rise two or three storeys, with stairs, holes, balconies, bridges and a pitched roof on a level of its own: see "Storeys, balconies and bridges" |
| `CFForestGenerator` | `CFForestShaper` | Thickets and open woods by noise, earth ridges (`CFWallDirt`) across west to east with `CFCliff` faces on the south side and ways across (open, or a cliff to climb), clearings furnished as rooms, and a dirt trail (`trail`) from the edge facing the party to the clearing deepest in, where the core goes. See "The forest trail" |
| `CFMegaGenerator` | `CFAdventureSiteSystem.GenerateMega`, `CFMegaLinkShaper` | Several sites in a line, each joined to the next by a link: see "Mega dungeons" |
| `CFLairGenerator` | `CFLairShaper` | A boss's lair: a brick rest room, a door at its back, a passage, a round cavern with the boss's spawner and its hoard. See "Mega dungeons" |

Shared pieces: `CFCliffRim` (where the three cliff pieces go round any high ground, for island rims and earth banks alike), `CFSiteTiles` (parts, enclosed holes, a fixed order, which way a wall mount faces), `CFSiteShape.SafeToBlock` (whether something solid on a tile keeps the tiles round it joined, which every shaper asks before placing anything solid) and `CFRoomDresser`.

## The forest trail

Players lost their way in the forest, so since 10 December 2026 a dirt trail (`trail`, `CFFloorDirt`; null for none) takes the cobblestone road from the landing pad on to the dungeon core. It is not a straight line but a small maze (`CFForestShaper.Trail`, pure):

- **Where it starts:** on the edge facing back the way the party comes (`facing`), lined up with where it comes from (`from`, the pad, or the stage before in a mega dungeon), at least `trailCell` tiles from a corner. That tile is `CFSiteShape.Entrance`, which `BuildStage` takes as the site's entrance, so the road ends where the trail begins.
- **Where it goes:** the first clearing is tried in the far quarter, and the clearing farthest in is the goal (`CFSiteShape.Goal`): `EncounterSpots` makes that room the last, so the core and the hardest encounter go there whatever the walk says. In a mega dungeon's stage (`throughWay`) it runs on to the far edge instead, which is the stage's exit (`CFSiteShape.Exit`), and there is no goal.
- **The maze:** a grid of `trailCell`-tile cells over the forest, a maze grown on it by randomized Prim's, and the trail follows the maze's one way from the head's cell to the goal's. Of 8 mazes the one whose way is nearest `trailWinding` (1.6) times the straight way in cells is kept. Each cell along it has a `trailBranchChance` of a dead end off it, up to `trailBranchLength` cells. Each cell's bend is jittered a quarter cell, and each stretch is an L, `trailWidth` (2) wide.
- **What it does to the rest:** it cuts through any ridge or climb it meets. No tree, bush, cliff face, undergrowth or clearing furniture goes on it (`keepClear` on `CFRoomDresser.Dress`), and trees stand beside it at `trailHedge` at least. It ends just inside the goal clearing's rim, leaving its floor to what furnishes it.
- Tests: `CFForestShaperTest` (from the edge into the goal clearing, nothing on it, winding about 1.3 times or more on average with dead ends, lined up with the party, through to the far edge as a stage), `CFAirshipVoyageTest.AForestTrailTakesTheRoadOnToTheCore` (walks from the landing point over cobblestone and dirt alone to the core's clearing).

## Mines off a cave

A `CFCaveGenerator`'s `annexes` are dug into the rock round the cave once it is shaped, dressed and given its ore (`CFCaveAnnexShaper.Dig`), each at its `chance`. They are after stock's Lavaland mineshaft, mining outpost and miner's tomb (`Resources/Maps/Lavaland/`), made over with picks, planks and lanterns. Nothing is copied from those maps.

- **Where:** a walkable cave tile beside rock (`Free`: not floor, not `Rock`) is a mouth, tried in random order, up to 80 per annex. Everything an annex digs stays a wall away from the cave and from every other annex, but for its one opening, so the cave keeps its shape and its encounters. Dug tiles go in `Annexed`, and the site's own wall goes round them as round the cave.
- **`CFMineshaftAnnex`:** a tunnel two tiles wide, dug as 2 by 2 blocks one tile at a time (`Block`, `CanDig`): straight stretches of `minRun` to `maxRun`, turning left or right, never twice in a row, from `minLength` to `maxLength` tiles, and at `branchChance` a side gallery straight on from one turn the other way. A block may only touch the tunnel's last three blocks, so it never runs back beside itself. `support` (`CFMineShoring`, `CFMineShoringBroken` at `brokenChance`) goes in both walls across the tunnel every `supportEvery` tiles of a straight stretch, `ore` (the cave's when empty) in its walls at `oreChance`, `props` scattered along it, `end` at the far end of the main tunnel, and one of `signs` at the mouth.
- **`CFCaveBuildingAnnex`:** a building inside the stone: `minRooms` to `maxRooms` rooms side by side, `minRoomWidth` to `maxRoomWidth` across and `minDepth` to `maxDepth` deep, behind a `hall` across the front when it has one (each room's doorway opens off the hall) or opening into each other when not. Its own `wall` is a `WallOverrides` ring, with a ring of `Rock` round that, so on a planet it sits in stone rather than on grass. A passage up to `maxPassage` long leads from the cave to its front door (`doors`), and `innerDoors` go between rooms. Each room takes a different kind from `rooms` while any fit (`hallKind` for the hall), lays its kind's floor, faces its back away from the cave, and holds no encounter.
- **The Cave site has three:** a mineshaft (0.7), a miners' outpost of wooden walls with a hall and two or three of `MinersBunks`, `MinersMess`, `MinersStore`, `MinersForge` (0.4), and a miner's tomb of old brick, three by three behind a door that may be locked, with bones, a tombstone, a chest and the miner's tools (`MinerTomb`, 0.5). The room kinds are at the end of the mine section of `site_rooms.yml`, and the timber and signs in `Entities/Structures/Adventure/mine.yml` (stock's `mines.rsi`, TGMC, CC-BY-SA-3.0).
- **Room kinds that small:** in a three by three room anything set down earlier counts as in the way (the dresser marks even a non-solid item's tile taken), so list solid items first, as `MinerTomb` does.

## Mega dungeons

A `CFMegaGenerator` (`Resources/Prototypes/_CF/Adventure/mega.yml`) builds its `stages`, each an ordinary `adventureSite`, one after another in a line, and carves a link from each into the next. The `MegaDungeon` site is the Dragon's Descent adventure: the Houses village, a road to the Forest, a mineshaft into the Cave, a breach into the Crypt, and a corridor to the `DragonLair`.

- **The line:** the axis is the nearest of the four ways from where the party comes from (the landing pad) to the site's middle. The first stage is built round the middle; each after it is put `gap` tiles past the far edge of the one before plus its own `reach`, lined up across with the way out of the one before. `reach` is how far a stage can reach back from its middle, wall included: too small and two stages overlap, which `GenerateMega` logs as an error. A stage's `encounters` replace its site's, so the whole run is not too long a fight.
- **Each stage** is built as that site alone would be (`BuildStage`, the same steps as `GenerateOn`), except that its entrance is on the near side, lined up with the incoming way, and every stage but the last has an exit on the far side. Both are a walkable tile whose next step out is off the floor (`Edge`), chosen by `Toward`, and a walled site leaves its wall open at both (`WallIn` takes a list of doors). The exit is kept free of traps.
- **Links** (`CFMegaLinkShaper.Carve`, pure): from the exit on along the axis to halfway, across, and on into the entrance, `width` wide (3). A `Road` is only floor; a `Mineshaft` is dug through a hill of rock `hillThickness` thick with ore in it, shoring every `shoringEvery` tiles on both walls and a sign at its mouth; a `Breach` is cave floor and stone, then the crypt's floor and old brick, with rubble at its sides and the middle lane always clear; a `Corridor` is brick with a torch every `torchEvery` tiles, side to side. Nothing is laid on a stage's own floor, and no wall or rock is put on any tile a stage covers. The server clears what stands on the way (a stage's wall where it goes through, trees at a forest's edge), lays it, raises its walls and roofs a walled one (`BuildLink`).
- **The lair** (`CFLairShaper`): along the axis, a rest room (`restWidth` by `restDepth`, `restWall`, `restFloor`) furnished as `restKind`, a door (`restDoor`) at its back, a `passage`, and a cavern of `radius` whose rim is ragged by `rag`, all centred on the middle. The boss (one of `bosses`, an encounter spawner) waits past the cavern's middle, more than `safeDistance` (20) tiles from every tile of the rest room, because the dragon's spawner wakes at 18. `CFSiteShape.Hoard` is behind it: `Populate` gives it a severe encounter's treasure in the site's `lootCrate`. The core is the farthest tile, past the boss. `LairRest` has the lit bonfire (`CFBonfireLit`: fuel for half an hour, and a stack of planks beside it), the chest of potions (`CFLairSupplies`: four minor healing potions and two minor elixirs of life), beds and torches. More bosses go in `bosses`.
- **On a planet** the layout gives `Areas`, the box of each stage and link, which the planet keeps clear of its plants, and `Decorated`, the open stages that strew their own decals. The ground between is the planet's own.

## Storeys, balconies and bridges

Added on 12 December 2026 (`CFHouseShaperTest`, `CFVillageStoreyTest`), not played yet. Only planets and the mega dungeon's village stage ask for them (`upperLevels` on `GenerateOn` and `BuildStage`). `BuildRuin` and the rift's blank-map `Generate` do not, so sky ruins stay flat.

- **Shape.** `CFHouseShaper` fills `CFSiteShape.Upper`, one `CFSiteShape` for each depth beside the ground one. A building may rise to 3 storeys, at depths 1 and 2, and a pitched roof sits on the level above its top storey. The number of levels depends on the village's tallest building: up to four, depth 0 to 3.
- **Stairs.** Each storey is reached by `CFZLevelStairs*` from the one below, from a room's stair spot. The stair climbs north at rotation 0 and the climber arrives on the tile north of it, one level up, so the tile above the stair is left open. For a climb direction `d` the rotation is `CFHouseShaper.Turn(-d)`.
- **Ruined floors.** Upper floors have holes. Whatever stands on one falls to the level below, and takes fall damage. A hole never cuts a room off from its stair: every room of every storey stays reachable on foot from the arrival tile.
- **Roofs.** A raised building gets no roof entities on the ground. Its pitched roof is laid on the level above its top storey, with corner ramps turned so their high point faces the ridge. `CFZLevelsRoofSystem` carries roofs and weather down from those levels.
- **Balconies and bridges.** A balcony is a floor outside an upper room, and goblin-built bridges of one-tile planks join upper storeys across the street. A bridge may be broken: a missing plank is a hole. A bridge never lands on a balcony. That is a choice, not a gap.
- **No railings**, by the user's choice (12 December 2026). Balconies, bridges and the hole over a stair are open at the edge, so anyone can walk off.
- **The levels.** `CFAdventureSiteSystem.BuildStage` makes one sky map for each upper depth, with one grid on it that has inherent `Gravity` and `CFAnchoredGrid`, and `CFOutdoorsSystem.ApplySkyWorld` on the map. An upper map carries the sky world's air and the planet's light cycle (`LightCycleComponent` and `SunShadowCycleComponent`, copied so every level has the planet's time of day), and nothing else from the planet map. Each is a map holding a grid, never a map that is a grid (see `zlevels.md`). They come back on `CFSiteLayout.UpperMaps`. `CFPlanetSystem.Generate` links the planet's map and those maps into a z-network, kept on `CFPlanet.Network` and handed on in `CFDestination.Network`. Going home deletes the network and its maps. If a planet fails after its upper maps were made, they are deleted with it (`AFailedVillageLeavesNoUpperMaps`).
- **Upstairs monsters.** Up to `upperEncounters` of a stage's own encounters go upstairs, one to each upper encounter room, standing only on upper floor that is walkable and unoccupied. At least one encounter always stays on the ground, so the XP budget is unchanged. Hazards and the core stay on the ground.
- **Monsters do not chase between levels yet. This is to be patched.** GOAP knows nothing of stairs (roadmap 6e), so a monster upstairs stays there, and a party that goes upstairs is not followed down.
- **Airships.** An airship may rise beside a raised building. `CFAirshipHelmSystem.Blocked` refuses a climb where the ship's hull would overlap upper floor, and allows it over open air.
- **Known gap.** A roof ramp on a building lower than the village's tallest can lift a creature that walks onto it into the empty level above. It falls back for about 5 damage. Only an airship or a jump gets a creature there.
- **Left out.** Cellars. Railings. Storeys on sky ruins.

## Room kinds

A `siteRoom` (`site_rooms.yml`) is a kind of room: `weight`, `minSize` and `maxSize` (tiles), `floors`, `pillars`, `encounter`, `lootCrate`, and `items`. `CFRoomDresser.Dress` sets out each item in its `spot`:

| Spot | Where |
|---|---|
| `Wall` | Against a wall |
| `Corner` | In a corner |
| `Centre` | Off every wall |
| `Anywhere` | Anywhere on the floor |
| `WallMount` | Hung on a wall (torch, banner, painting), facing it through `CFSiteTiles.Facing`. Takes no floor |
| `Row` | In a line `inset` tiles in from the room's back wall, its ends left free: a bar, pews, an altar. In a village building the back wall is the one away from the street; elsewhere a side is picked at random |

`beside` puts things on the free tiles beside each one (chairs round a table), each turned to face it. `facing` turns a thing by the wall it stands against (the nearest for `Wall` and `Corner`, the back wall for `Row`): `Out` puts its back to the wall (bookshelves, cabinets, benches, the tavern's taps), `In` faces it (the nave's pews toward the altar). Only a thing whose sprite has four directions may be turned, or the picture itself turns and a bed lies on its side: `CFSiteRoomTest` checks every `facing` and `beside` entity on a client. Doorways and the tiles round them are kept clear, and nothing solid cuts a room in two. Dungeon, crypt, village and forest-clearing kinds are all in `site_rooms.yml`, with the junk crates (`CFLargeWoodenCrateJunk`, `CFWoodenChestJunk`, `CFCrateCoffinRemains`) and their `entityTable`s.

## Roofs

A planet's site is laid on the map's own grid, which stock never roofs, so before 3 December 2026 a cave stood in full daylight. Now a `roofed` site sets stock's roof flag (`SharedRoofSystem.SetRoof`, kept in `RoofComponent.Data` on the grid) on its floor, its wall and the doorway. That does three things:

- The client draws no ambient light on a roofed tile (stock `RoofOverlay`, black), so inside is lit only by torches, glowing crystals and mushrooms, and what the party carries.
- `CFLightSystem` counts a roofed tile as darkness, so the light rules (concealed and hidden, darkvision) apply there when `cf.light_rules` is on.
- Stock weather does not fall on it (`SharedWeatherSystem.CanWeatherAffect`).

The ground round the site keeps its daylight. A village or forest is open to the sky; its houses are dark under their roof entities (`IsRoof` on `CFBaseRoof`), which stock reads the same way.

**Grids that are not maps are roofed whole by stock.** `ShuttleSystem` gives every such grid `ImplicitRoofComponent`, which keeps ambient light off all of it, unless it has a `RoofComponent`. A sky ruin is such a grid, so until 3 December 2026 every ruin, the village's yards and the dirt rim included, was dark. `BuildRuin` now gives the ruin a `RoofComponent` (empty unless the site roofs itself) and drops the implicit one. Airships and other saved grids still have `ImplicitRoof`: dark all over to the eye, but `CFLightSystem` only reads `RoofComponent`, so the rules count them as lit.

## Decals

A `siteDecals` (`Prototypes/_CF/Adventure/site_decals.yml`) is a list of `layers`, and an `adventureSite` names one in `decals`. Each layer has `decals` to pick from, a `chance` per tile, `tiles` it may go on (any walkable tile when empty, buildings included), and optionally `clumpFrequency` and `clumpThreshold`: noise, so the layer only goes where the noise is above the threshold (a smaller frequency makes bigger patches). `CFAdventureSiteSystem.Decorate(grid, id, tiles, seed)` lays them, with the same seed giving the same result, nudged up to a fifth of a tile off the tile's corner so rows do not show. It returns how many it laid.

| Set | Sites | What |
|---|---|---|
| `Forest` | Forest | Grass on every grass tile, bushes and small trees in thickets, flowers and fallen leaves in patches, rocks and mossy rocks, basalt pebbles on any open ground |
| `SnowForest` | SnowForest | Frosted grass, snowy bushes in patches, basalt |
| `Village` | Houses, SkyRuinVillage | Overgrown yards: grass, bushes, saplings, flowers, rocks, weeds between the cobbles, basalt on yards and streets. Nothing on building floors |
| `Cave` | Cave, SkyRuinCave | Basalt pebbles |
| `Badlands` | The badlands planet's cleared ground | Dry autumn grass in patches on the dirt, rocks, basalt |

The decals are stock's (`Grass*`, `Bush*`, `Flowers*`, `Basalt*`, `grasssnow*`, `bushsnow*`), CP14's (`CFFloraGrass*`, `CFGrassBushes*`, `CFFloraRock*`, all 89 already in `_CF/Ported/Decals/`) and Crystall Edge's: autumn grass and bushes and mossy rocks (`_CF/Decals/nature_ce.yml`, CC-BY-SA-3.0, art only). CE's green grass is the same picture as CP14's and was not added twice. A YAML anchor (`&grass`, `&basalt`) shares a list between layers in one file.

A decal is stored on the grid's decal chunk entities, not on the grid, so a saved map has them as `ChunkEntity` entities in nullspace, as stock maps do. A test reads them with `AllEntityQueryEnumerator<ChunkEntityComponent, DecalChunkComponent>` and `chunk.Root == grid`.

## Adding things

- **An adventure on the navigator:** an `adventure` in `adventures.yml` with `level`, `planet` and `site`, and its name and description in `Resources/Locale/en-US/_CF/adventure.ftl`. `CFAirshipVoyageTest.EveryRandomAdventureBuilds` builds every one.
- **A new theme on an existing generator:** an `adventureSite` in `sites.yml` with a generator of that type and different data (see Dungeon and Crypt, or Forest and SnowForest).
- **Decals on a planet's cleared ground:** `decals` on its `planetSite`.
- **Decals on a site:** a `siteDecals` set, or a layer in one, and its id in the site's `decals`. Use only decal ids that exist: a wrong one fails `ASiteIsStrewnWithItsDecals` or the linter.
- **A room kind:** a `siteRoom`, then add its id to the generator's `rooms` (or a building type's).
- **A hand-mapped room:** map it in the editor and save it under `Resources/Maps/_CF/Dungeon/`, then add a stock `dungeonRoom` prototype with its `size`, `atlas` and `offset`, tagged `CFDungeonPrefab` (dungeons) or `CFCryptPrefab` (crypts). Each is used at `prefabChance`, at most `maxPrefabs` per site, centred in a room big enough. Nothing is set out in it, and any tile it leaves empty or puts something on is kept free of encounters and crates.
- **A new generator:** a `CFSiteGenerator` subclass with its data, a pure shaper that fills a `CFSiteShape`, and a case in `CFAdventureSiteSystem.Shape`.

## The Sky Castle and its berths

The round starts on `CFSkyCastle` (`Maps/_CF/Islands/SkyCastle/SkyCastle0.yml`, with the castle's upper floor and roof as z-levels in `SkyCastle1.yml` and `SkyCastle2.yml` since 11 December 2026, when the berths became three; what follows describes the one-level castle, now `Maps/_CF/OldSkyCastle.yml`, where it differs): an island grid on a sky map, with dark wood docks east (two piers, x 14 to 25) and south (y -12 to -10). Four `CFAirshipBerth` markers in the map file each moor a `SmallAirShip.yml` at map init (`CFAirshipBerthSystem`): one between the east piers with its bow east, one south of the south pier, a tile west of the console there so the way aboard stays clear, and two along the south dock, bows west. A voyage brings a ship home to the spot it left, so a berth stays that ship's.

A berth marks the middle of the ship's tiles and gives the ship its rotation. The small airship is 7 tiles wide and 9 long, and is walked aboard over its starboard wing tip, the fourth tile from the bow: the port side has the navigator in the way, and the wings themselves are climbed. So a berth is turned to put starboard against the dock. A ship is loaded on a map of its own and then moved, because the castle's map is in the middle of its init. The ships are not station grids, so the spawn point on each is not used.

Left out: nothing north of the north pier: a ship there would have its port side to the pier.

Two or three sky ruins float near the castle, from the `ruins` group of its `GridSpawn`, each with its own monsters. The castle is the safe harbour: it has no `CFWildSpawner` and no monster spawner, and open sky keeps the ruins' monsters on their ruin. Stock places the ruins when the station is set up, which is before the map inits and so before any ship is moored. A ruin may then lie on a berth, so `CFAirshipBerthSystem.ClearBerth` sets down again, clear of every grid, whatever floats within 6 tiles of a newly moored ship and is neither the station nor another berth's ship. A round may also turn and shift the whole map: berths are map children, so the ships turn with the island. `CFSkyCastleTest.RuinsWithMonstersFloatClearOfTheSafeCastle` loads the map as a round does.

## The helm's level arrows and speed modes

Added 11 December 2026. Stock's shuttle console is the helm, and its Nav screen has two rows of ours at the top of the right-hand panel (`CFHelmControls`, added by a marked edit in `NavScreen.xaml.cs`). It shows on every shuttle console, stock ones included.

- **Level:** an up arrow, a down arrow, and "Level 1 of 3" between them ("No levels here" on a map with none, "Rising..." or "Sinking..." during a climb). The arrows stay clickable where there is no level, so the player gets the server's "Can't go up." popup. How the ship moves is under "Ways between levels" in `zlevels.md`.
- **Speed:** Docking (3 tiles a second), Cruise (12, what a ship starts in) and Full (the ship's own `baseMaxLinearVelocity`, stock's 60). The mode is `CFAirshipHelmComponent` on the ship's grid, given the first time one of its helms is opened, so saved airships need no edit and every helm aboard agrees. `CFAirshipHelmSystem` writes the mode's speed to stock's `ShuttleComponent.BaseMaxLinearVelocity`, which stock's mover already caps a piloted shuttle to. A slower mode does not brake a ship: it only gets no more push. The numbers are fields on the component, a first guess to tune after flying.
- Starlight has no cruise or docking control to port (checked 11 December 2026: code, history and branches), so this is ours.

## The airship yard console

`CFAirshipYard` is a console that needs no power and lists every `airship` prototype (`Prototypes/_CF/Adventure/airships.yml`: a name, a description and a saved grid). Picking one loads it beside the grid the console stands on (`CFAirshipYardSystem.TryCall`). The castle has three: one near the end of each east pier, where the two shuttle airlocks stood until 3 December 2026, and one on the south dock. They were added on 3 December 2026 because the berths' ships did not show in the user's round, which no test reproduced.

- **Where it goes:** `TryFindRoom` tries spots outward from the console, in each of the four quarter turns, and takes the first where no tile of the ship lies over the home grid's floor, one tile has that floor right beside it (so the crew can step aboard), no other grid is in the way and nothing that is on no grid hangs there, such as a mapped cliff. It works in the home grid's own coordinates, since a round may turn the map. It does not know which side of a ship can be walked aboard: a wing may have to be climbed.
- **One a player:** the called grid gets `CFCalledAirshipComponent` with the caller's user id, and a player with one that still exists is refused at every console, a new character after a respawn included. Any number of players may use the same console.
- **A new airship:** an `airship` entry and its two lines in `adventure.ftl`.

## Sky ruins

Floating ruins scattered round the Sky Castle (and the old Sky Station placeholder) at round start. Each is a grid saved under `Resources/Maps/_CF/Ruins/` (`sky_cave.yml`, `sky_crypt.yml`, `sky_village.yml`), listed in the `ruins` group of the station's `GridSpawn` (`Prototypes/_CF/Maps/skystation.yml`, `minCount` 2, `maxCount` 3, `stationGrid: false`). Stock grid spawning puts each beside the island as it would a shuttle. Since 11 December 2026 every ruin, the castle island and the castle's upper floors are anchored (`CFAnchoredGrid`, given by `BuildRuin` and written into the saved files): their bodies are static, so an airship that rams one stops against it and cannot shove it away. Airships never have it. `CFAnchoredGridTest`.

- **Making one:** `cf_saveruin <site> <party level> <seed> <file>` (`CFSaveRuinCommand`, mapping permission) builds an `adventureSite` with `CFAdventureSiteSystem.BuildRuin` on a paused map without map init, and saves the grid to user data as a pre-init grid file. Copy it into `Ruins/` and add it to the group. The sites made for it are small: `SkyRuinCave`, `SkyRuinCrypt` and `SkyRuinVillage` in `sites.yml`.
- **What `BuildRuin` adds:** the way in faces east, a ragged rim of `CFFloorDirt` up to 5 tiles past the site's bounds (`Island`), with notches of sky that have island on three sides filled in, the site's decals over the rim as well as the site, a `Shuttle`, `CFIslandCliffs`, and `Gravity` with `inherent: True`.
- **Gravity must be inherent.** Stock's `GravitySystem` refreshes a grid's gravity as the component starts, and turns it off unless a gravity generator stands on the grid or it is `inherent`. The sky map has no gravity of its own, so a ruin without it left everyone on it weightless. The three ruins saved on 2 December 2026 had this, fixed by hand in their files on 3 December.
- **The saved ruins, as of 10 December 2026:** all three were built again with `BuildRuin` from a throwaway test, as `cf_saveruin` does, at party level 2 and seed 7, for the turned furniture and doors. The village's old seed was never kept, so its layout changed; in this one every door stands in a wall running east and west, so none is turned. A new ruin from `cf_saveruin` gets all of this by itself.
- **Monsters:** mobs are never saved in a map, so each becomes a `CFRuinMonsterSpawner` (a `ConditionalSpawner` naming it) that brings it back when the ruin loads.
- **The cliff round the rim:** `CFIslandCliffs` on any grid makes `CFIslandCliffsSystem` set CP14's dirt cliff round it at map init, placed by `CFCliffRim`: on each sky tile beside the island, an inner corner (`CFIslandCliffInnerCorner`) where the island is on two sides at right angles, otherwise a straight piece (`CFIslandCliff`) for each side it is on, and an outer corner (`CFIslandCliffOuterCorner`) where it only touches at a corner. A piece cannot stand on sky, so it is anchored on the island tile beside it and its sprite is offset one tile out; the offset turns with the piece. Pieces have no physics, so walking off the edge is as before. The mapping editor runs no map init, so it shows no cliffs. The sprite's south face is the drop from high ground to its north, and the piece belongs on the low side: `island_cliffs.yml` says which side the island is on for each, unrotated.

## Testing

- Pure shaper tests, no game: `CFCaveShaperTest`, `CFCaveAnnexTest` (every annex dug, one piece each, opening into the cave at one place, the site still one place to walk; a shaft long, two wide, shored and signed; an outpost walled behind stone with a door into each room; a tomb three by three), `CFRoomsShaperTest` (doors turned to their wall, too), `CFHouseShaperTest`, `CFMegaShaperTest` (the lair whichever way it faces: rest room with bonfire and supplies, boss out of waking reach, hoard behind, one piece; every link joins exit to entrance, walled off but for the stages, shored, lit or strewn), `CFForestShaperTest`. They check over many seeds that every free tile can be reached from every other (walkable plus crossable, less taken), and what each layout promises. They build `siteRoom` kinds in code with RA0039 off.
- Real sites: `CFAdventureSiteTest` (treasure adds up, caves dressed, dungeons, crypts, villages and forests furnished, a stamped room, sky ruins: built, loaded, gravity, and every rim piece drawn on sky beside the island, which is why the earth banks have ids of their own; each decorated site has its decals, all from its set and on tiles they may go on; a cave, dungeon and crypt are roofed over their floor and walls and a village is not, `ADarkSiteIsRoofedOver`; a saved ruin has its own roof and daylight on its rim; real caves get their mineshafts, outposts and tombs and the way in is never one of them, `CavesHaveMinesDugOffThem`) and `CFAirshipVoyageTest`. `CFMegaDungeonTest` builds the mega dungeon on a planet and walks it from the village's entrance to the rest room, the dragon and the core, with the bonfire burning and the potions in their chest.
- To look at a layout, a throwaway test can print a site as text: tiles and entities by prototype, one character each. Remove it afterwards.

## Left out

- A site's roof is only darkness: nothing is drawn over a cave or dungeon, so from the ground round it its walls are seen unlit.
- No hand-mapped rooms exist yet.
- Mines: the sky cave has none, as its saved map was not built again. A mine's torches are unlit and nothing in it is lit but a lantern that may lie at a shaft's end. No mine cart, rails or ore box. An annex never holds an encounter, a trap only by chance. Nothing checks that a building has room on a planet beyond its own stone, so one can stand right by the landing road.
- Cliff pieces were turned from their sprite sheet alone: the face is south, and `end_left` and `end_right` may be the wrong way round.
- Monsters may walk out of a building or clearing before the party arrives.
- Decals do not go under or round furniture by choice: a layer with no `tiles` covers every walkable tile, inside a cave room too. Dungeons and crypts have none. Decals on a planet's own ground outside a site come from its biome, not from here.
- No multi-floor site but a village on a planet or in a mega dungeon (see "Storeys, balconies and bridges"), no swimming, no sealing the core until the last encounter falls.
- Mega dungeons: stages only go in a straight line, and only the dragon is a boss yet. Between stages the planet's own ground is open, so a party can walk round a mineshaft's hill rather than through it. Each stage's monsters wait whether or not the party has come that far, and its own traps are kept. On a map that is not a planet the ground between stages is sky.
- Sky ruins: the village keeps its one-tile notches, where two or three cliff pieces crowd one tile. The cliff is one tile deep, and nothing shows the island's underside beyond it. The Sky Station's own island has no `CFIslandCliffs` yet.
