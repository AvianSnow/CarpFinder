# Airship Shrink In Place Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** With a client setting on (the default), a sinking airship is drawn shrinking 1 → 0.8 with what lies under it painted over its real floor; off, today's 1.25 → 1.

**Architecture:** `CFAirshipClimbScale.Factor` gains a shrink-in-place form. `CFAirshipClimbVisualsSystem` reads the client cvar to pick it. A capture overlay copies the screen into our own render target just after the sky is drawn, in the pass whose map holds a shrinking ship; the floor overlay paints that copy over the ship's real floor tiles through the weather's tile stencil, with an unlit shader, before drawing the shrunken floor.

**Tech Stack:** C#, RobustToolbox overlays and shaders, NUnit.

**Spec:** `docs/superpowers/specs/2026-12-12-airship-shrink-in-place-design.md` (extends `2026-12-12-airship-climb-scale-design.md`)

## Global Constraints

- No server change, no RobustToolbox edit. Nothing extra drawn or copied while no ship is shrinking in view.
- cvar `cf.airship_shrink_in_place`, `CVar.CLIENTONLY | CVar.ARCHIVE`, default true. Shrink in place: sinking `1 - 0.2 t`, `MinScale = 0.8f`. Rising always `1 + 0.25 t`; cheap sinking `1.25 - 0.25 t`.
- CF rules: `_CF` folders, `CF` ids for upstream kinds (`shader` → `CF…`), locale under `Resources/Locale/en-US/_CF/`, no `List` collection expressions, `[Dependency]` not `readonly`, partial classes.

## Review Focus

- A shrinking ship on the lowest level in view: the copy holds the sky (the parallax draws in the same pass at `WorldSpaceBelowWorld`), so the capture must come after it (`ZIndex` above `ParallaxSystem.ParallaxZIndex`).
- Two viewports, or the window resized mid-climb: the render target is per size and is made again when the size changes.
- The setting flipped mid-climb: the scale jumps from one form to the other. Acceptable; nothing must stick afterwards (the strip pass restores exact values).
- Other effects asking for the screen copy later in the same pass (the z-level blur): they overwrite the engine's shared copy, which is why ours is copied into our own target at once.
- The light of the ship's own level must not darken the painted copy a second time: the paint shader is unlit.

---

### Task 1: The shrink-in-place scale and the setting

**Files:**
- Modify: `Content.Shared/_CF/Adventure/CFAirshipClimbScale.cs`
- Create: `Content.Shared/_CF/CFCVars.Airship.cs` (`public sealed partial class CFCVars`, matching the other `CFCVars.*.cs`)
- Test: `Content.IntegrationTests/Tests/_CF/Adventure/CFAirshipClimbScaleTest.cs`

**Interfaces:**
- Produces: `CFAirshipClimbScale.MinScale = 0.8f`; `Factor(int offset, float progress, bool shrinkInPlace = false)`; `CFCVars.AirshipShrinkInPlace` (`CVarDef<bool>`).

- [ ] Step 1: Add test cases to `CFAirshipClimbScaleTest`: `ShrinkingInPlaceGoesBelowItsOwnSize` with `Factor(-1, 0, true) == 1`, `Factor(-1, 0.5f, true) == 0.9f`, `Factor(-1, 1, true) == 0.8f`, `Factor(1, 1, true) == 1.25f` (rising unchanged).
- [ ] Step 2: Build. Expected: does not compile (no third parameter).
- [ ] Step 3: Implement the parameter and the cvar.
- [ ] Step 4: Run `CFAirshipClimbScaleTest`. Expected: PASS.

### Task 2: The client follows the setting, captures what lies under the ship and paints it over the floor

**Files:**
- Modify: `Content.Client/_CF/Adventure/CFAirshipClimbVisualsSystem.cs` (`FactorOf` reads the cvar through `Subs.CVar`), `CFAirshipClimbFloorOverlay.cs` (paint the copy first)
- Create: `Content.Client/_CF/Adventure/CFAirshipClimbCaptureOverlay.cs`, `Resources/Textures/Shaders/_CF/cf_unshaded.swsl`, `Resources/Prototypes/_CF/Shaders/airship.yml` (`CFStencilEqualDrawUnshaded`: `kind: source`, that path, `stencil: ref 1, op Keep, func Equal`)
- Modify: `Content.Client/_CF/Options/UI/Tabs/CFInterfaceTab.xaml(.cs)` (checkbox), its locale file (`cf-ui-options-airship-shrink` label and a line saying it costs more)
- Test: `Content.IntegrationTests/Tests/_CF/Adventure/CFAirshipClimbVisualsTest.cs`

**Interfaces:**
- Consumes: `Factor(offset, progress, shrinkInPlace)`, `CFCVars.AirshipShrinkInPlace` (Task 1).
- Produces: `CFAirshipClimbVisualsSystem.ShrinksInPlace(CFAirshipClimbComponent climb)` (true when the setting is on and `Offset < 0`); `CFAirshipClimbCaptureOverlay.Copy` (`IRenderTexture?`, the copy for the current pass, valid when `CopiedMap == args.MapId`).
- Capture overlay: `OverlaySpace.WorldSpaceBelowWorld`, `ZIndex = ParallaxSystem.ParallaxZIndex + 1`, `RequestScreenTexture = true`; `BeforeDraw` returns false unless a ship on `args.MapId` shrinks in place with a factor below 1. `Draw` makes or remakes the target at the viewport's size, and copies `ScreenTexture` into it with `RenderInRenderTarget`, drawn over `args.WorldBounds` with an identity transform, as the weather draws its stencil.
- Floor overlay, for a shrinking ship whose copy is ready: `GridStencilSystem.GetTileStencil(args, "cf-airship-cover", "cf-airship-cover-stencil", (grid, tile) => grid.Owner is a shrinking ship)`, draw it with `StencilMask`, then the copy over `args.WorldBounds` with `CFStencilEqualDrawUnshaded`, then `UseShader(null)` and the scaled floor as now.

- [ ] Step 1: Write `CFAirshipClimbVisualsTest.TheSettingChoosesHowASinkingShipIsDrawn`: the same ship and crate set-up as the existing test. Set the client cvar on; add a climb with `Offset = -1`; after 45 ticks and 30 frames the crate's scale is below its own. Remove the climb, run 5 ticks and 30 frames. Set the cvar off; add a climb with `Offset = -1`; after 45 ticks and 30 frames the crate's scale is above its own. Restore the cvar in a `finally`.
- [ ] Step 2: Run it. Expected: FAIL on "below its own".
- [ ] Step 3: Implement the setting read, the capture overlay, the shader, the paint and the checkbox.
- [ ] Step 4: Run `CFAirshipClimb*`, `CFAirshipLevelTest`, `CF.ZLevels`, and `CFLobbyTest` if it builds the options menu. Expected: PASS. Then `dotnet build -c Release -clp:ErrorsOnly`. Expected: Build succeeded.
- [ ] Step 5: Add the setting to the Airships bullet in `.agent/zlevels.md`.
