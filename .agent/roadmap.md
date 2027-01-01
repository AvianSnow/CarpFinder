# CarpFinder roadmap

Work in this order. Each stage starts with one playable example. Expand that example in small batches while the next stage gets underway. Move a later task forward when the current example needs it.

| Stage | First delivery | Why here |
| --- | --- | --- |
| 1. Actions | Resolve a shove and its follow-up movement | Players and monsters need the same rules for costs, movement and reactions. |
| 2. Monsters | Fight a goblin commando and a goblin pyro | A repeatable encounter gives every later build a practical test. |
| 3. Ancestries | Play a Sprite with a working feat | Establish what the body and heritage grant before adding other sources. |
| 4. Backgrounds | Build an Acrobat and use its benefits | Resolve skills and free feats before combining them with class training. |
| 5. Classes | Take a Fighter from creation through level 10 | Exercise all earlier choices together, then expand by shared mechanics. |

## How to track progress

Rules come from the Remaster on https://2e.aonprd.com/. Structure and art come from `C:\project\crystall-punk-14` (read-only).

- After each stage, mark completed tasks with `[x]` here, record the build, test and local round results, and leave unfinished tasks unchecked. Record review fixes in a separate patch stage. Keep detailed implementation notes in [the work log](roadmapold.md).
- Do not add "not played yet" or "not tested" lines. Say it in the reply to the user instead.
- An option that cannot work in play keeps its flavour text and the word `TBA`, so `TBA` can be searched for. `python .agent/port-scripts/feature_scan.py` counts what works, per class and ancestry. `CFFeatureCoverageTest` stops placeholders coming back.

Continue through the remaining sections in roadmap order. Build both sides, run targeted tests and join a local round for at least three minutes per stage. Record issues and commit each verified stage locally without pushing.

### Starting point on 23 December 2026

The feature scan detects configured effects. Verify behavior in play before closing a task. Recheck older backlog entries against the current prototypes when starting each batch.

| Option | With effects | Remaining |
| --- | ---: | ---: |
| Heritages | 135 / 154 | 19 |
| Ancestry feats | 159 / 263 | 104 |
| General and skill feats (28 December) | 69 / 132 | 63 |
| Class feats | 439 / 609 | 169 missing, 1 partial |

The scan found no placeholders among 269 class features. Individual mechanics still need review. Of 324 backgrounds, 259 declare `skillFeats`. Check the other 65 against their descriptions before counting gaps.

Each option: read it on Archives of Nethys, write its note in our own words, add its `grants`, take `TBA` out, and test it where it does more than change a stat.

## Stage 1. Actions — complete

- [x] Offer an optional free Stride after Shove. Check blocked movement, declining, failure and repeated use.
- [x] Review basic action access across the wheel, verbs and keys. Fix Aid and Recall Knowledge targeting, costs and feedback.
- [x] Check both Shove entry paths, action costs, attack penalties and reactions to forced and voluntary movement.
- [x] Limit Reposition destinations to 5 feet on success and 10 on critical success.
- [x] Scale critical Aid to +3 at master and +4 at legendary.
- [x] Let healers select a Treat Wounds DC by right-clicking a patient with the toolkit.
- [x] Offer weapon dropping before a maneuver roll and apply Disarm's penalty only to the affected item.
- [x] Apply agile attack penalties when the weapon has the matching maneuver trait.
- [x] Support vertical Leaps for both athlete feats and add longspear and trident familiarity for Aquatic Elf Warrior.

## Stage 1A. Action review fixes — complete

- [x] Stop the Shove follow-up impulse at the destination on low-friction ground and reset the offer for a new Shove.

The Tools build passed. All 315 targeted tests passed, including the final-frame velocity regression test. A headless client stayed in the local round for 3 minutes and 7 seconds. This checked connection stability without rendering the menus.

## Stage 2. Monsters — first encounters and roster review complete

### Goblin encounter

- [x] Add the commando's horsechopper, melee AI and Goblin Scuttle. The reserve shortbow is available to a player controlling the commando.
- [x] Give the pyro a lit torch, five spells and targeting checks. Recheck the spell area before casting when an ally moves.
- [x] Add the repeatable `CFEncounterSpawnerGoblinFireteam` encounter. Verify reach, autonomous spellcasting, melee damage, defeat and respawning.
- [x] Add Telekinetic Hand to the pyro's repertoire and test lifting and moving an unattended light item.

The Tools build and 73 targeted tests passed with one NUnit worker after parallel font-cache failures. Both goblins spawned during a 3 minute 2 second headless local round. The YAML linter reported 263 repository errors, none in the changed files.

**Ready for ancestries** when both enemies use their signature abilities without GM intervention and the party can finish the encounter.

### Expand the roster and abilities

Follow [the creature import notes](importcreatures.md) and reuse the pyro's GOAP casting tests for other casters.

- [x] Add the hydra, Huge size, targeting for heads and stumps, regrowth, Reactive Heads, Focused Assault and Storm of Jaws.
- [x] Add the werewolf's three forms, bite curse and silver weakness. Add the ore crab and giant mole to cave encounters.
- [x] Add violet fungus, a lumishroom leshy, slime mold and the yellow musk creeper. Give the sewer ooze Filth Wave.
- [x] Add moon-driven werewolf transformations and Moon Frenzy.
- [x] Match the remaining CP14 creatures to suitable stat blocks. Check livestock, smaller frogs, mosquito, snail, spineguard, iron dog, fairy, pumpkin king, spirits, ghost, cackle, flem, lurker and dragon variants.
- [x] Add the orc scrapper, veteran and commander with Ferocity and Battle Cry. Add the hobgoblin archer with Formation, Perfect Aim and first-hit precision.
- [x] Add the kobold scout, bandit and bandit slinger with patrol and roadblock encounters.
- [x] Add the goblin war chanter and kobold cavern mage. Test Soothe, Pummeling Rubble, spell slots and Scamper.
- [x] Finish the war chanter's Message and two-target Goblin Song, and the cavern mage's Inspiring Display.
- [x] Finish Running Reload as a single AI action, ranged javelin tactics and deliberate hiding before an ambush.
- [x] Allow Telekinetic Hand to keep an object suspended. Current movement is immediate and stays on one grid.
- [x] Prevent death from accumulating dying levels while regeneration is active. Apply disabling damage before checking the death threshold.
- [x] Mauler, charges and rushes, the viper's Coil, Worry, Draconic Frenzy, Twisting Tail and Screeching Advance.
- [x] Zombie Bite, the ghoul's Consume Flesh, Ghoul Whispers and Swift Leap.
- [x] Base a monster's threat range on body reach. Let players cut webs and tongues.
- [x] Apply climb speed on ladders and swim speed in water. Add the giant centipede with borrowed worm art and the legacy black bear.

- [x] Give the yellow musk thrall extended reach when wounded, restricted reactions and a pollen link. Add gourd ensnare, ranged seeds and pods, leshy shape changes, plant speech through shared languages and Verdant Burst.
- [x] Finish the creeper's line-shaped pollen spray, routing around obstacles and Bore into Brain. Replace the fixed Slime Rot onset with a roll.

- [x] Extend monster spell choices to account for conditions, persistent damage, immunities and moving to cover before casting. See `goap-weights.md`.

- [x] Give the rat swarm and shambler troop group attacks, ghost roles and encounter pools.

## Stage 2A. Monster review fixes — complete

- [x] Add the missing goblins and cavern mage to adventure pools. Verify all 11 new humanoid variants appear in the dungeon pool.
- [x] Fit the formation and cavern mage tests on clear floor. Keep the entire ring of random flank destinations clear in both encounter tests.
- [x] Pass the bandit's entity ID to the ambush line-of-sight check.
- [x] Fix YAML validation for all-damage resistance. Double the shadow's resistance to nonmagical attacks and check magical light on the attacker or weapon. Test force, spirit and vitality exceptions.

The Tools build and all 210 targeted tests passed. A headless client stayed in game for 3 minutes and 11 seconds. The kobold patrol and bandit roadblock both spawned. The YAML linter dropped from 263 errors to 262 after the shadow fix.

## Stage 2B. Creature review fixes — complete

- [x] Restore the ore crab's prone and flipped armor penalties after a Trip.
- [x] Keep hydra and plant tests inside the available clear floor.
- [x] Keep stamina refills outside a hydra fight from healing a partially damaged head.
- [x] Use the creature's actual death threshold when Doomed or Diehard modifies it. Make sure ordinary fast healing never grants death protection.

The Tools build and all 179 targeted tests passed. A headless client stayed in game for 3 minutes and 6 seconds. The hydra, werewolf and gourd leshy spawned. The YAML linter reported 262 repository errors.

## Stage 2C. Startup and client cleanup

- [x] Move the rooted leshy action check into the existing radial action handler. A late duplicate subscription in `d6244d8d87` blocked startup after rebuilding.

- [x] Fix the werewolf's sprite cleanup exception on disconnect. Test removing layers during a transformation and despawning in hybrid form.

The 2B checks preceded the late registration change. The corrected Tools build passed all 12 focused tests. The client stayed in game for 3m02s with a werewolf spawned and returned to the menu without a sprite exception.

## Stage 2D. Monster abilities and immobilization

- [x] Verify beast techniques, cutting webs and tongues, climbing, swimming, undead abilities, black bears and giant centipedes.
- [x] Fix condition queries that overlooked the immobilized flag. Verify Twisting Tail and ending the effect.

- [x] Add Steal Shadow, shadow spawn, flight and Slink. Adjacent cover or creatures stand in for hiding places.

Draconic Frenzy attacks one target. Twisting Tail interrupts movement for half a second. Screeching Advance shares the screech cooldown. Climbing currently uses ladders.

The Tools build and 253 tests passed. A headless client stayed in game for 3m01s and returned to the menu cleanly. The linter reported 262 unrelated errors.

## Stage 2E. Caster tactics, plants and overlapping conditions

- [x] Keep Steal Shadow separate from other sources of enfeebled so recovery cannot remove an unrelated penalty. Test overlapping values and show the highest penalty once in the HUD.

- [x] Resize the cover test to fit the arena without changing caster, target or wall positions.
- [x] Reserve the local chat prefix !msg for Message and suppress failed replies in public chat.

Goblin Song picks the nearest eligible second enemy. Cover planning supports direct ranged spells with a single mode. Persistent damage uses a two-round estimate. Pollen uses bounded pathfinding. Bore into Brain treats magical paralysis like sleep because they share a timer.

The Tools build and 364 tests passed. The linter reported 262 unrelated errors. During a 3m05s local round a creeper converted the player into a thrall and exposed a server AI exception. See Stage 2F.

## Stage 2F. AI update during transformation

- [x] Process a snapshot of awake creatures so adding a thrall cannot interrupt the current tick. Skip removed creatures and run a transformation inside the driver regression test.

