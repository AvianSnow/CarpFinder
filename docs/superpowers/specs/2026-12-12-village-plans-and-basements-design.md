# Village floor plans, basements and smaller rooms

The user approved this design on 12 December 2026. It follows the village storeys work
(`2026-12-12-village-storeys-design.md` and its fixes). The user's brief and the catalog are
`C:\Users\pontu\.claude\uploads\6fe49b5a-1251-409d-beea-2d54de2a2db6\70a6bc1a-mapprefabs.txt`, copied into this repo as
`docs/superpowers/specs/2026-12-12-mapprefabs.txt`.

## Intent

The user wants villages to feel lived in, above and below ground:

- **Basements.** Taverns have a root cellar of barrels with rats in it. Churches have a small crypt of coffins with
  skeletons. Houses sometimes have a cellar.
- **Houses** are split into more, smaller rooms.
- **Hand-drawn buildings** come from the user's ASCII catalog, furnished with existing furniture, containers and
  paintings.

## The user's decisions

- **Plans sit beside the procedural shaper.** Plans are data (`buildingPlan` prototypes). A building type lists its plans
  with a chance; the rest stay procedural, so villages still vary.
- **No rat barrel.** Cellars get ordinary barrels and a giant-rat group. No new barrel entity.
- **Builds and tests may run**, into `bin/Check`, so the user's game can keep running.
- **Subagent-driven**, all on branch `Beta`.

## Critique of what exists, and the clean-slate shape

### What exists

`CFHouseShaper` is a pure layout step. It builds a `CFSiteShape`, then `CFAdventureSiteSystem.Lay` spawns from it and
`BuildUpper` turns each depth into a map, which `CFPlanetSystem.LinkUpper` links into a z-network with the planet at 0.

The separation between layout and spawning is good. These parts are rigid:

1. **Levels only go up.** `CFSiteShape.Upper`, `BuildUpper`, `UpperMaps` and `LinkUpper` assume depth 1 and above.
2. **Floor counts are rolled per type.** Taverns and temples never rise.
3. **Layouts are procedural only.** Rooms are split from a footprint (`Lay`). A stair is a searched spot, never an
   authored one.
4. **The shaper does too much.** Room splitting, ruin, roofs, stairs, bridges and dressing share one class. Their
   shared passes (ruin, roofs, stair rings, keep-clear) only know procedural rooms.

### The clean slate

- **Two plan sources** produce a building's floors at any depth, basements included: the procedural splitter and the
  authored plan.
- **Shared passes** run after either source: openings (stairs aligned by construction, balconies, bridges), ruin, roofs,
  then dressing.
- **The server** realizes each depth, positive or negative, to a map, and links them.

### Now and later

- **Now:** generalize the levels to any depth, add authored plans as data, and add basements.
- **Later:** pull the shared passes out of `CFHouseShaper` into their own classes.

## The catalog as given

The catalog cannot be used as it is:

- **Stairs do not line up.** In most plans the `^` and the `v` sit on different tiles.
- **Footprints differ between floors.** Some upper floors are a different size from the floor below.
- **Stairs touch walls.** Many stairs sit against a wall, which breaks the stair-ring rule (3×3 of plain floor round
  every stair and round its hole). That rule fixed the awkward climbs.

Each plan is adapted on import, with a comment per plan saying what changed.

## Design

### 1. Levels at any depth

`CFSiteShape.Upper` becomes `Levels`, keyed by any depth, −1 included. The related names follow: `UpperMaps` becomes
`LevelMaps`, `BuildUpper` becomes `BuildLevels`, `LinkUpper` becomes `LinkLevels`.

A basement:

- is a map below the planet, holding an anchored grid, roofed and dark, with air;
- has walls and floors of its own theme: dirt or stone for a cellar, stone for a crypt.

You reach it as storeys are reached: through a hole in the ground floor (the planet tile is removed) onto a stair that
climbs up from the basement. The same 3×3 ring rule applies on both levels.

### 2. Authored plans

A `buildingPlan` prototype holds ASCII rows per depth, all floors the same size. A building type lists the plans it may
use, with a chance. The ASCII is drawn with the front door on the bottom row, and the shaper turns it to face the
street.

The legend follows the catalog:

| Mark | Meaning |
| --- | --- |
| `#` | wall of the building's material |
| `=` | window |
| `+` | door |
| `/` | open doorway |
| `.` | floor |
| `^` | a stair standing here, climbing to the level above |
| `v` | the hole where the stair from below arrives |
| `B` `T` `C` `S` `H` `A` `~` `*` | furniture, mapped to existing prototypes |
| `P` | wall with a painting hung on its inner side |
| space | nothing on this level |

- **Stair direction** is worked out from the plan, toward open floor.
- **Validation at load** checks three things: stairs align between levels, every stair has its ring on both levels,
  and every floor reaches a door or stair.
- **Shared behaviour.** Plans pass through the same shared passes as procedural buildings: holes, ruin, pitched roofs,
  keep-clear, crates and encounters.
- **Rooms** in a plan are found as floor areas bounded by walls and doors, so encounters and crates can use them.

### 3. Basements

- **Every tavern** has a cellar. It holds barrels (the existing crane barrels and small barrels), shelves and crates,
  and its encounter is giant rats.
- **Every church** has a crypt. It holds coffins (`CFCrateCoffin`, `CFCrateCoffinRemains`, `CFSarcophagus`), and its
  encounter is skeletons.
- **A house** has a root cellar at a chance set per site. The default is 0.3.

**Encounters.** One of the village's own encounters moves into a basement and takes that basement's themed creatures at
the same budget. The village's XP and treasure stay the same, and at least one encounter stays on the ground.

A plan that draws depth −1 uses it. Otherwise the cellar is procedural, under part of the footprint. There is only
one level of basement.

### 4. Smaller rooms

New room kinds: pantry, washroom, parlor, cramped bedroom, stairwell. Houses list more of them, and the procedural
splitter takes a smaller room size for houses. The modular room blocks of the catalog become optional interior layouts
on room kinds, used when a room's size fits, turned to fit.

### 5. Paintings

Room kinds hang the existing wall-mounted paintings (`Ported/Decorations/painting.yml`) in tavern halls, parlors,
bedrooms, living rooms and the temple.

## Non-goals

- Basements more than one level down.
- Sky ruins: they stay flat and get no basements.
- Monsters chasing between levels (roadmap 6e).
- Railings.
- A barrel that spawns rats.

## Gaps to state, not guess

- **Furniture.** The catalog's furniture letters map to whatever the existing room kinds already use. A letter with no
  sensible prototype is left as floor and noted.
- **Giant rats.** There is no giant-rat encounter group, so a new `encounter` prototype is made from the existing
  `CFMobGiantRat`.
