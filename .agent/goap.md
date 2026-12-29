# GOAP

The AI every CF monster thinks with. Each monster base has `CFGOAPBrain` as a parent, and `CFMonsterTest` fails on a monster without one. Stock SS14 mobs keep stock HTN. Companions think with it too, through `CFCompanionBase`: see Companions below.

This is our own design, under the repo's MIT licence. **Do not copy from `crystall-edge`.** Its `_CE` code is all rights reserved, and using it needs TheShuEd's written consent. A port of its GOAP was thrown away before it was ever committed, for that reason.

A group that lives as a tribe, and the language model that advises it, are in `society.md`.

The [optional camp module](../Modules/_CF/RimFortressGOAP/README.md) extends the planner for `KoboldTribe` and `CommonerCamp`. Keep RimFortress adaptations and their Commons Clause notices inside that module. The base planner, sensors and steps retain their own licences. Verify the base build with `-p:EnableRimFortressGOAP=false`.

To test it, read `ai-testing.md`. For where mappers put hints, read `investigation-nodes.md`. For what the weights mean and how mobs will choose spells, read `goap-weights.md`. Open items are under Step 5 in `roadmap.md`, and the history is under Phase 6 in `roadmapold.md`.

## Layout

```
Content.Shared/_CF/GOAP/
  CFGOAPPrototypes.cs   Facts, steps, and the cfGoapGoal, cfGoapAction, cfGoapProfile prototypes
  CFGOAPTacticsPrototype.cs   The goapTactics weights
  CFGOAPEncounterPrototype.cs, CFDangerousTileComponent.cs
Content.Server/_CF/GOAP/
  CFGOAPSystem.*        Decides: think, choose a goal, run the plan. Reflexes and node choice are partials
  CFGOAPPlanner         Backward A* over the facts. Plain code, so it tests without a game
  CFGOAPComponent       The brain
  CFGOAPDriverSystem    Wakes, sleeps and ticks every brain. A creature with a brain has no stock HTN
  Sensors/              Say what is true, one system per subject
  Steps/                Do the work, one system per CFGOAPStep
  Tactics/              Puts numbers on a fight: target scores, and what an action is worth
  Steering/             Its own context steering loop: behaviours, feelers, the safety circle, flow fields, doors and glass
  Combat/               Swings and shoots for the Close, Strike and Shoot steps
  Sleep/                Switches a brain off while no player is near
  DecisionLog/          DEBUG, to be removed: the decision log
  Encounters/           The spawner and groups
  Influence/            Scent, noise and light maps
  Nodes/                Investigation nodes
  Society/              Tribes: needs, farming, stores, talk, strangers, and the language model. See society.md
Resources/Prototypes/_CF/GOAP/
  goap.yml  tactics.yml  encounters.yml  society.yml
```

## Light and detection

Check `CFGOAPInfluenceMapSystem.CanLocate(observer, target)` alongside range and the physical sight line. An undetected target stays lost until found. In darkness a hunter without darkvision needs a sense that reaches the target. An imprecise sense can locate a hidden enemy, but attacks still need the flat check. When a lamp goes out the brain can search the last known position. A quest's siege order still sends its raiders to the ward.

The `Light` layer reads `CFLightSystem` on demand at the center of the grid tile. Bright light scores 1, dim light 0.5 and darkness 0. A profile that weights `Shadow` considers a dim or dark investigation node shaded. Mapper tags still apply. The light layer leaves no trail to decay.

## One think

`CFGOAPDriverSystem` calls `Tick` on every awake brain each tick, and `Tick` calls `Think` twice a second, or once a second while the goal has `calm: true` (`Idle` and `GoHome`). Being hurt, or an order from an encounter's leader, makes it think at once.

A tick only has so many thinks to give: `CFGOAPDriverSystem.ThinksThisTick`, enough for every awake brain to think within `MaxThinkDelay` (0.3 seconds), which is one a tick for up to 9 brains and 4 for 30. A group alerted or hurt together would otherwise think on one tick, and on the same tick twice a second from then on. Brains told to think at once (`NextThink` zero) go first, then whoever thought longest ago (`LastThink`), and the rest wait a tick. Each think is timed from the last, so they stay apart. A brain alone never waits. Steps still run every tick for every brain. To make a brain think now, set `NextThink` to zero; in a test, call `Think`.

1. `Think` raises `CFGOAPSenseEvent`. Every sensor system handles it and adds facts. `CFGOAPSightSensorSystem` goes first, because it decides who the creature is after and the others read that.
2. Reflexes can force a goal.
3. `ChooseGoal` takes the highest priority goal the planner can reach.
4. If the goal or a fact changed, the plan changes. A plan that starts with the step already running keeps it running, so a fact flipping does not restart a walk.

Then `RunStep` looks the current action's `step` up in a table of step systems and runs it. Walking is a step like any other: `Close`, `GoToLkp` and `PickUp` walk the creature themselves, through `CFGOAPSteeringSystem.Navigate`. A step that finishes hands straight over to the next in the same tick (up to 3), so `Close` into `Strike` has no standstill between them.

## Moving smoothly

Built on 13 November 2026 to stop twitching. Tests: `CFGOAPMovementTest`, `CFGOAPSteeringMathTest`.

- **Aiming between directions.** Stock steering picks the best of 12 directions, so a creature heading 15 degrees off one zigzags between two. `CFGOAPSteeringSystem.Drive` calls `CFGOAPSteeringMath.Aim`, which fits a curve through the best slot and its neighbours and aims at its peak.
- **Arrive slows and stops.** `Arrive` slows over the profile's `arriveRadius` (default 1.5 tiles), never below 30% speed, and stops within 0.1 tiles of `Standoff` short of the goal. It aims a moving creature's position up to 0.4 seconds ahead, and adds the goal's speed away from it, so it keeps up with someone walking off. Once stopped (`Settled`) it stays until the goal is `Resume` further off, so a small shuffle does not set it walking. Settled, it clears the interest map, because the map only eases old interest toward zero and any interest at all is a step at full input: that was a creature walking on past where it stopped. Habits (wall following, separation) are skipped while settled.
- **Closing on a creature.** `Chase` is `Arrive` with a standoff of 0.85 tiles (bodies touch at 0.7, a Strike reaches 1.25) and a resume of 0.25. The target's own felt interest is skipped, or the feelers would drive it into their body. `Close` ends the moment `CFGOAPSightSensorSystem.InReach` says so, not at the next think.
- **Swinging on the move.** When a Strike is next in the plan, `Close` puts `CFGOAPMelee` on at the start, so the melee loop (`CFGOAPCombatSystem`) swings the moment the target is in weapon range. `Strike` uses `Engage`: the same arrive, ignoring other enemies, so it stands while the target stands and walks with them when they move.
- **Idle walks.** `Wander` picks a spot 1.5 tiles up to `wanderDistance` (4) away that it can stand on and walk straight to, inside its home range, walks there slowing down, and rests `wanderRestMin` to `wanderRestMax` seconds (1.5 to 4). Past 60% of its home range it only picks spots back toward home, so it never needs sending home. A walk that takes too long is given up and it rests where it is. `Cowardly` rests 0.5 to 1.5 seconds and walks 3 tiles at most.
- **The safety circle measures to bodies.** It used to measure other creatures to their whole bounds, which the 2.5 tile flanking sensor sets, so a creature was pushed off anything within about 1.67 tiles of another combatant and stepped back and forth there. It now uses `GetHardAABB`.
- `MoveTo` to a spot near the one it is already walking to only moves the spot, so `Flank` re-aiming every half second does not restart the walk.

