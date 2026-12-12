# Z-level clean-up and smoothing Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make CarpFinder's z-levels cheaper, smoother across level changes, and smaller, without changing how falling, stairs, ladders, the void or the views behave for players.

**Architecture:** Z-physics moves from a home-made fixed timestep in `Update` into a Robust `VirtualController` that runs inside the physics step. Awake bodies are marked with a component, so the engine skips paused maps. The client predicts only its own body's height, never a level change, and smooths everyone else's height between server ticks. A network keeps one record of its levels. Eyes on other levels are reused across level changes.

**Tech Stack:** C# / RobustToolbox ECS, NUnit integration tests (`Content.IntegrationTests`).

**Spec:** The review in this session (Phase 1, items B1 to B12, D1 to D6; Phase 2, items 1 to 9). B13 was found while writing the plan: the core's tile-change handler listens on the map entity, but a level that is a map holding grids raises `TileChangedEvent` on the grid, so it never fires.

## Global Constraints

- CF code style and rules from `.agent/Projectinstructions.md` and `.agent/ss14rules.md`: file-scoped namespaces, `_CF` folders, `CF` prefixes, `[Dependency]` without `readonly`, `partial` classes, `[SubscribeLocalEvent]` on handlers, no `List<T>` collection expressions, no `stackalloc`.
- Every ported file keeps its CrystallEdge credit header (eshhhed).
- Off limits: anything not part of the z-level code. The only outside edits allowed are callers of removed z-level APIs (`CFHelmControls`, `CFAirshipNavigatorSystem`, `CFDungeonCoreSystem`, tests) and the one marked line in `CFManeuverSystem.OnPullAttempt` (Task 7).
- Tests run with `dotnet test Content.IntegrationTests/Content.IntegrationTests.csproj -c Tools --no-build --filter "FullyQualifiedName~CF.ZLevels"` after `dotnet build -c Tools`. Never run `SpawnAndDirtyAllEntities`.
- No commits unless the user asks.
- `.agent/zlevels.md` is updated with what changed (Task 10).

## Review Focus

