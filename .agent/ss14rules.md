# SS14 rules — warnings and errors to avoid

CarpFinder code should compile without these. Do not patch `RobustToolbox/` to silence them. That fork is shared with non-modded clients.

## RA0051 — `[Dependency]` must not be `readonly`

Robust assigns `[Dependency]` fields after the object is constructed. `readonly` will become a compile error.

```csharp
[Dependency] private CFDyingSystem _dying = default!;
```

Do not write `[Dependency] private readonly`. Code copied from crystall-punk-14 always has it; strip it when porting, and make the class `partial`.

## Namespaces never contain `_CF`

The folder is `_CF`; the namespace is `CF`. `Content.Server/_CF/Temperature/` is `namespace Content.Server.CF.Temperature;`. Ported CP14 files arrive as `Content.*._CP14.*`, so a find-and-replace to `._CF.` is still wrong.

## Do not name a CF namespace after an upstream one

Inside `namespace Content.Shared.CF.Combat`, a bare `Damage` resolves to `Content.Shared.CF.Damage` before any `using`. That is why damage types live in `Content.Shared.CF.DamageTypes`, not `CF.Damage`.

## No collection expressions for `List<T>`

The client sandbox rejects `CollectionsMarshal.SetCount`. A collection expression that builds a `List<T>` (`return [item, item];`) compiles to that call and the client dies at startup with `Assembly Content.Client failed type checks`.

Build the list with `new List<T>()` and `Add`. Array expressions (`new[] { "a" }`) are fine.

## No `stackalloc` or `Span<T>` locals in content code

`Span<int> x = stackalloc int[4];` compiles to IL the client sandbox cannot verify. The server and integration tests run fine, but the client dies at startup with `ILVerify: Instruction cannot be verified` and `Assembly Content.Shared failed type checks`. Use plain locals or a normal array. Only a real client start catches this, so start the client after adding low-level code.

Joining a `char` to a string does it too: `char.ToUpperInvariant(name[0]) + name[1..]` compiles to a `ReadOnlySpan<char>` and the client dies with `Sandbox violation: Access to method not allowed`. Use `name.Substring(0, 1).ToUpperInvariant() + name.Substring(1)`.

## A XAML root element must not be an abstract class

A control whose XAML root is its base class (`<stations:CFCraftStationView ...>`, needed so the typed names are generated) makes XamlIL emit a `Build` method that does `new` on that base. If the base is abstract, the client dies at startup with `ILVerify: Cannot construct an instance of abstract class` and `Assembly Content.Client failed type checks`. Integration tests do not run the sandbox, so only a real client start shows it. Make such a base a `[Virtual]` class with virtual members, as `CFCraftStationView` is.

## Stock damage does not reach CF HP

Anything that calls `TryChangeDamage` writes to the bar, and CF HP never hears of it, so a creature can die with full hit points. `CFStockHeatSystem` catches heat. Cold, suffocation and pressure are not caught yet.

To catch one, handle `BeforeDamageChangedEvent` and cancel it. `DamageModifyEvent` is not enough: stock temperature damage passes `ignoreResistances: true`, which skips that event. Deal the CF damage later, in `Update`, not in the handler, so the bar is not rewritten in the middle of a damage call.

## Do not sum SS14 damage

`DamageableSystem.GetTotalDamage`, `GetAllDamage`, and `GetDamagePerGroup` are obsolete: do not treat damage as one number. `DamageableComponent.TotalDamage` and `Damage` are access-restricted to `DamageableSystem`.

Pathfinder hit points are the source of truth. Write the SS14 bar with `DamageableSystem.SetDamage` (one `Blunt` value derived from CF HP and mob thresholds). Do not read the current total and add a delta.

## Do not dispose UI controls

`Control.Dispose()` and `Control.Dispose(bool)` are obsolete (`CS0618`). Overriding `Dispose(bool)` also warns `CS0672`.

Remove a control from the UI tree. Do not add an empty `Dispose` override that only calls `base.Dispose`. The lobby editor overlay (`HumanoidProfileEditor` under `_CF`) follows this.

## Check lengths in a NetMessage

A `NetMessage` that reads a length must call `buffer.AssertAtLeastSize` before it allocates or loops, or a client can claim a huge length and make the server allocate it. Use the sizes in `NetMessageExt`, such as `count * NetMessageExt.MinSizeOfString`. This is not a debug assert: a size that is too large disconnects a real client, so use the true minimum. Stock messages were fixed with `RobustToolbox` 294.0.2.

CF has no `NetMessage` of its own. Prefer `[Serializable, NetSerializable]` events: NetSerializer checks those lengths itself, up to 64 MiB per call. Anything a client sends still needs checking in its handler, as `CFShopSystem.Purchase` does with `MaxItems`.

## Actions are added on map init

Since the upstream merge of 17 December 2026, `ActionContainerSystem.EnsureAction` (and so `SharedActionsSystem.AddAction`) refuses an entity that is not yet map-initialized: it logs an error and adds nothing. Add a component's action on `MapInitEvent`, never `ComponentInit` or `ComponentStartup`. The engine raises `MapInitEvent` for a component added to an entity that is already map-initialized, so a component given in play still gets it. `CFSharedScentSystem` is the example.

## Test pairs fail on any error logged

Since engine v299 a test fails when the server or client logs an error while it runs or while its pair starts, even if every assert passed. An error that used to scroll by unseen is now a failing test: fix the cause, do not lower the log level.

## Stock types that moved in the merge of 17 December 2026

- `FlammableSystem` is abstract in `Content.Shared.Atmos.EntitySystems`; the server's is `ServerFlammableSystem` (it alone has `Resist`). `FlammableComponent` is writable only by `FlammableSystem`: set the fade with our `SetFirestackFade` (`Content.Shared/_CF/Temperature/FlammableSystem.CF.cs`, a partial of the stock class) and stacks with `SetFireStacks` or `AdjustFireStacks((uid, comp), amount, ignite)`.
- `StationPostInitEvent` is in `Content.Shared.Station.Events`.
- The engine's `PlacementManager` is `PlacementSystem`, so its overlay is `PlacementSystem+PlacementOverlay`. `ScalingViewport.CFZLevels.cs` finds it by that name: a type looked up by a string is not caught by the build.
- Radial menu options have no `BackgroundColor` or `HoverBackgroundColor`: a slice is coloured by a style class (`AddStyleClass`), and ours are in `CFRadialSheetlet`.

## Stock formats that changed in the merge of 28 December 2026

- An organ's `markingsDisplacement` takes the id of a `displacementData` prototype per layer (`Hair: CFDispVoxDisplacementHair`), never an inline `sizeMaps`. `Inventory` and `Hands` displacements stay inline. An organ in the old form is dropped as prototypes load, which the build does not show: run the YAML linter.
- `hideableLayers` on `VisualOrganMarkings` lists plain names (`Hair`), without `enum.HumanoidVisualLayers.`. `dependentHidingLayers` is gone. `VisualOrgan.layer` keeps the `enum.` form.
- Stock calls the evacuation shuttle once 70% of the crew are dead (`shuttle.auto_call_due_to_crew_dead_enabled`). It is off in both config presets, or a party that dies ends the round.
- The engine is held at v299.3.0, on the SS14 developers' advice, although upstream content is on v300. Do not move to v299.3.2 or plain v300.0.0: both load `Content.Client` twice when the client is started from source, and it dies with `DefaultGameScreen cannot be converted to DefaultGameScreen`. Move to the first tagged release that has #7373. The launcher marks v299.3.0 insecure and gives its players v299.3.2, which works for a packaged client.
- Upstream's two colour commits for v300, #47453 and #47454, are reverted while the engine is on v299: there, colours given to `DrawPrimitives` and a filled `DrawCircle` still need `Color.ToSrgb`. When the engine moves to v300, revert that revert, or the radar, maps and radial menus are too bright. An upstream merge does not bring them back by itself.
- An organ is drawn from its `Appearance` data, a frame after that data changes. An organ with no `Appearance` component is never drawn and nothing is logged (`CFDisplacementTest.EveryVisualOrganHasAnAppearance`). Code that spawns a body and reads its sprite in the same frame has to apply the looks first, as `CFHumanoidFormVisualsSystem.DrawNow` does.
- One `dotnet test` run is stopped after 20 minutes (`PoolManagerTestEventHandler`), and every later test then fails with `Pool manager has not been initialized`. Run the whole suite in parts.

