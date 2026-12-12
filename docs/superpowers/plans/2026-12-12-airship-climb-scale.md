# Airship Climb Scale Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** While an airship climbs a z-level, draw it and everything on it scaled (rising 1 → 1.25, sinking 1.25 → 1 after an immediate move down), and back at normal size once the climb is over.

**Architecture:** The server moves a sinking ship at the start of its climb; `CFAirshipClimbComponent` carries the climb's length so the client can work out how far along it is. A shared pure helper gives the scale. On the client, a two-pass sprite system scales and pushes every drawn entity aboard (strip before animations, apply after the z-level post-animation pass), the local player's eye gets the same push, and a world overlay draws a scaled copy of the ship's floor under the entities.

**Tech Stack:** C#, RobustToolbox ECS, client `Overlay`, NUnit integration tests.

**Spec:** `docs/superpowers/specs/2026-12-12-airship-climb-scale-design.md`

## Global Constraints

- No edit to RobustToolbox. Client-only visuals: no change to collision or positions.
- Scale: rising `1 + 0.25 t`, sinking `1.25 - 0.25 t`, `t` from 0 to 1 over the climb, about the middle of the ship's floor.
- CF rules: `_CF` folders, `CF` prefixes, `Content.*.CF.*` namespaces, `[Dependency]` without `readonly`, partial classes, `[SubscribeLocalEvent]` attributes, no `List` collection expressions or `stackalloc`.

## Review Focus

- A ship whose climb ends or is cut short (component removed, ship deleted): every sprite and the eye go back exactly, including bodies that walked off mid-climb. Covered in Task 2's test (removal mid-climb).
- A sprite whose offset or scale is also animated (z-level height, swing animations): the push must not accumulate frame to frame. Covered by the strip/apply split; Task 2's test runs many frames and checks the offset returns to its base.
- A rotated ship: the push follows the ship's world frame, and a sprite with `NoRotation` gets it unrotated.
- A ship seen from another level (drawn in a `ZEye` pass): the floor copy draws in the pass whose map is the ship's.
- Entities in containers (held, worn, in crates): not touched, since they are not drawn on their own.

---

### Task 1: The climb carries its length, a sinking ship moves at once, and the scale curve

**Files:**
- Modify: `Content.Shared/_CF/Adventure/CFAirshipHelm.cs` (`CFAirshipClimbComponent`)
- Create: `Content.Shared/_CF/Adventure/CFAirshipClimbScale.cs`
- Modify: `Content.Server/_CF/Adventure/CFAirshipHelmSystem.cs` (`TryBegin`, `Finish`)
- Test: `Content.IntegrationTests/Tests/_CF/Adventure/CFAirshipLevelTest.cs`, new `Content.IntegrationTests/Tests/_CF/Adventure/CFAirshipClimbScaleTest.cs` (plain fixture)

**Interfaces:**
- Produces: `CFAirshipClimbComponent.Duration` (`TimeSpan`, `[DataField, AutoNetworkedField]`); `public static class CFAirshipClimbScale` with `public const float MaxScale = 1.25f;`, `public static float Factor(int offset, float progress)` (progress clamped to 0..1; offset > 0 rising, otherwise sinking), `public static float Progress(TimeSpan now, CFAirshipClimbComponent climb)` (0 with a zero duration means finished: returns 1).

- [ ] Step 1: Write `CFAirshipClimbScaleTest`: `Factor(1, 0) == 1`, `Factor(1, 0.5f) == 1.125f`, `Factor(1, 1) == 1.25f`, `Factor(-1, 0) == 1.25f`, `Factor(-1, 1) == 1f`, `Factor(1, 2f) == 1.25f` (clamped). In `CFAirshipLevelTest.AHelmTakesItsShipUpTheCastlesLevels`, right after the sinking `TryBegin`, assert the ship's `MapUid` is already `first` ("A sinking ship is on the level below at once."), it still has `CFAirshipClimbComponent` and its shuttle is disabled; after the last 120 ticks also assert the component is gone and the shuttle is enabled.
- [ ] Step 2: Build and run both. Expected: the scale test does not compile; then the level test fails on "at once".
- [ ] Step 3: Implement. `TryBegin` sets `Duration = ClimbTime`; when sinking it does what `Finish` does after its checks (halt, `TryMove`, halt, `ResyncChildren`, `RefreshShuttleConsoles`) at once. `Finish` moves only a rising ship; a sinking one only gets its helm back.
- [ ] Step 4: Run `CFAirshipClimbScaleTest` and `CFAirshipLevelTest`. Expected: PASS.

