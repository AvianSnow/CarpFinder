# Monolith MIT z-level additions for CarpFinder — implementation plan

**Status** — Stages 1–5 implemented and tested locally on 20 December 2026. All 246 final integration cases ran and passed. The timed client checks used the headless renderer. Visual review of two moving decks together remains separate.

**Goal:** Review and selectively port useful CrystallEdge z-level changes present in Monolith’s `eris-pzn2` checkout into CarpFinder, preserving CarpFinder’s existing true map-stack behavior and MIT-only source scope.

**Source checkout:** `C:\project\Monolith` (branch `eris-pzn2`, audited HEAD `aac02a4f46c08a0f3abf50ef8ac4af4c5c121307`).

**Architecture:** CarpFinder’s existing `_CF/ZLevels` is the authoritative implementation. Port only discrete, useful deltas from Monolith’s `_CE/ZLevels`; translate identifiers and dependencies into CF conventions, and retain CarpFinder’s map/grid, void, roof, fall-damage, PVS and controller fixes. The new connector and grid synchronization systems sit alongside that map stack.

**License scope:** Monolith’s repository policy defaults post-cutoff contributions to AGPLv3 unless otherwise stated. The reviewed `_CE/ZLevels` files with an explicit “sublicensed under MIT License” header are eligible for this plan. Keep those headers/attribution in the port. Files without explicit MIT headers are excluded until the author confirms their license. Planet code in `_DV/Planet` and `_Mono/PlanetMap` is outside this plan and must not be copied as MIT based on the headers reviewed so far.

## Global constraints

- Do not edit `C:\project\Monolith` or upstream `RobustToolbox/`.
- Before each source file is copied or adapted, verify its current header in the checked-out branch. A folder-level or branch-level assumption is not enough.
- Preserve MIT headers and any CrystallEdge attribution, then add CarpFinder’s port note without removing upstream notices.
- Do not replace CarpFinder files wholesale. Its 12 December rewrite and subsequent fixes are intentional and documented in `.agent/zlevels.md`.
- Keep CF naming and namespace rules from `.agent/Projectinstructions.md`; all new CF code belongs under `_CF/` and uses `CF` identifiers.
- The user requested implementation, Release client and server runs, and at least five minutes of gameplay after each stage. The live checks start in the lobby with `startround`.

## Explicitly in scope for MIT review

Candidate files with explicit MIT headers in Monolith’s `_CE/ZLevels` include the shared/server/client core, mapping commands and prototypes, roofs, flight, ghost movement, weather, speech, PVS, and the newer grid-network files. In particular:

- `Content.Server/_CE/ZLevels/Core/CEZGridConnectorSystem.cs`
- `Content.Server/_CE/ZLevels/Core/CEZGridSyncSystem.cs`
- `Content.Server/_CE/ZLevels/Core/CEZLevelsSystem.Transit.cs`
- `Content.Server/_CE/ZLevels/Core/CEZLevelsSystem.PilotControl.cs`
- `Content.Server/_CE/ZLevels/Core/CEZLevelsSystem.WallCollision.cs`
- `Content.Server/_CE/ZLevels/Core/CEZGroundFrictionController.cs`
- `Content.Shared/_CE/ZLevels/Core/Components/CEZGridConnectorComponent.cs`
- `Content.Shared/_CE/ZLevels/Core/Components/CEZGridNetworkComponent.cs`
- `Content.Shared/_CE/ZLevels/Core/Components/CEZTransitMapComponent.cs`

This is a candidate list, not blanket authorization for every file currently in those directories. Each header and dependency must be checked at implementation time.

## Excluded until separately cleared

Header audit on 20 December 2026 scanned all 95 files under `Content.Shared/_CE/ZLevels`, `Content.Server/_CE/ZLevels`, and `Content.Client/_CE/ZLevels` at the source commit above. Eighty-eight have an explicit `sublicensed under MIT License` header in the first 20 lines; seven do not. The no-header files are:

