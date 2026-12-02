# Adventures: airships, planets and generated sites

How a party flies to an adventure, and how a random adventure's site is built. Code is in `Content.Shared/_CF/Adventure/` (data, and the pure layout code under `Generation/`) and `Content.Server/_CF/Adventure/` (building it on a map). Prototypes are in `Resources/Prototypes/_CF/Adventure/`.

## From the helm to the site

1. The airship's navigator (`CFAirshipNavigator`, `CFAirshipNavigatorSystem`) lists every `adventure` prototype (`adventures.yml`). Picking one jumps the airship there; breaking the dungeon core sends it home after a countdown.
2. A player-made adventure names a `map` (and `mapsAbove`, `mapsBelow` for more floors). `CFPlanetSystem.LoadMade` loads it.
3. A random adventure names a `planet` (`planetSite` in `planets.yml`: a biome for the ground) and, optionally, a `site` (`adventureSite` in `sites.yml`) to build on it in place of the planet's own. `CFPlanetSystem.Generate` makes the planet map, clears a landing pad, and calls `CFAdventureSiteSystem.GenerateOn` some way off, then lays a cobblestone road from the pad to the site's entrance and puts the `CFDungeonCore` at its deepest point.
4. `CFAdventureSiteSystem.Generate` builds a site alone on a new map, for rifts (`CFAdventureRift`) and tests.

## Building a site

`GenerateOn` runs the site's `generator` to get a `CFSiteShape`, lays it, and populates it:

| Step | What happens |
|---|---|
| Shape | The generator (`CFSiteGenerator`, written `!type:` in YAML) fills a `CFSiteShape`: tiles to lay, which tiles are floor, walkable, crossable (water, bridges, doors, climbs) and taken, what to spawn where, the rooms, and whether the site is walled in. The shapers are pure: no game state, the same seed gives the same layout, and they are tested without a game |
| Lay | Tiles the site gave up go back to the map's ground (`Cleared`), open ground gets the map's own tile or the biome's (`GroundTiles`, falling back to `Ground` on a bare map), the shape's tiles are laid in one batch, and its entities spawned. Hand-mapped rooms are then stamped in (`Stamp`) |
| Wall in | A cave, dungeon or crypt is walled round with the site's `wall`, with `WallOverrides` (ore) and `Rock` (enclosed pockets) filled too, and a doorway left towards the approach. A village or forest is not walled in: its `Extent` is what the planet keeps its own trees off |
| Populate | Encounters from GM Core's XP budget, by `CFEncounterRules`, from the site's `creatures` within 4 levels of the party. With rooms enough, one per room in walking order from the entrance, the last in the deepest room, where the core goes. Without, spread along the walk. Hazards go where people walk between rooms |
| Treasure | Each encounter's treasure (GM Core's Treasure by Encounter) is split: `coinPercent` (40) as coins where the monsters stand, the rest in a crate nearby: the room kind's `lootCrate`, else the site's. `FillCrate` puts in up to 4 items the party can use (item level at most party level + 1) whose price fits, each an art object `artPercent` of the time and otherwise from `loot`, then coins for what is left. Coins and items always add up to the treasure exactly |

## The generators

| Generator | Shaper | Builds |
|---|---|---|
| `CFCaveGenerator` | `CFCaveShaper` | A stock noise blob (`layout`) smoothed by cellular automata, pools of shallow water, sometimes a chasm cut across with `CFBridgeWooden` at the shortest crossing (a cave whose parts cannot all be bridged gets no chasm), dressing by where it stands (`Wall`, `Open`, `Narrow`, `Shore`, `Water`), ore in the walls |
| `CFRoomsGenerator` | `CFRoomsShaper` | Rooms and corridors after Bob Nystrom's Rooms and Mazes (written fresh; Hauberk is MIT): rooms placed at random on a grid of cells, mazes between, joined into one with a few loops, dead ends filled. Odd cells are `corridorWidth` tiles, even cells one. Doors (some locked), torches, room floors, pillars in big rooms, hand-mapped rooms by `prefabTag`. The Dungeon and Crypt sites |
| `CFHousesGenerator` | `CFHouseShaper` | A village: streets three wide in a cross through a square with a well, sometimes side streets, buildings in rows along them with their doors on the street. Each building is a `CFBuildingType` (Tavern, Temple, Store, Workshop, House) whose `rooms` are its front room and the rooms behind it, walled off with a door each. Materials by name, ruin (gaps, frames, broken windows and floors, roof holes), roofs that hide |
| `CFForestGenerator` | `CFForestShaper` | Thickets and open woods by noise, earth ridges (`CFWallDirt`) across west to east with `CFCliff` faces on the south side and ways across (open, or a cliff to climb), clearings furnished as rooms |

Shared pieces: `CFSiteTiles` (parts, enclosed holes, a fixed order, which way a wall mount faces), `CFSiteShape.SafeToBlock` (whether something solid on a tile keeps the tiles round it joined, which every shaper asks before placing anything solid) and `CFRoomDresser`.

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

`beside` puts things on the free tiles beside each one (chairs round a table). Doorways and the tiles round them are kept clear, and nothing solid cuts a room in two. Dungeon, crypt, village and forest-clearing kinds are all in `site_rooms.yml`, with the junk crates (`CFLargeWoodenCrateJunk`, `CFWoodenChestJunk`, `CFCrateCoffinRemains`) and their `entityTable`s.

## Adding things

- **An adventure on the navigator:** an `adventure` in `adventures.yml` with `level`, `planet` and `site`, and its name and description in `Resources/Locale/en-US/_CF/adventure.ftl`. `CFAirshipVoyageTest.EveryRandomAdventureBuilds` builds every one.
- **A new theme on an existing generator:** an `adventureSite` in `sites.yml` with a generator of that type and different data (see Dungeon and Crypt, or Forest and SnowForest).
- **A room kind:** a `siteRoom`, then add its id to the generator's `rooms` (or a building type's).
- **A hand-mapped room:** map it in the editor and save it under `Resources/Maps/_CF/Dungeon/`, then add a stock `dungeonRoom` prototype with its `size`, `atlas` and `offset`, tagged `CFDungeonPrefab` (dungeons) or `CFCryptPrefab` (crypts). Each is used at `prefabChance`, at most `maxPrefabs` per site, centred in a room big enough. Nothing is set out in it, and any tile it leaves empty or puts something on is kept free of encounters and crates.
- **A new generator:** a `CFSiteGenerator` subclass with its data, a pure shaper that fills a `CFSiteShape`, and a case in `CFAdventureSiteSystem.Shape`.

## Testing

- Pure shaper tests, no game: `CFCaveShaperTest`, `CFRoomsShaperTest`, `CFHouseShaperTest`, `CFForestShaperTest`. They check over many seeds that every free tile can be reached from every other (walkable plus crossable, less taken), and what each layout promises. They build `siteRoom` kinds in code with RA0039 off.
- Real sites: `CFAdventureSiteTest` (treasure adds up, caves dressed, dungeons, crypts, villages and forests furnished, a stamped room) and `CFAirshipVoyageTest`.
- To look at a layout, a throwaway test can print a site as text: tiles and entities by prototype, one character each. Remove it afterwards.

## Left out

- Caves, dungeons and crypts stand under open sky on a planet, so they are as bright as the planet. No ceiling.
- No hand-mapped rooms exist yet.
- Cliff pieces were turned from their sprite sheet alone: the face is south, and `end_left` and `end_right` may be the wrong way round.
- Monsters may walk out of a building or clearing before the party arrives.
- No multi-floor generated site, no swimming, no sealing the core until the last encounter falls.