The Tools build and the forced AI transformation regression passed. The live round ran 3m05s with no AI exception. The player stayed in the original body. Six unrelated formation and reload tests need follow-up in Stage 2G.

## Stage 2G. Formation and reload review fixes

- [x] Separate shared shutdown from client removal to avoid duplicate subscriptions. Fit formation and reload scenarios to the test map and repeat the suite.

Moon Frenzy uses a configurable 28-day cycle with a full moon in round one. A cursed character hunts until midnight on a failed save, then sleeps until dawn. Party protections still apply.

Running Reload chooses cover or a sidestep and falls back to reloading in place if blocked. Orcs use the first javelin range increment. Bandits hide when they already have cover or concealment.

Troops can form a block or column. Attacks and Grave Tide use occupied segments. Movement and incoming effects use one body.

The Tools build and all 432 tests passed. The local client stayed in game for 3m03s with a rat swarm, shambler troop and werewolf. The linter reported 262 unrelated errors.

## Stage 2H. Swarm sprites

- [x] Use one entity and one 32 by 32 sprite per swarm, with several copies of the creature texture stamped into each frame. Keep troop formations separate.

The Tools build and client sprite test passed. Five rats share one 32 by 32 frame in each direction and state. One swarm spawned during a 3m04s round. The wider run passed 440 of 441 tests. See 2I for the unrelated Bespell Strikes failure.

## Stage 2I. Creature matches and test fixes

- [x] Fix the white dragon reach check and fit the farm animals on the test map.
- [x] Compare normal and critical hits on the same basis in the Bespell Strikes test.
- [x] Check the [animal](creature-matches-animals.md), [supernatural](creature-matches-supernatural.md) and [dragon](creature-matches-dragons.md) matches. Distinguish playable entries from art references.

The pig, ram, house cat, Ghost Commoner and young white dragon are playable. The comparison notes identify which other creatures have only an art match.

The Tools build and all 441 tests passed. A headless client stayed in game for 3m08s with all five new creatures spawned and returned to the menu cleanly. The linter reported 262 unrelated errors.

## Stage 2J. Monster action buttons — complete

Asked for by the user on 28 December 2026. A player in a monster's body used to pick its attacks and abilities by right-clicking itself. They are action buttons now (`CFMonsterButtonSystem`).