- `Content.Server/_CE/ZLevels/Gravity/CEAutoGridGravityComponent.cs`
- `Content.Server/_CE/ZLevels/Gravity/CEAutoGridGravitySystem.cs`
- `Content.Server/_CE/ZLevels/LaddersCache/CEZLevelsLaddersCacheComponent.cs`
- `Content.Server/_CE/ZLevels/LaddersCache/CEZLevelsLaddersCacheSystem.cs`
- `Content.Shared/_CE/ZLevels/Climbing/CEZLevelClimbingSystem.cs`
- `Content.Shared/_CE/ZLevels/Core/EntitySystems/CESharedZLevelsSystem.Utils.cs`
- `Content.Shared/_CE/ZLevels/Throwing/CEZLevelThrowingSystem.cs`

Do not port these unless their authors or maintainers confirm MIT licensing in writing or an explicit MIT header is added by the rights holder. Recheck each source header before any later adaptation; this audit is a snapshot, not blanket clearance.

Do not port `_DV/Planet` or `_Mono/PlanetMap` systems, shaders, prototypes, maps or assets under this plan. They are separate planet implementation/content and were not found to have explicit MIT headers. Do not copy `_Mono` assets: asset licensing is separate and must be checked per attribution metadata.

## Stage 1 — Establish a file-level source and delta manifest

**Header gate completed:** all 95 files in the three `_CE/ZLevels` trees were scanned at the audited commit; 88 are MIT-marked and seven are excluded above. The three already-present grid component contracts (`CEZGridComponent`, `CEZGridNetworkComponent`, and `CEZGridConnectorComponent`) each have the explicit MIT header and are adapted in the untracked CF files. No other source has been copied by this header audit. The defined implementation set and behavior baseline are recorded below.

**Stage 2 candidate manifest (reviewed 20 December 2026):** source headers below are the explicit four-line `sublicensed under MIT License` notice linked to the SS14 license, except where noted. Each candidate header was rechecked at the audited commit.

| Monolith source | CarpFinder counterpart | Delta classification | Dependency / decision |
|---|---|---|---|
| `Content.Server/_CE/ZLevels/Core/CEZLevelsSystem.WallCollision.cs` | No server counterpart. CF has no flying-grid wall response in `_CF/ZLevels`; the shared z-level movement system is a rewrite. | New capability: manually resolve a moving hull against wall entities on a z-level. Candidate only; no CF failing scenario is established. | Uses `CESharedZLevelsSystem.GetWallContacts` from `Content.Shared/_CE/ZLevels/Core/EntitySystems/CESharedZLevelsSystem.WallCollision.cs` (explicit MIT header), plus stock physics/map APIs. That helper calls `GetSweptArea` in the excluded, no-header `CESharedZLevelsSystem.Utils.cs`; a future port must replace that dependency with CF-owned logic or defer it. Monolith applies the response to `CEZGridFallerComponent` grids. CF has no corresponding grid-faller controller. |
| `Content.Server/_CE/ZLevels/Core/CEZLevelsSystem.Transit.cs` | No transit-map or convoy implementation. CF's `CFAirshipHelmSystem` moves one ship with `CFSharedZLevelsSystem.TryMove`; it does not create an intermediate transit map. | New capability: physical vertical transit, docked-grid movement, and convoy transit. Not a small fix to CF's current map move. | Depends on `CEZTransitMapComponent` (explicit MIT; currently no CF counterpart), grid-network APIs and `CEZGridConnectorSystem`/`CEZGridSyncSystem` (both explicit MIT; not ported), shuttle/docking/console APIs, and transit-specific events. Defer until Stage 3 establishes a concrete transit use and network foundation. |
| `Content.Server/_CE/ZLevels/Core/CEZLevelsSystem.PilotControl.cs` | No pilot vertical-force or takeoff spool controller. CF helm begins a timed climb and then calls `TryMove`. | New capability: pilot-driven takeoff/landing and in-flight vertical control, coupled to the transit implementation. | Depends on transit maps, grid faller state, ground/gravity helpers, and effects/prototypes. All identified `_CE/ZLevels` source dependencies are MIT-marked, but the capability is coupled to the deferred transit candidate. Defer with Transit; do not adapt independently. |
| `Content.Server/_CE/ZLevels/Core/CEZGroundFrictionController.cs` | No CF `_ZLevels` friction controller. | New capability: apply ground grip as force during the physics solve, accounting for thrust accumulated in that step. | Directly depends on `CEZLevelsSystem.GroundFriction.cs` (explicit MIT) and engine `MoverController`/physics APIs. The source's same-step force ordering is a distinct behavior; no CF scenario currently establishes that it is needed. Keep as an optional candidate pending a named airship ground-creep test case. |
| `Content.Shared/_CE/ZLevels/Core/Components/CEZTransitMapComponent.cs` | No CF component. | Data contract for transit maps and convoy links; not reusable without the transit feature. | Explicit MIT header. Defer with `CEZLevelsSystem.Transit.cs`. |
| `Content.Shared/_CE/ZLevels/Core/Components/CEZGridComponent.cs`, `CEZGridNetworkComponent.cs`, `CEZGridConnectorComponent.cs` | `Content.Shared/_CF/ZLevels/Core/Components/CFZGridComponent.cs`, `CFZGridNetworkComponent.cs`, `CFZGridConnectorComponent.cs` (already present in the working tree). | New data contracts; already adapted. No behavior yet. | All three source files have explicit MIT headers. Their existing CF adaptations retain MIT notices and add a port note. Connector and sync behavior remains Stage 3, not part of the Stage 2 fixes. |