## Event subscriptions

Only one system can subscribe to each directed component and event pair. Check both `[SubscribeLocalEvent]` handler signatures and manual `SubscribeLocalEvent<...>` calls. They share the same registry, so a duplicate compiles and throws `Duplicate Subscriptions` at startup.

- For `CFZGridNetworkComponent`, `CFZLevelsSystem` clears memberships on `ComponentShutdown`. `CFZGridConnectorSystem` schedules a rebuild on `ComponentRemove`.
- A system's subscriptions to one event must all have the same `before:` and `after:`, even on different components, or every game start throws `uses different ordering constraints`.
- `MobStateComponent` + `MobStateChangedEvent` is already taken by `SharedStunSystem`. Subscribe to the broadcast, not the component.
- `ComponentShutdown` is a by-ref struct since engine 297: a handler takes `ref ComponentShutdown args`. It no longer converts to `EntityEventArgs`, so one helper cannot serve it and `ComponentStartup` both. The other lifecycle events (`ComponentInit`, `ComponentStartup`, `ComponentRemove`) are still classes.
- `ComponentTreeSystem` has no `InitialCapacity` to override since engine 298.
- `MobStateChangedEvent` has no `[ByRefEvent]`. Existing handlers are by-value. A `ref` handler throws `Attempted to subscribe by-ref and by-value to the same broadcast event`.
- `SolutionTransferComponent` + `AfterInteractEvent` belongs to `SolutionTransferSystem`, and that handler never checks `Handled`, so nothing ordered before it can stop it. `CFTapSystem` answers `InteractUsingEvent` on the `DrainableSolutionComponent` of the thing being drawn from instead, which runs first and ends the chain.
- `ProjectileComponent` + `BeforeProjectileHitEvent` is already handled by `CFStrikeSystem`. Do not add another subscriber. Party blocks and strike resolution belong in that handler.
- Melee friendly-fire cancels `GettingAttackedAttemptEvent` (raised from `CanAttack`) before the strike runs.
- `StandUpAttemptEvent` runs for "could it stand?" checks and several times per stand. Never charge a cost there. A finished stand is `TryStandDoAfterEvent`.
- `CanPull` and `BeingPulledAttemptEvent` run for every verb menu. Anything with a cost or a roll goes on `PullAttemptEvent`, which only `TryStartPull` raises.

## Stock behaviour that surprises

- `SharedStunSystem.TryKnockdown` rejects a duration of zero even when `force` is true. For a voluntary rest, use a `null` duration with `autoStand: false` on a body with `StandingState` and `Crawler`. Use `TryStanding` to get up. Without `Crawler` the engine falls back to paralysis.