## Running a brain

`CFGOAPDriverSystem` runs every brain, since 26 November 2026. Before that a brain was the one operator of a stock HTN plan, and waking meant waiting for HTN to plan again.

- A creature with `CFGOAP` has no `HTN`: the driver removes whatever its body brought as the brain initialises. So a stock mob given a brain, as an encounter does, thinks with the brain alone, `CFGOAPBrain` sets no root task, and a monster on a stock body no longer repeats `HTN` to beat the first parent.
- Awake is `CFGOAPComponent.Awake`, which only `Wake` and `Sleep` set; `IsAwake` reads it. `ActiveNPCComponent` is stock HTN's, and a brain never has it. `Wake` refuses a body with a player or a mind in it, or one that is down; a player attaching sleeps the brain and leaving wakes it, as going down and getting up do.
- `Restart` after changing a brain's lists or profile, as `Enlist` does. `Pause` and `Resume` for a companion that stock steering walks: it stays awake, so steering runs, but does not think.
- `npc.enabled` still stops every brain, so a test that turns NPCs off keeps the world still. `NPCSystem.IsNpc` counts a brain as an NPC (a marked edit), so combat mode gives it no mouse rotator.
- Stock HTN stays for stock mobs and the training dummy. A test that wants a CF body on it calls `CFStockAi.MakeStock`, which puts an `HTN` back and wakes it.
- Steering and combat are ours too, since the same day: see the next section. What GOAP still takes from stock NPC code is `NpcFactionMember` on the bodies, which stock HTN mobs read to pick their targets, and the stock melee system to swing a weapon when a Command order drives a stock mob (that mob keeps its HTN asleep and its own steering off).

## The steering loop

`CFGOAPSteeringSystem.Update` steers every creature with `CFGOAPSteeringComponent` whose `Moving` is set, which `Steer` sets and `Stop` clears. Until 26 November 2026 the system wrote into stock steering's maps during its `NPCSteeringEvent` and stock chose the direction; now `Drive` does the whole tick, in the same order, so nothing moved differently:

1. Each behaviour `Add`s interest in the 12 directions (`CFGOAPSteeringMath.Directions`), in the mover's frame. A settled Arrive clears the interest first.
2. `Feel` adds the feelers' danger and the safety circle's override, as before, and `ApplySpeed` the speed share.
3. `Separation` adds a little danger toward allies moving the same way within 0.6 tiles, which is stock's Separation on CF factions.
4. `Blend` eases the maps: interest a third of the way toward nothing each tick at 30 a second, danger a third of the way toward this tick's. A wish written every tick holds at about two thirds. This is stock's blend, and it is what keeps a creature from twitching.
5. The best direction after danger is taken from interest, aimed between slots by `Aim`, becomes `InputMoverComponent.CurTickSprintMovement`, as a held key would, before physics runs (`UpdatesBefore SharedPhysicsSystem`).

`Stop`, the component going away, and `npc.enabled` turning off all zero that input, or the body would slide on with its last one. A `Hold` behaviour wants nothing, so the input is zero.

`CFGOAPCombatSystem` swings and shoots. `CFGOAPMeleeComponent` on a creature, with a `Target`, swings its weapon or its own attack each tick the target is within the weapon's range and a clear line, and `CFGOAPRangedComponent` shoots the gun in hand once the target has been in a clear line for 0.2 seconds, facing it first and aiming ahead of its movement. Both put the creature in combat mode while they are on it and take it out after, as stock NPC combat did. Stock's melee loop also walked the creature after its target; here only the steps say where a creature stands.

## Sleeping

`CFGOAPSleepSystem` puts a brain to sleep while no living player is within `WakeFeet` (default 60) and wakes it when one comes in. Sleeping is `CFGOAPDriverSystem.Sleep`: it ends the step, drops the plan and clears `Awake`, so sensors and steering stop too. The brain keeps `Target`, `Lkp` and `Home`, so it carries on from there when woken. Waking is `Wake`, and the brain thinks on its next tick.

- A brain with `NeverSleeps` stays awake whatever the players do. A tribe sets it on its members.
- It only sleeps once no player has been near for `SleepDelay` (default 10 seconds), so walking along the edge of the range does not flip it. A new creature waits out the delay too.
- It stays awake while it can see an enemy, is on fire, or is under a Command order, and sleeps once that ends. Freezing mid-fight would look wrong.
- When an enemy deals CF damage, `CFGOAPPainSensorSystem` calls `CFGOAPSleepSystem.WakeOnHit`. An arrow from beyond 60 feet can alert the whole encounter. Only the creature that took the hit tries to wake from ordinary physical sleep. Stock `SleepingSystem.TryWaking` still respects forced sleep.
- Pausing a brain leaves its body standing. Stock `SSDIndicator` on a playable species can independently put the body to sleep, stun it and knock it down after `ic.ssd_sleep_time`, even while its brain runs. On NPC prototypes using these bodies set `isSSD: false`. A real player disconnect still sets the flag through stock `PlayerDetachedEvent`.
- Only a living body with a player in it counts, as for the encounter spawner, so ghosts and aghosts wake nothing. A body with a player or a mind in it, or one that is down, is left to the driver.
- `cf.goap_sleep` controls distance checks. Integration tests generally disable it because their heroes have no players. `CFGOAPSleepTest` enables it and tests both proximity and combat. `DungeonGuardsCanFightAfterTheDisconnectTimeout` shortens the SSD timer, checks the monster's body and brain separately, then deals real CF damage and waits for retaliation.
- `WakeFeet` and `SleepDelay` are `CFGOAP` fields, so a boss can wake from further away.

## How to add to it

| To add | Do this |
|---|---|
| A fact | A value in `CFGOAPFact` on one of the free bits listed at the end of the enum, and a sensor that sets it. There are 64 bits in all: a fact that only a goal wants is not a fact, it is a purpose (next row) |
| What a goal is for, when no sensor can tell it is done | A value in `CFGOAPPurpose`, `purpose:` on the goal and on each action that serves it. Planning gives those actions the one `Done` bit while that goal is planned, so a purpose costs no bit. `TargetHurt`, `Safe`, `Idled`, `FoodStored` and the rest are purposes |
| A sensor | A handler for `CFGOAPSenseEvent` in the system for that subject, or a new system in `Sensors/`. Use `after: [typeof(CFGOAPSightSensorSystem)]` if it reads the target |
| A goal | A `cfGoapGoal` in `goap.yml`, then add it to the default list on `CFGOAPComponent` or to an `encounter` |
| An action | A `cfGoapAction` in `goap.yml`, using a step that already exists if it can. Add it the same way |
| A step | A value in `CFGOAPStep` and a `CFGOAPStepSystem` in `Steps/`. It adds itself to the table. `EveryKindOfStepHasASystem` fails if one is missing |
| A personality | A `cfGoapProfile` in `goap.yml`. It only changes numbers |
| A way of fighting | A `goapTactics` in `tactics.yml`, with `parent: Default` and only what differs |
| A leader who fights unlike its group | Give it `keepOwnLists: true` and its own `CFGOAP` lists. `Enlist` puts an encounter's tactics, goals and actions on every other brain. Profile and tactics are only replaced when the encounter names them |
| An action worth weighing | A `CFGOAPValue`, a case in `CFGOAPTacticsSystem.Value`, and `valuedBy` on the action. Measure it against a clean Strike, which is 1 |