**Behavior/test baseline:** ordinary level traversal and falls are covered by `CFZLevelTest`, `CFVoidTest`, and `CFLedgeGraceTest`; level tile changes, roofs, view/PVS, and smoothing by `CFZLevelTileChangeTest`, `CFZLevelRoofCastTest`, `CFZLevelViewTest`, and `CFZHeightSmoothingTest`; the current map-stack combine behavior by `CFZNetworkCombineTest`. Airship movement and landing are covered by `CFAirshipLevelTest`, `CFAirshipLandingTest`, and `CFAirshipVoyageTest`. These tests cover CF's existing behavior but do not cover Monolith-style transit convoys, wall response for a flying grid, or same-step ground friction. There is no grid-network lifecycle test or payload measurement yet because connector behavior is not implemented. Existing CF details and intentional differences are documented in `.agent/zlevels.md` (especially “Airships” and “What was changed in the port”). No baseline tests were run for this read-only manifest review.

**Stage 1 decision:** the candidate set is classified. Transit and pilot control were deferred as a coupled new feature; wall collision and ground friction remain optional candidates and require a concrete CarpFinder scenario before any code is ported. The user later requested the single-airship flight slice and then Stage 3 grid networks.

## Stage 2 — Isolated fixes to current CF behavior

Review completed 20 December 2026. **No candidate is an isolated fix to a demonstrated current CF behavior, so Stage 2 makes no code changes.**

- **Wall collision:** Monolith resolves walls for moving `CEZGridFallerComponent` grids. CarpFinder has no grid-faller component or controller, and the relevant candidate is coupled to that movement model. The swept-area helper also comes from the excluded no-header utility file. Current CF airships move as ordinary shuttle grids on maps that hold grids, or are parked on a map-grid planet; the documented cases have no demonstrated missing wall response. A future wall-collision port needs a failing CF scenario and a CF-owned swept-area implementation.
- **Ground friction:** Monolith's controller is coupled to the same grid-faller/vertical-gravity model and applies ground grip to a grid moving over a z-level map-grid. CF does not have that state: a ship on a planet map-grid is parked/static, while ships on map levels that hold grids use stock shuttle motion. No case demonstrates that CF needs same-step ground grip now.
- **Transit and pilot control:** these are new, coupled gameplay capabilities that require transit maps and grid-network behavior. They are deferred to Stage 3 and cannot be treated as isolated fixes.

No regression tests were added or run because no behavior change was accepted. Stage 2 is complete with an empty implementation set; a future concrete reproduction can reopen a candidate without importing Monolith's unrelated movement architecture.

**Scope update** — The initial pilot request covered a single airship. The later Stage 3 request added connected grids and the full network review.

## Stage 3A — Single-airship pilot flight (user-requested)

Implemented 20 December 2026:

1. Helm up/down controls send held input and release input when lifted or when the UI closes. The server verifies the actor still pilots that console and aggregates input per ship.
2. Vertical input requires a working gravity component and an unblocked neighboring level. Flight accelerates up to 0.5 levels/second. Releasing eases toward the nearer endpoint; a blocked endpoint holds the ship at the edge until input changes.
3. Each moving deck has a temporary `CFZTransitMapComponent` map between its lower and upper maps. It inherits the shared stack components and any available breathable atmosphere. Stage 4 replaces the original global ship overrides with nearby view subscriptions.
4. The client renders the lower, transit and upper maps at fractional depths following Monolith's `ScalingViewport.CEZLevels.cs` model. Each pass keeps the rider's chosen zoom, with height moving the scenery only along screen Y. The upper plane fades in as the ship approaches. Nearby observers see the whole transit map move at the same fixed scale.