- A stock body can carry a `ReplacementAccent` whose prototype has `fullReplacements`: the kobold, most animals, slimes. It swaps the whole line for a noise before anything else sees it, so the speaker cannot read their own words either. `CFLanguageAccentSystem` removes it from anything with `CFLanguages`, at map init. Accents that only change words or letters, such as `LizardAccent`, stay.
- Stock uses the item sizes `Ginormous` and `Colossal` to mean "does not go in a bag", not "heavy": the quiver, a bucket, a mop, and the `VirtualItem` placeholder that fills the second hand on a two-handed wield or a pull. `CFBulk.FromItemSize` counts those sizes as 3 Bulk, so wielding a greatsword made a character encumbered until 17 December 2026. `CFEncumbranceSystem.ItemTenths` skips a `VirtualItem`, and a CF item of size Large or more states its `CFBulk`.
- Stock `SlowOnDamage` is on every species and simple mob (70% speed at 60 damage, 50% at 80), and the stock bar mirrors missing CF Hit Points, so a hurt character crawled. Before it applies the slowdown it raises `ModifySlowOnDamageSpeedEvent` on the body: `CFSlowOnDamageSystem` answers 1 for everyone. Stock's adrenaline effect cancels it the same way.
- A `Storage` only takes what its grid has room for, even through `SharedContainerSystem.Insert` with `force: true`: the first greatsword went into the adventurer's kit and the next did not, with no error. A test that fills a bag in a loop until a number is reached never ends and takes the machine's memory with it. Use fixed counts and a test bag with a large grid, as `CFEncumbranceTest` does.
- Mobs do not collide. `MobLayer` is not in `MobMask`, so they overlap and push through `MobCollisionComponent`. `PreventCollideEvent` changes nothing between two mobs. Cancel `AttemptMobCollideEvent` and `AttemptMobTargetCollideEvent` instead. Neither event says who the other mob is.
- A click in combat mode is a swing, even with a non-weapon in hand. `AfterInteractEvent` does not run. Use `UseInHandEvent` for anything that has to work in a fight.
- `MeleeHitEvent.Direction` is null for a click and set for a wide swing.
- The flanking sensor is a fixture, so `GetEntitiesIntersectingBody`, `GetAABBNoContainer` and `GetWorldAABB` all see a creature as 2.5 tiles wide. That silently ended every climb near a wall (`ClimbingComponent.TransitionCollisionMask` is 0 on combatants for this) and gave "no room to stand" beside any table (marked fix in `SharedStunSystem.Knockdown`). `LookupFlags.Sensors` lookups find a creature that far out too. `InRangeUnobstructed` is not affected: it skips non-hard fixtures on a hard body.
- `InRangeUnobstructed` between two entities measures surface to surface. NPC melee measures center to center, so a creature can pass the first and still be out of swing range.
- `GhostRole` alone lists a role that cannot be taken: only `GhostTakeoverAvailable` handles `TakeGhostRoleEvent`, so the menu shows it and `Takeover` returns false. A monster gets both from `CFMonsterGhostRole`.
- `MobBaseKobold` has its own `GhostRole` with `prob: 0.05`, non-antagonist rules and `GhostTakeoverAvailable`. The first parent's copy wins, so a CF kobold sets `prob: 1` and `rules` itself, or the role is deleted at map init 19 times in 20. Check a stock parent before calling a field redundant.
- `StepTrigger` measures overlap with `GetAABBNoContainer`, which takes in the flanking sensor. A creature whose hard body touches a trigger at all counts as standing fully on it, so a stock chasm dropped anyone a pixel over the edge. `CFChasmEdgeSystem` decides chasms by the creature's centre instead. Anything else built on `StepTrigger` (slippery puddles, mousetraps, lava) still has this. A broken window's frame used it and knocked anyone beside it prone at once: it is `CFBrokenGlass` now.
- A thin ray fits through a gap the body does not. A creature sent straight at a one-tile gap catches its corner and circles there, so `CFGOAPSteeringSystem.CanWalkStraight` casts down each side as well.
- A smashed `CFWindowWooden` leaves a broken frame, which is a half wall to climb and can trip whoever is beside it. A smashed door leaves a door frame, which still blocks a body although it is not `Impassable`.
- A bow's `ContainerAmmoProvider` reports its capacity as `int.MaxValue`, so `GunAmmoPrecondition` sees one arrow as about 0%. `RangedCombatCompound` drops the bow as empty, picks it up and repeats. Use `CFArcherCompound`.
- `GunCombatCompound`'s `JukeOperator` strafes for the whole plan, not once. Its `MoveToOperator` uses `shutdownState: PlanFinished`, which leaves steering registered, and an NPC that has arrived then keeps its last move input forever. Strafing hides that, so take both out together.
- A bow holds one arrow, and nothing in stock AI reloads a gun. `CFArrowSupply` nocks the next one.
- Kobolds and other `MobBaseAncestor` mobs use the `monkey` inventory template, which has no pockets, belt or back. Stock `pocket1` also depends on `jumpsuit`. CF kobolds use the `CFKobold` template (`Resources/Prototypes/_CF/InventoryTemplates/kobold.yml`): a pocket, a belt and a back slot, with `CFKoboldBackpack` on the back from their gear.
- With two parents, the first parent's copy of a component wins. `parent: [ CFMobSomething, CFGOAPBrain ]` keeps the mob's own `HTN`, which is why `CFGOAPDriverSystem` removes `HTN` from anything with a brain as it initialises.
- A thrown item without `LandAtCursor` ends its flight at about 80% of the way and slides the rest, so it never hits what the cursor is on. Every thrown weapon needs it, and `CFThrownWeaponTest` checks that.
- `BeforeThrowEvent.Direction` is read-only and already clamped to `HandsComponent.ThrowRange`. Range has to change in `HandsSystem.ThrowHeldItem`.
- Stock times a flight as if air did not slow the item, so a long throw lands short. `CFStrikeSystem.OnThrown` stretches `LandTime` for thrown weapons.
- `EmbeddableProjectile` embeds on any touch of a thrown item, with no roll, and `EmbedAttach` is private. Set `embedOnThrow: false` and raise `ProjectileHitEvent` on the item to stick it.
- `OpenStorage` empties a closet before it raises `StorageAfterOpenEvent`, so the contents are already gone. Watch `EntGotRemovedFromContainerMessage` on the creature.
- Changing a child only queues a new measure, and the queue runs on a real frame. A test that changes a control and calls `Measure` again on an ancestor reads the old size and passes for nothing. Measure a new control, built in the state the test wants.
- A horizontal `BoxContainer` measures its children in order, so a long `RichTextLabel` before a button asks for the whole width and the button is pushed past the window's edge, or squeezed to nothing. Lay the row out yourself: measure the button first and give the text what is left, with `RectClipContent` on. `CFAdventureRow` (text beside the button) and `CFPremadeHeroRow` (text above it) do this, and their UI tests check the button stays inside at several widths.
- A horizontal `BoxContainer` gives its first child the whole width to measure in, so a `WrapContainer` there never wraps and pushes its neighbours out of the window. Use a `GridContainer` with a fixed column count, as the editor header's attribute line does.
- Setting `BaseButton.Pressed` in code raises neither `OnToggled` nor `OnPressed`. A test cannot click that way: give the behaviour a method and call it.
- `TabContainer.SetTabVisible` does not lay the tab row out again: the tab buttons are worked out only in `Measure` and `Arrange`. A tab shown after the first layout is neither drawn nor clickable until something else invalidates the container, such as switching tabs. Call `InvalidateMeasure()` on the container after changing which tabs show.
- `OnMouseEntered` and `OnMouseExited` are for the exact control under the cursor, so a panel "loses" the mouse when it moves onto one of the panel's children. To ask whether the mouse is over an area, compare `IInputManager.MouseScreenPosition` with `GlobalPixelRect`.
- A `Storage` claims every click made on it with an item: `OnInteractUsing` sets `Handled` even when the insert is refused, so no `AfterInteract`, no `PlaceableSurface` and no other `InteractUsing` handler after it runs, and the player only sees "too big" or "cannot be inserted". It raises `StorageInteractUsingAttemptEvent` first (CF added `User` and `Used` to it): cancel that for the items that should fall through. `CFCookingSurfaceSystem` does it for everything that is not fuel, `CFSharedCookerSystem` for plates and mugs on a pot.
- `Injector` with `ignoreMobs: true` pops up "This injector can only interact with containers!" on any mob it is used on, before the drink is drunk. CP14 built its mugs and buckets on it. Ours use stock `SolutionTransfer`.
- `SolutionTransferSystem` pours before it fills, and `TryGetTransferrableSolutions` never looks at volume, so an empty mug used on anything that is both `Refillable` and `Drainable` (every barrel) says the mug is empty and does nothing. `CFTapSystem` fills an empty container first.
- Stock counts an item in another creature's inventory slot as out of reach (`SharedInteractionSystem.IsAccessible`), so a bag worn by someone else opens and its window closes on the next tick's range check. Answer `AccessibleOverrideEvent` on the bag, as `CFSaddlebagsSystem` does for a pet's.
- A hand cannot take an item straight from a worn slot such as a pocket: `TryPickupAnyHand` returns false. Call `InventorySystem.TryUnequip` first. Storage is fine.
- Nothing outside stock can refuse a meal: `AttemptIngestEvent.Handled` means the food was eaten, not that it was stopped. What a creature can eat is its stomach organ's `specialDigestible` whitelist (exclusive unless `isSpecialDigestibleExclusive: false`) against `requiresSpecialDigestion` on the food's `Edible`. `StomachComponent` is access-restricted and not networked, so a feat that changes the diet swaps the organ (`CFGrantOrgan`), which the client then sees.
- A bound user interface's state (`SetUiState`) is shared by every player who has it open. Something that is one player's own, such as what they have banked, goes to that player as a message (`ServerSendUiMessage` with the actor).
- An `await` on the database in an entity system comes back ticks later. The entity may be deleted by then, and anything read before the wait may have changed: check `TerminatingOrDeleted` again, and take what must not be spent meanwhile before the wait, giving it back if the write fails (`CFPhylacterySystem.Deposit`). In integration tests the database is synchronous (`database.synchronous`), so the task is already complete when the call returns.
- `PlayEmoteMessage` is only sent by the emote menu. `EmoteEvent` also fires for typed emotes and for automatic ones such as pain screams.
- Alt+Z runs the first `AlternativeVerb` on the held item. Set a high `Priority` to come first.
- Do not spawn a child of an entity in its `ComponentInit`: the parent is only `Initializing`, and a Debug build asserts. The client hits this on a state for something new, so it only shows when an entity arrives in that condition. Spawn on `AppearanceChangeEvent` or `ComponentStartup`. Tools builds compile the asserts out, so run the test with `-c Debug`.
- An `Entity<T>` handler must take the event by `ref`, whether or not the event is `[ByRefEvent]`. A broadcast handler for a plain class event is by value.
- In test output, `Skipped` with `Test was dirty-disposed` is a failed test. An assert inside `Server.WaitAssertion` runs on the server thread, whose NUnit context belongs to whichever test started that pair. On a reused pair the failure is not recorded on the current test, and the dirty-dispose warning becomes its only result. A short duration proves nothing: hundreds of ticks run in under a second. See `ai-testing.md`.
- A test with no game (plain math) goes in a plain class, not a `GameTest`. Mixed in, it can fail the tests around it with no message.
- `NPCSteeringSystem.Register` with new coordinates cancels the path, so call it once. `new EntityCoordinates(target, Vector2.Zero)` follows a moving target.
- Stock gives up on a path for good after three failures, and `SteeringStatus.NoPath` then stops all steering until the NPC is unregistered. HTN's move operator gets replanned. Code that moves an NPC itself has to retry.
- `FilterObstacleEntities` returns at once when an NPC has no stock path, so `CollisionAvoidance` then treats everything nearby as a blocker, cables and wall lights included. Overlapping one is distance 0 at full weight, which beats normal interest and freezes the mob.
- Lava and chasms are not hard, so stock paths cross them. `IntersectRay` also ignores non-hard fixtures: a ray that must touch them needs `RayCastSystem.CastRayClosest` with `QueryFlags.Sensors`. `LookupFlags.Static` does not find them either. Add `LookupFlags.Sensors`.
- `SharedTransformSystem.ToCoordinates(mapCoordinates)` parents to the map, and pathfinding only works on grids, so the path fails. Pass the grid: `ToCoordinates(grid, mapCoordinates)`. A path to something in line of sight can hide this.
- `IsTileBlocked` with `Impassable` misses tables (`MidImpassable`) and every unanchored body. Stock crates are not `Impassable` either, because `MachineLayer` has no such bit. To know what stops a mob, compare the other body's hard layer with the mob's mask.
- A stock `Window` stands on a separate `Grille`, so one tile can hold two obstacles and smashing the window leaves the grille. Anything that excuses one entity on a tile still trips over the other.
- A grid's `GridAtmosphere` saves air per tile as an index into `uniqueMixes`, and that is what rooms have. `MapAtmosphere` only fills space outside the grid, so a map can have both and its rooms still be vacuum. Mobs show it as Critical after about 35 seconds. `fixgridatmos` only changes the running game: to keep it, save the map or edit the mix.
- Save a map under `/Maps/`, and from `mapping`, not a running round. A map file under `Resources/Prototypes/` fails with `document #1 is not a sequence`, and saving over a `gameMap` file loses that prototype. A forced save from a round is post-init: every entity gets `mapInit: true`, cooler cups and physics nudges are baked in, and `NoSavedPostMapInitTest` fails.
- A wall-mounted item hangs on the wall its rotation points at, north when it has none. With no wall there, it deletes itself a few seconds after map init, with no error.
- A map saved from a running round marks entities `mapInit: true` and the map `paused: true`. Such a map loads still paused, and `NoSavedPostMapInitTest` fails. When nothing in it has run its map init into saved state (container contents, spawned mobs), deleting those two lines makes it a pre-init map again. Its `GridAtmosphere` also keeps whatever air it had, so check `uniqueMixes` for `moles: {}` (vacuum) and give rooms air.
- A GOAP brain's Strike step calls `SetInCombatMode`, which logs an error on a body with no `CombatModeComponent`, such as a clean bot. Monster and companion bases give it.
- An entity's own field beats every parent's, and between parents the first that sets a field wins, whole: a dictionary is not merged unless the field has `AlwaysPushInheritance` (`VisualOrganMarkings` layers and `markingsGroup` limits have it, `Inventory.displacements` does not). Stock `AppearanceHuman` set `femaleDisplacements` on itself, so no parent of a child could replace it: that is a marked edit now.
- A displacement map RSI needs `"load": { "srgb": false }` in its `meta.json`, or every pixel samples ~70 pixels off and draws other sprites over the body.
- A displacement map pixel that is visible must sample inside its own frame: the shader reads the atlas unclamped, so anything outside draws the neighbouring texture.
- The displacement maps the forks ship (Starlight, Impstation, DeltaV) bend stock SS14 clothes. Ours are CP14 art and need maps made for it: run `.agent/port-scripts/displacements.py` for a new body (see "Displacement maps" in `ss14.md`).
- The engine moves a grid's floor to whole pixels of the screen (`GetPixelSnapOffset`), and an overlay using the grid's world matrix is not moved with it. So anything drawn to meet the floor's edge leaves gaps of a pixel while the grid turns or moves. The floors' pictures are also packed side by side with no gap, so a turned tile can show a pixel of another floor along its edge. Overlap the pieces and draw the floor there again, in a `GridOverlay` before the decals, as `CFShipDeckOverlay` does.
- The engine's `OwnedTexture.SetSubImage` throws `Source rectangle out of bounds` for any part of an image that does not start at its top left corner. Put the image together first (`Blit` in `Robust.Client.Utility`) and upload it whole.
- The colour of a `DrawVertexUV2DColor` is an ordinary one: the shader makes it linear. `DrawPrimitives` holds at most 65532 corners in one call.
- `snapCardinals: true` on a sprite whose state has 4 or 8 directions crashes a Debug client the moment it is drawn (`SpriteSystem.CalculateLocalBounds` assert). Stock `BaseSign` sets it, so a directional wall-mount parented on it needs `snapCardinals: false`. Tools builds compile the assert out.
- Air is not worked out while a map is paused, which a map in `mapping` is. A tile that is open sky gets the map's own unchanging air (`immutable: True` in `uniqueMixes`), and every such tile shares one object. Floor laid over it in the editor is saved still holding that air. A wall there then failed the assert in `ShuntTileVolume` and stopped a Debug server at round start, and an open floor tile became air that never changes. `AtmosphereSystem.UpdateTileData` now gives such a tile air of its own (a marked edit). `CFMapAirTest` loads the round map and checks it.
- A grid gets a `GridAtmosphere` of its own as soon as it weighs enough (`AutomaticAtmosSystem`), and stock gives each new floor tile on it vacuum, whatever air the map around it has. The sky ruins were saved like that, with no tile air, and every monster in them suffocated. `UpdateTileAir` now fills new floor with the map's air when the map's `MapAtmosphere` is not space (a marked edit). `CFMapAirTest.ARuinInTheSkyHasAir` loads each ruin onto a sky map.
- `BiomeSystem` loads a biome's chunks only round players whose own map has the `BiomeComponent`, and only on an entity that has both it and `MapGridComponent`. A biome on a grid that is not the map never loads. A biome reserves (`ReserveTiles`) by filling an empty tile with its floor and marking it modified; to keep a tile empty, reserve it and set it empty again. A biome added to a map that already holds grids reserves their whole fixture boxes at map init, so add it before the grids.
- A planet map (one with `Biome`) could not be saved: `BiomeComponent.LoadedDecals` is keyed by `DecalIndex`, a record struct upstream gives no serializer, so `savemap` threw `No type serializer or data definition found for type Content.Shared.Decals.DecalIndex`. `CFDecalIndexSerializer` (`Content.Shared/_CF/Decals/`) writes it as `x,y:id`. Upstream master still has the bug (19 November 2026). Test: `CFDecalIndexSerializerTest`. Its other dictionary, `LoadedEntities`, is keyed by entity, and a deleted key writes as `invalid`, so two deleted biome entities threw `An item with the same key has already been added. Key: invalid`. `CFBiomeSaveSystem` (`Content.Server/_CF/Outdoors/`) answers `BeforeSerializationEvent`, drops them and marks their tiles modified, as the chunk unload does. Test: `CFBiomeSaveTest`.
- `DestructibleSystem` runs an entity's thresholds in the order they are listed and stops at the first one that deletes it. CP14 lists the overkill threshold first (a tree's 200, which drops nothing, before its 75, which drops logs), so one huge hit never drops anything. That is why no tree gave wood and no vein ore until 26 November 2026. `CFObjectBreakSystem.Break` sets the damage to each threshold in turn, lowest first.
- Every grid that is not a map gets `ImplicitRoofComponent` from `ShuttleSystem` as it initialises, unless it already has a `RoofComponent`: the client then keeps ambient light off the whole grid. A floating island or a ruin left like that is dark in daylight. Give it a `RoofComponent` (empty is fine) and remove the implicit one, as `CFAdventureSiteSystem.BuildRuin` does. `CFLightSystem` only reads `RoofComponent`, so for the rules such a grid is lit.
- `SCREEN_UV` in a shader is not the pixel's place on the screen: the vertex shader spreads it across the drawn quad between the corners in `SCREEN_UV_RECT`, through the second texture coordinate. It is right only on a quad that covers the screen exactly as the engine expects. On a small quad it runs over the whole screen, and on a quad over the rotated `WorldBounds` it turns with the camera (the airship cover came out upside down aboard a ship turned a quarter, whose camera is turned). For a screen copy or anything laid out as the screen, read at `FRAGCOORD.xy * SCREEN_PIXEL_SIZE`.
- The z-level viewport (`ScalingViewport.CFZLevels.cs`) draws each other level in a pass of its own, with a `ZEye` on that level's map, and every world overlay is drawn again in each pass. An overlay that mixes the eye's map with something on the player's own level throws there: the engine's placement overlay did, every frame while spawning or placing over an airship, so it is taken out for the other passes. A new world overlay that reads the player's position must check `args.MapId`, or skip a `ZEye`.
- The engine looks for grid-to-grid contacts with `includeMap: false`, so a grid never collides with a map that is itself a grid: a ship flies through its floor and walls. A level a ship can reach must be a map holding a grid (`zlevels.md`).
- A ship that rams a grid breaks tiles on both (`ShuttleSystem.Impact`, on by default), and a grid whose tiles no longer all touch is split into new grids, each an ordinary dynamic shuttle. A castle level's roof, which never touches its floor, drifted off that way while its own grid stayed put. `CFAnchoredGridSystem.Anchor` sets `Invulnerable` on the shuttle and `CanSplit = false` on the grid, and anchors anything that splits off all the same (`PostGridSplitEvent`).
- Stock's dungeon job turns `CanSplit` back on and calls `CheckSplits` as it finishes, whatever it was before, so a cave dug on a grid can split into islands, each a grid of its own. Deleting the grid leaves them behind. `CFAnchoredGridComponent.Pieces` records what split off an anchored grid, and `CFAnchoredGridSystem.DeleteWithPieces` deletes the grid with them: use it to throw away a level grid a site was built on.
- Every grid that is not a map is a `Shuttle` and starts dynamic, so a ship that rams an island shoves it away. `ShuttleSystem.Disable` makes a grid static, and FTL switches it back on when it sets the grid down over open sky. `CFAnchoredGrid` does both.
- A grid's `Gravity` is switched off as the component starts unless a gravity generator stands on that grid or it is `inherent: True` (`GravitySystem.RefreshGravity`). `enabled: True` alone in a saved grid does nothing. The sky map has no gravity, so such a grid leaves everyone on it weightless.
- Nothing can be anchored to an empty tile. A structure mapped over one (a cliff face hung over the sky) loads unanchored, and `Unanchor` makes its body dynamic, so it can be pushed and pulled away. Give it `CFHoldsPlace` to keep it static.
- `ChasmFallingComponent` with no real chasm in `FallingInto` hits a `DebugTools.Assert` when stock deletes the faller. `CFVoidSystem.Fall` pushes stock's deletion an hour out and deletes the body itself.
- Puddles are anchored to their tile. A rule that keeps anchored things also keeps every pool of blood.
- An entity over no tile of its grid is parented to the map by grid traversal, so `xform.GridUid` is null and `ParentUid` is the map. Code that asks `ParentUid == GridUid` to mean "standing on its own" misses everything that has stepped off an island (`CFSharedZLevelsSystem.IsLoose` asks for either).
- A component does not hear the `MoveEvent` of the spawn that created it: the position is set before its subscriptions exist. Anything cached from position has to be computed in `MapInit` as well, or it stays at its default until the entity first moves.
- `MapGridComponent.TryFindGridAt` finds a grid whose chunks cover the point even where the tile there is empty. Check the tile too.
- A mob with no player has no mover friction: thrown or leaping, it slides at a constant speed for as long as a test runs. Give a test a wide floor, or stop it yourself.
- `StationJobsComponent.JobList` is access-restricted, and the component cannot go on a bare entity: its init reads `availableJobs`, which is required. In a test, spawn a test prototype with `StationJobs` and `availableJobs`, and use `ServerStationJobsSystem.TrySetJobSlot` and `TryGetJobSlot`.
- `ItemPlacer` with no `whitelist` counts anything its fixture touches as placed, a player walking into it included, and that creature takes one of its `maxEntities` slots. CF fireplaces once heated a player who brushed one straight to 450 K. Give a placer `whitelist: components: [ Item ]`.
- Stock cools a hot body almost only by conducting into the air: a person's `ThermalRegulator` nets about 50 J a second against a heat capacity of about 210,000 J/K, and the air takes over half an hour from 450 K, longer in clothes. `CFBodyCoolingSystem` brings an overheated body back to normal in seconds when it is not on fire and the air is cooler. Anything that heats by degrees (`SetCookedTemperature`) must never reach a creature.
- An entity that runs a `DoAfter` on itself (a pot that cooks, a cauldron that brews) needs `- type: DoAfter`, or `TryStartDoAfter` logs an error and nothing happens.
- A reagent and an entity may share an id (`CFBlueAmanita` is both the flower and its sap): prototype kinds have their own namespaces. CP14 did the same.
- `CFCharacterFeaturesComponent` is access-restricted. A test gives a feat with `CFCharacterSpawnSystem.ApplyFeat`, never by writing `Applied`.
- `SharedContainerSystem.GetAllContainers` on an entity with no `ContainerManagerComponent` throws. `TryComp` it first when walking into items.
- `GetTileMixture` returns null for a tile under a wall, window, grille or closed door. That is not vacuum.
- A steering safety radius must stay under 0.5 tiles. The middle of a one-tile doorway is 0.5 from each side, so anything larger overrides the way forward and holds the NPC there.
- `Vector2.Normalize(Vector2.Zero)` is NaN. In `CFGOAPSteeringComponent.Interest` or `Danger` (stock's `NPCSteeringComponent` has the same two), the blend keeps a NaN forever and the NPC stands still with no error. Check before normalizing.
- The path graph takes a few seconds to build after a map loads. An NPC test that needs a real path should run ticks first.
- A map with no `MapAtmosphere` kills low-HP mobs in seconds, with full CF HP: a kobold's bar is only 7. Every map mobs stand on needs the block in `meteor-arena.yml`.
- An occasional test failure in `SetUp` with `Value cannot be null. (Parameter 'key')` from `PrototypeManager.Freeze` is an engine race. Rerun the test.
- Prototype kinds go in Shared, even when only the server reads them. The client also reads every prototype file and throws on a kind it does not know. A bare `[Prototype]` names the kind from the class: `CFGOAPProfilePrototype` would be `cFGOAPProfile`, so name it.

## Do not use obsolete APIs

`CS0618` means the API will go away, and code written against it breaks on a later upstream merge. `_CF` code builds with no `CS0618`, `CS0612`, or `RA` warnings. Keep it that way, and fix ported CP14 code as it arrives, because it often uses the old calls.

| Do not use | Use | Notes |
|---|---|---|
| `Spawn(proto, EntityCoordinates)`, `SpawnEntity(proto, EntityCoordinates)` | `SpawnAttachedTo(proto, coords)` | The same behaviour. Use `SpawnAtPosition` to parent to the grid or map under those coordinates instead. |
| `SpawnEntity(proto, MapCoordinates)` | `Spawn(proto, mapCoords)` | |
| `EntityPrototype.TryGetComponent<T>(out comp)`, with or without a factory | `proto.TryComp<T>(out comp, factory)` | In a system use `Factory`. Elsewhere inject `IComponentFactory`. Static helpers take it as a parameter (`CFCoins`). |
| `SharedStackSystem.SetCount(uid, count, comp)` | `SetCount((uid, comp), count)` | Entity overloads replace `EntityUid, Comp?` ones across upstream. |
| `PopupClient`, `PopupPredicted` | `PopupEntity` | Popups predict on their own. `PopupEntity(self, others, uid, recipient)` shows two messages. |
| `xform.LocalRotation = x` | `SharedTransformSystem.SetLocalRotation(uid, x, xform)` | Do not write to `TransformComponent` directly. |
| `sprite.RemoveLayer`, `LayerMapReserveBlank`, `LayerSetSprite`, other `SpriteComponent` methods | `SpriteSystem.RemoveLayer`, `LayerMapReserve`, `LayerSetSprite` | Take `Entity<SpriteComponent?>`. |
| `SharedMapSystem.GetAllTilesEnumerator`, `GetAnchoredEntitiesEnumerator` | `GetAllTiles`, `GetAnchoredEntities` | The same arguments and the same enumerators. |
| `FlammableSystem.Extinguish(uid, comp)` | `TryExtinguish((uid, comp))` | |
| `coords.ToMap(entMan, xformSystem)` | `SharedTransformSystem.ToMapCoordinates(coords)` | |

This covers the test project too: `Tests/_CF` had 700 `SpawnEntity` calls until 6 December 2026. One warning is left on purpose: `BodySystem.TryGetOrgansWithComponent` in `CFGOAPTribeSystem.CanEat`. Stock's own `IngestionSystem` still calls it and offers nothing that asks "could this creature digest this" without a mouth check, a range check and popups. Replace it when stock does.

The same goes for these, which stock code still uses in bulk:

- `Component.Owner`: pass `Entity<T>` or `EntityUid`. Do not name a component field `Owner` either: it hides the base member (`CS0108`, an error). Worse, if the field is later renamed and a use is missed, `comp.Owner` still compiles and silently means the entity the component is on. Name it after what it holds (`Necromancer`, `AuraOwner`).
- `DamageableSystem.GetTotalDamage`, `GetAllDamage`, `GetDamagePerGroup`, `DamageGroupPrototype`, `DamageChangedEvent`: see "Do not sum SS14 damage".
- `StatusEffectsComponent`, the old `StatusEffectsSystem`: use `Content.Shared.StatusEffectNew`.
- `SharedBatterySystem.GetCharge(Entity)`: use the tuple version.
- `PredictedDel`: use `Del`.
- String literals as sounds: use a `SoundSpecifier`.

Stock `Content.*` files have about 860 of these warnings. Leave them: upstream fixes them, and editing them costs merge conflicts. A line you add to a stock file must still use the new API.

## Analyzer warnings

- `RA0049`: a class with `[Dependency]` fields must be `partial`, including `Control` and `UIController` types.
- `RA0003`: a class must be `sealed`, `abstract`, `static`, or `[Virtual]`. A system base class must be `abstract`, with a subclass on each side (`CFSharedWallpaperSystem`, `CFServerWallpaperSystem`, `CFClientWallpaperSystem`). `[Virtual]` is not enough: both the base and the subclass are created, so the base's subscriptions run twice.
- `RA0028`: overrides of `Initialize` and `Shutdown` must call `base`. If that throws `Duplicate Subscriptions`, the base is not `abstract`.
- `RA0022`: `[AutoGenerateComponentPause]` needs an `[AutoPausedField]` on the time it tracks.
- `RA0026`: do not call static `Regex` methods with a pattern. Keep a `static readonly Regex`.

To check, run a full rebuild with a file log, because an incremental build hides warnings from projects it skips:

```powershell
dotnet build -c Tools --no-incremental -nologo -clp:ErrorsOnly "-flp:logfile=build.log;verbosity=normal"
Select-String -Path build.log -Pattern ': warning ' | Where-Object { $_.Line -match '_CF' }
```

## A wall is a component, not a tag

Stock replaced the `Wall` tag with `WallComponent`. CP14 code still asks for the tag, so check for the component when porting. Windows only have the `Window` tag. The linter catches a `ProtoId<TagPrototype>` naming a tag that is gone, but only if the error is not lost among others.

## A LocId field holds a key, never the text

`[DataField] public LocId Name` wants a key that is in an `.ftl`. English written straight into the YAML still shows up in game, because `Loc.GetString` hands back an unknown key as it is, so nothing looks wrong. But the YAML linter reports `No localization message found`, the client logs `Unknown messageId` every time it is read, and nothing can translate it. That was 2,567 errors on feats and backgrounds.

Do not compare the result of a `LocId` in code. `CFPetMath` used to search a feat's name for "Animal Companion", which stops working once the name is a key. Match on the id, or better, on a field made for it.

Fluent treats `{` and `}` as code, and a value starting with `.`, `[` or `*` as syntax, so write those as `{"{"}`. One bad line can lose the rest of the file.

## Ported prototypes must bring what they reference

A ported item that names a `stackType`, a `materialComposition` key, or a `ReagentId` that was not ported crashes the moment it is spawned or previewed (`Unknown StackPrototype prototype: CFAsh`, opening the character sheet). Port the CP14 `stack`, `material` and `reagent` prototypes with the items (CF stacks: `Resources/Prototypes/_CF/Stacks/`, materials: `_CF/Materials/`).

Tags are the same: a `Tag` component naming an undefined tag asserts on spawn (`Unknown tag: CFFireplaceFuel`). Port the CP14 tag into `Resources/Prototypes/_CF/tags.yml`.

CP14's `Clothing` has fields ours does not, such as `breakOnMove`. Its `MeleeWeapon` has `cPAnimationLength` and `cPAnimationOffset`, and its arcs are `CP14WeaponArcThrust` and `CP14WeaponArcSlash`. Drop those and use the stock arcs. The YAML linter reports unknown fields.

This engine differs from CP14's fork in more places. A ported prototype needs these changes:

- `damageContainer` lives on `Injurable`, not `Damageable`.
- `IconSmooth` takes `key` and a `states` list (`!type:CornerSpriteSmoothing` with `mask` and `base`), not `base`, `mode` and `additionalKeys`.
- `Drink` is `Edible` with `edible: Drink`. `Edible.destroyOnEmpty` defaults to true, which is for a can: a mug, bucket, vial or barrel that is drunk from needs `destroyOnEmpty: false`, or the last sip eats the container. `TrashOnSolutionEmpty` marks an empty one as rubbish, which is for cans too.
- Construction has no `stackGroup` step or `crystallPunkAllowed` field. Use a `material` step.
- Tile effects are `!type:Flammable` and `!type:Extinguish`.
- `whitelist` is a mapping with `tags:`, never a bare list.
- A `Box2` must have left below right and bottom below top. CP14 has reversed ones, and Debug builds assert.
- An entity with an empty `components:` key crashes inheritance. Delete the key.
- `Food` is `Edible`. `SliceableFood` is `ToolRefinable` with a `refineResult` list.
- `SatiateHunger` and `SatiateThirst` are `!type:Satiate` with `satiationType`. `ChemVomit` is `Vomit`.
- Reagents metabolize in `Digestion`, not `Food`, `Drink` or `Poison`. `BaseAlcohol` turns into Ethanol there, so put a drink's effects in `Digestion`, not `Alcohol`.
- `SolutionContainerManager` is the obsolete form and leaves an entity with no usable solution, with no error: the compatibility layer removes the manager it just filled. The mug said "Too full to draw!", and the well, the bucket and every barrel held nothing. Use `type: Solution` with `id:` and `solution:` on the entity itself (see `Entities/Objects/base_solution.yml`). `FoodBase` already gives a `food` solution, so a food only lists its reagents. A child's `Solution` merges with its parent's: `maxVol` is inherited when the child leaves it out, and a `reagents` list replaces the parent's, because inheritance only fills in the keys a child lacks. All 80 CF blocks were converted on 20 November 2026, and `CFCookerTest.NoCFPrototypeUsesTheObsoleteSolutionForm` fails if one comes back. `produce.py` converts them, `finish.py` only the well and the bucket: the other port scripts would bring the form back.
- `StorageFill` is gone since the upstream merge of 6 December 2026. Use `EntityTableContainerFill` with `containers:`, `storagebase: !type:AllSelector` and a `children` list; each child keeps its `id`, `amount` and `prob`. One left behind stops every prototype loading with `Unknown name: StorageFill`, which a build does not catch.
- `Injector` has no `injectOnly`, `transferAmounts` or `toggleState`. `Temperature` has no `currentTemperature`. `InternalTemperature` has no `thickness`, `area` or `conductivity`.

- `MagicMirror` needs an `organs` list. Stock barber scissors use `Head`.
- `IconSmooth.key` is required. A missing one drops the entity on the client only.
- `CornerSpriteSmoothing` numbers its states differently from CP14's fork. In any ported corner-smoothed RSI, swap the PNGs for states 1 and 4, and 3 and 6, or it draws as bars with gaps. The YAML can be right and the sprite still wrong. Swap each sheet once: a child entity with its own RSI inherits the smoothing but needs its own swap. To see which sheets are done, compare state 1 with the same file in `crystall-punk-14`. A script that swaps files keeps their timestamps, so git misses a pair of the same size: `touch` them after, and check the count in `git status`. Crystall Edge's sheets (`_CE`) use CP14's numbering too: the copies under `Textures/_CF` were swapped on 13 December 2026, and `CFNewArtTest.SwappedSheetsMatchTheEngineNumbering` lists them. Add a sheet copied from `_CE` there.
- `Crayon` needs `selectedState`. `Injector` needs `activeModeProtoId` and `allowedModes`. `Occluder` takes `polygon`, not `boundingBox`.
- `ToggleableLightVisuals` is `ToggleableVisuals`. `FlammableSystem` sets its data, so burning items need nothing else.
- `Sharp` is gone with no replacement: butchering goes through the kitchen spike. `Tool` with `Slicing` stays.
- CP14 files can start with a BOM. Read them as `utf-8-sig`, or the first prototype is lost with no error.

A `description:` or other plain YAML value with a colon followed by a space in it (`A conflux spell: it costs...`) has to be in quotes. Unquoted, the whole file fails to parse and every prototype in it is lost. If one of them is a parent, the game and the test host die at startup with `KeyNotFoundException: The given key 'CFActStrikeBase' was not present in the dictionary` from `PushKindInheritance`, which names the parent and not the bad line. A Tools build does not catch it: only loading prototypes does.

A prototype that fails to read is logged once and dropped: `Reading ...EntityPrototype(id) threw the following exception`. The first symptom is often an unrelated "invalid id" error from something that refers to it. Neither the linter nor `SpawnAndDirtyAllEntities` reports it: `CFScissors` sat broken behind a clean lint until a recipe asked for it. To check, run any test with `--logger "console;verbosity=detailed"` and grep for `threw the following`.

The linter also skips abstract entities, so a bad field there only shows up in the spawn test.

To catch this, spawn the entity in a focused test for that system. `EntityTest.SpawnAndDirtyAllEntities` spawns every prototype on server and client, but it takes far too long: do not run it, and do not filter on `EntityTest`, which includes it.

## Networked dictionaries keyed by entity must drop deleted keys

An `[AutoNetworkedField]` `Dictionary<EntityUid, T>` is sent through `GetNetEntityDictionary`, and every deleted entity becomes `NetEntity` 0 there. Two deleted keys collide, `An item with the same key has already been added. Key: 0` is thrown, and every game state for each player who can see the owner fails from then on. Remove a key when its entity terminates: `CFStealthSystem.OnTerminating` does it for `CFStealthComponent.Detection`. Lists and sets do not throw, but still send invalid entities.

## Connecting a local development client

On Robust 299.1.0, a fast server listening on both loopback families can answer both attempts before the losing peer is cancelled. `NetManager.HandleStatusChanged` can then complete the same connection task twice. CarpFinder's menu and standalone launch path use `CFLocalConnection` to select `127.0.0.1` for the literal host `localhost`. Supply `[::1]` explicitly for an IPv6-only server. Other hostnames keep the engine's resolution behaviour. See `CFLocalConnectionTest`.

## Game states have a size limit

Since engine v299 (upstream #7306) every game state is sent unreliably. Lidgren's unreliable window is 128 packets of `net.mtu`, 700 bytes by default, so one state is at most about 87 KB after zstd compression, and that is shared with states still on their way. A larger state is dropped whole, and the server prints `Failed to send message ... MsgState ... via Lidgren: Dropped`. The engine is frozen (never edit `RobustToolbox`), so content has to stay under it.

The engine now in the repo (v299.3.0) has a window of 400 packets (`NetConstants.UnreliableWindowSize`), so its limit is higher than the numbers here. Keep the budgets as they are.

What makes it a trap and not a hiccup: after 60 ticks with no ack the server sends one state reliably and counts it as acked, but that ack never marks the entities in it as received (`PvsSystem.ProcessQueuedAck` returns early while `Overflow` is set). An entity whose first full state does not fit is therefore sent whole again in every state after, each one is dropped, and that client never recovers. Nothing unreliable ever gets through to it again.

What is sent whole, and cannot be split by the engine:

- A grid, the first time a client sees it: `MapGrid` is every chunk (about 4 bytes a tile before compression), `Fixtures` every fixture, and `GasTileOverlay` and `Roof` whatever they hold. After that `MapGrid` sends only the chunks that changed, but `Fixtures` and `Roof` are sent whole again on every change.
- PVS budgets (`net.pvs_budget`, `net.pvs_enter_budget`) count entities, not bytes. A grid is one entity.

Rules that follow:

- Keep a grid small: under 20 KB compressed, and what can come into view at once under 60 KB. `CFPlanetStateSizeTest` measures a planet and a voyage world this way, and `CFStateSize` (`Tests/_CF/Planet/`) measures any entity: use it for a new kind of generated grid.
- A grid that cannot be small (a planet's ground, which is a map and so one grid) is sent to every player in the game while it is still empty, as every home map is. From then on a client that was there only ever gets chunks. But a player who joins later gets all of it at once, and on a slow line that is enough to start the drops and never recover (19 December 2026: 30 KB of ground under the castle at round start, 177 KB after exploring, and a player who could not join). So a force-sent grid must stay small all round: the castle's ground is laid only round players below the castle, and goes once nobody is near unless players changed it. `CFSkyCastleStateSizeTest` measures what a joining player is sent.
- Every map and every grid is sent to every client, in the lobby too, wherever they are and past every budget: the engine's `PvsOverrideSystem` calls `AddForceSend` as each is created. What stands on a grid still goes by range. `CFWorldSendingSystem` (`Content.Server/_CF/WorldSending/`) takes an adventure's maps, grids and z-network out of that, and stock's dungeon room maps, and sends a world only to the players on it, a piece a tick. Anything else that builds maps few players go to calls `Hide` in the tick it makes them, or everyone is sent them. The castle's stack, the planet below it and the airships go to every player in the game, from the tick they have a body or a ghost, and not to the lobby (`SendHome`, `CFLobbySendingTest`). Never call `PvsOverrideSystem.AddForceSend(uid)` or `AddGlobalOverride` with something on a map: its map and grid go to everyone with it. The system takes stock's weather, FTL marks and explosions out of that and sends them with their map. A z-network is announced with `ShareNetwork`, and a creature a player is shown from afar with `Show`, as the GM panel does. Before that, on 26 December 2026, the castle round was 94 KB raw (8 KB compressed), and three voyage worlds on top made it 3.4 MB (211 KB). Until the client acknowledges its first state the server sends all of it again every tick, up to `net.force_ack_threshold` (60). Unpacking 60 copies took half a second on a fast computer.
- Integration tests turn `net.pvs` off, and the client is then sent every entity. A test that times or counts what a client gets sets `CVars.NetPVS` to true first.
- `procgen.preload` is off in `server_config.toml`: it loads all of stock's dungeon rooms as a round starts, 11 maps and 8,650 entities that every client is sent (210 KB raw).
- Anything random on a tile is paid for on every tile. Stock's biome code writes its variant into `Tile.Flags` (`new Tile(id, variant)` is positional) and leaves the real variant 0: that noise was two thirds of the ground's size. `CFPlanetBelowSystem.TryGround` lays the kind alone.
- A tree's crown as its own little island is three fixtures. Hundreds on one grid were most of that grid.
- `RoofComponent` has no delta: every roofed chunk of a grid is sent again whenever one tile's roof changes. On a grid that keeps growing, and most of all one that is force-sent, keep the roof sparse. `CFZLevelsRoofSystem` roofs every tile under a floor on a level above; a floor that should not (a tree's crown) is listed in `CFZLevelLightThroughComponent` on its grid. Anything with `IsRoofComponent` standing on a tile is a roof over it already (`SharedRoofSystem.IsRooved` and the client's roof drawing both count it), and every wall has it, so the system keeps no cast roof under one: it takes the bit off as a wall is set there and lays it when the wall is dug out under a floor above (`OnRoofAnchorChanged`). To ask whether a tile is roofed, call `IsRooved`, never read `RoofComponent.Data`.
- Every level a player has in view is sent, not only drawn: `MaxZLevelsBelowRendering` and `MaxZLevelsAboveRendering` are a network setting as much as a drawing one.

`net.mtu` is 1000 in both config presets since 19 December 2026 (the user's choice), which gives about 125 KB. It is read once as the server starts. Do not go much past 1200: a packet larger than a player's route allows is fragmented or lost by the network instead. `net.mtu_expand`, which lets Lidgren find the path's real MTU, is not set. The budgets below stay as they were, so the extra room is margin and not something to fill. A player on a slow or lossy line has more states in flight, so less of the window is free for a large one: on 19 December 2026 one such player still could not get into the Sky Castle at 1000, while the host joined fine. Their first state was never measured.

## VV cannot add to a list

The VV menu edits strings, numbers, booleans and enums, but it has no way to add an item to a `List` or `HashSet`. A field a DM must extend live has to be plain text, such as comma-separated names. Prototype data is copied per entity on spawn, so editing one entity never changes another.

`EntityQueryEnumerator` skips paused entities, and a map just loaded is paused. Use `AllEntityQueryEnumerator` in tests that read one.

## Limb sprites need their own state

Stock limb organs set `VisualOrgan.data.state` to `l_arm` and so on. A body whose RSI has only sexed states (`l_arm_m`, `l_arm_f`), or one full-body state, logs `State 'l_arm' not found` even with `sexStateOverrides`. Give each limb organ its own `data` with `sprite` and `state`. See `sprites-ce.yml`.

## Fixtures added in code

An entity spawned with an empty `Fixtures` component has `CanCollide` turned off. Creating fixtures later with `FixtureSystem.TryCreateFixture` does not turn it back on, so sensors never report contacts. After adding fixtures, call `SharedPhysicsSystem.SetCanCollide(uid, true)` (see `CFHazardSystem`).

Bodies that stand still go to sleep and make no new contacts. Integration tests that spawn a creature beside a sensor must `WakeBody` it.

## The engine's range lookup and rays

Both are fine now and then. In code that runs each tick, for each target or for each tile, use `CFSpatialQuerySystem` and `CFSightLineSystem`.

- `GetEntitiesInRange<T>` has two ways of working and picks by how many `T` are on the whole server. With fewer than the search box has square tiles it goes through every one of them on every map, and a creature's centre has to be in the box. With more it reads the physics trees, and any fixture touching the circle counts, the 1.25 tile flanking sensor included. So the same call can answer differently in a test with 2 creatures and on a real server. Tumble Through spent an action on enemies 2 tiles away because of it. Check the distance yourself whenever it matters.
- The untyped `GetEntitiesInRange` returns every wall, item and thing inside a container as well, in a new set: 30 to 70 KB for one spell's area.
- `IntersectRay` and `IntersectRayWithPredicate` cast a ray with no end through the whole grid, then drop the hits past `maxLength`. They compare with each fixture's box, not its shape, and allocate about 600 bytes a ray.

## Do not name a folder Debug

`.gitignore` has `[Dd]ebug/`, which matches at any depth, so a folder called `Debug` or `debug` is never committed and git says nothing. The files stay on that machine and the build breaks on the next one. That lost the first GOAP decision log. `Release/`, `bin/` and `Artifacts/` are worth the same care. Put held artifacts under `MagicItems/Held/`. When in doubt, run `git check-ignore -v <path>`.

## Build

- Never build `Content.Shared` alone. Build `Content.Server` and/or `Content.Client`.
- `MSB3027` means the client or server is locking DLLs. Close them, then rebuild.
- Release turns warnings into errors (`MSBuild/Content.props`), apart from the obsolete-API ones. Tools and Debug do not, so code that builds in Tools can still fail in Release. Watch for these: `CS0108` (a member named like a base one: `Owner`, `Name`, `Rows`, `Prototype`, a test's `Spawn`), `CS8632` (`string?` in the test project, which has nullable off), `RA0033` (a string literal passed to `ProtoMan.Index`: pass `new ProtoId<T>("Id")` or a static `ProtoId` field) and NUnit analyzer rules. Run `dotnet build -c Release -clp:ErrorsOnly` before calling a change done.

## Leave these alone

- `NU1903` on ImageSharp and `CS1668` for a missing `C:\sqlite\lib` path are environment / package warnings, not CF code.
- Warnings whose source file is under `RobustToolbox/` stay upstream.
