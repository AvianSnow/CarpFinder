# Airship climb scale: design

## Intent

When an airship rises or sinks a z-level (the helm's up and down arrows, a 3 second climb), the ship and everything on it is drawn larger, to sell rising toward the camera, or drawn from large back to normal, to sell sinking away. Once the climb is over everything is drawn at its normal size. It is a look only: drawn on the client, with no change to collision, positions or RobustToolbox.

## Goals

- Rising: the ship and all on it grow from 1 to 1.25 over the climb, then are drawn at 1 once on the level above.
- Sinking: the ship moves to the level below at the start of the climb and is drawn shrinking from 1.25 to 1 over it.
- Everything aboard keeps its place on the drawn deck: crew, walls, crates, furniture, items on the floor.
- Someone aboard keeps their own body in the middle of their screen while it happens.

## Non-goals

- Collision, physics, positions, the server's view of the ship: unchanged.
- Lights and shadows are not scaled. The lit area stays where the real ship is.
- Nothing on other grids, and no other way of changing level (falls, stairs), is scaled.

## Anti-goals

- Any edit to RobustToolbox.
- The real floor showing around the drawn ship. This is why the ship is never drawn smaller than itself.
- Anything aboard drifting off its place on the deck, or the crew's camera sliding away from their body.

## Approaches

1. **The ship is never drawn smaller than itself (picked).** A client overlay draws a scaled copy of the ship's floor over the real one, and each sprite aboard is scaled and pushed out from the ship's centre. A larger copy covers the real floor, so this needs nothing hidden. Sinking needs the one server change below so it can run large-to-normal.
2. **Shrink in place and hide the real floor.** The same, but sinking runs 1 to smaller on the old level, with a copy of what lies under the ship, saved in our level render loop, painted over the real floor. Timing stays as today both ways, at several times the work, a full-screen copy each frame of a climb, and edge cases (the sky on the bottom level, grids underneath, lighting).
3. **Moving the ship's grid away on the client for its own level's pass**, so the engine does not draw its floor. Dropped: moving a networked grid on the client sets off every transform and tile listener aboard.

Picked by the user: 1.

## How it works (decided)

- **Server (`CFAirshipHelmSystem`):** when sinking, `TryBegin` moves the ship down at once, with everything that follows a level change today (`ResyncChildren`, console refresh), and keeps `CFAirshipClimbComponent` for the 3 seconds, nobody steering. `Finish` then only gives the helm back. Rising is unchanged: the move happens at the end.
- **What the client reads:** `CFAirshipClimbComponent` is networked. It gains the climb's start time and length beside `EndsAt` and `Offset`, so the client knows how far along it is.
- **The scale:** rising `1 + 0.25 t`, sinking `1.25 - 0.25 t`, with `t` going from 0 to 1 over the climb. Around the middle of the ship's floor.
- **Floor:** a client overlay draws each of the ship's tiles from its tile sprite and variant, scaled about the ship's middle, under the entities. It draws only in a render pass whose map is the ship's, so a ship seen on the level below is scaled there too.
- **Aboard:** every drawn entity under the ship is scaled by the factor and pushed out from the middle by its distance from it times the factor minus one. This works alongside the z-level height offset, which already moves sprites each frame. The local player's camera gets the same push, so their body stays centred.
- **After:** at the end of the climb (the component gone) every scale and push is taken back.

## Left to the builder

- Where the sprite pass lives (beside `CFClientZLevelsSystem`'s offset pass, or a pass of its own after it) and how it takes its changes back.
- Tile rotation and mirroring flags, and whether tile edges are drawn (a missing edge for 3 seconds is acceptable).
- The test approach: the scale curve is pure math; the server's sink-at-start change has a server test in `CFAirshipLevelTest`.