The initial flight slice covered single airships. Stage 3 extends it to connected decks. Docked shuttles still refuse the move. One-click timed climbs remain supported.

**Build** — The Tools and Release applications built. The earlier full-solution Release check found `RA0033` in `CFGOAPTribeJobTest.cs`. See Stage 5 for the final solution check.

**Flight coverage** — The Stage 3 integration cases drive pilot input in both directions and remove a connector in mid-flight. The graphical run tracked test airship 4755 from Sky Castle through five consecutive sky levels and back. Stage 4 and 5 use the headless Release client for the timed checks. Headless checks establish gameplay state and replication. The revised moving-deck compositing still needs a visual check with a graphical client.

### Original Stage 1 review steps

1. Record each candidate’s exact Monolith path, header text, source commit, and corresponding CarpFinder path or “new”.
2. Compare candidate files against CarpFinder equivalents after normalizing `CE`/`CF` identifiers. Classify each difference as:
   - already implemented in CF;
   - a bug fix that can be isolated;
   - a new capability with a clear CarpFinder use;
   - fork-specific or engine-version-specific, therefore not ported.
3. For each new dependency, check its own header. Stop a candidate if it relies on excluded/no-header code; replace that dependency with an existing CF helper or defer the feature.
4. Capture current behavior and test coverage for map movement, roofs, grid transitions, transit/airship movement, falls and network state size before editing.

**Exit condition:** A reviewed manifest has no unresolved source file in the implementation set and clearly separates reusable logic from already-present CF behavior.

### Original Stage 2 criteria

Port only small, independently justified fixes from explicit-MIT files. Likely review areas are wall collision across levels, transit transitions, pilot control and ground friction. Do not take a change solely because Monolith has it: show the CarpFinder case it fixes and ensure it does not reverse behavior recorded in `.agent/zlevels.md`.

For each accepted fix:

1. Adapt the smallest relevant method or event handling into the existing CF system.
2. Keep CF-specific checks for map-parented loose bodies, biome-map holes, void handling, map/grid floors, gravity controller timing, fall damage, PVS and weather.
3. Add a focused regression test to the relevant existing `_CF/ZLevels` test class.
4. Update `.agent/zlevels.md` with the behavior and its origin/license note.

**Exit condition:** Each delta has a named failing-before/passing-after scenario and does not change unrelated z-level semantics.

## Stage 3 — Add connected grid-network capability as an optional feature

Treat grid networks as the main new feature candidate, separate from the existing map z-level stack:

**Implementation** — The physical grid network is separate from the map stack. Splits process larger components first and break ties by grid UID. Merges select the largest overlap with a manager UID tie-break. Recalculation preserves existing world poses. Before and after each physics step, the server shares momentum by mass and inertia and restores the relative layout on distinct maps.

The helm checks all decks before a crossing and gives each deck its own gap map. The server validates cached links against the target tile and both gap endpoints. Removing a connector lets each detached group settle independently. Ordinary docked shuttles still use CarpFinder's docking refusal.

**Source review** — The 11 C# files below each have an explicit MIT sublicense notice in the first 20 lines at the audited commit. The paths in this table are relative to each project's `_CE/ZLevels/Core` in Monolith and `_CF/ZLevels/Core` in CarpFinder except for the CF helm, which lives in `Content.Server/_CF/Airship`. The client loopback fix is local to CarpFinder.