- A level that is a map holding grids (the Sky Castle's): a floor taken up under a resting body drops it (B13). Task 2 test `TakingUpTheFloorDropsWhatRestsOnIt`.
- A paused map (mapping): nothing on it falls (B4). Task 3 test `NothingFallsOnAPausedMap`.
- Flying or jumping into a ceiling: no fall damage (B5). Task 2 test `HittingTheCeilingDoesNoFallDamage`.
- Removing a middle level leaves a real hole, not a skip (D2). Task 4 test `RemovingAMiddleLevelLeavesAHole`.
- A player who drops a level keeps the same eye on the level they left (B10). Task 8 test `ChangingLevelKeepsTheEyesItCanReuse`.

---

### Task 1: Delete dead code

**Files:**
- Delete: `Content.Client/_CF/ZLevels/NavMap/` (both files), `Content.Client/_CF/ZLevels/Core/Overlays/CFZLevelDebugOverlay.cs`, `Content.Shared/_CF/ZLevels/Core/EntitySystems/CFSharedZLevelsSystem.Cache.cs`, `Content.Shared/_CF/ZLevels/Chasm/` (component and system: on no prototype or map, and the void does the job).
- Modify: `CFZLevelOpeningCache.cs` becomes `static class CFZLevelOpenings` in `Core/CFZLevelOpenings.cs` with only `IsOpeningTile(Tile, ITileDefinitionManager)` and `IsOpeningTile(Entity<MapGridComponent>, Vector2i, SharedMapSystem, ITileDefinitionManager)`. Update `CFClientTileVolumeSystem`.
- Modify: `CFSharedZLevelsSystem.View.cs`: delete `TryFindZShotOpening`. `CFSharedZLevelsSystem.Movement.cs`: delete `HasTileAbove(Vector2i, …)` and `TryMoveDownOrChasm`; the step calls `TryMoveDown`. Delete `CFZLevelFallOutOfBoundsEvent` and `CFZLevelChasmAttempt`; move the flyer's "do not fall" rule from `OnFlightChasmAttempt` to nothing if nothing else raises it (check `CFSharedZFlightSystem`).
- Modify: server `CFZLevelsSystem.View.cs`: delete empty `InitView` and its call.

- [ ] Step 1: Make the deletions above.
- [ ] Step 2: `dotnet build -c Tools` (errors only). Expected: Build succeeded.
- [ ] Step 3: Run the z-level tests. Expected: same results as before the change.

### Task 2: Small correctness fixes (B5, B6, B8, B9, B12, B13)

**Files:**
- Modify: `CFSharedZLevelsSystem.Update.cs`, `CFSharedZLevelsSystem.Movement.cs`, `Content.Server/_CF/ZLevels/Core/CFZLevelsSystem.cs`, `Void/CFVoidSystem.cs`
- Test: `Content.IntegrationTests/Tests/_CF/ZLevels/CFZLevelTest.cs`

**Interfaces:**
- Produces: `[ByRefEvent] public struct CFZLevelCeilingHitEvent(float impactPower)`, raised where the step meets a ceiling. `CFZLevelHitEvent` is raised only on landing.

- [ ] Step 1: Write the failing tests in `CFZLevelTest`:
  - `TakingUpTheFloorDropsWhatRestsOnIt`: crate on `high` at (0,0) over floor, 60 ticks, then `Open(high, 0, 0)`, 60 ticks; assert `MapOf(crate) == low`.
  - `HittingTheCeilingDoesNoFallDamage`: two floored levels, hero on `low`, `SetZVelocity(hero, 8f)`, 60 ticks; assert `MapOf(hero) == low` and `Health(hero) == Hp`.
- [ ] Step 2: Run them. Expected: both FAIL.
- [ ] Step 3: Fix:
  - B13/B12: the core handles `TileChangedEvent` as a broadcast (`ref TileChangedEvent`), only when the grid's map has `CFZMapComponent`. It looks up bodies per changed tile with one reused `HashSet<EntityUid>` (`_lookup.GetLocalEntitiesIntersecting` on the grid tile), and calls `RequestCacheMovement(groundChanged: true)` (which raises `CFZTileEnteredEvent`) and `RefreshBody`. Delete `CFVoidSystem.OnTileChanged`: its `OnTileEntered` now gets the same bodies.
  - B5: the ceiling branch raises `CFZLevelCeilingHitEvent` (no `CFZLevelHitEvent`, no `LandEvent`).
  - B6: the station loader increments `depth` whether or not a map loaded (log and skip the slot).
  - B8: `ComputeGroundHeightInternal` takes the highest high-ground entity on the tile, and the local tile fraction divides by `grid.TileSize`.
  - B9: no map below returns ground `-floor` (0 on the body's level) instead of `-(floor-1) - 0.1f`. The void decides what happens over nothing.
- [ ] Step 4: Run the z-level and void tests. Expected: PASS, including `NothingBelowMeansNoFall` and every `CFVoidTest`.

### Task 3: Awake bodies are a marker component (B1, B4)

**Files:**
- Create: `Content.Shared/_CF/ZLevels/Core/Components/CFZActiveComponent.cs` (`[RegisterComponent, UnsavedComponent]`, no fields, not networked).
- Modify: `CFSharedZLevelsSystem.Activation.cs`, `.Update.cs`, `.Movement.cs`, `CFZPhysicsComponent.cs` (drop `Sleeping`).
- Test: `CFZLevelTest.cs`

**Interfaces:**
- Produces: `public bool IsAwake(EntityUid uid)`, replacing `ActiveBodies`. `WakeBody` adds `CFZActiveComponent`, `SleepBody` removes it. The step iterates `EntityQueryEnumerator<CFZActiveComponent, CFZPhysicsComponent, TransformComponent, PhysicsComponent>`, which skips paused entities. The dirty-move set is a `HashSet<EntityUid>` cleared each step: a per-step scratch with nothing worth saving.

- [ ] Step 1: Write `NothingFallsOnAPausedMap`: `low`, `air` (open), combine, `Maps.SetPaused(air, true)`, hero on `air`, 60 ticks; assert `MapOf(hero) == air`.
- [ ] Step 2: Run it. Expected: FAIL.
- [ ] Step 3: Implement the interface above. A body asleep on a map that is unpaused later wakes on its next move, as it does today.
- [ ] Step 4: Run the z-level tests. Expected: PASS.

### Task 4: One record of a network's levels (D2)

**Files:**
- Modify: `CFZMapComponent.cs` (remove `MapAbove`, `MapBelow`), `CFZMapNetworkComponent.cs` (remove `SortedZLevels`, `SortedMin`, `SortedMax`; `ZLevels` becomes `Dictionary<int, EntityUid>`; `ZLevelByEntity` stays as its reverse index, written only by the two server methods), `CFSharedZLevelsSystem.Maps.cs`, server `CFZLevelsSystem.Maps.cs`, every reader that compared a value to `null` (`CFZLevelsSystem.cs`, `CFZNetworkTimeSystem`, `CFWeatherSystem`, `CFZLevelsRoofSystem`, mapping commands), `Content.Client/_CF/Adventure/CFHelmControls.cs`.
- Test: `CFZLevelTest.cs`

**Interfaces:**
- Produces: `public bool TryGetLevelBounds(Entity<CFZMapNetworkComponent?> network, out int min, out int max)` in `CFSharedZLevelsSystem`. `MapOffset` reads `network.ZLevels[depth + offset]`. `GetAllMapsAbove` and `GetAllMapsBelow` walk depths one by one and stop at a hole, nearest first.

- [ ] Step 1: Write `RemovingAMiddleLevelLeavesAHole`: three levels, `Levels.TryRemoveMapsFromNetwork(network, [mid])`; assert `Offset(low, 1)` is null, `Offset(high, -1)` is null, and `TryGetLevelBounds` gives (0, 2).
- [ ] Step 2: Run it. Expected: does not compile (`TryGetLevelBounds`).
- [ ] Step 3: Implement. The helm shows `level - min + 1` of `ZLevels.Count`.
- [ ] Step 4: Run the z-level and airship tests (`CF.Adventure.CFAirshipLevelTest`, `CFAirshipVoyageTest`). Expected: PASS.

### Task 5: Z-physics runs in the physics step (B2, B3, D4)

**Files:**
- Create: `Content.Shared/_CF/ZLevels/Core/EntitySystems/CFZPhysicsController.cs`: `public sealed partial class CFZPhysicsController : VirtualController`, overriding `UpdateAfterSolve(bool prediction, float frameTime)` to call `CFSharedZLevelsSystem.StepBodies(prediction, frameTime)`.
- Modify: `CFSharedZLevelsSystem.Update.cs` (no `Update` override, no accumulator), `CFSharedZLevelsSystem.cs` (drop the two cvar subscriptions), delete `Content.Shared/_CF/CFCVars.ZLevels.cs` entries `ZLevelsPhysicsTickRate` and `ZLevelsPhysicsClientSimulation` (the file goes if it holds nothing else).

**Interfaces:**
- Produces: `public void StepBodies(bool prediction, float frameTime)`. With `prediction` true (client), it steps only bodies whose `PhysicsComponent.Predict` is set, and never calls `TryMove`: a predicted height below 0 or above 1 waits for the server to move the body. `CFZLevelHitEvent`, `CFZLevelCeilingHitEvent`, `LandEvent`, `CFZLevelFallMapEvent`, `CFZBodyStatusChangedEvent` and `CFZTileEnteredEvent` are raised only when `!prediction || _timing.IsFirstTimePredicted`. `protected virtual void OnHeightStepped(Entity<CFZPhysicsComponent> ent) {}` is called after each stepped body (Task 6 uses it).

- [ ] Step 1: Implement. Process the dirty-move set at the start of `StepBodies`.
- [ ] Step 2: Build; run all z-level, void, chasm edge, ladder and airship level tests. Expected: PASS. Fall timings may move by a tick; a test that pinned a tick count is checked, not loosened blindly.

### Task 6: Smooth heights on the client (D5)

**Files:**
- Create: `Content.Client/_CF/ZLevels/Core/CFZVisualHeightComponent.cs` (client-only marker: `VisualPosition` float, `VisualLevel` int).
- Create: `Content.Client/_CF/ZLevels/Core/CFZHeightSmoothing.cs`: `public static float Step(float visual, float target, float frameTime)`, approaching `target` by `1 - exp(-frameTime * Rate)` with `Rate = 30f`, and snapping when `|target - visual| > 2`.
- Modify: `CFZPhysicsComponent` (`AutoGenerateComponentState(fieldDeltas: true, raiseAfterAutoHandleState: true)`), `CFClientZLevelsSystem.cs`.
- Test: `Content.IntegrationTests/Tests/_CF/ZLevels/CFZHeightSmoothingTest.cs` (plain class, no game).

**Interfaces:**
- Consumes: `OnHeightStepped` (Task 5).
- Produces: the visual pass reads `VisualPosition` from `CFZVisualHeightComponent`. The marker is added when a state or a predicted step brings a non-zero height, and removed when the visual height is back at 0 and nothing is applied. When `CurrentZLevel` differs from `VisualLevel`, `VisualPosition -= CurrentZLevel - VisualLevel` first, so a level change does not jump. A predicted body uses `LocalPosition` directly. Status-effect sprites are offset only for children of marked bodies.

- [ ] Step 1: Write `CFZHeightSmoothingTest`: `Step(0, 1, 1/60f)` is between 0 and 1; after 30 steps of 1/60 it is within 0.01 of 1; `Step(0, 3, 1/60f) == 3`.
- [ ] Step 2: Run it. Expected: does not compile.
- [ ] Step 3: Implement the smoothing, the marker and the visual pass over marked bodies only; the eye offset reads the visual height too.
- [ ] Step 4: Run it, then the z-level view tests. Expected: PASS.

### Task 7: Pulling across levels respects walls and keeps a grab (B11)

**Files:**
- Modify: `Content.Shared/_CF/ZLevels/Pulling/CFZLevelPullingSystem.cs`, `CFZLevelPullingTransitionComponent.cs` (add `WasGrabbed` bool), `Content.Shared/_CF/Actions/CFManeuverSystem.cs` (one marked line).
- Test: `CFZLevelTest.cs`

**Interfaces:**
- Produces: the pulled body is moved toward the puller's crossing point by `SharedPhysicsSystem.SetLinearVelocity`, so walls stop it. `WasGrabbed` is recorded on `CFZLevelBeforeMapMoveEvent` when the puller grabs the pulled creature. When the pull resumes, `OnPullAttempt` returns early for a body with `CFZLevelPullingTransitionComponent` (`// CarpFinder: a pull carried across a level is not a new Grapple`), and a recorded grab is applied again with `CFConditionSystem.ApplyGrabbed(target, puller)`.

- [ ] Step 1: Write `AGrabCarriedUpALevelHoldsWithoutANewRoll`: hero grabs and pulls a second hero on `low` beside stairs; give the target a full action pool; move the puller up with `TryMoveUp`, place the target on the stairs' top tile, run ticks; assert the target is on `high`, still grabbed, and the puller spent no actions.
- [ ] Step 2: Run it. Expected: FAIL.
- [ ] Step 3: Implement.
- [ ] Step 4: Run the z-level and maneuver tests (`CFManeuverTest`). Expected: PASS.

### Task 8: Eyes are kept by level and follow every tick (B10)

**Files:**
- Modify: `CFZLevelViewerComponent.cs` (`Eyes` becomes `Dictionary<EntityUid, EntityUid>`: level map to eye; drop `EyesMap`), server `CFZLevelsSystem.View.cs`.
- Test: `CFZLevelViewTest.cs`

**Interfaces:**
- Produces: `MendEyes` works out the wanted maps from the viewer's map, keeps an eye already on a wanted map, deletes eyes for maps no longer wanted, and spawns only the missing ones. Eyes are moved to the viewer every tick; the rebuild runs only when dirty or once a second.

- [ ] Step 1: Write `ChangingLevelKeepsTheEyesItCanReuse`: a player on the upper of three levels; note the eye on the bottom level; move the player down one level; run ticks; assert the bottom level's eye is the same entity, and the top level now has one.
- [ ] Step 2: Run it. Expected: FAIL.
- [ ] Step 3: Implement.
- [ ] Step 4: Run the view tests. Expected: PASS, including `OnTheCastleTheIslandBelowIsSent`.

### Task 9: The renderer looks at every grid in view (D6)

**Files:**
- Modify: `CFSharedZLevelsSystem.View.cs`, `Content.Client/_CF/ZLevels/Core/ScalingViewport.CFZLevels.cs`.
- Test: `CFZLevelTest.cs`

**Interfaces:**
- Produces: `public bool HasOpeningInView(EntityUid map, Box2 worldAabb)` in `CFSharedZLevelsSystem`: true when the area holds open sky (no grid), an empty tile, or a transparent tile on any grid. It reuses a scratch list of grids and allocates nothing. `TryFindEmptyTiles` builds the view's world box without an array and calls it.

- [ ] Step 1: Write `AnOpeningOnAnyGridInViewCounts`: a level with a fully floored grid at the origin and a second grid beside it with one open tile; assert `HasOpeningInView` over a box covering both is true, and over the first grid alone is false.
- [ ] Step 2: Run it. Expected: does not compile.
- [ ] Step 3: Implement.
- [ ] Step 4: Run it. Expected: PASS.

### Task 10: Docs and the whole check

**Files:**
- Modify: `.agent/zlevels.md` (controller, marker, client prediction rule, ceiling event, removed cvars and chasm path), `.agent/codebase.md` if a row names a removed type.

- [ ] Step 1: Update the docs.
- [ ] Step 2: `dotnet build -c Tools` then the whole `FullyQualifiedName~CF.ZLevels|FullyQualifiedName~CFAirship|FullyQualifiedName~CFManeuverTest|FullyQualifiedName~CFSkyCastle` run. Expected: PASS, or known failures listed in `roadmap.md` only.
- [ ] Step 3: `dotnet build -c Release -clp:ErrorsOnly`. Expected: Build succeeded.