- [x] A button for each Strike in `CFMonsterAttacks` (the juvenile horned dragon's jaws, claw, tail and horn), with the chosen one lit. Choosing stays free. A Strike that cannot be used now, such as the owlbear's Gnaw with nothing grabbed, is greyed.
- [x] Buttons for beast techniques (`CFBeastTechniqueSystem`): Draconic Frenzy, rushes and charges, Coil, Worry, and the Grab toggle, each with its action cost.
- [x] Buttons for the rest: the hydra's own attacks (`CFHydraSystem`), the werewolf's shapes (`CFWoodlandMonsterSystem`), the orc's Battle Cry (`CFWarbandSystem`), swarm and troop attacks and formations (`CFFormationSystem`), Scamper (`CFRoadsideMonsterSystem`) and the ghost's moan (`CFHauntingSystem`).
- [x] Remove each verb as its button lands. Verbs other creatures use on a monster stay, such as aiming at a hydra's head or cutting a web.
- [x] Give each button an icon. Check that the AI still picks attacks by itself, and that a ghost taking or leaving a body gains and loses the buttons.
- [x] Add a test that fails when a monster with more than one Strike has no buttons for them. Update the input table in `codebase.md` and the guidebook's `CFActions` page.

The Tools build and the new button tests passed. In the wider run 356 of 358 creature, HUD and text tests passed; the other two fail without this change as well and are under Known bugs. In a 3m56s local round a client took the juvenile horned dragon and got its five buttons, with no errors. The linter reported the same 262 unrelated errors.

### Monster follow-ups

- [ ] Add Powerful Charge and player-controlled Push for the ram and Land on Feet for the cat.
- [ ] Resolve how the ghost crosses walls, uses Dwelling Lore and ends its haunting. Add ghost-touch support.
- [ ] Review Snow Vision, Shape Ice, Ground Slam, ice climbing and optional dragon spells.
- [ ] Review mosquito swarm disease and suitable art before adding it.

## Stage 3. Ancestries and heritages — in progress

- [x] Choose Luminous Sprite and Sprite's Spark at level 1. Show ancestry, level and feat requirements in both pickers and grant one attack on spawn.
- [x] Rebuild the same character as Pixie, Nyktera and Luminous Sprite. Check size, light, vision, hearing, movement and duplicate actions, then switch to Human.
- [x] Add Charmed Sleep, Speak with the Sleeping and Elemental Spark. The upgraded Strike keeps the heritage damage option and adds a choice of five elements.

**Ready for backgrounds** when the Sprite can use the feat in play and changing choices leaves no stale grants.

### Stage 3A. Sprite review fixes

- [x] Pass the victim's hands to Object Reading using the engine's nullable component signature and verify object memories after combat.
- [x] Declare both sleep abilities in their feat prototypes. Test removal and re-selection and check the builder's requirement text.

Object Reading answers who attacked or who was hurt in the latest violent event involving a held object or nearby fixture within a week. Elemental Spark follows the game's Uncommon access settings. Geographic origin and the special elemental access rules remain open. Rebuilding removes Sprite actions and senses. Gear and unrelated numeric bonuses still need separate reversal logic.

The Tools build and 192 tests passed. A Sprite and training dummy spawned during a 3m02s local round. The headless client returned to the menu cleanly. The linter reported 262 unrelated errors.

### Stage 3B. Human and Kitsune options

- [x] Implement remaining Human feats and Skilled Human's expert rank.
- [x] Add Kitsune forms, feats and the Dark Fields reaction.
- [x] Offer two different free boosts in place of fixed ancestry adjustments. Check saving, invalid picks and stat changes.

### Stage 3C. Rebuild languages, combat options and forms

- [x] Restore languages from level 1 choices after a rebuild. Remove obsolete languages and clear the active language if it was lost. Test overlapping background and heritage choices.
- [x] Remove combat options when their last source disappears, restore reselected feats and end old Kitsune forms before replacing body stats.
- [x] Grant Vulpine Scamper through the feat prototype and withdraw it and Quick Disguise when a Kitsune changes ancestry.

The Tools build and 394 tests passed after the Stage 3C fixes. A Kitsune spawned in a 3m10s local round. The headless client returned to the menu cleanly. The linter reported the same 262 unrelated errors.

### Expand ancestry coverage

- [ ] Lineage feats: Changeling, Nephilim, Aiuvarin, Dromaar, Dhampir, Dragonblood, Duskwalker, Oread and Beastkin give low-light vision and nothing else. Import their feats. Aiuvarin and Dromaar also need elf and orc feats opened to another ancestry.
- [x] Sprite has 4/4 feats with effects, including the newly added Sprite's Spark.
- [ ] Review pre-remaster options for Android, Azarketi and Fleshwarp separately.
- [ ] Heritages the game lacks, named by feats: kijimuna gnome, bakuwa and makari lizardfolk, dokkaebi goblin, skyborn tengu, windweb tripkee, leaf leshy. Import them or remove the feats.
- [x] Human has 10/10 configured feats and Kitsune has 5/5, including Spell Familiarity and Rekindled Light. Change Shape covers Celestial Envoy, Empty Sky and Earthly Wilds.
- [ ] Add familiar ability choices and Innate Surge to Star Orb. Refine the running start for Vulpine Scamper and check alternate tradition selection for Adaptive Adept.
- [ ] Ancestry actions still to do: Shame the Sin, Ratfolk Roll, Boulder Roll, Scamper, One-Toed Hop, Extinguish Light, Grasping Reach, Long-Nosed Form, Project Persona, Swamp Stealth, Razzle-Dazzle, Quick Stow.
- [ ] Ancestry reactions waiting on something: Bounce Boost (an ally's jump), Eat Fortune (undoing fortune and misfortune), Goblin Scuttle and Step Lively (a Step as a response).
- [ ] Smaller parts: Hillock Halfling's Treat Wounds snack, Frilled Lizardfolk's fright after a Stride, Jinxed Tengu, Fey-Touched Gnome's 10 minute swap, the gnome spells' tradition, Gourd Leshy, Snaptongue Tripkee, Draxie, Melixie, Shapewrought Fleshwarp, Shed Tail's Stride, Strix Vengeance's striking dice, Vomit Stomach's new save, Crunch and Vicious Incisors' traits, Stone Face, Unburdened Iron, Illusion Sense, Parthenogenic Hatchling, Explosive Savant, Multilingual beyond the first.
- [ ] Mothfolk: Light-Sipper, Antennae Sense showing what it found, Chitinous Nibbler eating cloth, paper and wood, and the +2 against ingested poisons.
- [x] Apply languages granted by heritages and backgrounds. Check that the two sources combine without duplicates.
- [x] Allow the two free boosts even for ancestries with a flaw.

## Stage 4. Backgrounds

### Acrobat and Acolyte

- [x] Audit Acrobat and Acolyte first. Check each restricted boost, free boost, trained skill, Lore and skill feat against the rules. Correct the data and builder text together.
- [x] Verify a background feat is granted at level 1 without a prerequisite check. Test overlapping training with a class and switching backgrounds before spawning.

### Stage 4A. Fix training and rebuilds

- [x] Keep required skills fixed, grant replacements for class overlaps and reject extra picks. Check premade heroes and old saves.
- [x] Restore named Lore on repeat builds. Remove obsolete Steady Balance and Student of the Canon benefits while preserving independent grants.
- [x] Resolve the Tengu species from the ancestry prototype when testing overlapping grants.

The Tools build and 398 tests passed, including journal and gameplay checks. The weathered prayer page spawned in a 3m07s headless round. The client returned to the menu cleanly. The linter reported the same 262 unrelated errors.

### Stage 4B. Skill feats backgrounds give — complete

- [x] Make the most widely granted feats work: Assurance, Additional Lore, Specialty Crafting, Streetwise, Dubious Knowledge, Experienced Professional, Crafter's Appraisal, Experienced Tracker, Combat Climber, Risky Surgery and Bargain Hunter.
- [x] Ask for the skill, Lore or craft when a background gives Assurance, Additional Lore or Specialty Crafting, and answer it on the premade heroes that have one.
- [ ] TBA in them: Streetwise's Recall Knowledge without asking around, and Bargain Hunter's discount on items.

The Tools build and all 1,633 tests in the wider run passed. A headless client stayed in the local round for 3m23s with clean logs. The linter reported the same 262 unrelated errors.

### Stage 4C. More skill feats backgrounds give — complete

- [x] Make Recognize Spell, Oddity Identification, Train Animal, Courtly Graces, Experienced Smuggler and Terrain Expertise work.
- [x] Add Conceal an Object for everyone, and read a creature's terrain from what is around it.
- [ ] Few items have Oddity Identification's traits yet. Courtly Graces counts shopkeepers and tribe leaders as nobles, since there are none.

The Tools build passed. The wider run passed 1,573 of 1,575 tests; the other two are under Known bugs. After a small fix, 83 focused tests passed again. A headless client stayed in the local round for 3m17s with clean logs. The linter reported the same 262 unrelated errors.

### Background follow-ups

- [x] Group all 324 backgrounds by granted feat. Of the 261 that grant feats, three list two feats. Two other backgrounds name a feat only in their description. The feature scan lists these and ranks missing effects by the number of affected backgrounds.
- [ ] Extend replacement training to other sources and support separate Lore specialties. Add faith selection for characters without a deity from their class.
- [ ] Review the remaining backgrounds by the feat they grant. Implement widely shared feats first, then resolve missing references and unusual grants.

- [ ] Contract Negotiator and Ravening's Desperation, from other books, match no feat. Check the three backgrounds that name two feats and get both (Hermean Heritor, and those with Hefty Hauler or Diehard).

**Ready for classes** when both backgrounds match the journal after spawning and a character can use each granted benefit without spending a feat choice.

### General and skill feats

- [ ] Next by how many backgrounds give them: Glean Contents and Terrain Stalker (3), then Subtle Theft, Sign Language, Seasoned, Schooled in Secrets, No Cause for Alarm, Survey Wildlife, Concealing Legerdemain, Trick Magic Item, Pilgrim's Token and Armor Assist (2).
- [ ] Others that options hand out: Terrain Stalker, Adopted Ancestry, Shameless Request, Snare Crafting.
- [ ] The attribute and feat prerequisites `prerequisites.py` writes are missing from the general feats in the game (Constitution +2, Strength +3, Cat Fall, Streetwise and the like). Running it also changes class, ancestry and archetype feats, so read its diff first.
- [ ] Weapon Proficiency gives martial weapons only, not the advanced one a martial-trained character should get. Toughness and Fleet do not show in the builder's preview.
- [ ] 119 prerequisites are still text only (familiars, class features, an innovation, a focus pool, an age).

## Stage 5. Classes

### Fighter progression

- [x] Choose Strength or Dexterity and Athletics or Acrobatics. Preserve premade builds and allow a replacement skill when background training overlaps.

### Stage 5A. Fighter review fixes

- [x] Apply weapon mastery to unarmed attacks. Check Brawling for fists and Sling for Sprite's Spark, including damage and critical specializations.
- [x] Apply a negative Intelligence modifier before clamping the number of additional class skills.

A Sprite Acrobat Fighter takes each core choice through level 10 and uses Slam Down in the goblin encounter. The journal matches the server at levels 1 and 10. The optional Free Archetype rule is off during this test. Stage 5C replaces the earlier feat picks at levels 6, 8 and 10 with feats of those levels.

The Tools build and 549 tests passed with the Stage 5B fixes included. A Sprite and the goblin fireteam spawner loaded during a 3m08s headless round. The client returned to the menu cleanly. The linter reported the same 262 unrelated errors.

### Stage 5B. Sudden Charge review fixes

- [x] Make Sudden Charge move before the Strike and check reach again after movement.
- [x] Resolve movement at the limit of two Strides with both ordinary and reach weapons. Verify a grab from a nearby attacker interrupts the charge.

All six charge cases passed for straight paths, ordinary and reach weapons, interruptions, costs and attack penalties. The combined build, 549-test run and local round above include this patch.

### Stage 5C. Higher-level Fighter feats

- [x] Add Disarming Stance at level 6 and Quick Shield Block at level 8.
- [x] Add Crashing Slam, Disarming Twist and Tactical Reflexes at level 10.
- [x] Take the new feats through the Fighter level-up test and use the upgraded Slam Down in the goblin encounter.

### Stage 5D. Class feat eligibility and maneuver review

- [x] Check skill requirements in both class feat pickers, including Athletics for Disarming Stance, Disarming Twist and Slam Down.
- [x] Check training for Disarm and test Slam Down with different weapons, sizes and hand requirements.
- [x] Withdraw reversible class actions and combat options on rebuild, including an active stance when its last source goes away. Count shared feats for each eligible class in the feature scan.

The feature scan counts shared feats for each eligible class but only once in the total. It now separates the 15 archetype feats included in the initial class count. The current scan finds effects on 429/599 class feats, 172/266 ancestry feats and 52/132 general and skill feats.

The Tools build and 658 tests passed. A rapier, greatsword and goblin fireteam spawner loaded during a 3m11s headless round. The client returned to the menu cleanly. The linter reported the same 262 unrelated errors.

### Stage 5E. Fighter level reset

- [x] Remove earned skill increases, weapon mastery, high-level saves and other Fighter feature benefits when a level 10 Fighter starts over. Preserve independent sources and allow earning the benefits again.
- [x] Keep separately granted proficiency ranks when changing class or heritage. Verify Warrior Android can regain its martial training.

The Tools build and 739 tests passed. An Android and Sprite spawned during a 3m06s headless round. The client returned to the menu cleanly. The linter reported the same 262 unrelated errors.

### Stage 5F. Daily Fighter choices and maneuvers

- [x] Prepare one eligible Fighter feat of level 8 or lower at level 9. Swap it at rest and keep it out of permanent prerequisites.
- [x] Let Lunge use a Strike or a weapon-supported Shove, Disarm or Trip.
- [x] Apply Blade Brake automatically to pushes, pulls and Reposition. Suppress follow-up movement when a Shove stops.

The Tools build and 753 tests passed. A goblin fireteam spawned in a 3m02s headless round. The linter reported 262 unrelated errors.

### Stage 5G. Review fixes

- [x] Clear an invalid Combat Flexibility plan at rest when its feat becomes permanent.
- [x] Require Athletics for Barreling Charge and move before striking. Check enemies in the path with one roll.

The Tools build and 770 tests passed. A goblin fireteam spawned in a 3m09s headless round. The linter reported 262 unrelated errors.

### Stage 5H. Weapon feats

- [x] Use Sleek Reposition to offer movement after a qualifying hit.
- [x] Let Assisting Shot help the next attack by another creature.
- [x] Offer Haft Striker Stance to Fighters, Rangers and Rogues.

The Tools build and all new tests passed. The wider suite passed 828 of 829 tests. Stage 5I covers the torch failure. A rat swarm and three weapons spawned during a 3m08s headless round. The linter reported 262 unrelated errors.

### Stage 5I. Weapon review fix

- [x] Give the goblin pyro torch holster slots. Handle weapons that inherit their sprite from a non-weapon parent in the generator.

The Tools build and all holster tests passed. The wider suite passed 868 of 869 tests. Stage 5J covers a random Barbarian test. A goblin pyro and its torch spawned during a 3m07s headless round. The linter reported 262 unrelated errors.

### Stage 5J. Supernatural Senses test fix

- [x] Replace the random sample with fixed rolls at the concealed and hidden thresholds, both calm and raging.

The Tools build and all 870 tests passed, including the torch and swarm checks. A goblin fireteam spawned in a 3m09s headless round.

### Stage 5K. Remaining Fighter feat prototypes

- [x] Use a thrown weapon for Rebounding Toss and check both attacks against the original penalty.
- [x] Support Dirty Trick with a melee weapon for Cheaters Always Prosper and test the optional drop.
- [x] Verify Fighter feat choices and temporary grants through level 10 across all listed prototypes.

The Tools build and 885 tests passed. A spear and greatsword spawned during a 3m06s headless round. The linter reported 262 unrelated errors.

### Stage 5L. Fighter review fixes

- [x] Enforce the Dirty Trick free-hand rule and its weapon exception before charging an action.
- [x] Apply the extra AC for Twin Parry and end the bonus when the grip is lost.
- [x] Apply the Combat Assessment critical bonus and target immunity.

The Tools build and 905 tests passed. A clan dagger, longsword and goblin fireteam spawned in a 3m02s headless round. The linter reported 262 unrelated errors.

### Stage 5M. Off-guard duration fix

- [x] Keep the longer off-guard duration when an unseen Strike overlaps Surprise Attack. Check different attackers independently.

The Tools build and 926 tests passed. A bandit and slinger spawned in a 3m10s headless round.

### Stage 5N. First attack and Surprise Attack

- [x] Keep the first-attacker rule and mark initiative bonuses TBA.
- [x] Check the attacking and defending Rogues, the six-second expiry and the 30-second quiet period.

The Tools build and 927 tests passed. A goblin fireteam spawned in a 3m03s headless round. The linter reported 262 unrelated errors.

### Stage 5O. Hidden attack review fixes

- [x] Keep the attacker hidden until the first Strike of Double Slice, Twin Feint and Vicious Swing.
- [x] Reveal Rebounding Toss and Galloping Launch like an ordinary throw. Check the first hit and action cost.

The Tools build and 930 tests passed. A spear, dagger and longsword spawned during a 3m00s headless round.

### Stage 5P. Wolf Stance

- [x] Give wolf jaws the Trip trait against flanked targets. Check the agile penalty and unarmed potency.
- [x] Test real flanking, losing the flank and ordinary off-guard effects.

The Tools build and 44 focused tests passed after restoring the default stats in the test fixture. A wider run had one language test failure and one skip. All 942 passed on rerun. A sickle and horsechopper spawned in a 3m08s headless round. The linter reported 262 unrelated errors.

### Stage 5Q. Wolf Stance review fixes

- [x] Require a proper grip before using a weapon to Trip. Keep ordinary free-hand Trip available in reach.
- [x] Apply the highest item bonus once across Athletics, maneuvers and weapon potency. Keep loose-grip penalties.
- [x] Read missing Dexterity as zero when updating armor for a partial creature stat block.
- [x] Match the speaker and channel in the language test, even when a server tip arrives.

The Tools build and 945 tests passed. A horsechopper and goblin fireteam spawned in a 3m02s headless round.

### Stage 5R. Flurry of Maneuvers

- [x] Offer the level 4 feat to Monks with expert Athletics. Keep ordinary Flurry of Blows available.
- [x] Replace either or both attacks with Grapple, Reposition, Shove or Trip. Charge one action and apply the normal attack penalty.
- [x] Check target changes, blocked movement, expiry, rebuilding and invalid attack choices.

The Tools build and 961 tests passed. A bandit and training dummy spawned during a 3m06s headless round. The linter reported 262 unrelated errors.

### Stage 5S. Early feat selection review fixes

- [x] Validate early class and ancestry picks on the server for saved characters and in-game level-ups.
- [x] Check class, level and duplicates. Keep valid choices, including Flurry of Maneuvers at level 4.

The Tools build and 971 tests passed. A single rat swarm spawned during a 3m10s headless round.

### Stage 5T. Topple the Titans

- [x] Offer the Exemplar a follow-up after a successful Trip against a larger enemy.
- [x] Compare the same Athletics result against nearby creatures. Check area, cost, cooldown and invalidation.

The Tools build and 111 of 112 focused tests passed. A skipped case failed in isolation at the 10-foot boundary. Stage 5U tracks the fix. A boar and sickle spawned during a 3m06s headless round. The linter reported 262 unrelated errors.

### Stage 5U. Topple area review fix

- [x] Use the shared emanation rules at the original fall location. Test the boundary, diagonal tiles, walls and distant enemies.

The Tools build, 126 focused tests and all 999 broader tests passed. A boar and sickle spawned during a 3m06s headless round.

### Stage 5V. Dastardly Dash

- [x] Grant the level 4 Swashbuckler feat. Offer Trip and allow Dirty Trick when known.
- [x] Check travel up to half Speed, interrupted movement, reach, action cost, Flourish and attack penalties.
- [x] Reproduce the stale Dirty Trick grant after switching from Rascal to Gymnast. Stage 5W tracks the fix.

The Tools build and 141 focused cases passed. All Dash checks passed. The wider run passed 1,037 of 1,039 cases. The skipped style test failed in isolation and the Barbarian damage test depended on a critical hit. A boar and horsechopper spawned in a 3m07s headless round. The linter reported 262 unrelated errors.

### Stage 5W. Swashbuckler rebuild and Barbarian test fixes

- [x] Retire obsolete style actions, feats, Panache benefits and bonuses. Preserve independent sources and verify switching back.
- [x] Make the Dragon Barbarian damage test check Agile Rage damage and fire resistance on any successful roll.

The Tools build, 175 focused tests and all 1,040 broader tests passed. One rat swarm spawned during a 3m09s headless round.

### Stage 5X. Dash movement reaction review fix

- [x] Keep Dastardly Dash a Stride while holding Walk, even just after a Step. Check reactions and prevent an extra action charge.

The Tools build, 75 focused tests and all 1,054 broader tests passed. A goblin commando and horsechopper spawned during a 3m08s headless round.

### Stage 5Y. Leading Dance

- [x] Offer the level 4 Swashbuckler feat with trained Performance and check against an adjacent enemy’s Will DC.
- [x] Let the player choose a destination after the roll. Check paired and solo movement, walls, reactions, Panache and critical failure.

The Tools build, 143 focused tests and all 1,075 broader tests passed. A goblin commando and longsword spawned in a 3m06s headless round. The linter reported 262 unrelated errors.

### Stage 5Z. Living Hair

- [x] Give the Witch’s Living Hair Trip and Disarm with Agile attack penalties, including when both hands are occupied.
- [x] Verify armament changes, stronger natural attacks, unarmed potency and precedence of held weapons.

The Tools build, 10 focused tests and 229 broader maneuver, form and rebuild tests passed on 28 December 2026. A headless client stayed in the local round for 3m45s with no errors. The hair itself was not used in that round.

### Class milestones

- [x] Start with Fighter. Build on a tested ancestry and background, use a maneuver in the goblin encounter and check each level-up choice through level 10.
- [ ] Reuse the maneuver and reaction work for other martial classes. Next cover spell and focus choices, then companions, summons and daily preparations. Test one representative class before extending each mechanic.
- [ ] Recheck each class below for missing choices, passives, actions and progression. Finish archetypes and Kineticist after the existing classes.

**Complete each class** when its supported choices through level 10 have working effects, the journal matches the character and rebuilding restores the correct grants.

- [ ] **Options through level 10.** Finish class features and feats through 10. The remaining choices and active abilities include advanced domain, bloodline and revelation spells, and the Mothfolk's level 9 feats. Finish Follow the Expert with regalia and the Thaumaturge's Intensify Vulnerability.

### Shared class mechanics

- [ ] Strikes that add a maneuver: the wolf's Knockdown choice.
- [ ] Two Strikes as one: Paired Shots, Split Shot, Devastating Spellstrike. Damage of two Strikes combined before resistance: Twin Takedown, Hunted Shot, Double Slice, Duo Dragon Kick, two ikon transcendences.
- [ ] Movement inside an action: Bashing Charge and Underhanded Assault (a path), Black Powder Boost, Tiger Stance's Step.
- [ ] Reactions that move: Defensive Swap, Exploit Blunder, Clever Gambit, Nimble Reprisal, Unimpeded Step, Divert Streamflow, Distant Waterbird's Poise, Intercept Attack's Step.
- [ ] New reaction triggers: misfortune (Turn Away Misfortune, Eat Fortune), a creature dying nearby (Portents of the Haruspex), a critical reaction Strike stopping the enemy (Disrupt Prey, Stand Still), a reaction Strike whose degree slows (Not So Fast). Notes first: Fake Out, Rune Ward, Divine Aegis.
- [ ] Reactions where the rules let the enemy choose always use its refusal (Iron Command, Glimpse of Redemption). Shield Block answers before lower-ranked damage reactions. NPCs never walk to avoid Reactive Strike. Reactive Strike, Shield Block and You're Next are still flags on `CFCombatOptionsComponent`.
- [ ] Drawing as part of an action: Brandishing Draw, Quick Bomber with a carried bomb, Call Implement, Call Wizardly Tools, Spirit Sheath.
- [ ] Parries and guards: Raise a Tome, Phalanx Formation; the improved bonus on Extravagant Parry; Elegant Buckler's panache.
- [ ] Familiars: abilities picked each day (two, more from Enhanced Familiar and its Glyph and Undead versions); what each kind adds (Alchemical, Glyph, Undead, Spirit and Leshy Familiar, Familiar's Language, Scatter Swarm, Leshy Familiar Secrets, the Witch's patron familiar, the Shaman practice, Pet). The Pet tab cannot pick a construct.
- [ ] Finish Companion's Cry, the Commander's Companion reaction after Command an Animal, and each animal's advanced maneuver once nimble or savage.
- [ ] Summoning: the other summon spells (Elemental, Construct, Fey, Undead and the rest), a choice of creature per rank, including new rank 4 and 5 creatures, Elemental Summons.
- [ ] Recall Knowledge inside other actions: the critical success bonuses, Combat Reading, Monster Warden, Observational Analysis's condition and +4, Strategic Assessment, Predictable, Breached Defenses. Lore skills that do not exist: Warfare, Undead, Esoteric, Bardic, Underworld. Recall Knowledge should pick its skill by the creature's traits.
- [ ] The start of a fight (`CFFightStartedEvent`, Strikes only so far): After You, Swaggering Initiative, Even the Odds, Favored Prey, Scout's Warning, Recognize Ambush, Moment of Clarity.
- [ ] Choices made each day: Oath of the Defender and of the Slayer, Favored Prey, Gadget Specialist, Munitions Crafter, Talisman Esoterica, the Animist's primary apparition, Flexible Studies' expert skill, Arcane Evolution's added spell. A new kind of daily pick needs a line in `CFDailyChoiceSystem.TakeBack`.
- [ ] Spellshapes left: Nonlethal Spell, Incriminating Spell, Elemental Defense, Knowledge of Shapes.
- [ ] Trap finding at master (+2, traps that need master), Seek the Hidden Glyphs. Haunt Ingenuity needs haunts.
- [ ] Options that need a game master, exploration or downtime: decide for each between a DM tool (`CFSceneSystem`), the world clock, or `TBA`. Glean Lore, That's Odd, the investigation feats and Pursue a Lead, Sacral Lord, Ritual Researcher, Undead Creator, Lie Detector.

### Class checklist

- [ ] **Alchemist:** advanced alchemy (daily infused items, the formula book), mutagens and the Mutagenist, poisons and the Toxicologist's injury poison, Powerful Alchemy (no item has a save), Smoke Bomb, Healing Bomb, Alchemical Shot, Clotting Elixirs, Invigorating Elixir, Soothing Vials, Fermenting Liquors, Numbing Spice Exhalation, Alchemical Assessment, Efficient Alchemy, Alchemical Discoveries, Alchemical Familiar. Quick Alchemy asks for no toolkit or free hand.
- [ ] **Animist:** the 40 or so apparition spells that do not exist; apparition spells from a higher slot; changing the primary apparition on Refocus; Lurker, Shepherd, Speaker and Stalker teach nothing yet.
- [ ] **Barbarian:** the bear, cat and frog's second attack and traits, no weapons while raging; choosing each Rage whether to change the damage type; ghost touch; the Giant's weapon Bulk; Superstition's anathema; Shake It Off's sickened; Moment of Clarity; Oversized Throw; Bashing Charge.
- [ ] **Bard:** Uplifting Overture, Directed Audience, In Tune, Courageous Advance, the Polymath's phantasmal minion, Multifarious Muse, Versatile Signature, Rallying Anthem's resistance.
- [ ] **Champion:** Blessed Armament's rune, the cause checked against the deity's side, Ongoing Selfishness, Security, Mercy for sickened, grabbed, paralyzed or fleeing, the oaths, Sanctified Soul.
- [ ] **Cleric:** Channel Smite, Restorative Strike, Divine Castigation (the Cleric's side is not recorded), Sacred Ground, Domain Acumen, Versatile Font's level 1 pick, Warpriest's Armor's later ranks, Whispering Quiet. The placeholder pantheon until the setting is written: edicts and anathema are not built.
- [ ] **Commander:** a folio and swapping tactics, a real Stride or Step for the squad, allies frightened when the banner is lost, Banner's Inspiration's new save, the banner on a companion's saddle.
- [ ] **Exemplar:** transcendences for six ikons (Bands of Imprisonment, Horn of Plenty, Skybearer's Belt, Victor's Wreath, Pelt of the Beast, Shadow Sheath), Fetching Bangles' aura, AC against ranged only, Twin Stars, Hurl at the Horizon, Only the Worthy. Vow of Mortal Defiance should add its die to the first hit a round.
- [ ] **Fighter** has 36/36 listed feats with effects. Battlefield Surveyor grants master Perception. Its initiative bonus stays TBA. Finish remaining actions, reactions and additional choices through 10.
- [ ] **Guardian:** Body Shield's resistance when hit anyway, Shoulder Check's critical failure. Not So Fast should slow by degree.
- [ ] **Gunslinger:** daily cleaning, capacity and repeating weapons, combination weapons for the Triggerbrand, Create a Diversion reload, Into the Fray's Stride, Energy Shot's energy, Fake Out, Munitions Crafter, Running Reload.
- [ ] **Inventor:** the construct's second attack, Projectile Launcher, Manual Dexterity, Gadget Specialist (gadgets as items), Advanced Design, Peerless Inventor, Reconfigure. Haphazard Repair asks for no kit.
- [ ] **Investigator:** the skill stratagem, Certain Stratagem, Athletic Strategist, Takedown Expert's nonlethal Strikes, Alchemical Sciences, Forensic Acumen, No Cause for Alarm.
- [ ] **Magus:** choosing the spell in a Spellstrike, counting it as two attacks, Spellstrike with a ranged weapon or firearm, Arcane Cascade's damage type and spell resistance, Resurgent Maelstrom, Unfurling Brocade, Volatile Spark, the study feats (Distracting, Shattering and Expansive Spellstrike, Exploding Bullet, Starlit Eyes, Heaven-Earth Encompassing Sleeves), Booming Blast, Running Recharge, Steady Spellcasting.
- [ ] **Monk:** Inner Upheaval's and Elemental Fist's energy choice, Harmonize Self curing an affliction, the monk weapon trait (Monastic Weaponry and its stances), the 11 missing stances, parts of Crane, Dragon, Tiger, Mountain, Cobra, Rushing Goat and Stumbling.
- [ ] **Necromancer:** Reach of the Dead, Death Speaker, Bone Speaker, Bony Barrage's second thrall, Dead Weight's slowed, Osteo Armaments falling apart when put down.
- [ ] **Oracle:** check the cursebound maximum against Player Core 2 page 129; Battle's weakness to spells, Bones hurt by both energies, Tempest's ranged penalty; Incendiary Aura; Life Link's shared damage; the rank 1 spells of four mysteries; Thousand Visions; Meddling Futures; Trance of Celerity.
- [ ] **Psychic:** telekinetic hand, message, distortion lens, Warp Space, Astral Tether, Telekinetic Rend's second burst, the rank 1 spells of three minds, Warp Step's teleport.
- [ ] **Ranger:** warden spells (Initiate Warden, Advanced Warden, Natural Conduit), being hard to track, Crossbow Ace, Running Reload.
- [ ] **Rogue:** Poison Weapon and its kin.
- [ ] **Runesmith:** Oljinex and Tilus invocations, most rune passives, the level 5 diacritics, etching on a creature, property rune formulas, Writing on the Wall, Rune-Singer's Performance for Crafting.
- [ ] **Sorcerer:** choosing between blood magic's two effects, Tentacular Limbs, Undeath's Blessing, other elements for Elemental, Hag's damage, gifts at levels 3 and 5, Anoint Ally, Blood Rising, Tap into Blood, Occult Evolution.
- [ ] **Summoner:** the Fey's gift spells, the Swarm, the Elemental's element, the rest of Dragon, the Ooze's immunities, the second agile attack, Act Together, Share Senses, runes and gear on an eidolon, one body per type, Magical Understudy, Vibration Sense, Meld into Eidolon, link spells.
- [ ] **Swashbuckler:** panache from Reposition, Opportune Riposte's Disarm, Stylish Tricks' slots, Twirling Throw, Goading Feint, Cheaters Always Prosper, One for All, Antagonize.
- [ ] **Thaumaturge:** Exploit Vulnerability's check (mortal weakness, personal antithesis), esoterica, the Lantern's toggle, exploration, Recall Knowledge and ethereal reveal, Ammunition Thaumaturgy, Paired Link, Dubious Knowledge.
- [ ] **Witch:** Phase Familiar, the gifts Flowing Script, Ongoing Misery, Stalking Night, Keen Senses, the lessons of the Elements and of Vengeance, greater and major lesson hexes, missing parts of five hexes, Cauldron.
- [ ] **Wizard:** the curriculum slot, Spell Blending, Spell Substitution, Staff Nexus, the Universalist's extra Drains, Linked Focus, Spell Protection Array, the bonded item as an object.
- [ ] **Archetypes:** the other 23 class dedications, and archetypes that are not classes (Medic, Sentinel). Class feat slots cannot take archetype feats. The sheet only shows the main casting entry.
- [ ] **Kineticist**, the one class left out.

## Monster templates (24 December 2026)

Design in `docs/superpowers/specs/2026-12-24-monster-templates-design.md`, plan in `docs/superpowers/plans/2026-12-24-monster-templates.md` (both under the git-ignored `docs/`).

- [x] A `monsterTemplate` prototype and `CFMonsterTemplateSystem`: templates stack and come off in any order, undoing only what they changed, Elite and Weak last, Hit Points keeping their share.
- [x] Elite and Weak are templates, with Monster Core's level edges; the encounter budget follows them (a weak level 1 counts as level -1).
- [x] `templates` on an encounter spawner; Air, Earth, Fire, Metal, Water, Wood, Zombie, Skeleton, Ghoul and Ghost; a tint, fade and glow per template; the admin verb and window; a guidebook page.
- [ ] TBA in the templates: element spells, the element languages but Petran, burrow, the ghoul's paralysis, Ghostly Passage, ghost touch and magical Strikes, weakness to axes, a mindless skeleton, versatile metal Strikes, a GM's choice of aquatic or a low-level air creature's flight.
- [ ] More templates: the ancestry ones (Elf, Dwarf, Goblin, ...), Vampire, Mummy, Shadow, Wight, Mythic.
- [ ] Next: versatile heritages that open their own ancestry feat lists for players (`!type:CFGrantAncestryFeats`), with Adopted Ancestry, Aiuvarin and Dromaar.

## Game Master panel — complete (24 December 2026)

- [x] A GM button on the top bar, for admins only, and the `gmpanel` command open the panel (design in `gm-panel-design.md`, plan in `gm-panel-plan.md`). Every player character down the left; the chosen one's sheet, read only; Edit build (ancestry, heritage, background, class, its options, deity and level 1 class feat: back to level 1 with every XP, a new body for a new ancestry); Spells (grant one); Give (XP to one or the party, coins); and the retraining requests with Approve and Decline. The server checks the Admin flag on every message and writes every change to the admin log. Nothing lasts past the round.

The final review's fix pass: the server applies only the fields the panel edits, the Edit tab takes its build from the panel's state and keeps an edit in progress, Apply is disabled with no change and asks twice, a dead character is refused, a new body keeps faction, Hero Points and party leadership and gets no second set of class items, a reset keeps Hero Points, and a class change keeps its skill and spell picks. The Tools build and all 41 `CFGameMaster` tests passed, and Release builds the server and client. The test project still fails Release on 57 errors in earlier test files. A headless client stayed connected to a local server for over 3 minutes with clean logs and no sandbox failure. The panel was not opened in that round.

Second pass, the same day: every list folds. The Sheet tab has a build summary under the sheet (ancestry and heritage, background, class and options, class features, feats, spells, languages), each section and each entry a fold with its rules text. The Spells tab lists known spells by rank and offers grants in one fold per rank, cantrips first. The Edit tab is five folds (Origin, Background, Class, Ability boosts, Spells) and now edits every level 1 pick: ancestry, background and free boosts, background and class skills, the ancestry feat and level 1 spells; a new ancestry drops an ancestry feat that does not fit and resets its boosts, and picking the ancestry a character already has keeps its sprite. The header has Approve and Decline for the chosen character's request, and the sheet a footer. The review minors were fixed: items a new body cannot take are named in the notice, the log names the GM's session and the request's real result, approvals show feat and skill names, `cfretrain` and a player joining or leaving refresh open panels, `cf-gm-edited` names the new class and says nothing about levels at level 1, coin fields cannot overflow, `gmpanel` forgets closed windows, the client no longer echoes a close, and a message with no build is ignored. All 52 `CFGameMaster` tests passed, and Release builds the server and client.

- [ ] A new body has its ancestry's default look: markings and colours are not carried over (decided: a new ancestry looks different). Pickers are drop-downs, without the lobby's descriptions.
- [ ] Open the panel in a real client and swap an ancestry by hand: the sprite swap is only fully checked there.

## Reactive liquids and surfaces (28 December 2026)

Design in `docs/superpowers/specs/2026-12-28-reactive-surfaces-design.md` (git-ignored). Surfaces hurt everyone, party and PvP or not.

- [x] Step 1: one reagent per liquid (`Reagents/surfaces.yml`), one way for every flask to break and spill (`CFShatter`), all potions and elixirs work when thrown, water washes acid and poison away, and a spell takes only its own liquid out of a puddle. Tests: `CFSharedLiquidTest`.
- [x] Step 2: `CFSurfaceReactionSystem`. Fire burns grease, oil and alchemist's fire and thaws ice; cold freezes water and blood for a minute and puts fire out; electricity runs through touching pools for 12 seconds; acid, poison, fire and shock hurt whoever steps in and every 6 seconds; ice and grease trip runners; creatures bleed on the floor. Tests: `CFSurfaceReactionTest`.
- [ ] Surfaces, when next touched: feats that ignore or steady on ice and grease do not count for surfaces; an energy a caster swaps in only reaches tiles with a creature on them; a miss with an elemental bolt does not touch the floor; a torch or a hearth lights nothing.
- [x] Step 3: Acid Flask, Frost Vial, Blight Bomb, Dread Ampoule and Glue Bomb (lesser, from Archives of Nethys), and our own flasks of grease, caustic brine and mysterious sludge, with brews, prices and Quick Alchemy. Poison flashes and sludge blows up in fire, blood puts fires out, frozen blood thaws to water, ice halves Speed, and a bomb changes every tile it splashes. Tests: `CFBombTest`.
- [x] Step 4: poison breaths are gas that fire flashes through and cold turns to poison on the floor, where it mixes as any puddle. Steam from boiling water, smoke from the Smoke Ball (lesser), and Wet: double damage from a cold environment until dried by a fireplace or Prestidigitation. Tests: `CFGasTest`.
- [ ] Gases, when next touched: a brew that is itself a gas, the Alchemist's Smoke Bomb feat, monsters that avoid a burning cloud.

### Alchemy on shared reagents

Design in `docs/superpowers/specs/2026-12-28-alchemy-reagents-design.md` (git-ignored). Anyone can brew anywhere; a cauldron is only steadier (the user, 28 December 2026).

- [x] Herbs and monster parts refine into essences; all 25 potions, elixirs, poisons and bombs are reactions; vials bottle from pots and puddles; healing puddles work on whoever steps in.
- [x] Refining and imbuing weapons and armor with monster parts at the workbench (`CFMonsterGearSystem`, 28 December 2026): levels 1 to 10, might and technique of five energies, bane, armor wards, salvage. Runes or parts on an item, never both. Design in `docs/superpowers/specs/2026-12-28-monster-gear-design.md` (git-ignored). Tests: `CFMonsterGearTest`, `CFMonsterGearBenchTest`.
- [ ] Monster gear, next: shields, Perception and skill items, the magic path, sonic, mental, void, vitality and force powers, the rest of the book's properties, a look on the weapon.
- [x] Alchemical Crafting and Magical Crafting: mixing that kind of brew outside a cauldron never bursts and spoils a sixth, not a third.
- [ ] Mopping up a cantrip's acid, or a condensed poison breath, gives free essence.

## Tick cost (29 December 2026)

Measured with `CFHeroBrawlStressTest` (`ai-testing.md`, "Finding what a tick costs").

- [x] Bounded creature queries and sight lines (`Content.Shared/_CF/Algorithms/`), used by cover, areas, auras, Tumble Through, aim assist, Hide and GOAP's senses.
- [x] `TieredCompilationQuickJitForLoops` is off for the server (`Content.Server.csproj`, and `ServerPackaging.cs` for a packaged one, which runs on `Robust.Server`'s settings): the runtime recompiled long loops in the middle of a tick, 15 to 30 ms at a time. Starting a server and client pair takes 0 to 3 seconds longer in 28.
- [ ] Check a packaged server's `Robust.Server.runtimeconfig.json` has `QuickJitForLoops: false`, and play a round on it.
- [x] A tick has only so many thinks to give (`CFGOAPDriverSystem.ThinksThisTick`, see One think in `goap.md`), so a group alerted together no longer thinks on one tick. In `CFGOAPStressTest` fights, thinking's p95 went from 0.71 to 0.52 ms at 30 mobs, 1.52 to 1.27 at 60 and 4.6 to 3.8 at 100, with the same average and the same damage dealt. With the brawl's 6 monsters there is seldom more than one think on a tick, so little changed there.
- [ ] One think costs 0.4 ms for the brawl's monsters (owlbear, goblin pyro, wolves) against 0.15 ms for a kobold warrior. Find which sensor or tactic it is with `ProfManager` zones inside `Think`.
- [ ] About 60 engine range lookups are left, on events and not each tick: `CFReactionSystem`, Commander tactics, society sensors. `CFLightSystem` still casts engine rays. Left on purpose (the user, 29 December 2026).
- Tried and not used: walking grid tiles for sight lines (Amanatides and Woo). No faster than the tree walk (0.9 to 2.2 against 1.1 to 1.7 microseconds), and wrong on 10 to 16% of lines in the Sky Castle, where windows, doors and fences fill only an edge of their tile. A cache of cover per creature: cover is asked about one attacker at a time, about 5 times a tick at 3 microseconds.

## Auras (29 December 2026)

Asked for by the user after an audit of auras, areas and feats. Only the aura part was taken on.

- [x] Every effect in an aura is an entry with an id, so one source's effects can be taken away (`CFAuraSystem.Remove`) and one can end by itself. A new composition takes the last one's effects out of the aura.
- [x] One lookup for each check of an aura, as wide as its widest working effect, and each creature's side worked out once. Before, each size and each side had a lookup of its own.
- [x] Borders by side: blue for what helps allies, red for what works on enemies, the red one drawn just inside where both are one size.
- [x] `onEnter`, `onLeave` and `pulse` effect lists on an aura effect, with `immunitySeconds`, `needsSight` and `ring`. The white dragon's Frightful Presence is such an effect, and its own loop is gone.
- [x] Bless and Bane stay round their caster for a minute. An enemy rolls against Bane once for one casting.
- [ ] A rebuild or a retraining never takes an aura feat's effects away: only the reset to level 1 does, by removing the whole component. `Remove` with the grant's source is there for it.
- [ ] A counteract aimed at someone inside a Bless or a Bane frees only that creature. Aim at the caster to end the spell.
- [ ] No ground zone uses the aura yet. Grease, gas and surfaces stay on tiles, which stop at walls and react to fire and cold.
- [ ] From the same audit, not started: the 223 flags of `CFCombatOptionsComponent` as one set, one list of what an action needs shared by Strike actions, effect actions, reactions and stances, and a look at each of the 50 or so places a d20 is rolled directly.

The Tools build passed, and Release builds the server and client. All 30 aura, composition, white dragon and counteract tests passed, and 268 of 272 in two wider runs; the four others are the two `CFEffectPipelineTest` cases already under Known bugs, counted in each run. A headless client loaded with sandboxing on and joined a local server with no sandbox failure.

## Airship hulls (31 December 2026)

- [x] Airships have a wooden hull under the deck that turns with the ship and the camera: a V keel on narrow ships, round to flat on wide ones, and a rounded wood edge. New `CFFloorShipDeck` tile, laid on the three saved airships. A setting on the Graphics tab turns the hull off. Tests: `CFShipHullShapeTest`, `CFShipHullTest`.
- [ ] Wings can still show a stray pixel of another floor along their seams as a ship turns, as any turned floor can.

Looked at in a real client: turning seen from a still dock, the camera turning aboard, landed, a level change, a hole in the deck. Four turning ships cost 0.11 ms a frame at 60 frames a second.

## Later work

Keep the five stages above first. Pull in spells, items, encounter or AI fixes as needed for a specific feature.

### Spells and magic

- [ ] **More spells.** Fill the catalog through rank 5. First the ones options name: Mending, Knock, Ghostly Weapon, Gentle Breeze, Safe Passage, Telekinetic Hand, Message, Illusory Disguise, Ghost Sound, Phantasmal Minion, Mindlink, Thoughtful Gift, and the Animist apparitions' list (Acid Grip, Aqueous Orb, Create Food, Enthrall, Hypnotize, Mist, Wall of Wind, Wall of Thorns and the rest).
- [ ] **Shapes the effect pipeline cannot do:** walls, teleports, illusions an NPC reacts to.
- [x] **Auras that follow the caster for a minute:** Bless and Bane stay round their caster for a minute (`followsSeconds`, 29 December 2026). See Auras below.
- [ ] **Sustained spells that are still one cast:** Calm, Forbidding Ward, Figment, Prestidigitation (give each `sustained: true`).
- [ ] **Compare each spell with its text:** ranges, targets, damage and durations have not been checked (areas were). Teach `feature_scan.py` about Animal Form and Prestidigitation.
- [ ] **Focus spells missing:** the Champion's two-action versions, domains past our 21, Ranger warden spells, Summoner link spells. Missing parts: Lay on Hands and Touch of the Void on undead, Embodiment of Battle, River Carving Mountains, Trickster's Mirrors, Devouring Dark Form, Darkened Forest Form's bite, Gift of the Anemos, Crown of Prophets, Protect Companion, Boost Eidolon, Protector Tree's soaking.
- [ ] **Innate spells per day.** A ranked spell from `CFGrantSpell` is at will.
- [ ] **Counteracting** cannot end asleep, paralyzed, sickened, darkvision, resistances, quickened or slowed, and does not suppress magic items.
- [ ] **Battle forms:** the form's own damage bonus in place of Strength, more than one attack, frog, shark and snake, climb and swim Speeds, Athletics +9, a pest's skills, real sprites for each form.
- [ ] **Command, Figment, Sigil:** a commanded player only sees the order; Figment has no sound mode and no NPC reacts; Sigil cannot go on a creature or be hidden.
- [ ] **Rituals.**
- [ ] **Scrolls, talismans, staves and wands** as items (Scroll Thaumaturgy, Striker's Scroll, Talisman Esoterica, the Wand implement, CP14's ice bow, the Noble Branch's staves). Wands and staves are in: `CFSpellItem`.

### Items

Follow the [magic item plan](magic-items.md) for the level 10 catalog. The first batch adds 13 potions and the Stone of Encouragement as rare adventure treasure.

- [x] Sending Stone: worn in the ear, `;` to every stone and `:p` to the party, 10 gp (28 December 2026).
- [ ] Finish the potion catalog by family, including temporary flight, Oak and utility effects. Record any differences from the printed rules.
- [x] The GM shopping list, first batch (29 December 2026): 54 of its 105 magic items, some 80 with their grades: worn and held bonuses, extradimensional bags, thrown beads, figurines, sturdy shields, an Immovable Rod and two curses. Tests: `CFMagicItemsTest`.
- [x] Showcases in village shops and on the hand-made adventure maps hold magic items, and cabinets, closets, shelves, coffins and chests in generated sites are no longer empty (29 December 2026). Tests: `CFSiteTreasureTest`.
- [x] Wands, staves and cantrip decks (29 December 2026): 25 wands, 10 staves and 4 decks that pay for their own spells, and the spells Tailwind, False Vitality and Darkness. Tests: `CFSpellItemTest`. The Tools and Release builds passed, and 2,464 of 2,466 tests in the wider runs; the other two are under Known bugs. A headless client stayed in the local round for 3m23s with clean logs, and the linter reported the usual 264 errors.
- [x] Reactions and shield effects from gear (29 December 2026): Bracers of Missile Deflection, Bands of Force, Ring of Counterspells, Spellguard Shield, Forge Warden, Spined Shield, Backfire Mantle, Fighter's Fork, Retribution Axe, and the plain greataxe. Tests: `CFGearReactionTest`. The Tools and Release builds passed, and 2,318 of 2,322 tests in the wider runs: three are under Known bugs, and the fourth missed on a natural 1 and is fixed. A headless client stayed in the local round for 3m23s with clean logs, and the linter reported the usual 264 errors.
- [x] Movement from gear (29 December 2026): Winged Sandals, Cloak of the Bat, Slippers of Spider Climbing, Boots of Free Running, Charlatan's Cape. Tests: `CFMovementGearTest`, `CFBorrowedWingsTest`. The Tools and Release builds passed, and 4,099 of 4,105 tests in the wider runs: five are under Known bugs, and the sixth was a client font error that did not come back. A headless client stayed in the local round for 3m23s with clean logs, and the linter reported the usual 264 errors.
- [x] Small items and the GM Core gaps (29 December 2026): 68 entities, among them the Rope of Climbing, Insistent Door Knocker, Retrieval Belt, Shadow Signet, Handwraps, seven kinds of staff and three magic suits of armor. Tests: `CFSmallMagicTest`. The Tools and Release builds passed, and 4,121 of 4,125 tests in the wider runs; the other four are under Known bugs. A headless client stayed in the local round for 3m23s with all 68 spawned and clean logs, and the linter reported the usual 264 errors.
- [ ] The other 15 of the list, by the system each needs: [magic-items-plan.md](magic-items-plan.md). Next spellhearts.
- [x] Runes (30 December 2026): 71 rune items for weapons, armor, shields, clothes, shoes and clan daggers, from the books we have the notice of. Tests: `CFPropertyRuneTest`. The Tools and Release builds passed, and 4,139 of 4,143 tests in the wide run; the other four are under Known bugs. A headless client stayed in the local round for 3m23s with the runes spawned and clean logs, and the linter reported the usual 264 errors.
- [x] Potions and oils (30 December 2026): 34 potions, the potion patch and 21 oils, brewed from the shared essences, from the books we have the notice of. Tests: `CFDraughtTest`. The Tools and Release builds passed, and 4,164 of 4,169 tests in the wide run: four are under Known bugs, and the fifth, a companion test now listed there too, passed six times in six afterwards. A headless client stayed in the local round for 3m23s with clean logs, and the linter reported the usual 264 errors.
- [ ] Every other PF2e magic item of level 0 to 10 (the user, 29 December 2026): 1,432 pages, by book in [the catalogue](magic-items-catalog.md), which `.agent/port-scripts/magic_catalog.py` writes. The order is in the plan. Next magical ammunition.
- [ ] The Rope of Climbing comes from the Advanced Player's Guide, whose Section 15 line we have not found. Add it to `licenses/OGL.md` and `OpenGameLicense.xml` before a release, or take the rope out.
- [ ] The Belt of Good Health comes from the Beginner Box, whose ORC notice we have not found. Add it to `licenses/ORC.md` and `LicenseOrc.xml` before a release, or take the belt out.
- [ ] The Boots of Free Running come from Lost Omens Firebrands (OGL), whose Section 15 line we have not found. Add it to `licenses/OGL.md` and `OpenGameLicense.xml` before a release, or take the boots out.
- [ ] Ring slots and investment (limit 10). Rings share the glove slot until then.
- [ ] Precious materials (cold iron, silver, adamantine) and the weaknesses they set off.
- [ ] Missing weapons: khopesh, mambele, advanced weapons, the monk trait, combination and capacity firearms, a one-handed ranged weapon. The flail and war flail have no art, formula or recipe.
- [ ] Alchemy: higher grades of each item, a bomb used in melee that breaks and splashes, bombs' larger splash on a critical hit.
- [ ] Adventuring gear with rules: rope, climbing kit, caltrops, and the items the premade heroes lack (scrolls, other toolkits, the gauntlet, dread ampoule, acid flasks, bowling stones, a commander's banner as an item).
- [ ] Snares: Snare Setter and Snare Genius on `CFTrapLayerSystem`.
- [ ] Bulk: coins weigh nothing (1,000 are 1 Bulk), a stack counts as one item, loose arrows weigh nothing, a worn backpack's first 2 Bulk are not free. A stock `Ginormous` item with no `CFBulk` counts 3.
- [ ] Treasure by level outside generated sites.

### Hazards and encounters

- [ ] **Complex hazards with routines, resetting traps, area traps, haunts.**
- [x] Every Adventurer starts in the `Adventurers` party, so encounters and XP go by the airship crew instead (29 December 2026, `CFCrewComponent`). The planet below the castle stays built for four.
- [ ] Fixed groups placed by `CFEncounterSpawner` on hand-made maps (`GhoulAndItsDead`, `SkeletalPatrol`) have no budget.
- [ ] The castle's planet below builds each crypt floor one level harder for a party of four, unpaced (the user kept it so). Revisit if it kills parties.

### Modes of play

- [ ] The influence rules for complex social encounters. NPC attitudes already work for shopkeepers and tribes.
- [ ] Exploration activities: decide what is left of Search, Scout, Avoid Notice and Defend.
- [ ] Downtime activities and retraining.

- [ ] **Retraining.** Extend GM-approved changes beyond skill increases and simple general and skill feats. Track removal of more complex actions, spells, equipment, proficiencies and permanent bonuses before allowing those changes.

## The game around the rules

### World, adventures and quests

- [ ] Place on the Sky Castle in `mapping`: a Phylactery, docks on the quays and saved airships, the Villain's own spawn point, a quest board.
- [ ] The berths' ships did not appear in a played round, though `CFSkyCastleTest` moors them. Look for `Airship berth` in the server log.
- [ ] Sky asteroids, and building a site on a map that is not a planet.
- [ ] Generated sites: hand-mapped rooms (`CFDungeonPrefab`, `CFCryptPrefab`), monsters following between floors, sealing the core until the last fight falls, forks on the ground in a mega dungeon, more bosses. The room dresser can block a small room's only doorway with a bed. The catalog's 5×3 and 3×3 room blocks never fit; the `Stairwell` room kind is in no building; procedural ladders rarely come up.
- [ ] The planet below: monsters outside sites, a sign of a region's level. The ring borders and site mix are guesses. Its ground's roof grows with every region players change; past about 150 changed regions it would be too large to send.
- [x] Quest hints (29 December 2026): Seek leaves footprints toward the next quest thing, mysteries are five readable clue papers laid from the entrance, and signs lie round quest things. The papers are handwritten on pages of their own (`paperLook`), and the contract has a torn, dashed sheet.
- [x] Loose papers (29 December 2026): six handwritten finds with sketches, stains and seals lie in site rooms. They lead nowhere.
- [ ] Quests: chosen by party level, expiring, an open one swapped; a lost parcel handed over again; things left behind when a quest is given up; the ward cannot be repaired; an escorted person who falls is not carried.
- [ ] Airships: a cooldown, sound and animation for climbing; where a landing hull would come down; a ship coming home arrives on the island's level whatever it left from; the level arrows show on stock shuttle consoles too.
- [ ] Docks: an opening animation, a recipe, bolts.
- [ ] Floors that break: progress shown, planks dropped, GOAP knowing a hole is dangerous, one tile at a time per player, stone floors.

### Crafting, economy and CP14

- [ ] Workbenches: batches of consumables, repairing items, reverse-engineering formulas, structures still on the stock construction menu. Tanner, cooking and furnace bench views. CP14's 68 unported recipe results (clothing, bags, vials, other crossbolts, keys and lock items, the pipe, the wrench), so the Clothing, Bags and Alchemy handbooks teach little.
- [ ] Cosmetic pieces: weapon slots (guard, grip, inlay) wait for art drawn for our sprites; pieces in the lobby shop; materials and Battlezoo parts (a design of their own, since they change numbers).
- [ ] Locks: portable lock items, repairing a broken toolkit, improvised picks.
- [ ] Prices for what the trade goods compendium does not cover (mithril, scrap, dyes, shards, dirt, compost, wheat, floor tiles, carpet, tableware, books: the list is in `trade_prices.py`). Coins as monster loot.
- [ ] Food: an apple tree, sandwiches, bread burning, a furnace cooking unlike a bonfire, monster toxins, pipes, chromium jelly.
- [ ] Monster parts: merged stacks drift in worth; humanoids give generic parts.
- [ ] Gathering: tools of their own (woodcutter's axe, pickaxe), dirt and snow walls with a shovel, progress shown.
- [ ] A merchant's prices are not on the counter.

### Characters, parties and companions

- [ ] Parties: handing over leadership, disbanding, a key for the menu, Hit Points on a card, your own PvP on the HUD. A helpful effect that reads `!CanHarm` counts every player with PvP off as an ally.
- [ ] Befriending a monster: `JoinWith` exists, nothing calls it, and its brain keeps its own goals.
- [ ] A Villain can be invited and can invite. The Villain is a job, not a stock antagonist (no preference, mind role or round-end summary).
- [ ] Companions: a recalled one ignores enemies on the way back; its place behind the master only follows walking; one with a player in it gets nothing from pointing; a way to hire the cleric companion; the harness has no slot; what a pet wore is lost if its body was deleted with the world it lay in, or as a construct is folded.
- [x] Call companion (1 January 2027): a button beside the temperature icons brings back a lost or dead pet for a Focus Point, and lets a player choose the pet a later level gives. The Pet feat at level 3 gives its familiar. Tests: `CFCallCompanionTest`, `CFCallCompanionPickerTest`.
- [ ] Long rest leaves conditions, Battle Medicine immunity and other daily limits alone.
- [ ] Resurrection Gem: the week's +1 and afterlife change on a critical success, its heightened versions, the gem in the lobby shop.
- [ ] Phylactery: an organ a feat swapped stays swapped after a reset; no admin command for vaults; two servers on one database could race.
- [ ] Languages: one line in another language by a chat prefix, languages understood but not spoken, translators, radio (it hears the real words).
- [ ] Drop the wallet too when an SSD body is released.

### Interface

- [x] Three picture themes in the options (29 December 2026): Hearthwood with gold frames (the default), Royal blue and Journal, cut from UI assets pack 2.
- [x] A slider for how see-through the HUD and guidebook are, and slots in the theme's own colour (29 December 2026).
- [x] Every window follows that slider, not only the HUD and guidebook, and the HUD, windows, chat and lobby all start at 85% (31 December 2026). Tests: `CFStyleThemeTest`.
- [x] HUD themes work, and ours and our layout are named CarpFinder (1 January 2027). New players start with both. Default is vanilla SS14, with hit points and actions over the hands. Tests: `CFHudThemeTest`, `CFSideHudTest`.
- [ ] The inventory button at the bottom left is an empty box under the CarpFinder HUD theme: `SlotGlyphs` has no `toggle`.
- [x] Three HUD layouts down the left side, beside Default and Separated (31 December 2026): The Rack, Full View and Two Sides, with worn gear that folds away. The body's alerts are a grid two wide on every layout. With the UI scale on Automatic, a screen lower than 900 pixels gets 75%. Each tab is a grid of slots with the number keys on it, and The Rack's hotbar fills its Basic tab. Tests: `CFSideHudTest`, `CFSmallScreenScaleTest`. Designs: https://www.figma.com/design/bJFXXezus0I36bUFxjy5sA
- [x] A Log in the chat, after Baldur's Gate 3 (31 December 2026): two buttons above the chat, Chat and Log. The Log has every roll, damage, healing and fall players are part of. Tests: `CFRollLogTest`.
- [x] The Log hides monsters' AC, DCs and modifiers, and says which bonus or penalty changed a result (31 December 2026), after Foundry's "PF2e Modifiers Matter". Tests: `CFRollFactorsTest`, `CFRollLogTest`.
- [ ] The Log, when next touched: what changed a check rolled once against several creatures, or an escape, a dispel or another check outside the shared rolls; where a modifier comes from (proficiency, bonuses, the attack penalty), and the checks that roll their own d20 without it, such as noticing a trap, Topple the Titans and the Resurrection Gem.
- [ ] Separated leaves a black strip beside its chat on a wide screen.
- [ ] Journal: tree and fold arrows, and check box outlines, are white on cream.
- [ ] Common tab icons are stock placeholders (Grapple, Feint, Aid, Recall Knowledge). Throw, Stride, Reposition and Sneak have no button.
- [ ] Deck section widths are saved for the deck, not per character. Custom / Passives only holds the hotbar. The keys follow the chosen tab while the deck is shut.
- [ ] A visible raised shield (the riot shield has no raised sprite).
- [ ] Sprites: the longbow and shortbow share one bow; the sling has no sprite or ammunition of its own; only the spear flies point first (the dagger, hatchet, light hammer and dart need a `ThrowingAngle`); a spear bounces off walls.
- [ ] Areas that draw nothing on the floor: the two bombs' splash, Heal and Harm's emanation, Directed Channel's cone (`CFAreaFill` on a mode).
- [ ] Starlight's lighting and screen effects (tonemap, bloom, vignette, light bounce, colour grading, graphics presets), run once on the top z-level pass. Pinned windows and key badges on the top bar.
- [ ] Guidebook: art for class cards, a list of monsters.
- [ ] A door frame left by a mirrored door is the plain one.

### AI


- [ ] Influence layers: nothing paints `Threat`; spells and doors make no noise; scent crossing to a linked level; a debug overlay for layers and behaviours.
- [ ] Scent: older or fainter trails for trackers, Cover Tracks lowering intensity, following a trail through a door (`FollowScent` never opens one), `Investigate` never Seeking.
- [ ] Levels: monsters using ladders and holes, corner stairs as ways, a companion climbing down a ladder without falling.
- [ ] Fleeing: a routed creature that can still see its enemy never hides; the trapper flees past its warriors and not toward its traps.
- [ ] Obstacles: swings at obstacles ignore `discipline`; a kobold alone gives up on glass; the locked door is reached 33 runs in 40 (`ai-testing.md`).
- [ ] Encounters: group memory lives on the spawner; `CFEncounterSpawner` shows to players (it should show to aghosts and DMs only); `Shoot` is not weighed against the multiple attack penalty; a ghost leader cannot call its warriors back; the trapper does not pick its crossbow up again.
- [ ] NPCs that cannot stand crawl away. NPCs avoid known traps through `Threat`.
- [ ] Tribes: tribute handed or thrown, sleeping in beds, a cook moving cookers, cleaning burnt dishes, gathering plates, builders building more than seedbeds, a cave camp's plants needing light, building a fire where there is none.
- [ ] The feelers and safety circle do not see empty tiles at a bridge's edge.
- [ ] Performance: a purpose-built AI test map, the stress test on an open map, more steering speedups (`ai-testing.md`), spreading a large flow field over ticks.
- [ ] Remove the GOAP decision log once the AI has settled (`goap.md` lists the steps). Stock `NpcFactionMember` and the stock melee loop stay for stock mobs.

## Other rule shortcuts to fix when touched

- [ ] A bonus against a trait on attacks and AC reads the creature's traits only, not the weapon's or spell's.
- [ ] `CFDcSource.Item` needs an item level.
- [ ] Ask the Bones is a Recall Knowledge bonus, not a reroll.

Code housekeeping, also when next touched:

- [ ] Pets' damage types are strings (`CFPetPrototype.Damage`); spells and weapons use `ProtoId<CFDamageTypePrototype>`.
- [ ] 16 `_CF` systems subscribe in `Initialize()` instead of with attributes. Convert one at a time.
- [ ] The port scripts `world.py` and `finish.py` stop at a guard, since items were sorted into Pathfinder categories; `lint.sh` has a hard-coded path. Fix them before running them again.
- [ ] Before release, check the harvest values, refining costs and acid and bane powers against Battlezoo Bestiary (Pathfinder, Remastered), the edition we credit since 28 December 2026. Keep Kris's (trade goods) and eshhhed's (z-levels) permissions in writing.
- [ ] The YAML linter reports about 260 errors, nearly all stock `GuideHelp` naming deleted guides; `CFMobShadow` has a null `damageType`; `scent.yml` sets `icon` and `iconOn` on `Action`.

## Emotes (30 December 2026)

- [x] Starlight's chat emotes for everyone, Weh and Hew made usable, and Gestures on the wheel. Tests: `CFEmoteTest`.
- [ ] Starlight's pop-up bubble emotes over the head.

## Known bugs

Tests that fail now and then. A `Skipped` with "Test was dirty-disposed" is a failure (`ss14rules.md`).

- Stock `TestAntagGhostRoles("ParadoxCloneSpawn")` and `TestEventScheduler("ParadoxCloneSpawn")` always fail. The event is never used here.
- `CFNewArtTest.SwappedSheetsMatchTheEngineNumbering` always fails (29 December 2026): `Walls/cave_stone.rsi` has no corner state files under the names it looks for.
- A player on an old laptop (i5-4200U, Intel HD 4400) freezes for about 15 seconds as the lobby opens. Decoding the lobby music (1 second on a fast computer) and building the character editor (half a second, no longer done on joining) explain part of it. Their next log's `cf.freeze` lines say the rest.
- `CFRecallExamineTest.TheExamineRequestRollsRecall` fails whenever it runs after other tests, and passes alone (31 December 2026).
- `CFManeuverTest.TripKnocksProneAndACriticalFailureDropsTheTripper` fails on a natural 20, 1 run in 20: force the roll.
- An adventure rift's generated map (`CFAdventureSiteSystem.Open`) is never deleted within a round.
- `CFEffectPipelineTest.WillSaveAppliesConditionByDegree` always fails: it expects the legacy Fear (frightened 2 on a critical failure); the remaster's is 3. Update the test.
- `CFJuvenileHornedDragonTest.WhileItRechargesItOnlyGoesForWhatComesClose(2)` always fails: at 2 tiles the lair keeper already counts the hero in reach and Strikes without closing.
- `CFEffectPipelineTest.BurstHitsAroundThePoint` always fails.
- `CFGOAPMazeTest.ItDoesNotDitherAtTheEdgeOfItsRange` failed once in a wide run (30 December 2026), 1 cm past its range, and passed three times alone.
- The owlbear test `TheOwlbearFollowsUpAStair` always fails (28 December 2026): it does not reach the upper level in 15 seconds.
- `CFQuestVoyageSpotTest.EveryKindOfWorldPlacesItsQuestsOnKeptGround("PinewoodRidges")` fails about one run in two: its dire wolves move while the world builds.
- `CFGOAPObstacleTest.PatienceDependsOnThePersonality` fails about half the time: the mob's `Obstacle` is another entity, or null.
- `CFGOAPSocietyTest.AHungryTribeHuntsAPigAndEatsIt` fails about half the time: the pig is killed, but the tribe does not find the carcass as food.
- `ItBreaksGlassAndClimbsThroughTheFrame` and `CFHazardTest.SteppingOnItSetsItOff` fail now and then in full runs; the messages were not caught.
- `CFBarbarianTest.ADragonsRageDamageIsItsOwnType` fails about 1 run in 8 with its class.
- `CFMonsterGhostRoleTest.DeadMonsterLeavesTheMenu` failed once in a run of 555. Another run failed during setup in the client font cache with a duplicate glyph key. Retry the group with `-- NUnit.NumberOfTestWorkers=1` if that happens.
- `CFMegaDungeonTest.TheMouthStandsAtTheTrailsEndAndClearsNothing` (seeds 7 and 19) fails now and then, on its own too: once in three runs a spike trap stood where the mouth keeps clear (29 December 2026).
- `CFCompanionBehaviourTest.AGivenUpFoeThatComesAtTheMasterIsFoughtAgain` failed once in a wide run (30 December 2026) and passed six times in six after it; the message was not caught.
- `CFNecromancerTest.MasteryHurtsEnemiesAndInvertHarmHealsAllies` failed once in a full run.
- The outcome of a roll can still change `CFCriticalSpecializationTest.ACriticalStrikeAppliesIt` and `CFSummonerTest.RangedCombatantShootsFromAfar`. Fix by forcing the roll.
- `CFProneTest.NpcWithNoRoomKeepsTryingToStand` and `NpcStandsOnceItHasAnAction`: a stand-up attempt touches a mob being deleted. Left alone; only stock NPCs.
- Stock `ConstructionPrototypeTest.ConstructionComponentValid` fails: every `CFCraneBarrel*` names a node `CFWoodenBarrel` its graph lacks. Stock `MaterialArbitrageTest.NoMaterialArbitrage` fails on a construction graph node that cannot be reached.
- These fail the same before and after the upstream merge of 28 December 2026, so they do not point at it: `NoSavedPostMapInitTest` for eight `_CF` maps (Sky Castle, Dragon Dungeon and Dragon Run among them), `NonGameMapsLoadableTest` for `OldSkyCastle` and `TestMaps/_CF/SkyCastle`, `GameMapsLoadableTest("Dev")`, `UninitializedSaveTest`, both `PrototypeTests` (a missing guide, `Service`), `JobTest.StartRoundTest`, `GhostRoleTests.TakeRoleAndReturn`, `TestBaseTurfRecursion`, and the suicide, chasm, hand, cargo bounty, alert, fill level and label tests of stock.

## Decided

Standing decisions, so they are not asked again.

- Keep real-time combat. The first attacker starts the fight after 30 seconds of quiet. Initiative bonuses stay TBA.

- The lobby builds level 1; later levels are picked in play on the Level Up tab.
- Unfinished options are marked `TBA` in the builder, not hidden.
- A spell with options (action count, mode, energy) asks on the action wheel (`CFModeChoice`).
- Sustained spells keep themselves going for a minute with no input; only Dispel Magic ends one early.
- Reactions are automatic and only fire when they change the outcome.
- Flying is over open sky, chasms and holes; open sky is a fall into the void.
- PF2e imports stop at level 10, including spell ranks through 5. Use a plain white placeholder when no suitable art exists.
- Burrowing is a same-level sprite effect. Swimming uses RMC-14 and Trieste-Port-14 as references. Check reuse terms on individual files and assets.
- Fishing is a downtime activity with no Pathfinder checks, rolls, XP or feat requirements.
- Z-levels are CrystallEdge's, with eshhhed's permission for that code alone.
- Deities are our own pantheon; speaking to a god is stock prayer.
- Languages matter, for roleplay.
- An action used in a fight with no stock input gets a key (`CFKeyFunctions`); everything else is a right-click verb or on the wheel. Stock keys are not rebound.
- What a player in a monster's body can choose is an action button, never a right-click verb on itself. (28 December 2026)
- Encounters follow GM Core's budgets. A voyage is paced to its core: severe in a standard dungeon, extreme in a mega dungeon's lair. At party level 2 or lower nothing above + 2. A quarter of rooms are quiet. Party size is the party's members. (19 December 2026)

## Working notes

- Every import uses the shared reagents, surfaces, gases, visuals and sounds from the start (the user's rule, 28 December 2026). The checklist is "Importing spells, potions, items and monsters" in `Projectinstructions.md`.
- Every attack gets a sound and something to see (the user's rule, 24 December 2026): a new breath, monster ability, spell, bomb or trap is not done without both. See "What an attack looks and sounds like" in `Projectinstructions.md`.
- Every step ends with a full build (`dotnet build -c Tools`, errors only) and the targeted tests.
- AI never cheats with omniscience: tracking uses sight, the influence maps, last known positions and nodes only.
- Before subscribing a component and event pair, check `ss14rules.md`.
- Imported CP14 code keeps its logic but takes CF names, namespaces and `_CF` folders, with a CP14 credit where a file is mostly theirs.
- Things marked "check before trusting" in the history: weapon stats beyond the confirmed ones, lock grades and Force Open DCs, the Alcohol affliction, ring keys, gold prices.