| Project | Monolith file | CarpFinder file |
| --- | --- | --- |
| Server | `CEZGridConnectorSystem.cs` | `CFZGridConnectorSystem.cs` |
| Server | `CEZGridSyncSystem.cs` | `CFZGridSyncSystem.cs` |
| Server | `CEZLevelsSystem.Grids.cs` | `CFZLevelsSystem.GridNetworks.cs` |
| Server | `CEZLevelsSystem.PilotControl.cs`, `CEZLevelsSystem.Transit.cs` | `CFAirshipHelmSystem.VerticalFlight.cs` |
| Shared | `Components/CEZGridComponent.cs` | `Components/CFZGridComponent.cs` |
| Shared | `Components/CEZGridNetworkComponent.cs` | `Components/CFZGridNetworkComponent.cs` |
| Shared | `Components/CEZGridConnectorComponent.cs` | `Components/CFZGridConnectorComponent.cs` |
| Shared | `Components/CEZTransitMapComponent.cs` | `Components/CFZTransitMapComponent.cs` |
| Shared | `EntitySystems/CESharedZLevelsSystem.Grids.cs` | `EntitySystems/CFSharedZLevelsSystem.Grids.cs` |
| Client | `ScalingViewport.CEZLevels.cs` | `ScalingViewport.CFZLevels.cs` |

**Validation** — The Tools integration build and both Release builds succeeded. Giving VSTest local testhost access resolved its previous timeout. The first run exposed an invalid transit fixture. The replacement uses two mapped CF test airships and the helm input path. All 38 focused cases passed, including 9 network cases, 28 hero round spawns and the reconnect test. All 16 follow-up cases passed for helms, landings, visuals, anchored grids and map combining.

The final Stage 3 run passed all 21 cases covering networks, local addresses and Sky Castle. The Release client joined `localhost` once with both loopback families available. In a separate headless run the lobby received `readyall true` and `startround`. Pitchwick visited all three ships and the castle over 303 seconds of gameplay with no application errors or dropped states. See the Stage 5 note on the castle return and pressure damage.

A preliminary run without the development config loaded a stock station. It logged NPC transform and Pow3r errors, state drops and a Discord connection timeout. The verified game runs used the CF development preset with Sky Castle, loopback-only networking, separate local saves and Discord disabled. The older findings on the stock map were outside this port.

1. Define CF components/prototypes for a connector and its network only where needed. Keep map-depth membership (`CFZMapNetwork`) distinct from physical grid-network membership.
2. Port/adapt the connector resolution logic for linked grids on adjacent z-levels, including anchor state changes, termination, tile changes and grid splits.
3. Preserve network identity across recalculation where possible. On split or merge, make survivor selection deterministic and avoid re-snapping unrelated grids.
4. Port synchronization only if CarpFinder has a concrete movable multi-grid use case. Validate anchor offsets/rotation and rigid-body velocity behavior; Monolith’s sync implementation itself warns that it needs investigation.
5. Revalidate any transit convoy / linked-grid state after a z-level network changes.
6. Add mapper-facing prototypes/commands only if a real mapped test scene uses connectors. Avoid importing Monolith planet content or its whole editor workflow.

**Required behavior tests:** connector joins two adjacent level grids; removal/split separates only the affected grids; merge does not move unrelated grids; tile deletion stops a stale connector link; network shutdown cleans memberships; moving/transiting a connected group preserves relative offsets and does not erase lateral physics impulses.

**Exit condition:** Grid networks work in a minimal two-level CF test map, with no change to ordinary unlinked grids or existing adventure map stacks.

## Stage 4 — Client presentation and PVS review

The server sends the runtime manager and replicates member and connector references. It replaces global ship overrides with local eyes for nearby transit decks. The rider's viewport also draws moving decks below the rider. The normal renderer and the transit renderer share the existing five-level view below.

**Validation** — Both Release projects built. The integration pool disables spatial PVS by default. After enabling it explicitly, all three new visibility cases passed. In `stage4c.trx`, the two-deck view contained 323 entities. Compressed full component states measured 9,294 and 9,298 bytes across the two join cases, with a maximum of 1,075 bytes per grid. The thresholds are 61,440 bytes together and 20,480 per grid. These are fixture measurements with CFStateSize. An actual packet also has protocol overhead. All 66 cases in `stage4regression.trx` passed, including the 28 hero spawn cases, reconnect, visibility and the planet and castle size tests.

**Live result** — The first Stage 4 process pair ended early. The fresh `4d` run reached Sky Castle after `startround` and stayed in gameplay for 306 seconds. The server confirmed Pitchwick on each airship and on castle maps 3 and 1. No errors, dropped states or unexpected disconnects appeared in either log. Startup produced main-loop timing warnings. The later gameplay event review found a lethal teleport destination on return to the castle, recorded under Stage 5.