### Task 2: The client draws a climbing ship scaled

**Files:**
- Create: `Content.Client/_CF/Adventure/CFAirshipClimbVisualsSystem.cs` (strip and apply passes, eye offset), `Content.Client/_CF/Adventure/CFAirshipClimbScaledComponent.cs`, `Content.Client/_CF/Adventure/CFAirshipClimbFloorOverlay.cs`
- Test: new `Content.IntegrationTests/Tests/_CF/Adventure/CFAirshipClimbVisualsTest.cs` (connected pair)

**Interfaces:**
- Consumes: `CFAirshipClimbScale.Factor`, `Progress` (Task 1).
- Produces: client-only `CFAirshipClimbScaledComponent` (`float Factor = 1`, `Vector2 Pushed` in sprite space, `Vector2 WorldPush`), on each entity the passes touched this climb.
- Strip pass: a system with `UpdatesBefore` `AnimationPlayerSystem` and `CFClientZLevelsPreAnimSystem`: for every `CFAirshipClimbScaledComponent`, `Offset -= Pushed`, `Scale /= Factor`, then zero/1 them.
- Apply pass: a system with `UpdatesAfter` `CFClientZLevelsPostAnimSystem`: for each ship with `CFAirshipClimbComponent` and `MapGridComponent`, `f = Factor(offset, Progress(now))`, centre = the grid's `LocalAABB.Center` in world space; walk the ship's transform children recursively, skipping entities in containers; for each with a sprite, world push `(worldPos - centre) * (f - 1)`, in sprite space unrotated for `NoRotation` else rotated by the negative world rotation (as `CFClientZLevelsPostAnimSystem` does), add it to `Offset`, multiply `Scale` by `f`, store all three on the marker. A marker not re-applied this frame (climb over, walked off) is removed after the strip.
- Eye: `GetEyeOffsetEvent` on `CFAirshipClimbScaledComponent` adds `WorldPush` rotated by the negative eye rotation, as `CFClientZLevelsSystem.OnEyeOffset` does with height.
- Floor overlay: `OverlaySpace.WorldSpaceBelowEntities`, registered by the visuals system. For each climbing ship whose map is `args.MapId`, set the handle's transform to scale-about-centre times the ship's world matrix and draw each tile: its `ContentTileDefinition.Sprite` texture (via `IResourceCache`), region `(variant * h, 0, (variant + 1) * h, h)` with `h` the texture height, into the tile's local box. Rotation and mirroring flags are ignored, and tile edges are not drawn.

- [ ] Step 1: Write `CFAirshipClimbVisualsTest.AClimbingShipIsDrawnLargerAndThenAsBefore`: a level map with a 5x5 grid, a player body on it, a `CFSmallWoodenCrate` two tiles east of the middle. Note the crate's client sprite scale and offset. On the server add `CFAirshipClimbComponent` to the grid with `Offset = 1`, `Duration = 3s`, `EndsAt = now + 3s`. Run 45 ticks and 30 client `FrameUpdate(1/60)`s. Assert the client crate's sprite scale is larger than noted on both axes, and its offset moved east (x larger). Remove the component on the server, run 5 ticks and 30 frames. Assert scale and offset equal the noted values (within 0.0001), and the crate has no `CFAirshipClimbScaledComponent`.
- [ ] Step 2: Run it. Expected: FAIL (scale unchanged).
- [ ] Step 3: Implement the component, both passes, the eye offset and the overlay.
- [ ] Step 4: Run it, then `CFAirshipLevelTest`, `CF.ZLevels` and `CFBattleFormVisualsTest`. Expected: PASS.
- [ ] Step 5: Add a line to the Airships bullet in `.agent/zlevels.md`: the climb draws the ship scaled (client, `CFAirshipClimbVisualsSystem`), and a sinking ship moves at the start. `dotnet build -c Release -clp:ErrorsOnly`. Expected: Build succeeded.
