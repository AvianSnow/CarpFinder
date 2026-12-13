# Basement earth, tunnels, room blocks and ladders

Short design, approved by the user on 13 December 2026.

## Why

Village basements float in a void: a player who breaks a cellar wall walks out into nothing. The user wants solid,
unbreakable earth round them, some cellars joined underground, the catalog's room blocks that never fit a house to be
used, small houses to rise by ladder, and rooms laid from a block not to come out sparse.

## Decisions

1. **Solid earth, as CP14 does it.** CP14's underground maps carry a biome that is floor plus an indestructible wall on
   every tile (`CP14CavesIndestructibleFill`), and dig the cave out of it. A biome only spawns the chunks near a player,
   so the cost is bounded. Our basement level gets the same: a biome template of dirt floor (`CFFloorDirt`) with a new
   `CFWallDirtIndestructible` (the earth wall's sprite, no `Destructible`, not workable, not broken by Strikes, spells
   or `CFObjectBreakSystem`) on every tile. Cellars, crypts and tunnels are reserved and dug out of it, as the village
   is on the planet. The void (`CFVoid`) is gone from the basement level.
2. **Falling stays narrow.** On a planet, a body only falls through an empty tile that the site dug on purpose (a
   basement stair or ladder hole). Earth below never pulls things down from unloaded ground.
3. **Tunnels.** In a village with two or more basements, one or two pairs of nearby basements are joined by a 3-wide
   tunnel of dirt floor, with a doorway in each cellar's wall. A tunnel bends at most once, does not cross another
   basement, and holds no encounter (rubble or a cobweb at most). It keeps clear of stair and ladder rings.
4. **Room blocks fit within.** A block is used in any room at least its size (either orientation), set against the back
   wall and centred, the rest plain floor. Every fitting placement is tried and the one that lands the most pieces wins.
   If fewer than three quarters of its pieces would land, the room uses its `items` instead. A house wide enough may
   take a 5×3 back room, so Master Suite, Hearth & Prep and Dining Alcove can appear, and the small kinds (pantry,
   washroom, cramped bedroom) can take a 3-wide room when their 3×3 block exists.
5. **Ladders for small houses.** A building chosen to rise that has no room for a stair rises by ladder instead of
   staying one storey, whenever its material has a ladder. Find what keeps ladder spots rare and widen it without
   breaking the ladder rule (the ladder hangs on a wall that does not fall; the tile in front and the step-off tile
   above are clear).

## Approaches considered

- Earth: (a) a biome fill, as CP14 (picked: bounded cost, nothing spawned far from players); (b) a ring of
  indestructible walls laid round each cellar (still leaves a void beyond, and visible gaps at corners); (c) filling the
  whole level with entities at generation (expensive, the user's worry).
- Room blocks: exact-size only (today; most blocks never fire) versus fit-within with best placement (picked).

## Left to the builder

The tunnel count per village, the exact fraction for "too sparse" (three quarters is the target), and how the biome is
attached to the basement level (on the map as a planet, or on the level's grid), as long as the tests below hold.
