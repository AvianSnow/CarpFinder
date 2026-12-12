# Airship climb: shrink in place (a client setting)

Follows `2026-12-12-airship-climb-scale-design.md`, which this extends.

## Intent

A sinking airship can be drawn shrinking below its own size, with what lies under it painted over its real floor so the floor does not show round it. It costs a full-screen copy each frame of such a climb, so it is a per-player setting: a player on a slow machine turns it off and keeps today's look.

## Goals

- Setting on, sinking: the ship (already on the lower level, as today) is drawn shrinking from 1 to 0.8 over the climb, and snaps back to 1 at the end, as a rise snaps back from 1.25.
- Setting on: the ship's real floor is covered by what lies under it on that level: the levels below, or the sky when it is on the lowest level in view.
- Setting off: exactly today's look (sinking 1.25 to 1).
- Rising is unchanged in both: 1 to 1.25.

## Non-goals and anti-goals

- No server change. The server keeps moving a sinking ship at the start of its climb, for everyone.
- No RobustToolbox edit. No cost at all while no ship is shrinking in view.
- The real floor or a black hole must never show round the shrunken ship.

## Approaches

Picked by the user: **C**, a per-player setting with the server keeping its current timing. Turned down: **A**, a per-player setting with the server moving a sinking ship at the end, where the cheap mode would lose the sinking effect; and **B**, a server setting, which a player on a slow machine cannot turn off. The earlier approach list (scaled copy only, shrink in place, moving the grid on the client) is in the first design.

## How it works (decided)

- **Setting:** a client cvar, `cf.airship_shrink_in_place` (`CVar.CLIENTONLY | CVar.ARCHIVE`), on by default (my call: it is the better look, and the setting exists to turn it off). A checkbox on our Interface tab (`CFInterfaceTab`), labelled "Airships shrink as they sink", with a line saying it costs more.
- **The scale:** `CFAirshipClimbScale.Factor` gains a "shrink in place" form: sinking `1 - 0.2 t` (`MinScale = 0.8`). Rising and the cheap form are as before.
- **The copy:** a capture overlay in `WorldSpaceBelowWorld`, ordered after the sky (`ParallaxSystem.ParallaxZIndex`), asks for the screen texture in the pass whose map holds a shrinking ship, and copies it at once into a render target of our own, since the engine's screen copy is shared and later effects overwrite it. At that moment the screen holds the levels below, already drawn by our render loop, or the sky.
- **Painting it back:** the floor overlay, before drawing the scaled floor, draws our copy over the ship's real floor tiles only, masked the way the weather is (`StencilMask` and `StencilDraw`, a tile stencil of the ship's grid), and unlit so the light of the ship's own level does not darken it a second time. Then it draws the shrunken floor on top.
- **Sprites aboard:** unchanged: scaled and pushed by the factor, which can now be below 1.

## Left to the builder

- How the tile stencil of one grid is drawn (`GridStencilSystem` or an own pass over the grid's tiles).
- The test approach: the scale math as a plain test; the setting choosing the form on the client in a client test; the capture and paint are a look and are checked by eye in a real client.