## The fact bits

`CFGOAPFact` is one `ulong`, so 64 facts at most. On 18 December 2026 every bit was taken, and an audit (each fact's setters, readers and YAML uses) freed 18 without widening it:

- 16 facts were never sensed: a goal wanted each, and actions gave it, each alone, and no action needed one. They became `CFGOAPPurpose` values and one `Done` bit (above). `CFGOAPPlanner.Plan` takes the goal's purpose, and an option gives `Done` only for its own purpose, so two goals never share an action by accident (`CFGOAPPlannerTest.AnActionOnlyServesItsOwnPurpose`).
- `Prone` and `Frightened` were sensed and read by nothing. `SoilPoor` was neither, after ash fertilizer went.

The free bits are listed in a comment at the end of the enum. Before widening the mask, run the same audit again: `.agent` has no script for it, but counting `CFGOAPFact.X` in `Content.Server/_CF` and each fact in the `goap`, `encounters` and `society` YAML lists is enough.

## The pack

Any brain wearing a storage on its back (`back` slot: a kobold's pack, a pet's saddlebags) can use it. `CFGOAPPackSystem` (`TryGetPack`, `TryFindStowed`, `CanStow`, `TryStow`, `TryFreeHand`, `TryRetrieve`, `IsSpare`) is the one place that says what a pack is; the tribe's `TryGetPack` calls it.

- **Facts.** `HealingStowed` and `WeaponStowed` (a `CFItemUse` of that kind in the pack), `HoldsSpare` (out of a fight and not in a tribe, it holds a coin, treasure, an alchemical item, or a healing item while not hurt, and the pack has room). The item sensor sets them, after sight and the body.
- **Actions.** `RetrieveHealing` and `RetrieveWeapon` (step `Retrieve`, 1 action, cost 1: cheaper than `PickUpWeapon` and `PickUpHealing` at 2, so a stowed one comes first) and `StowSpare` (step `Stow`, 1 action) for the calm `StowSpare` goal, priority 1.65. They are in the default lists and in the kobold trapper's, the hobgoblin soldier's and the goblin ambush leader's.
- **Hands.** Retrieving frees a hand first: a spare thing goes in the pack, then anything that is not a weapon or shield, then a weapon not in the active hand; with no room, what is not a weapon or shield is dropped. `PickUp` stows the same way before picking up, and never drops.
- **No loops.** A weapon or shield is never spare, and a healing item is not spare while hurt, so nothing stows what `ArmSelf` or `Heal` just took out. A retrieve is only planned where an action needs the item in hand.
- Left out: a weapon held in the off hand beside another is not spare, so nothing stows it, and nothing puts a spare weapon in a pack. A creature with no pack plans none of this.

## Sieges

A brain with `CFGOAPSiegeComponent` was sent against one thing, as the waves a quest's ward draws are (`CFQuestBoardSystem.Charges.cs`). `CFGOAPSightSensorSystem` scores that thing above anything else it sees. When it cannot see it, or sees only someone further than 2.5 tiles off, it sets its target and last known position on the thing (`Besiege`) and walks there as an encounter's order sends it. Only creatures are ever targets, so a thing to besiege is built as one: `MobState`, `CFCombatant`, a static body. Whoever sends it sets `NeverSleeps`, or a wave sent from out of earshot dozes off on the way. Removing the component lets it choose for itself again.

## Rules

- It never cheats. Sensors use sight, the influence maps, the last known position, and nodes. Hiders are found by Seek, never known.
- An undetected creature is not seen. Pain gives the attacker's position, not sight of them.
- A step system serves every creature, so what one creature is doing goes on its components.
- Costs go below 1, so the planner's heuristic is scaled by the cheapest option. Leave that in, or a plain Strike can beat a cheaper flank.
- `AtLkp` stays true once reached, until a new sighting. Otherwise walking to a node flips it and sends the creature back, and it never gets there.
- A sensor runs for every brain on every think, so it must stay cheap. `Cornered` is a time the `Flee` step leaves behind, not a search.

## Tactics

A creature has a personality and tactics, and the two combine. The personality (`cfGoapProfile`) says when it runs and how it moves. Tactics (`goapTactics`) say who it goes for and what an action is worth, so `Cowardly` and `Tactician` are not the same thing as `Cowardly` and `Beast`.

**Who it goes for.** `CFGOAPSightSensorSystem` takes the seen enemy with the highest score from `CFGOAPTacticsSystem.ScoreTarget`. A group still agrees on one target after that.

**What an action is worth.** An action with `valuedBy` has its plan cost divided by what `CFGOAPTacticsSystem.Value` says it is worth, measured against a clean Strike, which is 1. Zero leaves it out of the plan. Everything is read from `CFStrikeSystem.TryPreviewMelee` and the `TryGet...Check` methods on `CFConditionSystem`, which use the numbers the real roll uses, so a rule change reaches the AI on its own. `CFGOAPOdds` runs them through the real degree-of-success rules.

**Multiple Attack Penalty does most of the work.** A swing costs an action, and only a full pool clears the penalty, so a creature that never stops swinging stays at -10 for the whole fight. With a +8 attack against AC 18, the third swing is worth 1/6 of the first, which is under the usual `discipline` of 0.25. So it Strikes twice, then does something else: Demoralize or Feint if they are worth it, or `HoldBack` while the pool refills. It replans as the penalty changes (`CFGOAPComponent.MapStage`, compared in Think).

An agile weapon or an easy target keeps the third swing worthwhile, with no special case. Tactics with `discipline: 0` swing regardless, as beasts do.

**Insight is the one place the AI reads a hidden number.** At 1 it uses the target's real AC and DCs, which stands for sizing up armor and stance. At 0 it assumes an even fight. This does not break the never-cheat rule, which is about knowing where someone is, but keep it to judging a fight it can already see.

## Decision log (DEBUG, to be removed)

Every brain gets a `CFGOAPDecisionLogComponent`: the last 64 directives, goal changes, plans, steps, the parts of each turn, facts by name, targets, nodes, reflexes, being cornered or hurt, obstacles, routes and giving up. It is for debugging only and will be removed, but it is tracked so it reaches GitHub. In a real game, open `CFGOAPDecisionLog` on a creature in VV and read `Entries`. In tests, `CFGOAPLoggedTest` prints it after each test, and the runner shows that for tests that fail.

The folder must not be called `Debug`: `.gitignore` drops any folder with that name, which lost the first copy of this log.

`CFGOAPDecisionLogSystem` watches brains from outside once a tick, so the AI code has no logging in it. Two changes in one tick show as their result, and a one-action step can finish before it is seen. `ActionsLeft` is left out, because it flips with every swing.

To remove it:

1. Delete `Content.Server/_CF/GOAP/DecisionLog/` and `Content.IntegrationTests/Tests/_CF/GOAP/DecisionLog/`.
2. In `CFGOAPTest`, `CFGOAPEncounterTest`, `CFGOAPObstacleTest` and `CFGOAPMazeTest`, change `CFGOAPLoggedTest` back to `GameTest` and drop its `using`. Delete `TheDecisionLogKeepsWhatItChose`. Do the same in `CFGoblinLeaderTest`, and delete its `AllFiveLayersShowInTheLog`.
3. Delete this section and its line in the layout above, and put the first step of "When a live scenario fails" in `ai-testing.md` back.

## Getting past things

`CFGOAPSteeringSystem.Classify` says what anything on a tile means to this creature, and `TileCost` turns that into a flow field. Both look at every hard body on the tile, anchored or not, because `IsTileBlocked` with `Impassable` misses tables and crates.

| It is | Means | In a field |
|---|---|---|
| Does not stop its body: a rug, a chair, an item | `None` | Open floor |
| A door it can open | `Door` | Slow |
| Climbable, and it can climb: a table, a crate, a broken frame | `Climb` | Slow. It goes round if that is shorter |
| Destructible, and its plain hit beats the Hardness | `Smash` | Slower, and a locked door more so |
| Anything else: a wall, or a grille it cannot hurt | `Solid` | Blocked, so it goes round |

Only `Navigate` deals with these, so a step that moves any other way cannot get through a door.

**Doors.** When an arrow leads into a closed door it walks up and opens it. Once the door is open it walks through to the tile the door's arrow points at (`PassingThrough`, `PassTile`), with the door as `Through` so the feelers and safety circle leave the frame alone. On that tile it lets go of the door and sets `Rebuild` on its field, so the navigator builds the arrows again from the far side. If the goal is in a straight line once the door is open, it heads straight there instead. A door that shuts before it is through gets opened again. After 4 seconds it carries on from wherever it is. Tests: `ItWalksThroughADoorThenBuildsANewField` in `CFGOAPMazeTest`, 20 of 20 in a sweep. `FollowScent` is one. A mob working on something is left alone by the safety circle, except by lava and other mobs, or the next table along would throw it off the one it is climbing.

## Bridges and corridors

Fixed on 26 November 2026, after a creature on a one-tile bridge between lava shook in place and never crossed. Tests: `ItCrossesAOneTileBridgeWithoutRattling`, `ItWalksAOneTileCorridorWithoutRattling`, `AStraightLineNeedsFloorUnderIt` (`CFGOAPSteeringTest`) and `ItChangesFromArrowsToAStraightLineOnce` (`CFGOAPMazeTest`). What was learned, each from a per-tick trace:

- **Steering only sends a direction, at full input.** So anything written above the 1 a goal has is a whole step that way, however small it was meant to be. The safety circle used to assign interest and danger at force 4 and wipe the goal. It now adds, and a shallow touch is a bias: danger toward the thing (`PanicSoft`, 1.2) and a wish away that starts at `PanicBias` (0.4), under the goal, and grows with the square of the depth up to `PanicForce`. The creature keeps walking and tilts about 15 degrees. A first attempt with the wish just above the goal sent it sideways at full speed and into the lava.
- **Depth is only what is inside the plain circle.** What the speed lead adds starts the bias sooner and never raises the force.
- **The speed lead looks at where the body will be**, not at a wider circle: `CFGOAPSteeringMath.HazardDistance` is the smaller of the distance now and the distance in 0.15 seconds. A circle widened by speed counted the lava tiles diagonally ahead on both sides of a bridge, and their pushes add up to straight back.
- **On arrows the circle and the fan leave dangerous tiles to the arrows**, as they already left walls: the circle uses the distance now, and a ray that touches a dangerous tile reports nothing. Not checked: whether a creature cutting between tile centres on arrows can clip a hazard.
- **A straight line needs floor under it.** `CanWalkStraight` also walks the three lines in steps of 0.45 tiles and fails on an empty tile (`HasFloorAlong`). A ray only touches things, and a chasm made of empty tiles, as the Dragon Dungeon's is, or the edge of an island, stops no ray.
- **Arrows are left only after the straight line has been clear twice in a row**, a second apart in all (`StraightAfterClearChecks`, `ClearChecks`).

Still open: the feelers and the safety circle do not see empty tiles at all, so on a bridge over a hole nothing pushes a creature back from the edge; only `CanWalkStraight` and the arrows know. Nothing has been played on the Dragon Dungeon's two bridges.

## Feelers and the safety circle

`CFGOAPSteeringSystem.Feel` runs on every steering tick, from `Drive`, and is most of what GOAP costs. To keep it cheap it does not look every tick:

- The fan looks every third tick (`FeelEvery`), or at once after a turn of more than 30 degrees, after `Steer` or `Stop`, or every tick while a dangerous tile is close. What it found holds in between: `FeelerTarget` keeps its danger, and `FanMobs` adds its chase or avoid interest again each tick.
- At each look the three rays reach only the feeler's length. Past that a ray can only spot an enemy, so a long ray out to `FeelerSight` is cast every 0.25 seconds, or at once after a turn, and `SightMobs` holds what it saw. The sight sensor reads `Felt`, which this sets.
- The safety circle measures every tick. Walls, fixed solids and dangerous tiles are kept in `PanicFixed` with their bounds on the grid, and looked for again after about a tile of walking or 0.5 seconds. Each tick checks the body is still hard and collidable, so an opened door stops counting. Mobs are looked for at each look, by their bodies, and measured to their bounds every tick.
- A calm creature (`CFGOAPSteeringComponent.Calm`, from the goal) casts no long rays, because its sight sensor spots enemies anyway, and no rays at all on open floor: nothing fixed, dangerous or loose within its feelers' reach, judged from `PanicFixed` and `LooseObstacleNear`. On `npc_test_map` that is almost never, because a wall is nearly always within 2.5 tiles. Open islands should see it far more.
- Never search with `LookupFlags.Sensors` on moving bodies here. It finds every creature's 2.5 tile flanking sensor. The grid-local `Static | Sensors` search reaches lava, whose fixture is not hard, and nothing that moves.

## Long trips

A flow field reaches 20 tiles. For a known place further off, `CFGOAPSteeringSystem.Travel` plans the whole way with `CFGOAPFlowFieldBuilder.TryFindRoute`, a tile A* on the same `TileCost` and step rules as the arrows, then walks it on one short field after another. So doors, climbing and giving up work as usual. Stock paths are not used: they cross lava, run async, and need the path graph.

`Travel` takes a place, never a creature, so it cannot find anyone. `GoToLkp`, `CheckNode` and `GoHome` use it. Chasing a creature still uses `Navigate`.

- A place within 14 tiles gets a field first, because it may be close but a long walk round. A field that was built and has no arrow under the creature falls back to a route.
- A field with no arrows at all means the place is sealed. No route then sets `NoWayUntil`, which is how the creature gives up. Telling "built and empty" from "not built yet" matters: mixing them up left a creature standing still for good.
- `Navigate` keeps the steering it has while the line is clear. `HeadingElsewhere` is what starts a walk nothing else started, and moves it on to the next stop of a route.

**Home.** `CFGOAPComponent.Home` is set the first time a brain starts, relative to the grid. With nothing to do it may wander up to `HomeRange` (8 tiles). Past that the `GoHome` goal walks it right back, to within `HomeArrival`, on its own field so a group's shared one is left alone. Going home runs the whole way, so a creature does not stop at the edge of its range.

## Directives

Built on 14 December 2026 (`CFGOAPDirectiveTest`), not played yet. A creature's tactical phases: `directives` on `CFGOAP` names a `goapDirectives` prototype, a tree of `CFGOAPDirective`s. Unset fights as before.

- Each think, after the sensors and reflexes, `CFGOAPSystem.ResolveDirective` builds a `CFGOAPBlackboard` (enemies and allies within 6 tiles by faction, outnumbered ratio, own and lowest ally Hit Points, dying allies, actions left, MAP stage, a caster near, time since it took a target) and walks the tree: at each level the first child whose `when` conditions all hold, down to a leaf (`CFGOAPDirectiveTree.Resolve`). Conditions are `!type:CFGOAPCond*`: `Outnumbered`, `AllyBelow`, `AllyDying`, `SelfBelow`, `HasFact`, `NotFact`, `SinceFightStart`.
- The leaf's `goals` are the only combat goals it may pick (unset: all; empty: none), `boost` adds priority to named goals, and `tactics` replaces its tactics while it holds (`DirectiveTactics`). Only goals with `combat: true` are filtered: `RaiseShield`, `KillTarget`, `HuntTarget`, `ArmSelf`, `Regroup`, `Investigate`, `KeepDistance`, `DrawSidearm`, `LayTrap`. Fleeing, hiding, healing, fire, going home, a lair, a companion's following and the tribe's chores always pass.
- A changed directive forces a replan. The decision log writes `directive <id>`.
- The blackboard counts by range and faction, not by sight.

## Considerations

`considerations` on `goapTactics`: response curves added to `CFGOAPTargetScore.Score` after the old weights, which keep their meaning. Each is an `input` (`CFGOAPInput`: `MissingHp`, `LowAc`, `Proximity`, `IsCaster`, `Cover`, `ClusterDensity`, `ThreatensMaster`, each 0 to 1), a `curve` (`CFGOAPCurve`: `Linear`, `Quadratic`, `Exponential`, `Logistic`, `Step`, with `slope`, `exponent`, `xShift`, `yShift`, clamped) and a `weight`. `CFGOAPTacticsSystem.ScoreTarget` works out only the inputs a creature's tactics use. `LowAc` is read only with insight 0.5 or more, else 0.5. Tests: `CFGOAPCurveTest`.

## Intelligence

`intelligence` on `CFGOAP` names a `goapIntelligence` prototype (`Default`, `Prototypes/_CF/GOAP/intelligence.yml`): tiers by the Intelligence modifier, the highest reached wins (`CFGOAPTacticsSystem.Tier`). Unset is as before. Tests: `CFGOAPIntelligenceTest`.

- −4 or less: `ignoresHazards` (fire and other `CFDangerousTile` with `temporary: true` are neither danger nor wall to it, through `CFGOAPSteeringComponent.IgnoresHazards`; lava, chasms and the void still are) and score noise ±30% through `IRobustRandom`. Only its own flow field leads through fire: a group's field, which every member reads, goes round it.
- The noise for each foe is held 4 seconds (`CFGOAPComponent.Noise`), or a dim creature would turn from one foe to another on every think.
- −3 to −1: noise ±15%.
- 0 and up: `weighsCasters` (the `casters` weight and `IsCaster` input count). Below it a caster is just another foe.
- Every tier takes insight from Wisdom (`insightFromWisdom`) when the tactics leave `insight` unset: +3 or more reads armor (insight 1), below it 0. Tactics that set `insight` keep it. A creature with no intelligence and no `insight` has 0.5, as before.
- Since 14 December 2026 `CFFire` is a temporary dangerous tile, so every GOAP creature not in the lowest tier steers round fire and its fields avoid it. A temporary danger only closes its own tile (`CFGOAPSteeringSystem.IsDangerUnderfoot`), and Grab an Edge still takes hold of a burning tile.
- The +1 and +2 gates (holding a reaction, friendly fire, standing outside reach) come with casting.

## Turns

`turnChaining: true` on a `goapTactics` makes a creature fight in turns, as the user chose on 14 December 2026: it keeps beside its target while its pool refills, then spends the whole pool in one burst. The cleric companion's, the owlbear's and the goblin leader's tactics set it. Tests: `CFGOAPTurnPlannerTest`, `CFGOAPTurnTest`.

- The `FightTurn` action (step `Turn`, `valuedBy: Turn`) is in every brain's default list. It is worth 0 without `turnChaining`. With it, Strike, HoldBack, Demoralize and Feint are worth 0, so the turn is how such a creature fights in reach.
- `CFGOAPTacticsSystem.PlanTurn` lists what it could do (`TurnOptions`: Strike with its value at each MAP stage, Demoralize, Feint, raising a held shield at `turnShield`), and `CFGOAPTurnPlanner.TryPlan` tries every sequence up to a full pool from stage 0. An attack moves the stage on. A Feint counts only with a Strike after it, scaled by that Strike's worth. A shield goes up last. The best total wins, and the shorter on a tie. A Strike below the tactics' `discipline` is worth nothing, so a third Strike at −10 is often left for the next turn.
- `CFGOAPTurnStepSystem` runs the parts in order, the state on `CFGOAPTurnComponent`. A Strike lets the melee loop swing until `MeleeAttackEvent` says it swung; an action spent on anything else meanwhile is not it. After the first part `CFActionPoolSystem.SkipThinking` keeps the thinking timer out of the way, and the weapon's `NextAttack` is reset, since a monster's attack rate of 1 would space the burst out to one swing a second.
- In an encounter `FightTurnFlanked` stands beside `StrikeFlanked`, so a creature that fights in turns still goes to the flank first.
- A target that steps out of reach mid-burst ends it: the plan becomes Close, and the next burst waits for a full pool. A part that fails, or a Strike not paid in 3 seconds, drops the rest. With its target gone the step ends.
- A turn can also Cast (see Spells): a spell part costs the actions the spell takes, so a 2-action Heal and a Strike fill a pool of 3.
- **Abilities.** `turnAbilities` on the tactics list actions of the creature's own (`CFGOAPTurnAbility`: `action`, `worth`, `minFoes`, `withinTiles`). One is offered once a turn while it is off cooldown and at least `minFoes` living creatures it could harm are within `withinTiles`; it costs what its action costs, and the step uses it through `PerformAction` with a `CFActivityInstantEvent`, as a player's click. The owlbear's Screech is one.
- **Re-planning.** Something the burst did not plan can take its actions, such as the Grab a monster makes after a hit (`CFManeuverSystem.FollowUp`). Before each part after the first, the step compares the actions left with what the rest costs, and when they fall short plans the rest again from what is left, at the multiple attack penalty it stands at (`PlanTurn` with `actions` and `stage`). An empty plan ends the burst. The re-planned rest still comes back to back (`CFGOAPTurnComponent.Continuing`).
- **Gnaw.** A monster attack with `needsGrabbed` is only for a creature it holds (`CFConditionComponent.Grabber`). `CFMonsterAttackSystem.Best` never picks it otherwise, and takes it first whenever it holds the target, so a turn's Strike after a Grab gnaws. Its `onHit` only runs on a creature it holds: picked by a player, or swung once the grab has ended, it is a plain hit.
- **From range.** `CastTurn` (`fromRange: true`, needs only `TargetVisible`) is a turn that does not close in: the creature holds its ground while its pool refills. It carries spells (see Spells) and, while the creature `HasShot`, `Shoot` parts, each valued as a Strike from `CFStrikeSystem.TryPreviewRanged` at its MAP stage. Under turn chaining a single `Shoot` is worth 0, as a single Strike is. A Shoot part puts `CFGOAPRangedComponent` on the creature and wields the bow, and is paid when `SelfBeforeGunShotEvent` says it fired. The bow keeps its own rate of fire (`GunComponent` is access-restricted), so three shots take about two seconds.
- **Step.** With `turnStep` on the tactics, a turn may open with a Step (`First`: only as the first part) when a creature that could harm it stands in reach (`TryFoeInReach`). It walks straight away from that creature until none is in reach, or for 2 seconds. It is charged as anyone's walk out of reach is (`CFReactionSystem`), so it costs 1 action and provokes nothing.
- **Stride to cover.** With `turnCover`, a turn may walk to a tile within 3 tiles that has more cover from its target (`TryCoverSpot`: `CFCoverSystem.WallsBetween` and `ClearLine` from that tile, walkable, out of every foe's reach), worth `turnCover` times the gain (lesser 0.33, standard 0.66, greater 1). It costs no action, as a Stride here is free, comes once, and is only worth anything with a shot after it and no attack before it (`NeedsShotAfter`). Both walks steer with `CFGOAPFeltMobs.Ignore`, or a foe the feelers touch pulls it back.
- The decision log writes `turn <parts>` as a burst is planned.

## The owlbear

`CFMobOwlbear` (`Entities/Mobs/Creatures/Animal/owlbear.yml`, built 15 December 2026, not played yet) shows the layers on one animal. Tests: `CFOwlbearTest`, and `TheOwlbear*` in the obstacle, level and intelligence tests.

- Tactics `Owlbear`: turns, a `Proximity` consideration and no weight for the hurt, the finishable or casters, so it mauls whatever is nearest. Its burst is talon, the Grab, then gnaw on what it holds; with two foes within 2 tiles it screeches as well (`CFActOwlbearScreech`, `Actions/monster_abilities.yml`).
- Intelligence −4 puts it in the dim tier: it charges through fire, never lava, and its target scores are noisy.
- It roams within `homeRange` 10 of where it appeared, smashes what stands between it and a foe it saw, and follows up a stair. It has no directives and no lair: see the rulings in the plan.
- Its numbers are the legacy Bestiary's, since there is no remaster owlbear. Its sprite is `_CF/Mobs/Creatures/Animal/owlbear.rsi`, by omsoyk.

## The goblin ambush leader

`CFMobGoblinAmbushLeader` (`Entities/Mobs/Creatures/Humanoid/goblin-ambush-leader.yml`, built 15 December 2026, not played yet) shows every layer on one creature: the Goblin Commando, elite, with Intelligence +0 (+1 over the book, a leader's wit). It leads the `GoblinAmbush` encounter (two goblin warriors with blades, one archer, and it) and keeps its own lists. Tests: `CFGoblinLeaderTest`, `CFGOAPTurnTest`, `TheLeaderAvoidsFire`.

- Directives `GoblinLeader`: `FleeOutnumbered` (two to one within 6 tiles) and `FleeHurt` (below 30%) allow only `Withdraw`, a combat goal that wants `Safe` whatever its Hit Points; `SetTrap` (while `CanLayTrap`) lays its two traps and keeps its distance; `Lure` is the rest: shoot, keep away, draw the dogslicer when the arrows run out.
- Tactics `GoblinLeader`: turns from range with a Step out of reach (`turnStep` 1) and a Stride to cover (`turnCover` 0.5), `casters` 1, and considerations for the hurt (0.5), the easy to hit (0.3) and those it has cover from (0.2).
- Intelligence `Default` at +0: it goes round fire and picks out casters.
- Its arrows carry viper venom (`CFStrikeRider` with `meleeOnly: false`), homebrew.

## Spells

A creature with no player casts the spell actions it has, as part of a turn (built 14 December 2026, chunk 5 of the layers plan). Tests: `CFGOAPSpellTest`.

- `CFGOAPTacticsSystem.CastChoices` (`CFGOAPTacticsSystem.Spells.cs`) lists every spell action it could cast now: no cooldown, a slot (`CFSpellSystem.HasSlot`), and each `CFModeChoice` mode tried in turn, minus modes it cannot use. An aimed spell is tried on each creature in range and in sight that `CFEffectSystem.CanTarget` allows; a self spell or an emanation is summed over what it reaches. An aimed area is left out for now. Its only foe is the target its senses chose (`Foe`), as for its Strikes: a bystander it could harm counts for nothing. Damage counts its misses (a spell attack by its hit odds, a save by 0.55).
- What a spell is worth is read from its effects, by type: vitality or void energy that heals a friend is `heal` times a curve of how hurt they are (logistic, so a friend at 10% is worth far more than one at 80%), and `rescue` on a dying one; Stabilize is `rescue`; damage is `strike` times the damage over the creature's own Strike damage and the chance it lands; a bonus is `buff`, only in a fight and only on someone without that bonus yet. From that comes the cost of the slot: `slotCost` times the rank, a cantrip nothing, a focus spell `focusCost`.
- A `CFGOAPCastChoice` becomes a `Cast` option for `CFGOAPTurnPlanner`; a turn has one spell from a slot or Focus Point at most, since a second might not be there. `fromRange: true` on `CastTurn` keeps it where it stands and plans a Strike only once in reach; any other turn plans its Strikes as if in reach, since its plan gets it there. A companion's slots come back when its master takes a long rest. The turn step `CFGOAPTurnStepSystem.Cast` performs it through `SharedActionsSystem.PerformAction` with the spell's own event, as a player's click would.
- **Helping friends.** The ally sensor sets `AllyInNeed` when a caster has a choice that only helps friends worth `aidAt` or more. The `AidAlly` goal (priority 5.5) then plans `AidTurn`, a turn that only helps and needs no foe, so a healer heals between fights too. A friend is the creature itself or one of its party (`GetAlliance == Party`), which takes in a companion's master.
- **Save spells.** A caster companion has a "Save spells" switch under Stance on its right-click menu (`CFCompanionComponent.SaveSpells`). On, a spell from a slot costs four times as much, unless a friend is dying, so it keeps to cantrips.
- The facts `AllyInNeed` and `Aided` took the bits of `Attacked` and `AttackedTwice`, which only made a brain plan again when its multiple attack penalty changed. That is now `CFGOAPComponent.MapStage`, compared in Think.

## Levels

Built on 14 December 2026 (`CFGOAPLevelTest`), not played yet. A brain crosses z-levels of one stack by stairs, and a companion also by ladders and holes.

- **Ways.** `CFGOAPLevelWaySystem.CollectWays` lists the ways off a creature's level as `CFGOAPLevelWay`s: kind, the entity, the two maps, `Offset` (+1 up, -1 down), `Entry` on this level and `Exit` on the other. A stair is a straight `CFZLevelHighGround` (no `Corner`): its low side comes from its rotation and height curve (`CFGOAPLevelWays.StairLowSide`), up is entered from the tile before its low end and left onto the tile past its high end above, and down is the reverse from the level above, only where the tile over the stair is open. Ladders (`CFLadder`) and holes (an empty tile within 12 tiles, with floor below and a floor tile beside it) are only for companions. Stairs and ladders are kept on the level's map for 5 seconds (`CFGOAPLevelWaysCacheComponent`); holes are looked for each time. `CanReach(creature, map)` says whether a way leads toward a level, `TryGetOffset` how far up it is.
- **Travel.** `CFGOAPSteeringSystem.Travel(uid, MapCoordinates, alone)` (`CFGOAPSteeringSystem.Levels.cs`) takes a place on any level. On another level it picks the nearest way in the right direction (`TryPick`), walks to its entry, and over the last 3 tiles walks straight and slows, so it steps on from under 0.6 tiles a second. Then it crosses: up a stair it walks on to the exit; down a stair it stops over the stair's low half from the opening above and sinks, then walks to the exit below (walking straight on carried it over the opening onto the floor past); up a ladder it pushes into the wall with no steering in between, which would turn it aside; down a hole or a ladder it has `CFDropOnPurposeComponent`, which skips the Reflex save at the opening. A way whose entry it has not reached in 5 seconds and a second a tile, or a crossing that has not changed level in 6 seconds, goes in `SkipWays` for 30 seconds, known by its entry (holes all share their grid). `HasNoLevelWay` says the last pick found nothing. `Stop` forgets the way. A step that walks on its own once across (Follow) calls `FinishLevelTrip`, which lets it get clear of the way first (off the top of a ladder) and then ends the trip.
- **Choosing.** The nearest way in the right direction, a hole counting 6 tiles further off, since a drop hurts (`HolePenaltyTiles`). No hole for a creature that one fall would drop to 0 Hit Points (a familiar), none over a stair (that is the stair's way down), none with someone standing where it would land, and none entered from a tile with a wall on it. Ladders only read the AI's input while `CFLadderOnPurposeComponent` is on, so other creatures with no player walking into a ladder's wall do not climb it.
- **Who uses it.** `GoToLkp`, `GoHome` and `CheckNode` pass map coordinates. The trail sensor knows a last known position on another level when `CanReach` has a way there; `AtLkp` and `AtHome` need the same level. `TryGetHome(..., anyLevel: true)` gives a home on another level of the stack only while a way leads there (a home it cannot reach counts as no home), and a lair counts a home on another level as too far, so a monster led upstairs goes back down.
- **Following a target.** When the sight sensor loses its target to an adjacent level, and the last known position is within 2.5 tiles of a way's entry toward that level, it sets the last known position to that way's exit (`TrackUpOrDown`). It never reads where the target is: it saw which way they went.
- **Companions.** `HasMaster` holds while the master is on any level of the stack; `Home` stays on the companion's own level. The `Follow` step `Travel`s to the master on another level. With no way for 10 seconds (`FollowLostSince`) it calls `CFCompanionSystem.Rejoin`: a puff of smoke where it stood and another beside its master. An order's leash counts another level as past it.
- **Sleep.** A player one level up or down, measured flat, wakes a brain as one on its own level would.
- Left out: a way two or more levels off is reached one level at a time. Corner stairs are not ways. A companion going down a ladder lets go and takes the fall when no ladder grip catches it. Monsters do not use ladders or holes, and nothing but a stair counts for `TrackUpOrDown` for them.

## Shooting

`Shoot` is an action like `Strike`, and the step hands the work to the ranged loop in `CFGOAPCombatSystem`, which CF turns into Strikes. It needs `HasShot`: `CFGOAPShotSensorSystem` sets that for a loaded gun or bow in hand with the same line check stock shooting makes, so glass it can see through does not count. Its cost is 0.9, under a clean Strike, so an archer stays where it is even with an enemy beside it. Out of arrows, or with no line, it plans `Close` and `Strike` as anything else does. It keeps the empty bow in hand and uses its claws.

`Shoot` has no `valuedBy`, so it does not weigh Multiple Attack Penalty. The action pool still paces its shots. `CFStrikeSystem.TryPreviewMelee` has no ranged version yet.

## Standing off

`CFGOAPStandoff` is for a creature that shoots and keeps a melee weapon put away, such as the kobold trapper. Its sensor only runs while a gun is in hand, so once the gun is gone the creature fights like anything else and nothing has to remember the swap.

- `TooClose`: an enemy within `KeepTiles`. It stays set out to `ClearTiles`, so the creature does not stop and start. `KeepDistance` then runs `Flee`, which ends at that distance, not at safety.
- `Cornered` comes from `Flee` finding no way out, as it does for anything else. It is also set when an enemy stays in reach for `CaughtTime`, because two creatures of equal Speed would otherwise run forever with one hitting the other.
- `ShouldDraw`: cornered or out of ammunition, with something in `SidearmSlot`. `DrawSidearm` drops the gun for free and takes the weapon out for 1 action. It picks up with the active hand, because that is the hand a swing uses.

## Shields

A creature holding a shield that is not up, with an enemy in sight and an action to spare, plans the `RaiseShield` goal (priority 5.8, above `KillTarget`). `ShieldReady` comes from `CFGOAPItemSensorSystem`. The `RaiseShield` step uses the shield in hand, the same path a player takes, so it costs 1 action. A raised shield stays up until lowered, dropped or broken, so it raises it once per fight and Shield Block can then answer.

It is not "Strike, Strike, Raise a Shield". In real time an NPC never gets two swings into one pool: its thinking timer and the pool's regen refill the pool between swings, so Multiple Attack Penalty stays at 1 and `HoldBack` never runs in a plain melee fight.

## Breath weapons

`Breathe` is on every brain. `CFGOAPBreathSensorSystem` sets `CanBreathe` when the creature has a breath action (`CFBreathWeapon`) that is charged and affordable, and `CFBreathWeaponSystem.WouldCatch` says the area would catch the target, using the same tiles and filter the breath does. At cost 0.3 it beats any Strike. The `Breathe` step aims at where the target stands and calls `TryBreathe`, which performs the same action a player aims, so it pays its actions through `CFRadialSlot` and rolls the same recharge.

## Lairs

`CFGOAPLair` is for a creature that keeps a lair, such as the juvenile horned dragon. Its home is its lair, and `homeRange` on `CFGOAP` is how big the lair is.

- `Guarding`: the target is further than `EngageTiles` (3). `Close` will not run, so `KillTarget` plans `Await` (the `Wait` step) instead: it lets the target come, and its breath recharge. A charged breath still fires at any range the cone reaches.
- `LeftLair`: once it is further than `LeashTiles` (8) from home, or has been out of its lair for `ChaseTime` (10 seconds), it sets off back and keeps going until the home sensor says `AtHome`. The `ReturnToLair` goal (5.9) is above `KillTarget`, but not while an enemy is in reach: it does not chase, but it does fight back where it stands.
- The juvenile horned dragon sets `engageTiles`, `leashTiles` and `homeRange` to 30 since 26 November 2026, so it is never `Guarding` against anything it can see: it chases across its whole lair and turns back at the edge. With the defaults (3 and 8) casters stood off and shot it where it sat. `CFDragonTestLairKeeper` keeps the small numbers for the tests of the rules.
- Give it its own lists with `keepOwnLists: true` and no `StayAlive`, or an encounter or a low Hit Point flee can take it out of its lair.

## Laying traps

`CFTrapLayer` holds the trap, charges and cooldown. A brain plans `LayTrap` when `CanLayTrap` is set: a target at 3 tiles or more, off cooldown, and a free tile on the target's side with no armed hazard within `SpacingTiles`. The step waits for the actions, so it can stand still for up to 3 regens.

No AI avoids a trap. `CFTrapLayerSystem.TryLay` gives the hazard the builder's faction, and `CFHazardSystem.IsVictim` makes its sensors ignore allies, so allies simply walk over it. A player uses the same `TryLay` through the `ConstructTrap` activity.

## Orders from a player

`CFGOAPCommander` marks a group's leader. A player in that body points at a living enemy, and `CFGOAPEncounterSystem.Command` sets the group's target and tells each member where it is. This works like a companion's master pointing. The members stay on their own brains, so they still flank, and they carry on if the player does nothing. A member that sees another enemy and not the ordered one keeps fighting what it sees.

## Command

The Command spell's movement orders (Approach, Flee, Halt) beat every goal. `CFGOAPSystem.Think` checks `CFCommandSystem.Current` before `ChooseGoal` and plans the `Obey` goal and action, which are not in the goal lists because encounters replace those. The `Obey` step calls `CFCommandServerSystem.Drive`: `Navigate` to the caster, `Flee` from them, or `Hold`. When the order runs out the next think goes back to its own goals.

A stock HTN mob has no brain, so `CFCommandServerSystem` switches its HTN off with `SetHTNEnabled` for the order and drives it with the same steering. Sleeping the NPC would stop steering too. Drop and Fall happen at once in `CFCommandSystem` and need no AI. A creature with a player in it only sees the order.

## Fire

`PutOutFire` has the highest priority of any goal, so a burning creature stops what it is doing, even running from a rout. The step calls `FlammableSystem.Resist`, which is what clicking the on fire alert does: 2 seconds paralyzed, which drops what it holds, while the fire dies 15 times as fast. A big fire takes several rolls. `ArmSelf` picks the weapon back up afterwards.

The `OnFire` fact is left off while it stands in danger (`IsDangerUnderfoot`: lava or a chasm near it, or fire on its own tile), because a roll there only lights it again. It carries on with its plan until it is off. A fire on the next tile is no reason not to roll.

What burning costs in hit points is not AI. See `CFStockDamageSystem`.

## Fleeing

`CFGOAPFlowFieldBuilder.BuildFlee` makes a Dijkstra safety map, a technique from roguelikes: distance from the threat, flipped and scaled by 1.2 so the far ends of the map are low ground, then spread again so dead ends stop looking attractive. Following it downhill goes round corners toward real space. It uses the same tile costs as any field, with glass and locks as walls, so a runner goes through doors it can open.

A routed group shares one flee field, built by its navigator. A creature fleeing alone uses its own, because its pack may still be chasing on theirs.

A zero arrow means nowhere is better than here. With the threat within 3 tiles, that sets `CorneredUntil`, the `Cornered` fact takes `Flee` out of the plan, and `FightBack` becomes the way to reach `Safe`.

## Companions

Animal companions, familiars, eidolons, constructs and thralls all have `CFCompanionBase`, which has `CFGOAPBrain` as a parent. They plan with the default goals and actions like any brain.

- **Who they fight.** `CFFactionSystem.CanHunt` lets companions pick only Opposition targets on their own. Both `CFGOAPSightSensorSystem` and `CFGOAPSteeringSystem.CanFeel` use it. Checking only `CanHarm` there lets a trained animal attack a neutral handler through the movement sensors. The creature its master pointed at (`CFCompanionComponent.Target`) can be anything it may harm, and scores above any tactics score while it is in sight. When that creature is gone, `CFCompanionSystem` clears it.
- **Pointing is an order.** Pointing at a creature also tells the brain where it stands (`Lkp`), so it goes there without seeing it, and the leash does not call it back while that creature lives. Pointing at the master sets `Recalled`: it forgets the fight, ignores every enemy, and comes back, until it is within 2.5 tiles of the master.
- **Home is the master.** `CFGOAPCompanionSensorSystem` sets `Home` to the master's position on every think, before the home sensor reads it, and the `HasMaster` fact.
- **Following.** With nothing to fight, a companion plans `StayWithMaster` (priority 1.6, above `GoHome` and `Idle`, so it never wanders off). The `Follow` step keeps a place 1.5 tiles behind the master, by the way they last walked. It moves the place every tick and passes the master's speed on (`PointVelocity`), so it walks with them; when they stop it slows down, stands, and only sets off again once its place has moved a tile. Further companions of one master stand 40 degrees out to alternate sides. A wall behind the master puts it on its own side instead. Round a corner it uses `Travel`.
- **The leash.** Companions use `CFGOAPLair` with `engageTiles: 12` (so they never just guard), `leashTiles: 10` and `chaseTime: 20`. An order has a leash of its own, `orderLeashTiles: 20` from the master: past it the order is dropped. Before 14 December 2026 an order had none, so a companion sent at something (a Ranger's Hunt Prey is a point) chased it until it died. Pointing at the master sets `Returning`, which sends it home at once.
- **Giving up a runner.** `giveUpSeconds` on `CFGOAPLair` (6 on companions, 0 and so off for every other lair keeper, such as the dragon): a target out of reach that keeps moving away from where the creature stands, or is out of sight, for that long is given up (`CFGOAPLairSensorSystem.GiveUp`). It measures the target's own movement, so a runner as fast as its chaser counts; one that stops for a second, or comes into reach, resets it. The brain forgets it, an order ends, it heads home, and the sight sensor leaves that creature alone for `ignoreGivenUpFor` (15 seconds) unless it comes within reach, comes within 2 tiles of the master, or the master points at it again (`IsGivenUp`; an order clears it, `ClearGiveUp`). The timer belongs to one target (`TrackedTarget`), so a new target starts fresh, and giving one creature up only ends an order on that creature. Tests: `CFCompanionBehaviourTest`.
- **Stances.** The master picks one from the companion's right-click menu, under Stance (`CFCompanionSystem.SetStance`, the verb category `StanceCategory`): `companionStance` prototypes in `Prototypes/_CF/Companions/stances.yml` that write the leash numbers above. Defensive is the default and the base's own numbers, Aggressive chases further and longer, and Guard only picks an enemy within `guardTiles` (2) of its master or itself. An order is still obeyed in any stance.
- **Between levels.** A companion follows its master up and down stairs, ladders and holes, and appears beside them after 10 seconds with no way: see Levels.
- **Held by a friend.** A creature without a player never tries to Escape a grab whose grabber could not harm it (`CFManeuverSystem.IsFriendlyHold`). Treat Wounds grabs the patient, so before 14 December 2026 a companion being healed broke free every 6 seconds and the treatment ended. A grabbed creature's Speed is already 0, so nothing else lets it walk off.
- **Fetching** walks the companion with `CFGOAPSteeringSystem.Navigate`, so `CFCompanionSystem` pauses its brain for the trip (`BrainPaused`, `CFGOAPDriverSystem.Pause`) and resumes it after. The Command spell does the like for a stock mob by switching its HTN off.
- **The cleric companion.** `CFCompanionCleric` (`Entities/Mobs/Companions/cleric.yml`) is a character, not a stat block: `CFBuildCompanion` builds it at map init from the unlisted premade hero `CompanionCleric` (`Character/companion_heroes.yml`), binds it to the nearest player character within 2 tiles, and `CFCompanionSystem.MatchOwnerLevel` levels it with `CFExperienceSystem` up to its master's level, picks and all. Its `ClericCompanion` tactics and directives heal the dying first. There is no way to hire one in play yet: it is spawned. Tests: `CFClericCompanionTest`.
- A companion needs `CombatMode` for the Strike step, which a clean bot body lacks, so the base gives it.