## Stage 5 — Full regression and docs

**Regression results** — The full Tools rebuild succeeded. Stage 5's initial runs exposed two independent test setup failures recorded as dirty disposal. The stairs now start with a single successful grapple. Both ladder scenarios set the seed immediately before the Athletics check to avoid a natural 20 changing the degree. The six focused checks passed. The final `stage5verified.trx` contains 246 passes, no failures or skips. This covers the complete CF z-level and airship suites, including the cases below, plus anchored grids, sky castle and planet state sizes, all 28 player spawn cases, local connection handling, reconnect and the cooking test affected by the Release analyzer.

- `CFZLevelTest`
- `CFZLevelTileChangeTest`
- `CFZLevelRoofCastTest`
- `CFZLevelViewTest`
- `CFZNetworkCombineTest`
- `CFZHeightSmoothingTest`
- `CFVoidTest` and `CFLedgeGraceTest`
- new connector/network tests from Stage 3

**Map loading** — Sky Castle creates some maps with a depth before assigning a manager. UID zero means unassigned. `MapsNeedALiveStackBeforeSharingAnOffset` confirms distinct maps need a live network containing both depths. Previously two maps awaiting assignment could compare as members of the same network.

**Build and reproduction** — The full solution built in Tools and Release, followed by direct Release builds of both applications. The pre-existing `RA0033` in the tribe cooking test was fixed by giving the existing Raw tag a typed reference. The full Release build had 981 warnings and zero errors. The isolated test build directory was removed. Local evidence remains under `bin/CFZReview` and `bin/Content.Server/logs` until the next clean.

For the live checks use `Resources/ConfigPresets/Build/development.toml`, an isolated server data directory and both loopback addresses on one port. Connect the Release client to `localhost` with that port. Once in the lobby run `readyall true`, then `startround` on the test server. Confirm the player attachment and `GameplayState` on the client and `InGame` in `listplayers`. The timed runs use `--headless` and server `tpto` transfers between the castle and test airships. Return to a spawn point listed by `entities prototyped CFSpawnPointAdventurer`. Verify `Transform/GridUid` and `Transform/MapID` with `vvread`. Count at least 300 seconds from confirmed gameplay and scan both logs before shutdown. The pilot controls and mid-flight split are also exercised through the helm in integration tests.

**Test route correction** — `tpto` to a grid uses its physics center of mass. On SkyCastle0 this is (1.703, 3.486) inside the closed wooden door on tile (1, 3). The first Stage 5 run confirmed `AirBlocked = True` on that door. The event database recorded pressure damage on the grid-center return in Stage 3, Stage 4 and the first Stage 5 run. The latter two players died there. This is a test teleport into solid geometry. The airship transfers themselves showed no pressure damage. Check the player's actual health and the round's `admin_log` records in addition to the application logs.

**Final live check** — The corrected `5b` run connected to a dual-loopback server through one IPv4 connection, reached the lobby, received `startround` and entered gameplay. Round 9 ran for 312 seconds after confirmed gameplay, from 19:15:30 to 19:20:42 Budapest time. Pitchwick started and finished alive with 15 HP. The server confirmed the player on the three airships, the upper castle at depth 2 and the original Adventurer spawn. No pressure damage, suffocation or critical state events were recorded. There were no application errors, unexpected disconnects, state drops or stale network warnings. The startup logs contain main-loop timing and ignored prototype warnings. The only disconnect was intentional server shutdown.

## Review checklist

- [x] Every copied/adapted source file has an explicit MIT header verified from the checked-out `eris-pzn2` commit.
- [x] No AGPL-default, no-header, planet-system or unlicensed asset content entered CarpFinder.
- [x] Existing CF z-level behavior and documented fixes remain intact.
- [x] Grid membership is separate from map-level membership. Tests cover unanchoring, tile removal, splits, manager deletion, deck deletion and gap cleanup.
- [x] Synchronization does not reset or lose physical velocity unexpectedly.
- [x] Measured first states for linked decks, late joins, planets and the castle pass the existing budgets.
- [x] Focused tests cover each accepted behavior and all relevant existing z-level tests pass.
- [x] `.agent/zlevels.md` describes the final implementation and provenance.
