# CarpFinder roadmap: what is done

## Stage 4C, 28 December 2026

Six more skill feats that backgrounds give work, which takes general and skill feats from 63 to 69 of 132.

- **Recognize Spell** is a reaction in `CFReactionSystem.Recognize.cs`, asked before counterspells as an enemy casts. Common spells up to a rank set by proficiency need no check. Spells the character could cast are named for free. Reactive Strike or a counterspell ranked above it on the Reactions tab keeps the reaction when the same spell would set it off.
- **Terrain Expertise** needed a terrain, so `CFSurroundingsSystem` reads one from the floor, the roof, and the water, trees and rocks near by.
- **Experienced Smuggler** needed Conceal an Object, now a verb for everyone. The check's result stays on the item, and a thief with a lower Perception DC finds the pocket empty.
- **Train Animal** uses the day's job, or none on a critical success. What an animal learns is kept per trainer on `CFTrainedMountComponent.Lessons`.
- **Courtly Graces** uses Society on shopkeepers and tribe leaders, and adds a noble's disguise. **Oddity Identification** adds to Identify Magic.

Tests: `CFBackgroundSkillFeatActionsTest`.

## Stage 4B, 28 December 2026

Eleven skill feats that backgrounds hand out now work, which takes general and skill feats from 52 to 63 of 132.

- **Assurance** is a die on the alerts panel that switches it on or off. On, every check with the picked skill is 10 plus proficiency, with no other bonus or penalty. All shared skill rolls ask `CFConditionSystem.IsAssured`.
- **Additional Lore** and **Specialty Crafting** ask what they are for. The Lore rises to expert, master and legendary by itself, and `CFCraftSpecialties` decides which kind a recipe is from its bench and material.
- **Streetwise** and **Crafter's Appraisal** swap the skill rolled, **Experienced Tracker** tracks at full Speed for a penalty, **Risky Surgery** is a verb with the toolkit, and **Combat Climber**, **Dubious Knowledge**, **Experienced Professional** and **Bargain Hunter** (2 gp more at the start) change existing rolls or pay.

An existing character whose background gives one of the three feats with a choice has an unanswered pick until its owner opens the editor. It does not stop them from readying up.

The feats are written by `general_feats.py`. Regenerating had been dropping three hand edits, which are in the script now. `EveryWaveTwoOptionWorksOrSaysTba` had been failing on Mature Animal Companion, which `CFPetMath` reads by id, so the test names it. Tests: `CFBackgroundSkillFeatTest`, `CFBargainHunterPurseTest`.

## Stage 2J, 28 December 2026

What a player in a monster's body chooses is on action buttons instead of verbs on itself: the Strikes in `CFMonsterAttacks`, beast techniques and their Grab, the hydra's attacks, werewolf shapes, Battle Cry, swarm and troop attacks, Form Up, Scamper and Frightful Moan. `CFMonsterButtonSystem` asks each feature for its buttons when a player attaches, refreshes which are lit and greyed four times a second, and deletes them when the player leaves, so an NPC carries none. A Strike that needs a held creature is greyed without one, and the choice falls back to the best other Strike when the prey gets away. Verbs other creatures use on a monster stayed: aiming at a hydra's heads, cutting a web, offering yourself to the yellow musk creeper. Icons are `_CF/Actions/monsters.rsi`, copied from CrystallPunk 14 and Crystall Edge (TheShuEd, CC-BY-SA-4.0), and stock ones.

## Stage 5Z, 28 December 2026

A Witch's living hair can Trip and Disarm with both hands full, with the agile attack penalty and unarmed potency. A held weapon with the matching trait goes first. A stance or Rage that replaces the unarmed attack, a battle form or an apparition's form takes the hair away while it lasts. A stronger natural attack does not. Players use the Trip key, or Disarm on the right-click menu. Rebuilding with another armament retires the old one, also in the middle of a form (`CFWitchArmamentManeuverTest`). The Tools build and 10 focused and 229 broader tests passed. A headless client stayed in the round for 3m45s.

## Stage 5Y, 23 December 2026

[Leading Dance](https://2e.aonprd.com/Feats.aspx?ID=6149) costs one action and rolls Performance against an adjacent enemy’s Will DC. Use the free Choose Dance Destination action within six seconds. The game places both creatures together along a clear path, up to 5 feet or 10 feet on a critical success. It checks both paths for obstructions and chasms, using the existing Reposition rules. The partner cannot react on a successful dance. A failed check gives temporary Panache for six seconds and a choice to move alone. A critical failure knocks the dancer prone. Tools, 143 focused and 1,075 wider tests passed. The linter reported 262 unrelated errors. A goblin commando and longsword spawned in the 3m06s headless round. The client returned to the menu.

## Stage 5X, 23 December 2026

Dastardly Dash now follows the same movement reaction rules as a charge. Holding Walk during a Dash cannot spend another action to Step. A previous Step cannot suppress the new reaction. The Tools build and 75 focused and 1,054 broader tests passed. The local round lasted 3m08s. The first command used an invalid goblin ID. The correct CFGoblinCommando and a horsechopper spawned successfully. The client returned to the menu.

## Stage 5W, 23 December 2026

Rebuilding a Swashbuckler removes the previous style and its Panache effects. Bonus sources let an Entertainer keep Fascinating Performance when changing style and a character switching class lose Vivacious Speed. Tests cover all six styles and switching back. The Dragon Barbarian test uses one guaranteed hit for each defense and checks damage against the actual degree, with a fixed die and the Agile reduction. The Tools build, 175 focused tests and 1,040 broader tests passed. A single rat swarm spawned during a 3m09s headless round. The client returned to the menu.

## Stage 5V, 23 December 2026

[Dastardly Dash](https://2e.aonprd.com/Feats.aspx?ID=6144) lets the Swashbuckler pick an enemy and Trip, or use Dirty Trick when available. It spends one action and uses Flourish. The game picks a straight path beside the enemy or stops short for a head-on approach. The maneuver starts after real movement and counts once toward the attack penalty. Speed increases cannot extend the chosen route. The Tools build and all Dash checks passed. Of 1,039 cases, 1,037 passed. The skipped style rebuild failed in isolation and the Dragon Barbarian test required a random critical hit. See Stage 5W. A boar and horsechopper spawned during a 3m07s headless round. The client returned to the menu. The linter reported the same 262 unrelated errors.

## Stage 5U, 23 December 2026

Topple uses the shared emanation and line of effect rules at the original fall location. A creature two tiles away is in range even on the diagonal. A wall or a third tile keeps an enemy out. The diagonal test uses its own six-by-three area on the arena. The Tools build, 126 focused tests and 999 wider tests passed. A boar and sickle spawned in the 3m06s headless round. The client returned to the menu.

## Stage 5T, 23 December 2026

A standalone Trip that knocks a larger enemy prone opens Topple the Titans. Keep the final die and total after reactions and the location of the fall. Another paid action or six seconds ends the opportunity. Uses the existing faction protections and a one-minute cooldown. Rules checked against [Topple the Titans](https://pf2e.fyi/feat/topple-the-titans). Tools passed and a boar and sickle spawned during a 3m06s headless round. The linter reported 262 unrelated errors. A boundary assertion failed in isolation after the focused run reported 111 passes and one skip. Stage 5U addresses that failure.

## Stage 5S, 23 December 2026

Early class and ancestry slots now pass the same server checks on spawn and during in-game level-ups. Process them in order so an invalid later choice cannot displace an earlier one. Tests check wrong-class, wrong-slot, duplicate and over-level selections, alongside the valid Monk progression. Tools, 82 focused tests and all 971 wider tests passed. A single rat swarm spawned in the 3m10s headless round. The client returned to the menu.

## Stage 5R, 23 December 2026

A Monk with expert Athletics can take Flurry of Maneuvers at level 4. The first attack spends one action and uses Flourish. Choose a follow-up within six seconds. The attack count carries over even if stamina refills. Starting a new Flourish clears the old offer. For two Strikes use Flurry of Blows. Reposition shares the Sleek path checks and Blade Brake. A new Grapple requires a free hand and cannot replace an existing pull of a different target. Tools, 78 focused tests and all 961 wider tests passed. A bandit and training dummy spawned during a 3m06s headless round. The client returned to the menu. The linter reported 262 unrelated errors.

## Stage 5Q, 23 December 2026

A two-handed horsechopper held in one hand no longer grants reach, runes or a right-click Trip. A free hand can Trip a nearby opponent. The highest applicable item bonus wins across maneuvers, Athletics and weapon potency. Entering a stance handles omitted Dexterity like a zero modifier. The Goblin and Draconic tests identify the speaker and chat channel even if a server tip appears. Tools, 73 focused tests and all 945 wider tests passed. A horsechopper and goblin fireteam spawned in the 3m02s headless round. The client returned to the menu.

## Stage 5P, 23 December 2026

Wolf Stance grants Trip only against a flanked target. Wolf jaws use a free hand, agile penalties and unarmed potency. A held Trip weapon takes priority. The five new tests passed after retaining default ability scores on the test actor. The first wider run passed 940 of 942 with one skip and a language assertion that read a server tip. All 942 passed on rerun. Stage 5Q tracks that assertion and the armor and maneuver review findings. Tools passed, the linter reported 262 unrelated errors and a sickle and horsechopper spawned in a 3m08s headless round. The client returned to the menu.

## Stage 5O, 23 December 2026

Double Slice, Twin Feint and Vicious Swing pay without revealing until the Strike checks visibility. A rejected payment preserves hiding. Rebounding Toss and Galloping Launch use the same reveal as ordinary throws, on impact or after one second. A long throw can outlast that timer. The existing one-second off-guard duration can also overlap an immediate follow-up. Tools, 50 focused tests and all 930 wider tests passed. A spear, dagger and longsword spawned in a 3m00s headless round. The client returned to the menu.

## Stage 5N, 23 December 2026

Keep first-attacker Surprise Attack in real time. The new two-Rogue test checks both directions, the six-second duration and the 29- and 30-second boundaries. The class text, Incredible Initiative and its generator mark initiative as TBA. Tools and 927 tests passed. A goblin fireteam spawned in the 3m03s headless round and the client returned to the menu. The linter reported 262 unrelated errors.

## Stage 5M, 23 December 2026

When an unseen Strike applies a shorter off-guard effect after Surprise Attack, the original duration survives. The test verifies both orders, a different attacker and final expiry. Tools and 926 tests passed. A bandit and slinger spawned during a 3m10s headless round. The client returned to the menu.

## Stage 5L, 23 December 2026

Dirty Trick checks hand availability on attempt and resolution. A wielded weapon works for Cheaters Always Prosper. Twin Parry checks both grips and accepts the extra weapon from Haft Striker Stance. It ends on grip loss or turn refill, with the six-second limit. Combat Assessment applies a non-stacking +2 on a critical hit and blocks repeat assessments for one world day. Ordinary Recall Knowledge keeps its existing one-attempt rule. All 905 tests passed after a Tools build and the 3m02s headless round returned to the menu. The linter reported 262 unrelated errors.

## Stage 5K, 23 December 2026

Rebounding Toss redirects the same item to the nearest visible eligible opponent within 10 feet. Stacks that split when thrown are excluded. Both Strikes use the launch penalty. Cheaters Always Prosper uses an active melee weapon and the existing opt-in drop preference. Its High Seas entry was checked at https://pf2e.fyi/feat/cheaters-always-prosper. The repertoire tests cover all 36 current Fighter feats and the 33 at or below level 8 with reversible daily grants. Effect counts do not prove every secondary benefit. Tools and 885 tests passed. A spear and greatsword spawned during a 3m06s headless round. The linter reported 262 unrelated errors.

## Stage 5J, 23 December 2026

The old Barbarian test simulated concealment with DC 21, which used the hidden threshold during Rage, and then counted random rolls. The replacement verifies exact boundaries for both detection states and verifies the benefit ends. The Tools build and all 870 tests passed, including the holster, swarm, Fighter and Barbarian tests. A goblin fireteam spawned in a 3m09s headless round and the client returned to the menu.

## Stage 5I, 23 December 2026

The weapon holster generator now handles a weapon whose parent supplies artwork but no weapon slots. Regenerated the goblin pyro torch and checked the three slots and original torch. The Tools build passed. Only the unrelated random Supernatural Senses case failed among 869 tests. A pyro and its torch spawned in a 3m07s headless round. The same 262 unrelated lint errors remain.

## Stage 5H, 23 December 2026

Sleek Reposition grants a free Place Foe action across a clear straight path on solid ground. It expires on movement or the turn boundary. Assisting Shot grants a single circumstance bonus through the shared attack roll handler. Haft Striker Stance uses an action for the haft and shares only fundamental runes. The tests use a longspear, halberd and test-only two-handed hammer. Initial tests used stale assemblies after changes during compilation. A fresh Tools build resolved the issue. All weapon feat cases and single-layer swarm checks passed. The holster test alone failed in the wider run of 829 tests. Local headless round 3m08s, 262 unrelated lint errors.

## Stage 5G, 23 December 2026

Barreling Charge now uses one physical Stride, checks Athletics training and reuses the roll as enemies enter the path. Like Sudden Charge it follows the chosen enemy directly. It does not offer a second target if movement stops early. A blocked Barbarian could not hit a distant target. The Fighter reached its target and struck once. Daily preparations discard an invalidated temporary feat without removing a permanent copy. Tools and 770 tests passed. The headless client returned to the menu after 3m09s. The same 262 unrelated lint errors remain.

## Stage 5F, 23 December 2026

Combat Flexibility grants reversible actions and options. A feat learned permanently keeps its action. The next patch removes stale plans. Lunge shares the maneuver resolvers. Blade Brake uses a standard reaction automatically when the weapon can reach a solid surface. It has no separate priority setting. Tools passed, 753 tests passed, local headless round 3m02s with a goblin fireteam and clean menu return. The linter still found 262 unrelated errors.

## Stage 5E, 23 December 2026

Level resets clear earned skill increases and remove reversible class features by source. Weapon group picks have different IDs from feature grants, so both are removed together. A weaker proficiency remains when a higher grant goes away. Removing the last grant of a built-in reaction clears its order entry. Save upgrades and critical specialization rules are withdrawn independently.

The Fighter journey now runs through level 10 twice, checking every level, with two level 1 rebuilds between runs. Class switching tests cover Fighter to Wizard and back, with separate sources of Shield Block and Fortitude training granted before and after the Fighter benefits. Warrior Android training returns on re-selection. One-time grants such as equipment remain outside the reset logic.

## Stages 5C and 5D, 23 December 2026

The Sprite Acrobat Fighter now takes Disarming Stance, Quick Shield Block and Crashing Slam at levels 6, 8 and 10. Disarming Twist and Tactical Reflexes offer two more level 10 choices. Shield Block from the class counts toward Quick Shield Block. Restricted reactions are spent before the general reaction. Crashing Slam upgrades the Trip automatically on a hit, even when resistance absorbs the Strike. The two attacks still count toward the attack penalty.

The builder and the level-up picker now check training. Disarm tracks weakened grips by item until release or a one-action Interact. Rebuilding removes class feats made entirely of tracked actions and reversible combat options. Level-dependent proficiencies, gear and unrelated effects need further review. The feature scan now handles shared feats and archetypes separately.

## Stage 5B, 23 December 2026

Sudden Charge now pays two actions and consumes Flourish on activation, then travels toward the target. An attack only counts on arrival in actual melee reach. A wall, grab or loss of the target stops the charge. The movement assumes a straight path and does not steer around obstacles.

Tests allow time for tile friction and isolate the charge from NPC Escape. Six focused tests and the 549-test suite passed on the corrected build. The local headless round checked the Sprite and goblin encounter spawner.

## Fighter progression and Stage 5A, 23 December 2026

Fighters choose Strength or Dexterity and Athletics or Acrobatics. Profiles without a key choice retain Strength. Corwin now takes Fighter Acrobatics and spends the freed pick on Survival. Negative Intelligence reduces additional skills. Weapon mastery now counts fists as Brawling and Sprite’s Spark as Sling for proficiency, damage and critical specializations.

The Sprite Acrobat Fighter test checks repeated creation and every core level-up slot through 10, verifies the client journal at levels 1 and 10 and uses Slam Down against a goblin commando. It disables optional Free Archetype for the level-ups, restores the setting afterwards and adjusts the target's HP and defenses to isolate the maneuver. Later feat slots use eligible earlier feats.

## Stage 4 starter backgrounds and 4A fixes, 23 December 2026

Acrobat grants Acrobatics, Circus Lore and Steady Balance. Acolyte grants Religion, Scribing Lore and Student of the Canon. The journal and builder share the rules text. Characters can recall Solhara’s teachings from a prayer page. The feat improves only the appropriate Religion checks. A class-selected deity determines whether the extra own-faith benefit applies.

The server enforces the background's fixed training. A duplicate with class, subclass or deity training opens a class skill slot. Fourteen premade heroes needed updated choices. A rebuild restores named Lore and drops obsolete feat effects. Uncanny Agility keeps Steady Balance when Acrobat is removed. All 398 tests passed after resolving Tengu’s species from its ancestry in the regression test.

The feature scan groups missing effects by the number of backgrounds using them. Streetwise affects nine, while Dubious Knowledge, Experienced Professional and Recognize Spell each affect seven.

## Stages 3B and 3C, 23 December 2026

Alternate ancestry boosts replace printed boosts and flaws. Skilled Human grants expert training at level 5. Adapted Cantrip now replaces a normal cantrip, so the Imperial Sorcerer keeps Forbidding Ward in place of Light. Sense Allies uses party membership for willingness. Adaptive Adept permits an alternate tradition shared with the chosen cantrip. Seven weapons are currently supported for Unconventional Weaponry.

Kitsune can change shape and use heritage reactions. Spell Familiarity uses Figment in place of Ghost Sound. The Star Orb is a stationary stone with Rekindled Light. Vulpine Scamper estimates a running start from recent ground movement.

The review exposed stale options and languages on repeat builds. Removing and restoring sources, changing weapons and swapping heritage now have regression tests. Vulpine Scamper has an explicit grant after the coverage test caught its omission. All 394 tests passed on the corrected build.

## Stage 3 Sprite and 3A review fixes, 23 December 2026

The builder shows requirements and grants Sprite actions once. Rebuilds remove obsolete vision, light, hearing, actions and sleep abilities. The Strike tests cover six heritage damage profiles, five elemental choices, range, action cost and attack penalties. Sleep tests cover carrying, waking, object memories and rest. All 192 tests passed. The local client stayed in game for 3m02s.

## Stage 2I, 23 December 2026

The farm pig, ram, house cat, Ghost Commoner and young white dragon spawned in the local round. The Tools build and 441 tests passed after correcting the dragon reach check, farm test map size and random critical-hit comparison. See the three creature comparison documents linked in the roadmap for source matches and gaps.

## Stage 2H, 23 December 2026

One entity and one 32 by 32 sprite represent a rat swarm. Each frame has five rats. The client test checks the loaded sprite size and visible layer count. Troops retain separate formation rendering.

## Stage 2G, 23 December 2026

Rat swarms and shambler troops use one controller per group. The client clears cached formation state on removal, leaving shutdown to the shared terrain cleanup handler. Test scenarios now fit the arena. All 432 tests passed, including Running Reload, javelins, ambush hiding and moon-driven transformations. The linter reported 262 unrelated errors.

## Stage 2F, 23 December 2026

The AI driver snapshots awake creatures and skips removed bodies. The automated test created a thrall during a tick. The local round ran 3m05s without an AI exception.

## Stage 2E, 23 December 2026

Added the war chanter and mage abilities, Telekinetic Hand suspension, tactical spell selection, pollen and thrall conversion. Steal Shadow now recovers independently of ordinary enfeebled penalties. All 364 tests passed. The live round exposed a collection change in the AI driver during conversion. Track the fix in 2F.

## Stage 2D, 23 December 2026

The Tools build and 253 tests passed. Twisting Tail exposed a missing immobilization query. Movement checks now see the effect until it ends. The shadow, black bear and giant centipede spawned in the local round. The linter reported 262 unrelated errors.

## Stage 2C, 23 December 2026

Rooted leshies use the existing action handler. Werewolf cleanup tolerates removed layers and entity teardown. All 12 focused tests and a live disconnect passed.

## Stage 2 creatures and 2B review fixes, 23 December 2026

The hydra has a Huge body. Target heads or stumps from the verb menu. Its five-headed sprite stays fixed as the count changes. One partial head injury is tracked per hydra, and an area hit counts as covering the creature. A magical or ordinary disabling damage type interrupts regeneration before the death check. The ore crab now uses the engine's knockdown state, so a critical Trip can flip it.

The werewolf can change shape and has a removable bite curse. A silvered dagger can be forged at the anvil. The mole uses the same-level burrow effect. The fungus, plant and ooze batch adds rot afflictions, pollen, spores, rooting, timed ground growth and Filth Wave.

## Stage 2 roster and 2A review fixes, 23 December 2026

The dungeon roster now includes three orcs, a hobgoblin archer, two bandit loadouts, two kobolds and three goblins. The scout and cavern mage share Scamper. The war chanter can heal an injured ally with Soothe. Telekinetic Hand moves a loose item with a separate Move Object action.

The shadow's all-damage resistance accepts an omitted damage type. Magical light uses the existing light paths and checks both the attacker and the weapon. Smaller clear test areas keep random flank positions off obstacles and let both the formation and cavern mage tests fit the arena.

## Stage 2. First goblin encounter, 23 December 2026

Place `CFEncounterSpawnerGoblinFireteam` to spawn a commando and a pyro together. The commando wields its horsechopper. Goblin Scuttle spends a reaction when a goblin ally stops nearby and a safe Step closes the distance to a visible enemy. The pyro checks the area for allies before committing to a cast. `CFGoblinFireteamTest` verifies independent melee and spell use, defeat and respawning.

## Stage 1. Actions, 23 December 2026

Shove offers one free follow-up Stride. Players right-click themselves and NPCs try automatically. Forced movement and a voluntary follow-up have separate reaction handling. Reposition limits each pull destination to 5 or 10 feet. Matching weapons apply agile penalties and offer an opt-in drop on critical failure. Disarm tracks the affected item.

Aid scales with Perception proficiency. Aid and Recall Knowledge use shared action checks, including the Tome's free recall. Treat Wounds offers a choice of DC on the patient. A vertical Leap uses Z-level physics and supports the athlete feats. Aquatic Elf Warrior grants familiarity with the new craftable longspear and trident, which share the spear artwork.

### Stage 1A. Shove follow-up patch

The last frame of the Stride could leave forward velocity on low-friction ground. Keep tracking until the destination or timeout and remove the remaining forward motion. The regression test in `CFManeuverTest` checks both entry paths, action cost, repeated use and the final velocity.

## Potion grades and the Stone of Encouragement, 21 December 2026

The [magic item catalog](magic-items.md) covers 17 potions. Added lesser and moderate healing, two resistance grades for each of five energies, and quickness. Each has a cauldron recipe, formula and adventure loot entry. Payton82341's Stone of Encouragement from PR #7 is a rare adventure find. Its action stays on the item between holders. Its whispers stop when put away. See `CFAlchemyTest` and `CFStoneOfEncouragementTest` for the gameplay checks.

## Primal and Divine Evolution, 21 December 2026

A Sorcerer with the matching bloodline can spend one extra slot per long rest on either Summon Animal or Summon Plant or Fungus for Primal Evolution, or Heal or Harm for Divine Evolution. The spells share the slot at the highest rank even if the character never learned them. Regular picks and existing bloodline spells keep their ordinary casts. The Spells tab tracks the extra slot separately. The full build and all 102 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Summon Plant or Fungus, 21 December 2026

Primal casters can call a yellow musk thrall at rank 1, gourd leshy at rank 2 or fungus leshy at rank 3 and above. Call of the Wild can spend a prepared spell on either summoning spell. Each creature has a wild body with a player role and a separate temporary summon. The creature files record the outstanding abilities. White placeholders are separate for each body and the spell icon. The full YAML linter reported 263 errors in other content, including unresolved guides, map references and the shadow’s damage type. None referenced the new prototypes or files. The full build and all 106 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Summoned creatures and ghost roles, 21 December 2026

The monster prototype still offers its ordinary ghost role. A temporary creature loses both the role listing and the ability to take its body on map initialization or when called by a spell. Tests compare a wild giant rat, wolf and boar with their summoned copies in the server's role registry. The first broad run hit a duplicate glyph in the client font cache while setting up DeadMonsterLeavesTheMenu. The rerun used one NUnit worker. The full build and all 57 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Storm Born, 21 December 2026

A Storm Druid’s directly targeted spells ignore mist, thunderstorms and heavy snow for the concealment check. Weapons, smoke, dim light and other sources of concealment keep their usual checks. Weather in CarpFinder imposes no separate numeric penalty on Perception or ranged spell attack rolls. The full build and all 81 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Magpie Snatch, 21 December 2026

The Tengu wheel action spends two actions and selects an unattended object. Move past it within two Strides and six seconds to pick it up with a free hand. The game tracks distance walked including detours. The attempt ends if the item is claimed, you can no longer Stride on foot or you change grids. The full build and all 92 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Sabotage and repairing ranged weapons, 21 December 2026

Rogues can spend one action to sabotage a held bow, crossbow or firearm. A Thievery check against Reflex takes account of Incapacitation. Hardness reduces damage and the item cannot drop below its Broken Threshold. A critical failure protects that item from the same rogue for the rest of the day. A broken mechanism prevents firing or reloading until repaired. Shield and weapon repairs use the same Crafting roll. The full build and all 69 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Mug, Plant Evidence and the Deft, 21 December 2026

A Rogue can spend two actions on an adjacent melee Strike and attempt to Steal if the Strike dealt sneak damage. Plant Evidence tries to transfer one held light or negligible item into an empty pocket. A Ruffian with another hand free can attempt it as part of a successful Shove. A Deft Exemplar gets one free Steal or Palm within six seconds of a transcendence. All three use normal reach and inventory checks. The full build and all 90 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Large human shape at rank 5, 21 December 2026

At level 9 a Druid can choose a Large human form with Anthropomorphic Shape. Growing from a smaller size increases reach with held weapons and unarmed attacks, gives a +2 status bonus to melee damage and makes the caster clumsy 1. A Druid already Large gets no extra bonuses. Losing the form restores size, reach and damage. The full build and all 80 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Anthropomorphic Shape, 21 December 2026

Untamed Form offers Human, Dwarf, Elf, Goblin, Halfling and Orc when the caster has the feat. A client draws the body from the existing character preview and keeps the player's gear, hair and name. The form changes the character’s size and traits while leaving weapons and spellcasting available. From rank 3 it grants the form’s darkvision or low-light vision. Examine shows the chosen ancestry. The character can approach an NPC as a generic traveller with a +4 status bonus to Deception and level if untrained. Passing as a specific courier still uses the normal disguise rules. Dismissal, expiry and incapacitation restore the character's own body. The full build and all 159 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Disguise kits, Scoundrel’s Surprise and Impersonator Android, 21 December 2026

The courier disguise remembers each NPC who saw it and believed it. A Rogue with Scoundrel’s Surprise can spend one action and drop the disguise to make those observers off-guard against the next attack roll within six seconds. Voice-only mimicry and the Android’s kit-free introduction do not count. Attacking anyone uses the opening. The shopkeeper remains protected.

Rangers trained in Deception can prepare a disguise kit and approach a wild animal, beast or plant. A suitable upright guise is chosen from the bearer’s size and the kind of observer. It never changes physical size or player appearance. A kit stays in its first role until removed. Each observer checks separately. A fooled creature stops pursuing only the wearer, and hurting it ends that protection. Companions, player characters and quest raiders are excluded.

An Impersonator Android can ask for news as a human traveller. Only this version of their own appearance gets the +4 circumstance bonus to Impersonate. Imitating a voice or passing as a courier gives no such bonus. A successful check lets the character Gather Information without a free Request. Player names and appearances do not change. The full build and all 205 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Enjoy the Show, 21 December 2026

A Swashbuckler can taunt a foe within thirty feet with a spoken Performance on the action wheel. Success gives panache and penalizes attacks against other creatures for six seconds. A critical failure instead favors attacks against the performer. Existing circumstance bonuses and penalties still use the best and worst of each. The full build and all 67 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Arrest a Fall and Avert Gaze in real time, 21 December 2026

A conscious flyer can use its reaction on a damaging landing. The higher of Acrobatics and Reflex is rolled against DC 15. Success prevents the landing damage to the flyer and the creature underneath. Safe landings preserve the reaction. Right-click yourself to Avert Gaze for one action. It adds a +2 circumstance bonus for six seconds against abilities that require watching their source, including the Will DC against Fascinating Performance. Area flashes get no adjustment. Ready and Delay have no separate controls. Players can already hold an action until they see their trigger and combat has no initiative queue to reorder. This keeps reaction spending on specific named abilities. The full build and all 114 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Lie to Me and Ant Kholo, 21 December 2026

The listener uses the higher of Deception DC and Perception DC for back-and-forth lies. A better Deception DC also gives a chance to expose a false lead after critically failing to Gather Information. Spotting the lie gives no free hint. A failed attempt to pass as a courier lets the speaker explain it away with a Lie. Ant Kholo receive a +1 circumstance bonus only for this check. Success permits a fresh introduction without granting a discount or truce and without restoring the Lie. The full build and all 121 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Zoophonia muse and Bard feats, 21 December 2026

Bards can choose Zoophonia to learn Summon Animal and use Performance for a better Command an Animal check. Performing to request safe passage costs an action and grants no insight into the animal’s reply. Only Animal Empathy reveals a warning. The other Zoophonia feats require the muse. One action compares the better Nature or Performance check against the Will of each enemy beside the Bard or an animal companion or summon. Targets that hear the growl remember the bard for ten minutes regardless of the outcome. Animals suffer frightened 2 on success and other enemies suffer frightened 1. After a composition, the next animal command is free once per day. A different action ends the opportunity without spending the daily use. Wheel commands and right-click orders share the use. Summon Animal already lasts one minute with no Sustain cost. The full build and all 188 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Conversations with wild animals and plants, 21 December 2026

Druids and Rangers with Animal Empathy can make a 15-second impression on a wild animal. Plant Empathy covers plant and fungus creatures. A successful conversation warns the speaker of traps or enemies within eight tiles and gives the party a minute of safe passage with the listener, doubled on a critical success. Damage by the party ends the truce. Player characters, controlled creatures, companions and quest raiders stay outside this system. The speaker can also ask a friendly wild animal to search for hidden threats using the animal’s senses. A helpful attitude improves the Nature result one degree. The full build and all 149 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Command an Animal on trained mounts, 21 December 2026

An unmounted riding horse, wolf or goblin dog can lie down, stand or Seek on command. Riders can order a Leap and a single natural Strike. The animal takes its own attack penalty. Ride makes movement orders automatic. Nature checks, range, perception, factions and rider ownership still apply where appropriate. The movement sensors now use the same faction and command checks as sight, preventing trained animals from attacking neutral handlers after they stand. The full build and all 181 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Hustle and Warmarch Hobgoblin, 21 December 2026

Right-click yourself to double travel speed on foot outside combat. Each adventurer can use ten world minutes per point of Constitution modifier, minimum ten, across the day. Stopping preserves the remaining time. Combat, riding, flight and swimming stop it. Warmarch Hobgoblins get twice the time and a half-sized ration on a failed Subsist check. A critical failure still yields nothing and Forager still takes precedence. The full build and all 120 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Point Out for the party, 21 December 2026

Right-click a located foe to spend one action indicating its square to nearby party members who can see the gesture. An ally who cannot hear or understand the speaker rolls Perception against the creature’s Stealth DC. The creature becomes hidden for those who understood. Ground pointing still uses Seek. The full build and all 53 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Palm an Object, 21 December 2026

Right-click an unattended item of negligible Bulk and spend an action to pick it up quietly. One Thievery roll determines which nearby observers see the pickup. Other people's items, blocked pickups and objects with more Bulk are excluded. The normal pickup animation and sound stay in place for ordinary interactions. The full build and all 76 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Squeeze and Quick Squeeze, 21 December 2026

Thin cave walls can offer optional shortcuts between two dry tiles. Right-click a blue-grey crevice with trained Acrobatics. A critical success takes half the usual 15 seconds and Quick Squeeze uses half Speed. A stuck adventurer tries to wriggle free every 15 seconds, or can be freed by mining the rock. Ordinary narrow passages still count as difficult terrain. The full build and all 306 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Escape and restraint, 21 December 2026

Ordinary Escape rolls take and increase the multiple attack penalty. Free attempts granted by an ally keep their exception. Restrained characters cannot make other maneuvers or use actions with the attack or manipulate trait. Movement still attempts Escape and NPCs wait between attempts. The full build and all 85 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Revealing curses on magic items, 21 December 2026

Critical identification reveals whether a magic item has the Cursed trait. A normal success cannot be rerolled. Cursed items and their ordinary counterparts have separate knowledge for each character. No new cursed drops were introduced. The full build and all 55 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Identifying alchemical items, 21 December 2026

Hold an alchemist’s toolkit or wear it on the belt and keep one hand free for the 15 second examination. A trained Crafting check reveals the item to that character. An ordinary failure allows a retry. The gear shop sells the toolkit for 3 gp with an existing tgstation kit sprite. The full build and all 54 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Unidentified item names, 21 December 2026

Hand labels, examine titles and context menus use the examiner’s knowledge. Uncommon magic stays unnamed until a successful check and mistaken identifications show the believed name. Common items and the underlying entity name stay unchanged. A connected test follows two characters viewing the same potion. During a separate run alongside the UI tests, 113 state acknowledgements were dropped before gameplay. The standalone rerun had no dropped acknowledgements. The full build and all 67 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Seer Elf and identification feats, 21 December 2026

Seer Elf grants a circumstance bonus to Identify Magic and reading spell pages. Assured Identification prevents false identifications. Quick Identification cuts the usual three actions down to two or, at master, one. The examine button displays the cost for the skill the character will actually use. The full build and all 74 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Magical Shorthand and Spellbook Prodigy, 21 December 2026

Expertise in any magical skill qualifies for Magical Shorthand. Studying takes three seconds with a reduced material cost. Copying a page can use the character’s one job for a further discount on that spell. Spellbook Prodigy grants the feat and protects a wizard’s materials on failure. The general feat importer preserves these grants and the recent movement and social options. The full build and all 117 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Preparing class and archetype spells, 21 December 2026

A character with several spellbooks can switch between them in the Spells tab. Spell lists, remaining slots, plans and study use the selected entry. A suitable page offers a choice of eligible prepared traditions and uses that tradition’s skill. The connected client test switches between a Bard and a Wizard dedication. Hidden shop tabs now wait until first shown to create item previews, keeping the sheet below the UI style update limit. The full build and all 75 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Daily workbench projects, 21 December 2026

The ordinary Craft button keeps its usual time and price. On the workbench, a project adds 30 seconds and reduces the largest repeated stack or item requirement by one. The button previews the reduced requirement. A completed check spends the same daily job as Earn Income even on failure. Movement, missing materials or a job already used stop it before the roll. Raw composition, kitchen and cauldron recipes and rune attachment are excluded. The full build and all 86 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Learning spells from pages, 21 December 2026

A prepared caster can study a deciphered page for 15 seconds per rank using the skill for their main casting tradition. The player pays the material cost from their wallet based on the roll and prepares the spell normally. A failed check blocks another attempt even with a new copy until the next level. All four spells are already available to spontaneous casters through ordinary choices. The full build and all 108 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Decipher Writing on weathered spell pages, 21 December 2026

Four types of pages use the existing paper sprite and enter the adventure loot pool. Reading requires the language, a free moment and training in a relevant skill. Only that reader learns the text. Failure makes a later attempt harder, and critical failure gives a misleading reading. The full build and all 66 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Bon Mot and Dirty Trick, 21 December 2026

The same feat actions work for every class. A retort removes a foe’s quip, and a successful Bon Mot clears a failed one. Dirty Trick counts toward the attack penalty and can be undone with a free hand without clearing other clumsy effects. Only the matching Swashbuckler style gains panache. The full build and all 129 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Fascinating Performance and the Battledancer, 21 December 2026

The action rolls once against individual Will DCs. Combat, higher-level observers and Focused Fascination affect the outcome. Expert and master performers can include nearby eligible foes, with immunity for an hour per performer. Battledancers gain the feat and panache on successful performances. The full build and all 85 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Disguise kits and courier impersonation, 21 December 2026

Use a kit with one free hand to pose as a courier to NPCs. Quick Disguise shortens the preparation. If the listener cannot see the character, a voice alone can convince them. Witch Kholo and Songbird Strix receive their vocal bonuses and Songbirds also gain a bonus to singing. A courier can ask about dangers but earns no automatic discount or truce. The kit uses mutemaid’s existing mime mask sprite. The full build and all 122 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Earn Income at quest boards, 21 December 2026

Trained characters choose Crafting, Lore or Performance at a quest board. One completed job per round pays by result, task level and proficiency, with the critical reward capped at level 10. Canceled work and invalid skill checks consume no job. The full build and all 82 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Vocal diversions and Lengthy Diversion, 21 December 2026

Whistling uses one Deception check against the Perception DC of each observer who can hear. Witch Kholo receive their vocal bonus. Lengthy Diversion adds a round of hiding only against observers beaten critically. The full build and all 117 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Impressive Performance, 21 December 2026

A trained performer with the feat can introduce themselves through Performance. Longer sets offer larger audiences without the group penalty. A listener who misses part of the show drops out. The full build and all 76 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Ancestry benefits in conversations, 21 December 2026

Sweetbreath modifies impressions when both participants breathe freely. Runtboss changes Coerce outcomes against goblins. Draconic Sycophant and Fey Fellowship allow a quick introduction for matching listeners and a later conversation after failure. The full build and all 116 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Gather Information and Hobnobber, 21 December 2026

A friendly NPC can share one adventure rumor per conversation independently of a Request. After 30 seconds the player learns about possible creatures and hazards from the closest local rift, current voyage, accepted quest or adventure closest in level. Hobnobber halves the time and prevents false leads at master Diplomacy. The full build and all 72 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Lie and Sense Motive, 21 December 2026

An adventurer can pose as a royal envoy for one Request. Charming Liar can improve a listener’s attitude. Sense Motive uses sight and a secret Perception check, with another attempt only when the NPC’s circumstances change. The full build and all 124 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Coercion in NPC conversations, 21 December 2026

Out of combat, adventurers can use Intimidation to get passage or a personal shop discount for a limited time. Group Coercion, Lasting Coercion and Quick Coercion change the audience, duration or time spent. The NPC remembers the threat when the favor ends. The full build and all 106 integration checks passed. Sky Castle gameplay lasted 183 seconds with no client or server errors.

## Glad-Hand and Group Impression, 21 December 2026

A regular group introduction rolls once against up to five listeners, with a penalty of 2. Group Impression lifts the penalty and raises the limit with Diplomacy training. Glad-Hand offers an immediate greeting with one timed retry if it goes badly. Tests cover the right-click offers on kobolds and NPC shopkeepers. The full build and all 89 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Spell catalog by rank, 21 December 2026

The 81 spell picker entries now live in individual files under `Character/Spell/0` through `Character/Spell/5`, matching the folders of the actions. All parsed entries agree with the original catalog. The guidebook now includes ranks 4 and 5 while keeping rituals separate. A stale test for companion growth was corrected. All 159 integration checks passed on rerun, and the full build and a 184-second Sky Castle session passed without client or server errors.

## NPC attitudes and requests, 21 December 2026

After a 15-second conversation in a shared language, a friendly or helpful tribe can grant the speaker ten minutes of safe passage, doubled on a critical success. Attacking breaks the truce. NPC shopkeepers can give the speaker 10% or 20% off their marked-up prices for ten minutes. An expired quote cannot charge the buyer. The full build and all 94 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## GM-approved retraining, 21 December 2026

The Level Up tab submits or withdraws one request for a skill increase or eligible feat, including at the cap. A GM lists and decides each request with cfretrain. Original prerequisites and later picks are revalidated on approval. The first 15 simple options and three skill actions retain independent grants. The earlier level-up report collision was fixed by giving reports unique filenames. The full build and all 126 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Balance on unstable ground, 21 December 2026

Balance on the Common tab or hold a direction on a mapper-placed rocking slab, loose roots or sinking reeds. Acrobatics costs one action per crossing attempt. Success permits half Speed, critical success full Speed and critical failure knocks the creature prone. Steady Balance, Rock Runner, Jungle Strider and Marsh Runner protect against being off-guard and improve successful checks on suitable ground. The full build and all 115 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Cave ground and route choices, 21 December 2026

The two cave layouts can now place loose stone and narrow passages with the existing rock sprites by vladimir.s. Rock Runner and Tunnel Rat ignore their respective terrain. Paths weigh difficult ground by travel time, keeping personal bonuses out of group routes. The detour test uses the meteor arena's safe side lane after its first route ran against hazards. The full build and all 332 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Spell line of effect, 21 December 2026

Spells check for solid barriers by default. Low cover still lets spells through. Aiming at an unreachable point spends nothing. Area spells without a spreading fill check from the origin to each creature before applying a target limit. The preview and NPC targeting also respect walls. Two skipped cone tests failed in isolation because they placed a target outside their clear floor. Expanding that floor resolved both without changing their assertions. The full build and all 105 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Covered Reload and archers using cover, 21 December 2026

Snipers choose Hide or Take Cover when reloading. Archers that value cover can spend a spare action after firing to duck behind shelter. A test exposed that arriving arrows cancelled cover gained after release. Shots and throws now end cover at launch. Separate concurrent test runners locked the same gravestone reports, so verification used one combined run. The full build and all 81 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Cover in natural undergrowth, 21 December 2026

Woodland Elves and Woodstalker Lizardfolk can Take Cover on a tile with natural vegetation, even when Forest Passage removes the slowdown. The action grants standard cover without a wall. Magical plants do not qualify. The full build and all 58 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## River Carving Mountains, 21 December 2026

Casting or sustaining the spell grants a round of lesser cover against ranged attacks and a Stride at +10 feet. Tiles crossed leave difficult terrain until the pulse ends. The trail uses the existing water sprite and leaves swimming and breathing unchanged. The full build and all 25 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Phalanx Formation, 21 December 2026

A Guardian with Phalanx Formation does not give enemies lesser cover against allied attacks. An enemy firing back still sees the Guardian as an obstacle. Another creature or table still gives cover. The server logged a main-loop delay warning during the round, without a disconnect. The full build and all 52 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Directional cover on the HUD, 21 December 2026

The HUD shows Taking Cover while it lasts. Hovering over a combatant shows the extra AC each side gains against ranged attacks from that direction, after overlapping circumstance bonuses. A connected client checked the values on both sides of a table and after the cover action ended. The full build and all 52 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Tables and objects in cover, 21 December 2026

Tables with a climbable surface give standard cover while leaving the line open. A wall behind a table still blocks it. Taking Cover can raise the bonus. Objects and petrified targets receive cover in strike resolution and attack previews. The full build and all 74 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## NPC sight in the dark, 21 December 2026

NPCs check light and senses when locating enemies, pack targets, nearby threats, items and spell targets. A hunter that loses sight can still search the last known position. Scent locates a hidden enemy without removing its attack check. The light layer reads current brightness and dim investigation nodes can count as shadow. Raiders still follow orders to a quest ward. The full build and all 141 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Light through z-level openings, 21 December 2026

Combat and detection use the full distance to a lamp up to five levels above or below. Each intervening floor needs a visible opening and roofs and opaque walls stop the ray. Client rendering is unchanged. The first run exposed a duplicate shutdown handler and the next standalone client rejected stack allocation. The final implementation drops unused lamp samples on refresh and reuses an ordinary array. The full build and all 72 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Shroud of Night and Defy the Darkness, 21 December 2026

A failed save against Shroud of Night dims bright light for that observer for a minute. It conceals creatures even against ordinary darkvision. Defy the Darkness grants greater darkvision and prevents using actions with the darkness trait. The hex retains the existing enemy targeting and duration. The full build and all 78 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Weapon familiarity and rarity in shops, 21 December 2026

Starting gear and merchant rows show each weapon’s actual rarity and mark familiar weapons by name or trait. The lobby reads the selected feats and deity. In play the shop reads the character’s current grants. Prices and purchases stay open to everyone. All 62 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Automatic Hero Point rerolls, 21 December 2026

Critical failures automatically spend one Hero Point for a single fortune reroll when the character has at least two. Ordinary failures leave the pool alone. The last point stays available for emergency recovery via the star while dying. All 59 integration checks passed. Sky Castle gameplay lasted 184 seconds with no client or server errors.

## Shadow Blending, 21 December 2026

The reaction raises the flat check DC by two when dim light or darkness obscures a Fetchling. It is spent only when the change makes the check miss. Full Tools build and 89 tests passed. The local player stayed in Sky Castle gameplay for 184 seconds with no errors in either log.

## Natural light controls, 21 December 2026

Ancient Scale Azarketi, Bright Fetchlings and Luminous Sprites can toggle their own light. Sprites cycle through four colors, and Bright Fetchlings gain Light and Shield. The lighting cache resets on a change. Full Tools build and 64 tests passed. The local player spent 184 seconds in Sky Castle gameplay without logged errors.

## Smoke and weather concealment, 21 December 2026

Active smoke, thick censer clouds, exposed mist beyond 10 feet and storms or heavy snow beyond 30 feet affect targeting and hiding. Smokeworker sees through smoke and Stormtossed through rain and fog. Ordinary rain leaves targeting alone. The rain test isolates watering from random delivery and crop consumption and checks a roofed plant too. Full Tools build and 125 tests passed. Sky Castle gameplay lasted 184 seconds without logged errors.

## Shark blood scent, 21 December 2026

A shark can locate a bleeding swimmer up to a mile away on the same map. Both must be in water. Separate pools on one map are treated as connected. Detection still leaves the creature hidden. The full Tools build passed after the persistent damage lookup moved to CFBonusSystem. All 49 tests passed and the player spent 184 seconds in Sky Castle gameplay without logged errors.

## Eidolon senses, 21 December 2026

All 15 eidolon choices grant their natural senses on manifestation. The ooze senses motion through 60 feet and ignores visual effects while sightless. Expanded Senses adds vision and scent. The exact range boundary failed initially and now passes. Full Tools build and 117 tests passed, with 184 seconds in Sky Castle gameplay and no errors in either log.

## Animal companion senses, 21 December 2026

Companions and familiars get the sight, scent, motion or hearing ranges listed on their own sheets. Precise senses can locate targets through darkness, while hiding still works and deafness stops echolocation. Full Tools build and 125 tests passed. The local player spent 184 seconds in Sky Castle gameplay without logged errors.

## Darkvision and low-light vision, 21 December 2026

Temporary darkvision now upgrades low-light vision, keeps the longer duration on repeat doses and restores the correct sight when rage or an elixir expires. Pre-existing night vision is preserved. Full Tools build passed, 104 tests passed and the local player stayed in Sky Castle gameplay for 184 seconds without logged errors.

## Object and hazard immunities, 21 December 2026

Traps, scenery and petrified targets ignore biological and mental damage, healing, nonlethal attacks and creature-only conditions. Ordinary weapon damage still has to get through hardness. The Tools build and 57 tests passed. A local player stayed in Sky Castle for 184 seconds with no errors in either log.

## Construct companion defenses, 21 December 2026

The Inventor's construct resists nonlethal attacks and healing, including direct HP restoration. Haphazard Repair and lethal attacks still work. Immunities on the body also cover poison, disease, sleep and related conditions. The Tools build and 96 tests passed. A local player stayed in Sky Castle for 184 seconds with no errors in either log.

## Critical immunity for attacks, 21 December 2026

A critical attack on an immune creature deals ordinary damage and keeps its other critical effects. A critical failure on a basic save still doubles the damage. Magical damage now uses the correct resistance exceptions. The Tools build and 70 tests passed. A local player stayed in Sky Castle for 184 seconds with no logged errors.

## Exploit Vulnerability and Esoteric Warden, 21 December 2026

Hold an implement and point at a visible foe once per round for an Esoteric Lore check. The stronger weakness applies once per Strike. Mortal weakness extends to the same creature prototype. Esoteric Warden protects against the next attack and save from that foe once per day. The Tools build and 99 tests passed. A local player stayed in Sky Castle for 184 seconds with no errors in either log.

## Monster Hunter and Monster Warden, 21 December 2026

Hunt Prey can identify its target and share a one-use attack bonus and defensive ward with nearby party members who can hear and understand the Ranger. Master Monster Hunter opens at level 10 with master Nature. The Tools build and all 118 tests passed. A local player stayed in Sky Castle for 184 seconds with no logged errors.

## Whispers of Weakness, 21 December 2026

The Oracle learns the creature's weaknesses and lowest save directly. The next attack roll or attack skill check against that creature within six seconds gets a +2 status bonus. Each target is available once per daily preparation. The Tools build and 72 tests passed. The local player stayed in Sky Castle for 184 seconds with no errors in either log.

## Recall Knowledge and monster defenses, 21 December 2026

Successful identification reports innate weaknesses. Critical success adds resistances, exceptions and damage immunities. Temporary effects stay out of the report. The Tools build and 48 integration tests passed. A local player joined Sky Castle for 184 seconds with no errors in either log.

## Roadmap build warnings, 21 December 2026

Typed prototype IDs, test annotations and current spawn and popup calls clear the warnings from the new features. The full build and 268 tests passed. A local player stayed in Sky Castle for 184 seconds with no logged errors.

## Toxicologist coatings, 21 December 2026

The Toxicologist can draw a carried coating, expend a versatile vial to infuse Giant Centipede Venom, or make a short-lived field vial. Infused doses can use acid against poison defenses and retain the stronger save DC from level 5. The full build, 58 regression tests and 184 seconds in Sky Castle passed twice. A separate diagnostic compile conflicted with the live server and XAML targets. The normal rebuild succeeded and the two literal prototype warnings were fixed.

## Poison Weapon for Rogues, 21 December 2026

The action wheel can draw a carried dose or use one of the Rogue's simple daily doses. Preparation clears leftover simple coatings even from dropped weapons. The full build, 51 regression tests and 184 seconds in a local Sky Castle round passed with no logged errors.

## Injury poisons on weapons, 21 December 2026

Giant Centipede Venom and its formula are available at the gear shop. A coating stays with the weapon on a miss, is wasted on a critical miss, and uses the actual Strike damage type and damage dealt. The full build, 48 regression tests and 184 seconds of local Sky Castle gameplay passed without logged errors.

## Poison on the juvenile horned dragon's jaws, 21 December 2026

A damaging bite adds 1d4 poison. On-hit effects now receive the attack traits and outcome, including the downgrade against creatures immune to critical hits. The full build and 56 tests passed. A local player stayed in Sky Castle for 184 seconds with no logged errors.

## Ghoul Whispers and Forbidden Cravings, 21 December 2026

Ghoul stalkers can whisper to helpless targets who hear and understand them. The curse tracks raw meat, sickness and recovery. Terminal cases leave the body and raise a ghoul. Both builds passed, 47 tests passed and the client stayed in Sky Castle gameplay for 184 seconds with no logged errors.

## Lesser contagion metabolizer, 21 December 2026

The level 5 elixir and formula are sold with gear. A cauldron or Quick Alchemy can make it, with higher Chirurgeon stats for a quick dose. It attempts to remove one highest-level poison immediately or the original disease after ten world minutes, with a one-hour cooldown. It uses the stock vial by Ubaser. After fixing the timing reference in the new test, both builds passed, 59 tests passed and the player stayed in Sky Castle for 184 seconds with no logged errors.

## Cleanse Affliction and tracking curses, 21 December 2026

Divine, occult and primal casters can choose poison, disease or curse. Cleanse Affliction selects the highest-level matching case, then the worst stage on ties. It lowers a case once without replaying damage and retries counteracting on heightened casts, from rank 3 for poisons and diseases or 4 for curses. The HUD shows the highest active curse stage. Both builds and all 72 tests passed. The player stayed in Sky Castle for 184 seconds with no logged errors.

## Created Fleshwarp and Irongut Goblin, 21 December 2026

Created Fleshwarps have no hunger and gain a circumstance bonus against disease. Irongut Goblins gain a bonus and better Fortitude successes against ingested effects. Retch uses the traits of the source that caused the sickness. Retch and Brush Off Dander are temporary actions that are deleted on removal. Both builds and all 47 tests passed. The player stayed in Sky Castle for 184 seconds with no logged errors.

## Virulent recovery and lasting plague symptoms, 21 December 2026

Two consecutive ordinary successes or a critical success reduce a virulent affliction by one stage. Another exposure to a disease cannot increase its stage. Sewer Rat grants immunity to Putrid Plague alone. Plague sickness lasts until recovery and slowing follows the current stage, with independent effects preserved. The existing three-stage cap stays in place. Both builds and 45 integration tests passed. The player stayed in Sky Castle for 184 seconds with no logged errors.

## Inventors can protect construct companions, 21 December 2026

No! No! I Created You! lets an Inventor use their reaction and a Crafting check against an incoming confusion or control effect once per minute. A successful counteract prevents the condition and spell bookkeeping. Both this feat and Advanced Construct Companion require the construct innovation in the builder. Both builds passed. The wider suite passed 114 tests, then 116 including the prerequisites. Both Sky Castle rounds ran for 184 seconds with no logged errors.

## Rank four Confusion, 21 December 2026

Arcane and occult casters can prepare Confusion. The initial Will save determines whether a target loses one action, is confused with a new save each round, or is confused without repeat saves. The caster can dismiss the spell. Isolating two skipped tests exposed an orphaned action. Making Dismiss temporary fixed cleanup, including when another caster takes over. Both builds and all 68 tests passed. The player stayed in Sky Castle for 184 seconds with no logged errors.

## Fleeing from End It! and Panic the Dead, 21 December 2026

End It! makes enemies flee for a round on a failed save and adds frightened 2 on a critical failure. Panic the Dead can send undead fleeing when they critically fail against Heal. The coverage check initially missed four companion feats. It now checks actual growth from the build and the scanner counts those feats. Both builds passed, 61 tests passed on rerun and the player stayed in Sky Castle for 184 seconds with no logged errors.

## Petrification, 21 December 2026

A petrified creature is a stone object for attacks with AC 9, Hardness 8, double creature Bulk and its existing Hit Points. Acting, sight, hearing checks, healing, affliction stages, recovery and persistent damage wait while it is stone. Unpetrifying keeps the surviving Hit Points. Breaking the statue uses character death, preserving the body. The full Tools build, 82 tests and 184 seconds in Sky Castle gameplay passed without logged errors.

## Timed stuns and breaking fascination, 21 December 2026

A stun with value zero locks movement, attacks, spells, actions and reactions for its duration. Numbered stuns still spend actions immediately. Recovery respects any remaining slow or restraint. An attack against the fascinated creature or an ally breaks fascination even if the roll misses. Counteracts can also detect sickened. The full Tools build, 94 tests and 184 seconds in Sky Castle gameplay passed without logged errors.

## Hearing, auditory effects and the last two mount supports, 21 December 2026

An elephant impairs hearing on the first foe its owner damages, and a monitor lizard threatens manipulate actions. Deaf creatures miss noises, lose hearing bonuses and ignore auditory effects. Intimidating Glare still works. A single check after validation can disrupt an auditory or manipulate action and spend its cost. All 25 mounts now have a support benefit. The full Tools build, 65 tests and 184 seconds in Sky Castle gameplay passed without logged errors.

## Sickness recovery and goblin dog support, 21 December 2026

Retch spends one action on a Fortitude save against the strongest active sickness, using the source's level DC when no DC was provided. Independent timers preserve weaker or longer sicknesses. Brush Off Dander removes only a goblin dog's irritant. Each action leaves the HUD when its cause ends. The full Tools build, 86 tests and 184 seconds in Sky Castle gameplay passed without logged errors.

## Directing a camel, oozeform chair or augdunar, 21 December 2026

Command Spit rolls a ranged attack from the camel and dazzles without dealing damage. Command Fetch retrieves an unattended item from within 15 feet of an oozeform chair or drops it at the owner's feet when their hands are full. Right-click an augdunar to draw an item it holds or carries in saddlebags. A test caught stock interaction extending distance by body size. With a separate range check the full Tools build, 80 tests and 184 seconds in Sky Castle gameplay passed without logged errors.

## Terrain, climbing, cover and shove support, 21 December 2026

Chetamogs ignore even dense nonmagical foliage. Rootball chairs carry their riders across difficult terrain using normal steering. Goats secure a Climb, legchairs give lesser cover against attacks, giraffes extend a mounted Shove with full hands, and beetle riders choose whether their Strikes push or leave foes off-guard. The full Tools build, 114 tests and 184 seconds in Sky Castle gameplay passed without logged errors.

## Strike support from thirteen animal companions, 21 December 2026

Command Support costs the owner and companion an action each. A horse tracks the distance before each mounted melee Strike. The other animals reward attacking, hitting or dealing damage within reach with accuracy, conditions, persistent bleed or extra damage according to their sheets. Nimble and savage animals improve the listed damage dice. The full Tools build, 78 tests and 184 seconds in Sky Castle gameplay passed without logged errors.

## Ride, Rough Rider and trained mounts, 21 December 2026

Mappers can place a trained horse, wolf or goblin dog. Command an Animal directs a trained mount to move or stay. Ride guarantees mounted movement. Rough Rider grants Ride and a bonus to command a wolf or goblin dog, and lets a sufficiently large bonded wolf carry the goblin. Bonded mounts retain normal steering. The full Tools build, 96 tests and 184 seconds in Sky Castle gameplay passed without logged errors.

## Gallop for advanced horses, 21 December 2026

Riding a nimble or savage horse gives the rider Gallop. It uses one rider action and two horse actions. The horse gains 10 feet of Speed until it travels two Strides, six seconds elapse or its rider dismounts. Galloping Launch counts that extra Speed. The full Tools build, 93 tests and 184 seconds in Sky Castle gameplay passed without logged errors.

## Nimble and savage companions, 21 December 2026

Druids can choose Incredible Companion at 8. Rangers, Champions and Commanders have their corresponding upgrades at 10. Nimble improves Dexterity and Acrobatics. Savage improves Strength and Athletics and grows the animal again up to Large. Both increase unarmed damage and bypass resistances marked ExceptMagical. The pet sheet and spawned animal share the same progression. Individual advanced maneuvers remain on the roadmap. The full Tools build, 117 tests and 184 seconds in Sky Castle gameplay passed without logged errors.

## Commander's banner and Battle-Tested Companion, 21 December 2026

Holding a banner and right-clicking a companion lets the Commander attach it. Squad range and the fear aura follow the bearer, and the client draws the aura there. Battle-Tested Companion matures the animal and adds 10 feet to its banner range. Barding and banner controls share one menu handler. The full Tools build, 62 tests and 184 seconds in Sky Castle gameplay passed without logged errors.

## Mature animal companions and Loyal Warhorse, 21 December 2026

Ranger and Druid companions now grow with Mature Animal Companion. Loyal Warhorse matures the Champion’s steed and prevents even a confused or controlled steed from attacking its owner. Spawn and level changes use the same AC, attacks, growth, saves, skills and Perception as the pet sheet. Growth preserves wounds and updates the Dexterity cap for worn barding. The full Tools build, 85 tests and 184 seconds in Sky Castle gameplay passed without logged errors.

## Galloping Launch, 21 December 2026

Rangers can use a one-action flourish to throw a held weapon after their mount approaches their hunted prey. The extra 15 feet per increment becomes 20 for a mount with Speed 40 or more. The throw carries its own bonus through impact. A new turn or six seconds clears the approach. The full Tools build, 68 tests and 184 seconds in Sky Castle gameplay passed without logged errors.

## Acclimated Mount, 21 December 2026

A Champion with Faithful Steed and trained Survival can choose terrain for their mount. It ignores matching difficult ground and treats greater difficulty as ordinary difficulty. This uses the Ranger’s terrain categories because maps have no biome boundaries. Aquatic and Sky require matching movement speeds. Experts can plan a change at the next long rest. The full Tools build, 53 tests and 184 seconds in Sky Castle gameplay passed without logged errors.

## Wearable companion barding, 21 December 2026

Companions wear light or heavy barding in the pet armor slot. The item applies the builder’s AC, Dexterity cap and Speed adjustment once. Owners can fit or remove it from the pet’s menu, including crafted rat armor on a rat familiar. Both weights use TheShuEd’s existing rat armor sprite. The full Tools build, 76 tests including every pet body, and 184 seconds in Sky Castle gameplay passed without logged errors.

## Eidolon mounts and Hulking Size, 21 December 2026

A Summoner with a larger eidolon can ride it. Steed Form preserves all three actions. Hulking Size at level 8 grants Large size and 10 feet of reach. Shrinking dismounts a rider the smaller eidolon cannot carry, and dismissal releases the rider without refilling actions. The full Tools build, 106 tests and 184 seconds in Sky Castle gameplay passed without logged errors.

## Faithful Steed and rider size, 21 December 2026

A Champion with Faithful Steed can pick a rideable companion at least one size larger, with a horse as the default. The steed shares the Champion's holy or unholy trait. The picker shows actual sizes and the server checks them on every mount. The full Tools build and 184 seconds in Sky Castle gameplay passed with clear logs. Of 77 tests, 76 passed together and the skipped companion pursuit case passed in isolation.

## Hero Points in real time, 21 December 2026

Player characters start with one point and gain one per cleared dungeon, up to three. The original click-to-reroll control was superseded by automatic rerolls on critical failures. A dying character can spend all points to stabilize at 1 HP without increasing wounded. The full Tools build and 184 seconds in Sky Castle gameplay passed with clear logs. All 97 tests passed after updating the Investigator test for Skillful Lessons at levels 7 and 9.

## Reach by body size, 21 December 2026

Tiny creatures move into contact for ordinary attacks. Reach weapons still extend that distance. Large bodies count at both ends of a reach check. Flanking, mouse aim, maneuvers and NPC pursuit use the new distances. After fixing the test footprint and an exact-distance boundary, 136 tests passed and the one skipped NPC flanking case passed separately. The Tools build and 184 seconds of gameplay on Sky Castle passed with clear client and server logs.

## Powerful Shove, 21 December 2026

Aggressive Block and the extra effects of Brutish Shove now check size. Powerful Shove extends their limit by two sizes and adds Strength damage once if a Shove or a qualifying critical effect drives a creature into a fixed obstacle. Aggressive Block still selects the push automatically. The Tools build, 90 tests and 184 seconds in a local Sky Castle round passed with clear client and server logs.

## Creature footprints, Increased Size and Shrink Down, 21 December 2026

Tiny and Large bodies halve or double their usual collision radius. Larger constructs, mounts, grizzlies, owlbears and bone hounds have larger sprites. Shrink Down changes a manifested eidolon to Small and restores it on the next use. After resolving a duplicate startup subscription, the full Tools build, 102 tests and a 184-second Sky Castle session passed with clear client and server logs.

## Creature size and maneuvers, 21 December 2026

Ancestry, heritage, companion choices and monster stats set combat size. Shove, Disarm, Trip, Reposition and Grapple check size before spending an action. Titan Wrestler, Tangle of Limbs and Larger Than Life raise the limit. Inevitable Return matches Small and Medium corpses and skips other sizes. The Tools build and 184 seconds in a local Sky Castle round passed with clear logs. All 145 tests passed after fixing a random Fortitude save in the Necromancer test.

## Gliding between levels, 21 December 2026

Leshies with Leaf or Cat Fall, Windweb Tripkees and a Summoner's manifested eidolon can glide 25 feet forward and 5 feet down per round. Tripkees descend 10 feet with a hand occupied. The glide uses vertical physics and can be renewed in midair. Perpetual Flight remains outside the level 10 scope. The full Tools build, 113 tests and 184 seconds in Sky Castle gameplay passed without logged errors.

## Steering over openings, 21 December 2026

Hovering enables air movement and refreshes the cached gravity state. Landing restores the original movement permissions. The first suite skipped both new steering cases. Isolated runs exposed stale weightlessness, including a separate case of gaining flight over the void. After the fixes all three focused cases, the full Tools build, 69 tests with no skips and 184 seconds in Sky Castle gameplay passed without logged errors.

## Strix, Tengu and Mothfolk flight, 21 December 2026

Fledgling Flight covers 15 feet, or 25 with Juvenile Flight. Skyborn Tengu can use Soaring Flight for 20 feet. Both actions use the creature's existing fly Speed if it has one. The confirmed level 9 Mothfolk True Flight grants one minute at land Speed every ten minutes. Perpetual Flight remains above the level 10 cap. Flutter-Glide still works afterwards. The full Tools build, 119 tests and 184 seconds in Sky Castle gameplay passed without logged errors. Steering while hovering has its own follow-up.

## Creature flight and NPC navigation, 21 December 2026

A conscious flyer crosses the void, chasms and holes using its fly Speed. Losing flight triggers the ordinary edge or slip check even while stationary. GOAP gives flyers private paths across gaps and keeps grounded allies on safe routes. Walls, windows and other solid obstacles still count. Juvenile horned dragons fly 30 feet and swim 20 feet. The full Tools build, 96 tests and 184 seconds in Sky Castle gameplay passed without logged errors.

## Swan Dive and landing surfaces, 21 December 2026

The one-action dive follows a Leap through openings. Only open water cancels impact damage. The diver can swim up to their Speed and gets better Athletics results for six seconds. Tests drop a strong Reflex swimmer onto dry ground, open water and a bridge. The full Tools build, 97 tests and 184 seconds in Sky Castle gameplay passed without logged errors.

## Flood Stance, Student of Water and Water Sprint, 21 December 2026

Flood Stance protects a single breath for up to ten minutes, ends on speech and changes unarmed attacks underwater. Student of Water adds cover from dry attackers and grants the benefits of Underwater Marauder and Water Sprint at the required Athletics ranks. A straight run of half a Stride allows the other half over water. The full Tools build, 90 tests and 184 seconds in Sky Castle gameplay passed without logged errors.

## Athletic movement and flooded ground, 21 December 2026

Raging Athlete and Flamboyant Athlete grant climbing, swimming and horizontal jump benefits during rage and panache. Convergent Tides ignores flooded terrain in Arcane Cascade. Marsh Runner allows a Step through flooded ground with a swim Speed but respects other terrain. The full Tools build, 88 tests and 184 seconds in Sky Castle gameplay passed without logged errors.

## Swimming with equipment and companions, 21 December 2026

Diving Armor adds breathing and land Speed in water only while worn. Naval Training gives the squad a 20-foot swim Speed for six seconds. Both preserve permanent swim Speeds. Amphibious Form adapts eidolons and Amphibious Construction gives constructs a swim Speed. Mobile Thralls climb by default. Their owner can right-click each to choose swimming instead. Aquatic Elf Warrior removes the melee penalty without removing off-guard. The full Tools build, 135 tests and 184 seconds in Sky Castle gameplay passed without logged errors.

## River currents and rough swimming, 21 December 2026

Map authors can place CFWaterRiver, CFWaterRapids and CFWaterRough. Rotate flowing tiles to direct the current. A failed Athletics check lets the current push the swimmer or puts them at risk of sinking in rough water. Bridges stop these checks and ordinary lakes stay calm. Rainfall Orc, River Azarketi and Murkeyed Azarketi now grant their swimming or targeting benefits. The full Tools build, 121 tests and 184 seconds in Sky Castle gameplay passed without logged errors.

## Breath, drowning and rescue, 21 December 2026

Submerged combatants spend extra breath on attacks and critical injuries. Speaking or casting aloud exhausts their air. A failed damaging save costs extra air on a critical failure even if it has several damage effects. Drowning uses escalating Fortitude saves and its own forced sleep status. Rescue removes that status and leaves other sleep alone. This works without stock lungs and avoids charging stock asphyxiation for the same water. The full Tools build, 149 tests and 184 seconds in Sky Castle gameplay passed without logged errors.

## Aquatic combat, 21 December 2026

Swimming grants acid and fire resistance 5. Bludgeoning and slashing attacks through water take a circumstance penalty, with an exception for Underwater Marauder in melee. Submerged shots use half range. Fire actions and spells are blocked underwater except for Ignition with Mariner's Fire. Testing caught a duplicate spell subscription, now handled by the existing listener. A skipped shooting test failed in isolation because it compared consecutive attacks. It now compares the first shot of each turn. The full Tools build, all 130 tests and 183 seconds in Sky Castle gameplay passed without logged errors on the corrected run.

## Censer smoke, 21 December 2026

A held censer makes nearby creatures harder to spot and shoot. Use it in hand to thicken the smoke in both directions for six seconds. Right-click to extinguish or relight it. Adepts choose a radius and enemies casting spells or using linguistic actions inside risk sickness once per six seconds. The effect reuses the credited CEV-Eris smoke sprite. The full Tools build, 123 tests and 183 seconds in Sky Castle gameplay passed without logged errors.

## Warding shields, 21 December 2026

Both shield implement choices grant Shield Block. An otherwise destroyed warding shield stays at 1 HP with reduced AC. It can still be raised, but blocking requires repairs. From level 5, Exploit Vulnerability raises it for free. Adepts can block magical damage and use its raised bonus on saves against magic without stacking status bonuses. The full Tools build, 132 tests and 184 seconds in Sky Castle gameplay passed without logged errors.

## Lantern adept, 21 December 2026

Upgrading a held lantern expands its light and Perception aura to 30 feet. Nearby invisible creatures become faintly visible and still require a DC 5 flat check to target. Leaving the light restores their underlying stealth and concealment. The full Tools build, 80 tests including a connected client and 184 seconds in Sky Castle gameplay passed without logged errors.

## Wand adept, 21 December 2026

At level 7, upgrading the wand includes choosing a second element. Both elements reach 120 feet and share the boost cooldown. A failed Reflex save adds persistent fire, a cold Speed penalty or off-guard from electricity only if damage got through. The full Tools build, 94 tests and 184 seconds in Sky Castle gameplay passed without logged errors.

## Chalice adept, 21 December 2026

Chalice users share a six-second cooldown between sipping and draining. An adept remembers nearby allies who took persistent bleed damage or a foe's critical piercing or slashing hit for 12 seconds. Sips give those characters twice the user's level in temporary HP and draining heals five HP per level. The full Tools build, 85 tests and 184 seconds in Sky Castle gameplay passed without logged errors.

## Tome training and Recall Knowledge, 21 December 2026

A carried tome lends two daily skills at trained, expert or master rank without granting permanent prerequisites. The second implement unlocks its picks at level 5. Holding a tome adds the intended circumstance bonus to Recall Knowledge. Adepts can make one free attempt per turn and earn a bonus on their next Strike against that creature. Implement groups prevent duplicate selections. The full Tools build, 67 tests and 184 seconds in Sky Castle gameplay passed without logged errors.

## Implement Adept and the first four benefits, 21 December 2026

A level 7 Thaumaturge chooses one of their selected implements. The amulet grants six seconds of resistance to the triggering damage type, the bell extends its effect, regalia strengthens the party's mental saves and damage, and a failed weapon interruption deals one damage. Unfinished benefits are labeled TBA. The full Tools build, 90 tests and 184 seconds in Sky Castle gameplay passed without logged errors.

## Level 7 and 9 proficiencies and Strike bonuses, 21 December 2026

The remaining 27 classes gain fixed ranks, save upgrades and applicable weapon specialization through level 10. Weapon group proficiency, Spirit Striking, Runic Optimization, Master Overdrive, the two third doctrines and eidolon scaling use the same combat and level-up paths. Further choices and class-specific abilities remain on the roadmap. Ringing Challenge's radius test failed once, passed on retry and now forces both targets to fail the save. The full Tools build, all 151 tests after that fix, a separate radius check and 184 seconds in Sky Castle gameplay passed without logged errors.

## Guardian progression, 21 December 2026

Ever Ready uses `CFFightStartedEvent` for a defensive opening reaction. Reaction Time reserves an extra Guardian reaction from level 7, spent before the ordinary one. The level 7 and 9 features raise Perception, Reflex, Fortitude and class DC, including Battle Hardened's save upgrade. The full Tools build, 63 tests and 184 seconds in Sky Castle gameplay passed without logged errors.

## Downtime fishing, 21 December 2026

The gear shop sells `CFFishingRod` for 10 copper. Click open water within four tiles, wait for a bite and use the rod or click again. Bread or cheese halves the wait. Bass and catfish have lengths and yield two cookable fillets. The RMC-14 fishing loop inspired the interaction. It has no Pathfinder prerequisites or rewards. The full Tools build, 24 tests including a connected cast and catch, and 184 seconds of Sky Castle gameplay passed without logged errors.

## Companion riding, 21 December 2026

All 25 companions with `mount: true` inherit `CFMountBase`. The owner clicks the mount with an empty hand to ride and clicks again or uses the unbuckle alert to get off. Stock `StrapVehicle` relays input while companion steering pauses. RMC-14 driver seats and Fallout 14 mount parenting were references. The full Tools build and 33 tests passed, including client steering and forced dismounts. Sky Castle ran for 184 seconds in gameplay without logged errors.

## Calm water and swimming, 20 December 2026

The stock `Resources/Prototypes/Entities/Tiles/water.yml` marks open water and excludes CF combatants from its contact slowdown. `CFWaterSystem` checks for bridges, keeps swimmers at the surface and submerges a prone creature away from shore. After held air runs out the stock respirator handles suffocation. `CFGrantSwim` and companion speeds feed `CFTerrainSystem`. RMC-14 and Trieste-Port-14 were design references. The full Tools build, 39 tests and a 184-second Sky Castle gameplay check passed without logged errors.

## Same-level burrowing, 20 December 2026

Add `CFBurrower` and `SpriteMovement` to a creature. The client overlays existing earth and animated clods on soft ground while player input or GOAP drives movement. Seven companions and the ghoul stalker use it. The full Tools build and 13 targeted tests passed, including a connected sprite and map check. Sky Castle ran for 184 seconds in gameplay without logged errors.

## Progression through level 10, 20 December 2026

Characters keep their original level 1–5 choices and can earn levels 6–10 through the sheet. The server validates later picks. Master skills start at 7, level 10 completes partial boosts, and all 12 caster tables reach rank 5. Class features, feats and spells still awaiting import remain on the roadmap. Concurrent level-up reports now use separate files. The full Tools build passed, 80 targeted tests passed and the local Sky Castle client stayed in gameplay for 184 seconds with no errors logged.

The finished phases, moved out of `roadmap.md` on 6 November 2026. It is history, so it is not loaded each session. Look here for why something was built the way it is.

Items that were still open went to `roadmap.md`, and their lines were removed here. A "How it landed" note can still mention a gap, and where that gap is still open it is listed in `roadmap.md`.

## Z-level test reliability, 20 December 2026

The stair tests now establish one real grapple with a high printed Athletics score. Both ladder critical-failure tests set the random seed immediately before the grip check so a natural 20 cannot improve the result. The Stage 5 suite ran all 246 cases with no skips.

## Why this order

1. **Effects first.** Spells, alchemical bombs, traps, auras, falling damage and property runes all need "hit an area, roll a save, apply something per degree of success". Building that once stops every later feature from growing its own copy, which is what happened to `CFSpellComponent`.
2. **Item rules before item ports.** If weapons and armor are ported before traits, Bulk and runes exist, every ported prototype has to be edited twice.
3. **Z-levels last, but independent.** They touch maps and transforms, not combat. They can start any time someone is free. Falling damage uses the Phase 1 damage effect.
4. **The rest of CP14 comes over too, under PF2e rules (Phase 3b).** Mapping furniture and props can start any time. Items you carry wait for Bulk and price from Phase 2. Nothing is ported that adds a game system PF2e does not have.
5. **Stock mechanics over HUD buttons (Phase 5).** The custom HUD stays, but anything SS14 already has a mechanic for moves onto it. The AI uses the same entry points, so this comes before it.
6. **AI last (Phase 6).** GOAP goals like "find a weapon" or "drink a healing potion" need actions it can call and items that say what they are. Steering and influence maps (6a, 6c) depend on neither and can start early. The AI respects Z-levels: one influence grid per map.

## Rebuild status (read this first)

The other machine's unpushed work was lost, so the items it had were re-imported from `crystall-punk-14` on this machine. The `[x]` ticks and "How it landed" notes below were written on that machine. Where this section disagrees with them, this section is right.

### Rebuilt here

- Foundation: CP14 audio (now with `Voice`), damage modifier sets, tools, sound collections, tags.
- Phase 2b maneuvers (`CFManeuverSystem`, shields, prone, grapple, pointing marks) and Phase 3 gear. Tested by `CFManeuverTest`, `CFGearPortTest`, `CFItemRulesTest`.
- Mapping props, world items, reagents, stacks, materials and construction graphs: about 820 prototypes under `Resources/Prototypes/_CF/Entities/Structures/Ported/` and `_CF/Ported/`.
- 127 `cp14-` locale strings in `Resources/Locale/en-US/_CF/ported.ftl`. They keep their `cp14-` keys.
- Roofs (`CFRoof`, client `CFRoofSystem`, `cf_toggleroof`) and wallmounts (`CFWallmount`, `CFWallRequired`, `CFNoRoofInTile`). Neither has its own test yet.
- Locks: every ported door, gate, safe and showcase has a grade and `keyId`. 38 keys, keyrings (`CFKeyRing`), and `CFPourDrawMode` / `CFPourInjectMode` for buckets and bottles. Tested by `CFPortedLockTest`.
- Afflictions: `cfAffliction`, `CFAfflictionSystem`, `!type:CFExposeAffliction`, `CFKillEffect`, printed Alcohol (`_CF/Afflictions/alcohol.yml`), timed clumsy, stupefied and sickened. Tested by `CFAfflictionTest`.

### Last check results

- Build: succeeded after the last C# change.
- YAML linter: 0 errors apart from "No localization". About 2,300 of those remain, nearly all feats and backgrounds.
- `CFPortedLockTest` 3 of 3, `CFAfflictionTest` 7 of 7. The other `CFLockTest` tests passed before the last lock data changes.
- `SpawnAndDirtyAllEntities` passes (5 November 2026, after Phase 5).
- Full CF suite, `SpawnAndDirtyAllEntities` and the guidebook tests, 5 November 2026: 420 of 422 passed. `RainWatersExposedCrops` showed as skipped and passes alone. `GuideEntryPrototypeTests.Validate("Chemicals")` failed (see Known bugs).

## Phase 0 — Housekeeping (done)

- [x] Fix doc paths. `carpfinder.mdc` now points at `.agent/`. The missing `hot-reload.md` and `CURSOR.md` references are gone; their content is in `Projectinstructions.md`.
- [x] Tile tool files renamed to `CFEditTileTool*.cs`, namespace `Content.Shared.CF.TileEditTool`.
- [x] Namespaces fixed: `Content.Server._CF.Temperature`, `Content.Server._CF.Materials` → `Content.Server.CF.*`.
- [x] RA0051: `[Dependency] private readonly` removed from every ported CP14 file (Temperature, Materials, Wallpaper, TileEditTool); those classes are `partial`.
- [x] `Content.Shared/_CF/Checks/`: `CFDegree` (was `CFStrikeDegree`), `CFDegrees.DegreeOfSuccess` (was on `CFMelee`), `CFDefenseType`, and `CFDefense` (moved from `Combat`). Skills, activities, Strikes and sanctuary use `CFDefenseType`.
- [x] `CFSpellSystem` uses `CFDefense.SaveModifier` instead of its own copy of the save math. `CFSpellDefense` stays for spell YAML and converts with `ToDefenseType()`.
- [x] `cfDamageType` prototype (`Resources/Prototypes/_CF/Damage/pf2e_damage_types.yml`, 15 Remaster types) with SS14 type, colour, hit sound and aliases. The SS14 damage mapping, default hit sounds, floating-number colours and resistance matching now read it.

Left over from Phase 0:

- [x] Delete the stub files on disk: `Content.Shared/_CF/Combat/CFDefense.cs`, `Content.Shared/_CF/TileEditTool/CP14EditTileToolComponent.cs`, `Content.Shared/_CF/TileEditTool/CP14EditTileToolSystem.cs` (each is a one-line comment).

## Phase 1 — General effect pipeline (split `CFSpellComponent`) (done)

`CFSpellComponent` holds about 50 fields. Area, save, damage, heal, buffs, riders, projectiles and the Prestidigitation menu are all on one component and in one 30 KB system. Split it into reusable pieces modeled on CP14's modular effects (`CP14SpellEffect`, `CP14SpellArea`, `CP14*ModularEffectEvent`), but resolved by PF2e degree of success.

### 1a. Effect base

- [x] `Content.Shared/_CF/Effects/CFEffect.cs`: `[ImplicitDataDefinitionForInheritors] abstract partial class CFEffect` with `Apply(IEntityManager, CFEffectArgs)`.
- [x] `CFEffectArgs`: `User`, `Source` (spell action, item, hazard), `Target`, `Position`, `Degree`, `Rank`/`Level`, `Dc`.
- [x] `CFEffectSystem`: runs effect lists. It must not keep mutable state (ECS rule).

### 1b. Components (each does one job)

| Component | Replaces on `CFSpellComponent` | Also used by |
|---|---|---|
| `CFAreaEffectComponent`: shape (burst, cone, emanation, line, square), `SizeFeet`, origin (caster or point), `IncludeSelf`, target filter (enemies, allies, all, whitelist), `MaxTargets` | `Area`, `AreaFeet`, `IncludeSelf`, `Friendly` targeting | bombs (splash), traps, hazards, auras, breath weapons |
| `CFTargetingComponent`: `RangeFeet`, delivery (self, creature, point, projectile), `ExtraTargets`, line of effect | `Delivery`, `RangeFeet`, `ExtraTargets` | thrown items, wands, activations |
| `CFCheckComponent`: defense (`CFDefenseType`), `BasicSave`, DC source (spell DC, class DC, item DC, fixed), attack/AC modifiers | `Defense`, `BasicSave`, `AttackBonus`, `TargetAcPenalty`, `FlatCheckDc` | bombs, poisons, hazards, skill actions |
| `CFDegreeEffectsComponent`: `criticalSuccess`, `success`, `failure`, `criticalFailure`, each a `List<CFEffect>` | every bool rider (`Sleep`, `Blind`, `Command`, `Charm`, `Calm`, `Frightened`, `Immobilize`, …) and `CFSpellRider` | anything with a check |
| `CFProjectileDeliveryComponent`: bolt prototype, homing, `MaxBolts` and the volley fields | `BoltPrototype`, `MaxBolts`, `ChosenBolts`, `Volley*` | magic missiles, thrown splash |
| `CFModeChoiceComponent`: generic "pick a mode before casting" | `TrickMenu`, `ChosenTrick` | variable-action spells, item activations |
| `CFHeightenComponent`: `perRank` and `atRank` effect deltas | hard-coded heightening | spells only |
| slim `CFSpellComponent`: spell id, rank, action cost, slot or focus spend | — | — |

Area geometry moves from `Spells/CFSpellGrid.cs` to `Effects/Areas/CFAreaGrid.cs`. The math is already right; it needs a new home and name, not a rewrite.

### 1c. Effect types (first set)

- [x] `Damage` (dice, flat, `cfDamageType`, add ability mod, basic save scaling, persistent damage)
- [x] `Heal` (dice, flat, vitality)
- [x] `ApplyCondition` (condition id + value + duration). Uses the existing `CFConditionSystem`.
- [x] `Bonus` (AC, attack, save, skill; type: status, circumstance or item; duration). Replaces `AcBonus`, `SaveBonus`, `ExtraWeaponDie`, `EnlargeDamage`.
- [x] `Resistance` / `Weakness`
- [x] `ActionCap` (quickened or slowed)
- [x] `ForcedMovement` (push or pull in feet)
- [x] `Spawn`, `Sound`, `Popup` (cosmetic telegraphy, as in CP14)
- [x] `Nested` area: an effect that runs an area, so a bomb can hit a primary target and splash.

### 1d. Migrate and verify

- [x] Convert every spell in `Resources/Prototypes/_CF/Spells/{0,1,2,3}` to the new components.
- [x] Integration tests for one spell per delivery: Force Barrage (projectile volley), a cone, a burst, an emanation, a Will save with condition, a heal.
- [x] Delete the dead fields and enums from `CFSpellComponent`.
- [x] Update `ss14.md` (HUD and spell section) with the new layout.

### How it landed

- Code is in `Content.Shared/_CF/Effects/` (`CFEffectSystem` plus `.Projectiles` and `.Damage` partials). Effect classes are in `Effects/Types/` and are written in YAML as `!type:CFDamageEffect`, `!type:CFApplyConditionEffect`, and so on.
- `CFDegreeEffectsComponent` has two lists besides the four degrees. `effects` runs on every target, and damage there scales itself (attack: miss 0, crit ×2; basic save: 0 / ½ / 1 / ×2). `landed` runs when the check went the user's way.
- Heightening data lives on the effects (`heightenDice`, `heightenFlat`). `CFHeightenComponent` holds the schedule (`baseRank`, `interval`) and `atRank` extras. Cantrips resolve at half the caster's level, rounded up. Slotted spells resolve at their own rank until casting from a higher slot exists.
- Bonuses are in `CFBonusesComponent` and `CFBonusSystem` and use remaster stacking: per type, the highest bonus and the worst penalty count. They replace `CFSpellStatusComponent`. Resistances, weaknesses and persistent damage (DC 15 flat check every 6 s) are in the same system.
- Prestidigitation is `CFModeChoice` plus a `CFPrestidigitation` marker. Object modes use a per-mode whitelist.
- Every spell kept its old numbers and degree behaviour, so the conversion is checkable. Places where the old behaviour is not remaster rules (fear on a success, Bless also adding to saves) are now YAML edits.
- Not done: `CFDcSource.Item` (needs item level, Phase 2). Line of effect is a `CFTargeting` flag but no spell turns it on yet.
- Tests: `Content.IntegrationTests/Tests/_CF/Effects/CFEffectPipelineTest.cs` runs on the dev map (`/Maps/Test/dev_map.yml`, gameMap `Dev` in `Resources/Prototypes/Maps/debug.yml`).

## Phase 2 — Item rules foundation (done)

Today melee and ranged weapon components duplicate the damage fields, traits are split between booleans (`Finesse`, `Agile`) and a `CFTrait` list, and armor has no check penalty, Speed penalty or Strength requirement.

### Weapons

- [x] `CFWeaponComponent` (shared): damage dice and die, `cfDamageType`, category (unarmed, simple, martial, advanced), group (sword, axe, bow, …), hands (1, 1+, 2), traits with values.
- [x] `cfWeaponTrait` prototype with an optional value: agile, finesse, deadly d10, fatal d12, reach 10, thrown 20, versatile P, two-hand d12, forceful, sweep, backstabber, trip, shove, disarm, propulsive, volley 30, reload 1, nonlethal.
- [x] `CFMeleeWeaponComponent` keeps reach only. `CFRangedWeaponComponent` keeps range increment, reload and ammo.
- [x] `CFStrikeWeaponStats` is built from traits, not booleans. Each trait is applied by a handler in `CFStrikeSystem`.

### Armor and shields

- [x] `CFArmorComponent`: category (unarmored, light, medium, heavy), AC bonus, Dex cap, check penalty, Speed penalty, Strength threshold, group (cloth, leather, composite, chain, plate), traits (bulwark, flexible, noisy, comfort).
- [x] Armor Speed and check penalties apply unless Strength meets the threshold. This replaces CP14's `ClothingSpeedModifier`.
- [x] `CFShieldComponent`: add HP, Broken Threshold and a broken state. Raise a Shield and Shield Block already exist.

### Runes, Bulk, other item data

- [x] `CFWeaponRunesComponent`: potency +1 to +3, striking (1 to 3 extra dice), property rune ids. Property runes are `CFEffect` lists on hit or crit.
- [x] `CFArmorRunesComponent`: potency, resilient.
- [x] `CFBulkComponent` (negligible, L, 1, 2, …). Encumbered at more than 5 + Str Bulk (clumsy 1, −10 ft Speed); you cannot carry more than 10 + Str. SS14 item size stays for storage grids.
- [x] Item level and rarity on items (`CFItemComponent` or on `CFItemPrice`).

### How it landed

- Weapons: `CFWeapon` (dice, die, `cfDamageType`, category, group, hands) with `CFMeleeWeapon` (reach) or `CFRangedWeapon` (range increment, reload). Reload is a weapon stat, not a trait; each shot costs 1 + reload actions.
- Traits: instead of a new `cfWeaponTrait` kind, the existing `cfTrait` prototypes got `rule`, `value` and `damageType` fields (`DeadlyD10` is `rule: Deadly, value: 10`). Weapons and armor list them on `CFTrait`, which the shop already shows. `CFWeaponTraits.From` resolves them, and `CFStrikeSystem` applies each rule. Versatile picks the type the target is weakest to.
- Strikes: critical hits now double everything (they used to double only the dice), then add deadly or fatal dice. Fists are agile, finesse and nonlethal, as in the remaster. Weapon potency is an item bonus and does not stack with other item bonuses to attack. Striking and the runic weapon spell do not stack.
- Armor: `CFArmorSystem` recomputes AC on equip and unequip, and only for characters (`CFCombatant.ArmorFromEquipment`). Check penalty, Speed penalty (from the new `CFCombatant.SpeedFeet`), Strength, flexible and noisy are all applied. Bulwark and comfort are labels until Reflex saves against specific effects exist.
- Shields: hit points, Broken Threshold, broken (no AC, no block), destroyed at 0. The shield takes the damage that gets past its Hardness.
- Runes: `CFWeaponRunes` (potency, striking, property runes as `cfPropertyRune` prototypes with `CFEffect` lists; Flaming, Frost, Shock, Corrosive, Thundering) and `CFArmorRunes` (potency, resilient as lasting item bonuses in `CFBonusSystem`).
- Items: `CFItem` (level, rarity) and `CFBulk` in `Content.Shared/_CF/Items`. `CFEncumbranceSystem` makes creatures encumbered (clumsy 1, −10 ft) and refuses pickups over the maximum. Clumsy lowers AC, Reflex, ranged attacks and Dex checks.
- Monster stat blocks: the kobold's +1 attack moved from the spear and sling items (which gave players +1 too) to `CFCombatant.StrikeAdjustment`.
- Tests: `Content.IntegrationTests/Tests/_CF/Combat/CFItemRulesTest.cs` on the dev map. Shared map helper: `Tests/_CF/CFDevMap.cs`.

## Phase 2b — Action mechanics (done)

Shield and Shove came off the action bar and moved to the hands, as in SS14. See "Shields" and "Shove and Disarm" in `codebase.md`.

- [x] Remove `CFActRaiseShield` and `CFActShove` from the radial actions.
- [x] Shields have an active state, `CFShieldComponent.Raised`. Use in hand raises (1 action) or lowers (free). It lasts until lowered, let go of, or broken, and works from either hand.
- [x] Combat mode right-click with an empty hand: Disarm if the target holds something, otherwise Shove. Rolled with PF2e rules instead of stock's random chance.
- [x] Combat mode right-click with a shield: Shove.
- [x] Shields are d4 melee weapons (shield bash), so left-click works with one in hand.
- [x] Weapons with the `Shove` or `Disarm` trait use that maneuver on right-click. A weapon with `Sweep` keeps its wide swing instead.
- [x] Remove Trip from the HUD. Three successful shoves in a row knock the target prone. This strays from PF2e on purpose.
- [x] Remove Grapple from the HUD. Pulling a living enemy rolls Grapple; friends, allies, downed creatures, and objects pull for free.
- [x] Remove Hunt Prey, Exploit Vulnerability, and Devise a Stratagem from the HUD. Pointing at a living enemy marks them.
- [x] Add Escape. A grabbed creature that tries to move spends an action to break free. NPCs try once a turn.
- [x] Prone is the stock knockdown: off-guard, −2 to attack rolls, and 1 action to stand. Players stand with C; NPCs stand once they have an action.
- [x] Shove degrees match Player Core: 5 feet, 10 feet on a critical success, and the shover falls prone on a critical failure.

Tests: `Content.IntegrationTests/Tests/_CF/Combat/CFManeuverTest.cs` on the dev map.

## Phase 3 — Port CP14 weapons, armor and gear (done)

Approach for every item:

1. New prototype under `Resources/Prototypes/_CF/Entities/...` with a `CF` id, parented to a `CFBaseWeapon<Group>` or `CFBaseArmor<Category>`.
2. Keep the sprite path pointing at `Resources/Textures/_CP14/...` with its `meta.json` license. Do not copy art under `_CF` (same rule as ancestry sprites).
3. Drop CP14-only rules: sharpening, combo bonus damage, self-damage, mana-cost modifiers, flat `Armor` coefficients, `ClothingSpeedModifier`. Replace them with PF2e stats.
4. Price from the PF2e item. Add it to shop or loadouts.

### Mapping (first pass)

| CP14 | CarpFinder (PF2e) |
|---|---|
| `dagger.yml` | Dagger: d4 P, agile, finesse, thrown 10, versatile S |
| `rapier.yml` | Rapier: d6 P, deadly d8, disarm, finesse |
| `skimitar.yml` | Scimitar: d6 S, forceful, sweep |
| `sword.yml` | Longsword (the current `CFLongsword` moves onto the CP14 sprite) |
| `twoHandedSword.yml` | Greatsword: d12 S, versatile P |
| `warAxe.yml` | Battle axe: d8 S, sweep |
| `warHammer.yml` | Warhammer: d8 B, shove |
| `spear.yml` | Spear: d6 P, thrown 20 (merge with `CFSpear`) |
| `Tools/hammer`, `pickaxe`, `shovel` | Light hammer and pick as weapons; shovel as improvised (−2, d6 B) |
| `shield.yml` / `shieldBuckler.yml` / `towerShield.yml` | Wooden shield (+2, H3, 12 HP) / Buckler (+1, H3, 6 HP) / Tower shield (+2, take cover +4) |
| `bow.yml` | Shortbow, plus the longbow (merged with `CFLongbow`). The ice bow waits for magic items. |
| `lightCrossbow.yml` / `crossbow.yml` | Crossbow / heavy crossbow (reload 1 / reload 2) |
| `Ammunition/arrows`, `crossbowBolts`, `spike` | Arrows, bolts; spikes as darts |
| `Magic/twoHandedStaffs.yml` | Staff (d4 B, two-hand d8); spellcasting staves later |
| `OuterClothing/armor.yml` bone armor | Hide armor (medium, +3, Dex +2) |
| chainmail | Chain shirt (light) and chain mail (medium) |
| cuirass | Breastplate (medium, +4, Dex +1) |
| infantry cuirass | Half plate (heavy, +5, Dex +1, Str +3) |
| Head / Gloves / Shoes armor pieces | Cosmetic, or folded into a full armor set: PF2e has no per-slot AC |
| `PetArmor` | Light barding (+1, Dex +5, −1, −5 ft, Str +3, Bulk 2, 10 gp) |

Not ported now: modular crafting (`ModularCraft`), chemical weapon coating (keep for injury poisons later), execution.

### How it landed

Every number was checked against the Player Core rows on Archives of Nethys. `CFGearPortTest` holds them as a table.

- Weapons: 14 melee, 5 ranged and the dart, on `CFBaseWeapon<Group>` plus a carry base (`CFBaseWeaponCarryBelt` or `CFBaseWeaponCarryNeck`) in `Objects/Weapons/_base.yml`. `CFLongsword`, `CFSpear`, `CFLongbow` and `CFSling` moved onto the same bases and CP14 sprites. The hatchet and sickle came along from `dagger.yml`.
- CP14's two-handed war axe, war hammer and spear are one-handed here, because their PF2e items are. They lost `Wieldable`.
- Hands: `hands: Two` weapons need `Wieldable` plus `MeleeRequiresWield` or `GunRequiresWield`, so the hand count is enforced. A test checks every prototype.
- Improvised: `CFWeapon.Improvised` is a −2 item penalty to attack (`CFMelee.AttackBonus`). The shovel is simple, as Player Core says. It has no price because none is printed.
- Crossbows: both are 2 hands, with their own `CFBolt` tag, `CFBolt` ammo and `CFBoltCaseFilled`. CP14's big bolts and gold, copper and mithril bolts are gone; PF2e has one bolt.
- Armor: `CFChainShirt`, `CFHideArmor`, `CFChainMail`, `CFBreastplate`, `CFHalfPlate` on `CFBaseArmor<Category>`. The bascinet and iron girdles are cosmetic.
- Shields: `CFWoodenShield`, `CFBuckler`, `CFTowerShield`. `CFShield.SpeedPenalty` applies while held and Strength does not reduce it. `CFShield.TakeCoverBonus` adds a Take Cover verb to a raised tower shield: 1 action, +4 instead of +2, ended by moving, attacking or lowering it.
- Loadouts: everything with a price is in the builder shop. The staff and sling cost nothing, so the shop hides them.
- Fixed on the way: the sling was d4, and its printed die is d6. `CFRatWearable`, `CFFireplaceFuel` and `CFFitInMortar` were used but never defined, which stopped the spawn-everything tests at the first entity that used them.

Left over from Phase 3:

## Phase 3b — Port the rest of CP14 (world, mapping and RPG content)

Goal: bring over every CP14 prototype file that fits a Pathfinder 2e game, together with the components it needs. The first priority is general items for mapping: beds, barrels, boxes, crates, tables, chairs, shelves, doors, windows, walls, floors, flora and decorations. Each one is updated to our code and our rules. CP14's own game systems do not come with them.

### The rule: RPG mechanics yes, new game systems no

Port it if:

- PF2e already has a rule for it. Use that rule: a lock is Pick a Lock (Thievery against the lock's DC), forcing a door is Force Open (Athletics), and fire is fire damage plus persistent fire.
- It is world flavour that works through checks, conditions and effects we already have. Drinking from a barrel and getting drunk is fine: a drink is a consumable whose `CFDegreeEffects` applies a condition (for example sickened or stupefied) after a Fortitude save.

Do not port it if it adds a mechanic that steers away from PF2e:

- New antagonists or win conditions: Vampire (blood drinking, vampire clans), BloodMoon, CP14 game rules, objectives and antag roles.
- A second progression or resource system: mana (`MagicEnergy`, `MagicManacostModify`, `MagicWeakness`, `MagicEssence`), CP14 skill trees (`Skill`), memory points. PF2e uses spell slots, focus points, skills and feats.
- CP14 religion and gods (`Religion`, god touch and renounce spells). PF2e deities come later as data on the character (cleric, champion).
- Server or meta features: `Sponsor`, `JoinQueue`, `Respawn`, `Discord`.

If you can't tell which side something falls on, add it to "Decided" below as an open question and leave it out until the user decides.

### Approach for every prototype

1. New file under `Resources/Prototypes/_CF/...` with `CF` ids, following the prototype-id rules in `Projectinstructions.md`. Sprites stay under `Resources/Textures/_CP14/...` with their `meta.json` license.
2. Use our components first: `CFEffect` lists for anything a consumable or interaction does, `CFCheck` for any roll, `cfDamageType` for damage, `CFBonusSystem` for bonuses, Phase 2 Bulk, price, item level and rarity on carried items, and `CFCombatant` stat blocks (AC, HP, saves at the creature's level) for creatures.
3. Port a CP14 component only when the prototype needs it and we have nothing equivalent. Rename it to `CF`, use the `Content.*.CF.*` namespace, drop `readonly` from `[Dependency]` and make the class `partial`. Add a header comment crediting CP14. Strip any part of it that belongs to a rejected system above, such as mana costs or skill-point gates.
4. Remove CP14-only fields from the YAML instead of leaving them dead.
5. Check the result against https://2e.aonprd.com/ (price, Bulk, level, DCs).

### What to bring over

| CP14 | Treatment |
|---|---|
| `Entities/Structures/Furniture`, `Storage`, `Decorations`, `Flora`, `Fence`, `Roof`, `Windows`, `Walls`, `Floor`, `Doors`, `well.yml`, `lighthouse.yml` | Port for mapping. Objects get Hardness and HP from the material (`CFCombatBridge`). Locked doors and chests use Pick a Lock / Force Open. |
| `Tiles`, `Decal`, `Palettes`, `Parallax`, `Maps` | Port for mapping. |
| `Objects/Consumable`, `Reagents`, `Flavors`, `Chemistry`, `Cooking` | Port. Food and drink effects become `CFEffect` lists (alcohol: Fortitude save, a condition on failure). Healing items use the PF2e potion and elixir numbers. |
| `Objects/Tools`, `Materials`, `Stacks`, `Bureaucracy`, `Carpet`, `Keys`, `LockKey`, `Misc`, `Fun`, `Wallpaper` | Port with Bulk, price and level. Tools that are also weapons follow Phase 3. |
| `Workbench`, `Recipes` | Port as crafting stations. Crafting uses the PF2e Crafting check and formula rules, not CP14 skill gates. |
| `Farming`, `DayCycle`, `Weather`, `Temperature` | Port. Extreme heat and cold are PF2e environmental damage (GM Core gives no save). |
| `Economy`, `Currency`, `Trading` | Port onto PF2e coins (cp, sp, gp, pp) and our shop. |
| `Mobs` (animals, monsters) | Port bodies and sprites. Stats come from a PF2e creature of a matching level. Drop CP14 special abilities that have no PF2e equivalent. |
| `ZLevel`, `zLevelLadders.yml` | Phase 4. |
| `Demiplane`, `Procedural` | Port as an adventure-site generator (see Decided). |
| `MagicLantern`, `MagicVision`, `AuraImrint` | Rework as light, detect magic and read aura (see Decided). |

### Decided

- `Demiplane` and `Procedural` (generated dungeon instances): **keep, as an adventure-site generator.** Rooms, hazards, traps and creatures inside follow PF2e: creature and hazard levels chosen from the party level (encounter budget), traps and hazards on `CFAreaEffect` + `CFCheck` + `CFDegreeEffects`, and loot from PF2e treasure by level. CP14 mana, skill-point and religion hooks in these systems are removed.
- `MagicLantern`, `MagicVision`, `AuraImrint`: **rework as PF2e items and spells.** Magic lanterns become light sources (the light cantrip, an everburning torch, or a lantern item). Magic vision becomes detect magic. Aura imprints become read aura. They use our spell actions and effect pipeline, not CP14 mana.

- CP14 alchemy (magic essences, `Target Effects` reagents, 67 reactions, cauldron brewing): **open question.** PF2e alchemy is the Crafting skill and formulas, not mixing reagents, so this may be a new game system. Left out until decided.

### Checklist

- [x] Mapping props: furniture, storage (barrels, boxes, crates), decorations, scenery flora, doors, windows, fences, roofs, walls, floors, carpets, tiles, decals and palettes.
  - Doors are unlocked until locks land (the row below). Gatherable plants and crops wait for farming. Furnaces and workbenches wait for crafting. Crystal wall lamps wait for magic lanterns. The blood parallax stays out with BloodMoon.
  - Mannequins use the human inventory template: CP14's partial template has slots we do not.
  - Objects get Hardness and HP through `CFWood`, `CFWoodStructural`, `CFRock`, `CFRockStructural`, `CFMetallic` and `CFMetallicStructural` in `Damage/materials.yml`.
  - `CFRoofComponent` and the client `CFRoofSystem` hide roofs while you stand under one. `cf_toggleroof` toggles them.
- [x] Consumables, reagents and drinks on `CFEffect` (alcohol and drunkenness as a save and a condition).
  - Food, drinks, mugs, bottles, cutlery, plates, flavors and the food and drink reagents are ported. Food and drink fill hunger and thirst as stock does. CP14's SS14 healing, mana and stamina effects are removed.
  - Alcohol is the printed item (Gamemastery Guide): a `cfAffliction` with DC 12 Fortitude, 10 minute onset, and 7 stages up to unconscious and death. Stage 1's bonus against fear has no stat to land on yet, so it only shows a popup. Stock slurred speech stays as flavour.
  - `CFAfflictionSystem` runs any staged affliction, and `!type:CFExposeAffliction` lets a reagent trigger one. Poisons and diseases can use the same pieces.
  - New conditions: timed clumsy, stupefied and sickened. Stupefied does not yet affect spell attacks, spell DCs, or the flat check to cast.
  - Not ported here: monster toxins (creatures row), cooking pots and their recipes (crafting row), smoking pipes and chromium jelly (they need plants from the farming row).
- Part done, the rest is in `roadmap.md`: Tools, materials, keys and locks (Pick a Lock / Force Open).
  - Doors were ported without their locks. `Entities/Structures/Doors/Locked` and every `CP14Lock` were left out, so all doors open freely until this row adds locks back.
  - Locks landed in `Content.Shared/_CF/Locks`: `CFLock` on top of the stock `Lock`, `CFKey`, `CFThievesToolkit`, `CFCrowbar`, Pick a Lock and Force Open verbs, and the five Player Core grades as parents (`CFLockPoor` to `CFLockSuperior`). CP14's key shapes, key file and lock editor are dropped: PF2e has no such minigame, and a key matches on `keyId`.
  - Still to do for locks: give the ported doors, chests, gates and safes a grade and a `keyId` (`Doors/Locked`, `Keys/Catalog`), keyrings, portable lock items, repairing a broken toolkit, and shoddy improvised picks. A critical Force Open unlocks but does not swing the door open.
  - Tests: `Content.IntegrationTests/Tests/_CF/Locks/CFLockTest.cs`.
- Part done, the rest is in `roadmap.md`: Workbenches and recipes on the PF2e Crafting rules.
  - The system landed: `Content.Shared/_CF/Crafting`, `Content.Server/_CF/Crafting/CFWorkbenchSystem`, `Content.Client/_CF/Crafting`. A character learns a formula by reading a formula item in hand, and a bench lists only the known recipes it can make. Materials are placed on the bench. Materials and craft seconds are CP14's.
  - Kept from PF2e: trained in Crafting, item level no higher than yours, master from item level 9, legendary from 17, DC by level plus rarity, failure salvages everything, critical failure ruins 10% (rounded up).
  - Dropped on purpose: every rule measured in days (setup, extra days to cut cost) and paying half the Price in materials. A critical success therefore gives nothing extra over a success.
  - The stock crafting menu needs training in Crafting. `CFConstructionGateSystem` hides it on the client and `ConstructionSystem` refuses the requests on the server. Things without `CFCombatant`, such as admin ghosts, keep it.
  - Recipes: 21 of CP14's 179 are in `Resources/Prototypes/_CF/Crafting/recipes.yml`. The rest make items this branch does not have, so add them as those items land. `CFWorkbench` itself has no recipes yet, because all 37 of its results are missing. The 8 vampire recipes stay out. The cooking table waits for cooking.
  - Not done: Alchemical Crafting and Magical Crafting feat checks (no such recipes yet), batches of consumables, repairing items, `CP14StackGroup` and solution requirements, and reverse-engineering formulas.
  - Decided: the basic crafter's book keeps teaching every common level 0 recipe, as in PF2e. Learned formulas last one round, because nothing carries over between rounds yet.
  - The anvil (5 iron bars) and furnace (10 stone) construction costs are ours. CP14 has no anvil graph, and its furnace needs iron, which only a furnace makes.
  - Tests: `Content.IntegrationTests/Tests/_CF/Crafting/CFCraftingTest.cs`.
- [x] Farming, weather, day cycle, temperature.
  - One map component runs all of it: `CFOutdoors` (`Content.Shared/_CF/Outdoors`, `Content.Server/_CF/Outdoors`). Put it on a map, or run `cf_outdoors [CFOutdoorsTemperate|CFOutdoorsArctic|CFOutdoorsDesert]` on the map you stand on. Presets are in `Resources/Prototypes/_CF/Outdoors/presets.yml`. The Dev map does not have it, because it is a station in space.
  - Day cycle: `CFWorldClock` is the single source (14 world hours of day, 10 of night, 6 real hours in all, starting at dawn). `CFOutdoorsSystem.IsDay` reads it. The map gets a stock `LightCycle` of the same length with noon lined up to the middle of the day. The stock curve is symmetric, so light is close to the 14/10 split, not exact.
  - Temperature: GM Core's table in `CFEnvironmentRules`, on the world clock, so "every 10 minutes" is 2.5 real minutes. Damage uses the low end of each category (minor 1d6, moderate 4d6). GM Core gives no save, so there is none. Fatigue intervals are left out: they are for overland travel and there is no fatigued condition yet. Cold-weather and desert clothing work as printed; desert clothing does nothing over armor. Both use the outer clothing slot, so they replace armor there for now.
  - Sheltered means `SharedWeatherSystem.CanWeatherAffect`: a stock `Roof`, a `BlockWeather` entity, or a tile without `weather: true`. When the CF roofs from the mapping row arrive, they need `BlockWeather`.
  - Weather: rain, storm, mist, light snow and heavy snow are stock weather status effects (`Outdoors/weather.yml`). Rain and storms water exposed crops and put out exposed fires. Storm lightning is not ported. PF2e weather penalties (concealment in fog, Perception in rain) are not added; mist and snow are visual.
  - Farming: `Content.Server/_CF/Farming/CFFarmingSystem`. The fork turns dirt or grass into a seedbed, seeds go in the seedbed, sun gives energy, water gives resource, and crops are picked by hand. All 10 CP14 crops are in `Entities/Structures/Farming/crops.yml`. Cucumber, pepper and tomato regrow. CP14's metabolizer prototype is folded into `CFPlant`: only water counts.
  - Whole vegetables are in `Entities/Objects/Farming/produce.yml`. If the Consumables port uses the same `CFFood*` ids, delete that file. Slices and cooked versions wait for cooking. Wild plants wait for the alchemy decision.
  - Seed (5 cp) and fork (2 sp) prices are ours: PF2e does not print them.
  - Tests: `Content.IntegrationTests/Tests/_CF/Outdoors/CFOutdoorsTest.cs`.
- [x] Currency and trading on PF2e coins.
  - Physical coins: `CFCopperCoin`, `CFSilverCoin`, `CFGoldCoin`, `CFPlatinumCoin` (`Entities/Objects/Economy/coins.yml`) with the `CFCoin` value. The purse stays the money the shop spends. Use a coin stack in hand to pocket it; the "Take out coins" verb on yourself turns purse money back into coins to hand over or drop. `CFCoinSystem` does both, and nothing is lost going either way.
  - Selling: `CFMerchantCounter`. Place goods on it, open it, and press Sell. `CFMerchantSystem` pays half Price into the seller's purse. `CFItemPrice.FullResale` marks what sells in full (Player Core: gems, art objects, raw materials). A bag with things in it, or anything without a price, stays on the counter. Browse the shop opens `CFShopWindow`.
  - Gems: ruby, emerald, sapphire and topaz from CP14's jewelry, as Player Core precious stones. Each grade's Price is a roll, so these use the average (250 gp, or 125 gp for topaz).
  - Left out on purpose: CP14's trade factions, reputation, contracts, shifting station prices and buy positions. PF2e has none of them. The currency converter and wallet are not needed, because the purse makes change.
  - Not done: raw materials have no price, so they cannot be sold. Giving stack prototypes a Price needs a shop fix first: the shop charges the listed price per prototype, whatever the stack holds, so `CFIronBar10` would be a bargain. Also not done: coin Bulk (1,000 coins is 1 Bulk), art objects, coins as monster loot, and looting a purse from a body.
  - The in-game shop is for merchants, who are players. The `CFMerchant` job grants `CFShopAccess`, which shows the character menu Shop tab and the counter's Browse button, and `CFShopSystem.Purchase` refuses anyone without it. Merchants can buy anywhere. Everyone else buys from them with coins, and can still sell at a counter. The lobby builder shop is separate and open to all.
  - Tests: `Content.IntegrationTests/Tests/_CF/Shop/CFEconomyTest.cs`.
- Part done, the rest is in `roadmap.md`: Creatures with PF2e stat blocks.
  - The stat block system landed. `CFCombatant` has `printedFortitude`, `printedReflex`, `printedWill`, `printedPerception`, `printedAttack` and `printedDamage`, which override the derived values. Before this, every monster rolled Commoner saves and Perception, whatever its YAML comment said.
  - Monsters set `diesAtZeroHp`: PF2e monsters die at 0 HP, with no dying track. Defeating one raises `CFCreatureDefeatedEvent`, and `CFExperienceSystem.AwardCreature` gives the killer's company XP from the adversary table. A kill by a hazard or the climate gives none.
  - Immunities and printed resistances are `CFResistances` entries in YAML. `expires` 0 means permanent. Immunity to a damage type is `amount: 9999`.
  - Seven creatures so far, in `Entities/Mobs/Creatures/creatures.yml`, all from Monster Core or Monster Core 2: giant rat, boar, grizzly bear, giant frog, hunting spider, sewer ooze, velociraptor. The kobold warrior has its printed saves now too. `CFCreatureTest` holds their numbers as a table.
  - Each creature has one Strike, its first printed melee Strike. A second Strike needs a way to pick between attacks. Special abilities wait for the planned better AI, not for this row. They are not in: Grab, venom and disease, Ferocity, charges, Pack Attack, Filth Wave, the ooze's extra acid. The stat block comment on each creature lists what is missing. Immunity to critical hits and precision is not in either.
  - Size does not change a creature's body yet, so the Large bear is a Medium body.
  - No CP14 AI differences: all use `SimpleHostileCompound` and hunt on sight. CP14's retaliating herd animals are not ported.
  - Skeleton Guard (Monster Core p. 312) landed as `CFMobSkeletonguardMelee` and `CFMobSkeletonguardRanged` on the stock skeleton body, in `Creatures/undead.yml`. They run on stock AI and work with GOAP. Stat blocks with hands and weapons now have what they need: `printedSkills`, `CFConditionImmunity`, `CFVoidHealing`, `CFArrowSupply`, and `CFArcherCompound` for bows. `importcreatures.md` is the guide. Tests: `CFSkeletonguardTest`. They have not been looked at in a real client.
  - Still to port: livestock (pig, sheep, rabbit, cat; there is no printed stat block for most), zombies (they need CP14's humanoid species), watchers, spineguard, flem, cackle, bone hound, mole, myconids, ice spectre, whistler, mosquito, hydra, fairy. CP14-only monsters need a PF2e creature of a matching level chosen first.
  - Boar and bear drop CP14's leather, scraps and bone when butchered. Meat waits for the Consumables port.
- [x] Adventure-site generator from `Demiplane` / `Procedural` with PF2e encounter levels, hazards and treasure.
  - `CFAdventureSiteSystem` (`Content.Server/_CF/Adventure`) builds a site on a new map from an `adventureSite` prototype (`Resources/Prototypes/_CF/Adventure/sites.yml`). `CFAdventureRift` generates it the first time someone touches it, sized to their company (highest level, number of characters), then becomes a two-way portal.
  - It uses stock dungeon layers, not CP14's. CP14's location and modifier selection, demiplane map UI, ghost-role danger, mana and religion hooks are all left out.
  - Encounters: `CFEncounterRules` holds GM Core's XP budget (Low 60, Moderate 80, Severe 120, Extreme 160, with the character adjustment) and Treasure by Encounter. `PlanEncounter` spends the budget on the site's creature pool, only within 4 levels of the party, and never overspends. The site's `encounters` list runs from the entrance to the deepest point by walking distance.
  - Treasure is all coin at each encounter's spot. GM Core splits it into permanent items, consumables and currency; items by level are not in yet.
  - Hazards are placed apart from the budget, within 4 levels of the party. GM Core counts them inside an encounter's budget.
  - Only the largest connected patch of floor is used, so nothing spawns on an island nobody can reach. `WallIn` encloses the floor.
  - One site so far: `Cave`. It has no rooms: stock room layouts need prefab atlas maps. Its pool tops out at level 3, so a party above level 7 gets no creatures. More creatures fix that.
  - `CFSiteWallStone` exists only because `CFWallStone` needs `CFRockStructural`, from the materials port on another branch. Swap it back after merging.
  - Generated maps are not cleaned up, so each rift's map stays until the round ends.
  - Every generated map calls `CFOutdoorsSystem.ApplySkyWorld`: CF is floating islands in the sky, so maps get breathable air (`CFSkyWorld`), never space.
  - Tests: `Content.IntegrationTests/Tests/_CF/Adventure/CFAdventureSiteTest.cs`.
- [x] Magic lanterns, magic vision and aura imprints reworked as light, detect magic and read aura.
  - `CFMagicSenseSystem` (`Content.Shared/_CF/Magic`). The three cantrips were popups; now they work. `IsMagical` means the `Magical` trait, the `CFMagical` tag, or any weapon or armor rune.
  - Light: an orb attached to a creature or object, as printed. Bright 20 feet and dim 20 more, 60 and 60 from rank 4, four at once, and casting it on your own light dismisses it. It cannot be placed on bare ground, and Sustain to move it is not in: recast instead.
  - Detect Magic: a 30-foot pulse that skips what you carry and your own lights. Rank 3 tells the strongest level. Rank 4 marks the source with a popup only you see. The illusion rank rule is not in, because no illusions exist yet.
  - Read Aura: whether the target is magical. Cast time is the usual action, not the printed 1 minute, and it reads one target at any rank. Identify Magic and its +2 are not in.
  - Lanterns: `CFEverburningTorch` (15 gp, level 1, magical), `CFHoodedLantern` (7 sp, no oil use), and `CFWallLamp` for mapping, on CP14's torch, crystal lamp and wall lamp art. CP14's crystal slots and energy are gone.
  - Left out on purpose: CP14's magic vision overlay, status effect and residue markers, and aura imprints. PF2e has no trail of spell residue or per-person aura signature.
  - The everburning torch entry found is the legacy Core Rulebook one. Check its numbers if a remaster entry turns up.
  - Tests: `Content.IntegrationTests/Tests/_CF/Magic/CFMagicSenseTest.cs`.

## DM scene tools (done)

- `CFNarateTrigger` (`CFNarate`) tells each player its text once when they come within `radiusFeet` (default 15 feet, 3 tiles). Only living bodies with a player count. It is a hidden marker: use `showmarkers` to see it.
- `CFSkillCheckTrigger` (`CFSkillCheck`) offers each skill in `skills` on right-click, rolls against `dc`, and shows the message for that degree. It has to stay visible, because players cannot right-click what they cannot see. Add `CFSkillCheck` to any object to put the check on that instead.
- Both are edited live with VV and save with the map. `skills` is one comma-separated line, because VV cannot add to a list. Perception works as a skill. `oncePerPlayer` (default true) limits each player to one roll. Who has heard or rolled is not saved, so a loaded map starts fresh.
- Signals: the ports `CFNarated`, `CFSkillCriticalSuccess`, `CFSkillSuccess`, `CFSkillFailure` and `CFSkillCriticalFailure` link to anything with a sink, such as doors. Code can listen to `CFNaratedEvent` and `CFSkillCheckRolledEvent` instead. Traps and monster spawners have no sink yet.
- Code: `Content.Server/_CF/Scene/CFSceneSystem`. Tests: `Content.IntegrationTests/Tests/_CF/Scene/CFSceneTest.cs`.
- The dev map cannot be saved cleanly: a stock `PackageDelivery` entity points at a missing entity.

## Phase 4 — Z-levels (verticality) (done)

Levels are separate maps in a stack, linked by stairs, ladders and holes. No engine change was needed.

- [x] `CFStationZLevels` (`Content.Server/_CF/ZLevels`) on a station: `defaultLevel`, `levels` (level number to map path), `levelHeightFeet` (10). `CFZLevelSystem` loads them on `StationPostInitEvent`.
- [x] `CFZLevelAutoPortal`: place an `AutoLink` stair or ladder and it builds the other end at the same position on the next level.
- [x] `cf_combinezlevels <map> <map> ...` (bottom up) stacks maps that are already loaded.
- [x] `CFZLevelMover`: ghosts and admins get Move up and Move down actions. It is one marked line in stock `observer.yml`.
- [x] Stairs (stone, wood, marble) are stock portals you walk through. `CFLadderDownAutoLink` and `CFLadderUpAutoLink` are clicked to Climb. `CFZLevelHole` is a drop. CP14 has no trapdoor, so there is none.
- [x] Test station: `forcemap CFZLevelTest` loads `Resources/Maps/_CF/ZLevels/ground.yml` and `cellar.yml`, with stairs, a ladder and a hole.
- [x] Falling: `CFFallRules` is Player Core: half the distance over 5 feet, up to 750, prone if it hurt. A fall carries on through levels with no floor below. Falling onto a creature, soft landings and Grab an Edge are not in.
- [x] Climb: one action and two free hands. `CFZLevelClimb.dc` 0 is a plain move, which the book allows for a trivial climb. With a DC it is Athletics; a failure stays put, and a critical failure falls on the way down or leaves you prone on the way up. The critical success bonus and being off-guard while climbing are not in.
- [x] Levels are separate maps, so area effects cannot cross (tested). Flanking sensors and NPC targeting use physics and lookups on one map, so they should stay on a level too, but they have no test of their own.
- `CFStationBasic` is a minimal CF station: jobs and spawning, with no Nanotrasen shuttles, cargo or evacuation. Use it for CF maps; `StandardNanotrasenStation` makes the stock map test try to dock an emergency shuttle. `CFSpawnPoint<Job>` markers are in `Roles/spawn_points.yml`, and every job on a map needs one.
- Only creatures fall through holes, not dropped items.
- Saved `CFStationZLevels.Maps` is runtime data: it is rebuilt on load, not saved.

## Phase 5 — Move actions off the HUD onto stock mechanics (done)

Goal: the custom HUD (`CFGameHud`, `CFRadialMenu`) stays, but holds as little as possible. Anything SS14 already has a mechanic for uses that mechanic, the way empty-hand right-click in combat mode is Shove or Disarm. The wheel is left with spells and the few activities that have no natural stock input. This carries on from Phase 2b, which moved the first set.

Rules for a move:

- Hook the stock event and resolve the PF2e check there (`CFManeuverSystem.OnDisarmAttempt` is the pattern). Stock mobs keep stock behaviour.
- Never charge a cost or roll in a "could I?" event. See `ss14rules.md`.
- No new key functions. Alt+Z stays reserved for Swashbuckler finishers.
- If no stock mechanic fits, use the verb menu. If that is clumsy in a fight, it stays on the wheel.
- Update the input table in `codebase.md` with each move.

`CFActionPool`, `CFActivity` and `CFRadialSlot` own the action economy. No new action component or budget system replaces them. Reactions stay automatic, resolved in code when triggered.

### 5a. Move these off the wheel

All agreed. Details are in 5b.

| Activity | Mechanic | Notes |
|---|---|---|
| Snagging Strike | Rider on a normal Strike | Fighters with the feat, when the other hand is free and the target is in reach |
| Exacting Strike | Rider on a normal Strike | Fighters with the feat, when the Strike has MAP. A plain miss does not add to MAP |
| Double Slice | Right-click with a melee weapon in each hand | One target in the arc. Two or more is a normal wide swing |
| Twin Feint | The same input, for Rogues | |
| Vicious Swing | Right-click wide swing with one target in the arc | Fighters with the feat. Two or more targets is a normal wide swing |
| Demoralize | Scream emote in combat mode | Targets the enemy closest to your aim |
| Feint | Point at an enemy in melee reach in combat mode | Class marks: the first point marks, the second Feints |
| Confident Finisher | Alt+Z | Already reserved |
| Inspire Courage | Start playing a held instrument | 1 action, repeating every 12 seconds. Stays on the wheel for a Bard without one |
| Tumble Behind | Rider on a successful Tumble Through | The enemy is off-guard afterwards. Needs Tumble Through first |

- [x] Move each activity and delete its `CFActivityKind` entry.
- [x] Remove `CFRadialSlot` from anything moved.

Staying on the wheel: spells, Rage, Flurry of Blows, Spellstrike, Sudden Charge, Point-Blank Stance, Leap, and Courageous Anthem for a Bard with no instrument.

### 5b. Agreed designs

Check Feint, Reposition, Aid, Battle Medicine and Courageous Anthem against Archives of Nethys before building them. Their details below are from memory.

**Fixes to existing activities**

- [x] Exacting Strike: the code also refunds MAP on a critical failure. The rule only refunds a plain failure.
- [x] Double Slice: the code strikes twice with one weapon. Use one weapon from each hand, combine the damage, apply resistances and precision once, and count it as two attacks for MAP.
- [x] Twin Feint: the code rolls a Feint and then one Strike. The rule is one Strike with each weapon, with the target automatically off-guard against the second.
- [x] Inspire Courage: the remaster name is Courageous Anthem. Check the numbers.

**Pointing in combat mode**

- An enemy in melee reach: Feint (1 action).
- An enemy further away: the class mark.
- A class with a mark pointing at an enemy in reach: the first point marks, the second Feints.
- The ground: Seek (1 action).
- Outside combat mode, pointing at anything but a markable enemy stays a free gesture. Companion orders keep working.

**Vicious Swing** (Fighters with the feat)

- One target in the arc of a right-click wide swing: Vicious Swing. 2 actions, one extra weapon die, counts as two attacks for MAP. `HeavyAttackEvent` carries the targets.
- Two or more targets: a normal wide swing, so nobody loses it.
- Fewer than 2 actions, or the flourish already used: a normal wide swing.
- Any melee weapon works. The feat has no two-handed requirement.
- A weapon with `Shove` or `Disarm` and no `Sweep` keeps its maneuver, so it cannot use Vicious Swing. This is accepted.

**Demoralize**

- Scream in combat mode. Combat mode turns the character to the cursor, so facing is the aim.
- Target: the enemy closest to the aim line, within a cone of about 45° and 30 feet, with line of sight. Skip enemies this character demoralized in the last 60 seconds.
- No valid target: a normal scream that costs nothing. Outside combat mode it is always a normal scream.
- Only the emote menu triggers it (`PlayEmoteMessage`), so typed roleplay and automatic pain screams never spend an action.

**Tumble Through**

- Keep pushing into an enemy for about half a second while running. It costs 1 action and rolls Acrobatics against their Reflex DC.
- Success: mob pushing is off for 1.5 seconds, so the creature slides through. Mobs only push each other, so this applies to every creature it meets, not just the target. Tumble Behind applies its rider here.
- Failure: the creature stops dead, and the action is spent.
- Walking never tumbles. Retries wait 1 second, as Escape does.
- Visual cue: the sprite spins a full 360 degrees when the action is performed, so it looks like a tumble and everyone nearby can see it happened.

**Double Slice and Twin Feint**

- Right-click with a melee weapon in each hand. Double Slice for Fighters, Twin Feint for Rogues.
- One target in the arc triggers it, as with Vicious Swing. Two or more targets is a normal wide swing.
- A Fighter with both Double Slice and Vicious Swing gets Double Slice while dual wielding.

**Inspire Courage**

- Starting a held instrument (`InstrumentStartMidiEvent`) costs 1 action, and it repeats every 12 seconds while the Bard plays.
- Stock instruments use a MIDI window, which is awkward in a fight. If that feels bad in play, this stays on the wheel.

**Leap**

- A stock throw (`ThrowingSystem`), as the stock jump does, on a new `CFActLeap` wheel action. `JumpAbilityComponent` is locked to its own system and could not follow Speed.
- Distance from Speed: 2 tiles at 15 feet or more, 3 tiles at 30 feet or more, no jump below 15 feet.
- It stays on the wheel, because a jump needs its own input and we add no keys.
- The vertical part of Leap is roughly covered by the stock climb onto tables, so it needs nothing new.
- A creature in the air clears a `CFZLevelHole`, and falls if it lands in one.

**Stealth states** (remaster rules)

- A new component on the sneaker holds Observed, Hidden or Undetected for each creature. GOAP reads the same data later.
- Other players: hide the sprite per viewer on the client. A modified client could reveal hidden players, and that is accepted.
- A cover calculation is needed, since none exists. Darkness as concealment can wait for the `Light` layer (6c).
- Build now: the states, player Sneak and Hide, and a filter in `ApplyHostileQuery` so NPCs ignore undetected targets.
- Wait for GOAP: NPCs searching, following scent and using Seek (6b, 6e). Until then NPCs simply lose an undetected player.

**Sneak**

- Walk while hidden from or undetected by at least one creature.
- One Sneak every `RegenSeconds` of walking, costing 1 action. The pool refills at that rate, so a creature can keep sneaking but has nothing to spare. Stock walking is already about half the run speed.
- At the end of each stretch, a secret Stealth check against the Perception DC of each creature it was hidden from or undetected by at the start.
- Success: undetected. Failure: hidden. Critical failure: observed, but an invisible creature that was hidden stays hidden.
- No cover or concealment from a creature at the end: automatically observed by it, with no roll. Cover throughout gives +2, greater cover +4. Take Cover does not count.
- Anything except Hide, Sneak or Step makes it observed, including running. A Strike keeps the target off-guard for that attack first. Speaking or a loud noise drops undetected to hidden.

**Hide**

- A verb on a wall, crate or other cover: 1 action, a secret Stealth check against each observer's Perception DC. Cover gives +2, greater cover +4.
- Stepping into a closet counts as hiding, which fits the closet search in 6e.

**Treat Wounds and Battle Medicine**

- A new healer's toolkit, because stock `HealingComponent` heals SS14 damage and not CF HP.
- Outside combat mode: Treat Wounds, with a do-after of about 30 seconds instead of 10 minutes. DC 15, or 20, 30 and 40 at higher Medicine ranks.
- In combat mode with the feat, use it in hand: Battle Medicine on the nearest hurt ally, for 1 action. A combat-mode click is always a swing, so it cannot be a click. Eight backgrounds grant the feat (`battleMedicine: true`).

**Seek**

- Point at the ground in combat mode: 1 action, a secret Perception check in a 30-foot area.
- Against Stealth DCs: on a success undetected becomes hidden and hidden becomes observed. On a critical success both become observed. It also finds hazards.
- Plain examine is free and constant, so it cannot cost an action.
- This took one marked upstream line in `SharedPointingSystem`.

**Other actions**

- Reposition: stock `MovePulledObject` (Ctrl+right-click) on a grabbed enemy rolls Athletics and costs 1 action. On a critical failure the target shoves the user 5 feet.
- Recall Knowledge: 1 action, a secret roll, and the result appears in the examine text. It uses the character's best of Arcana, Nature, Occultism, Religion and Society, because creatures have no trait data yet. One try per creature.
- Aid: spend the action now, and it resolves on the ally's next check within 6 seconds. It rolls the helper's Perception against DC 15, since nothing says which skill fits.
- Create a Diversion: built like Demoralize. One Deception check against nearby enemies, 4 harder for a minute after any attempt on them. The character is hidden from those it beats for 6 seconds, unless it Hides or Sneaks.
- Step: nothing to build yet, because Reactive Strike only fires on ranged shots and spells, not movement. Walking counts as Step for stealth.

### 5c. New actions, built on stock mechanics from the start

All agreed. None of these exist yet. Details are in 5b.

| Action | Mechanic |
|---|---|
| Sneak | Walk while hidden or undetected |
| Step | Walking. Nothing to build yet |
| Reposition | Stock Ctrl+right-click on a grabbed enemy |
| Treat Wounds, Battle Medicine | Use a new healer's toolkit on a creature |
| Recall Knowledge | Examine tab on a creature (`GetVerbsEvent<ExamineVerb>`) |
| Seek | Point at the ground in combat mode |
| Hide | Verb on cover, or step into a closet |
| Aid | Verb on an ally |
| Create a Diversion | Whistle emote in combat mode |
| Tumble Through | Run into an enemy and keep pushing, then spin the sprite 360 degrees (5b) |
| Leap | Stock jump, on the wheel (5b) |

Ready is cut: it has no meaning without turns.

- [x] Build each action.

### 5d. Shared entry points

Needed by the AI (6b), which has to do everything a player does without clicking.

- [x] One `CanUse` path per action, for the AI planner and the wheel (`CFManeuverSystem.CanUse` with a `CFBasicAction`). Wheel actions still use `ActionAttemptEvent`, and only Leap reads `CanUse` so far.
- [x] A way to call each moved action directly, so an NPC does not need a fake input event (`TryUse`, `CFStrikeSystem.TryFeatStrike`).

### 5e. Finish

- [x] Players can find the moved actions, since the wheel no longer lists them: the guidebook page `CFActions`.
- [x] Integration tests: `CFFeatSwingTest`, `CFSocialActionTest`, `CFTumbleTest`, `CFStealthTest`, `CFSupportActionTest`, and the leap cases in `CFZLevelTest`.
- [x] Update `ss14.md` (HUD section) and the input table in `codebase.md`.

## Phase 6 — AI: GOAP on top of SS14 HTN (done)

SS14 NPCs run on HTN (`HTNComponent`, compound/primitive tasks, operators, `NPCBlackboard`), with `NPCSteeringSystem` doing context steering (interest/danger directions) over the pathfinder. We **extend, not replace**. Stock HTN stays the AI for simple enemies, including most CF mobs. GOAP is opt-in per prototype, for advanced enemies: mini bosses and special encounters. Do not put it on ordinary CF mobs. All of this is server-only, under `Content.Server/_CF/GOAP/`.

Depends on the Phase 5d entry points and on `CFItemUseComponent` (6b). Steering (6a) and influence maps (6c) depend on neither and can start early.

### 6a. Steering behaviours (can start now)

Implement as contributors to SS14's context steering (interest/danger maps, hooked through the steering event) instead of a second movement system, so collisions, doors and pathing keep working.

- [x] `CFGOAPSteeringComponent`: list of weighted `CFGOAPSteeringBehavior` data entries, swapped by GOAP actions.
- [x] Behaviours: **Seek**, **Flee**, **Arrive** (slow inside radius), **Wander** (jittered circle target), **Pursuit** (seek predicted position from target velocity), **Evade** (flee predicted position), **Cohesion** (toward faction-mates' centre; separation as its negative), **Obstacle Avoidance** (feeler rays into the danger map; reuse what SS14 already does, add only what's missing).
- [x] **Vector Field Follow** (used by 6c): interest toward the strongest neighbouring influence cell.
- [x] Test: pursuit intercepts a moving dummy faster than seek; flee never ends inside a wall.

### 6b. GOAP planner

- [x] **AI item tags**: `CFItemUseComponent` describing what an item does in planner terms (`Heals`, `Weapon`, `Ranged`, `Light`, `Key`, `Thrown`, `Consumable`) plus the action that uses it.
- [x] **World state**: compact fact set (bitflags + a few numbers) built each think tick by **sensors**: `HealthFraction` (from HP/dying/wounded, the "health tag"), `HasWeapon`, `HasRangedWeapon`, `HasHealingItem`, `TargetVisible`, `TargetInReach`, `KnowsLKP`, `AtLKP`, `ScentNearby`, `AlliesNearby`, `ActionsLeft`, conditions (frightened, off-guard, prone).
- [x] **Goals** (`cfGoapGoal` prototypes) with priority from a utility curve over world state: `KillTarget`, `StayAlive` (rises as health falls), `Heal`, `ArmSelf`, `HuntTarget` (lost contact), `Investigate`, `Regroup`, `Idle`.
- [x] **Actions** (`cfGoapAction` prototypes): preconditions, effects, cost, and an executor. Executors are either a player action through the 5d entry points (Strike, Raise a Shield, Demoralize, cast a spell, drink potion) or a movement/utility step (`FindItem`, `PickUp`, `UseItem`, `MoveTo`, `FollowScent`, `GoToLKP`, `CheckNode`, `Flee`, `Wander`). The 5d `CanUse` checks become extra preconditions automatically.
- [x] **Planner**: backward A* from the goal, depth and node limits. It runs inline, not as a job: GOAP NPCs are rare and a plan is small, so a job is not worth it. See the timing test. Replan on: goal priority change, plan step failure, or a watched fact flipping (target seen, health threshold crossed).
- [x] **HTN bridge**: `CFGOAPOperator` (HTN primitive operator) that owns plan → execute → replan. A CarpFinder NPC's root compound task can be "GOAP" alone, or HTN with GOAP inside one branch (e.g. HTN handles idle/patrol, GOAP takes over in combat).
- [x] **Item behaviours**: `FindItem(tag)` queries nearby entities with `CFItemUseComponent`, scored by distance and usefulness; `UseItem` runs the item's action.
- [x] **Personality** via weights, not code: `cfGoapProfile` scales goal priorities and action costs and overrides steering parameters (see 6f).
- [x] NPC detection reads the stealth states from 5b: `TargetVisible` is Observed, `KnowsLKP` covers Hidden, and NPCs use Seek. NPCs can Sneak and Hide through the 5d entry points. This replaces the `ApplyHostileQuery` filter.
- [x] Tests: low-health NPC with a potion drinks it; unarmed NPC picks up a nearby weapon before attacking; coward flees at 30% HP.

### 6c. Influence maps (heatmaps)

Players and other tracked entities "paint" values onto an invisible grid as they move. The tracking AI doesn't pathfind to them: it uses Vector Field Follow, turning toward the highest neighbouring intensity until it reaches the epicentre.

- [x] `CFGOAPInfluenceMapComponent` on each grid (one per map, so Z-levels stay separate). Cell = 1 tile (one 5-ft square). Stored in chunks (e.g. 8×8, like SS14 pathfinding/atmos chunks), allocated only where something has painted.
- [x] `CFGOAPScentEmitterComponent`: layer (scent, noise, light, threat), strength, radius. Sneak/Hide and conditions scale it (invisible ≠ scentless).
- [x] Layers: `Scent` (trail), `Noise` (one-shot spikes from melee, shots and speech), `Ally`, `Threat`.
- [x] `CFGOAPInfluenceMapSystem`: paint on movement, decay over time, optional cheap diffusion, updated at a fixed rate (e.g. 4 Hz), and only in chunks near awake NPCs. Data lives on the component; the system holds no state.
- [x] Paint only walkable cells, so following the gradient naturally goes around walls the way the target did.

### 6d. Temporal scent vectors

Each cell (breadcrumb) also stores **when** the target was there and **which way it was heading**.

- [x] Cell data: `Intensity`, `LastVisit` (`TimeSpan`), `Heading` (normalised velocity), `Emitter` (entity or faction id).
- [x] On reaching any cell with scent, the NPC steers along `Heading` (blended with the gradient) instead of crawling the trail backward or toward older crumbs.
- [x] Freshness rule: prefer cells with newer `LastVisit` over higher intensity when they disagree, so it never follows an old loop.

### 6e. Wayfinding / topological hint nodes

Mappers place hidden **Investigation Nodes** near corners, hiding spots and doorways. When the AI reaches the LKP (last known position) and loses the target, it checks nearby nodes.

- [x] `CFGOAPInvestigationNodeComponent` marker entity (invisible in game, visible in mapping mode): `Weight`, tags (`Closet`, `Corner`, `Doorway`, `Corridor`, `Vent`, `Stairs`, `Shadow`), optional linked nodes (graph edges). `Shadow` can be placed by mappers or auto-flagged when the `Light` layer is low at the node.
- [x] LKP stored on the blackboard when sight is lost, with the target's last heading (from 6d).
- [x] Node query from LKP: candidates within range and reachable, score = base weight × distance falloff × direction match with last heading × scent bonus × "not checked recently" (per-NPC and per-pack memory). Pick by **weighted random** (`IRobustRandom`) so it isn't predictable.
- [x] `CheckNode` GOAP action: go there, Seek (Perception vs Stealth DC), open containers/closets tagged `Closet`, mark the node checked, then pick the next node (graph edge or new query). Give up after N nodes → `Idle` / return to patrol.
- [x] Packs split nodes between members instead of all checking the same closet.
- [x] Mapping guide in `.agent/` on where to place nodes.

### 6f. Personalities

A personality is one `cfGoapProfile` prototype. It changes numbers (steering parameters, behaviour weights, goal priorities, node scoring) and adds a few **reflex rules** (trigger → behaviour swap). No personality gets its own system or code path.

- [x] `cfGoapProfile` fields: `MaxSpeed` multiplier, per-behaviour weights and parameters (Arrive deceleration radius, Wander jitter/radius, avoidance spacing, separation, wall-follow), LKP dwell time, LKP keep-out radius, node tag multipliers, goal priority multipliers, reflex list.
- [x] `CFGOAPReflex` data: trigger (`NoiseNearby` from the Noise layer, `AllyDown`, `HealthBelow`, `TargetSeen`, `LightOn`) → action (swap behaviour A for B, add weight, force a goal) with a duration.

| Personality | Hunting (6c–6e) | Steering | Reflexes / goals |
|---|---|---|---|
| **Brave** | Checks the LKP briefly (short dwell), then pushes forward along the scent trail using the stored heading. Node search is a fallback only | High `MaxSpeed`; low deceleration on Arrive (barely slows before contact); zero obstacle-avoidance spacing (pushes past objects and through crowds) | `StayAlive` priority scaled down; `HuntTarget` and `KillTarget` scaled up |
| **Stealthy** | Prefers nodes tagged `Shadow`; avoids crossing high-`Light` cells; approaches the LKP along edges | Low `MaxSpeed`; high wall-hugging weight (keeps to walls and edges) | Uses Sneak/Hide actions while moving; may wait at a `Shadow` node to ambush |
| **Cowardly** | Keeps a large keep-out radius around the LKP (watches it from a distance instead of standing on it) | High Wander jitter (erratic movement) | `NoiseNearby` flips Arrive to Flee for a few seconds; `StayAlive` scaled up; flees at a higher health threshold |

- [x] Note on "wall hugging": classic Separation pushes away from neighbouring agents. Hugging walls is a separate **wall-follow / edge-attraction** term (interest toward the nearest wall direction, kept at a small offset). Stealthy uses high wall-follow; Separation can still be used to keep a stealthy pack spread out.
- [x] Brave's zero avoidance spacing applies to objects and agents, not walls (otherwise it gets stuck on geometry). Collision still stops it; it just doesn't steer away early.
- [x] Profiles can be combined with a base creature profile (e.g. "wolf" + "brave"); multipliers stack.
- [x] Tests: brave prefers the trail, cowardly stays out of its keep-out radius and flees a noise, stealthy prefers the `Shadow` node.

### 6g. Verify

- [x] Scenario test on the dev map, per personality: the target goes undetected, and the NPC goes to the LKP, checks the node, Seeks, and finds them. Cowardly is tested on its keep-out radius instead.

### 6h. Encounters

- [x] `CFEncounterSpawner`: spawns an `encounter` when a player's character comes within `triggerFeet`. As an aghost, VV `encounter`, `mobs` (ids separated by commas), `count`, `triggerFeet`, and `armed` to spawn again.
- [x] The encounter gives any mob the GOAP brain at spawn, so plain kobolds elsewhere stay on stock HTN.
- [x] `SmallGroup`: 4 kobolds on one target, in paired slots on opposite sides. `routAt: 0.5` breaks them at half, and they run, then Hide once they cannot see an adventurer.
- [x] Signals on the spawner, for the multitool: `CFEncounterMemberDied`, `CFEncounterRouted`, `CFEncounterCleared`.
- [x] A routed creature runs along a safety map, so it goes round corners toward open space. It does not look for cover or a node to hide at yet.
- [x] Advanced NPCs move by feelers instead of A*: a three-ray fan along their heading, cast out to `feelerSight` (12 tiles), with obstacles counting inside `feelerLength` (2.5) for the center ray and `feelerSideLength` (1.75) for the side rays at ±30°. Rays touch walls, anything with `CFDangerousTile` (lava, liquid plasma, chasms), and enemies they can detect. An enemy adds interest when chasing and danger when fleeing. Stock pathing is unchanged, and simple mobs still use it.
- [x] Safety circle (`panicRadius`, 0.42 tiles, and wider when closing on a dangerous tile at speed): a wall, dangerous tile or mob inside it overrides all other steering and snaps the NPC away, with no easing. The current target and enemies being chased do not count. It covers what rays miss, such as sliding alongside lava.
- [x] The flanking reach sensor feeds the same vectors through `CFFlankingSystem.EnemiesInReach`, covering enemies beside and behind the fan.
- [x] Feeler safeguards: blocked straight ahead, it turns to the freer side, or right if they balance, so a flat wall cannot freeze it. Danger eases over a few frames so it does not shake along a wall, and snaps at once when something is close. Length scales with speed against `feelerFullSpeed`, so a fast creature sees further, down to `feelerMinLength`.
- [x] Cooperative steering with flow fields. While a ray to the goal is clear, an NPC heads straight there. When it is blocked, the group's navigator (its first living member, or a lone NPC itself) builds a `CFGOAPFlowField`: arrows on each tile out to 20 tiles, with walls and `CFDangerousTile` blocked. Every member reads the arrow under its feet and blends it with its feelers. There is no path to fall behind on, and chasing uses no A*. Long trips to a known place do, see 6l.
- [x] Doors and glass in a field. A closed door, a locked door and a window are slow tiles (`CFGOAPSteeringSystem.Obstacles`), not blocked ones, so a short detour still wins. An arrow leading into one makes the creature open it if it has hands and the door is unlocked, and Strike it otherwise. A smashed window leaves a frame to climb, and a smashed door a frame to break.
- [x] Patience. `smashPatience` on a `cfGoapProfile` is how many seconds it keeps at one door or window: Default 20, Brave 40, Stealthy 10, Cowardly 5. Then the obstacle is off the field for 60 seconds, shared by the group. With no other way, the `NoWay` fact stops `Close`, `TakeFlank`, `GoToLkp` and `CheckNode` for that long.
- [x] Sight through glass. Plain windows have no `Occluder`, so a creature sees through them and heads for the target. `TargetInReach` and `AtFlank` need a clear ray, so it does not swing at someone behind glass.
- [x] With no node or scent, a creature that loses sight goes to the last known position, looks around, and forgets it (the `Investigate` goal).
- [x] Fleeing goes through doors it can open. It treats glass and locked doors as walls.
- [x] Shooting. `Shoot` action and step, the `HasShot` fact and `CFGOAPShotSensorSystem`. See "Shooting" in `goap.md`.
- [x] Perf check: 30 NPCs + 10 emitters thinking once, on the dev map, cost logged by `ThinkingStaysCheapWithAFullEncounter`.

### 6i. Our own structure (6 November 2026)

GOAP moved from `_CF/NPC` to `_CF/GOAP`, with `CFGOAP` names. See `goap.md`. The build and the YAML linter pass. The AI tests ran clean on 6 November 2026, apart from the lava failure in 6k.

A port of Crystall Edge's GOAP came first. Its code is all rights reserved, so that port was thrown away before any commit, and this was rebuilt from our own commit `46ffa81597`. Do not copy from `crystall-edge`.

- [x] Folders and `CFGOAP` names, on the server, in Shared, in YAML and in tests.
- [x] Sensors in their own systems, handling `CFGOAPSenseEvent`, replacing the single `Sense`.
- [x] Steps in their own systems, replacing the `switch` on `CFGOAPStep`.
- [x] Navigation state and code moved from the brain to `Steering/`.
- [x] New: being hit tells a creature where the attacker is, through a new `CFDamagedEvent`. A cornered creature fights back. `Investigate`.
- [x] Fleeing uses a safety map on the flow fields instead of steering straight away. A routed group shares one.
- [x] Fixed: a node more than a tile from the last known position could never be reached. Walking to it flipped `AtLkp` and sent the creature back.
- [x] Fixed: the planner's heuristic counted each missing fact as a flat 1, though costs go below that.
- [x] Flow fields stop at the edge of a grid.
- [x] Run the AI tests and fix what they find. New tests: `ItStaysOnItsWayToANodeAwayFromTheLastKnownPosition`, `WithNothingElseToGoOnItLooksAtTheLastKnownPosition`, `PainSaysWhereAnUnseenAttackerIs`, `ACorneredNpcFightsBack`, `EveryKindOfStepHasASystem`, `TwoCheapStepsBeatOneDearOne`, `ARunnerGoesThroughTheGapAndNotIntoTheNearestCorner`, `ADeadEndIsAsSafeAsItGets`.

### 6j. Tactics (6 November 2026)

Weights for how a creature fights, reading what Baldur's Gate 3's AI weighs and doing it in PF2e terms. See `goap.md` and `goap-weights.md`. It builds and lints. **Not tested in a fight.**

- [x] `goapTactics` prototypes, with `parent`: `Default`, `Beast`, `Mindless`, `Brute`, `Skirmisher`, `Tactician`.
- [x] Target choice by score instead of the nearest enemy.
- [x] What an action is worth feeds the planner's costs. Demoralize, Feint and `HoldBack` compete with Strike.
- [x] `TryPreviewMelee`, `TryGetDemoralizeCheck` and `TryGetFeintCheck`, so the AI reads the same numbers as the real roll.

### 6k. Furniture, and a run on the maze map (6 November 2026)

- [x] `npc_test_map.yml` has air: `MapAtmosphere`, and tile air on all 769 tiles. `fixgridatmos` changes nothing further.
- [x] Flow fields see every hard body on a tile, so tables, crates and barrels are no longer open floor. See "Getting past things" in `goap.md`.
- [x] Climbable things are climbed or gone around. A creature that cannot climb goes around.
- [x] What it cannot hurt is a wall to it, which covers grilles. It walks round instead of swinging at them.
- [x] The safety circle leaves a working creature alone, so it is not thrown off a climb.
- [x] Melee reach goes over a table.
- [x] A flank slot it cannot stand on is `FlankBlocked`, so it walks in and Strikes instead of circling.

Found by that run, not fixed:

- [x] Mobs bounced off corners in one-tile corridors. Fixed in 6l.
- [x] `ARealGroupRunsWhenHalfAreDown` fails now and then, about 2 of 30 runs, and that rate is accepted: kobolds are not that smart. It used to be lava deaths with full CF HP, which 6m fixed. Now a kobold that caught fire stops to roll instead of running. See `ai-testing.md`. Do not chase it.

### 6l. Corners, routes and going home (6 November 2026)

Corner bouncing, routes and going home are done and tested. Still to do: see them in a real client.

Fixed and tested:

- [x] `Flow` aims at the middle of the next tile, not along the arrow, so a creature stays on a corridor's centre line.
- [x] On a tile with an arrow, walls and anchored furniture no longer trigger feelers or the safety circle (`OnArrows`). The circle is 0.42 and a corridor's middle is 0.5 from each wall, so 0.08 of drift threw it back. Lava, mobs and loose bodies still count. Rays still stop at walls, so nothing is felt through one.
- [x] Stock `CollisionAvoidance` is skipped for GOAP mobs, in one marked line in `NPCSteeringSystem.cs`. With no stock path its filter is skipped, so a cable or wall light underfoot counted as a blocker at full weight and froze the mob.
- Results on `npc_test_map`: `FarAcrossTheMaze` reaches the hero in about 12 s (59 s at best before). `GrilleOnly` went from 0 HP dealt to 208.

Routes and going home. Tests: `CFGOAPMazeTest`, and the `ARoute...` cases in `CFGOAPPlannerTest`.

- [x] `CFGOAPFlowFieldBuilder.TryFindRoute`: a tile A* on `TileCost`, with the same step rules as the arrows. Our own instead of stock's, because stock paths cross lava, are async and need the path graph, and ours gets doors, tables and given-up obstacles for free.
- [x] `CFGOAPSteeringSystem.Travel` (`.Travel.cs`): walks a route on short field legs. It takes a place, never a creature, so it cannot find a player. `GoToLkp` and `CheckNode` now use it, so **those two steps changed as well**.
- [x] `CFGOAPComponent.Home`, `HomeRange` (8), `GoingHome`, `TryGetHome`, `AtHome` fact, `CFGOAPHomeSensorSystem`, `CFGOAPGoHomeStepSystem`, and the `GoHome` goal (priority 1.5) and action. Home is set at the first `Start`, relative to the grid. A group member goes home on its own field.

Running it found two bugs, both fixed:

- [x] A creature with a clear line home never set off. `Navigate` keeps the steering it has while the line is clear, and `GoHome` starts none. All 24 runs of a sweep ended stuck like this. `HeadingElsewhere` fixes it, and also moves a walk on to the next stop of a route.
- [x] A creature within 14 tiles of a sealed place stood still for good. An empty field looked like one not built yet, so no route was tried and `NoWay` was never set. This also applied to `GoToLkp` and `CheckNode`.

The decision log was also lost in the move between computers, because `.gitignore` drops any `Debug/` folder. It is rebuilt in `DecisionLog/` with new names. On 9 November 2026 the old `Debug/` copy was merged into it and those folders were removed.

`.agent/ai-trial/CFGOAPMapTrial.cs.txt` is the throwaway trial with `CorridorProbe`, `TileProbe`, `FarAcrossTheMaze` and `GrilleOnly`. To use it, copy it to `Content.IntegrationTests/Tests/_CF/GOAP/CFGOAPMapTrial.cs`, set `CF_TRIAL_OUT` to a folder, and remove it again afterwards. Always check the build printed `Build succeeded` first: `dotnet test --no-build` happily runs the old binary after a failed build.

### 6m. Fire (6 November 2026)

- [x] Stock fire, lava and body heat land on CF HP, through `CFStockHeatSystem` (`Content.Server/_CF/Temperature`). No upstream file changed. Resistances, dying and death all work on it now. It takes hold of a creature with `CFCombatant` and `MobState`, for damage that is only Heat and has no origin. Tests: `CFStockHeatTest`.
- [x] `HeatPerHp` is 5 and damage lands once a round. Both are our choice: 2 fire stacks come to about 1d6 a round.
- [x] `PutOutFire` goal and action. It calls `FlammableSystem.Resist`, the same thing as clicking the on fire alert, so it drops what it holds and may take several rolls. It comes before every other goal, and it waits until the creature is off lava. Tests are in `CFGOAPMazeTest`. A kobold with 5 stacks was out in about 5 seconds, against 50 left alone.

## Languages (6 November 2026)

- `language` prototypes hold the name, rarity and nonsense syllables. Rarity is from Archives of Nethys.
- A creature without `CFLanguages` speaks plainly and understands everything, so stock mobs, machines and ghosts need nothing.
- The Speak verb on yourself changes language, because no new keys are allowed.
- `ChatSystem` wraps each line twice and picks per listener. Speech and all three whisper ranges do this. The speech bubble follows, because it comes from the same message.
- Garbling hashes each word, so a word always sounds the same and a listener can start to recognise it. Common is not tagged in chat; other languages show as `(Goblin) hello` to those who know them.
- Picks come from a client, so `EnsureValid` trims them and `CFLanguageRules.Known` rechecks rarity and count at spawn.

## Grants (6 November 2026, Step 1a)

- A character option now says what it gives in YAML: a `grants` list on `cfFeat`, `CFClassFeature`, `cfHeritage`, `cfAncestry` and `cfBackground`. `CFCharacterFeatureSystem` runs each list once, keyed by a source name, so gaining an option twice does nothing the second time.
- Both `switch` statements are gone from `CFCharacterSpawnSystem`. Classes went onto the level 1 feature that names the ability. Bard's anthem sits on Composition Spells, and the Alchemist's potions on Alchemy. `battleMedicine: true` on 8 backgrounds became a grant.
- `CFCombatant.ProficiencyRanks` holds ranks raised in play. `CFDefense` reads the better of that and the class's rank.
- Rolls used to reduce a rank to trained or not, so an Expert rolled as Trained. Saves, Strikes and AC now use the real rank. **This changed numbers:** a Fighter hits at +2 from level 1 and has +2 Fortitude and Reflex, and other classes with expert ranks gain the same. The sheet already showed the real rank, so it and the rolls now agree.
- `CFBonusStat.SkillChecks` was written and never read, so skill bonuses and the penalty from a condition did nothing. Every skill check now reads it through `CFConditionSystem.SkillBonus`.
- There were two save rolls. `CFEffectSystem.RollDefense` is gone and everything uses `CFConditionSystem.RollDefense`. Spell saves now take stupefied, and a Sanctuary save takes bonuses.
- Demoralize resists as Emotion, Fear and Mental, and Feint as Mental, so bonuses against those raise the DC.
- A timed resistance used to merge into a lasting one and end it, and a timed bonus could merge into an equipment bonus. Lasting entries are now left out of that merge.
- Stabilize by Medicine counted neither skill increases nor bonuses. It uses `CFDefense.SkillModifier` now.
- `CFGrantMovement` was dropped on request: climbing is `TBA`.

## Long rest and HUD bonuses (6 November 2026)

- Falling asleep in a bed is a long rest, through `SleepStateChangedEvent`. A bed is a strap with `HealOnBuckle`, which is what gives the Sleep action. Sleeping anywhere else does nothing. The Sleep spell is a knockdown and raises no such event.
- The spell pips moved inside the action panel, so the HUD no longer hides them on a narrow screen and `SetViewportWidth` is gone.
- The HUD and sheet now show bonuses. `CFBonusesComponent.Bonuses` reaches the client, and `ArmorClassModifier` and `DefenseModifier` are the sums rolls use too, so they cannot disagree.
- Raging's -1 AC only counted against Strikes. It now counts against spell attacks too, because both use `ArmorClassModifier`.
- `SickenedValue` is new, only so the HUD can name the condition. Its penalties are still timed bonuses.

## Moved out of `roadmap.md` on 15 November 2026

Everything ticked off between 6 and 15 November 2026, under the headings it had in `roadmap.md`. The open items that sat beside these stayed there. "Not seen in a real client" notes stayed there too.

### Do first: thrown healing potions, 15 November

Asked for on 15 November 2026. Built the same day. Tests: `CFSmashPotionTest`.

- [x] A thrown healing potion breaks. On a living creature other than the thrower it heals them as if drunk, friend or enemy, with no roll and no action cost beyond the throw (`CFSmashPotion`, `CFSmashPotionSystem`).
- [x] On a wall, an object or the floor it leaves a puddle that keeps the potion's healing for 5 minutes (`CFHealingPuddle`). A hurt creature lying prone on it is healed and the puddle is gone. Alt-click, Drink, does the same after 2 seconds. Mopping it up loses it. A second potion on the same puddle does not add up.

### Do first: spell visuals, 15 November

Asked for on 15 November 2026: areas that can be seen. Built the same day. Tests: `CFAreaFillTest`, `CFToxicSpewTest`.

- [x] `CFAreaFill` on any area source fills its tiles with a tile effect or puddles, nearest first (`CFAreaFillSystem`). It took over the breath's liquid flow: `CFBreathFlowSystem` is gone, and Toxic Spew uses `CFAreaFill` with `rolls: WhenFilled`.
- [x] Fire: Fireball, Breathe Fire, Floating Flame and Earth's Bile leave flames for 2.5 seconds (`CFFillFlame`). They light the room and burn nothing. Swap the tile for `CFFire` for fire that burns and spreads.
- [x] Grease leaves slick puddles for a minute. Everyone on them rolls as it is cast, then whoever moves faster than a walk, at most once every 3 seconds. A mopped puddle leaves the area.
- [x] Lightning Bolt (sparks), Gust of Wind and Gale Blast (dust), and motes in the spell's colour for Bless, Bane, Calm, Telekinetic Rend, Discomfiting Whisper, Nymph's Grace and Garden of Healing.
- [x] `!type:CFFillEffect` leaves something seen around one hit: Acid Splash an acid puddle, Hydraulic Push water. Meant for alchemical bombs too.
- [x] A spell with a fill stops at walls, as the breath does. Spells without one still pass through them.

### Do first: GOAP movement, 13 November

Asked for on 13 November 2026: mobs moved twitchily. Built the same day. How it works is under "Moving smoothly" and "Companions" in `goap.md`. Tests: `CFGOAPMovementTest`, `CFGOAPSteeringMathTest`.

- [x] Mobs aim between stock's 12 steering directions, so walking at an angle no longer zigzags (a marked edit in `NPCSteeringSystem`).
- [x] Arriving slows down and stops, and a stopped mob stays put until its goal moves off. A mob that had stopped used to walk on, because stock keeps old interest.
- [x] Idle: pick a spot inside the home range, walk there slowing down, rest 1.5 to 4 seconds, pick another.
- [x] Attacking: closing slows down and stops just out of the target's body, inside reach. Melee is ready while closing, so it swings the moment it is in reach, and while striking it walks with a target that moves instead of waiting for the next think.
- [x] Following: a companion keeps 1.5 tiles behind its master, walks at their pace, and stops behind them when they stop. Several fan out to the sides.
- [x] Pointing is an order. At a creature: the companion is told where it is and is not leashed back while it lives. At the master: it drops the fight and ignores enemies until it is back.
- [x] The safety circle pushed creatures off anything within about 1.67 tiles of another combatant, because it measured to the flanking sensor. It measures to bodies now.

### Do first: chasm edges, 13 November

Asked for on 13 November 2026. Built the same day. Tests: `CFChasmEdgeTest`.

- [x] Touching a chasm no longer drops a creature. Stock's step trigger counted the 2.5 tile flanking sensor as the body, so one pixel over the edge was a fall. A creature now slips only once its centre is over the hole (`CFChasmEdgeSystem`, `CFChasmEdge` on `FloorChasmEntity`).
- [x] A slip pops up "Falling...", stops the creature, and makes it weightless for 4 seconds, so it drifts and can steer back onto solid ground. Getting its centre off the hole ends the slip.
- [x] After 4 seconds still over the hole, it spends its reaction on Grab an Edge: a Reflex save against DC 10 (untrained). A success puts it on the nearest solid, unwalled tile within 10 feet with nothing in the way. A failure, no reaction left, being unconscious, or no ledge in reach falls as stock does. Players and monsters alike; items still drop at once.

### Do first: Bard fixes, 13 November

Asked for on 13 November 2026. Built the same day. Tests: `CFBardTest`, `CFSocialActionTest`, `CFAuraTest`.

- [x] Auras are drawn as a ring on the owner's drawn position (`CFAuraOverlaySystem`), so they glide with the owner instead of jumping a tile at a time. Who is inside is the same circle on the server: a creature counts when its centre is within `CFAuraSystem.Radius` (the size, plus half the owner's square), not by tiles.
- [x] Courageous Anthem is an aura on the Bard (`CFAuraNeeds.Anthem`, 60 feet, the Bard included). The action runs it for a real minute (`CFActivitySystem.AnthemLasts`). Playing a held instrument costs 1 action to start it and then keeps it going while the music plays, ending 2 seconds after. Using it again never shortens or stacks it.
- [x] Every Bard starts with a virtuoso's lute (`CFVirtuosoLute`) in the backpack: percussion and program changes are on, so a MIDI file plays each channel in its own voice. `CFGrantItem` now puts what it grants in the backpack, or at the character's feet without one.
- [x] Closing the instrument window no longer stops the song. It plays on while the player holds the instrument in either hand and is conscious, or stays within reach of a placed one such as a piano, and reopening the window shows it playing so Play stops it (`CFInstrumentSystem`, marked edits in the stock `InstrumentSystem`, its BUI and `InstrumentMenu`). Fixed again after the first playtest: stock's window stopped the song from the client as it closed (`InstrumentMenu.ExitedTree`), which no server test could see, because the test client has no MIDI.
- [x] Aura bonuses show in the HUD's status row. They have no end time while a creature stands inside, and the row skipped every such bonus as a lasting one from a feat or equipment. `CFBonusSystem.TimedTotal` now counts a bonus whose source is an aura (`CFAuraSystem.IsAuraSource`). The anthem's +1 against fear is still not shown, as it only counts against fear.
- [x] The item status panels: a change in one hand redrew both panels with that hand's item (missing braces in `HandsUIController.UpdateHandStatus`).

### Do first: level up bug, 13 November

Reported on 13 November 2026: a Sorcerer reaching level 5 was told to pick a language with no language to pick, and could not accept. Fixed the same day. Tests: `CFLevelUpTest`.

- [x] The language at level 5 only counts as a pick when there is a language left to learn. The tab listed only languages the character does not already speak, but the count ignored those, so a character who already spoke every common language was stuck. Both now use `CFLevelUp.LanguageOptions`. Whether this is the exact case seen is not certain: it was not reproduced in a real client.
- [x] Accept is never blocked. Picks left open are skipped, and the tab says so.
- [x] Every level taken with picks open writes a JSON report to `logs/cf-levelup/` beside the server's log files (`CFLevelUpReportSystem`), and a warning in the server log naming it. It holds what was left open, each slot's pick and options, the character's class, ancestry, level, Hit Points, ability modifiers and known languages before the level, and the builds before, as sent and after.

### Do first: holstering, 13 November

Asked for on 13 November 2026. Built the same day. Tests: `CFHolsterTest`.

- [x] Every weapon can be worn on the belt, back or neck, and every shield on the back or neck. `.agent/port-scripts/holsters.py` writes each one's `Clothing` block. A slot its sprite has no state for borrows another carry state: a sword on the belt or back uses CP14's back sheath (`equipped-NECK`), a dagger on the back uses its belt state. Firearms, the dart and the steel shield have no carry sprite and are not drawn while worn.
- [x] A weapon or shield worn in those slots counts half its own Bulk, rounded up, so a light item stays light (`CFEncumbranceSystem.IsHolstered`). What is inside it, such as a loaded bolt, counts in full. Our rule, not PF2e's.

### Do first: HUD fixes, 11 November

Asked for on 11 November 2026, after the HUD and menus list. Built the same day. Tests: `CFHudDeckTest`, `CFDeckLogicTest`.

- [x] The separated chat layout lost the ID, belt, bag, pocket and suit storage slots, leaving only the hands. A screen change left the old screen's containers holding those slot groups. The HUD now claims them whenever it appears (`CFGameHud.ClaimSlotGroups`).
- [x] The deck has no Items tab or section. All is Basic, Spells & Features and Custom, with two dividers. A saved layout with four sections falls back to the default.
- [x] With Basic, Class or Spells chosen, 1 to 0 use that tab's first row and Shift with 1 to 0 its second, and each button shows its key. Asked for as Alt: Alt with a number has no stock bind and keybinds are not edited, so it is Shift, which stock already binds for the second hotbar row. All and Custom keep the keys on the numbered hotbar.

### Do first: HUD and menus, 11 November

Asked for on 11 November 2026. Built the same day. Tests: `CFLevelUpTest`, `CFUpkeepTest`.

- [x] **The lobby builds level 1 only.** The level 2 to 5 panels are hidden, option choices are level 1's, and the spells tab offers level 1's slots (`CFSpellSlots.ForClass(cls, level)`).
- [x] The spells tab lists spells the character already gets from its ancestry, heritage, background, class, subclass, feats and their cantrip choices (`CFLevelUp.GrantedSpells`), so they are not picked again. The Level Up tab shows the same list.
- [x] **Levels are taken in game.** XP no longer levels a character: reaching 1000 shows a popup, and the character sheet's Level Up tab (`CFLevelUpTab`) asks for that level's picks: class, ancestry, skill and general feats, skill increases, the four level 5 boosts and the language an Intelligence boost brings, the new spell slots, and the option choices the new feats and features have. Accept stays off until everything that has something to choose is chosen. It sends `CFLevelUpRequestEvent`. The server reads only that level's picks (`CFLevelUp.TakeLevel`), checks them as it checks a lobby build (`CFCharacterSpawnSystem.CopyLevelPicks`), and runs `LevelUp`. The build lives on `CFExperienceComponent.Build`. `CFExperienceSystem.TryLevelUp` with no picks takes the ones the character already has, which tests use through `AddXpAndLevelUp`.
- [x] **Respawn from the ghost.** A Respawn button left of Return to body, which asks once more before running `respawn`. The old body drops everything it wore and held where it lay, then goes, and its job slot opens. The body remembers its player (`CFPlayerBodyComponent.User`), so it is found even when the ghost could not return to it. SSD and cleanup removals now drop everything too, not only the bag, weapons and wallet.

### Do first: monsters, summons and companions, 11 November

Asked for on 11 November 2026, after the 10 November playtest list. Built the same day. Tests: `CFMonsterTest`, `CFThrallTest`, `CFCompanionGoapTest`, `CFHarvestTest`.

- [x] **One monster base.** `CFBaseMonster` in `Mobs/Creatures/_base.yml` holds what every monster is: GOAP brain, ghost role, Monster faction, combat mode, `CFCombatant` that dies at 0 Hit Points, `CFAbilityScore`, `CFCombatOptions` and `CFHarvestable`. `CFBaseCreature` is the animal body on top of it. Humanoid monsters list their stock body first and `CFBaseMonster` second. `CFMonsterTest` fails a monster that cannot be harvested or does not die at 0. A monster on a stock body still sets its own `HTN`, `NpcFactionMember` and `GhostRole`, because the stock body's copy wins.
- [x] **Summoned creatures.** `CFSummoned` gives the Summoned trait. When one dies or its time is up it vanishes in a puff of smoke (`CFSummonPuff`) and leaves no body, so it cannot be looted or harvested (`CFSummonedSystem`). Thralls have it.
- [x] **Companions think with GOAP.** `CFCompanionBase` has `CFGOAPBrain` as a parent, so animal companions, familiars, eidolons, constructs and thralls all do. They attack enemies they see by themselves: only the Opposition alliance, so neutral creatures are left alone unless pointed at. Their home is their master (`CFGOAPCompanionSensorSystem`), within 3 tiles, and the lair leash (`CFGOAPLair`, 10 tiles or 20 seconds) brings them back mid-chase, though they still fight what is in reach.
- [x] Pointing helps. At a creature, it goes for that one first while it can see it. At the master, it comes straight back. At an item, it fetches it, with its brain paused for the trip. At the floor, it forgets the creature it was sent at.
- [x] **Thralls work.** They stood still because they ran the old companion task, which waited for an order, and pointing skipped them on purpose. Now they fight on their brains like any companion, follow, and answer pointing. Command a Thrall and Thrall Charge still pick the nearest one.
- [x] Create Thrall has a 60-second cooldown, as long as a thrall lasts (`useDelay` on the action).

### Do first: playtest feedback, 10 November

#### 1. Money in a wallet

Built on 11 November 2026. `CFWallet`, `CFWalletSystem`, `CFCoinSystem`, `CFMerchantSystem`. Tests: `CFEconomyTest`, `CFCharacterSetupTest`.

- [x] A wallet (`CFWallet`, CP14's sprite) that goes in a pocket and only takes coins. Every character spawns with one in a pocket, holding their leftover starting coin.
- [x] The wallet is the money. The shop, the counter and the guild spend from the coins in the first wallet the character carries (held, worn, in a pocket, or in the bag), breaking coins and putting the change back. Coins elsewhere do not count. Using coins in hand puts them in the wallet. `CFPurseComponent` and the right-click-yourself verb are gone.
- [x] A wallet in a dead body can be looted like any item, and SSD and respawned bodies drop it (5).

Two ways to sell, and both are always there:

- [x] **The guild pallets.** `CFWoodenPalletSell` and `CFWoodenPalletBuy` get `CFGuildPallet` (in `finish.py`, since the file is ported). Opening a sell pallet lists the goods lying on it and sells them all to the Merchants' Guild, which keeps 50% because it teleports them away by magic, `fullResale` items included. A merchant is a guild member and keeps the full worth. No console was needed: the pallet opens the trading window itself.
- [x] A merchant standing within 2 tiles of a buy pallet gets their shop orders on it instead of in hand. Opening a buy pallet says so. Only merchants can order.
- [x] **A merchant's counter** (`CFMerchantCounter`) is for selling to the player merchant, and only a merchant can open it. An adventurer places goods on it. The merchant's window lists each one with its Market price and Your price in separate columns. Your price is four boxes (pp, gp, sp, cp), filled with the market price, which the merchant can type over. Buy sends what is typed (`CFCounterBuyMessage.Copper`), takes it from the merchant's wallet and lays the coins on the counter for the adventurer to pick up. Bought goods wait under Items stored, a window laid out like the shop, where the merchant takes each one or sells it to the guild at full worth. Changed on 11 November 2026: no till, no counter-wide rate, and no record of who placed what. Any merchant can work any counter, since the job has one slot. Tests: `CFEconomyTest`.

#### 2. Monster parts and harvesting

Built on 11 November 2026. `CFHarvestSystem`, `CFHarvestRules`, `CFHarvestable`, `CFSurvivalKnife`. Tests: `CFHarvestTest`.

- [x] Each monster's parts value is Battlezoo Bestiary's monster parts by creature level (Battlezoo Bestiary p. 133, Tables 2A to 2C), read from its level, so a rebalance moves it. We use the Light column (2A), because CarpFinder still drops coin as treasure and parts come on top of it. The table is in `CFHarvestRules`, from https://pf2easy.com/index.php?id=19435. Battlezoo gathers parts with no check; the Survival roll is ours.
- [x] Harvesting is butchering. Use a survival knife on a dead monster, or its Harvest verb: 5 seconds, once per body, and only for a character trained in Survival. Every monster has `CFHarvestable`. It replaces stock butchering: a stock mob that could be butchered by knife (`ToolRefinable`) or on the kitchen spike (`Butcherable`) gets `CFHarvestable` instead, with that list as its parts, so nothing is butchered without the check. A finished harvest removes the body: everything it wore or held drops, and its parts are scattered where it lay. It is not gibbed, so no organs are left. Every harvest gives generic monster parts (`CFMonsterParts`) plus the meat, bone and leather the monster lists, and the generic parts keep what rounding leaves so the total is exact. A critical failure removes the body with no parts. Player characters are never harvested. Changed on 11 November 2026; the body used to stay.
- [x] The harvest rolls Survival against the DC for the monster's level: a critical failure ruins the parts, a failure keeps half the value, a success all of it, and a critical success one and a half times.
- [x] The meat, leather, scraps and bone a monster gives are its parts and share its value (`CFPartsValue`, per item in a stack). Every monster also gives `CFMonsterParts`. Parts are treasure: the cleanup keeps them, and they sell to a merchant at their counter at the merchant's price, or on a guild sell pallet for half, or full for a merchant.
- [x] Meat on the drop lists: `CFFoodMeatBoar` for the boar, `CFFoodMeatMonster` for the bear, wolf and dragon.
- [x] A survival knife (`CFSurvivalKnife`, 5 sp, a d4 slashing agile finesse knife) is in every adventurer's kit and in the merchant's shop. It uses the dagger's sprite.

#### 3. PvP only by choice

Built on 11 November 2026. `CFPvpComponent`, `CFFactionSystem.CanHarm`, the `pvp` command (`CFPvpCommand`). Tests: `CFPvpTest`.

- [x] The four groups are a party with each other (`factions.yml`). Monsters still oppose everyone.
- [x] A `pvp` console command, typed in chat as `/pvp on`, `/pvp off`, or `/pvp` to toggle. Off by default. Two player characters can harm each other only when both have it on. This covers merchants too, who used to be fair game as Neutral.
- [x] It covers everything that asks `CanHarm` or `GetAlliance`: Strikes, spells and areas, projectiles, thrown weapons, maneuvers, reactions and flanking. Players always fight monsters: only player characters get `CFPvpComponent`, at spawn, so a ghost in a monster body is still a monster.
- [x] Crossed swords on the left of a player with PvP on (`CFPvpIcon`), and an examine line.
- [x] Turning it off waits 30 seconds after the player last hurt, or was hurt by, another player with PvP on (`CFDamagedEvent`).

#### 4. The dungeon wizard cleans up

Built on 11 November 2026. `CFDungeonCleanupSystem`, on `CFStationBasic` so every CF map has it. Tests: `CFUpkeepTest`.

- [x] Every hour a cleanup runs, with announcements from "The Dungeon Wizard" 15 minutes, 1 minute and 10 seconds before, then one saying how much was swept away. The interval and warnings are fields on `CFDungeonCleanup`, so a DM can change them in VV.
- [x] Cleaned, on every map that is not paused: dead monsters, blood and other puddles, and loose weapons and items.
- [x] Kept: anything inside a container; containers themselves; living creatures; bodies whose player can still return to them; coins and `fullResale` treasure, which monster parts will be; anchored things apart from puddles.
- [x] Kept: everything the mapper placed, spawners' loot included. Anything created within a second of its map counts as the mapper's.
- [x] Dead adventurers whose player can no longer return drop their bag and weapons, then go, as in 5.

#### 5. Respawning and SSD players

Built on 11 November 2026. `CFPlayerBodySystem`. Tests: `CFUpkeepTest`.

- [x] `respawn` deletes the old body after dropping its bag and weapons. Marked lines in `RespawnCommand.cs`.
- [x] Any player body gives its job slot back when it is deleted, however that happens (`CFPlayerBodyComponent`, through `ServerStationJobsSystem.TryAdjustJobSlot`).
- [x] A body left without its player for 15 minutes is removed: its bag and weapons are dropped on the ground first. Ghosting out of a body counts as leaving it, as stock's SSD does, so a dead player who waits 15 minutes as a ghost loses the body. The time is `SsdLimit` on the component.

### Playtest feedback, 9 November

#### Spell effects

- [x] A creature targeted by a spell with a save gets sparkle particles, coloured by the type of spell. `CFVfxSystem`, with the colour from the spell's damage type, or from its traits if it deals none.
- [x] A caster gets particles while casting, so people around them can tell. A subtle spell shows none.
- [x] Healing puts healing sparkles on both the healer and the one being healed. It is in `CFEffectSystem.Heal`, so anything that heals gets them.
- [x] An aura has a hard line where it ends, drawn as a magic border. `CFAuraOverlaySystem`. It is only drawn while the aura is doing something.

#### Combat

- [x] Melee aim assist. `CFMeleeAimSystem`: a left-click hits the closest enemy in reach within 60 degrees of the cursor, wherever the cursor is. Clicking an enemy in reach still hits that enemy. Neutral creatures and hidden ones have to be clicked. Right-click maneuvers do not use it.
- [x] Action pool cooldown goes to 1.2 seconds (`RegenSeconds`). It was really 1, not the 1.45 the docs said, so players are a little slower than before.
- [x] Cut the melee hit animation in half, so it is much faster.

#### GOAP

- [x] All mobs have a pool cooldown of 1.5 seconds, stock HTN mobs as well as GOAP ones (`NpcRegenSeconds`). Players stay at 1.2. A monster with a player in it counts as a player.
- [x] All mobs get a `ThinkingTimer`, default 1 second, which gives them a moment to think about their next attack. It is checked where a Strike or shot is attempted, so both AIs get it. Swings at doors and other obstacles do not wait.
- [x] Demoralize and Feint from GOAP wait for it as well (`CFGOAPManeuverStepSystem`). Tests: `CFGOAPTest`.
- [x] `thinkingTimer` is a field on `CFCombatant` in each creature's YAML, so it can differ per mob. A smarter mob with higher reflex, such as a boss, thinks faster. Every creature uses the default until someone sets one.

#### Medical kit

- [x] A medic healing someone with a kit force grapples them, so they cannot run away. There is no roll. The patient can still break out of it with Escape, which ends the treatment.
- [x] Rebalance: healing someone takes 12 seconds and costs 3 actions, one every 4 seconds starting at once. Running out of actions ends it.
- [x] The creature being healed gets the magic healing sparkles here too, at each of the 3 actions and when it heals.

#### Character setup

Built on 9 November 2026. Tests: `CFCharacterSetupTest`.

- [x] A character cannot ready up or join without an ancestry, background, class and job. Late join still opens the job list first, and is refused when a job is picked.
- [x] The ABCJ panel is Ancestry, Sprite, Background, Class, Job, Accept. Everything else stays hidden until Accept, which also saves.
- [x] The shop in Character Setup uses the merchant layout, with search and a quantity. It only sells what the job's loadouts offer, not a merchant's whole catalogue.
- [x] Everyone starts in clothes and shoes, with an adventurer's kit on their back: a backpack holding rope, a torch, flint and steel, a ration and a canteen of water. The kit is where extra copies go. Striking the flint on a torch has not been tried in a real client.
- [x] Extra copies are stored per job (`CFCoins.CopiesOf`), so two jobs that sell the same item do not share a count. Tests: `CFCharacterSetupTest`.

### Step 1: Make character options work

#### 1a. One pipeline for what an option grants

Built on 6 November 2026, except where marked. Tests: `CFGrantTest`. What changed and why is under "Grants" above.

- [x] `CFGrant`: an abstract data class like `CFEffect`, written in YAML as `!type:CFGrantBonus` and so on.
- [x] A `grants` list on `cfFeat`, `CFClassFeature`, `cfHeritage`, `cfAncestry` and `cfBackground`.
- [x] A `grants` list on the class choices.
- [x] `CFCharacterFeatureSystem.Apply(mob, grants, source)`, called at spawn and on level-up.
- [x] Move both `switch` statements into YAML. The flags on `CFCombatOptionsComponent` stay for now, set by `!type:CFGrantOption`.
- [x] Permanent bonuses in `CFBonusSystem`, and bonuses that only count against a trait. This replaces `SavesVsFear`.
- [x] A hook that lets a grant change a save's degree, matching `AdjustDefense`: `CFBonusSystem.UpgradeSave`, called from `CFConditionSystem.RollDefense`.
- [x] Traits on `CFEffectArgs`, read from the source, so any check can ask what it is rolling against.
- [x] A bonus against a trait counts on saves, Perception, attacks and AC (`CFBonusSystem.AgainstSource`). Tests: `CFGeneralFeatTest`.
- [x] The ids in `CFGrantProficiency` are checked by `CFFeatureCoverageTest`, so a typo fails a test.

| Grant                      | What it does                                                                               | First uses                                                                        |
| -------------------------- | ------------------------------------------------------------------------------------------ | --------------------------------------------------------------------------------- |
| `CFGrantProficiency`       | Raises a rank: a save, Perception, a weapon group, armor, spellcasting                     | About 30 class features: Weapon Expertise, Reflex Expertise, Perception Expertise |
| `CFGrantBonus`             | A bonus to a save, skill or AC, always or against a trait                                  | About 57 ancestry feats                                                           |
| `CFGrantSaveUpgrade`       | One degree better against a trait                                                          | Bravery, Death Warden Dwarf                                                       |
| `CFGrantResistance`        | Fixed, or half level                                                                       | Forge Dwarf, Arctic Elf, Strong-Blooded Dwarf                                     |
| `CFGrantWeaponFamiliarity` | Treats listed weapons as simpler                                                           | About 22 ancestry feats                                                           |
| `CFGrantSense`             | Low-light vision, scent, imprecise senses                                                  | Heritages, ancestry feats                                                         |
| `CFGrantMovement`          | `TBA`, not built. Climb, swim and fly all wait                                             | 6 ancestry feats                                                                  |
| `CFGrantSpell`             | An innate spell or a cantrip. A ranked spell is at will until 1f adds daily uses and focus | Seer Elf, Adapted Cantrip, every focus spell                                      |
| `CFGrantItem`              | Starting gear                                                                              | Clan Pistol, Alchemist's potions                                                  |
| `CFGrantAction`            | Adds an action to the wheel                                                                | 236 action and 30 free action feats                                               |
| `CFGrantReaction`          | A trigger and what it does. See 1b                                                         | 63 reaction feats                                                                 |
| `CFGrantOption`            | Sets a `CFCombatOptionsComponent` flag                                                     | Everything already coded                                                          |

#### 1b. The shapes actions come in

Most action feats share one of a few shapes, so build the shape once. An action is an entity with `CFActivity` and the usual `CFTargeting`, `CFCheck` and `CFDegreeEffects`. Do not write a new resolver.

- [x] Stances (21 feats). `CFStance` on an action, parented on `CFActStanceBase` in `Actions/stances.yml`, run by `CFStanceSystem`. Built on 9 November 2026, with Point-Blank, Mountain, Crane, Dragon and Tiger. The other 16 stances are filled in their waves. Tests: `CFStanceTest`.
    - One at a time, and another stance action waits 6 seconds. Using the same action again is Dismiss, which costs its action and does not wait.
    - It ends on being knocked out, when armor breaks an unarmored requirement, or on another stance action. Real time has no encounters, so it does not end when a fight does.
    - [x] Falling asleep ends a stance, from the condition or stock sleep. Paralyzed does not, because it is not being knocked out. Tests: `CFStanceTest`.
    - [x] A stance can need a ranged weapon, a melee weapon, a free hand or a shield in hand (`requiresRangedWeapon` and so on on `CFStance`), and ends when the creature lets go. Point-Blank Stance needs a ranged weapon. Mountain Stance's touching the ground is not checked, because nothing in the game flies yet. Tests: `CFStanceTest`.
- [x] Flourishes (36). Add `CFFlourish` to an action. `CFActionPoolSystem` allows one until the pool is next full. Flurry of Blows and Sudden Charge use it, and Vicious Swing keeps its code path. The rest are filled in their waves.
- [x] Spellshape (34 feats). `CFSpellshape` on an action, parented on `CFActSpellshapeBase` in `Actions/spellshapes.yml`, run by `CFSpellshapeSystem`. Built on 9 November 2026, with Reach Spell (7 classes) and Widen Spell (5 classes). The other 22 are filled in their waves. Tests: `CFSpellshapeTest`.
    - It waits for the next spell, and is lost after 6 seconds or when an action is spent on anything else. Free actions and reactions do not end it, though the rules say they should.
    - Touch spells have `touch: true` on `CFTargeting`: they reach the next tile in every direction, diagonals too, and Reach Spell makes that 30 feet. Tests: `CFTouchRangeTest`.
- [x] Auras. `CFAura` on a creature and `CFAuraEffect` entries, added with `!type:CFGrantAura`, run by `CFAuraSystem`. Built on 9 November 2026 for the Champion's aura, with Aura of Courage, Aura of Despair, Divine Health and Shields of the Spirit. Tests: `CFAuraTest`.
    - It looks up who is inside 4 times a second, through `CFEffectSystem.CollectArea`, only for creatures that have an aura. It is not a physics sensor: a 15-foot sensor would make the problems in `ss14rules.md` about the flanking sensor much worse, and would be a circle where emanations are tiles.
    - "At the end of your turn" is every 6 seconds, on the owner's own timer. A placeholder: the timing will probably change.

Reactions are still open in `roadmap.md`. These parts of them are done:

- [x] Reactions go in an order (`CFReactionOrderComponent`). For each trigger, the first one in the order that would change the outcome fires. A new reaction goes above every lower-level one, and the player can reorder them on the character window's Reactions tab. Reactive Strike, Shield Block, Reactive Shield and You're Next have places in it too. Tests: `CFReactionTest`. The tab has not been seen in a real client.
- [x] Triggers `CriticallyHit` (Scars of Steel) and `AllyWouldBeHit` (Guardian's Deflection). Tests: `CFReactionTest`.
- [x] Trigger `EnemyCastsSpell`. Counterspell (Wizard and Witch) spends a prepared charge of the same spell to counteract it, at that charge's rank, when an enemy within 60 feet casts it in sight. A countered spell's slot is still spent. Subtle spells cannot be countered. Tests: `CFReactionTest`.
- [x] Spell attacks trigger `AttackWouldHit`, as melee, so Deflect Projectile does not answer one. Reactive Shield still only answers Strikes. Tests: `CFReactionTest`.

#### 1c. Subclasses

Built on 9 November 2026. `CFClassChoices` decides what counts as a valid pick. Tests: `CFClassChoiceTest`. The builder buttons have not been clicked in a real client.

- [x] A `cfClassChoice` prototype with `grants`, and `ClassChoices` on `CFCharacterBuildData`. No database migration: a build saved without the field loads with an empty list.
- [x] A button in the builder, using the same list as Heritage. There is one button per `slot` a class has options in, so a class needs only its options.
- [x] `cfDeity`, for classes with `usesDeity` (Cleric and Champion). Deities are data on the character, not a religion system.
- [x] Rogue's rackets, in `Class/Choices/rogue.yml`. The Thief is finished. The others give their skills, armor and key attribute, and the rest is marked `TBA`.
- [x] Seven placeholder gods in `Character/deities.yml`, for Clerics and Champions. Each gives a skill, a favored weapon (`CFGrantWeaponFamiliarity`, which counts it as simple) and what Divine Font casts. Not clicked in a real client. Tests: `CFClassChoiceTest`.
- [x] A Ruffian, Scoundrel or Mastermind picks its key attribute with a `KeyAttribute` entry in `choices`, and keeps the racket's until it does. Not clicked in a real client. Tests: `CFGeneralFeatTest`.

#### 1d. Level-up

All of this is picked in the lobby and stored on `CFCharacterBuildData`, the way `ClassFeatLevel2` is. `LevelUp` only hands it over. The builder slots have not been clicked in a real client. Tests: `CFLevelChoicesTest`.

- [x] Slots for levels 2 to 5: skill increases at 3 and 5, ability boosts at 5, a general feat at 3, and skill feats at 2 and 4. Picked on the Level Up tab since 11 November 2026, not in the lobby.
- [x] The same choices copied to `CFExperienceComponent` at spawn, checked again there because they come from a client, and applied by `LevelUp`.
- [x] Run class features from `LevelUp` when their level is reached.
- [x] The feat a background names, at level 1: `skillFeats` on `cfBackground`, read through `CFSkills.SelectedFeats`. It needs no qualifying and cannot be taken again in a slot. Three backgrounds name two feats and get both, which has not been checked against the rules (Hermean Heritor and the ones with Hefty Hauler or Diehard). Contract Negotiator and Ravening's Desperation are from other books and are not granted.
- [x] Extra slots for classes that get more: `bonusSkillFeats` and `bonusSkillIncreases` on `cfClass`. Only the Rogue has them (skill feats at 1, 3, 5 and increases at 2, 4). Not clicked in a real client. Check whether the Investigator should too.
- [x] Changing a pick clears any later feat the build no longer qualifies for (`CFSkills.DropUnqualifiedFeats`), in the builder and again at spawn. Changing ancestry goes around it, so that case is only caught at spawn. Tests: `CFLevelChoicesTest`.
- [x] Spell slots grow with level. `laterSlots` on a class's `spellcasting` holds its Spells per Day table from Archives of Nethys, `GrowSpellbook` applies it on level up, and the builder offers every slot through level 5. Tests: `CFSpellSlotTest`. A pick only counts once the slot for it has arrived, by its order in that rank. A Wizard's curriculum slot is not built, and Divine Font's extra slots stay at rank 1 where the table moves them to the highest rank.

#### 1e. Skill and general feats

`Feats/General/feats.yml` holds 131 feats through level 4 from Player Core, Player Core 2 and GM Core, with the site's one line summaries. `.agent/port-scripts/general_feats.py` rewrites that file from Archives of Nethys, so put fixes in the script. Of 74 feats backgrounds name, 65 match by name.

- [x] Prerequisites that name another feat, an attribute or a heritage are data (`requiresFeats`, `requiresAbility`, `requiresHeritage`), written by `.agent/port-scripts/prerequisites.py`. Run it after `general_feats.py`. The builder only lists feats the build qualifies for, and `CFSkills.DropUnqualifiedFeats` clears one that stops qualifying, for class and ancestry slots too. Tests: `CFLevelChoicesTest`.

#### 1f. Spells

- [x] Dispel Magic, on PF2e counteract rules (`CFCounteractSystem`). Spells cast through a spell action remember what they put on a creature: bonuses, and conditions `EndCondition` can end. Dispel Magic aims at an enemy's spell first, then the highest rank. Tests: `CFCounteractTest`.
- [x] Animal Form, as a battle form (`CFBattleFormSystem`). A mode menu picks ape, bear, bull, canine, cat or deer. For a minute the caster fights with the animal's attack at +9 to hit and +1 damage, has AC 16 plus level and 5 temporary Hit Points, and moves at the animal's Speed. Its own attack and AC count instead when higher. No spells or weapons in the form, and it ends at 0 Hit Points. Tests: `CFBattleFormTest`. Not seen in a real client.
- [x] Figment conjures a ghostly copy of a random shop item that vanishes when touched and fades after a minute. Sigil paints a glowing crayon rune on the floor, one per caster. Know the Way puts an arrow a tile north of the caster that points north on any screen rotation. Tests: `CFUtilityCantripTest`. Not seen in a real client, so the arrow's direction and the tint are unchecked by eye.
- [x] Command picks Approach, Drop, Fall, Flee or Halt from a radial menu, then a creature. On a failed Will save it obeys for 6 seconds, 12 on a critical failure. GOAP brains plan `Obey`. Stock HTN mobs have their HTN paused and are walked by GOAP steering. It is linguistic, so a creature that does not understand the caster's language ignores it, and animals know only Bestial. Tests: `CFCommandTest`. Not seen in a real client.
- [x] Focus spells: `focus: true` on `CFSpell` and `CFGrantFocusSpell`, up to 3 Focus Points, refilled by a long rest. Refocus gives one back after 10 world minutes (2.5 real minutes at the default clock), and moving or being hurt interrupts it. In `Spells/Focus/`. Tempest Surge and Force Bolt are the first ones. Tests: `CFFocusTest`.
- [x] Casting from a higher slot. A spell resolves at the rank of the slot it was paid from (`CFSpellComponent.ResolvedRank`). A prepared caster puts it in a higher slot in the lobby or on the sheet. A spontaneous caster has to learn it at that rank (`KnownAtRank`). Tests: `CFSpellSlotTest`. Not seen in a real client.
- [x] A spell castable at several ranks opens a radial menu of them, before its mode or bolt count (`CFRankMenuSystem`). The rank is sent on the perform request and checked when it is paid for. Tests: `CFSpellSlotTest`. Not seen in a real client.
- [x] Signature Spells: one spell of each rank, picked in the builder through a `SignatureSpell` entry in `choices`, cast at any rank with a slot from level 3. For Bard, Oracle, Psychic, Sorcerer and Summoner. Not clicked in a real client. Tests: `CFSpellSlotTest`.
- [x] Divine Font's slots sit at the cleric's highest rank and move up as it levels (`FontSlots`), so Heal and Harm heighten. They are still Charisma modifier, at least 1, where the rules say 1 plus Charisma. Kept on purpose. Tests: `CFSpellSlotTest`.

#### 1g. Waves

Do 1a to 1d first, then work through these. For each entry: read it on Archives of Nethys, replace the placeholder in its `.ftl` with a short note in our own words, add its `grants`, and add a test where it does more than a stat change. An entry that cannot work in play keeps its flavour text and the word `TBA`. A class is finished when every feature and feat has grants or `TBA`.

| Wave | Options                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                          | Feats                  |
| ---- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ | ---------------------- |
| 1    | Ancestries and heritages. Mostly grants, and no subclass needed. Worked through on 9 November 2026. Heritages: 60 have working effects and 77 are marked `TBA`. Ancestry feats: 38 new ones work, and the rest are marked. Entries that only had `TBA` added still need their text checked against the rules when each is built. Tests: `CFHeritageTest`, `CFAncestryFeatTest`                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                   | 255, and 149 heritages |
|      | Wave 1 waits on: climb, swim and fly, a rule for choosing another ancestry's feats, and a `cfFeat` that needs a heritage (prerequisites are text)                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                |                        |
| 2    | Fighter, Rogue, Ranger. First pass on 9 November 2026: class features, Hunter's Edge, Sneak Attack limits and 9 passive feats work, and the rest say `TBA`. Tests: `CFWave2Test`. Strike actions: `CFStrikeAction` in `Actions/strikes.yml`, with Intimidating Strike, Dual-Handed Assault, Lunge, Head Stomp, Twin Takedown and Hunter's Aim (tests: `CFStrikeActionTest`). Still to do: Strikes that hit several targets (Swipe, Quick Reversal, Double Shot), Strikes that add a maneuver (Brutish Shove, Slam Down, Sleek Reposition, Combat Grab), and two shots from a bow that holds one arrow (Hunted Shot)                                                                                                                                                                                                                                                                                                                              | 81                     |
| 3    | Cleric, Wizard, Bard, Druid, Witch. Started on 9 November 2026: focus spells, all subclasses as choices, and class features that are rank raises. Most subclasses are still mostly `TBA`: their feats and focus spells. Feats worked through on 9 November 2026: 15 work, and the rest say `TBA`, mostly waiting on composition spells, domains, familiars, battle forms and the Witch's lessons. Feats that need a muse, order, racket or doctrine now require it (`requiresChoice`). Tests: `CFWave3Test`                                                                                                                                                                                                                                                                                                                                                                                                                                      | 105                    |
| 4    | Barbarian, Champion, Monk, Swashbuckler, Investigator, Alchemist, Sorcerer, Oracle. First pass on 9 November 2026: every subclass is a choice, level 1 to 5 class features are done or say `TBA`, every feat has its own note, and 22 more feats work. Tests: `CFWave4Test`. A Sorcerer's bloodline sets its tradition (`tradition` on `cfClassChoice`). Still to do: Alchemist versatile vials and Quick Alchemy, blood magic and bloodline focus spells, Oracle curses and revelation spells, a time limit on Rage, and Intelligence on a stored Devise a Stratagem roll. Witch patrons could set their tradition the same way                                                                                                                                                                                                                                                                                                                 | 179                    |
| 5    | Magus, Thaumaturge, Gunslinger, Inventor, Psychic, Commander, Guardian, Necromancer, Animist, Exemplar, Runesmith. First pass on 9 November 2026: subclasses that mean something today are choices, level 1 to 5 class features are done or say `TBA`, and every feat has its own note. Tests: `CFWave5Test`. The systems this wave waited on are built: see the list below, which also says what each still lacks                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                               | 197                    |
| 6    | Summoner. First pass on 9 November 2026. An eidolon is a companion ordered by pointing, and a ghost role so another player can take it: `CFEidolonServerSystem`, `Companions/eidolons.yml`, and three builder slots in `Choices/summoner.yml` (type, key attribute, attack). Hit Points are one pool, kept in step by comparing both bodies each tick. It has its own action pool, where the rules share one, because a second player would otherwise be spending the Summoner's actions. It stays within 100 feet. Tests: `CFEidolonTest`. All 15 types set a tradition, skills and attributes. Every type uses one placeholder body. Furious Strike, Tendril Strike and Dragon Breath work, the Ooze's resistance and the Undead's void healing work, and the other types' abilities say `TBA`. Not built: the second attack and the primary attack's traits, Act Together, Share Senses, runes and gear on eidolons, and most evolution feats | 23                     |

Witch familiars, Druid animal companions and Summoner eidolons all lean on `cfPet`, and "Companions have no inventory" under Step 4 gets in their way.

- [x] Feats with no effect show `(TBA)` in the builder's lists.
- [x] Heritages show `(TBA)` in the builder when they have no effect at all. One with part of its rules working keeps its name and says which part is `TBA` in its text. Tests: `CFHeritageTest`.
- [x] Unfinished class features show `(TBA)` in the class's description in the builder, when nothing about them works yet (`CFClassFeature.Unfinished`). Not seen in a real client.
- [x] `CFFeatureCoverageTest`: fails on a placeholder in any class, on a class feat with no effect and no `TBA`, on a mistyped proficiency, and on an option in the files that did not load.
- [x] Kineticist is not included, and its stray feat file is gone.
- [x] A pass on 10 November 2026: Twin Parry (Fighter, Ranger), Raise Symbol (Cleric) and Story Crooner's Performance bonus work. `CFEffectAction` can need a melee weapon in each hand. Tests: `CFEffectActionFeatTest`. Most of the 465 class feats still marked `TBA` wait on a missing system (mounts, climb and swim, compositions, familiars, temporary Hit Points from actions), not on data.
- [x] Temporary Hit Points (`CFTemporaryHpSystem`, `CFTemporaryHpEffect`). Damage takes them first, they do not stack, and they can run out or end with their source. Rage gives level plus Constitution, once a minute, ending with the Rage. Second Wind and Armored Courage work. Battle forms use them too. Tests: `CFTemporaryHpTest`.

#### Systems Wave 5 is waiting on

Do all of these before Wave 6. Smallest first, each landing working and tested.

- [x] Recharging Spellstrike. `SpellstrikeSpent` on `CFCombatOptionsComponent`, recharged by its action or by a spell with `conflux: true`. Tests: `CFGuardianMagusTest`. Choosing which spell goes into the Strike, and counting as two attacks for Multiple Attack Penalty: not built. Each hybrid study's own conflux spell: not built.
- [x] Taunt. `CFTauntSystem`, and Intercept Attack as the `InterceptsDamage` trigger. Tests: `CFGuardianMagusTest`. Taunts do not change who an NPC chooses to attack, and an area that also holds the taunter still counts as ignoring them. Intercept Attack does not move the Guardian.
- [x] Firearms. `Entities/Objects/Weapons/Ranged/CFFirearms.yml`, on the crossbow pipeline: each shot pays for its reload. `CFReloadSystem` loads from what the user carries, and a slinger's reload prepays the next shot. Concussive, kickback and scatter are trait rules. Tests: `CFFirearmTest`. Misfires are not built, because nothing tracks cleaning a weapon. Scatter only splashes enemies. Capacity weapons and combination weapons are not built.
- [x] Implements. `CFImplement` on an item, in `Entities/Objects/Misc/CFImplements.yml`, and `CFImplementSystem` for what is held. Tests: `CFImplementTest`. Implement's Empowerment and the initiate benefits of Amulet, Chalice, Lantern, Regalia, Shield, Tome, Wand and Weapon work, in part. Bell, Censer and Mirror give the item only. Adept benefits and esoterica are not built. The Censer has no art of its own and uses the Arabian lamp.
- [x] Psi amps. `CFPsiSystem`. `CFActAmp` is a free spellshape that arms the next psi cantrip, which spends a Focus Point. What an amp does is data on `CFPsiCantrip` on the spell's action. Unleash Psyche and three of four psyche actions work. Tests: `CFPsiTest`. Amps from feats (Mental Balm, Homing Beacon, Warp Space), forbidden thought, distortion lens, warp step, message and telekinetic hand are not built. Telekinetic Rend is one 10-foot burst, not two 5-foot ones. Stunned, the temporary Hit Points on Frostbite and the Oscillating Wave's alternation are not built.
- [x] Tactics and the banner. `CFTacticSystem`, `Actions/tactics.yml`, and the item `CFCommanderBanner`. Three tactics are picked in the builder as `cfClassChoice` slots, because everything is chosen in the lobby. The squad is the Commander plus 2 + Intelligence nearest allies in the banner's 30 feet. Tests: `CFTacticTest`. Seven of the level 1 tactics work. Real time cannot make other players move, so a tactic's Stride or Step is +10 feet Speed for 3 seconds. Double Team, End it!, Coordinating Maneuvers, Mountaineering and Naval Training, Passage of Lines, Protective Screen and Shadows in the Moonlight are not built, and nor are the folio, Plant Banner, Warfare Lore or the penalty for losing the banner.
- [x] Innovations. `CFInventorSystem`, items in `Entities/Objects/Misc/CFInnovations.yml`, the construct in `Companions/constructs.yml`. A class choice picks the innovation and another its modification. Overdrive, Explode and the unstable check work. A broken innovation is usable again after the time Refocus takes. Tests: `CFInnovationTest`. The construct has the prototype's statistics from Guns & Gears, on a stock clean bot body. Its second attack, and being broken and repaired at 0 Hit Points, are not built. Companions level with their owner through `CFCompanionSystem.MatchOwnerLevel`. Tests: `CFCompanionLevelTest`. Construct modifications, Ranged Blunt Shot, weapons other than the longsword base, razing and hampering are not built.
- [x] Thralls. `CFThrallSystem` (Shared) and `CFThrallServerSystem`. `CFThrall` in `Companions/thralls.yml`, a level -1 summoned companion with 1 Hit Point that fights on a GOAP brain since 11 November. Create Thrall, Thrall Charge, Command a Thrall and the grave spells cast on a thrall through `CFThrallBlastEffect`. Tests: `CFThrallTest`. Thralls spawn beside the Necromancer without checking the tile is free. Their Strikes do not count toward the Necromancer's Multiple Attack Penalty. Inevitable Return, Consume Thrall, Thrall Teamwork, Song of the Soul, Muscle Barrier and regaining Focus by destroying a thrall are not built.
- [x] Apparitions. `CFApparitionSystem`, `CFApparitions` and `CFSustain` in `Spells/`. Two apparitions are picked in the builder (`Choices/apparitions.yml`), the Primary slot and the Second, and `group` keeps a build from taking one twice. Apparition slots are their own pool on `CFSpellbookComponent`, spent like a spontaneous caster's. Sustaining is using the action again: 1 action, no Focus Point, once per 6 seconds, lapsing after 12, for up to a minute. Tests: `CFApparitionTest`. One apparition slot per rank, at levels 1, 3 and 5, from the class table. Most apparition spells do not exist in the game yet, so each option's text says which are missing, and some apparitions teach nothing yet. Traveling Workshop and Darkened Forest Form are not built, so Crafter and Stalker have no vessel. Several vessels are partial, and their summaries say how. Heightening apparition spells waits for casting from a higher slot (1f). Changing primary on Refocus, Relinquish Control, Apparition Sense, spirit familiars and Channeler's Stance are not built.
- [x] Ikons. `CFIkonSystem`, `cfIkon` prototypes in `Combat/ikons.yml`, actions in `Actions/ikons.yml`, and three builder slots in `Choices/exemplar.yml`. A Shift action per ikon moves the spark, and a transcendence is greyed out until it can be used. Weapon ikons are whatever matching weapon is in hand, not a chosen item. Worn ikons need no item at all. After a transcendence the spark goes to the next ikon, because real time has no pause to choose in. Tests: `CFIkonTest`. Not built: Shadow Sheath's copies, Fetching Bangles, Horn of Plenty, the transcendences of Bands, Pelt, Skybearer's Belt, Shadow Sheath and Victor's Wreath, Diehard on the Scar, armor against ranged only and melee only, and every Exemplar feat that imbues an ikon. Root epithets train their skill at level 1, not 3. Only Brave and Radiant do anything more. Spirit damage is dealt as a second hit, so it shows as its own number.
- [x] Runes. `CFRuneSystem`, `Combat/runes.yml`, `Actions/runes.yml`, `Crafting/rune_recipes.yml`, and six builder slots in `Choices/runesmith.yml`. A `craftingRecipe` with `attachRune: true` puts its result on a weapon or armor lying on the bench instead of making an item, so the workbench is how item runes and etched Runesmith runes get on things. Recipes follow the normal level rule, so only +1 weapon potency and striking are attachable to weapons at level cap 5, with armor potency at level 5. Trace Rune is one action per rune, 1 action adjacent and 2 from further away, and lasts 12 seconds. Invoke Rune targets a creature and sets off up to two runes on it and what it holds. Tests: `CFRuneTest`. Passives and invocations that need something unbuilt say so in each option: Baruiel, Ledria, Oljinex, Pluuna, Tilus and Zohk have no invocation yet. Not built: etching on a creature, invoking runes on two different creatures at once, the level 5 diacritic runes, shield and armor property runes, the artisan's toolkit requirement, upgrading a rune by paying the difference, and Magical Crafting. Rune items use a placeholder sprite from CP14's magic trap sheet. Materials to craft a rune item itself are not defined, so they come from the shop or as loot.

#### Action HUD

Built on 9 November 2026, between Waves 3 and 4. How it works is under "Game HUD" in `ss14.md`. Tests: `CFDeckLogicTest`, `CFHudDeckTest`. Accepted in a real client on 9 November 2026.

- [x] Prepared casters can put a lower-rank spell in a higher slot, by dragging it there. Add uses its own rank first.
- [x] The Items tab is gone (11 November 2026): items are used in hand. The All tab is Basic, Spells & Features and Custom, with two dividers.

#### Languages

Built on 6 November 2026. `Content.Shared/_CF/Languages`, and `CFSpeech` in `Content.Server/_CF/Languages/ChatSystem.CF.cs`. Tests: `CFLanguageTest`. The builder button has not been used in a real client.

- [x] A player in a kobold could not read their own speech (15 November 2026). It was not the language check: the stock kobold body has a `ReplacementAccent` that swaps every line for "Yip" or "Grrar" before languages are looked at, so everyone heard that. A creature with `CFLanguages` now loses an accent that replaces whole lines (`CFLanguageAccentSystem`), and a speaker is never treated as a foreign listener of their own words.
- [x] The language menu, after Starlight's (`C:\project\starlight-ss14`, used with permission and credited in each file): a speech bubble button on the top bar opens a list of the languages the body knows, with a Speak button each (`CFLanguageMenuWindow`, `CFLanguageMenuUIController`, `CFLanguageMenuSystem`). The Speak verb on yourself is gone. The button has no key, because upstream keybinds are not edited.
- [x] Known languages are on the character sheet, beside Speed. Not seen in a real client.
- [x] Multilingual and Nomadic Halfling teach languages through a `Language` entry in `choices`, so the player picks. Only common languages are offered. `CFGrantLanguage` was not needed. Tests: `CFLevelChoicesTest`.
- [x] A level 5 boost that raises Intelligence teaches one more language. The builder adds a slot for it, and `LevelUp` hands it over at level 5 (`xp.LanguageLevel5`). Tests: `CFLanguageTest`.
- [x] Kobolds speak Draconic and Sakvroth, not Common, so a party needs one of those to talk to them. Tests: `CFLanguageTest`.
- [x] Animals speak `Bestial` and mindless undead and oozes `Mindless`: noises no one can learn, so a player in one of their bodies cannot talk or understand speech. Tests: `CFLanguageTest`.

#### Rest

Built on 6 November 2026. `CFLongRestSystem`. Tests: `CFLongRestTest`.

- [x] A long rest is refused with a living enemy within 50 feet and in the open, and has a cooldown of 15 real minutes per character. This replaces PF2e's 8 hours and once a day, on purpose, for pace. It only counts creatures whose `cfFaction` opposes the sleeper's. Tests: `CFLongRestTest`.

#### 1.1 A grant that gives a feat (15 November 2026)

Tests: `CFGrantFeatTest`.

- [x] `CFGrantFeat`: a feat with everything it gives. `CFCharacterFeatureSystem.ApplyFeat` moved to Shared from the spawn system, and a feat is applied once per character, so a heritage's feat picked again in a slot is not doubled. `HasFeat` says whether one was given.
- [x] `kind: Feat` in `choices`, with `featSlot` (general, skill, class or ancestry) and `featLevel`. `CFOptionChoices.Allowed` lists what the build qualifies for. `CFSkills.ExtraFeats` collects feats given or chosen this way, `SelectedFeats` includes them, and the Level Up tab and the lobby do not offer one again. Validation of a feat pick reads skill ranks, which read the picks, so `Valid(checkFeats: false)` takes a feat pick on kind alone on that path.
- [x] Heritages: Hold-Scarred Orc, Nine Lives Catfolk, Laborer Android, Versatile Human, and nine that give a feat still marked `TBA`. Human feats: General Training, Natural Ambition. Guardian's Tough to Kill: Diehard, and once a day the first time dying would reach 3 or more it stays at 2 (`ToughToKill` on `CFCombatOptions`, given back by a long rest). Nine Lives: recovery checks ignore the dying value. Exemplar's Scar of the Survivor gives Diehard.

#### 1.2 to 1.19 The heritages (16 November 2026)

Tests: `CFHeritageEffectsTest`. 113 of 149 heritages have an effect, up from 84.

- [x] `CFGrantTemperatureTolerance` on `CFTemperatureTolerance`, read by `CFEnvironmentRules.Eased` after gear.
- [x] `CFBonusStat.ManeuverDc` and `Maneuvers`, applied in `CFConditionSystem.RollSkill` for Athletics checks with the attack trait.
- [x] `CFGrantSeek` on `CFSeekSense`: a Seek bonus in range, and easier flat checks against concealed and hidden creatures in range.
- [x] `halfDistance` on `CFGrantSafeFall`; `CFGrantClimb` on `CFCombatOptions`, read by `CFZLevelSystem.Climb`.
- [x] `deadly`, `versatile`, `traitsOnly` on `CFGrantUnarmedAttack`.
- [x] `kind: DamageType` in `choices`, and `CFGrantChosenResistance`, which reads the pick with `CFCharacterFeatureSystem.Pick`.
- [x] `CFDailyUses` on an action entity, `CFDailyUseSystem`, restored by a long rest, greyed on the HUD. `Actions/heritages.yml`: Shift Colors, Jinx, Tail Toxin, Shadow Blur, Grow Fruit (`CFLeshyFruit`).
- [x] `CFBonusWhile.HandsFree`; `meleeOnly` on a reaction; `CFGrantTrait`; `StrongBlooded` and `EasierBurning` options; an action's effects carry its creature's traits.

#### 1.8 Scent trails, from Starlight (16 November 2026)

Tests: `CFScentTest`. Ported from Starlight's Scent system with permission, credited in each file, cut down to what CF needs.

- [x] `Content.*/_CF/Scent/`: `CFScent` (every character at spawn, and `CFBaseMonster`) emits `CFScentMarker` marks every 1.5 seconds, merging into the last one within a tile. They last 300 seconds and sit on visibility layer 64, so only a smeller that is sniffing is sent them.
- [x] `CFSmeller` with the free `CFActSniff` action, from `CFGrantSense` with `Scent` and on the wolf. `CFScentServerSystem` adds the layer to the eye's mask; `CFScentClientSystem` colours each mark by its scent id, scales it by strength and fades it.
- [x] The two icons are in `Resources/Textures/_Starlight/Interface/Actions/actions_scent.rsi`, with attribution.

#### 2.1 and 2.2 Ancestry feat notes, and feats that give a feat (16 November 2026)

- [x] Every ancestry feat with no effect has a note in our words and `TBA`, written from the Archives of Nethys text. The search index at `elasticsearch.aonprd.com/aon/_search?q=category:feat AND trait:<ancestry> AND (level:1 OR level:5)` returns an ancestry's feats as JSON in one fetch, where the site's own feat list pages are built by script and come back empty.
- [x] 17 feats grant the general feat they name with `CFGrantFeat`; 16 more got an effect from existing grants. `DefyDeath` and `EasierBleeding` joined `CFCombatOptions`.

#### 2.5 Rerolls on skill checks (16 November 2026)

Tests: `CFSkillLuckTest`.

- [x] `CFReactionTrigger.SkillCheckWouldFail`, answered by `CFReactionSystem.AnswerSkillCheck`. `CFConditionSystem.RollSkill`, `RollSkillAgainst`, `TryDemoralize` and `TryFeint` roll their d20 in the open and pass it through. New reaction fields: `skills`, `andSkillChecks`, `needsTrained`, `resultOfProficiency`, `criticalFailureIsFailure`.
- [x] `CFGrantWidenReaction` edits a known reaction by its name, for feats that improve another feat's reaction.
- [x] Halfling Luck, Elven Persistence, Lucky Break, Squawk.

#### 2.6 Ancestry feat actions (16 November 2026)

Tests: `CFAncestryActionTest`. `Resources/Prototypes/_CF/Actions/ancestry.yml`.

- [x] `skill` on `CFCheck`: the user rolls that skill against the target's defense DC instead of the target saving, and the degree is the user's. Goblin Song, Catfolk Dance.
- [x] `CFActivityKind.Demoralize` and `Feint` for an action that does either at its own range. `EnvenomFangs` shares Tail Toxin's venom, now with `ToxinDice`, `ToxinDie` and `ToxinUnarmedOnly` on `CFCombatOptions`.
- [x] `needsBothHandsFree` on `CFEffectAction`. `CFGrantChosenAction` grants one of several actions by the option's pick.
- [x] Nine feats: Kobold Breath, Goblin Song, Loud Singer, Terrifying Croak, Grovel, Catfolk Dance, Kneecap, Rabid Sprint, Envenom Fangs.

### Step 2: Finish the rebuild

Left from re-importing the other machine's lost work. Details of what was rebuilt are under "Rebuild status" above.

- [x] The `Chemicals` guide failure. That entry no longer exists, and all 57 guide entries pass.
- [x] Recipes: the 59 from `recipes.py` are in `recipes_ported.yml`. Known limits: stack groups use the plain material, so birch planks do not count. Cooking recipes wait for a station. 73 results are not ported (clothing, backpacks, vials, CP14's key and lock items). 4 need an unported ingredient: Screwdriver, ElfPlushie, AgaricPlushie, SkeletonPlushie.
- [x] Recipes of our own for the Phase 3 weapons, in `recipes_weapons.yml`.
- [x] `Sharp` has no replacement: butchering goes through the kitchen spike. `ToggleableLightVisuals` is now `ToggleableVisuals`. Both are in `ss14rules.md`.
- [x] `CFSiteWallStone` is back to `CFWallStone`. Standing has a test: `StandingCostsOneActionAndWaitsForIt`.
- [x] `codebase.md` and `ss14rules.md` have the new folders and the engine differences from the port.

### Step 5: AI

The labels are the sections of Phase 6 above, which has the design. `goap.md` is how it works now.

**6g. Verify**

- [x] Measure how much slower GOAP is than stock HTN, with the same mobs on the same map. Measured on 10 November 2026 with `CFGOAPStressTest`, results in `ai-testing.md`. At 30 mobs GOAP costs about 1 ms per tick against stock's 0.1 to 0.4, about 3% of a 30 tick server's time. That is cheap enough to move every mob to GOAP.
- [x] Sleep mode: a brain sleeps with no living player within 60 feet, and wakes when one comes in. It waits 10 seconds after the last player leaves before sleeping, and stays awake while it can see an enemy. Being hurt wakes it and its group. A sleeping mob costs nothing. `CFGOAPSleepSystem`, tests: `CFGOAPSleepTest`.
- [x] GOAP steering is most of its cost. Three speedups on 10 November 2026: feelers look every third tick, long sight rays every 0.25 seconds, and walls and lava are kept on the grid instead of searched for each tick. GOAP AI time fell about 30% idle and 10 to 20% in fights, 0.77 ms for 30 idle mobs. See "Feelers and the safety circle" in `goap.md`.
- [x] Calm goals (`Idle`, `GoHome`) think once a second instead of twice, and cast no long rays. On open floor they cast no rays at all. GOAP AI for 30 idle mobs went from 0.77 to 0.64 ms. The open floor part has not been measured, because the stress map is a maze.
- [x] A mob that opens a door walks through it, then builds its field again from the far side. Tests: `ItWalksThroughADoorThenBuildsANewField`. Not seen in a real client.
- [x] GOAP kobolds deal far less damage than stock ones in the stress test (226 against 1,191 at 30 mobs). This is intended: stock AI spams attacks, and GOAP flanks, repositions, holds back and runs.

**6j. Tactics (6 November 2026)**

- [x] Every CF monster thinks with GOAP, from its base (10 November 2026). Animals use `Beast` tactics, the sewer ooze and skeleton guards `Mindless`, kobold warriors `Default`. Encounters replace tactics only when they name some, and a leader with `keepOwnLists` keeps its own. Stock SS14 mobs keep their own AI. Companions moved to GOAP on 11 November. Tests: `CFMonsterTest`, `CFGOAPEncounterTest`, `CFSkeletonguardTest`. Not seen in a real client.
- [x] Monsters live in a folder per creature type under `Entities/Mobs/Creatures/`, with the type on `CFTrait`. `MonstrousHumanoid` and `Outsider` were added as traits, though the remaster has neither.
- [x] GOAP for companions, eidolons, thralls and constructs (11 November 2026). See the first Do first section. Tests: `CFCompanionGoapTest`.

**6k. Furniture, and a run on the maze map (6 November 2026)**

- [x] `Wander` ran at full speed, could jam in a corridor, and paced at the edge of its home range. Replaced on 13 November 2026 by walks to spots it can reach in a straight line, inside its range, with rests between (see GOAP movement under Do first).

### Seen in a real client

These were open as "not seen in a real client". They were looked at in play by 15 November 2026 and seem to work for now, so they are closed. The text is the old note, with where it came from.

- [x] GOAP movement, 13 November: Not seen in a real client: how any of this looks, and whether the rests and slowing distances feel right. They are profile fields (`arriveRadius`, `wanderRestMin`, `wanderRestMax`, `wanderDistance`).
- [x] chasm edges, 13 November: Not seen in a real client: the drift, the popups, and the Weightless alert that shows while slipping.
- [x] Bard fixes, 13 November: Not seen in a real client: the ring, the lute's tint and glow, songs playing on with the window shut.
- [x] holstering, 13 November: Not seen in a real client: how each weapon looks on the belt and back, and which side it hangs on.
- [x] HUD fixes, 11 November: Not seen in a real client: the slots on the separated layout, and the keys on a deck tab.
- [x] HUD and menus, 11 November: Not seen in a real client: the Level Up tab, its feat and spell windows, and the popup.
- [x] HUD and menus, 11 November: Not seen in a real client: the Respawn button.
- [x] monsters, summons and companions, 11 November: Not seen in a real client: companions fighting by themselves, coming back, fetching, and the smoke puff.
- [x] 1. Money in a wallet: Not seen in a real client: the wallet in a pocket, the counter's till controls, and opening a pallet. A pallet is drawn under the goods on it, so it may need right-click, Open, when something lies on it.
- [x] 2. Monster parts and harvesting: Not seen in a real client: the Harvest verb, the do-after, and the popups.
- [x] 3. PvP only by choice: Not seen in a real client: the icon, and `/pvp` typed in chat.
- [x] Playtest feedback, 9 November: Not seen in a real client: the sparkles and their colours, the aura border, the faster swing, and aim assist with a real mouse.
- [x] Character setup: Not seen in a real client: the ABCJ panel and Accept, the shop inside Character Setup, and how the clothes look on each body.
- [x] 1a. One pipeline for what an option grants: Low-light vision is a dimmer darkvision overlay, chosen by eye and not seen in a real client.
- [x] 1b. The shapes actions come in: Stances: Not seen in a real client: the action button lighting up while in a stance.
- [x] 1b. The shapes actions come in: Spellshape: Not seen in a real client: the widened area overlay and the action button lighting up.
- [x] 1b. The shapes actions come in: Auras: Not seen in a real client, nor is its border (`CFAuraOverlaySystem`).
- [x] Languages: Not seen in a real client: the button and the menu.
- [x] Step 4: Close the rules gaps: The spin, sprite hiding, instrument, Hide verb, Alt+Z and pointing inputs have only been tested through code, not played in a real client.

## The roadmap as it stood on 19 December 2026

Moved here whole when the roadmap was rebuilt around what is still open. Items that only said something had not been played or tested were dropped. What is still open is in `roadmap.md`; this keeps how each part landed.

The plan for the next stretch of work. Tick items off as they land, and move finished work to `roadmapold.md`, which holds the history of everything already built. Everything ticked off up to 15 November 2026 was moved there on that day.

Source of rules: https://2e.aonprd.com/ (Remaster). Source of structure and assets: `C:\project\crystall-punk-14` (**read-only**: copy from it, never edit it).

Order: Step 1 first, working down its lists. The loose ends after it are small and can be taken when that system is next touched.

### Step 1: Make character options work

Players can pick hundreds of options that do nothing, or only part of what they say. Each of those has `TBA` in its text. This step is the list of features those notes are waiting on, from a scan of every `TBA` on 15 November 2026, in the order to work through: heritages, ancestry feats, class feats, class features and subclasses, spells.

The pipeline all of this runs on is built: grants, stances, flourishes, spellshapes, reactions, auras, subclass choices, level-up and focus spells. How each works is in `Projectinstructions.md`, and how it landed is in `roadmapold.md`.

#### Where it stands

Measured on 23 November 2026, after difficult terrain (1.11), the Fighter, Rogue and Ranger leftovers, Cleric domains, Heal and Harm, the Wizard's schools, the Bard's compositions, the Druid's orders, the Witch's hexes, the Barbarian's instincts, the Champion's cause feats, the Monk's qi spells, the Swashbuckler's finishers, the Investigator's stratagems, the Alchemist's vials, the Sorcerer's blood magic, the Oracle's curse, the Magus's conflux spells, the Thaumaturge's implements, the Gunslinger's misfires and deeds, the Inventor's innovations, the Psychic's minds, the Commander's tactics, the Guardian's cover, the Necromancer's thralls, the Animist's practices, the Exemplar's epithets, the Runesmith's rune feats and the Summoner's evolutions (4, 5.2). `python .agent/port-scripts/feature_scan.py` prints the first three columns, per class and ancestry. The last column is a count of lines with `TBA` in the `.ftl` or YAML.

| Option                  | Total | Works                                                                     | Lines with `TBA`                                                                                                              |
| ----------------------- | ----- | ------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------- |
| Heritages               | 149   | 115 have an effect                                                        | 91 in `heritages.ftl`: 34 heritages do nothing, the rest are missing a part                                                   |
| Ancestry feats          | 255   | 140, and 1 in part                                                        | 178 in `feats-ancestry.ftl`: every one of the 114 feats that do nothing says so, and what it would do                        |
| Class feats             | 585   | 375, and 2 in part (11 of them only give a familiar's body, see 3.8)      | 288 in `feats-class.ftl`                                                                                                      |
| Class features          | 181   | No placeholders                                                           | 37 in the class files                                                                                                         |
| Subclass options        |       | Every class has its options                                               | 284 in `class-choices.ftl`. Runes repeat 6 times, ikons and tactics 3 times, implements twice, so about 150 different options |
| General and skill feats | 131   | 32 in `general_feats.py`'s `WORKING` since 24 November 2026 (17 came with Trip, the jumps and the skill actions) | Marked `(TBA)` in the builder. See "General and skill feats"                                                                  |
| Spells                  | 63    | All 63 have an action                                                     | None in `spells.ftl`                                                                                                          |
| Focus spells            | 67    | The pipeline works                                                        | 13 in `focus.yml`, 5 in `hexes.yml`, 2 in `qi.yml`, 4 in `bloodlines.yml`, 1 in `revelations.yml`                                                                                               |
| Deities                 | 7     | Skill, favored weapon, font, three domains each                           | None                                                                                                                          |

Best per class: Barbarian 21 of 25 feats, Fighter 23 of 31, Cleric 18 of 23, Monk 20 of 29, Druid 17 of 25. Worst, by share: Alchemist 6 of 21, Investigator 7 of 20, Thaumaturge 5 of 14, Magus 9 of 24, Ranger 10 of 23. Sprite has no working ancestry feat.

#### How to work through it

- Build the feature, then fill every option listed under it. For each option: read it on Archives of Nethys, write its note in our own words, add its `grants`, take `TBA` out of the text, and add a test where it does more than a stat change.
- An option that cannot work in play keeps its flavour text and the word `TBA`.
- Run `feature_scan.py` after each feature and update the table above.
- `CFFeatureCoverageTest` stops placeholders coming back.
- One feature often serves several lists. It is written where it is first met, and later lists point back to it.

#### Notes that look out of date

These said something was not built that this roadmap said was built. All were checked on 17 November 2026. Tests: `CFDeityWeaponTest`, `CFReactionTest`, `CFTemporaryHpTest`, `CFInnovationTest`.

- [x] "There are no deities yet". Deadly Simplicity works: a deity's weapon grant has `favored: true`, kept on `CFCombatant.FavoredWeapons`, and a favored simple weapon rolls a die one step larger (Solhara's spear, Morvane's staff, Sivri's dagger). It does not stack with Humble Strikes. Emblazon Armament works: `CFEmblazonSystem` marks the weapon or shield in the active hand, for +1 status damage or +1 Hardness for a follower of that deity. The rules take 10 minutes to draw it: here it is 3 actions and then a 10 minute cooldown. Deity's Domain and Splinter Faith now say that domains are missing (see 4, Cleric).
- [x] Counter Thought: a reaction with `counterspellSlot: true` and `trait: Mental`. It spends the slot the spell would have cost, or the next one left above it. Not checked: that the slot is one the Psychic could cast a mental spell from.
- [x] Form Control and Untamed Form, built on 17 November 2026 (`CFBattleFormTest`). Untamed Form is a focus spell the Untamed order gives through the feat: a pest at rank 1 (10 minutes, no Strikes, AC 15 plus level, weakness 5 to physical), Animal Form's six shapes from rank 2, and Animal Form's rank 3 numbers at level 5 (`tiers` on `CFBattleFormSpell`, which Animal Form from a rank 3 slot uses too). The druid's own attack modifier gets +2 status when it is the better one. Every battle form now comes with a Dismiss Form action. Form Control is a spellshape (`formControl`), which up to level 5 always means an hour as a pest. Left out: the pest's senses and skill modifiers, and what 5.10 lists.
- [x] Searing Restoration: `CFActSearingRestoration`, an effect action with `unstable: true` on `CFEffectAction`. 1d10 and one more die every 2 levels (`diceEveryLevels` on `CFHealEffect`), and a DC 10 flat check against bleed (`CFRecoverPersistentEffect`). It does not tell living creatures from constructs and undead, and a construct innovation cannot use it for its Inventor.
- [x] Prototype Companion already worked: `CFPetMath` matched it by id. Feats now say which pet they give with `!type:CFGrantPet` (`kind`), and `CFPetMath.BuildGrants` reads that. A feat in a level 2, 4 or 5 slot only counts from that level. Advanced Construct Companion is still `TBA`.
- [x] Rage lasts 1 minute (`CFRagingComponent.EndsAt`, `CFActivitySystem.RageLasts`) and ends when the Barbarian drops. The player can still end it sooner, which stands in for the encounter ending. The legacy -1 AC is gone, as Player Core 2 dropped it.
- [x] The ten hybrid studies each say what their benefit is, and Sparkling Targe gives Shield Block. The rest is under 4, Magus.
- [x] Options that name a feat which already works and do not give it: Diehard (Hold-Scarred Orc, Nine Lives Catfolk, Scar of the Survivor, the Guardian's level 3 feature), Hefty Hauler (Laborer Android). Done on 15 November 2026 with `CFGrantFeat` (1.1). Nine Lives' recovery checks and Tough to Kill's once-a-day hold at dying 2 came with it.
- [x] "Familiars are not built yet". What exists: eight `cfPet` familiars picked on the Pet tab, and a body that spawns with the character and follows it, with the master's AC and saves and 5 Hit Points. The eleven feats that give one have `CFGrantPet` and say so. What does not exist is under 3.8.

#### 1. Heritages

34 of 149 do nothing, and 57 more are missing a part. What is left needs swimming (1.3), the `Light` layer (1.9), the lineage feats (1.15), skill actions (1.16) or a changing sprite (1.18). Everything else landed on 15 and 16 November 2026: `CFHeritageTest`, `CFGrantFeatTest`, `CFHeritageEffectsTest`.

- [x] **1.1 A grant that gives a feat** (`CFGrantFeat`), and a feat of the player's choice (`kind: Feat` in `choices`, with `featSlot` and `featLevel`). Built on 15 November 2026. Tests: `CFGrantFeatTest`. Still needed by about 20 ancestry feats (2.2) and the Bard's muses, which can use it now.
    - [x] Gives a feat that works today: Hold-Scarred Orc and Nine Lives Catfolk (Diehard), Laborer Android (Hefty Hauler).
    - [x] Gives a feat that is itself `TBA`: Battle-Ready Orc (Intimidating Glare), Runtboss Hobgoblin (Group Coercion), Shortshanks Hobgoblin (Ride), Deep Orc and Cliffscale Lizardfolk (Combat Climber), Woodstalker Lizardfolk (Terrain Stalker), Tunnel Rat (Quick Squeeze), Artisan Android (Specialty Crafting), Scavenger Strix (Forager). Each works as soon as its feat does. Empty Sky Kitsune waits: Kitsune Spell Familiarity is not imported.
    - [x] A slot for a feat of the player's choice: Versatile Human and General Training (a level 1 general feat), Natural Ambition (a level 1 class feat).
    - [ ] Skilled Human: the skill becomes expert at level 5. Needs a grant that waits for a level.
    - Ancient Elf needs multiclass dedications, which do not exist. Leave it `TBA`.
- [x] **1.2 Heat and cold one step less severe**: `CFGrantTemperatureTolerance` (`heat`, `cold` in steps, negative is worse) on `CFTemperatureTolerance`, read by `CFEnvironmentRules.Eased`. All 13 heritages have it. Sandstrider Lizardfolk and Desert Rat also feel cold one step worse.
- [ ] **1.3 Swimming and breathing water.** Decided: port swimming from another fork. Seaweed Leshy, Tunnelflood Kobold, Wetlander Lizardfolk, Wavediver Tengu, Riverside Tripkee, Shoreline Strix, Undine, River Azarketi, Mistbreath Azarketi, Tactile Azarketi, Lotus Leshy, Rainfall Orc.
- [x] **1.4 Climb Speeds and better climbing.** `CFGrantClimb` (`bonus`, `successIsCritical`, `climbSpeed`, which skips the check) on `CFCombatOptions`, read by `CFZLevelSystem.Climb`. Woodland Elf, Cavernstalker Kobold, Cliffscale Lizardfolk and Stickytoe Tripkee count a success as critical, which stands in for climbing faster. Mutated Fleshwarp +1, Rainfall Orc +2. Shortshanks Hobgoblin (not off-guard while climbing) stays `TBA`: climbing is one move here.
- [x] **1.5 Falling**: `halfDistance` on `CFGrantSafeFall`, read by `CFZLevelSystem.FallFeet`. Unbreakable Goblin. The remaster Sylph has no fall rule, only low-light vision, which it now has. Later Cat Fall, Leshy Glide, Dancing Leaf, Plummeting Roll.
- [x] **1.6 Harder to move**: `CFBonusStat.ManeuverDc` and `CFBonusStat.Maneuvers`, read by `CFConditionSystem.RollSkill` for every Athletics check with the attack trait. Rock Dwarf and Root Leshy +2 DC, Stickytoe Tripkee +2 DC, Mutated Fleshwarp +1 DC, Great Kholo +1 to the checks. The remaster Sylph has no such rule. Forced movement cut in half is still `TBA`.
- [x] **1.7 A bonus called up before a save**: `CFGrantReaction` on `SaveWouldFail` with `saveBonus` and `trait: Magical`. Ancient-Blooded Dwarf +1. Elfbane Hobgoblin has two, +2 against Arcane first and +1 against any magic.
- [x] **1.8 Finding creatures**: `CFGrantSeek` on `CFSeekSense` (`bonus`, `rangeFeet`, `hiddenFlatDc`, `concealedFlatDc`). `CFStealthSystem.TrySeek` adds the bonus inside the range, and `CFConditionSystem.PassFlatCheck` uses the easier DCs. Whisper Elf (+2, DC 3 and 9), Sensate Gnome, Sharp-Eared Catfolk, Longsnout Rat, Nyktera, Liminal Fetchling (60 feet), Warrenbred Hobgoblin (the DCs). Hearing is not modelled, so the range stands in for it. Still `TBA`: Point Out, Hunting Catfolk's Track, Tactile Azarketi (water), Deep Fetchling (darkness).
    - [x] **Scent trails for players, from Starlight** (built 16 November 2026, `CFScentTest`). What landed: `CFScent` on every character and monster leaves `CFScentMarker` entities for five minutes, merged while standing still; `CFSmeller`, given by the Scent sense or in YAML (the wolf), has a free Sniff action that shows them on visibility layer 64, each scent in its own colour, fading with age. Left out: tracking one scent, sniffing objects for traces, sneezing, cleaning. Not done: Hunting Catfolk's Track still says `TBA`, and `CFGrantSeek` keeps the range bonus. The plan was: `C:\project\starlight-ss14` has a scent system under `Content.*/_Starlight/Scent/` (about 1,800 lines, credit Starlight in each ported file): a creature with `ScentComponent` leaves a chain of short-lived `ScentMarker` entities, a `SmellerComponent` toggles a scent-vision overlay that draws them, one scent can be tracked for a while, and objects keep `ScentTrace`s that a sniff reveals. GOAP mobs already follow scent through the influence maps (`CFGOAPScentEmitter`), so this gives players with the Scent sense the same thing to see. Port it as `CF*` under `_CF/Scent/`: `CFGrantSense` with `Scent` gives the smeller, every creature emits, and the range is `ImpreciseFeet`. Then Hunting Catfolk's Track, Sensate Gnome and Longsnout Rat read the trail instead of `CFGrantSeek`'s range, and 6d's Survival and Cover Tracks have something to work on. Leave out the sneeze, the sniff window and smoke lockout unless they are wanted.
- [ ] **1.9 Concealment from smoke, fog, rain and darkness**, and heritages that see through it. Smokeworker Hobgoblin, Stormtossed Tengu, Murkeyed Azarketi. Waits for the `Light` layer (Step 5, 6c) for darkness.
- [x] **1.10 Hiding better**: `CFActShiftColors` (`Actions/heritages.yml`), +2 circumstance to Stealth for 10 minutes, for Chameleon Gnome and Unseen Lizardfolk. Wisp Fetchling's Shadow Blur is a daily action (1.13). Take Cover without an obstacle in forest (Woodland Elf, Woodstalker Lizardfolk) waits for terrain.
- [x] **1.11 Difficult terrain.** Built on 18 November 2026 (`CFTerrainTest`). `CFTerrainSystem` (`Content.Shared/_CF/Terrain/`) slows a creature whose centre is on a tile of difficult terrain to half its Speed, or a third on greater. A tile counts when the tile has `cfDifficultTerrain` (a marked field on `ContentTileDefinition`: deep snow, and deeper snow as greater), when something on it has `CFDifficultTerrain` with a `cause` (the high bush and the snowdrift, which had stock's contact slowdown, and the leaf wall as greater), or when the creature is inside an enemy's Hampering Stance. Ignoring a cause makes greater difficult terrain of it only difficult, as the rules say. Jumping and being thrown cross it freely. A Step cannot be taken in difficult terrain: walking out of reach there provokes, unless the creature has Feather Step.
    - Wildwood Halfling, Jungle Catfolk and Forest Passage (plants), Tunnel Rat (tight spaces), Jungle Strider (plants anywhere, where the rules say forests and jungles), Rock Runner (stone), all with `CFGrantIgnoreTerrain`.
    - Left out: nothing on the maps is tight or stony yet, so Tunnel Rat and Rock Runner have nothing to ignore. Tall grass tiles stay easy ground, because a map covered in them would be slow everywhere. Webs and the ice block keep stock's slowdown. GOAP paths do not avoid difficult terrain. The Balance halves of Jungle Strider and Rock Runner are `TBA`.
- [x] **1.12 Natural attacks with traits**: `deadly`, `versatile` and `traitsOnly` on `CFGrantUnarmedAttack`, carried on `CFCombatOptions.NaturalDeadly` and `NaturalVersatile` into the Strike's traits. Dogtooth Tengu (deadly d8 on the beak), Taloned Tengu (versatile piercing), Spined Azarketi (1d6 piercing finesse). A character still has one natural attack, so a smaller one is not added beside a bigger one. The sprites' spark (Draxie, Luminous Sprite, Melixie, Nyktera, Pixie) is a ranged natural attack and stays `TBA`. Also Crunch and Vicious Incisors (2.8).
- [x] **1.13 Abilities used once a day.** `CFDailyUses` on an action entity (`uses`), counted by `CFDailyUseSystem` and given back by a long rest; the HUD greys a spent one. Jinx (two actions, Will save, clumsy 1 or 2), Tail Toxin (`CFActivityKind.TailToxin`: the next piercing or slashing hit within 6 seconds adds persistent poison equal to the level), Shadow Blur (concealed 6 seconds), Grow Fruit (`CFLeshyFruit`, 1d8). Poisonhide Tripkee's Toxic Skin is a `Damaged` reaction with `meleeOnly` and 1d4 poison on the attacker; its growth with level and the save are `TBA`. Innate spells with daily uses (5.8) are not done.
- [x] **1.14 A choice of energy type**: `kind: DamageType` with `damageTypes` in `choices`, and `CFGrantChosenResistance` (`amount`, `halfLevel`) reads the pick through `CFCharacterFeatureSystem.Pick`. Elementheart Kobold, Suli. Later Dragon instinct, Energy Heart, the Elemental bloodline can use the same pick.
- [ ] **1.15 Lineage feats.** Changeling, Nephilim, Aiuvarin, Dromaar, Dhampir, Dragonblood, Duskwalker, Oread and Beastkin give low-light vision and nothing else, because their feats are not imported. Import them. Aiuvarin and Dromaar also need the rule that opens elf and orc feats to another ancestry. Dhampir's void healing can reuse the Undead eidolon's.
- [ ] **1.16 Narrow skill bonuses, and the skill actions they belong to.** Make an Impression, Coerce, Impersonate, Subsist, Track, Identify Magic and Squeeze are not actions. Decide which become actions and which stay `TBA`. Ant Kholo, Sweetbreath Kholo, Witch Kholo, Songbird Strix, Impersonator Android, Shadow Rat, Liminal Catfolk, Seer Elf, Runtboss Hobgoblin, Warmarch Hobgoblin, Scavenger Strix, Grig (jumps).
- [ ] **1.17 Afflictions**: Strong-Blooded Dwarf is done (`StrongBlooded` on `CFCombatOptions`: a success lowers a poison's stage by one more). Still to do: immunity to one disease (Sewer Rat), Created Fleshwarp, Irongut Goblin. `CFAfflictionSystem` has the stages.
- [ ] **1.18 Shedding light and changing shape.** Light: Bright Fetchling, Luminous Sprite, Ancient Scale Azarketi. An alternate form that changes the sprite: Celestial Envoy, Empty Sky and Earthly Wilds Kitsune. Fungus Leshy swaps the plant trait for fungus.
- [ ] **1.19 Small ones that need no new system.**
    - [x] Dog Kholo and Desert Rat: Speed 30 with both hands free (`CFGrantWhile` with `while: HandsFree`).
    - [ ] Hillock Halfling: a long rest already restores every Hit Point, so only the Treat Wounds snack is left.
    - [x] Polyglot Android and Nomadic Halfling: two extra languages through `choices`. One more per Multilingual is still `TBA`.
    - [x] Technological Fleshwarp: electricity resistance.
    - [x] Charhide Goblin: the flat check to end persistent fire is DC 10 (`EasierBurning`, `CFCombatOptions.PersistentFireDc`).
    - [ ] Frilled Lizardfolk and Dark Fields Kitsune: Demoralize has no language penalty here, so that part is moot. Frilled's bigger fright after a Stride and Dark Fields' reaction are `TBA`.
    - [x] Death Warden Dwarf: `CFEffectSystem.SourceTraits` now adds the acting creature's traits to an action's, so a save upgrade against Undead counts against an undead caster's spell.
    - [x] Dragonscaled Kobold: +1 circumstance to saves against Sleep and against Dragon (the breath comes from the dragon, so its traits count). Paralysis has no trait.
    - [x] Fungus Leshy swaps Plant for Fungus with `CFGrantTrait` (`add`, `remove`). Sylph has low-light vision, as the remaster gives it.
    - Jinxed Tengu: curse and misfortune traits. Doomed does not exist (3.13).
    - Fey-Touched Gnome swaps its cantrip at a long rest (3.15). Still open for it and Wellspring Gnome: the tradition of later gnome spells.
    - Gourd Leshy (storage), Snaptongue Tripkee (touch spells at reach), Draxie (telepathy), Melixie (speaking to insects), Shapewrought Fleshwarp, Pixie's size.

#### 2. Ancestry feats

114 of 255 do nothing, and every one says `TBA` with a note of what it would do.

- [x] **2.1 Write the missing notes.** Done on 16 November 2026: all 144 ancestry feats with no effect have a note in our words and `TBA`, from the Archives of Nethys text (its search index at `elasticsearch.aonprd.com/aon/_search?q=category:feat AND trait:dwarf` gives a whole ancestry's feats in one page). `CFAncestryFeatTest.EveryAncestryFeatWorksOrSaysTba` keeps it so. Sixteen more got an effect on the way: Climbing Claws and Prodigious Climber (climb Speed), Sure Feet and Athletic Might (Climb success is critical), Fire Savvy and Scar-Thick Skin (DC 10 flat checks), Defy Death (recovery 1 easier), Cringe (a `CriticallyHit` reaction), Unwavering Mien and Dragon's Presence (save upgrades), Ancestral Longevity and Adapted Cantrip (a choice), Benefactor's Resistance (a chosen energy), Kholo Weapon Familiarity, Strix Defender, Friend of the Sea.
- [x] **2.2 Feats that give another feat** (1.1). Done on 16 November 2026 with `CFGrantFeat`: Alchemical Scholar, Anchoring Roots, Uncanny Agility, Animal Accomplice, Clever Improviser, Cultural Adaptability, Runtsage, Gnome Obsession, Pack Stalker, Rough Rider, Seven Changes Performance, Shrouded Mien, Snare Setter, Stonemason's Eye, Story Crooner, Well-Met Traveler, Gecko's Grip (also a climb Speed). Each works as soon as the general feat it gives does. Not done: Friend of the Sea and Harmlessly Cute (Pet and Shameless Request are not imported), Tangle of Limbs (needs the dokkaebi heritage). General Training and Natural Ambition are done (1.1).
- [x] **2.3 Critical specialization by weapon group.** Built on 17 November 2026 (`CFCriticalSpecializationTest`). `CFCriticalSpecializationSystem` has one effect per group and runs after a critical hit's damage. A character has it through `!type:CFGrantCriticalSpecialization`, which says which weapons and when, or through `criticalSpecializationLevel: 5` on a weapon familiarity. It finishes that part of all 12 weapon familiarity feats, the level 5 weapon features of Fighter, Ranger, Rogue, Barbarian, Commander, Gunslinger, Inventor, Monk and Swashbuckler, the Ruffian racket and Student of the Staff.
    - Our changes from the rules: "until your next turn" is 6 seconds. Stunned 1 (firearm, sling) takes one action from the target. A polearm pushes away, where the attacker should choose the direction. An arrow pins for 6 seconds beside a wall, with no check to pull it free. An axe rolls its dice again for the second creature.
    - Not built: the bomb's larger splash, because there are no bombs. Monsters have none.
    - [ ] Access to uncommon weapons is the other half of those feats: decide whether rarity limits what a character can buy.
- [ ] **2.4 Reactions.** Every one has its note (2.1). Done before: Cringe (`CriticallyHit`), Squawk (2.5), Defy Death (not a reaction after all).
    - [x] Done on 17 November 2026 (`CFReactionTest`): Ally's Shelter (`allyModifierFeet` on a `SaveWouldFail` reaction), Hunter's Defense (`acFromSkill: Nature` and `attackerTraits`), Noble Bloom (the `AllyWouldDrop` trigger), Shed Tail (the `Grabbed` trigger: the grab does not take hold), Strix Vengeance (`allyTrait` and `markDamageDie` on a `CriticallyHit` reaction), Vomit Stomach (the `Sickened` trigger with `sickenedLess`). A reaction can now set `cooldownSeconds`, for once an hour or once per 10 minutes, and `leavesOffGuard`.
    - Left out of those: Shed Tail's Stride and the lost tail attack, Strix Vengeance's extra dice with a striking weapon, Vomit Stomach's new save against a poison that was eaten. Ally's Shelter is used after the roll, as every reaction here is.
    - [ ] Each of the rest needs something that is not built: Bounce Boost (an ally's High Jump or Long Jump, and those are not actions), Eat Fortune (fortune and misfortune effects as things to undo, 3.5), Goblin Scuttle and Step Lively (a Step as a response, 3.4), Rekindled Light (the Star Orb), Shadow Blending (darkness).
- [x] **2.5 Rerolls and fortune**: the `SkillCheckWouldFail` trigger, answered by `CFReactionSystem.AnswerSkillCheck` from every skill check against a creature or a DC, Demoralize and Feint. A reaction can set `skills`, `needsTrained`, `resultOfProficiency` (Elven Persistence: 12 plus proficiency) or `criticalFailureIsFailure` (Squawk), and a `SaveWouldFail` reaction with `andSkillChecks` covers both (Halfling Luck). `CFGrantWidenReaction` changes a reaction by name, so Lucky Break widens Cat's Luck without a second daily use. Done on 16 November 2026, `CFSkillLuckTest`. Ask the Bones is a Recall Knowledge bonus, not a reroll, and stays `TBA`. The Barbarian's Spiritual Guides can use the trigger (4).
- [ ] **2.6 Actions.** Most fit `CFEffectAction` or `CFStrikeAction` now their notes are written. `Actions/ancestry.yml`, tests `CFAncestryActionTest`.
    - [x] Done on 16 November 2026: Kobold Breath (six breaths, one per element the player picks, through `CFGrantChosenAction`; the 15-foot cone only), Goblin Song and Loud Singer (`skill: Performance` on `CFCheck`, so the user rolls against the target's Will DC), Catfolk Dance (Acrobatics against Reflex DC), Terrifying Croak and Grovel (`CFActivityKind.Demoralize` and `Feint` at the action's range), Kneecap (a Strike that slows; it still deals damage), Rabid Sprint (`needsBothHandsFree` on `CFEffectAction`, +10 feet for 6 seconds), Envenom Fangs (venom on the next unarmed hit, as Tail Toxin).
    - [x] Done on 17 November 2026 (`CFAncestryFeatActionTest`): Absorb Strength (`needsDeadEnemy` on `CFEffectAction`, `fromTargetLevel` on `CFTemporaryHpEffect`), Frog Geyser (a breath with no recharge, pushing by degree), Leech-Clip (`groups` on `CFStrikeAction`), Left-Hand Blood and Spark Fist (`CFActivityKind`), Energized Font (`CFRegainFocusEffect`), Kobold Momentum (`CFGrantBreathMomentum`, the dragon's Draconic Momentum). Left out: Absorb Strength's one minute since death, Frog Geyser's mouthful of water and spell DC, Kobold Momentum's reroll of 1s.
    - [x] The flail and war flail (`CFFlail`, `CFWarFlail`), added on 17 November 2026 so Leech-Clip and the Kholo's weapon familiarity have something to work on. Both are drawn with Crystall Edge's mace sprite until there is flail art, and neither has a formula or recipe yet. The khopesh and mambele are still missing.
    - [ ] Still to do: Shame the Sin (demons), Ratfolk Roll and Boulder Roll (movement), Scamper, One-Toed Hop, Magpie Snatch (3.3), Extinguish Light, Grasping Reach, Long-Nosed Form, Project Persona, Swamp Stealth, Razzle-Dazzle, Quick Stow.
- [ ] **2.7 Flying and gliding.** Decided on 15 November 2026: flying is over open sky, space tiles, chasms and holes. Open sky must first be something to fall into.
    - [x] **Falling into the void.** Built on 3 December 2026 (`CFVoidTest`), not played yet. A map with `CFVoid` (every sky map through `CFSkyWorld`, the Sky Station and both Dragon Dungeon levels) drops into the void: a body with `CFZPhysics` over a spot where no grid has floor, and with no level below, is over the void (`CFVoidSystem.OverVoid`). An item is lost at once. A creature slips: it stops, walks as on the ground so it can step back (a sky map has no gravity, so it would otherwise drift), and after 2 seconds spends its reaction on Grab an Edge, Reflex DC 10, onto the nearest floor within 10 feet on any grid. A failure, no reaction, being unable to act or no floor in reach and it falls: stock's chasm animation, then the body is deleted with everything it carried, which gives the job slot back. Something thrown, shot, leaping, flying or on a jetpack waits until it comes down. A planet with a biome never drops anything. The check runs when a body comes over a new tile (`CFZTileEnteredEvent`, raised by vertical physics) or the floor under it is taken up, not every tick.
    - Left out: `CFZLevelChasm` was deleted on 12 December 2026; the void does its job. A slipping creature is not drawn as slipping. Nothing marks the edge for NPCs: GOAP does not know open sky is dangerous (see the GOAP item below).
    - Fixed with it: CP14's cliffs (`CFCliff` and its corners) mapped over the empty tiles at an island's edge could not be anchored there, so they were loose dynamic bodies that anything walking into pushed off into the void. `CFHoldsPlace` keeps them static. The Dragon Dungeon has 64 of them, SkyTest 75.
    - [ ] **A `Flying` trait** (`cfTrait`), and a fly Speed on `CFCombatant`. A creature with it never slips, over the void, a chasm or a hole, and nothing below it triggers. Monsters set it in YAML. A character gets it from a grant (`CFGrantMovement` was dropped on 6 November; bring it back for this).
    - [ ] **A hover for flyers.** A creature over an opening rolls a Reflex save at once and falls on a failure (`CFLedgeGraceSystem`, 16 December 2026; it hung 1 second before that), and one with the `Flying` trait never falls. A creature with a fly Speed or flying movement is to hang a while over an opening before it has to roll.
    - [ ] **Flying over only what is empty.** A tile with a wall, a window or a hard structure still blocks a flyer, as it blocks a walker. Floor is fine.
    - [ ] **GOAP.** A flyer's steering and paths may cross open sky. Walkers treat it as lava and chasms are treated now: dangerous and not hard. A flyer that loses the trait mid-air (killed, a spell ends) slips like anyone else.
    - [ ] **Then the options.** Fledgling Flight and Soaring Flight (fly Speed for a while, an action), Leshy Glide and Tripkee Glide (gliding: falls slowly and drifts, so a jump off an island is not death). Air elementals, dragons and other monsters with a printed fly Speed. The Juvenile Horned Dragon's flying, listed under Step 3.
    - Left from chasm edges: a successful grab moves straight onto the ledge, not a leap with an arc. NPCs do not steer themselves out during the slip; they rely on the save. Grab an Edge does not check for bound hands.
- [ ] **2.8 Parts missing from feats that mostly work.**
    - Traits on a natural attack (1.12): Crunch (grapple), Vicious Incisors (backstabber).
    - Dazzled and deafened (3.13): Blast Resistance.
    - Underwater (1.3): Aquatic Elf Warrior, Mariner's Fire, Marsh Runner.
    - A bonus to a DC against one skill: Stone Face.
    - Make an Impression (1.16): Draconic Sycophant, Fey Fellowship.
    - Other Speed penalties: Unburdened Iron. A free check near an illusion: Illusion Sense. Going without food: Parthenogenic Hatchling. Dragon's Presence. Explosive Savant. Climb Speed (1.4): Gecko's Grip.
    - A choice in `choices`: Ancestral Longevity (a skill), Touch of the Sea (the cantrip), Adapted Cantrip and Adaptive Adept.
- [ ] **2.9 Snares.** Snare Setter and Snare Genius can use `CFTrapLayerSystem`, which the kobold trapper already builds traps with.
- [ ] **2.10 Feats that need a heritage the game does not have.** Briny Beverage (kijimuna gnome), Crocodile's Twin and Spirit Coffin (bakuwa or makari lizardfolk), Glorious Gamtu, Phantom Visage, Phantom Resemblance and Tangle of Limbs (dokkaebi goblin), Soaring Flight (skyborn tengu), Tripkee Glide (windweb tripkee), Leshy Glide (leaf leshy). Import those heritages or remove the feats.
- [ ] **2.11 Pets.** Animal Accomplice and Friend of the Sea give a Pet, which is a familiar (3.8).
- [ ] **2.12 Mothfolk**, a homebrew ancestry for our players, built on 7 December 2026 (`CFMothfolkTest`), not played yet. On stock's moth body, eating cotton only. What landed: Flutter-Glide (no fall hurts, and Grab an Edge reaches 5 feet further), Phototaxis (-1 circumstance to saves against light and visual), the five heritages and seven feats through level 5. See `character-builder.md`.
    - Our changes from the homebrew text: Sylvan is Fey, the remaster's name. Dancing Lights is Light, since the game has no Dancing Lights. Dazzling Scale Cloud uses the class DC. Swift Flutter is a 10-foot leap over gaps and difficult terrain, where the text Strides half Speed. Silkweaver spins a rope or two rolls of cloth once a day, not 50 feet of silk. Blinded from the scale cloud lasts 6 seconds.
    - [ ] Still `TBA`: Light-Sipper (no rest in bright light), Antennae Sense showing what it found on screen (it only makes an undetected creature hidden), Chitinous Nibbler eating cloth rolls, paper and wood shavings (none is food), and the +2 against ingested poisons, which nothing in the game is yet.
    - [ ] Levels 9 to 17 wait for the level cap: True Flight, Iridescent Camouflage, Dust of Slumber, Cyclone Wing-Beat, Perpetual Flight, Avatar of the Lantern. True Flight and Perpetual Flight need flying (2.7).
- [ ] Human, Kitsune and Sprite have no working ancestry feat at all. Android, Azarketi and Fleshwarp have no feats, because theirs are pre-remaster.

#### 3. Class feats: features several classes share

Worked through in one run on 17 November 2026. Done or partly done: 3.1 to 3.7, 3.11 to 3.13, 3.16, 3.17, 3.21. 3.10 summoning and the familiars' bodies (3.8) followed the same day. 3.15 daily choices came after them. Not started, because each is a system of its own that has to be seen in play: 3.9 mounts, 3.18 scrolls and wands, 3.19 stealing, 3.20 disguises, 3.22 water (waits for swimming, 1.3), 3.23 (each needs a decision).

354 of 585 do nothing. These are the shapes that come up in more than one class. Feats only one class has are under that class in 4.

- [ ] **3.1 A Strike that adds a maneuver.** `CFStrikeAction` can now ask for `press` (an attack earlier this turn), `twoHandedWeapon` and `needsFreeHand`, and has `onFailure` beside `onHit` and `onCritical`. Effects: `CFForcedMovementEffect` for a Shove, `CFGrabEffect` for a grab that lets go, `CFTripEffect` for a Trip.
    - [x] Done on 17 November 2026 (`CFStrikeActionTest`): Brutish Shove, Combat Grab, Slam Down, Unsteadying Strike, Aggressive Block (Fighter and Guardian, the `AggressiveBlock` option: it always shoves, where the enemy should choose between that and off-guard). Size is not checked.
    - [ ] Still to do: Sleek Reposition (needs a way to choose where the target goes), Powerful Shove (sizes, and knowing what stopped a shove), Flurry of Maneuvers, Topple the Titans (Trip is not an action), Dastardly Dash, Flying Tackle and Leading Dance (movement, 3.3), Mug (Steal, 3.19), Lunge with a maneuver, Wolf Stance's trip.
- [ ] **3.2 One action that Strikes several targets, or twice.** `CFStrikeAction` has `second` (`BesideTarget`, `BehindTarget`, `OtherInReach`, `OtherInRange`), `needsSecond` and `secondIsFree`. The second Strike is made at the same multiple attack penalty, with its own attack and damage roll, where the rules roll once for both.
    - [x] Done on 17 November 2026 (`CFStrikeActionTest`): Swipe (Barbarian, Fighter), Quick Reversal (any two enemies in reach, not only flankers), Double Shot, Hunted Shot (the second arrow is nocked from the quiver), Impaling Finisher.
    - [ ] Still to do: Paired Shots (no one-handed ranged weapon exists), Rebounding Toss (a thrown weapon is a real object in flight), Split Shot (a spell attack at two targets), Devastating Spellstrike. Combining the damage of two Strikes before resistance: Twin Takedown, Hunted Shot, Double Slice (Step 4), and two ikon transcendences.
- [ ] **3.3 Movement inside an action.** The user really moves: `closesFeet` on `CFStrikeAction` rushes it toward the target before the Strike and `stepsBackFeet` hops it away (both throw the user, as Leap does). `!type:CFFreeStepEffect` opens a few seconds in which leaving reach costs nothing and sets off nothing, and `!type:CFLeapEffect` is a jump.
    - [x] Done on 17 November 2026: Defensive Advance (Champion, Guardian), Barreling Charge (Barbarian, Fighter: no Athletics check, because creatures do not block each other), Flying Kick, Parting Shot, Retreating Finisher, Ghostly Stride, Explosive Leap, Guarded Movement (`GuardedMovement`), Dancing Leaf (`DancingLeaf`, the Leap only), Hit the Dirt's prone landing.
    - [ ] Still to do: Bashing Charge and Underhanded Assault (they need a path to follow), Black Powder Boost (no High Jump or Long Jump), Tiger Stance's Step. Sudden Charge still Strikes from 3 tiles away without moving: move it to `closesFeet`.
- [ ] **3.4 A reaction that moves the creature.** A reaction with `follows: true` rushes its owner to whoever set it off, up to its Speed, without setting off reactions itself. `whileRaging` limits one to a Rage.
    - [x] Done on 17 November 2026: No Escape, Reactive Pursuit (both on `EnemyLeftReach`), Rapid Response (the new `AllyDropped` trigger). Tests: `CFStrikeActionTest.RapidResponseRunsToAFallenAlly`.
    - [ ] Still to do: Defensive Swap (two creatures trading places and the attack changing target), Exploit Blunder (a plain miss as a trigger, and only the Stratagem's target), Clever Gambit (needs to know a creature was identified), Nimble Reprisal, Unimpeded Step, Divert Streamflow, Distant Waterbird's Poise, Intercept Attack's Step, and from 2.4 Goblin Scuttle and Step Lively.
- [ ] **3.5 New reaction triggers.**
    - [x] Done: Spiritual Guides (it already worked, on `SkillCheckWouldFail`), Emergency Targe (it gives Reactive Shield, so Strikes only), Emotional Push (the `EmotionalPush` option, read where a save against a spell is rolled: it does not use the reaction), Rapid Response (3.4).
    - [ ] Forced movement: Blade Brake. A misfortune effect: Turn Away Misfortune, Eat Fortune. A creature dying nearby: Inevitable Return, Portents of the Haruspex. The damage's type: Void Siphon. A critical hit on a reaction Strike stopping the enemy: Disrupt Prey, Stand Still.
    - [ ] Each needs its note first: Body Shield, Fake Out, Not So Fast, Rune Ward, Reactive Dismissal, No! No! I Created You!, Divine Aegis.
- [ ] **3.6 Drawing as part of an action.**
    - [x] Quick Draw (Gunslinger, Ranger, Rogue), done on 17 November 2026: `drawsWeapon` on `CFStrikeAction` takes a weapon off the belt, back or neck into a free hand and Strikes with it, melee or ranged.
    - [ ] Still to do: Brandishing Draw, Lightning Swap (Exemplar, Fighter), Quick Bomber, Call Implement, Call Wizardly Tools, Spirit Sheath, Instant Backup.
- [ ] **3.7 Parries and guards.** `CFEffectAction` can ask for `needsTwoHanded` (`Melee` or `Ranged`) and `needsWeaponAndFreeHand`.
    - [x] Done on 17 November 2026: Dueling Parry, Raise Haft, Defensive Armaments (each an action that gives AC for 6 seconds), Elegant Buckler (`ElegantBuckler`: a shield that gives +1 gives +2), Shield Warfare (`ShieldWarfare`), Shield Your Eyes (`CFGrantWhile` with the new `ShieldRaised`).
    - [ ] Still to do: Raise a Tome, Covering Stance, Shielded Attrition, Haft-Striker Stance (Fighter, Ranger, Rogue), Phalanx Formation, Area Armor (an aura). The +2 with a weapon that has the parry trait is missing from Twin Parry, Extravagant Parry and Raise Haft. Elegant Buckler's panache, and Shield Your Eyes turning a critical failure into a failure.
- [ ] **3.8 Familiars.** Bodies built on 17 November 2026 (`CFFamiliarTest`).
    - [x] Each of the eight `cfPet` familiars has its own body in `Companions/familiars.yml`, on a stock animal: bat, cat, fox and snake as themselves, the raven and owl as a parrot, the rat as a mouse and the toad as a frog, until there is art for them. A familiar is `peaceful` on `CFCompanion`: the sight sensor gives it no enemy and an order to attack is ignored, so it follows, comes when called and fetches, and never fights.
    - [x] A pet from a feat another option hands out counts (`CFPetMath.BuildGrants` reads `CFSkills.ExtraFeats`), so the Leaf order's Leshy Familiar and the Animal order's Animal Companion work: both orders now give their feat. A pet gained from a level taken in play appears at once (`CFCharacterSpawnSystem.EnsureCompanion`, from `CFExperienceSystem.LevelUp`).
    - [ ] Familiar and master abilities picked each day (3.15): two, and more from Enhanced Familiar (7 classes) and its Glyph and Undead versions.
    - [ ] What each kind adds: Alchemical, Glyph, Undead, Spirit and Leshy Familiar, Familiar's Language, Scatter Swarm, Leshy Familiar Secrets, the Witch's patron familiar and its gift, the Shaman practice, and Pet (2.11). Every familiar feat gives the same choice of eight bodies.
    - [ ] A familiar that drops stays down: it does not come back the next day. The Pet tab has no tab for a construct, so it is always the first one.
- [ ] **3.9 Animal companions through feats, and mounts.** Animal Companion (Ranger says `TBA`; check the Druid's), Mature Animal Companion, Companion's Cry, Commander's Companion, the Animal order. Mounts and the Ride feat: Faithful Steed, Acclimated Mount, Galloping Launch, Steed Form, Rough Rider. Pets have a neck and a back slot since 10 December 2026; barding still needs a slot and an AC path (Step 4).
- [ ] **3.10 Summoning.** Built on 17 November 2026 (`CFSummonTest`). `!type:CFSummonEffect` calls a creature for a while: it raises `CFSummonRequestEvent`, and the server's `CFSummonedSystem` spawns it, binds it to the caster as a companion and sends it back when `CFSummoned.Until` passes. A summoned creature is its real monster, listed first as a parent, with `CFSummonedCreature` second (`Entities/Mobs/summons.yml`).
    - [x] Summon Animal (`Spells/1/CFSummonAnimal.yml`, arcane and primal): a giant rat at rank 1, a wolf at rank 2, a boar at rank 3, for a minute. It fights the caster's enemies by itself and goes first for what the caster points at.
    - [x] Call of the Wild and Rites of Convocation: `!type:CFGrantSwapSpell`, kept in `CFSpellbook.SwapSpells`. Summon Animal is cast in place of any prepared spell, at that spell's rank, and spends it (the last one prepared at that rank). The rules take 10 minutes for the swap. Thoughtform Summoning: the summoned creature resists physical damage and is weak to force and mental.
    - Our changes from the rules: the creature stays its minute and acts on its own with no input, as every sustained spell here does, and only Dispel Magic sends it back sooner (`CFCounteractSystem.TryDispel` on the creature, against the spell's rank and DC). A caster can have several out, one per cast. The caster does not choose the animal: the rank does.
    - [ ] Still to do: the other summon spells (Plant or Fungus, Elemental, Construct, Fey, Undead and the rest), a choice of creature at each rank, Elemental Summons, Primal Evolution (a slot tied to one spell). A summoned creature still has its monster's ghost role, so a ghost can take it.
- [ ] **3.11 Recall Knowledge inside another action, and what it tells.** `CFManeuverSystem.TryRecall` takes `free: true`, and `!type:CFRecallEffect` runs one from an effect list.
    - [x] Done on 17 November 2026: Combat Assessment (Commander, Fighter), Monster Hunter (with Hunt Prey), Known Weaknesses (with Devise a Stratagem), the Mastermind racket (an identified creature is off-guard to the Rogue for 6 seconds, a minute on a critical success), the Outwit edge's +2 to Recall Knowledge.
    - [ ] Still to do: the bonuses those feats give on a critical success, Combat Reading, Monster Warden, Observational Analysis, Strategic Assessment, Whispers of Weakness, Predictable, Breached Defenses, Esoteric Warden. Recall Knowledge still tells only level, weakest save and AC, so feats that reveal weaknesses or resistances have nothing to show. Lore skills that do not exist: Warfare, Undead, Esoteric (Diverse Lore), Bardic, Underworld.
- [ ] **3.12 The start of a fight.** Decided and built on 17 November 2026: a fight begins for a creature with the first attack it makes or takes after 30 seconds without either. `CFFightSystem` raises `CFFightStartedEvent` on it, which says who the opponent is, whether this creature is the attacker, and whether the opponent had been quiet too. Only Strikes are reported so far, not spells. Tests: `CFConditionValuesTest.AFightBeginsWithTheFirstAttack`.
    - [x] Quick-Tempered (the Barbarian rages for free), Surprise Attack (a creature that has not been fighting is off-guard to the Rogue who starts the fight).
    - [ ] Still to do, each on that event: After You, Swaggering Initiative, Even the Odds, Favored Prey, Oracular Warning, Rapid Assessment, Scout's Warning (Ranger, Rogue), Recognize Ambush, Desperate Prayer, Moment of Clarity, the Gunslinger's initial deeds. Anything that only changes the initiative roll has nothing to change.
- [ ] **3.13 Missing conditions.** Built on 17 November 2026 (`CFConditionValuesTest`): enfeebled, drained, doomed, dazzled, fatigued, deafened and fascinated are in `CFConditionComponent.Values`, read with `CFConditionSystem.Value` and shown on the HUD. Stunned is not kept: `ApplyCondition` with `Stunned` takes that many actions at once.
    - What each does here: enfeebled lowers melee attack and damage and Strength checks. Drained lowers Fortitude, without the lost Hit Points. Doomed lowers the dying value that kills. Dazzled is a DC 5 flat check to target anything. Fatigued is -1 AC and saves, lasts 1 real minute with no rest needed (the user's choice on 17 November 2026: the rules say until a 10 minute rest), and stops a Rage. Deafened is -2 Perception. Fascinated is -2 Perception and skill checks. Status penalties from these do not stack with clumsy, stupefied or each other on the same roll.
    - [x] Options that use them: Second Wind and Furious Finish (fatigued), Stunning Blows, Tiger Stance's bleed on a critical hit (`criticalBleedDie` on a stance attack), Scalpel's Point.
    - [ ] Still to do: the Psychic's stunning cantrips, the Pluuna rune and Blast Resistance and the Mournful epithet (dazzled), the Spirit fascination (drained), Jinxed Tengu (doomed), Fascinating Performance (Perform is not an action), Bloodletting Claws (an eidolon's critical hit), Clotting Elixirs. Deafened does not make a creature immune to auditory effects, and fascinated does not end when the creature is attacked.
- [ ] **3.14 Difficult terrain** (1.11).
    - [x] Done on 18 November 2026 (`CFTerrainTest`): Favored Terrain (a `Terrain` pick in `choices`, read by `CFGrantFavoredTerrain`; each terrain ignores the causes found there, anywhere, because the game has no map of terrains), Hampering Stance (`CFActHamperingStance`, and an aura effect with `needs: Stance` and `difficultTerrain: true`), Dragon Stance (`freeTerrainFeet` on `CFStance`: the first 5 feet of each stretch are free, as long as it takes to cross one tile), Forest Passage, Snowdrift Spell (a spellshape: the first creature an air, water or cold spell affects gets snow on its tile and the eight around it, `CFFillSnowdrift`, for 6 seconds), Light Paws (2 actions: 6 seconds ignoring all difficult terrain, and a free Step in the first 3), Feather Step.
    - [ ] Still to do: Not So Fast (a reaction Strike whose degree slows the target, which `CFReactionSystem` cannot read yet), Unimpeded Step (Liberating Step's Step), the Lyskel rune, the Flesh fascination's fallen thralls, clearing Snowdrift's snow by hand and fire melting it.
- [ ] **3.15 Choices made each day.** Built on 17 November 2026 (`CFDailyChoiceTest`). A `choices` entry with `daily: true` can be changed each day. The character window has a Daily tab, shown only to a character with such a pick: each row is what it is today and what it becomes after the next long rest. The plan is `CFExperienceComponent.DailyPlan`, checked by `CFOptionChoices.IsValidDailyPlan`, and `CFDailyChoiceSystem.Apply` swaps it in from `CFLongRestSystem`: the old skill, cantrip or signature spell is taken back and the new one given.
    - [x] Flexible Studies (a skill), Arcane Evolution (a skill, fixed, and a signature spell each day), Fey-Touched Gnome (the primal cantrip).
    - Left out: Flexible Studies' second skill at expert, Arcane Evolution's other choice of a spell added to the repertoire, and Fey-Touched Gnome's 10 minute swap once a day.
    - [ ] Still to do, each needs its own effect first: Oath of the Defender, Oath of the Slayer, Favored Prey, Favored Terrain (3.14), Gadget Specialist, Munitions Crafter, Talisman Esoterica (3.18), familiar abilities (3.8), the Animist's primary apparition. A daily pick can only take back a skill, a cantrip or a signature spell: a new kind needs a line in `CFDailyChoiceSystem.TakeBack`.
- [x] **3.16 Extra damage on a Strike after casting a spell.** Done on 17 November 2026 with `!type:CFGrantBespell` (`die`, `damageType`, `cantrips`): Bespell Strikes (Oracle, Sorcerer, Wizard), Psi Strikes, Apparition's Enhancement. It is automatic, and the next Strike that hits within 6 seconds gets the die, where the rules say every Strike until the end of the turn. Not done: taking the spell's own damage type, the tradition trait on the Strike, and Psi Strikes lasting while the psyche is unleashed.
- [ ] **3.17 Spellshapes left.**
    - [x] Done on 17 November 2026: Energy Ablation (`energyAblation`: resistance to the spell's own energy, where the caster should choose), Spiritual Expansion Spell (it widens), Grasping Spirits Spell (30 feet more range, without the pull). Cryptic Spell already worked.
    - [ ] Vampiric Spell needs a spellshape that reads the spell's damage. Nonlethal Spell, Snowdrift Spell (3.14), Incriminating Spell, Elemental Defense (a resistance to a trait). Knowledge of Shapes makes Reach or Widen free.
- [ ] **3.18 Scrolls, talismans, staves and wands** as items. Scroll Thaumaturgy, Striker's Scroll, Talisman Esoterica, the Wand implement, CP14's magic staves (Step 4), the Noble Branch ikon's staves.
- [ ] **3.19 Stealing and sabotage**: a Steal action, and damaging what a creature holds. Mug, Plant Evidence, Sabotage, Tamper, the Deft epithet.
- [ ] **3.20 Disguises and performing in a fight.** Scoundrel's Surprise, Wolf in Sheep's Clothing, Quick Disguise. Perform as an action: Fascinating Performance, Focused Fascination, Enjoy the Show, the Battledancer style.
- [ ] **3.21 Trap finding.**
    - [x] Trap Finder (Investigator, Rogue), done on 17 November 2026: +1 circumstance to Perception to notice traps, to AC against them and to saves. `CFHazardSystem.TryNotice` now counts bonuses tied to the Trap trait, which it skipped before. Every creature already gets a check on coming near a trap, so "finding without searching" has nothing to add.
    - [ ] The +2 at master, and traps that need master to disable. Seek the Hidden Glyphs. Haunt Ingenuity needs haunts.
- [ ] **3.22 Water** (1.3). Convergent Tides, Flood Stance, Student of Water, Swan Dive, Diving Armor, Amphibious Form, Raging Athlete, Flamboyant Athlete.
- [ ] **3.23 Needs a game master, or exploration and downtime.** Decide for each: a DM tool through `CFSceneSystem`, the world clock, or flavour text with `TBA`. Glean Lore, That's Odd, the five investigation feats (Detective's Readiness, Eliminate Red Herrings, Solid Lead, Underworld Investigator, Ongoing Investigation) and Pursue a Lead, Sacral Lord (Champion, Oracle), Ritual Researcher, Undead Creator, Lie Detector, Animal Empathy (Druid, Ranger), Plant Empathy, Zoophonic Communication.

#### 4. Class features and subclasses

What each class still lacks: class features, subclass options, and the feats only that class has. Shared features are named by their number in 3.

- [ ] **Fighter.** Feats: 3.1, 3.2, 3.3, 3.6, 3.7.
    - [x] Done on 18 November 2026 (`CFFeintTest`): a weapon group's rank is one step lower for advanced weapons, so Fighter Weapon Mastery makes them expert (`CFWeaponSystem.Rank`). Overextending Feint was listed here, but it is a Rogue feat (below).
- [ ] **Rogue.** Poison Weapon (see Alchemist), Head Stomp's kin, 3.19, 3.20.
    - [x] Done on 18 November 2026 (`CFFeintTest`). Feint was the legacy one, with the Scoundrel's results for everyone, and is now the remaster's: a success leaves the target off-guard to the user's next melee attack within 6 seconds, a critical success to all the user's melee attacks for 6 seconds, and only melee attacks count (`CFConditionComponent.FeintedUntil`, used up in `CFConditionSystem.NoteAttackRoll`). The Scoundrel racket (`ScoundrelFeint`): 6 seconds on a success, every creature's melee attacks on a critical success, and a free Step with an agile or finesse weapon. Distracting Feint (-2 circumstance to Perception and Reflex while feinted), Overextending Feint (its own action, `CFActOverextendingFeint`, where the rules let any Feint use it: -2 circumstance to the target's next attack roll against the Rogue, or all of them for 6 seconds on a critical success, which does not stack with prone), Twin Distraction (both Twin Feint Strikes hit: Will against class DC or stupefied 1 for 6 seconds).
    - [x] A creature is now off-guard to an attacker hidden from it, a core rule that was missing, so Sneak Attack works from hiding. Deny Advantage stops it for attackers of the Rogue's level or lower, as it already did for flankers. Not tested on its own: `CFStealthSystem` has no simple way to make a creature hidden in a test.
    - Surprise Attack and Mastermind were already done (3.11, 3.12).
- [ ] **Ranger.** Being hard to track. Warden spells: Initiate Warden, Advanced Warden, Natural Conduit. Hunter's Aim ignoring lesser cover, Crossbow Ace, Running Reload, Cover-style feats, 3.9, 3.11.
    - [x] Done on 18 November 2026 (`CFFeintTest`): Outwit's +2 circumstance to Deception, Intimidation and Stealth against the prey (`CFConditionSystem.OutwitBonus`: Feint, Demoralize, and each Stealth roll against the prey as an observer, not stacking with cover). Hunter's Aim ignores the prey's concealment (`ignoresConcealed` on `CFStrikeAction`). There is no cover system, so lesser cover has nothing to ignore.
- [ ] **Cleric.** Domain Acumen (an Oracle's mystery has no domains). Advanced domain spells wait for level 8. Versatile Font, Warpriest's Armor later ranks. Heal and Harm shaping still to do: Channel Smite and Restorative Strike (a Strike that spends a spell), Divine Castigation (the Cleric's holy or unholy side is not recorded), Sacred Ground, Overwhelming Harm, Invert Harm. Divine Disharmony. Replace the placeholder pantheon when the setting is written.
    - [x] Done on 18 November 2026 (`CFHealHarmTest`): Communal Healing (the caster first, else the nearest hurt ally within 30 feet), Panic the Dead (frightened 1; fleeing is `TBA`), Sap Life (once per cast), Directed Channel (a fourth wheel choice, `requires: DirectedChannel` on the mode, aimed at the creature clicked), Divine Infusion (a spellshape; the extra dice are `Infusion*` on `CFCombatOptions`, added to melee hits). Versatile Font adds nothing here, because a deity that allows both fonts already gives both: picking one font at level 1 is `TBA`.
    - [x] Domains, built on 18 November 2026 (`CFDomainTest`). A `cfDomain` (`Character/domains.yml`) has `grants`; each `cfDeity` lists three. A `Domain` pick in `choices` offers the deity's, `anyDomain: true` offers all of them, and Splinter Faith's four picks replace the deity's. `CFGrantDomainSpell` runs the picked domain's grants. Domain Initiate (and the Cloistered doctrine, which gives it), Expanded Domain Initiate, Deity's Domain and both Splinter Faiths work.
    - The deities' placeholder domains were mapped to remaster ones: Justice is Truth, Secrets is Secrecy, Shadow is Darkness, and Mercy, which has no domain, is Repose. Check this when the setting is written.
    - The 21 domain spells (`Spells/Focus/domains.yml`): Dazzling Flash, Healer's Blessing (`SpellHealing` bonus), Word of Truth, Swear Oath (+1 to attacks and skill checks for 6 seconds, where the rules Ready an action), Creative Splash (`CFRandomOptionEffect`, one colour per cast), Hurtling Stone, Soothing Words, Pushing Gust, Agile Feet, Bit of Luck (`save: true` on `CFFortuneEffect`), Read Fate (`CFReadFateEffect`, a word from a list of 12), Eject Soul (stunned only), Cloak of Shadow (concealed outright, as there is no light layer), Touch of Undeath (`HealingHalved` condition), Touch of Obedience, Athletic Rush. Four are reactions that spend a Focus Point (`focusPoints` on `CFReaction`): Share Burden (`AllySaveWouldFail`), Protector's Sacrifice (`InterceptsDamage` with `redirectPerRank`), Death's Call (`CreatureDied`, `tempHpFromDeath`), Sudden Shift (`MeleeMissed` and `onSelf`).
    - Left out: Whispering Quiet (Secrecy) gives nothing and says `TBA`, because nothing muffles speech by area. Dazzling Flash's larger cone at rank 3, Swear Oath's +2 at rank 5, the 24 hour and 1 hour immunities, Soothing Words' counteract, Eject Soul's soul form, rubbing eyes to end blinded. Reaction spells fire automatically like every reaction, so Protector's Sacrifice spends its Focus Point on the first ally hurt nearby.
- [ ] **Wizard.** The extra curriculum slot (5.12), the other three theses (Spell Blending, Spell Substitution, Staff Nexus), the Universalist's extra Drains. Linked Focus, Spellbook Prodigy, Call Wizardly Tools, Spell Protection Array.
    - [x] Done on 18 November 2026 (`CFWizardSchoolTest`). Each school's initial spell (`Spells/Focus/schools.yml`): Protective Wards (a sustained emanation that grows 5 feet each pulse to 30, `growsFeet` and `maxFeet` on `CFAreaEffect`), Fortify Summoning, Earthworks (1 to 3 actions on the wheel for a 5, 10 or 15-foot burst of difficult terrain for a minute, `sizeFeet` on a mode), Charming Push (`CFOverextendEffect`: -1 on a success, charmed toward the Wizard on a failure), Scramble Body, Hand of the Apprentice (`CFHurledWeaponEffect`, `CFNeedsMeleeWeapon`). Unified Magical Theory also gives a level 1 wizard feat. Drain Bonded Item (`CFActDrainBondedItem`, once a day): for 6 seconds a prepared spell already cast today can be cast once more (`DrainUntil` on the spellbook). The thesis is a choice: Experimental Spellshaping (a level 1 spellshape feat, `featTrait` on a `Feat` choice) and Improved Familiar Attunement (the Familiar feat) work.
    - Left out: Charming Push's -1 to damage, Fortify Summoning's DCs, Hand of the Apprentice's critical specialization and its check that the weapon is one the Wizard is trained in, clearing Earthworks' barriers, the bonded item as an object.
- [ ] **Bard.** Uplifting Overture (an Aid prepared ahead), Directed Audience and In Tune (an aura that is a cone, or centred on an ally), Courageous Advance (an ally's Stride), Zoophonic Composition and Bestial Snarling (the zoophonia muse), the Polymath's phantasmal minion, Multifarious Muse, Versatile Signature, Rallying Anthem's resistance.
    - [x] Done on 18 November 2026 (`CFCompositionTest`). Compositions: `CFComposition` on an action (`Actions/compositions.yml`) gives the Bard's aura a set of effects that run while it is performed. One runs at a time, starting another ends it, and a held instrument keeps the last one going (`CFAuraSystem.Compose`; Courageous Anthem is the composition `Anthem`). Each lasts a minute, where the rules give a round, as the anthem already did. Rallying Anthem, Triple Time, Song of Strength. Hymn of Healing (sustained for 24 seconds, `sustainSeconds` on `CFSpell`). Each muse gives its feat. Versatile Performance (Demoralize with Performance), Loremaster's Etude (a free reroll of a failed knowledge check for a Focus Point), Esoteric Polymath (a daily signature spell). Lingering Composition and Martial Performance add nothing, because a composition already lasts a minute here.
    - [x] A positive Speed bonus never sped anyone up: `CFArmorSystem` ignored any total that was not a penalty. Rabid Sprint, Agile Feet, Athletic Rush, the ikon's +10, Triple Time and battle forms faster than their caster now work.
- [ ] **Druid.** Anthropomorphic Shape (a disguise, 3.20). Storm Born has nothing to do until weather conceals or penalises (1.9). Elemental Summons and Call of the Wild's plant or fungus half need those summon spells and monsters (3.10). Animal Empathy and Plant Empathy (3.23). Familiar abilities for Enhanced Familiar and Leshy Familiar Secrets (3.8). Mature Animal Companion's statistics (3.9). Anathema is text only.
    - [x] Done on 23 November 2026 (`CFDruidTest`). Every order now gives its feat and its order spell. Heal Animal (`CFHealAnimal`, the Animal order): 1 action by touch for 1d8, or 2 actions at 30 feet for 1d8+8, on the wheel, and only on a creature with the Animal trait (`targetTraits` on `CFTargeting`). An animal companion's body now has that trait. Cornucopia (`CFCornucopia`, the Leaf order): a piece of produce in the hand that heals 1d6+4 when eaten and withers after 10 minutes, one more per rank (`count`, `heightenCount` and `toHand` on `CFSpawnEffect`). The Storm order gives Storm Born.
    - [x] Order Explorer: a `Feat` choice with `joinsSubclass: true` offers the level 1 feats of the other orders, and the build then counts as a member of that order for feats that ask (`CFClassChoices.Joined`, read by `MeetsRequirement`). Order Magic gives that order's spell with `CFGrantChosenFocusSpell` (`pickOf: CFOrderExplorer`). A focus spell a character already has adds no second Focus Point. The rules let Order Explorer be taken more than once: here it is once.
    - [x] Voice of Nature is a choice of Animal Empathy or Plant Empathy (`feats` on a `Feat` choice). Wildsong is a language, given by `CFGrantLanguage` and spoken from the language menu. Nobody else can learn it.
    - [x] Verdant Weapon: the feat gives a `CFVerdantSeed`. Right-clicking it in hand grows it into a staff, a spear or a sling for 1 action, and right-clicking the weapon returns it (`CFVerdantSeedSystem`). The rules imprint one weapon in 10 minutes, and keep its runes: here the seed can become any of the three, and runes are lost on the change.
    - [x] The morph feats the Druid shares with the animal Barbarian. Rip and Tear and Brutal Crush are Strike actions with `needsMorph`, `sameTarget` and `unarmedTypes` (`CFActRipAndTear`, `CFActBrutalCrush`): 1d6 persistent bleed, or stupefied 2, 3 on a critical hit. Creature Comforts is a reaction on the new `Frightened` trigger with `frightenedLess` and `whileMorphed`. A morph effect is a battle form or an animal Rage (`CFMorphs.IsMorphed`). "Your last action" is read as the creature last attacked this turn. Creature Comforts only answers a creature that was not frightened already.
- [ ] **Witch.** Phase Familiar (a reaction to the familiar taking damage). The spell each patron and lesson teaches the familiar: a granted spell is at will, and the repertoire is rebuilt at level-up, so it needs a grant that adds to what can be prepared. Familiar gifts not built: Flowing Script (flanking), Ongoing Misery (prolonging a condition), Stalking Night (frightened from hiding), Keen Senses. The lessons of the Elements (a weakness to a trait) and of Vengeance (damage when the target attacks someone). Parts of hexes: Discern Secrets' free Recall Knowledge or Seek, Evil Eye's sickened that cannot go below 1, Shroud of Night's dimmer light, Wilding Word's sickened and its -1 for animals, Nudge Fate on attack rolls, Veil of Dreams' disrupted actions. Living hair's disarm and trip. Cauldron (alchemy), Familiar's Language, Enhanced Familiar and Scatter Swarm (3.8), Portents of the Haruspex (3.5).
    - [x] Done on 2 December 2026, from a player's merge (`8d8c385`) and its review (`CFWitchTest`). Each patron teaches the familiar its spell: `!type:CFGrantRepertoireSpell` adds it to what the Witch can prepare, with no slot. She starts with it prepared once, beyond her slots, so a new Witch can cast it before her first long rest (the user's choice, 2 December 2026); after that it has to be prepared in a slot. Enfeeble is a spell. The hex timer moved from the spellbook to `CFWitchComponent`, a hex is marked with `CFHexSpell` on its action, and `CFSpellCastEvent` is raised for every spell paid for. Fixed with it: a focus hex ignored the 6 second wait on the server, and the merge had left the test project not compiling, so no test had run since.
    - [x] Done on 23 November 2026 (`CFWitchTest`). Hexes (`Spells/Focus/hexes.yml`): a hex is a spell whose `cfSpell` has the Hex trait. A caster can cast one hex every 6 seconds (`HexReadyAt` on the spellbook, checked in `CFSpellSystem.TrySpendCast` and `HasSlot`, so the HUD greys the others), and `CFHexCastEvent` is raised on the caster. A hex the rules sustain simply lasts its minute. The class gives 1 Focus Point.
    - [x] The seven patrons each set the tradition, train a skill and give a hex cantrip, which costs nothing: Stoke the Heart (+2 status to damage), Discern Secrets (+1 status to Perception and skill checks), Evil Eye (sickened 1 or 2), Clinging Ice (1d4 cold and a Speed penalty), Nudge Fate (`CFNudgeFateEffect`: the next save or skill check a +1 would improve gets it, through `CFConditionSystem.TryNudge`), Shroud of Night (dazzled), Wilding Word (-2 to attacks against the Witch, `durationSeconds` on `CFOverextendEffect`).
    - [x] Familiar gifts: `!type:CFGrantFamiliarGift` puts a list of effects on `CFWitchComponent`, and `CFWitchSystem` runs them on a creature near the familiar when a hex is cast. Restored Spirit (temporary Hit Points, `halfLevel` on `CFTemporaryHpEffect`), Freezing Rime (snow around the familiar for 6 seconds), Balanced Luck (-1 status AC on the nearest enemy; the +1 for an ally is not offered). Decided on 23 November 2026: a gift runs on the cast only, not every 6 seconds a hex lasts.
    - [x] A choice from a plain list of names: `kind: Named` with `options`, stored as `pick:Name` and shown through `cf-pick-*`. `!type:CFGrantChosen` runs the grants of the option picked. Basic Lesson (Life: Life Boost, Protection: Blood Ward, Dreams: Veil of Dreams) and Witch's Armaments (nails, teeth, hair) use it. Blood Ward picks its kind of creature on the wheel (`modeTraits` on `CFBonusEffect`).
    - [x] Sympathetic Strike (`CFActSympatheticStrike`): -1 or -2 circumstance to saves against hexes for 6 seconds, from anyone's hexes and not only the Witch's. Cackle gives a Focus Point: a spell here sustains itself, so the hex has nothing else to do.
- [ ] **Barbarian.** Animal: the second attack of the bear, cat and frog, the grapple, shove and trip traits, and not using weapons while raging. Dragon and Spirit: choosing each Rage whether to change the damage type, and ghost touch. Giant: the weapon's greater Bulk, and nobody but a Giant being able to use one. Superstition: the anathema, and being frightened by accepting a spell. Shake It Off's sickened half (a sickened value cannot be lowered: its penalties are timed bonuses with no key). Moment of Clarity (nothing stops a raging Barbarian concentrating). Oversized Throw, Bashing Charge, Raging Athlete (3.22).
    - [x] Done on 23 November 2026 (`CFBarbarianTest`). `CFGrantRage` now carries everything an instinct or feat does to a Rage. Animal: a choice of nine animals sets the attack's damage type. Dragon: a choice of eight dragons, and Rage's 4 is dealt as that breath type, apart from the weapon's damage (`RageDamageType`, dealt after the hit as Divine Infusion is). Fury: a bonus level 1 barbarian feat (a `Feat` choice). Giant: a choice of greatsword, longsword or warhammer with `CFOversizedWeapon` (`oversized: true` on `CFGrantItem`); a Rage adds 6 with it, and whoever holds one is clumsy 1 (`CFConditionSystem.HoldsOversized`). Spirit: Rage's 3 is spirit damage. Superstition: 4 against a creature that cast a spell in the last hour (`CFConditionSystem.NoteCast` and `CastRecently`, whether or not the Barbarian saw it), and a Rage that gives temporary Hit Points restores as many, once per 10 minutes.
    - [x] Feats: Acute Vision and Acute Scent (darkvision and scent for as long as the Rage lasts, `CFActivitySystem.RageSenses`), Supernatural Senses (flat checks of DC 3 and 9 while raging), Adrenaline Rush (Bulk limits 2 higher while raging), Raging Intimidation (gives Intimidating Glare), Shake It Off (`needsRaging` on `CFEffectAction`: frightened 1 lower).
    - Brutal Crush, Creature Comforts and Rip and Tear came with the Druid. Fatigue, Second Wind and Furious Finish were done under 3.13.
- [ ] **Champion.** Blessed Armament's property rune. The cause is not checked against the deity's holy or unholy side. Causes where the enemy chooses always use its refusal. Cause feats left: Ongoing Selfishness (a resistance against one enemy), Nimble Reprisal and Unimpeded Step (3.4). Security (a spirit shield that follows one ally). Mercy cannot end sickened, grabbed, paralyzed or fleeing. Oaths (3.15, and Oath of the Avenger). Faithful Steed (3.9). Sacral Lord (3.23). Sanctified Soul.
    - [x] Done on 23 November 2026 (`CFChampionFeatTest`). Cause feats change the cause's reaction by its name with `!type:CFGrantChangeReaction` (`addOnEnemy`, `replaceOnEnemy`): Brilliant Flash (off-guard), Iron Repercussions (persistent mental), Vicious Vengeance (1 more spirit damage, 2 from level 5, `flatEveryLevels` on `CFDamageEffect`), Weight of Guilt (stupefied 2). Glimpse of Redemption now gives the real enfeebled 2. The two feats where the rules let the Champion choose each time always use the feat's version.
    - [x] A bug fixed on the way: a creature's reactions were the prototype's own objects, so a feat that changed one (Lucky Break widening Cat's Luck) changed it for every character on the server. `CFReactionSystem.Add` now copies the reaction.
    - [x] Blessing of the Devoted is a choice at level 3: Blessed Armament (critical specialization with any weapon), Blessed Shield (3 more Hardness on a Shield Block, to 8 at most), Blessed Swiftness (+5 feet). A class feature's grants now find its picks (`CFCharacterFeatureSystem.PickSource`).
    - [x] Cruelty and Mercy: Touch of the Void and Lay on Hands have a 2-action mode that only a character with the feat is offered (`requires: Cruelty` or `Mercy`). With one mode on offer the wheel does not open. Cruelty enfeebles (`onlyMode` on `CFApplyConditionEffect`). Mercy is a choice of body, grace or mind, and ends the first condition it covers with no counteract check (`CFGrantMercy`, `CFMercyEffect`).
    - [x] Desperate Prayer: an action, once a day, that gives back a Focus Point.
- [ ] **Monk.** Inner Upheaval's choice of spirit, vitality or void, and Elemental Fist's elements (a wheel on a spell cast on yourself has not been tried). Harmonize Self curing an affliction. The monk trait on weapons, which no weapon has: Monastic Weaponry, Shooting Stars Stance, Waterfowl Stance, Monastic Archer Stance. Stance parts left: Crane (jumps), Dragon (backswing), Tiger (the 10-foot Step), Wolf (trip), Mountain (touching the ground), Cobra (poison resistance: a stance cannot give a resistance and take it back), Rushing Goat (damage after moving), Stumbling (the opening when hit). The other 11 stances. Flurry of Maneuvers. Mystic Strikes needs something that resists non-magical attacks.
    - [x] Done on 23 November 2026 (`CFMonkTest`). Qi spells (`Spells/Focus/qi.yml`): Qi Spells is a choice of Inner Upheaval or Qi Rush, and Harmonize Self gives its own. Inner Upheaval: for 3 seconds melee Strikes have +1 status to attack and deal 1d6 more force damage (`CFInfuseStrikesEffect`, which uses Divine Infusion's fields), so it is used just before a Strike or a Flurry. Qi Rush: 30 feet more Speed for 3 seconds and concealed for 6, in place of two moves for one action. Harmonize Self: 8 Hit Points, 16 at level 5.
    - [x] Stances: a stance bonus can name a `skill`. Mountain (+2 `ManeuverDc`), Reflective Ripple (+1 `Maneuvers`, +2 `ManeuverDc`), Twisting Petal (those and +1 Deception), Stumbling (+1 Deception). The maneuver bonuses count for every Athletics maneuver, where the rules name Disarm and Trip, or Shove. Tributary Circulation also gives +2 to saves against poison.
- [ ] **Swashbuckler.** Panache from Reposition (Gymnast). Opportune Riposte's Disarm. Slots for the extra skill feat and increase (Stylish Tricks). The skill feats Bon Mot, Dirty Trick and Fascinating Performance still say `TBA` for anyone but the style that gets the action: `general_feats.py` has to give them. Dirty Trick's free hand and its critical failure, Bon Mot's critical failure. Twirling Throw, Goading Feint, Cheaters Always Prosper, One for All, Antagonize, Elegant Buckler's and Extravagant Parry's panache, 3.3, 3.6, 3.12.
    - [x] **Finishers are on the weapon** (the user's decision, 23 November 2026; `CFSocialActionTest.TheWeaponChoosesTheFinisher`). `CFFinisherSystem`: use in hand (Z) on a melee weapon sets it to the next finisher its holder knows, for free, and Alt+Z performs the one set at the enemy being aimed at. The choice is `CFFinisherChoice` on the weapon, and the hand status shows it. A finisher is Confident Finisher or any action the creature has with `finisher: true`, so a new one needs only its action. Unbalancing, Impaling and Retreating Finisher are off the wheel (`wheel: false`). A shield still raises on Z, and a weapon with `CFDamageMode` still changes type, so neither can be switched this way.
    - [x] Done on 23 November 2026. Each style's own action: Bon Mot (Wit), Dirty Trick (Rascal) and Fascinating Performance (Battledancer) are skill checks against a DC that give panache on a success (`CFGainPanacheEffect`, `Actions/effects.yml`). Fencer gains panache from Create a Diversion. The +1 to bravado checks is +1 circumstance to Acrobatics and the style's skill while the Swashbuckler has panache. Vivacious Speed gives +5 feet without panache. Disarming Flair (panache from Disarm for any style; a critical Disarm gave none before), Flying Blade (Precise Strike on thrown Strikes, at any range).
- [ ] **Investigator.** The skill stratagem (a bonus to a skill check in place of the Strike). Certain Stratagem, Athletic Strategist (the stored roll on a maneuver), Strategic Assessment (`CFStrikeSystem` cannot reach Recall Knowledge's text), Takedown Expert's nonlethal Strikes. Methodologies: Alchemical Sciences (vials, see Alchemist), Expeditious Inspection's Seek and Sense Motive, Forensic Acumen, No Cause for Alarm. Skillful Lessons is not limited to mental skills. Investigations (3.23).
    - [x] Done on 23 November 2026 (`CFInvestigatorTest`). A Strike that uses a stored Devise a Stratagem roll adds Intelligence in place of Strength or Dexterity when that is better, and Strategic Strike's precision damage now needs the same thing the rules ask: a ranged weapon, or an agile or finesse attack in melee or thrown (`CFStrikeSystem.StratagemFits`). Before, any weapon got the damage and none got Intelligence. Takedown Expert adds a one-handed club.
    - [x] Shared Stratagem (the target is off-guard for 6 seconds to the nearest ally within 30 feet of it), Person of Interest (`CFActPersonOfInterest`: for a minute, Devise a Stratagem against that creature is free), Keen Recollection (an untrained skill adds the level to Recall Knowledge), Skillful Lessons (`bonusSkillFeats: [ 3, 5 ]`).
    - [x] Methodologies: Empiricism gives That's Odd and Expeditious Inspection (a free Recall Knowledge every 10 minutes), Forensic Medicine adds the level to Battle Medicine, Interrogation gives Pointed Question (Diplomacy against Will, off-guard to the Investigator for 6 seconds, `toUser` on `CFOffGuardEffect`).
- [ ] **Alchemist.** Advanced alchemy: infused items made each day, and the formula book (Quick Alchemy offers the six alchemical items in the game to every Alchemist, whatever formulas it has). Quick Alchemy asks for no toolkit and no free hand. Powerful Alchemy (no bomb or elixir has a save). Mutagens, and all of the Mutagenist: Regurgitate Mutagen, Revivifying Mutagen. Poisons on `CFAfflictionSystem`, applied to a weapon, and the Toxicologist's injury poison: Poison Weapon, Blowgun Poisoner, Pernicious Poison, Tenacious Toxins, Personalized Poisoning. Bombs: Smoke Bomb, Healing Bomb, Alchemical Shot, Quick Bomber with a bomb that is carried. Elixirs: Clotting Elixirs, Invigorating Elixir, Soothing Vials, Fermenting Liquors, Numbing Spice Exhalation, Cauldron. Alchemical Assessment, Efficient Alchemy, Alchemical Discoveries, Alchemical Familiar, Reverse Engineer.
    - [x] Done on 23 November 2026, on top of the potion making that came with master (`CFAlchemistTest`). Versatile vials are the charges of the Quick Alchemy action (stock `LimitedCharges` and `AutoRecharge`, with `CFVersatileVials` marking it): 2 plus Intelligence, set by `!type:CFGrantVials`, one back every 5 minutes and all of them at a long rest. Quick Alchemy spends one and puts an elixir of life, alchemist's fire, bottled lightning, antidote, cheetah's elixir or darkvision elixir in the hand, picked on the wheel, which goes inert after 6 seconds. Quick Vial makes a versatile vial for free: a bomb of 1d6 and 1 splash, 2d6 and 2 from level 4 (`CFQuickAlchemySystem`, `Actions/alchemy.yml`, `Objects/Consumables/Bombs/vials.yml`).
    - [x] Research fields: Bomber (bombs never splash the Bomber or its allies, where the rules let it choose; cold, electricity and fire vials; splash of at least Intelligence from level 5), Chirurgeon (Crafting stands in for Medicine, and a healing vial: its numbers are from memory, check them), Toxicologist (a poison vial, and poison resistance of half the level at 5).
    - [x] An Alchemist was untrained with bombs: they are martial weapons, and nothing read its `AlchemicalWeapons` training. `CFWeaponSystem.Rank` does now.
    - [x] Feats: Far Lobber (30 feet), Enduring Alchemy (an elixir from Quick Alchemy lasts 12 seconds), Quick Bomber (an acid vial made and thrown in 1 action), Improvise Admixture (a Crafting check for vials, once a day). The class gives Alchemical Crafting.
- [ ] **Sorcerer.** Choosing between blood magic's two effects (the spell decides: see below). Tentacular Limbs and Undeath's Blessing. The advanced bloodline spells wait for level 6. An element other than fire for Elemental (1.14): its gifts, Elemental Toss and blood magic are all fire. Hag's damage to whoever hurts the Sorcerer first. Gifts of rank 2 and 3 are not given at levels 3 and 5. Anoint Ally, Blood Rising (a reaction to being targeted by a spell), Tap into Blood. The Divine, Occult and Primal Evolution feats (a slot tied to one spell). Split Shot. Demonic's caustic blast, Hag's illusory disguise.
    - [x] Done on 23 November 2026 (`CFSorcererTest`). Blood magic: `!type:CFGrantBloodMagic` puts a bloodline's spells and two effect lists on `CFBloodMagic`. `CFSpellSystem` tells `CFBloodMagicSystem` when a cast is paid for and when it is over, and `CFEffectSystem.ResolveTarget` tells it each creature the spell reaches. A bloodline spell that is not a cantrip sets it off: `onTarget` runs on the first enemy reached, and otherwise `onSelf` runs on the caster, or with `sharesWithAlly` on the ally the spell was for. Effects written per spell rank use their heighten fields. A second grant adds to the first.
    - [x] All 13 bloodlines have their blood magic: Aberrant (Will), Angelic (saves), Demonic (AC, or Intimidation), Diabolic (fire damage, or Deception), Draconic (AC), Elemental (fire damage, or Intimidation), Fey (concealed), Hag (temporary Hit Points), Imperial (AC), Undead (void damage, or temporary Hit Points).
    - [x] Initial bloodline spells (`Spells/Focus/bloodlines.yml`): Angelic Halo (given to those in the area as it is cast, not a moving aura), Glutton's Jaws, Diabolic Edict, Flurry of Claws (one per draconic tradition, for its damage type), Elemental Toss, Faerie Dust (1 to 3 actions on the wheel), Jealous Hex (`CFJealousHexEffect`), Ancestral Memories.
    - [x] Feats: Propelling Sorcery (blood magic that helps the caster also opens a free Step for 3 seconds, as well as the bloodline's effect and not in its place), Bleed Out (`CFActBleedOut`, `needsBloodMagic` on `CFEffectAction`).
- [ ] **Oracle.** The most cursebound value is 2 and Refocus lowers it by 1: both are from memory, so check them against Player Core 2 page 129. Curse parts not built: Battle's weakness to spells, Bones being hurt by both vitality and void, Tempest's penalty to ranged attacks. Incendiary Aura (a trigger on fire damage) and Life Link's shared damage. The rank 1 spell of Ancestors, Bones, Cosmos and Lore (5.5), and Lore's Lore skill. Advanced revelation spells wait for level 6. Thousand Visions, Meddling Futures, Trance of Celerity's curse part, Domain Acumen, Divine Aegis, Glean Lore.
    - [x] Done on 23 November 2026 (`CFOracleTest`). The cursebound condition is `CFCursebound` on the Oracle: a value that a cursebound ability raises by 1 (`cursebound: true` on `CFEffectAction`, refused at the most), Refocus lowers by 1 and a long rest ends. Refocus can be used with a full focus pool when the curse has hold. `!type:CFGrantCurse` on the mystery says what the curse does: `perValue` bonuses, `atTwo` bonuses, `conditions` held at the cursebound value, `weaknesses`, `persistent` damage and `lessHealing`. `CFCurseboundSystem` applies it.
    - [x] The eight curses: Ancestors (clumsy), Battle (-1 to saves against magic at 2), Bones (weakness 2 to vitality and void, -1 Fortitude at 2), Cosmos (enfeebled, and easier to Shove), Flames (persistent fire each time it rises), Life (healing spells restore less: `CFHealEffect` now lets the spell healing bonus go negative), Lore (Perception and Will), Tempest (weakness 2 to electricity).
    - [x] Each mystery gives its cursebound feat: Whispers of Weakness (a free Recall Knowledge and +2 to attacks), Foretell Harm (damage of the last spell's type, twice its rank, at once; `needsDamagingSpell`), Oracular Warning (an action, where the rules set it off at initiative: temporary Hit Points for allies within 20 feet), Nudge the Scales. An effect action with a `CFAreaEffect` now reaches everyone in the area around its user.
    - [x] Initial revelation spells (`Spells/Focus/revelations.yml`): Ancestral Touch, Weapon Trance (`CFWeaponTranceEffect`, read by `CFWeaponSystem.Rank`), Soul Siphon, Spray of Stars, Life Link (the healing only), Brain Drain, Tempest Touch.
- [ ] **Magus.** Choosing which spell goes into a Spellstrike, and counting it as two attacks. Spellstrike with a ranged weapon (Starlit Span) or a firearm (Volatile Spark). Arcane Cascade's extra damage as force or as the last spell's type, and its resistance to spells. Study parts left: Inexorable Iron's temporary Hit Points again each turn, Laughing Shadow's damage against an off-guard creature, Sparkling Targe blocking magical damage (and it needs no stance here), Twisting Tree's staff, Twofold Tine's other weapon, Aloof Firmament's jumps. Studies with nothing: Resurgent Maelstrom, Unfurling Brocade, Volatile Spark. Conflux spell parts: Thunderous Strike's cone, Shooting Star's lingering trail, Force Fling's force damage, Dimensional Assault and Sky Laughs at Waves are rushes and not a teleport or a flight. Booming Blast. Study feats: Devastating Spellstrike, Distracting Spellstrike, Shattering Spellstrike, Exploding Bullet, Starlit Eyes, Heaven-Earth Encompassing Sleeves. Expansive Spellstrike, Raise a Tome, Striker's Scroll (3.18), Running Recharge, Steady Spellcasting (nothing disrupts a spell).
    - [x] Done on 23 November 2026 (`CFMagusTest`). Conflux spells that are a Strike: `focusPoints: 1` and `rechargesSpellstrike: true` on a `CFStrikeAction` (`Actions/strikes.yml`). Seven studies give one, with a Focus Point: Thunderous Strike, Dimensional Assault, Shielding Strike, Shooting Star, Spinning Staff, Force Fling, Sky Laughs at Waves.
    - [x] Entering a stance raises `CFStanceEnteredEvent`, and a bonus filed under `CFStanceSystem.BonusSource` ends with the stance. `CFMagusSystem` uses both for Arcane Cascade: Inexorable Iron (temporary Hit Points with a two-handed weapon), Laughing Shadow (+5 feet, +10 with no armor), Burning Cascade (1 force damage to enemies within 5 feet). Sparkling Targe gives +2 to saves against magic while the shield is raised. Aloof Firmament gives Cat Fall.
    - Emergency Targe, Student of the Staff and the studies' text were done before (3.5, 2.3).
- [ ] **Thaumaturge.** Exploit Vulnerability has no check, so it always succeeds and tells nothing: the Esoteric Lore roll, mortal weakness and personal antithesis. Esoterica, and the adept benefits at level 7. Implements that give only the item: Censer, Mirror. Missing parts: the Bell's answer to a spell and its choice of clumsy, Lantern revealing the unseen, Shield surviving destruction, the Tome's skills becoming expert and its second-implement version. A Censer sprite. Feats: Ammunition Thaumaturgy, Call Implement (an implement does not know its owner), Breached Defenses, Paired Link, Turn Away Misfortune (3.5), Talisman Esoterica and Scroll Thaumaturgy (3.18), Haunt Ingenuity, Dubious Knowledge.
    - [x] Done on 23 November 2026 (`CFThaumaturgeTest`). Bell: Ring Bell is a reaction on `ExploitedWouldDamage` whose `onEnemy` is `!type:CFSaveOrEffect`, a save against the user's class DC with effects by degree, for anything with no check of its own. Chalice: Sip from the Chalice (`atLeast` on `CFTemporaryHpEffect`). Wand: a boosted Fling Magic with d6s, once every 12 seconds. Tome: two skills trained for the day, on the Daily tab (`daily: true` on a subclass option's `choices`).
    - [x] Esoteric Lore: Recall Knowledge about a creature can use Charisma with trained, or expert from level 3 (`EsotericLore`, in `CFManeuverSystem.RollRecall`).
    - [x] Feats: Esoteric Warden (+1 status to AC and saves for 6 seconds on Exploit Vulnerability), Diverse Lore (a free Recall Knowledge with it), Root to Life (`CFActRootToLife`, the Stabilize effect), Divine Disharmony (Intimidation against Will, off-guard to the Thaumaturge).
- [ ] **Gunslinger.** Still to do: daily cleaning (nothing misfires on its own), capacity and repeating weapons, combination weapons for the Triggerbrand, the other half of three reloads (Create a Diversion, Take Cover) and the free Stride of Into the Fray, Energy Shot's choice of energy, Fake Out and Assisting Shot and Guiding Shot (Aid by attack roll, a reaction on an ally's attack), Munitions Crafter (advanced alchemy), Running Reload, Sword and Pistol's shot that sets off no reactions, the backstabber half of Crossbow Crack Shot, the second save against being controlled.
    - [x] Done on 23 November 2026 (`CFGunslingerTest`). The lobby shop sells the five firearms and ammunition: a round pouch, a quiver and a bolt case, 1 sp each, as loadouts in `CFWeaponsMelee`. What stock leaves at a new character's feet because both hands are full now goes into the backpack (`CFCharacterSpawnSystem.PickUpBought`).
    - [x] Misfires: `Jammed` on `CFRangedWeapon`, `CFGunslingerSystem.Jam`, `TryClear` and `IsJammed`. Only a firearm jams. Pulling the trigger or reloading clears it for 1 action. Risky Reload (`reloadsFirst` and `misfires` on `CFStrikeAction`) and Instant Backup (drops the gun and draws a worn weapon, for the reaction).
    - [x] Loading a one-handed firearm or crossbow needs the other hand empty or holding the round (`CFReloadSystem.TryReload`, `needsHand`). Reloading Strike does without and now uses the one-handed melee weapon in the other hand. Dual-Weapon Reload allows a one-handed weapon there.
    - [x] Initial deeds, on `CFFightStartedEvent` through `!type:CFGrantInitialDeed`: Into the Fray, Ten Paces, One Shot, One Kill, Living Fortification, Energy Shot. Each draws its weapon from the belt, back or neck. The Spellshot also has Thoughtful Reload and is trained in Arcana.
    - [x] Feats: Cover Fire (the target always ducks: -2 to hit, and `RangedAttackRoll` -2 on it for 6 seconds), Paired Shots (`twoWeapons` on a ranged `CFStrikeAction`), Alchemical Shot (`usesBomb`), Pistol Twirl, Warning Shot, Blast Lock (`CFLockSystem.TryBlast`) and Black Powder Boost (`CFGunAction`), Crossbow Crack Shot, Sword and Pistol.
    - Our changes from the rules: One Shot, One Kill does not ask for a Stealth initiative roll. Crossbow Crack Shot's range counts on every shot and its damage once every 6 seconds. Warning Shot reaches 150 feet, not the firearm's own maximum. Paired Shots does not add the two hits together before resistances. The extra damage of the deeds and Crack Shot is dealt as a hit of its own.
- [ ] **Inventor.** Still to do: the construct's second attack, Projectile Launcher (a companion has no ranged attack), Increased Size (size does not change a body), Amphibious Construction and Diving Armor (1.3), Manual Dexterity, Gadget Specialist (gadgets as items), No! No! I Created You! (nothing confuses or controls a creature), Advanced Design (no advanced weapon exists), Segmented Frame's collapse to light Bulk, Modular Head's nonlethal switch, Pacification Tools' choice of nonlethal each attack, Peerless Inventor (the Inventor skill feat: formulas invented in downtime) and Reconfigure (changing a modification: a daily pick of a whole option is not built). The weapon innovation is not untrained for everyone else, and Overdrive cannot turn its damage to fire. Dual-Form Weapon's second form shares the first's modification, and the switch is one 2-action activity instead of two Interacts. Duo Dragon Kick does not add its two hits before resistances and has no unstable version. Collapse Armor does not shrink the suit's Bulk. Tamper always goes for a held weapon, and its effect lasts a minute on a critical success where the enemy should Interact to end it. Haphazard Repair asks for no repair kit, and only the construct has Hit Points to repair.
    - [x] Done on 23 November 2026 (`CFInnovationTest`). The weapon innovation is built on a base weapon the player picks (a `Named` choice of weapon ids on each weapon modification, `CFGrantInnovationWeapon`, `CFInventorSystem.MakeWeapon`): any of the 15 melee or 10 ranged weapons, by what the modification allows. Modular Head, Segmented Frame (modular and concealable), Complex Simplicity (a simple weapon's die one step up and two picks of versatile or razing), Entangling Form, Hefty Composition, Hampering Spikes, Razor Prongs, Dynamic Weighting (two-hand with the next die), Pacification Tools and Blunt Shot (concussive and ranged trip, for a ranged base). Hampering (-10 feet for 6 seconds on a hit, with no Interact), Razing (an object takes twice the weapon's dice more) and Tearing (1 persistent bleed) are trait rules now.
    - [x] A modification needs its innovation: `requiresChoice` on a `cfClassChoice`, dropped by `CFClassChoices.Selected` and hidden by the builder. Muscular Exoskeleton is for the power suit alone, Subtle Dampeners for the subterfuge suit.
    - [x] Construct modifications (`CFGrantConstructModification`, applied by `CFInventorSystem.ApplyConstructModifications` when the construct spawns): Accelerated Mobility (Speed 40), Sensory Array (darkvision; tremorsense is `TBA`), Wonder Gears (trained in Intimidation, Stealth and Survival). The construct shares its Inventor's Overdrive and takes the blast of a critical failure. A destroyed construct, or any pet that died, comes back at the next long rest (`CFCharacterSpawnSystem.EnsureCompanion` ignores a dead one), where the rules take a day and a Crafting check.
    - [x] Feats: Variable Core (`CFGrantVariableCore`, `innovationCore: true` on Explode's damage, and the critical failure blasts), Tamper (`CFActTamper`, Crafting against Reflex; `CFTamperEffect`), Collapse Armor (the suit off into a hand and back on, at once), Collapse Construct (`CFInventorServerSystem`: the construct folds into a `CFCollapsedConstruct` case and unfolds with the Hit Points it had), Haphazard Repair (Repair in one action: 10 and 5 per rank, 10 per rank on a critical success, 2d6 to it on a critical failure), Oil Fire (`needsGrabbedFoe` on `CFEffectAction`, `CFReleaseGrabEffect`, `persistentFlatPerLevel` on `CFDamageEffect`), Wukong Extension (`innovationWeapon` on a `CFStrikeAction` with a 30-foot range), Duo Dragon Kick (`withConstruct`: both leap and Strike), Reverse Engineer (Crafting in place of Thievery to Pick a Lock and Disable a Device when it is better, `CFInventorSystem.ThieverySkill`), Built-In Tools (the innovation in use is a thieves' toolkit, `BuiltInToolkit`; the rules allow any two tools), Dual-Form Weapon (`CFGrantSecondConfiguration` and Switch Configuration), Advanced Construct Companion (`CFPetMath.IsAdvancedConstruct`: attributes one higher, two dice, expert saves, three trained skills, on the Pet tab and the body).
    - [x] A bug fixed on the way: a companion matched to its owner's new level used an empty build, so anything a feat added to it was lost. `CFCompanionSystem.MatchOwnerLevel` now uses the real one.
- [ ] **Psychic.** Still to do: telekinetic hand, message and distortion lens (an object carried by magic, a whispered line, a lens that changes range), Warp Space (casting from another square) and Astral Tether (an amp given to an ally), Telekinetic Rend's second burst, the rank 1 spells of the Silent Whisper, Tangible Dream and Unbound Step (mindlink, dizzying colors, thoughtful gift), Warp Step's teleport at rank 4, Forbidden Thought's minute of immunity, and the Oscillating Wave's fire and cold traits on the swapped spell. Mental Balm ends fear and stupor outright where the rules make a counteract check. Amped Guidance guides every roll for 6 seconds instead of saving one failed check as a reaction. Amped Shield blocks 15 at once instead of three layers. Amped Figment leaves the enemy beside it off-guard to everyone, not flanked for one attack. Restore the Mind heals and gives the save bonus together, where the rules offer one. Recall the Teachings Aids every ally at once, where the rules Aid one as a reaction. Kinetic Ram's two pushes land on a failed save; the rules push on any failure and more on a critical one, which it does.
    - [x] Done on 23 November 2026 (`CFPsychicTest`). A feat's amp is its own Amp action (`ampVariant` on `CFSpellshape`, `CFAmpVariant`), armed in place of the usual one and spent the same way: `CFPsiSystem.FeatAmp` and `ApplyFeatAmp` run it after the cantrip's effects, and the cantrip's own amp numbers do not apply. Mental Balm (+2 status to Will against emotion for a minute, frightened and stupefied end) and Homing Beacon (`CFBeaconed`: invisible becomes concealed, concealed becomes seen, and nothing conceals it for a minute; `ApplyConcealed` refuses).
    - [x] The Oscillating Wave's Conservation of Energy: `CFGrantPsychicOption` with `Oscillation` on `CFPsychicComponent`. The first of Frostbite, Ignition or Breathe Fire keeps its energy, each one after deals the other (`CFOscillated` on the cast, `DamageTypeOverride` on `CFEffectArgs`, read by `CFDamageEffect`), and a minute without one settles the mind.
    - [x] New psi cantrips: Forbidden Thought (`CFForbiddenThought`, a `CFModeChoice` of Striking or casting; `CFForbiddenThoughtEffect` puts the lock on the creature and `CFPsiSystem.CheckLock` bites from `PerformStrike` and `NoteCast`: 2d6 mental basic Will, one die more per rank, stunned 1 on a failure when amped) and Warp Step (`CFWarpStep`, a common cantrip: +5 feet status for 6 seconds, +10 amped; 1 action here, since striding is free). Kinetic Ram (`CFKineticRam`, a common rank 1 spell on the wheel for 1, 2 or 3 actions, with `onlyModes` on `CFForcedMovementEffect`, `CFDamageEffect` and `CFApplyConditionEffect` and `Mode` on `CFEffectArgs`). The Distant Grasp gives Kinetic Ram, the Silent Whisper Forbidden Thought, the Unbound Step Warp Step.
    - [x] Amps for the Infinite Eye and Tangible Dream: Detect Magic (+1 status to saves against magic for 18 seconds), Guidance (saves, skills and Perception too), Figment (`CFFigmentFlankEffect`), Shield (a minute, and blocks 15).
    - [x] Gathered Lore's Recall the Teachings (`CFRecallTeachingsAction`: one Occultism check against DC 15 Aids every ally within 30 feet for 6 seconds), Emotional Acceptance's Restore the Mind gives +1 status to saves against mental effects as well.
    - [x] Feats: Violent Unleash (`withinSeconds` on `CFNeedsUnleashed`: 2d6 force in 20 feet right after Unleashing, 1d6 more at 5 and every 2 levels), Mental Buffer's increase (`levelWhileUnleashed` on `CFGrantResistance`), Psi Strikes on every Strike while Unleashed, Psychic Rapport (`Rapport` on `CFPsychicComponent`: +1 circumstance to Deception, Diplomacy and Intimidation for 6 seconds after a mental spell), Ancestral Mind (already true here: every spell uses the class's attribute).
- [ ] **Commander.** Still to do: a folio and swapping tactics (Adaptive Stratagem), a real Stride or Step for the squad, Naval Training (1.3), fleeing for End It! (frightened stands in), allies frightened when the banner is lost, Banner's Inspiration's new save, Warfare Lore for Recall Knowledge, initiative and Deceptive Tactics, Observational Analysis's condition and its +4, the banner on a companion's saddle, and Shadows in the Moonlight, which is not a Battlecry! tactic and was dropped from the list. Coordinating Maneuvers moves the enemy away from the Commander, where the rules let the squad member choose. Banner Twirl conceals against every attack, not only ranged ones.
    - [x] Done on 23 November 2026 (`CFCommanderTest`). Tactics: Double Team (`doubleTeam` on `CFTacticAction`: the member in reach Shoves, and a member the enemy lands beside Strikes), Coordinating Maneuvers (`repositions`), End It! (`endIt`: needs the squad to outnumber the enemy and a drop in the last 6 seconds, `LastDroppedEnemyAt` on `CFCombatOptions` from `CFDyingSystem.KnockOut`; enemies within 10 feet save against the action's check), Mountaineering Training (`CFClimbSpeedEffect`, `ClimbSpeedUntil` read on a ladder), Passage of Lines (`swapsPositions`), Protective Screen (`targetEffects` on a squad member: `CFScreenEffect`, and `CFConditionSystem.IsScreened` stops Reactive Strike). Each in all three slots, and Tactical Expansion picks two more (`slot` on `CFGrantChosenAction`).
    - [x] The banner: Plant Banner (`CFPlantedBanner`: it stands where the Commander was, counts as their banner, and every 6 seconds gives allies within 30 feet 4 temporary Hit Points, 4 more per 4 levels; the action beside it takes it back, and anyone else picking it up ends it), Banner Twirl (`CFNeedsBanner` on an effect action). A Commander's companion is always in the squad and takes no place in it (`CFGrantPet`).
    - [x] Feats: Guiding Shot (`CFGuideEffect`, `CFConditionSystem.SetGuidance` and `TakeGuidance` in the Strike's attack bonus), Defensive Swap (`swapsPlaces` on an `InterceptsDamage` reaction), Rapid Assessment (a free Recall Knowledge on `CFFightStartedEvent`), Observational Analysis (+2 on a Recall Knowledge inside another action), Officer's Medical Training (Intelligence for Medicine when better, and Battle Medicine), Shielded Recovery (+1 AC and Reflex for 6 seconds on the patient with a shield in hand), Armor Regiment Training (heavy armor 1 Bulk lighter), Deceptive Tactics (gives Lengthy Diversion), Warfare Expertise (`CFGrantLore`: Warfare Lore, expert at level 3).
- [ ] **Guardian.** Still to do: Larger Than Life (size does not count in maneuvers), Ever Ready (level 7), Body Shield (3.5), Phalanx Formation (there is no cover between creatures, so it is not applied), Shoulder Check's off-guard on a critical failure. Not So Fast slows by a flat 10 feet, where the rules slow by the Strike's degree. Shielded Attrition spends the enemies' reactions outright, where the rules provoke them with a Stride. Bodyguard's charge is sworn with a verb at any time, where the rules choose each day.
    - [x] Done on 23 November 2026 (`CFGuardianTest`). A GOAP mob taunted by a Guardian goes for the Guardian first (`CFGOAPSightSensorSystem` reads `CFTauntSystem.IsTauntedBy`). Intercept Attack rushes the Guardian to the ally it saves (`follows: true` on an `InterceptsDamage` reaction). Bodyguard (`Bodyguard` on `CFCombatOptions`, the Swear to protect verb sets `Charge`, and the Taunt's penalty is -2 against them). Covering Stance (a stance, and an aura of +1 AC on allies within 5 feet with `needs: Stance`). Area Armor (an aura with `needs: MediumOrHeavyArmor`: +1 Reflex on allies beside the Guardian, against everything rather than areas only). Flying Tackle (`closesFeet` on `CFEffectAction`, `CFTripEffect` with `successIsCritical`). Not So Fast (a reaction on `EnemyLeftReach` with `strikes`, `slowsOnHit` and `whileStance`). Shielded Attrition (`raisesShield` on `CFEffectAction`, `CFSpendEnemyReactionsEffect`). Shoulder Check (a fist Strike with `unarmedOnly`, off-guard to the Guardian). Raise Haft gives +2 with a parry weapon (`CFRaiseHaftEffect`). Shield Your Eyes turns a critical failure into a failure while the shield is raised (`whileShieldRaised` on `CFGrantSaveUpgrade`).
- [ ] **Necromancer.** Still to do: Reach of the Dead (a spell cast from a thrall's square), Death Speaker (nothing checks for a mind), Bone Speaker (Lore is one skill, so it is not applied), Undead Creator (rituals), Enhanced Undead Familiar (3.8), Bony Barrage's second thrall for armor, Dead Weight's slowed, the swim Speed of Mobile Thralls (1.3), Inevitable Return's size check, Osteo Armaments falling apart when put down and its Reaper proficiency check. Thralls check the tile is free, and their Strikes count for the Necromancer's penalty. Thrall blasts draw nothing on the floor. Consume Thrall's point can be spent on any focus spell. Body Shield only fires when its +2 turns the hit into a miss, so the resistance when it hits anyway never comes up. Thrall Teamwork reads adjacent as within a tile and a half.
    - [x] Done on 23 November 2026 (`CFNecromancerTest`). Refocus with a thrall within 30 feet destroys it for 2 Focus Points (`CFFocusSystem.Refocus`). Consume Thrall (`needsNoFocus` and `needsThrallFeet` on `CFEffectAction`, `CFConsumeThrallEffect`, a daily action). Thrall Teamwork (`teamwork` on `CFGrantThralls`: `CFThrallServerSystem.Teamwork` Strikes for free at an enemy in reach beside a new thrall). Inevitable Return (`createsThrall` on a `CreatureDied` reaction; `CFCreateThrallsEvent` takes where the thrall rises). Mastery of Life and Death (`CFVitalEnergies.HealsFor` and `HarmsFor`: a Heal or Harm never heals an enemy, and deals the energy that hurts it) and Invert Harm (Harm heals living allies), Overwhelming Harm (Harm's fifth mode, a 60-foot emanation, with `requires: OverwhelmingHarm`). Undead Lore (`CFGrantLore`, expert at 3), Mental Wards (`CFGrantSaveUpgrade` on Will against the Undead trait, for every effect of an undead rather than mental ones only). The Flesh fascination leaves `CFFillFleshTerrain` where a thrall fell (`leavesTerrain`), on `EntityTerminatingEvent` because the entity is detached before its components shut down.
    - [x] Feats: Body Shield (`needsThrallAdjacent` and `destroysThrall` on an `AttackWouldHit` reaction), Draining Strike (`countsAsTwo` on `CFStrikeAction`, `CFDrainThrallEffect`), Mobile Thralls (`climb`: every thrall has `ClimbSpeedUntil` at the end of time), Muscle Barrier (a thrall blast with `filter: Allies`, `includesUser` and `noCheck`, and `heightenAmount` on `CFTemporaryHpEffect`), Song of the Soul (`CFSongOfTheSoulEffect`: the thrall keeps `SongFor` and heals it every 6 seconds while it stays within 15 feet), Osteo Armaments (`CFOsteoArmamentsEffect`: a mode picks staff, spear, dagger or longsword, given `CFWeaponRunes` +1 striking and an hour's `TimedDespawn`), The Hallowed Dead and The Unholy Dead (`trait` and `spiritDamage` on `CFGrantThralls`, the damage folded into the hit), Vampiric Spell (`vampiric` on `CFSpellshape`: `CFSpellshapeSystem.NoteDamage` is told each creature's damage by `CFDamageEffect` and `CFVitalEnergyEffect`), Void Siphon (`anyDistance` and `tempHpLevel` on a `WouldBeDamaged` reaction with `damageTypes`, and the temporary Hit Points wait for `CFDamagedEvent` so they do not soak up the blow they follow), Widespread Fascination (a `Named` choice of the four fascinations with `CFGrantChosen`).
- [ ] **Animist.** Still to do: the 40 or so apparition spells that do not exist (5), apparition spells cast from a higher slot, changing the primary apparition on Refocus (a Liturgist does it with Circle of Spirits; anyone else keeps the one picked), Traveling Workshop's tools and day of work, Walk the Wilds sustaining Darkened Forest Form longer, Enhanced Familiar (3.8). Relinquish Control costs 1 action for the +4 against mental effects, where the rules make it free and limit what the Animist may do. Channeler's Stance adds the rank to all of a spell's damage, where the rules say energy damage. Apparition Sense's speaking for spirits is not applied.
    - [x] Done on 23 November 2026 (`CFAnimistTest`). Channeler's Stance (`channeler: true` on `CFStance`: `CFEffectSystem.PotencyBonus` adds the rank to an apparition or vessel spell's damage and healing, as Sorcerous Potency does for a Sorcerer). Channeled Protection (`ChanneledProtection` on `CFCombatOptions`: `CFAnimistSystem.NoteCast`, called as a spell is paid for, gives the caster and allies within 5 feet +1 status to AC and Reflex for 6 seconds, +2 from rank 7). Relinquish Control (an effect action: +4 status to saves against Mental for 6 seconds). Apparition Sense (`traits` on `CFGrantSeek` and `CFSeekSense`: the keener sense only counts against undead and spirits, through `CFSeekSenses.Covers`). Walk the Wilds (`CFGrantApparition` with Animal Form). The practices: Medium gives Relinquish Control, Seer +1 status AC against undead and Apparition Sense, Shaman the spirit familiar.
    - [x] The two vessel spells that were missing: Darkened Forest Form (the Stalker's: a battle form spell like Untamed Form, a pest or from rank 2 Animal Form's shapes), Traveling Workshop (the Crafter's: `CFTemporarySkillEffect` lends trained Crafting and Thievery for a minute, expert from rank 3, kept in `CFCombatant.TemporarySkills`, which `CFDefense.SkillRank` reads and `CFApparitionSystem.Update` drops when they run out).
- [ ] **Exemplar.** Still to do: transcendences for Bands of Imprisonment, Horn of Plenty, Skybearer's Belt, Victor's Wreath, Pelt of the Beast and Shadow Sheath; Shadow Sheath's copies, Fetching Bangles' aura, Horn of Plenty's elixirs; AC against ranged only (Gaze Sharp as Steel); Skin Hard as Horn should not count against critical hits. Feats left: Twin Stars (a copy of a weapon that stays the same ikon), Hurl at the Horizon (a trait the spark lends a weapon), Only the Worthy (objects that cannot be moved), Topple the Titans (Trip is not an action). Energized Spark changes the ikons' spirit damage but not a feat transcendence's, and Sanctified Soul gives the trait without the sanctified damage. Vow of Mortal Defiance adds its die to every hit, where the rules give the first each round. Red-Gold Mortality rolls its save as the wound is marked, not as the creature is healed. The Deft epithet reloads but does not Steal, the Proud one Taunts in place of its -1 and +1, and the Cunning one Feints at the creature just hit or Creates a Diversion.
    - [x] Done on 23 November 2026 (`CFExemplarTest`). Epithets Cunning, Deft, Mournful (dazzled 6 seconds, once per 10 minutes each) and Proud, run by `CFIkonSystem.RunEpithet` after a transcendence. Fetching Bangles' transcendence Embrace of Destiny (a pull of 20 feet on a failed Will save). A feat's transcendence names the kind of ikon it fits instead of one ikon: `anyIkon`, `anyWeapon` or `anyMelee` on `CFIkonTranscendence`, which `CFIkonSystem.Refresh` enables when the spark is in such an ikon.
    - [x] Feats: Energized Spark (a `DamageType` pick read by `CFGrantSparkType` into `CFExemplar.SparkType`), Sanctified Soul (a `Named` pick of Holy or Unholy, given as a trait), Vow of Mortal Defiance (`CFMarkEffect` on a target with the Holy or Unholy trait: `CFEffectActionSystem` now refuses a target its `CFTargeting` rules out), Red-Gold Mortality (`CFGrantExemplarOption`: a Will save against the class DC on each wound from the empowered ikon, for `HealingHalved` at 2, which halves void healing too, or the new `HealingBlocked` condition, which `CFEffectSystem.Heal` obeys), Leap the Falls (`CFIkonSystem.LeapBonusFeet`, read by `CFLeapEffect`), Steel on Steel (Ringing Challenge, an area transcendence), Through the Needle's Eye (Blinding of the Needle, a Strike transcendence with `CFSaveOrEffect`), Follow the Threads of Fate (Unravel the Future, a `CFNudgeFateEffect` for a minute), Lightning Swap (`CFLightningSwapEffect`, for the Fighter's copy too).
- [ ] **Runesmith.** Still to do: invocations for Oljinex (an illusory wall) and Tilus (deafened imposes no flat check here). Passives: lowering a resistance (Atryl, Thullax), damage on concentrating or standing still (Camonica, Ranshu), a bonus while a shield is raised (Holtrik), light (Pluuna), scent (Rehgog), a shared language (Tilus), Speed toward the Runesmith (Zohk), Marssyl's push, Lyskel's clumsy, Oljinex's Hardness. The level 5 diacritic runes. Etching on a creature, invoking on two creatures, Magical Crafting and property rune formulas, materials for rune items. Feats left: Ghostly Resonance and Invisible Ink (not applied: nothing resists mundane attacks or looks for a rune), Writing on the Wall (Embed Message), Enhanced Glyph Familiar (3.8), Backup Runic Enhancement's daily Runic Body or Runic Weapon, Rune-Singer's Performance for Crafting, Remote Detonation's -1 on a critical hit, Smithing Weapons' etching without a toolkit. Pattern Flight traces on the target only, Artist's Attendance rushes straight at its target, and Seek the Hidden Glyphs counts every trap, not magical ones alone.
    - [x] Done on 23 November 2026 (`CFRunesmithTest`). Invocations: Baruiel (allies within 10 feet lower frightened by 2), Ledria (+10 feet for 3 seconds, standing in for a Step closer), Pluuna (Fortitude or dazzled, within 20 feet), Zohk (`CFTeleportToUserEffect`: the bearer is set beside the Runesmith, an enemy only on a failed Will save), Lyskel's snow (`CFFillEffect`). An invocation whose Trace action has a `CFAreaEffect` resolves it around the bearer.
    - [x] Feats: Engraving Strike, Pattern Flight, Artist's Attendance and Fortifying Knock (`CFTraceRuneEffect`: a `CFModeChoice` of runes picks which, and one the Runesmith does not know traces nothing; `onShield` puts it on the shield in hand), Remote Detonation and Terrifying Invocation (`CFInvokeRunesEffect`, `CFDemoralizeEffect`), Transpose Etching (`CFTransposeRuneEffect`), Song of Glorious Invocation (`CFInvokeAllEffect`), Rune-Singer and Smithing Weapons (`CFGrantRunesmithOption`, on `CFRunesmithComponent`), Rune Ward (+1 on a save against magic that would fail), Runic Tattoo (a `Named` pick of a rune, `CFGrantRunicTattoo`: etched outside the limit, faded once invoked until a long rest, `CFRuneSystem.RestoreTattoo`), Backup Runic Enhancement (Sigil at will), Seek the Hidden Glyphs (+1 to notice traps, and the Inventor's Crafting for Thievery). A `CFStrikeAction` now passes its chosen mode to its hit effects.
- [ ] **Summoner.** Still to do: the Fey's gift spells, the Swarm's form (weakness to area damage, two forms), the Elemental's element, the rest of Dragon (tradition, shape and damage type), the Ooze's resistance to critical hits and precision, the easier bleed check of Construct, Elemental, Ooze and Undead, Beast's Charge needing a straight line. The second, agile attack and the primary's traits. Act Together, Share Senses, runes and gear on an eidolon. One body per type instead of the placeholder. Defend Summoner counting only in reach. Feats left: Amphibious Form and Steed Form (swimming and mounts), Glider Form (gliding), Magical Understudy (a companion that casts), Shrink Down (size), Vibration Sense (tremorsense), Skilled Partner (an eidolon shares its Summoner's skills here, so it is not applied), Meld into Eidolon. Dual Studies trains the Summoner in both skills. Extend Boost always lasts 18 seconds and does not extend Reinforce Eidolon. Ranged Combatant's attack is not propulsive. Bloodletting Claws has no item bonus.
    - [x] Done on 23 November 2026 (`CFSummonerTest`). Eidolon types: Aberrant (Surprising Anatomy, a `Damaged` reaction with `strikes` on the eidolon), Angel and Demon (`spiritAgainst` and `traits` on `CFGrantEidolonBuild`: 1 spirit more against the other side; the Demon picks its versatile type), Beast (Beast's Charge: `closesFeet` and `bonusIfRushed` on `CFEidolonStrikeAction`), Construct, Elemental, Ooze and Undead (`saveBonusTraits`: +2 circumstance to saves against those traits), Devotion Phantom (Dutiful Retaliation, a `Damaged` reaction on the Summoner with `eidolonStrikes`), Psychopomp (Spirit Touch).
    - [x] Feats: Advanced Weaponry (a `Named` pick of a versatile type), Energy Heart, Dual Energy Heart and Ranged Combatant (`CFGrantEidolonEnergy` with `use`, from a `DamageType` pick; the ranged attack is an `CFEidolonStrikeAction` with `ranged` and `rangeFeet`), Expanded Senses (darkvision and scent on the manifested body), Bloodletting Claws (`CFEidolonSystem.NoteHit`, told by every Strike), Reactive Dismissal (a `WouldBeDamaged` reaction on the eidolon with `resistDoubleLevel` and `dismisses`, answered by `CFEidolonDismissEvent`; `NextManifest` holds it off for 6 seconds), Dual Studies (two skill picks), Extend Boost, Lifelink Surge (`CFFastHealingEffect` and `CFFastHealingComponent`, pulsed by `CFEidolonSystem.Update`) and Unfetter Eidolon (`CFUnfetterEffect`, `UnfetteredUntil` read by the tether).

#### 5. Spells

All 62 spells in the catalog have an action and an effect. What is left is spells that do not exist, and parts of ones that do.

- [ ] **5.1 Compare each spell with its text.** The scan only finds a spell with no effect at all. Fixed on 18 November 2026: Soothe was a legacy 1-to-3 action spell for 1d10+8 and is the remaster's 2-action 1d10+4, heightened, with +2 to saves against mental effects; Resist Energy only ever resisted fire, and now picks its energy from the wheel. Areas were compared with Archives of Nethys on 17 November 2026, for every catalog and focus spell, and five were wrong: Floating Flame is one 5-foot square, not a 5-foot burst ("1 5-foot square" had been read as one number); Bless is a 15-foot emanation and Bane a 10-foot one, where both were 5 feet; Bless gave +1 to saves as well as attack rolls, which it does not; Sleep is a 5-foot burst, not one creature; Telekinetic Rend is two 5-foot bursts, which had become one 10-foot burst, and is now one 5-foot burst with the second `TBA`. Ranges, targets, damage and durations have not been compared yet. `feature_scan.py` still lists Animal Form and Prestidigitation as having none, because both run on their own systems: teach it about them.
- [x] **5.2 Heal and Harm with 1, 2 or 3 actions.** Built on 18 November 2026 (`CFHealHarmTest`). Casting either opens the action wheel: 1 action is a touch for 1d8, 2 actions reach 30 feet and heal 1d8+8, 3 actions hit everyone in a 30-foot emanation around the caster for 1d8, at once with no click. `CFVitalEnergyEffect` heals the creatures that energy heals and damages the ones it harms with a basic Fortitude save, so Heal now hurts undead and Harm heals them (before, Heal did nothing to undead and Harm did nothing either, as undead resist void). Only a creature that is harmed rolls the save (`harmedBy` on `CFCheck`). `RestoreHitPoints` takes `voidHealing`. A creature with no player casts the 2-action version.
    - Left out: the emanation does not draw on the floor yet, and the 1-action version keeps the manipulate trait.
- [ ] **5.3 Bless and Bane as auras** that follow the caster for a minute. They are one pulse today.
- [ ] **5.4 Summon spells** (3.10). Summon Animal is in. The others are not.
- [ ] **5.5 Spells other options name and the game lacks.**
    - [x] Built on 10 December 2026 for the premade heroes (`CFIconicSpellTest`), not played yet: Caustic Blast, Divine Lance, Gouging Claw, Haunting Hymn, Spout, Rousing Splash, Infectious Enthusiasm, Dizzying Colors, Grim Tendrils, Runic Body, Ill Omen and Protector Tree. Ill Omen brought misfortune (`CFMisfortuneEffect`), and Runic Body runes on unarmed Strikes (`UnarmedPotency`, `UnarmedDice`). Protector Tree is a small tree for a minute with 10 Hit Points, where the rules make it soak blows aimed at allies beside it: that part is `TBA`. Acid Splash, the legacy cantrip Caustic Blast replaces, is still in the catalog because saved characters may have it. Each icon is an existing one recoloured.
    - Animist apparitions: Mending, Knock, Ghostly Weapon, Gentle Breeze, Safe Passage, Deja Vu, Curse of Lost Time, Telekinetic Hand, Veil of Privacy, Message, Blistering Invective, Hypercognition, Acid Grip, Aqueous Orb, Create Food, Enthrall, Hypnotize, Slashing Gust, Tailwind, Propulsive Breeze, Wall of Wind, Puff of Poison, Stupefy, Vomit Swarm, Wall of Thorns, Interposing Earth, Exploding Earth, Mist, Crashing Wave. Lurker, Shepherd, Speaker and Stalker teach nothing yet.
    - Sorcerer: illusory disguise. Bard: phantasmal minion. Heritages and ancestry feats: ghost sound.
    - Psychic: telekinetic hand, message, forbidden thought, warp step, distortion lens.
    - Walls (Wall of Wind, Wall of Thorns) and a teleport are new shapes for the effect pipeline.
- [ ] **5.6 Focus spells that are missing.** The Witch's greater and major lesson hexes, Sorcerer advanced bloodline spells, Oracle advanced revelations, domains beyond the 21 our deities have, Whispering Quiet, Ranger warden spells, Summoner link spells (3), the Champion's two-action versions.
- [ ] **5.7 Focus spells missing a part** (`Spells/Focus/focus.yml`).
    - Lay on Hands: damaging undead and the AC bonus. Touch of the Void: healing undead. Both need the undead trait read on the target.
    - Embodiment of Battle: martial training, Reactive Strike, the penalty to spells.
    - River Carving Mountains: cover against ranged attacks, difficult terrain.
    - Trickster's Mirrors: the mirrors and glass shards.
    - Devouring Dark Form: reach, grapple, the shark form.
    - Darkened Forest Form's bite: free Recall Knowledge, spitting venom.
    - Gift of the Anemos (the Step, Shove, jump and off-guard aura).
    - Crown of Prophets: the second bonus, free Seek, Recall Knowledge and its price.
    - Protect Companion's resistance, and Boost Eidolon's other evolutions.
- [ ] **5.8 Daily uses for innate spells.** A ranked spell from `CFGrantSpell` is at will (1.13).
- [ ] **5.9 Counteracting** cannot end asleep, paralyzed, sickened, darkvision, resistances, quickened or slowed, and does not suppress magic items.
- [ ] **5.10 Battle forms.** They add Strength to damage where the rules give the form's +1 only. Each animal has one attack. Frog, shark and snake, climb and swim Speeds, Athletics +9 and senses are not built. A pest's Acrobatics and Stealth +10 and Athletics -4 are not either. The caster is drawn as the animal on a stock sprite (the bull is a cow, the canine a wolf, the deer a reindeer, the pest a mouse), and the HUD shows "Animal Form: Cat". The sprite has no dead or lying state, because a form ends when the creature drops.
- [ ] **5.11 Command, Figment, Sigil.** A commanded player only sees the order. Figment has no sound mode, and no NPC reacts to it. Sigil cannot go on a creature or be hidden.
- [ ] **5.12 Slots.** Apparition spells only resolve at their own rank. A Wizard's curriculum slot is not built. The level cap stays at 5, so spells stop at rank 3.
- [ ] **5.13 Spells without a fill still pass through walls.** Line of effect is a `CFTargeting` flag that no spell turns on.

#### General and skill feats

`Feats/General/feats.yml` holds 131 feats through level 4 from Player Core, Player Core 2 and GM Core, with the site's one line summaries. `.agent/port-scripts/general_feats.py` rewrites that file from Archives of Nethys, so put fixes in the script. Of 74 feats backgrounds name, 65 match by name. 259 of 324 backgrounds grant one.

- [ ] Effects for the rest. 32 work. The first 15: Battle Medicine, Multilingual, Arcane Sense, Armor Proficiency, Canny Acumen, Diehard, Feather Step, Fleet, Hefty Hauler, Shield Block, Skill Training, Toughness, Weapon Proficiency, and Alchemical Crafting and Magical Crafting, which brewing a potion asks for. Added on 24 November 2026: Acrobatic Performer, Ancestral Paragon, Bon Mot, Cat Fall (a fall counts 10 feet shorter: `feetLess` on `CFGrantSafeFall`), Continual Recovery, Dirty Trick, Fascinating Performance, Forager, Intimidating Glare, Natural Medicine, Pet (a familiar's body), Pickpocket, Powerful Leap, Quick Jump, Quick Repair, Robust Recovery, Virtuosic Performer. `general_feats.py` keeps them in `WORKING`, with what each does here in `NOTES`. Tests: `CFGeneralFeatTest`, `CFSkillActionTest`.
    - Demoralize now takes -4 against a creature that does not understand the language the user speaks, as the rules say, which is what Intimidating Glare removes. A creature with no languages of its own, such as an animal, is not counted.
    - The 99 left mostly wait on something that is not built: social actions and NPC attitudes (about 25: Charming Liar, Glad-Hand, Group Coercion, Hobnobber, Lie to Me and the like), downtime (Bargain Hunter, Experienced Professional, Magical Shorthand), size (Titan Wrestler), swimming and mounts (Underwater Marauder, Ride, Express Rider), climbing and squeezing (Combat Climber, Rapid Mantel, Quick Squeeze), identifying magic (Quick Identification, Assured Identification, Recognize Spell), Assurance, Untrained Improvisation and Adopted Ancestry, which each touch every check or every feat list.
- [ ] First the ones other options hand out (1.1, 2.2): Intimidating Glare, Group Coercion, Ride, Combat Climber, Terrain Stalker, Quick Squeeze, Specialty Crafting, Forager, Steady Balance, Untrained Improvisation, Adopted Ancestry, Assurance, Shameless Request, Quick Disguise, Lengthy Diversion, Snare Crafting, Impressive Performance, Titan Wrestler, Hobnobber, Alchemical Crafting, Cat Fall, Pet, Bon Mot, Dirty Trick, Fascinating Performance, Pickpocket.
- [ ] Weapon Proficiency only gives martial weapons, not the advanced weapon a character already trained in martial would get. Toughness and Fleet do not show in the builder's preview.
- [ ] 119 prerequisites are still text only: familiars, class features such as Spellstrike, an innovation, a focus pool, an age.
- [ ] The 2 background feats with no match, from other books: Contract Negotiator and Ravening's Desperation.
- [ ] Three backgrounds name two feats and get both, which has not been checked against the rules (Hermean Heritor and the ones with Hefty Hauler or Diehard).

#### Left open in the pipeline

Gaps in the parts of Step 1 that are built. Take them when the system is next touched.

**Grants**

- [ ] A bonus against a trait: on attacks and AC it reads the creature's traits only, not those of the weapon or spell.

**Stances, spellshapes, reactions and auras**

- [ ] Reactions (63 feats). What is left is the list below, and the triggers under 3.4 and 3.5. `CFGrantReaction` holds a `CFReaction`: a trigger, what has to be true, and what it does. `CFReactionSystem` runs them. Built on 9 November 2026, with Nimble Dodge, Flashy Dodge, Deflect Projectile, Charmed Life, Orc Ferocity and Wounded Rage. Tests: `CFReactionTest`.
    - Reactions stay automatic and off the wheel. One only fires when it would change the outcome, so it is not wasted, and the character effectively sees the roll first. That is a deliberate change from PF2e.
    - Triggers so far: `AttackWouldHit`, `SaveWouldFail`, `SkillCheckWouldFail`, `Damaged`, `WouldDrop`, `EnemyLeftReach`, `AttackCriticallyMissed`, `CriticallyHit`, `WouldBeDamaged`, `AllyWouldBeDamaged`, `InterceptsDamage`, `ExploitedWouldDamage`, `AllyWouldBeHit`, `EnemyCastsSpell`, `AllyWouldDrop`, `Grabbed`, `Sickened`. `perDay` limits are restored by a long rest, and `cooldownSeconds` is a wait in real time.
    - `EnemyLeftReach` fires when an enemy leaves the reach circle under its own power. Walking out is PF2e's Step: it costs 1 action and does not provoke, and with no actions left it provokes anyway. It is only charged when the watcher could have answered, and one Step covers everyone left within a second. Moving about inside reach does not provoke either, because in real time that would fire on every footstep. Reactive Strike and Stand Still use it. Tests: `CFLeftReachTest`.
    - `WouldBeDamaged` and `AllyWouldBeDamaged` fire as damage is about to land, through `CFReactionSystem.AnswerDamage`, and need the enemy in the owner's aura. Each Champion cause is one of these. Tests: `CFChampionCauseTest`.
    - [ ] Causes where the rules let the enemy choose always use its refusal, as a mindless creature would: Iron Command, Glimpse of Redemption.
    - [ ] Shield Block runs before the other damage reactions in code. It waits when a reaction ranked above it could answer, but one ranked below it never gets the chance once it fires.
    - [ ] A response that moves the creature, for No Escape and Reactive Pursuit.
    - [ ] NPCs do not walk to avoid Reactive Strike. They always run.
    - [ ] Reactive Strike, Shield Block and You're Next are still flags on `CFCombatOptionsComponent`, though they take their place in the order. Reactive Shield is answered in `CFReactionSystem.AnswerAttack`, in its place.
- [ ] Auras: Bard compositions, Hampering Stance and Channeled Protection can use this when they are built (4). A choice of when to suppress the aura is not built.

**Subclasses and deities**

- [ ] Replace the placeholder names and lore when the setting is written. Domains, bonus spells, edicts and anathema are not built. A Champion's cause is not checked against the deity's holy or unholy side.

**Level-up**

- [ ] The level cap stays at 5, so spells stop at rank 3.

**Action HUD**

- [ ] Section widths are saved for the deck as a whole, not per character.
- [ ] Custom / Passives only holds the numbered hotbar. Nothing in the game is a passive toggle yet.
- [ ] The Common tab's icons are stock placeholders. Grapple, Feint, Aid and Recall Knowledge do not look like what they do.
- [ ] Throw and Stride have no button, because stock's inputs are already the whole action. Reposition and Sneak have none either.
- [x] A planned slot can be emptied: each prepared spell on the sheet's Spells tab has a ✕ button (2 December 2026). Not played yet.

**Languages**

- [ ] Not taken from Starlight: speaking one line in another language with a chat prefix, languages understood but not spoken, translators, and language on the radio.
- [ ] Radio is not translated. `EntitySpokeEvent` still carries the real words, so a radio or anything else listening to it hears them.
- [ ] Languages from a heritage or a background.

**Rest**

- Refocus takes 1 real minute and no longer follows the world clock, where it was 10 world minutes, about 2.5 real ones. Changed on 17 November 2026 at the user's request. An Inventor's innovation that breaks down is out for the same minute.

- [ ] It restores hit points, wounded, spell slots and focus. Conditions, Battle Medicine immunity and other daily limits are left alone.

#### Decided

- **A spell with options asks on the action wheel.** Decided by the user on 18 November 2026. Heal and Harm's action count, Command's order, Resist Energy's energy and the like are a `CFModeChoice` on the spell, as Force Barrage asks for its bolts. A mode can set its own `actions`, `rangeFeet` or `touch`, an `areaShape` with `areaFeet` (around the caster when `immediate`, otherwise aimed at the creature clicked), a `damageType` for effects that read it, and a `requires` that hides it from creatures without a feat.

- **Sustained spells keep themselves going.** Decided by the user on 17 November 2026. A spell with `sustained: true` on its `CFSpell` runs its effects again every 6 seconds for a minute, with no input and at no cost (`CFSustain`, `CFSustainedCasts`, the pulse in `CFSpellSystem.Update`). On the caster it runs on the caster, an emanation follows the caster, an aimed area stays where it was aimed, and a spell on one creature tries that creature again. It cannot be cast again while it runs, except one with `movesWhenRecast` (Floating Flame): casting that again moves it to the new spot for its actions and no slot, anywhere in range where the rules allow 10 feet, and it burns there from its next pulse on. Only Dispel Magic ends one early: on the caster, or on a creature carrying what the spell left, and a summoned creature counts as its spell. So far: the Animist's twelve vessel spells, Floating Flame, Laughing Fit and Summon Animal. Tests: `CFApparitionTest.ASustainedSpellRunsItselfUntilItIsDispelled`, `CFSummonTest`.
    - [ ] Spells the catalog calls Sustained that are still one cast: Bless (5.3), Calm, Forbidding Ward, Figment, Prestidigitation. Give each `sustained: true` when it is next touched, and check what repeating its effect does.

- **The lobby builds level 1, and each later level is picked in play.** Changed on 11 November 2026, from picking every level up to 5 in the lobby. When a character has the XP, the player picks the level on the character sheet's Level Up tab and accepts it.
- **Unfinished options are marked in the builder**, not hidden, so a player can see what is coming.
- **Exploration and downtime options run on the world clock** where that works. Otherwise they keep their flavour text with the word `TBA` on its own, so `TBA` can be searched for later.
- **Flying is over open sky, space tiles, chasms and holes**, and open sky is a fall into the void with a 2 second grace and Grab an Edge (2.7). Decided on 15 November 2026.
- **Swimming and climbing are `TBA`.** Swimming will be ported from another fork, because SS14 has water entities. Climb Speeds (`CFGrantClimb` with `climbSpeed`) skip the check on a CrystallEdge ladder with a `dc` (`CFLadderCheck`); a ladder with none is a trivial climb and free.
- **Z-levels are CrystallEdge's**, ported on 17 November 2026 with eshhhed's permission, which covers that code alone and asks for the credit "eshhhed". The CP14 stack of portal-linked maps is gone; our stairs, ladders and holes now sit on the CrystallEdge network, and fall damage is Player Core's. What landed and what was left out is in `zlevels.md`.
- **Deities are our own pantheon**, not Golarion's named gods. Speaking to a god is stock SS14 prayer, which sends the message to the admins, so there is no religion system to build.
- **Languages matter**, for roleplay: talk a goblin out of a fight in its own tongue. See "Languages" below.

### Step 1b: Rule systems Pathfinder has and we do not

Step 1 lists options that say `TBA`. This is the other view: whole parts of the Pathfinder 2e Remaster that are absent, from a check of the roadmap and the code on 24 November 2026. An item already listed elsewhere points at its number.

Order: cover and light first (A2, A1), because every Strike and every Stealth check reads them. Then conditions, immunities and afflictions (A8, A7, A6); Trip, the jumps and skill actions with the general and skill feats on them (B); monster abilities and more creatures (F); swimming and flying (A3, A4); spells and magic items (D, E); the level cap last (C), because everything else has to hold up at higher levels first. Size, Hero Points and mounts fit wherever the systems they touch are next open.

#### A. Rule systems missing outright

- [ ] **A1 Light and darkness.** Built on 24 November 2026 (`CFLightTest`), not played yet. `CFLightSystem` (`Content.Shared/_CF/Lighting/`) says whether a place is bright, dim or dark: the map's ambient light, or its sun by time of day, except under a roof, and every point light with a clear line, bright for the inner half of its radius and dim beyond. A creature in dim light is concealed (DC 5) from eyes with no low-light vision or darkvision, and one in darkness is hidden (DC 11) from eyes with no darkvision, attacks them as an unseen attacker, and can Hide and Sneak with no cover. The HUD's condition row says "Dim light" or "Darkness" for where the player stands. `cf.light_rules` turns it all off, and integration tests run with it off.
    - Every monster has the senses Archives of Nethys prints, on `CFSenses`, and a thrall has darkvision. The sewer ooze's motion sense is written as darkvision.
    - Bright Fetchling (dim, 5 feet), Ancient Scale Azarketi (dim, 10 feet) and Luminous Sprite (as a torch) shed light through `!type:CFGrantLight`. None can put it out yet.
    - Our changes from the rules: night outdoors is dim light, never darkness. Since 14 December 2026 it is drawn so too: every CF light cycle keeps moonlight at midnight (`CFLightSystem.Moonlight`, 0.5 where stock has 0), because a level drawn below at night was pitch black to eyes without darkvision. Not played yet: whether 0.5 is enough, or too bright. A light's bright half and dim half come from the radius the lamp was given in YAML, not from the item's printed feet. Darkness does not go into `CFStealthSystem.Detection`, so aim assist, reactions and the AI's sight still find a creature in the dark: GOAP mobs attack into darkness and roll the flat check.
    - Left out: an animal companion and an eidolon without the Expanded Senses feat have no senses of their own. A creature with low-light vision that drinks a Darkvision Elixir gets nothing from it (`ApplyDarkvision` only notes one for a creature with no night vision at all). Helping an ally who stands in the dark rolls the flat check too, touch included. Light does not pass between z-levels. Shadow Blending, Shroud of Night's dimmer light and the darkness half of 1.9 still say `TBA`. The `Light` influence layer for the AI (Step 5, 6c) can read `LevelAt` and is not built.
- [ ] **A2 Cover.** Built on 24 November 2026 (`CFCoverTest`), not played yet. `CFCoverSystem` (`Content.Shared/_CF/Cover/`) took over the three sight lines Hide and Sneak used: a corner is standard cover, a whole wall greater cover, and a living creature on the line between attacker and target is lesser cover. Strikes and spell attacks add +1, +2 or +4 circumstance to AC, which does not add to a raised shield. A Reflex save against an area gets +2 or +4 from where the area starts. Take Cover is a basic action on the Common tab.
    - Our changes from the rules: cover is three sight lines per attack, not grid corners. Take Cover ends on leaving the spot or on an attack roll, where the rules end it on any move, and with no cover and not prone it is refused, where the rules give standard cover beside a suitable feature. A Strike that ignores concealment (Hunter's Aim) also ignores lesser cover: that is from the Ranger note in 4 and has not been checked against Player Core.
    - Left out: areas drawn with `CFAreaFill` or `CFBreathGas` give no Reflex bonus, since they already stop at walls. Objects get no cover. Tables and other low things count as walls do. GOAP does not look for cover or Take Cover. No sign on the HUD that cover counted.
    - [ ] Options that name cover and still say `TBA`: Phalanx Formation, River Carving Mountains, Take Cover in forest for Woodland Elf and Woodstalker Lizardfolk, the Take Cover half of the Gunslinger's reloads, cover's Reflex and Stealth bonus for the tower shield's Take Cover.
- [ ] **A3 Swimming and water** (1.3, 3.22). No swim Speed, breathing water or underwater rules. To be ported.
- [ ] **A4 Flying** (2.7). No fly Speed or `Flying` trait.
- [ ] **A5 Size.** Stored and unused: no reach, no space, no limit on Shove, Grapple or Trip, no bigger body.
- [ ] **A6 Afflictions** (1.17). Poisons and diseases built on 24 November 2026 (`CFConditionRulesTest`), not played yet. A `cfAffliction` can run in rounds (`seconds` per stage, `onsetSeconds`, `maxSeconds`) as well as on the world clock, a creature immune to its trait never gets it, and while one runs the creature has the Poisoned or Diseased condition, which the HUD shows with the stage. A monster carries one on its Strikes through `CFStrikeRider`: the hunting spider's venom (DC 16, 6 rounds at most, three stages) and the giant rat's putrid plague (DC 14). `CFAfflictionSystem.Cure` and `!type:CFCureAfflictionEffect` end them.
    - Our changes from the rules: putrid plague stops at stage 3. Stage 4 (unconscious for a day) and stage 5 (dead) are left out, because a day is a whole round here. Its first stage is 2 and a half hours, where the rules roll 1d4.
    - [ ] Nothing cures one yet: Treat Poison, Treat Disease, and the spells and items that should call `Cure`. The virulent trait. Curses. Poison a player puts on a weapon (the Toxicologist, Poison Weapon), and poisons as items. The dragon's poisoned jaws. Sickened from the plague can still run out on its own timer, where the rules hold it until the disease is cured.
- [ ] **A7 Immunities and weaknesses on monsters.** Immunities built on 24 November 2026 (`CFConditionRulesTest`). `CFConditionImmunity` now also has `traits` (an effect with one of them does nothing, and shows "Immune"), `criticalHits` (a critical hit deals a hit's damage; what else the critical hit does still happens on a Strike) and `precision`. The sewer ooze, the skeleton guard and the dragon have what Archives of Nethys prints. The other creatures print none.
    - Left out: a spell attack that crits a creature immune to critical hits is treated as a plain hit, effects and all. Immunity to a trait reads the source's traits, so a spell must list them on its `cfSpell`. Immunity to healing, to nonlethal attacks and to object-only immunities are not built.
    - [ ] Weaknesses: no monster in the game prints one yet, and Recall Knowledge still tells only level, weakest save and AC.
- [ ] **A8 Conditions.** Confused, controlled, fleeing, restrained, slowed and quickened built on 24 November 2026 (`CFConditionRulesTest`), not played yet. Decided by the user the same day: a player keeps the body in all of them, and the rules restrict it.
    - Slowed takes its value off the 3 actions, and quickened adds one (`CFConditionSystem.RefreshMaxActions`, which also keeps an action cap). Slow has the remaster's degrees, Haste gives quickened, and Slow lost the Incapacitation trait it should not have had.
    - Restrained: immobilized, off-guard, and no Strikes, spells or activities. A critical Grapple now restrains for as long as the grab holds, which closes that known gap.
    - Fleeing: no Strikes, spells or activities, only movement. A GOAP mob is forced into `StayAlive` and runs from the source. Fear's critical failure gives it for 6 seconds, and Fear now has the remaster's frightened 1, 2 and 3.
    - Confused: off-guard, no reactions, and it can harm anyone. A GOAP mob then goes for whoever is nearest, and a melee Strike lands on a random creature in reach. Each time it is damaged, a DC 11 flat check ends it.
    - Controlled: the creature stands where its controller stands for `CanHarm` and `GetAlliance` (`CFFactionSystem.Side`), so a monster fights its old side and a player's attacks only land on their own friends.
    - Our changes from the rules: quickened's extra action can be spent on anything. A fleeing player is not made to run, and may walk toward what it flees. A confused creature's ranged Strikes and spells go where they are aimed, and it is not made to attack. A controlled player is trusted to play it. Nothing gives a new save each turn to end confusion.
    - [ ] Nothing in the game confuses or controls yet: Confusion and Dominate are rank 4 and above, so the options that named them (No! No! I Created You!, End It!'s fleeing, Panic the Dead's fleeing) still say what they said. Move those to the new conditions when next touched.
    - [ ] Still missing: petrified, stunned with a duration, retching to end sickened, and a restrained creature using Escape as its only attack action (it can Escape, as a grabbed one can).
- [ ] **A9 Hero Points.**
- [ ] **A10 Mounts** (3.9).

#### B. Actions everyone has

- [x] Trip, High Jump and Long Jump, built on 24 November 2026 (`CFManeuverTest`), not played yet. They have keys and no buttons: L trips the enemy being aimed at, J is Long Jump and Shift+J High Jump, all rebindable under Options, Controls, CarpFinder. A weapon with the trip trait also Trips on right-click. The rule that three Shoves knock prone is gone, as the user decided.
    - Our changes from the rules: a Long Jump does not name its distance first: the roll sets it, 5 feet per 5 rolled, up to Speed and never less than a Leap. Neither jump asks for the 10 foot Stride. A High Jump clears 5 feet (8 on a critical success) and lands a tile on, and there is nothing in the world yet that 5 feet up reaches, so it is mostly for show.
    - [ ] Options that waited for Trip and still say `TBA`: Topple the Titans, Wolf Stance's trip, the wolf's Knockdown, Flurry of Maneuvers, living hair's trip. Trip does not count toward the multiple attack penalty, as no maneuver does (Step 4).
- [ ] Skill actions (1.16, 3.19, 3.20). The user chose the hands-on and wilderness ones on 24 November 2026, as right-click verbs (`CFSkillActionSystem`, `CFSkillActionTest`). Not played yet.
    - [x] Steal: Thievery against Perception DC at -5, 1 action, taking what is in one of the target's pockets. Only on a creature the thief could harm, so never a party member. A failure is seen by the target, a critical failure by everyone.
    - [x] Perform: 1 action against the DC for the performer's level. It only shows how it went.
    - [x] Subsist: 12 seconds, Survival against DC 15, a ration on a success and two on a critical success, fatigued on a critical failure, once per 15 minutes. The rules take a day.
    - [x] Track: 3 seconds, trained Survival against DC 15. A success shows the scent trails for a minute, five on a critical success, as the Scent sense does. Cover Tracks: half Speed and no trail laid.
    - [x] Treat Poison (1 action) and Treat Disease (12 seconds, where the rules take 8 hours): trained Medicine and a healer's toolkit in hand, against the affliction's DC, for +2 or +4 to the patient's next save, or -2 on a critical failure.
    - [x] Repair: 12 seconds, Crafting against the item's DC, on a damaged shield. It asks for no repair kit. The rules take 10 minutes.
    - Left out of that set: Palm an Object, because nothing in the game watches what a creature picks up. Command an Animal, because every animal is either a companion, which already obeys pointing, or hostile, which the rules make an automatic failure. Steal takes a wallet whole. Track's DC is always 15, and it does not single out one creature's trail.
    - [ ] Not chosen, and still to decide: the social ones against NPCs (Make an Impression, Request, Coerce, Lie, Sense Motive), which need NPC attitudes first, and the downtime ones (Earn Income, Gather Information, Decipher Writing, Learn a Spell, Identify Magic). Balance, Squeeze and Impersonate have nothing to act on.
- [ ] Decide for each, since most mean nothing in real time: Ready, Delay, Point Out, Avert Gaze, Arrest a Fall.
- [ ] Identify Magic, built on 10 December 2026 (`CFIdentifyTest`), not played yet. The Identify Magic icon in a magic item's examine text: 3 actions where the rules take 10 minutes (the user's homebrew), a secret check with the best trained of Arcana, Nature, Occultism and Religion against the item's level and rarity DC. Until a character identifies a kind of item, an uncommon or rare one reads "some sort of potion" or "a magic item of some sort"; common ones keep their description. Healing, runes and striking dice only show once identified. A failure waits for a long rest, and a critical failure believes it is another item of the same sort, which reads just like the truth.
    - Our choices: knowing one item is knowing its kind (the prototype and its runes). Another tradition's magic is 5 harder. A runed item's level is its highest rune's.
    - Left out: the item's name still shows (an invisibility potion is called one), Identify Alchemy, curses, Quick Identification, Assured Identification, the Seer Elf's bonus, and anything magical that is not an item (a lamp, a spell in progress).
- Maneuvers and the multiple attack penalty are under Step 4.

#### C. Character building

- [ ] Levels 6 to 20. The cap is 5, so spells stop at rank 3 and master and legendary ranks do not exist.
- [ ] Archetypes and multiclass dedications. The Free Archetype variant is built (2 December 2026, `CFArchetypeTest`): an archetype feat slot at levels 2 and 4 (`cf.free_archetype`, on by default), picked on the Level Up tab, and four multiclass dedications with their level 4 feats: Fighter, Wizard, Sorcerer and Witch. Not played yet.
    - A dedication that casts adds a casting entry beside the class's own, with its own tradition, attribute and slots (`CFCastingEntry`). The spellbook was split for it the same day, and class state moved to components of its own: see "A way of casting from spell slots" in `Projectinstructions.md`.
    - Our changes from the rules: a Wizard dedication picks two cantrips, where the rules give a spellbook of four with two prepared each day, and a Witch dedication picks two where the rules prepare one a day. Fighter Resiliency is a flat 6 Hit Points, the number below level 6.
    - Left out: the class feat slots at 2 and 4 do not take archetype feats, which the rules allow. The sheet's Spells tab and Preparation window only show the main entry, so a caster with an archetype's prepared entry as well keeps what it picked at level 4 and cannot plan it again (`CFPlanPreparationEvent.Entry` and the server already take an entry). The same spell known in two entries is one action, cast from the first. A rank per entry for spell attacks and DCs (everyone is trained up to level 5). "A skill of your choice" when the dedication's skill is already trained. Fighter Resiliency does not check the class's Hit Points. The Aberrant and Undead bloodlines have no bloodline spell for Basic Bloodline Spell. Retraining an archetype away: `CFSpellbookSystem.RemoveEntry` is there for it.
    - [ ] The other 23 class dedications, and archetypes that are not classes (Medic, Sentinel and the like). Each is data now: an `archetype` and its feats.
- [ ] Kineticist, the one class left out.
- [ ] Rarity and access (2.3), and retraining.
- General and skill feats, ancestry feats, heritages and lineage feats are under Step 1.

#### D. Magic

- [ ] The catalog has 65 spells of several hundred through rank 3 (5.5 lists the ones options name).
- [ ] Shapes the pipeline cannot do: walls, teleports, illusions an NPC reacts to. Auras that follow the caster and line of effect are 5.3 and 5.13.
- [ ] Rituals. Identifying magic and learning a spell into a spellbook.
- Scrolls, wands, staves and talismans are 3.18. Innate spells per day are 5.8, counteracting 5.9.

#### E. Items

- [ ] Worn and held magic items, and investing with its limit of 10. Only runes exist.
- [ ] Precious materials (cold iron, silver, adamantine) and the weaknesses they set off.
- [ ] More alchemy: mutagens, poisons, alchemical tools, higher grades, an Alchemist's daily infused items.
- [ ] Weapons that are missing: khopesh, mambele, advanced weapons, anything with the monk trait, combination and capacity firearms.
- [ ] Adventuring gear with rules: rope, climbing kit, crowbar, caltrops.
- [ ] Treasure by level. Snares are 2.9.

#### F. Monsters

- [ ] Monsters, planned with the user on 24 November 2026 in four chunks: shared abilities, then undead and beasts, then the monstrous ones on CP14 and Crystall Edge sprites, then humanoid foes with casters.
    - [x] Chunk 1, shared abilities, built on 24 November 2026 (`CFMonsterAttackTest`), not played yet. `CFMonsterAttacks` gives a monster several melee Strikes with their own printed numbers; with no player in the body `CFMonsterAttackSystem` uses the first with no multiple attack penalty and the best of the rest after, and a player switches from its own right-click menu. An attack can list Grab, Knockdown or Push, which the monster spends an action on after a hit (`CFManeuverSystem.FollowUp`), and effects of its own on a hit. Also: resistance to all damage with exceptions, fast healing that some damage types stop, conditions a creature has by nature, and elite and weak (`CFAdjustment`, and `adjustment` on a `CFEncounterSpawner`).
    - Upgraded with them: the wolf's Knockdown, the grizzly bear's claw and Grab, the velociraptor's talon, the sewer ooze's extra acid, and the dragon's claw, tail and horn.
    - Our changes from the rules: a Grab from a follow-up holds 6 seconds, the monster's next turn, with no need to keep hold. A player in a monster's body gets no automatic follow-up and uses the usual inputs. Elite and weak do not change fixed DCs.
    - [x] Ranged attacks, built on 24 November 2026 (`CFMonsterShotTest`), not played yet. A monster's ranged attack is an action on the effect pipeline (`CFActMonsterShotBase`), so it can deal damage, or none. The hunting spider's web is the first: +7 to hit, and a creature it hits is stuck under a web until it Escapes against DC 17 (`CFStickEffect`, `CFStickyHold`). The AI throws it through its Breathe step at a target out of reach that is not already held. A player in the body has it on the hotbar.
    - Our changes from the rules: the web reaches 60 feet with no range increment penalty. A stuck creature counts as grabbed by the web for Escape and the HUD, without being off-guard. The web goes when the creature gets out, and after 5 minutes whatever happens.
    - [x] Reach, built on 24 November 2026 (`CFMonsterAttackTest`, `CFMonsterShotTest`), not played yet. Each monster attack has its own reach (the `Reach` trait's 10 feet, or `reachFeet`): the body's swing range follows the chosen attack, and the AI takes the best attack that reaches its target, so the dragon's tail lashes at what its jaws cannot get to. The giant frog's tongue is an action with 15 feet of reach and no damage (`CFActTongue`): a hit is Tongue Grab, a leash of 15 feet with Escape DC 16 (`CFTetherEffect`). A creature on a leash is grabbed, so off-guard, and can still move. A player who pulls against the leash tries to Escape for an action.
    - Our changes from the rules: the leash draws a creature back when something else moves it past 15 feet. A creature with no player tries to Escape every 6 seconds, as from any grab.
    - Left out: severing the tongue (AC 13, 2 slashing damage) and cutting or burning a web, since nothing gives either Hit Points yet. A monster's threatened area for flanking and reactions is still the body's own reach, not the longest attack's. Mauler, charges and rushes, regeneration's "cannot die while active".
    - [x] Chunk 2, undead and beasts, built on 24 November 2026, not played yet. Twelve monsters with Monster Core's numbers, fetched with `.agent/port-scripts/monster_stats.py`: zombie shambler (-1), plague zombie (1, zombie rot), ghoul stalker (1), skeletal champion (2), bone hound (2), shadow (4), giant bat (2), viper (-1), giant viper (2), giant monitor lizard (2), dire wolf (3) and giant tarantula (6, Hair Barrage). Four new venoms and zombie rot are in `Afflictions/monsters.yml`. Encounters: `ZombiePack`, `GhoulAndItsDead`, `SkeletalPatrol`, `DireWolfPack`, `ViperNest`. `CFMonsterTest`, `CFCreatureTest` and `CFMonsterGhostRoleTest` cover them.
    - Stand-ins, each noted in its file: the bone hound has the Skeletal Horse's numbers, since Monster Core has no skeletal hound. The ghoul and both zombies share CP14's one zombie sprite, a front view with no lying state, tinted. The dire wolf is the wolf's sprite, larger. The shadow's sprite has no dead state.
    - Our changes from the rules: the shadow's touch leaves enfeebled 1 for a minute in place of Steal Shadow. The dire wolf always knocks down, where it may choose Grab. Hair Barrage has a one round recharge. Zombie rot stops at stage 4.
    - Left out: the giant centipede (no art) and the black bear (it is only in the legacy Bestiary 2). No monster flies, burrows, climbs or swims. Zombie Bite, the ghoul's Consume Flesh, Ghoul Whispers and Swift Leap, the viper's Coil, Lurching Charge, Worry, the shadow's light vulnerability and doubled resistance to non-magical damage.
    - [ ] Chunk 3: hydra, werewolf, ore crab, the mole, fungus creatures, slimes, and the other CP14 monster sprites, each on the nearest Monster Core stat block.
    - [ ] Chunk 4: orcs, goblin commando, hobgoblin archer, kobold scout, bandits, and the casters (goblin pyro, war chanter, kobold cavern mage), which need a `Cast` step for the AI.
- [ ] Monsters that cast spells (`goap-weights.md`). The casting itself is built (6q chunk 5); no monster has spells to cast yet.
- [ ] Elite and weak adjustments, and an encounter budget by party level.
- [ ] Swarms and troops. Complex hazards and haunts are under Later.

#### G. Modes of play

- [ ] Exploration activities. Seek and trap noticing already run by themselves, so decide what is left of Search, Scout, Avoid Notice and Defend.
- [ ] Downtime: Earn Income, crafting over days, retraining.
- [ ] NPC attitudes and the influence rules. The kobold tribe's parley is the only piece.

### Loose ends from finished work

What was left open when each of these was built. The finished parts are in `roadmapold.md` under the same names.

#### UI themes and the options menu

Ported from Starlight on 9 December 2026 (`CFStyleThemeTest`), not played yet. Seventeen colour themes: Starlight's sixteen and our own Hearthwood (dark wood, brass and parchment), the default. An accent and a second accent can be set by hand. The options menu has a sidebar, its options in cards, and an Interface tab with the theme, the HUD theme and layout, chat opacity and the separated chat's width. Chat fades over any theme, its text staying solid, on the separated screen as well. The separated chat is exactly as wide as the setting (300 to 900, default 610, the width the top bar needs on one row); narrower, the top bar wraps. Fixed on 9 December 2026 after the first play, where neither worked (`CFSeparatedChatTest`). The CF HUD's frames and backdrops follow the theme; hit points, conditions and the deck's tab colours do not.

- Left out: pinned windows, key badges on the top bar, and every option for a Starlight system we do not have.
- Pop-out windows and the colour picker, 9 December 2026 (`CFLobbyTest.TheWindowPopsOutToTheDesktopAndComesBack`, `CFColorPickerTest`), not played yet. The character setup window has a pop out button that moves the editor into a desktop window (`CFPopOutWindow`). The Body tab edits colours with Starlight's picker (`CFColorPicker`). Our change from Starlight: its grid is the session's recent colours, filled as pickers are used; ours holds only what the player saves, and keeps it between sessions (`ui.color_picker_saved`). Left out: Starlight's `FancyWindow` pop-out base, and the picker on the Interface tab's accent colours, which keep the stock sliders.
- Character setup on small screens, 9 December 2026 (`CFSmallScreenTest`), not played yet: a narrower character list that hides behind a Characters button, a shorter header, and a window that fills a screen it would not fit on. Tested to fit 1280 by 800, and 1024 by 640 with the list hidden.
- The in-game character window and the merchant's shop window on small screens, 9 December 2026 (`CFSmallScreenSheetTest`), not played yet: they open at 980 by 720 and 980 by 680 as before, can now be made as small as 760 by 520, and shrink to the screen when it is smaller (`CFWindowFit`). Every tab of the character window, the Level Up tab at levels 2 to 5 included, is tested to fit 1280 by 800 and 1024 by 640. Nothing in them had to change: only the windows' minimum size was in the way.
- [ ] `CFLevelUpTest.ACasterFillsTheSlotsItsLevelBrings` failed once in a run with other level-up tests, 9 December 2026, and passed alone: two tests wrote the same level up report file at once (`The process cannot access the file`). Not looked into.
- The lobby in Starlight's layout, 9 December 2026 (`CFLobbyTest`), not played yet: translucent cards over the lobby art at a lobby opacity setting, no grey box behind the chat, a chat column dragged wider by its edge and folded by its header, and the character card with the sprite, name, ancestry, class and level. Customize opens character setup in a window with a maximize button. Left out: Starlight's job priority columns and window, the antagonist checkbox, and its server hub.
- The character editor in Starlight's style, 9 December 2026 (`CFLobbyTest`, `CFBodyEditorBackendTest`, `CFBodySizeTest`), not played yet. An Appearance tab of name, age, sex, pronouns and size; a Body tab with a clickable layered body, marking cards and colours, opening on the Body Sprite cards in place of the old Sprite list; Height and Weight sliders kept within the PF2e size, and a body drawn at that size in game and in the lobby preview. Left out: glowing markings, its cybernetics section, and a size that changes reach or space.
- The editor's expand button, 10 December 2026 (`CFLobbyTest.TheExpandButtonGivesTheTabsTheWholeWindow`), at a player's request: a button left of the tab row hides the header, the ABCJ panel and the character list, so Appearance, Body, Shop, Weapons, Defense, Gear, Spells and Pets fill the window. Save, Reset and ••• move to the right end of the tab row while it is on. The Appearance tab draws the body as large as the Body tab does, with the rotate arrows and Show clothes (`CFLobbyTest.TheAppearanceTabShowsTheBodyLarge`).
- Clothes, eyes and harpy wings on the imported bodies, 9 December 2026 (`CFDisplacementTest`), not played yet. Every body that is not a Crystall Edge one bends CP14 clothes with maps made for that art by `displacements.py` (the forks' maps were for stock clothes, so Rodentia's shoes were one row and the kobold had none). Eyes moved into the head on six bodies. Harpies have DeltaV's wings, ears, tails and feathers. Left out: Diona uses the human maps, so its vines are not followed, and a few shoulder pixels show through on the shadekin.
- [ ] Next (step 4 of the plan): Starlight's lighting and screen effects (tonemap, bloom, vignette, light bounce, colour grading, graphics presets), with the post-processing run once on the top z-level pass.

#### Encounter budgets and quest fights, 19 December 2026

Fixed at the user's request, after players died to quest fights that were too hard, not built, tested or played yet. GM Core's tables (`CFEncounterRules`): Trivial is new, and Low adds 15 a character, not 20. An ordinary room takes creatures up to party level + 2; + 3 and + 4 only in a severe or extreme encounter. Only the deepest room may be severe or extreme: the hardest threat of a site's list goes there, also in a village whose cellars used to take it, and any other is lowered to moderate. A party of 1 or 2 whose pool has nothing at or below its level gets weak creatures. Quests (the user's main complaint): a kill quest's quarry, an objective's ambush and each defense wave are now fitted to the quest's tier (minor low, moderate moderate, major severe) for the party of whoever sets course, wakes the objective or the ward. Weak first, then an ambush or wave loses its costliest creatures, and a wave counts the raiders still standing. A quarry, which must all appear, is set out 14 tiles apart when it is too much even weak. Quarries and objectives that wake a fight stand 18 to 60 steps from the deepest point, out of sight of its encounter.

- The user's choices: party size is the party's members, as `CFExperienceSystem.Party` counts them, wherever they are; the planet's ring levels stay as they are, and the castle's planet keeps its floors one level harder each (a voyage's floors were paced later the same day); weak creatures for small parties.
- Our choices: a trivial encounter carries a low one's treasure (GM Core gives none for it). A creature with no combat stats costs nothing. A wave can come empty, and then says nothing.
- Built on 19 December 2026 (Tools), and the three quest test classes pass (`CFQuestAdventureTest`, `CFQuestChargeTest`, `CFQuestVoyageTest`, 11 of 11). `CFQuestChargeTest`'s ward now raids with a test-only raider of fixed level, since a solo level 1 character's moderate wave is 20 XP.
- [ ] Every Adventurer starts in the `Adventurers` party, so a crew of 4 from a server of 10 builds for 10. A crew that forms its own party in the party menu gets the right size.
- [ ] Left out: the fixed groups of `CFEncounterSpawner` (`GhoulAndItsDead`, `SkeletalPatrol`) on hand-made maps have no budget.
- Voyage pacing, the same day, also not built, tested or played. The cause of the reported room (two ghouls and four skeleton guards against a level 1 party of four) was a voyage crypt building each floor one level higher, with the site's whole list, for a party of four: floor 3 of a level 1 crypt was planned for level 3, where those six cost 80 XP, and against the real party they cost 160. Now a voyage's floors are one descent at the adventure's level for the crew's size, each room's budget on a curve to the core (`CFEncounterPacing`): severe at a standard dungeon's core, extreme in a mega dungeon's lair (the dragon, elite or not at random, and an escort). A quarter of each floor's rooms before its last are quiet: a trap and the treasure. Nothing above party level + 2 at party level 2 or lower. The user's choices: only voyage adventures, quiet rooms for breathing room, and the boss mixed elite and plain. Floor counts unchanged.
    - Our choices: the curve's numbers round to 5; a quiet room keeps its treasure and gets a trap only if the site has one that fits; the boss's escort stands round it from the start, where the boss waits for a player; the pacing is a switch the navigator turns on, so tests that build sites keep the old lists.

#### False encumbrance, and no slowdown from being hurt, 17 December 2026

Fixed at the user's request (`CFEncumbranceTest`, `CFPremadeHeroSpawnTest`), not played yet. Wielding a two-handed weapon, or pulling something, counted 3 Bulk more: stock's hand placeholder (`VirtualItem`) is size `Ginormous` and got its Bulk from that. A quiver and a bolt case counted 3 Bulk each for the same reason, so five premade heroes set out encumbered, and so did a bucket, the farm fork, the mop, the kobold pack and saddlebags. The placeholder counts nothing now and each of those has a `CFBulk`. Stock's slowdown from damage (70% speed at 60 damage, 50% at 80) is off for every creature: `CFSlowOnDamageSystem`.

- What was already right and is now tested: encumbered above 5 + Strength, no pickup above 10 + Strength, ten light items to 1 Bulk rounded down, and held, worn and stowed counted once.
- Our choices: the quiver, bolt case and round pouch are light and their ammunition negligible, which is Player Core's "10 arrows, L". Pathfinder has no bucket, farm fork or mop: the bucket is light and the two long tools 1 Bulk. The slowdown is off for monsters and stock mobs too.
- [ ] Still not Player Core: coins weigh nothing (1,000 are 1 Bulk), a stack counts as one item whatever its count, loose arrows weigh nothing however many, and a worn backpack does not make its first 2 Bulk free. A stock item of size `Ginormous` with no `CFBulk` still counts 3 Bulk.

#### Cosmetic pieces and Hanz's leather armor, 15 December 2026

Built at the user's request (`CFModularTest`, `CFWorkbenchWindowTest`), not played yet. Hanz (hanz5579) drew new leather armor (CC-BY-SA-3.0, `Textures/_CF/Clothing/OuterClothing/LeatherArmor/`), which replaces the bomber jacket sprite on `CFLeatherArmor`; padded armor is unchanged. Its bracers, sleeves, straps, pants and skirt are cosmetic pieces chosen free at the sewing bench, in the workbench window's new Customize tab. The user's decisions: pieces change no number (stats stay with the armor and its runes), and they are a free choice, not items. The window's recipe list no longer resizes when a recipe is picked.

- Left out: no weapon has slots. CP14's guard, grip and inlay art was drawn at an angle for CP14's deleted modular blades and does not line up with our weapons. The slots (`Guard`, `Grip`, `Inlay`) wait for art drawn for our sprites.
- [ ] Later: the same pieces in the lobby shop, and materials and Battlezoo parts (which would change numbers, so they need a design of their own).

#### The workbench window as a picture of the bench, 15 December 2026

Built at the user's request, after Pathfinder: Kingmaker's crafting screen (`CFWorkbenchWindowTest`, `CFCraftingTest.EntriesSayWhichMaterialsAreThere`), not played yet. The Craft tab is three columns: recipes (icon, name, DC) in a list of fixed width, the bench drawn in the middle with the chosen recipe's materials in slots (full when they lie on the bench, dimmed when not) and the result where the station makes it, and an inspector with the description, materials, DC and Craft. Along the bottom, what lies on the bench. A bar fills while the craft runs. The anvil has three places and a hammer, the sewing bench a mat with four corners round the result, every other bench a plain grid (`CFCraftStations`, `Content.Client/_CF/Crafting/Stations/`). The user's rule: no new art. The frames are Starlight's Industrial and World Machine window textures (CC-BY-SA-3.0, `_Starlight/Interface/attributions.yml`), unmodified, styled by `CFCraftingSheetlet`.

- [ ] Later: tanner, cooking and furnace views, after these two have been seen in game.

#### Paperwork and quest contracts, 15 December 2026

Built at the user's request (`CFPaperCheckTest`, `CFQuestBoardTest`, the quest tests), not played yet. Paper takes Starlight's paperwork tags, done our way: `[check]` a box a reader ticks or crosses, `[form]` a blank to write a line in, `[signature]` signed with the character's name, `[datetime]` the world clock's day and hour, and `[tick]` a box the game fills in. A click sends only which tag it was, so reading a paper is never a way to rewrite it. A quest's paper is now a contract in the user's layout: gold title, issued date, a blank for the adventurer, the briefing, objectives that tick themselves with how far along each is, field notes to fill in, the reward, a signature line and the board's seal. The user's rule: a finished quest is not paid until its contract is signed and handed in at the board. That now holds for kill and adventure quests too, which paid where they were done before.

- Our choices: anyone of the company may sign, and whoever hands it in is paid. The board keeps the contract; other copies are sealed. A lost contract is printed again from the board. Ticking a box or writing a blank needs no pen. The date is the round's day and hour, dawn at 06:00.
- [ ] Left out: Starlight's dot-matrix and meta tags, custom signatures, and stamping clearing unfilled tags.

#### The guidebook, 15 December 2026

Built at the user's request (`CFGuidebookTest`, `CFGuideEmbedTest`), not played yet past the first eight tasks. A guidebook of our own, nested like Starlight's: New player, Character creation, Playing, Magic, Crafting, World and Credits, with lists drawn from the prototypes (ancestries on their own bodies and dressed, heritages, backgrounds, classes, deities, spells, recipes, dishes) and pages in our own words from the Remaster. The server's rules gained a medium roleplay section. See "The guidebook" in `codebase.md`; design `docs/superpowers/specs/2026-12-15-cf-guidebook-design.md`.

- [x] The ORC attribution now has every book's full line, copied from the Archives of Nethys licences page, and Credits has a page per licence (ORC, SRD 5.2, OGL, MIT, non-commercial art). Background names, hero names and stories, and a few lines that named Golarion were made our own the same day (ids kept, as they are stored).
- [ ] Battlezoo Bestiary: our line says © 2022 Roll For Combat, LLC, and Archives of Nethys has © 2021 Skyscraper Studios Inc. (authors Stephen Glicker, Patrick Renie and Mark Seifter). Check which edition the harvest values come from and under which licence.
- [ ] Keep Kris's permission (trade goods) and eshhhed's (z-levels) in writing.
- [ ] Left out: art for class cards (the class icons are action icons), the 111 stock entities whose help names deleted guides (the button skips them), and a list of monsters.

#### Crystall Edge art, 13 December 2026

Done at the user's request (`CFNewArtTest`), not played yet. The CE wall and window sheets copied into `_CF` had CP14's corner numbering and were swapped. Cave stone, its coal, gold, iron and strong veins, dirt, snow, leaf, the three wooden walls (birch is `light`, spruce `dark`), the old stone brick wall, the wooden and stone windows and frames, the ice block, and the snow and ice tiles now use them. Most of these are the same art as before; the snow wall, windows, frames and tiles are new art. Added: brown brick, decorated wooden and autumn leaf walls, a gem vein, rich iron, gold, coal, gem and crystal veins (`Ore/core_*`), green and purple stone windows, a thin iron window and door, and eleven edge fences and gates. Design: `docs/superpowers/specs/2026-12-13-cf-art-registration-design.md`.

- [ ] Left out: the diagonal stone brick wall (needs diagonal physics), a silver vein (no silver ore item), recipes for anything new, and the old smoothing fences on CE art (the castle is mapped with them). Birch and spruce wall frames now share one frame sheet. Broken windows keep CP14 art. The new pieces are in no generator yet: that is parts 2 to 4 (crypts three floors down, three-layer forests, the endless planet), each to be designed.

#### Game states that fit, 17 December 2026

Fixed at the user's request, in content alone since the engine is frozen (`CFPlanetStateSizeTest`, `CFPlanetUnloadTest`, `CFPlanetBelowTest.CloudClosesTheViewTwoLevelsDown`), not played yet. After the merge of engine v299 a server ran well until players explored, then printed `Failed to send message ... MsgState ... Dropped` without end and those clients froze. The engine now sends game states unreliably, at most about 87 KB each, and a client whose state does not fit never gets another. The planet's levels were single grids of 100 KB and more, and seven levels below were sent to everyone. See "Game states have a size limit" in `ss14rules.md`.

- The levels above a planet's ground are cut into 64-tile cells, a grid each (about 9 KB at most). The ground is handed to every client while empty, so it only ever arrives chunk by chunk, and its tiles lost a random byte stock's biome code put on each (81 KB to 31 KB for the four regions under the castle). A tree's crown no longer roofs the ground under it, since a roof is sent whole on every change: the ground under a tree is lit as the meadow is, and the crown still keeps the rain off.
- Two levels below are sent and drawn, where it was seven, and cloud (in the sky) or mist (under ground) closes the view under them. The user's choice: the ground need not show from the castle, but two levels down must, with cloud under that.
- A region of the castle's planet a player has set foot in stays for the round, with what was built and left there (the user's decision, 17 December 2026, for their players). One that was only flown over, and that no player, body, companion or airship has been within 96 tiles of for 2 minutes, is taken away and built again from its seed on return. The user's choice over cutting the ground into grids. Replaced on 19 December 2026: only regions players changed stay (see the item on optimising the maps for joining).
- Our choices: the cell size, the 20 KB and 60 KB budgets, the 96 tiles and 2 minutes, that the regions under the castle never go, no shade under trees, and that standing on the planet is what counts as setting foot in a region, not being aboard an airship over it.
- Left out: a voyage's world is not unloaded (it is bounded and deleted whole). Planet ground is drawn with one variant a tile kind, as it always was: stock's bug had hidden the variants, and giving them back costs about as much again. `net.mtu` was left at 700. The castle island's own grids were not measured.
- Tried on 17 December 2026 with a server and one client driven by a script: off the island, across about 16 regions on the ground. No dropped state and no forced one, where the same drive had 2,197 drops before. The largest state was 310 KB before compression, half of it roofs; the crowns' roofs were taken out after that run, and it was not run again.
- The hills' roofs were thinned the same day (`CFZLevelRoofCastTest`, `CFPlanetStateSizeTest`), not played yet: no roof is cast on a tile a wall stands on, since a wall is a roof already, and one is cast when the wall is dug out under a floor above. The ground's roof went from about 750 to about 350 bytes a region, compressed.
- [ ] The ground's roof still grows with every region loaded (about 0.35 KB a region, compressed) and is sent whole on each change. Only ground that was flown over is unloaded, so the regions players walk in add up over a round: past roughly 150 to 200 of them the roof alone would be too much. What is left in it is open ground inside hills and the roofs caves and crypts lay over themselves, walls included (about a fifth of the bits where every region has a site). If rounds get there, stop sites roofing their own walls, or move a site's roof onto roof entities.
- [x] Measure the Sky Castle's own grids and a saved airship with `CFStateSize`, done on 19 December 2026 (`CFSkyCastleStateSizeTest`): the island 3.5 KB, the upper floors 2.3 and 1.1 KB, each berthed airship 0.8 KB, and everything in view of a spawn point 7 to 17 KB (about 1,700 entities, which the engine sends 50 at a time).
- [ ] Optimise the maps for joining (the user's request, 19 December 2026). On the newest Beta, a player with a slow lobby crashed as they entered the Sky Castle, with the server printing `MsgState ... Dropped` while they were still in the lobby, and raising `net.mtu` to 1000 did not help them. Fixed the same day, not played yet (`CFSkyCastleStateSizeTest`, `CFPlanetUnloadTest`). The cause was the planet's ground: one grid, sent to every client from the lobby on, and to one who joins all at once. It held the four regions under the castle from round start (30 KB) and every region anyone walked in (177 KB after 25). The castle itself is small (see the item above).
    - The ground is now only laid round whoever is below the castle (a player on the castle or an airship at its berth keeps none), nothing at round start (`queueOnBegin: false`), and every region nobody below is near goes after 2 minutes, the ones under the castle included, unless players changed it: a tile laid or dug, something built, a thing dropped there (the user's choice over cutting the ground into cells, which would break landed airships and GOAP steering at every border). A player who joins while nobody is down there is sent 0.5 KB of ground; with one player down there, about 30 KB.
    - Our choices: walking through a region does not keep it, and a site cleared and left fills again when it is built anew. Killing monsters or breaking a wall does not count as a change; dropping the loot does.
    - [ ] With players in two or three places down there the ground is 60 KB and more, which may still be too much on a bad line. A smaller `loadMargin` (32) would about halve it, at the cost of ground appearing later ahead of a fast airship. Decide after playing.
    - Every new map or saved airship gets measured with `CFStateSize` before it goes in.
- [ ] `CFQuestVoyageSpotTest.EveryKindOfWorldPlacesItsQuestsOnKeptGround("PinewoodRidges")` fails about one run in two: a quest's scout stands off allowed ground, or two quest things share a tile. Pinewood Ridges has kill quests whose dire wolves are spawned and move while the world builds. Not checked against the code before this change.

#### The planet below the Sky Castle, 13 December 2026

Stage 1 built at the user's request (`CFPlanetBelowTest`, `CFPlanetRulesTest`), not played yet. A planet lies seven levels under the castle (three until the user moved it down four on 13 December 2026), new every round, laid region by region as players come near, its levels fixed by distance from the spot under the castle (0 to 1 near, 2 to 3, then 4 to 5). Falling off the island lands on it for 135 damage, and an airship sinks onto it level by level. See "The planet below the Sky Castle" in `adventures.md`; design `docs/superpowers/specs/2026-12-13-planet-below-design.md`.

- [ ] Stage 2, built the same day (`CFPlanetTerrainTest`, `CFPlanetBelowTest.HillsRiseRingedBySlopesAndTreesReachTheLevelAbove`), not played yet: hills of up to three tiers, solid on the levels under their tops, each ringed by dirt-cliff slopes on every side (straight, corner and inner corner, after the user's sketches), caves dug into the big ones with a pit from the top, and trees of wooden trunks with leaf crowns a level up. Not played: whether the corner and inner corner sprites face the way the planner turns them (the height under foot does, by test), how the ring looks, and the hill and tree numbers. Not played either: how seven levels of sky look from the castle, and whether drawing that many levels below costs the client too much. Left out: a hill crossing into a neighbouring region's site may lack its slope at that border; a crown that would leave its region is not grown, so trees thin out along region borders.
- [ ] Stage 3, built the same day (`CFPlanetDescentTest`, `CFPlanetBelowTest.ACryptGoesThreeFloorsDownUnderABuilding`), not played yet: a crypt or dungeon goes three floors down (-8 to -10), each floor the site built again one level harder, dug out of unbreakable earth, with stone stairs lined up under railed openings, under a mausoleum, chapel or temple on the surface. Not played: the walk down in a real client, how dark the floors are, and the buildings' look. Left out: monsters following between floors, a boss on the last floor, more than one way down. A crypt whose floors have no room for a stair loses the floors under it.
- [ ] Left out: monsters outside sites, unloading far regions, anything telling players a region's level. The ring borders, site mix and site chance are guesses.

#### Floors that break, and holes that are a hazard, 16 December 2026

Built at the user's request, then fixed after two reviews on 17 December 2026 (`CFFloorWorkTest`, `CFLedgeGraceTest`, `CFZLevelTest`, `CFRoofBreakTest`), not played yet. A hatchet or battle axe used on a wooden floor chops it to planks in 3 swings and the planks to a hole in 2; a pick breaks roof tiles to planks. One click runs a stage. A hole in a floor is now a hazard: the 1 second hover that let anyone stroll over one is gone, and a creature that walks onto one rolls Reflex against DC 15 at once, back on the floor it came from on a success and down a level on a failure. See "Breaking a floor" and the paragraph on openings in `zlevels.md`.

- The user's choices: the tools are the hatchet, battle axe and pick; chopping through the castle's floors is allowed, so players can rebuild it.
- Our choices: DC 15, and no reaction spent. After a catch the creature is steady for 2 seconds and is only put back, with no new roll: without that a held move key rolled again every fifth of a second until a roll failed. Going down on purpose is a verb on yourself, Drop down the hole, shown beside a hole. Open air with nothing on the level straight below (the Sky Castle's edge, a deck in flight) is not a hole: it keeps the 1 second and Grab an Edge at DC 10, since a misstep there is a fall of seven levels. A hole only opens onto open floor below (no wall, door or table under it, no biome ground); elsewhere the planks come off to the foundation. Stairs, slopes and ladders are never broken, and a tile is not opened while anything but a puddle is fixed to it. A Leap or jump crosses with no roll. The wall side of the opening over a ladder takes the ladder; its room side is a hole.
- Left out: nothing shows how far along a tile is but the sound. A broken floor drops no planks. One player can chop several tiles at once, as stock tile prying allows. A hole can be opened under another creature, a party member included; it gets the save. An airship's deck can be chopped where it stands over floor, and a line of holes splits the ship. GOAP creatures do not know a hole is dangerous and walk onto one as onto floor (companions crossing on purpose aside). A swing costs no action. Stone floors do not break. The do-after bar blinks between swings.

#### Voyage worlds, 14 December 2026

Built at the user's request (`CFVoyageWorldTest`, `CFAirshipVoyageTest`, `CFFarmsteadTest`), not played yet. Every generated adventure on the navigator is now a small planet below: the ship arrives in open sky and sinks to the ground, with hills, slopes, caves and trees round the site, at the adventure's own level. Crypts and dungeons (Barrow of the Nameless, Frozen Ossuary, Hobgoblin Hold) go three floors down under a building; caves (Overgrown Hollow, Meadow Warren and the rest) one floor down under a mouth of earth; Goblin Cellars is a ruined farmhouse over a goblin cellar under its roof; Wolfwood and Pinewood Ridges grow z-level trees round their trail. See "Voyage worlds" in `adventures.md`.

- [ ] Bounded worlds, 16 December 2026 (`CFVoyageBoundsTest`, `CFVoyageArrivalTest`), not played yet: a voyage world ends at an indestructible edge band, builds during FTL under a 4 ms tick budget, and holds the airship in hyperspace up to 120 seconds while it builds. Try Pinewood Ridges for lag on arrival, walking to the edge on the ground and on a hill, and sinking past the edge. The castle's planet below stays endless.
- [ ] Left out: Dragon's Descent, Dragon Run and the Dragon Dungeon are as they were. The shared room dresser can put a bed in a small room's only doorway (seen in the farmhouse). Monsters do not follow between floors.

#### Spell visuals

- [ ] The two bombs (`CFBomb`) splash by lookup and draw nothing on the floor. A lingering fill ends if its source is deleted, so a bomb that should leave a zone with a save needs the zone to keep its own check and effects.

- [ ] Heal and Harm's emanation and Directed Channel's cone draw nothing on the floor. A `CFAreaFill` on a mode is not supported yet.

#### GOAP movement

- [ ] A recalled companion ignores enemies even when hit on the way back. `StayAlive` can still make one run from an ordered target.
- [ ] A companion's place behind its master only follows the way they walked. Teleporting or being pulled leaves it on its own side.

#### Bard

- [ ] The virtuoso's lute keeps stock's MIDI limits, so a very busy song can still give finger cramps.

#### Level up

- [ ] Read the next report that comes in, and fix what it shows.

#### Holstering

- [ ] The back slot is where the adventurer's kit goes, so a shield or weapon there means carrying the kit some other way.

#### HUD

- [ ] The keys follow the chosen tab even while the deck is slid shut. Check in play whether they should only work while it is open.

#### Levels in game, and respawn

- [ ] Older saved characters still hold the level 2 to 5 picks the lobby used to take. The Level Up tab starts from them, and the player can change them.

#### Monsters, summons and companions

- [ ] A companion with a player in it gets nothing from pointing but the popup.

#### Money

- [ ] What a merchant charges is not on the counter: they sell by hand, trading coins and goods.

#### Monster parts and harvesting

- [ ] Merging two stacks of harvested parts keeps the receiving stack's value per item, so their worth can drift.
- [ ] Kobolds, goblins and hobgoblins give generic monster parts. Decide whether humanoids should give anything.
- [ ] Later: Battlezoo's refining and imbuing, crafting parts into gear. Bulk by size, and Gathering More through Earn Income, are not built.

#### Parties

Built on 6 December 2026 (`CFPartyTest`), not played yet: `/pvp` is gone, everyone but monsters and Villains is Neutral, and a party is the only protection between players. See "Factions and parties" in `character-builder.md`.

- [ ] The party menu, built on 8 December 2026 (`CFPartyMenuTest`, `CFPartyMenuUiTest`), not played yet. A button on the top bar beside the language button opens `CFPartyMenuWindow`: the party's name, a "New party" box, an invite box that takes a name or the one part of a name only one character has, invites waiting for an answer with Accept and Decline, and a card per member (`CFPartyMemberRow`: portrait, name, a Leader mark, level and class, Alive, Dying or Dead, and Remove, or Leave on your own). The server half is `CFPartyMenuServerSystem`. Since 15 December 2026 the menu is a bound window on the player's own character (`CFPartyMenuUiKey`, `CFPartyMenuBoundUserInterface`): the server sends its state as it opens, after each request, and from a once-a-second check that sends nothing while the menu is unchanged (`CFPartyMenuViewerComponent` keeps what was sent). The client never asks. A ghost pressing the button is told it has no body.
    - The user's decisions, 8 December 2026: every Adventurer still starts in the `Adventurers` party (`CFJoinsParty` on the job, at round start and on a late join), so they cannot hurt each other. A party cannot be renamed. "New party" starts one with its maker alone in it, as its leader (`CFPartyComponent.Leader`), and takes nobody along. A party a job gives (`CFPartyMenuServerSystem.JobParty`) has no leader: nobody is removed from it, and its name cannot be taken.
    - Our choices: an invite adds nobody until it is accepted. Only the leader invites to a party and removes from it; anyone leaves. In a job's party anyone invites, which is the way back into `Adventurers`. A leader who leaves, or whose body is gone, is followed by the first player character by name (`Leader`). A name another party has is refused.
    - Left out: handing leadership to someone, and disbanding. A member out of sight has an empty portrait, because their body is not on the client. No key opens the menu. Hit Points are not shown on a card.
- [ ] PvP by party, built on 11 December 2026 at the user's request (`CFPartyTest`, `CFPartyMenuTest.TheLeaderSwitchesPvpAndOffTakesItsTime`), not played yet. Two players fight only while both their parties have PvP on, and never inside a party. The party menu has a PvP row: the leader switches it, or a player with no party for themselves. On is at once; off takes 30 seconds and can be kept on meanwhile. Always off in `Adventurers`. See "Factions and parties" in `character-builder.md`.
    - Our choices: leaving or being removed keeps PvP on for that player alone, and an invite to a party with PvP off is refused (and kept) while yours is on. An invite from a party with PvP on says so. Saddlebags open only for the pet's party now, since "cannot harm it" became every stranger.
    - Left out: nothing on the HUD shows your own PvP outside the menu and examine. A helpful spell or aura that reads `!CanHarm` now counts every player with PvP off as an ally. Steal no longer works on a player you cannot fight.
- [ ] Befriending a monster in the world: `JoinWith` puts it in the party, but nothing calls it yet, and its GOAP brain still has its own goals.
- [ ] Nothing stops a Villain being invited, or inviting. The one invited has to accept.
- [ ] The Villain spawns beside the party (the old Delta spawn point on every map) until its point is moved in `mapping`. It is a job, not a stock antagonist: no antag preference, mind role or round-end summary.
- [ ] A spell the server refuses for its target now costs nothing. Not tested through the action system, only `CanTarget`.

#### Reloading, 10 December 2026

Changed at the user's request (`CFFirearmTest`), not played yet. A shot costs 1 action, where it cost 1 plus the weapon's reload. A bow (reload 0) nocks its next arrow from the archer's quiver, hands or bag 0.1 seconds after each shot, for free. A crossbow, firearm or sling (reload 1 or more) is loaded with use in hand (Z), Alt+Z, or by clicking it with a round, and that costs its reload in actions; stock's free insert is refused for them. Reloads inside other actions (the slingers' reloads, Risky Reload, Reloading Strike, a Commander's tactic, the Deft epithet) stay free. A monster with `CFArrowSupply` is unchanged: nocked at once, the reload paid with the shot.


#### Players' fixes, 10 December 2026

Not played yet (`CFBrokenGlassTest`, `CFGunslingerTest.BlastLockOpensALockAndAMissMakesItHarder`).

- A broken window no longer knocks anyone prone at a touch: after 2 seconds in contact a creature rolls Reflex DC 15, and again every 2 seconds it stays. A failure is prone, a critical failure is prone and 1 slashing damage (`CFBrokenGlass`). Stock's 10 Slash on every touch is gone.
- Blast Lock opens a lock outright on any success, breaks it, and swings a door open (the user's choice). The rules count a success as one of the successes picking needs. Force Open swings the door open too.
- A door frame, left by a smashed door or built, no longer blocks anyone (`hard: false`), and GOAP treats it as open floor. Fixed with it: the birch windowed door broke to a node not in its graph, and the iron windowed door named the plain door's node.
- [ ] A mirrored door still breaks into the plain frame. An ordinary shot at a door only damages the door; only Blast Lock touches the lock.

#### Airships between z-levels, and helm speed modes, 11 December 2026

Built at the user's request (`CFAirshipLevelTest`, `CFHelmControlsTest`), not played yet. The helm's Nav screen has an up and a down arrow: the airship rises or sinks one z-level after a 3 second climb (the user's choice over an instant change), with everyone aboard told and nobody steering meanwhile. "Can't go up." or "Can't go down." where there is no level, on a map with none too. Refused while docked, and when floor or another ship is in the way on that level. Under it are three speed buttons, Docking (3), Cruise (12) and Full (the ship's own top speed): our own, since Starlight turned out to have no cruise or docking control.

- A ship now starts in Cruise, so it tops out at 12 tiles a second where it was 60 before. The three numbers are guesses, on `CFAirshipHelmComponent`.
- Fixed later the same day: a ship on level 1 or 2 drifted through the Sky Castle's upper floors, because those levels were maps that were their own grid, which the engine never checks a ship against. They are now maps holding a real grid (`zlevel_grids.py`).
- Left out: no cooldown between climbs, no sound or animation, and the navigator's voyage does not wait for a climb (a voyage begun during one cancels it). A ship that comes home from a voyage arrives on the island's level, wherever it left from. The arrows show on stock shuttle consoles too.
- Land and Take off, 14 December 2026 (`CFAirshipLandingTest`), not played yet: one button under the arrows sets the ship down on the ground below in one 3 second climb, and lifts it back above a planet's hills and trees. A landing is refused over holes, unlaid ground, walls, stairs, slopes and ladders, and when a level between is in the way. Arrival over a voyage world is unchanged: the open sky at the top, free to fly.
    - Left out: no sign on the nav screen of where the hull would come down, and the climb takes 3 seconds however many levels it crosses.

#### Anchored grids, level grids and the view below, 11 December 2026

Built at the user's request (`CFAnchoredGridTest`, `CFZLevelViewTest`, `CFSkyCastleTest`), not played yet, and the tests not yet run.

- An airship that rammed the castle island shoved it away: every grid that is not a map is a dynamic `Shuttle`. The island, the grid beside it, the castle's upper floors and every sky ruin now have `CFAnchoredGrid`, which keeps them static (stock's station anchor does the same). Airships never have it, and landing on a planet is as before.
- The castle's upper floors (`SkyCastle1.yml`, `SkyCastle2.yml`) were maps that were their own grid, which ships flew through. They are maps holding a grid now, converted by `.agent/port-scripts/zlevel_grids.py`, and the station adds every grid of a level (`CFZLevelsSystem.AddLevelGrids`).
- From an upper level the floor below showed but nothing standing on it: crates, walls, trees, cliffs, decals. The server's eyes on other levels were only rebuilt on events. `CFZLevelsSystem.MendEyes` now checks them against where the player stands, the tick after a change of map and once a second for everyone. That was not the cause: `CFZLevelViewTest` passes on the old code too. On the real castle the server sends everything on the island near a player on level 1, and the client has it in its sprite trees (`OnTheCastleTheIslandBelowIsSent`), so what is missing is lost while drawing. Not found: hard FOV, the blur, the fog and the parallax were read and ruled out. The mending is kept, as it heals a missed event.
- Fixed the same evening, from play: an airship rammed the roof on level 1 and the roof floated away. The impact broke tiles, and stock split the roof, which touches nothing else on its grid, into a new grid that was not anchored. An anchored grid now takes no tile damage from a ship and never splits (`CFAnchoredGridTest.AHardRamBreaksNothingAndSplitsNothingOff`). The level grids are also anchored again as a round loads them, and `cf_znetwork_combine` anchors every grid of every level and fills it with air (`CFZNetworkCombineTest`).

#### Village storeys, 12 December 2026

Built at the user's request (`CFHouseShaperTest`, `CFVillageStoreyTest`), not played yet. Villages on planets and the mega dungeon's village get buildings of 2 or 3 storeys with stairs, ruined upper floors with holes, balconies, one-tile bridges between upper storeys, monsters upstairs and pitched roofs on a level of their own, all linked as z-levels (ground 0, storeys 1 and 2, the roof one level above the top storey). How it works is in "Storeys, balconies and bridges" in `adventures.md`.

- Our choices: no railings anywhere (the user's), holes and missing bridge planks drop whoever stands there, at least one encounter of a stage stays on the ground, and an airship may rise beside upper floors where its hull does not overlap them.
- Along the way `CFZLevelsRoofSystem` was fixed to roof from levels that are maps holding grids, which the Sky Castle's upper floors are too (`zlevels.md`).
- Left out: sky ruins stay flat, no cellars, no railings by choice.
- Fixed on 12 December 2026, not played yet: the shaper now shells, opens (stairs, balconies, bridges) and then dresses, so nothing is deleted to make room, and every stair has a ring of plain floor on its storey and round its hole. Bridges may end on another building's balcony. The z-system remembers the roofs it cast (`CFZLevelCastRoofComponent`): a full recalculation clears them, and a hole above leaves a site's own roof alone. Left open: a site roof laid after a cast on the same tile is not protected. Since then, the same day: a level leaving a network loses the roofs cast on it, and each balcony's owner is recorded.
- Every building has a pitched roof, done on 12 December 2026, not played yet (`CFHouseShaperTest.EveryBuildingHasAPitchedRoofAbove`, `CFVillageStoreyTest.OneStoreyHousesGetAPitchedRoofLevel`): a one-storey building gets the roof tiles and roof ramps on depth 1 in place of its flat roof entities, falling in mostly by a fallen wall as the flat roof did. A village of only one-storey buildings now has a level of roofs with no room on it. Sky ruins keep flat roofs.
- The landing road comes in down a village street, done on 12 December 2026, not played yet (`CFAirshipVoyageTest.AVillageRoadJoinsItsStreets`, `CFMegaDungeonTest.TheLandingRoadJoinsTheVillageStreets`): each street's mouth on the village's edge is a gate (`CFSiteShape.Gates`), the entrance is the gate nearest the landing pad (or facing back the way the party comes, in the mega dungeon), and the cobblestone bends 8 tiles out to come straight in and join the street, laying nothing on the village's own floor. Left open: the straight stretch from the pad can still cross a yard corner, and the mega village's way on to the forest does not start at a street.
- Floor plans, basements and smaller rooms, done on 12–13 December 2026 at the user's request, not played yet (`CFBuildingPlanTest`, `CFVillageStoreyTest`, `CFBasementHoleTest`, `CFHouseShaperTest`). About half the taverns, houses and churches are built from the user's hand-drawn catalog (`building_plans.yml`, `buildingPlan`, turned to face the street). Taverns always have a cellar with rats, churches a crypt with skeletons, and 30% of houses a root cellar, on depth −1 below the planet: one of the village's own encounters moves down, none is added. The Wayside Shrine's bell tower and the cottage loft are reached by a wall ladder, and a small building with no room for a stair can take one. Houses are split into smaller rooms (pantry, washroom, parlor, cramped bedroom), some laid from the catalog's room blocks, and homes hang paintings. See "Floor plans and basements" in `adventures.md`.
- [ ] Left open: the catalog's three 5×3 room blocks and the 3×3 small-room blocks never fit a house room, the `Stairwell` room kind is in no building, procedural ladders rarely come up, and no rat barrel exists (cellars have plain barrels and a rat encounter).
- Basement earth, tunnels, room blocks and ladders, done on 13 December 2026 at the user's request, not played yet (`CFBasementHoleTest`, `CFVillageStoreyTest`, `CFHouseShaperTest`). The basement level is dug out of unbreakable earth (`CFBasementEarthFill`, CP14's way: a biome of dirt floor and `CFWallDirtIndestructible`, loaded only near players), so there is no void below the village and nothing on far-off ground falls into it. Up to two pairs of cellars are joined by 3-wide dirt tunnels. A catalog room block fits any room at least its size, at its best placement, and a room it would leave sparse gets its usual furniture. A small house with no room for a stair rises by a ladder on a wall pillar.
- Two-tile stair openings with a rail, done on 13 December 2026 at the user's request, not played yet (`CFHouseShaperTest`, `CFZLevelTest`): a placed stair opens two tiles above (its own and the one before its foot), and a `CFStairOutline` rail closes the opening's sides and far end, open towards the arrival. Builders may build the rail from planks. Drawn plan stairs keep their one tile and no rail.
- [x] Monsters upstairs do not follow a party across levels (6e). Built on 14 December 2026, not played yet: they follow by stairs (6q chunk 2).

#### Airship dock, 11 December 2026

A prototype at the user's request (`CFAirshipDockTest`), not played yet. `CFAirshipDock` is a wooden gate with stock's `Docking`: two docks on two grids, clamp to clamp, dock by stock's rules from the helm's docking view, and both gates open until undocked. It needs no power. The sprite is `_CF/Structures/Airship/dock.rsi` with stock's docking clamp drawn on the tile outside the gate.

- Fixed the same day, from play: a dock placed in a running round was on no helm's docking view, because stock only sends a helm its dock list on docking, undocking and FTL. `CFDockListSystem` sends it when a dock appears, and a marked line in `DockingSystem.OnAnchorChange` when one is anchored or unanchored. A shut dock also blocked light and sight: it has no occluder now and the glass airlock's collision layer.
- Left out: an opening and closing animation (the art has none yet), a construction recipe, and bolts, so a docked gate can be shut by hand. No map or saved airship has one yet.
- [ ] Place docks on the Sky Castle's quays and the saved airships in `mapping`.

#### Resurrection Gem, 11 December 2026

Built at the user's request (`CFResurrectionTest`), not played yet. A `CFResurrectionGem` (100 gp, a neck item, sold by the merchant and the shopkeeper) is the Resurrect ritual (Player Core p. 394) in an item. In hand it is used on a dead player character: a 12 second ritual, then one check. Worn on the neck it rolls for its wearer the moment before death (`CFAboutToDieEvent`). Resurrect is in the catalog as a rank 5 spell with the new `Ritual` trait and no tradition: cast, it makes a gem for 75 gp from the wallet, for a caster of level 8 or more.

- The user's changes from the ritual: the gem is the whole cost, where the rules ask gems worth 75 gp for each level of the target. One creature rolls once, with the best of Religion, Medicine and Society it is trained in, where the rules ask expert Religion and two helpers. The DC is a flat 12.
- Our choices: 12 seconds where the rules take a day. The conditions of a plain success (clumsy 1, drained 1, enfeebled 1) last until a long rest, where the rules say a week. Only player characters are raised. A ghost is asked and has 30 seconds; a refusal, no answer, or a player who has taken another body or left costs nothing. A critical failure shatters the gem, where the rules leave something worse to the GM. A wearer trained in none of the three gets no roll. The level 10 limit and the year since death are not checked. The sprite is Starlight's sun amulet.
- Left out: the +1 status bonus for a week and the change from the afterlife on a critical success. Spells prepared and Focus Points are as they were at death on any success. The heightened versions. Nothing gives the Resurrect spell yet: `GrantSpell` gives it at will, with the coins as its limit, and a cast that is refused for level or coins still costs its actions. The gem is not in the lobby shop, since no new character has 100 gp. The shopkeeper sells it at his usual double.

#### Phylactery, 10 December 2026

Built at the user's request, from their plan (`CFPhylacteryTest`, `CFPhylacteryRulesTest`), not played yet. A `CFPhylactery` banks a character's XP and coins in the database, one vault for each player and class (`phylactery_vaults`). A deposit takes all the character's XP, levels included, and every coin it carries, keeps a tenth as a fee, and sends the character back to level 1. A withdrawal gives the whole vault back, the XP to that character alone and unchanged (`GrantSoloXp`). A vault loses to Soul Decay for each full 24 hours it is left, worked out only when it is read or written: 1% after the first day, 2% of what is left after the second, 3% after the third, and so on (the user's change, 11 December 2026; it was a flat 1% a day). Restore timer starts the day over and puts the rate back to 1%, without giving back what was taken. The rate is counted from `LastTimerResetUtc`, so a second deposit does not reset it, and a withdrawal does, since it removes the vault. The window shows the next rate with the countdown. Only a character of the vault's class can touch it; the window shows the player's other vaults to look at.

- Our choices: the reset is done on the same body (`CFCharacterResetSystem`): every CarpFinder component the body's prototype lacks goes unless it is in `Kept`, so conditions, afflictions and spell effects end too. Hit Points stay, up to the new maximum. The picks for levels 2 to 5 stay in the build, so the Level Up tab starts from them. A pet the level 1 build has stays and is brought down to level 1; any other follower is sent away, a pet's gear dropped where it stood. Item grants do not run again (`CFRebuildingComponent`). A vault that is empty starts its countdown at the deposit; one that holds something keeps its countdown. A vault decayed to nothing is removed. A character with no XP and no coins cannot deposit. Coins are counted in copper, though the column is `stored_gold` as the plan named it. The Phylactery cannot be broken.
- The deposit ritual, added the same day at the user's request (`CFPhylacteryTest`, three ritual tests), not played yet. Deposit opens a small window that asks once more (Confirm, Back). Confirm begins 12 seconds (`ritualTime`) in which the character is prone and cannot stand, is held by an unseen `CFPhylacteryHold` (a `CFStickyHold` with Escape DC 99), and screams every 2 seconds. The window shows a bar that fills, with one of 20 lines in it, a new one every 3 seconds, and a Cancel button. It is a stock do-after on the character with `CFPhylacteryRitualComponent`, which the client reads for the bar: Cancel, closing the window, dying, or being moved more than 2 tiles away breaks it, and nothing is taken. Only when its time is up is the database written and the character reset.
    - Its show, added the same day (`CFSigilVfxTest`), seen by the user in a client on 10 December 2026: a red sigil under the character (`CFVfxEvilSigil`, Heosphorus's Animated Sigil, CC-BY-SA-4.0, 32 frames of 128 pixels drawn at three quarters to cover three tiles, under mobs), lightning from the phylactery every 1.5 seconds with sparks where it lands, a laugh every 4 seconds, and a puff of smoke as it begins and as it is done. No new sound files: the laughs are stock laughs played at 0.6 pitch (`CFPhylacteryLaugh`), the rest stock lightning and demon sounds. All of it is data on `CFPhylactery`.
    - Our choices: damage does not break it. Withdraw and Restore timer wait while it runs. A character without a player stands up by itself once it ends; a player presses C.
    - The withdrawal ritual, added 11 December 2026 at the user's request (`CFPhylacteryTest`, two withdrawal tests), not played yet. Withdraw all begins the same ritual run backwards for 6 seconds (`withdrawTime`): the sigil is drawn from its last frame to its first (`CFVfxEvilSigilReversed`), the lightning leaps from the character to the phylactery with the sparks there, the laughs, the shock, the thunder and the demon sound are played in reverse (copies made with ffmpeg in `Audio/_CF/Phylactery/`, with their credits), it opens with the thunder and ends with the demon sound, and the window's bar starts full and empties over 12 lines of its own. It hurts as much as a deposit (the user's decision, 11 December 2026): the character is prone, held and screams every 2 seconds, and stock's Weh sound plays from it with each scream (`withdrawCrySound`). The vault is only emptied when its time is up. No confirm window. An empty vault is only found out at the end.
    - Left out: A held player who presses a move key still tries to Escape against DC 99, which costs an action each time. Not tested: that dying breaks it (it rests on the do-after refusing a creature that cannot interact), and closing the window, which no test opens.
- Against duplication: a player has one request under way at a time, the coins are deleted before the database is asked and paid back if it fails, the character is only reset after the write, and each database step reads, changes and saves on one connection.
- Left out: no map has a Phylactery yet. An organ a level 5 feat swapped (`CFGrantOrgan`) stays swapped after a reset. Withdrawn XP past level 5 is kept and does nothing, as any XP at the cap. Two servers on one database could race on one vault. No admin command reads or edits a vault. The sprite is stock's heaven altar (the user's choice), and its blood layer runs while someone is in the ritual (`CFPhylacteryVisuals.Active`).
- [ ] Place one on the Sky Castle in `mapping`.

#### Urist ShopKeeper, 10 December 2026

Built at the user's request (`CFShopkeeperTest`), not played yet. Most rounds have Adventurers and no Merchant, so a shopkeeper with no player stands on each station's merchant spawn point while no merchant is in the game: a plain human man named Urist ShopKeeper, with a random face. Clicking him opens the merchant's shop at double the price. When a merchant joins he says "Well, I take my leave." and vanishes in a puff of smoke 2.5 seconds later. When the merchant leaves the game, dies or ghosts, he comes back 30 seconds later. He greets whoever opens the shop, says goodbye after a sale, and says one of twelve idle lines every 60 to 90 seconds while a player is within 8 tiles, never more than one line a minute (the user's lines, `shopkeeper.ftl`). Nobody can harm him.

- Our choices: "in the game" is a living body with shop access and a connected player, so a merchant who disconnects counts as gone. He sells everything the merchant can, and buys nothing. He is a Bystander: monsters do not hunt him, and a hit on him is refused.
- Fixed the same day, from play: he had stock's SSD sleep icon and fell asleep on the floor, as a body with no player does (`isSSD: false` on his `SSDIndicator`). He now strolls: a GOAP brain with only `Idle` and `GoHome` (the `Shopkeeper` profile: slow, 3 tiles at most, resting 4 to 10 seconds) keeps him within 4 tiles of the spawn point, which is his home. While someone has his shop open his brain is paused and he faces them, or he would walk out of their reach.

#### Pet collar and saddlebags, 10 December 2026

Fixed at the user's request (`CFPetGearTest`), not played yet. A Commander's pet could not wear the collar or saddlebags chosen for it, and the saddlebags held nothing. Every pet body (companions, familiars, constructs, eidolons) now has the `CFPet` inventory template: a neck slot for the collar and a back slot for the saddlebags, both whitelisted to `CFPetWearable`. A stock body that brings its own template (fox, corgi, cat, parrot, pig, kangaroo, mothroach) names `CFPet` again, since the first parent's wins. Gear chosen on the Pet tab is put on the pet as it spawns, and only what it cannot wear is left at the master's feet. The saddlebags are a bag on stock's pet bag sprite, two pouches of 11 squares each (stock pet bag's grid), Normal items at most, and `PetOnly` keeps them off a person's back. Anyone who could not harm the pet opens them with "Open saddlebags" on its right-click menu (`CFSaddlebagsSystem`); a foe has to strip them off. The collar wears the corgi collar from Starlight's dog collar sprite.

- [ ] The harness has no slot and is still only an item. A pet that comes back after a long rest spawns its gear again.

#### Potion pouches, 10 December 2026

Built at the user's request (`CFPotionPouchTest`), not played yet. Four padded pouches on CP14's potion pouch sprite (`Objects/AdventuringGear/Containers/potion_pouches.yml`): tiny (4 vials, 5 cp), small (6, 8 cp), medium (8, 1 sp), large (10, 15 cp), priced from Player Core's belt pouch and bandolier. They hold only what has `CFDrinkEffects` or the `CFPotion` tag, so every potion and elixir and no bomb. Each is Small, so it fits a pocket, and can be worn on the belt. Bought in the lobby (Adventuring Gear) it goes in the second pocket, beside the wallet. The round pouch is on Crystall Edge's pouch sprite and the arrow quiver and the bolt case on its quiver.


#### Premade heroes and a hero for each new player, 10 December 2026

Built at the user's request (`CFPremadeHeroTest`, `CFPremadeHeroSpawnTest`, `CFNewAccountProfileTest`), not played yet. The Premade heroes window offers 28 heroes built as the remaster iconics' level 1 pregen sheets are: the first seven were fixed to their sheets' gear and spells (their substitutions were the "wrong items" players saw: no spawn bug was found), and 21 are new. The Kineticist iconic is left out. Renamed on 15 December 2026, with stories of our own: the iconics are Paizo's Reserved Material under the ORC License. A new account or a guest starts with a random hero in slot 1, where stock gave a random character with no class that could not ready up.

- New gear for them, priced from Player Core and sold in the lobby shop: club, javelin, bastard sword, shortsword, main-gauche, clan dagger, sword cane, temple sword, war gavel, khakkhara, glaive, halberd, dwarven war axe and dwarven scattergun, and padded, studded leather, scale mail, lattice armor and sankeit. The staff, sling and club cost nothing in the rules and are 1 cp, as the shop refuses an unpriced item.
- Our changes from the sheets: each is written above the hero. The common ones: languages the game lacks, lineage feats the game lacks, a level 1 class feat for classes the remaster gives none, a class skill dropped where the background trains a class skill and the builder gives nothing back, and the exemplar's and magus's key attribute being fixed. Ossath, a lizardfolk, has Intelligence +3, since the builder has no two free boosts in place of the flaw.
- [ ] Not in the game, so left off the heroes: scrolls, toolkits other than the healer's and thieves', the gauntlet, the dread ampoule, acid flasks, bowling stones, the commander's banner as an item.
- [ ] A lizardfolk, android or other ancestry with a flaw cannot take two free boosts instead, which the remaster allows.

#### Respawning and SSD players

- [ ] Drop the wallet too, once it exists (1).

### Step 2: Finish the rebuild

The checklist is done and in `roadmapold.md`. These notes stay, because they are still true.

#### Check before trusting

- Weapon stats: armor, shields and 4 weapons were confirmed on Archives of Nethys. The other weapons came from the old table and memory. The buckler and chain shirt are unverified.
- Lock grades and Force Open DCs on ported doors are our choice: wood is Simple, iron and safes are Average, guard and guildmaster are Good. Force Open is 20 for wood and 30 for iron.
- Alcohol: the entry is legacy Gamemastery Guide content. Exposure has a 60 second cooldown, which is our rule so one drink counts once. The +1 against fear only shows a popup. Sickened cannot be cured early because nothing cures it yet, and it does not stop eating. Stupefied affects Will and Perception only, not spell attacks, spell DCs, or skill checks.
- Rings: CP14 dealt out keys at random at round start. Here each ring always holds the same keys, so every blacksmith, merchant and house ring gets the first key of its set.
- CP14 had no key for the Blacksmith 3 and Alchemy 3 doors, so `CFKeyBlacksmith3` and `CFKeyAlchemy3` are ours.
- Graves drop bones and copper instead of CP14 body parts and crate loot. Web cocoons drop copper instead of demiplane loot. `CFWallmountLamp` is gone; `CFWallLamp` replaces it. The lobby music entries were removed, so `CFLobbyMusic` only has the stock track.

#### Port scripts

Since 17 December 2026 `world.py` and `finish.py` stop at a guard: the item files they wrote under `Ported/Objects` and `Ported/Keys` were sorted into `Entities/Objects/` by Pathfinder 2e category ("Item prototypes" in `codebase.md`), and a run would write the old files back and give every item id twice.

`.agent/port-scripts/` holds the converters. Run from the repo root in this order: `props.py`, `world.py`, `finish.py`, then `recipes.py`. **They rewrite the `Ported` folders, so hand edits there are lost; put fixes in `finish.py`.** They were written for a temp folder: `lint.sh` has that path hard-coded and needs editing.

Traps found while porting:

- `IconSmooth.key` is required, and a missing one drops the entity on the client only.
- CP14 files can start with a BOM, so read them as `utf-8-sig`, or the first prototype is lost with no error.
- The linter skips abstract entities, so a bad field there only shows up in the spawn test.
- `Crayon` needs `selectedState`. `Injector` needs `activeModeProtoId` and `allowedModes`. `Occluder` takes `polygon`, not `boundingBox`.
- Do not run `grep -r` over `Content.*`. It hangs.

### Step 3: Finish porting CP14

The rule for what comes over, and how, is under Phase 3b in `roadmapold.md`: RPG mechanics yes, new game systems no.

- [ ] Tools, materials, keys and locks (Pick a Lock / Force Open).
    - Still to do for locks: portable lock items, repairing a broken toolkit, and shoddy improvised picks. A critical Force Open unlocks but does not swing the door open.
- [ ] Workbenches and recipes on the PF2e Crafting rules.
    - Done on 17 November 2026: every recipe has a `category`, and the one book that taught everything is replaced by a handbook per category at 5 sp each (`CFFormulaBookTools`, `Materials`, `Weapons`, `Armor`, `Clothing`, `Bags`, `Building`, `Food`, `Farming`, `Alchemy`, `Goods`). The bench window groups its list by category. The cooking table has its 12 recipes (dough, cutlets, seeds from produce), and the anvil makes the cooking pot, frying pan and pie plate. Tests: `CFCraftingTest`.
    - 77 of CP14's recipes are in `recipes_ported.yml`, through `recipes.py`. 68 results are still not ported, so the Clothing, Bags and Alchemy handbooks teach nothing yet: clothing (22), backpacks, satchels and belts, vials, crossbolts of other metals, CP14's key and lock items, the smoking pipe, the wrench. 4 need an unported ingredient (Screwdriver and three plushies).
    - `world.py`, `props.py` and `finish.py` no longer reproduce the tree: on 17 November 2026 `world.py` deleted `Ported/Keys/keys.yml`, `Ported/Misc/extras.yml` and a torch graph, and `finish.py` stopped on a missing file. Do not run them without fixing that. `recipes.py` and the new `produce.py` are safe. The plates, bowls and fireplace base were edited by hand, in the generated folders.
    - Not done: Alchemical Crafting and Magical Crafting feat checks (no such recipes yet), batches of consumables, repairing items, `CP14StackGroup` and solution requirements, and reverse-engineering formulas. Structures are still the stock construction menu, with no book of their own.
- [ ] Creatures with PF2e stat blocks. `importcreatures.md` is the guide.
    - Each creature has one Strike, its first printed melee Strike. A second Strike needs a way to pick between attacks. Special abilities wait for the planned better AI, not for this row. They are not in: Grab, venom and disease, Ferocity, charges, Filth Wave, the ooze's extra acid. Pack Attack is in (`packAttackDie`), on the wolf and the velociraptor. The stat block comment on each creature lists what is missing. Immunity to critical hits and precision is not in either.
    - Size does not change a creature's body yet, so the Large bear is a Medium body.
    - Goblin Warrior, as a melee and a ranged variant on the `_CE` goblin body, with the new `CFDogslicer`. Goblin Scuttle is not in. Tests: `CFGoblinWarriorTest`.
    - Hobgoblin Soldier, on the same body: longsword and shield, or shortbow with the longsword drawn when out of arrows. Reactive Strike and Shield Block are in, and GOAP now raises a held shield on seeing an enemy (`RaiseShield`). Formation is not in. Tests: `CFHobgoblinSoldierTest`.
    - Wolf, on Nuclear 14's wolf sprite since 17 December 2026 (the stock corgi before), and a `WolfPack` encounter of four that flank. Pack Attack, low-light vision and scent are in. Knockdown is not, because Trip is not an action. Tests: `CFWolfTest`.
    - Juvenile Horned Dragon, from the Beginner Box Adventure on Demiplane, on a sprite made for CarpFinder. Jaws, Poison Breath (`CFBreathWeapon`, used by the AI and by a player in the body) and Draconic Momentum. Since 12 November 2026 the breath is a toxic cloud (`CFBreathGas`, `CFBreathGasSystem`): gas let out over 1.5 seconds and shared between neighbouring tiles as atmos does, but only over the cone's tiles it can reach, so walls, closed doors and open sky stop it. It fills the cone in about 2 seconds. Anyone on a tile once it has thickened rolls, once per breath, including someone who walks in while it lingers, and it is gone in about 12 seconds. Each tile is drawn with the stock tritium gas sheet (`CFBreathCloudPoison`), thicker with more gas. It is not real atmos, which cannot keep to a cone and whose tritium burns and irradiates. A liquid version, Toxic Spew (`CFActToxicSpew`, `CFAreaFill`, stock puddles of `CFToxicSpew`), is kept for another creature and granted to nothing yet. Tests: `CFToxicSpewTest`. It keeps its lair (`CFGOAPLair`), 30 tiles across since 26 November 2026: it breathes when charged, goes for anyone it sees or is hurt by inside the lair, and turns back at the edge. Before that it closed only within 3 tiles and went home after 8, so casters shot it where it sat. Draconic Frenzy, Twisting Tail, the poison on its jaws, and flying and swimming are not in. Tests: `CFJuvenileHornedDragonTest`.
    - Still to port: livestock (pig, sheep, rabbit, cat; there is no printed stat block for most), zombies (they need CP14's humanoid species), watchers, spineguard, flem, cackle, bone hound, mole, myconids, ice spectre, whistler, mosquito, hydra, fairy. CP14-only monsters need a PF2e creature of a matching level chosen first.
    - Monsters are harvested for priced parts with a survival knife and a Survival check, through `CFHarvestable` (see Monster parts under Do first). Boar, bear, wolf and dragon give leather, bone and meat.
- [ ] Chopping and mining, built on 26 November 2026 at players' request (`CFToolWorkTest`), not played yet. A hatchet or battle axe on a tree, and a pick on a rock, a cave wall or an ore vein, needs no attack roll: 3 to 5 swings and it breaks (`CFWorkTool`, `CFWorkable`, `CFToolWorkSystem`). Against creatures they stay the weapons they are. A hatchet or battle axe also splits a log into planks, which only a `Slicing` tool did before, and no weapon a player can buy has that.
    - Fixed with it: no tree dropped logs and no vein ore, however it was broken. An object at 0 Hit Points took one hit of 10000, and stock fired the overkill threshold listed first. `CFObjectBreakSystem` now walks the thresholds from the lowest.
    - Left out: no tools of their own (a woodcutter's axe, a miner's pickaxe), so the three weapons are the tools. The dirt wall and the snow wall are not workable with a shovel. A swing still costs an action. Nothing shows how far along a tree is. The tree and rock edits are by hand in `Structures/Ported/Flora/`, which the port scripts would overwrite.
- [ ] Quests in an adventure, 14 December 2026, at the user's request (`CFQuestAdventureTest`, `CFQuestVoyageTest`), not played yet. Phase A of eight kinds: 25 new quests (Fetch, Kill, Delivery, Push the Button, Mystery, Lore) bound to adventures on the navigator, which shows a taken one beside its adventure. Setting course there puts the quest's relic, quarry and objectives in the world built for the voyage, round its deepest point, for the taker's company. The eight old fetch quests are bound to adventures too, so their toy no longer goes to the first crate any site fills. Completion now takes the quest off the board and posts the next before paying, and logs a failed payment: a player saw a finished quest stay on the board with every line done, which only a throw while paying could leave. Not reproduced.
    - The user's choices: a quest names an existing adventure; Escort and Defense & Control came in phase B.
    - Our choices: objectives sit within 40 steps of the core, spread 4 tiles apart, through doors. A delivery's parcel goes to a free hand, the backpack or the floor. Using an objective takes its do-after, once per object. Everything pays where it is done, as kill quests always have.
    - Phase B, the same day (`CFQuestChargeTest`), not played yet: four Escort quests and four Defense and control quests. Escort: a lost person (`CFQuestHermit`, `CFQuestScout`, `CFQuestPilgrim`, `CFQuestApprentice`) follows whoever finds them as a peaceful companion, and counts once standing aboard an airship (a grid of its own with a helm), then goes below decks. Defense: a warding stone (`CFQuestWardStone`, 80 Hit Points, AC 16) that, once woken, draws its quest's waves from 8 to 18 steps off; they head for it (`CFGOAPSiegeComponent`) and turn aside only for someone within 2.5 tiles. Held for its time (75 or 90 seconds), the quest counts. Both carry `CFQuestCharge`, so no player or what they own can harm them. If either dies, the quest stays taken and is placed again on the next voyage.
        - Our choices: the ward is a creature, since GOAP only ever attacks creatures; no GOAP goal was added, the sight sensor does it. The one who woke the ward or found the person is paid. A defense keeps running if everyone walks away, and the raiders never sleep while it runs, so leaving loses it. Giving up the quest lets the person go and stops the defense.
        - Left out: the ward cannot be repaired, nothing shows its time on the HUD (only examine), a person does not speak while following, and an escorted person who falls is not carried.
    - Left out: a lost parcel is not handed over again (give up and take the quest again). Placed things stay in the world after the quest is given up, and do nothing.
- [ ] Quest board, built on 2 December 2026 (`CFQuestBoardTest`), not played yet. `CFQuestBoard` on the `_CE` order board sprite posts 4 fetch quests from `quests.yml`. Taking one prints its paper into a free hand, and clicking the board with the goods (a stack, or a sack of them) hands them in. The last of a quest pays its coins to whoever hands it in and its XP to their company (`CFExperienceSystem.AwardAccomplishment`), and a new quest is posted. The taker or anyone in their company can hand in, print again or give up.
    - Not done: no map has a board yet. Quests are not chosen by party level, never expire, and an open one is never swapped for another. The paper is only a note: it is not needed to hand in.
- [ ] Generated adventure sites by theme, built 2 December 2026 (`CFCaveShaperTest`, `CFRoomsShaperTest`, `CFHouseShaperTest`, `CFForestShaperTest`, `CFAdventureSiteTest`), played as each landed. Each `adventure` names its site. How it works is in `adventures.md`.
    - Caves: smoothed walls, pools, a chasm with plank bridges, stalagmites, crystals, mushrooms, webs and ore. Dungeons and crypts: rooms and corridors after Nystrom's Rooms and Mazes, furnished room kinds, varied floors, pillars, doors and torches; crypts of tombs, ossuaries, chapels and grave halls with the treasure in coffins. Villages: streets round a well, a tavern, temple, store, workshop and houses, each with its own walled rooms and furniture in rows. Forests: thickets, clearings, and earth ridges with cliffs to walk round or climb.
    - Treasure: 40% coins with the monsters, the rest in a crate of loot and art objects (golden figurines and paintings at GM Core's art object prices). Twelve new adventures on the navigator.
    - Earth banks, 3 December 2026 (`CFCaveShaperTest.PatchesOfEarthAreRingedByACliff`, `SmoothedPatchesHaveCleanEdges`): in caves the patches of earth on the stone floor are smoothed and ringed by CP14's dirt cliff, so they look a step higher. Only for show: they block nothing. The sky cave was built again for them.
    - Planets, 3 December 2026 (`CFAirshipVoyageTest.ThePadIsStrewnWithThePlanetsDecals`): the landing pad is 30 by 30 tiles, not 48, and the pad, the road's verges and the ground round the site get the planet's decals, where they were bare.
    - Roofs, 3 December 2026 (`ADarkSiteIsRoofedOver`): caves, dungeons and crypts, on a planet or in the sky, are roofed over their floor and walls, so no daylight or weather gets in and only torches, glowing crystals and mushrooms light them. Sky ruins lost stock's roof over their whole grid, which had kept the village and the rim dark. The saved sky cave was built again with a new layout. See "Roofs" in `adventures.md`.
    - Mines, 3 December 2026 (`CFCaveAnnexTest`, `CavesHaveMinesDugOffThem`), after stock's Lavaland mineshaft, mining outpost and miner's tomb: a cave may have an old mineshaft two tiles wide, shored with timber and rich in ore, a miners' outpost of wooden walls inside the rock with a hall and furnished rooms, and a miner's tomb behind a door that may be locked. Each is dug off the cave through one opening and holds no encounter. See "Mines off a cave" in `adventures.md`.
    - Furniture turned, 10 December 2026 (`CFRoomsShaperTest`, `CFHouseShaperTest`, `CFSiteRoomTest`): chairs and stools face their table, bookshelves, cabinets, closets, wall benches, furnaces and the tavern's taps have their backs to the wall (`facing: Out`), and the nave's pews face the altar (`facing: In`). Village doors were never turned, because their walls stand on floor tiles and `DoorRotation` took those for open floor; it now counts open tiles on each axis. A village wall tile beside an inner doorway could also fall, leaving the door in a hole.
    - Forest trail, 10 December 2026 (`CFForestShaperTest`, `CFAirshipVoyageTest.AForestTrailTakesTheRoadOnToTheCore`): players got lost in the forest, so a dirt trail now takes the cobblestone road on from the forest's edge to the clearing the core is in, winding like a small maze with dead ends off it. In the mega dungeon's forest it runs through to the far edge, where the mineshaft starts. See "The forest trail" in `adventures.md`.
    - Left out: No hand-mapped rooms yet (the `CFDungeonPrefab` and `CFCryptPrefab` hook works). Cliff end pieces may be the wrong way round. Monsters may wander out before the party comes. No multi-floor sites, no sealing the core until the last encounter falls.
- [ ] Mega dungeon that goes down, with forks, 16 December 2026, at the user's request after players said there was one long path and one way to the dragon (`CFMegaDungeonTest`, `CFMegaShaperTest`, `CFPlanetDescentTest`), not played yet. Dragon's Descent is a voyage world: the village (up to four storeys) and a road to the forest on the ground, then the cave, the crypt and the dragon's lair one under another on the three levels below. Two cave mouths in the forest, two stairs from the cave to the crypt, and three ways into the lair: the landing before the rest room, and a chamber either side of the cavern. A test shuts each way down in turn and still reaches the core. See "Mega dungeons" in `adventures.md`.
    - Our choices: the side ways into the lair miss the rest room and come out beside the dragon. A second cave mouth may stand among the trees with a path cut to it, and as near as 8 tiles to the first where the cave lies mostly outside the forest.
    - Left out: forks on the ground (the village and forest are still one line), more bosses, monsters following between floors. The mineshaft, breach and corridor links are no longer in Dragon's Descent.
- [ ] Mega dungeon, built 3 December 2026 (`CFMegaShaperTest`, `CFMegaDungeonTest`), not played yet. Dragon's Descent on the Meadow: a ruined village, a road into the forest, a shored mineshaft through a hill into a cave, a breach into a crypt, and a brick corridor to the dragon's lair, where a rest room with a burning bonfire, beds and a chest of four healing potions and two elixirs of life stands before the passage to the cavern. Each stage is an ordinary site. See "Mega dungeons" in `adventures.md`.
    - Fixed with it: generated doors were never turned, so a door in a wall running north and south showed its face. `Lay` turns them now. The three saved sky ruins still have unturned doors until they are saved again with `cf_saveruin`.
    - Left out: more bosses, stages in anything but a line, and keeping the party in the links (the ground round them is open).
- [ ] The Sky Castle is the round map, 3 December 2026 (`CFSkyCastleTest`), not played yet. `CFMapPool` and both config presets name `CFSkyCastle`, and four small airships are moored at its docks by `CFAirshipBerth` markers. The Dragon Dungeon is reached on the navigator. See "The Sky Castle and its berths" in `adventures.md`.
    - Airship yard consoles on both docks (`CFAirshipYard`): a player calls one airship from a list, set flush against the island near the console. Added because the berths' ships did not show in the user's round on 3 December 2026.
    - [ ] The berths' ships did not appear in a played round, though `CFSkyCastleTest` moors all four, loading the map as a round does. Not found. Look for `Airship berth` in the server log.
    - Two or three sky ruins float near it with their monsters. The castle itself spawns no monster: it is the safe harbour.
    - Left out: nothing stops a monster a player lures or carries to the castle. The ships are dark under stock's implicit roof.
- [ ] Sky ruins round the Sky Station, built 2 December 2026 (`CFAdventureSiteTest`): a small cave, crypt and village saved as floating island grids with `cf_saveruin`, two or three set beside the island at round start by its `GridSpawn`. See "Sky ruins" in `adventures.md`.
    - Fixed on 3 December 2026, from play: the ruins had no gravity once loaded, because their `Gravity` was not inherent and stock turned it off. They now also get a dirt cliff round their rim at map init (`CFIslandCliffs`). Also from play: their floor was vacuum, so the monsters in them suffocated. New floor under a breathable sky now starts with the sky's air (`CFMapAirTest.ARuinInTheSkyHasAir`).
    - Left out: the saved ruins keep one-tile notches, where cliff pieces crowd. The Sky Station's own island has no cliff.
- [ ] Decals on generated sites, built 3 December 2026 (`CFAdventureSiteTest.ASiteIsStrewnWithItsDecals`), not played yet. A `siteDecals` set on an `adventureSite` strews decals over its walkable ground by layer, chance and noise patches. Forests get grass, bushes, small trees, flowers, rocks, leaves and basalt; the snow forest frosted grass and bushes; villages (and the sky village) overgrown yards and weeds in the cobbles; caves (and the sky cave) basalt 1 to 9. Crystall Edge's autumn grass, autumn bushes and mossy rocks are new decals (CP14's were all ported already). Villages have about twice as many yard trees. See "Decals" in `adventures.md`.
    - Left out: dungeons and crypts have none, and the sky crypt has none.
- [ ] Raw materials and coins.
    - Done on 18 November 2026: ores, bars, hides, furs, wood, stone, glass, cloth, string, cotton, bone, ash and a few tools and goods have prices from Kris's Compendium of Trade Goods (`.agent/kctg-trade-goods.txt`, used with Kris's permission), through `.agent/port-scripts/trade_prices.py`. Each bigger stack prototype has its own price, the unit price times its count, so `CFIronBar10` is no bargain.
    - Not done: prices for what the compendium has no match for (mithril, scrap, dyes, shards, dirt, compost, wheat, sage, floor tiles, carpet, wallpaper, tableware, books: the list is at the top of `trade_prices.py`). Gold ore at 30 gp and a gold bar at 50 gp are the compendium's prices and have not been played with. Also not done: coin Bulk (1,000 coins is 1 Bulk), art objects, and coins as monster loot.
- [ ] Food and drink production.
    - Done on 17 November 2026 (`CFCookerTest`): a fire heats what is set on it (`CFFireHeater`), so dough on a bonfire bakes without Prestidigitation. CP14's pot, pan and pie plate cook the dish their contents fit (25 `cookingRecipe`s: meals, soups, pies), and a plate or bowl takes it. A baked pie is cut with a knife into its pieces, and the plate is left. Vegetables have slices and the tags the recipes read, and there is an apple. Sacks for produce and seeds.
    - Brewing is ours, because CP14 only had drinks ready made: wheat, fruit or pumpkin used on a barrel with 10 water becomes wort, must or pumpkin mash, and that ferments into beer, wine or ale, 1 unit every 3 seconds (`CFFermenter`).
    - Fixed on the way: every barrel used `SolutionContainerManager` and held nothing, the water and beer barrels included.
    - Our changes from CP14: a pot is heated by degrees, not joules, and cooks while it gets `CFHeatedEvent`. A dish that is cut does not use stock's `ToolRefinable`, which other systems may not write to.
    - Fixed on 20 November 2026, from play: clicking the furnace with dough said it was too big, because the fuel store took every click. Food, pots and mugs used on a fire are now set on top of it (`CFCookingSurface`), fuel still goes in, and a plate or a mug used on a pot serves or pours instead of being refused. The mug said "Too full to draw!" at a barrel and "This injector can only interact with containers!" on a drinker: its solution was in the obsolete form, so there was none, and CP14's injector-as-mug complains on mobs. Mugs, goblets, the bucket, the vials and the plushie are on stock `SolutionTransfer`, and an empty one fills from a tap barrel, a well or a pot (`CFTapSystem`). Tests: `CFCookerTest`. The cooking UI is CP14's: the furnace window is the fuel store, the pot window its ingredients, and nothing is picked by hand.
    - [ ] No apple tree, so wine needs stock fruit. Sandwiches (`foodSequenceElement`) are not ported. Bread on a fire never burns. A pot keeps cooking on a furnace as on a bonfire, with no difference between them.
    - [ ] Not ported: monster toxins (creatures row), smoking pipes and chromium jelly, wild plants.
- [x] Decide on CP14 alchemy. Decided by the user on 20 November 2026: PF2e potions, brewed. CP14's reagent chemistry (magic essences, `Target Effects` reagents, precursor reactions, the solution cleaner, the mana glove) stays out. What landed (`CFAlchemyTest`):
    - CP14's nine wild plants as they were, as gatherable structures (`Structures/Flora/wild.yml`) and ingredient items (`Objects/Treasure/TradeGoods/ingredients.yml`), each with a price: dayflin 30, sage 40, blue amanita 50, air lily 50, fly agaric 50, blood rose 60, silver needle 60, lumishroom 80, chromium slime 400 copper. The mushroom monsters that sometimes grew in their place were not ported.
    - Ten remaster consumables with their Archives of Nethys numbers: Elixir of Life (minor), Cheetah's Elixir (lesser), Antidote (lesser), Darkvision Elixir (lesser), Alchemist's Fire (lesser), Bottled Lightning (lesser), Healing Potion (minor), Gecko Potion, Potion of Emergency Escape, Invisibility Potion. Each is a `craftingRecipe` brewed in the `CFCauldron` on a fire, with a formula, and its ingredients cost about half its price. The brewer rolls Crafting against the item's DC: a critical success brews one more, a failure keeps the ingredients for another boil, a critical failure ruins a tenth and spoils the water. Alchemical items need Alchemical Crafting and magic potions Magical Crafting, so those two general feats now do something.
    - The Dragon Dungeon ground has 36 of the plants, placed on 20 November 2026 by a script over the map file (free grass for the flowers and sage, cave floor for the mushrooms and the silver needle, the bank of the water for the air lilies and chromium slime). They do not grow back, so a round has what it has. A plant spawner that regrows them is not built.
    - Our changes from the rules: one brew makes one potion (the rules make four at a time), formulas and the check are the Craft activity without its days, Gecko Potion is +1 to Athletics rather than to Climb and Palm an Object alone, Emergency Escape stands in fleeing with calm (no hostile actions) beside its +40 Speed, a bomb's splash is dealt separately from its hit, and a bomb thrown at nobody is lost.
    - Not done: the rest of CP14's potions (mana, stamina, blood, sleep) have no PF2e match and were dropped; higher-grade versions of each item; vials as a container the potion needs; a bomb used in melee neither breaks nor splashes; the cauldron shows no bubbling; the Alchemist class still has nothing of its own (Quick Alchemy, versatile vials).

### Step 4: Close the rules gaps

Smaller gaps found while building the earlier phases. Take them when the system is next touched.

- [ ] `CFDcSource.Item` (needs item level, Phase 2). Line of effect is a `CFTargeting` flag but no spell turns it on yet.
- [ ] Damage type fields are still strings on pets (`CFPetPrototype.Damage`). Spells and weapons use `ProtoId<CFDamageTypePrototype>` with PascalCase ids. Convert pets when companions are next touched.
- [ ] 16 `_CF` systems subscribe in `Initialize()` instead of with `[SubscribeLocalEvent]` attributes. Convert each one when that system is next touched, not as a bulk change.
- [x] Attack-trait maneuvers count toward MAP, built on 12 December 2026 (`CFMapPenaltyTest.ManeuversCountTowardIt`), not played yet. Shove, Trip, Grapple, Disarm and Reposition take the penalty and count as an attack. Slam Down's Trip takes its Strike's penalty and counts, as the rules say. A monster's Grab, Knockdown or Push takes its Strike's penalty and does not count. A Commander's tactic takes none. Our choices: a maneuver is never agile (the rules make it agile with an agile weapon that has the trait). Escape still takes no MAP.
- [ ] MAP comes back one stage per action regained, built on 12 December 2026 at the user's request (`CFMapPenaltyTest.EachActionRegainedTakesAStageOff`), not played yet. Before, it only cleared when the pool was full. A cantrip such as Shield never added to it, before or since. Balance: attacking as fast as actions return now settles at −5 rather than −10, for monsters too, so waiting out MAP (`discipline`, 6j) is worth less. Check both in play.
- [ ] A visible raised state. Today it is a popup and an examine line. The riot shield RSI has no raised sprite.
- [ ] Only the spear flies point first and sticks in a target. The dagger, hatchet, light hammer and dart reach the cursor and Strike, but spin and drop. Each needs a `ThrowingAngle` to suit its sprite.
- [ ] A spear bounces off walls, where a stock spear sticks in them.
- [ ] Pets wear only a collar and saddlebags (the `CFPet` template), so nothing can wear `CFRatArmor`. Barding needs a slot of its own and an AC path: `ArmorFromEquipment` is off for creatures with printed AC.
- [ ] Take Cover gives only the AC bonus. Cover also adds to Reflex against area effects and to Stealth.
- [ ] CP14's magic staves and the ice bow (spell storage on mana) wait for spellcasting staves.
- [ ] The longbow and shortbow share CP14's one bow sprite.
- [ ] A sling sprite, and its own ammunition. It still shoots arrows and needs wielding.
- [ ] Double Slice applies resistances to each Strike. The rule combines the damage first.
- [ ] Reposition moves as far as stock allows, up to 10 feet. The rule is 5 feet, 10 on a critical success.
- [ ] Aid's critical success is always +2. The rule gives more at master and legendary.
- [ ] Darkness does not count as concealment yet. It waits for the `Light` layer (6c).
- [ ] Recall Knowledge picks a skill by trait once creatures have trait data.
- [ ] Treat Wounds always uses the highest DC the healer's rank allows. The rule lets them choose.

### Step 5: AI

The labels are the sections of Phase 6 in `roadmapold.md`, which has the design. A label with nothing open is left out. `goap.md` is how it works now.

**6a. Steering behaviours (can start now)**

- [ ] Debug overlay for active behaviours. Stock's steering debug already draws interest and danger.

**6b. GOAP planner**

- [ ] NPCs that cannot stand crawl away (see Known bugs).

**6c. Influence maps (heatmaps)**

- [ ] Nothing paints `Threat` yet. Spells and doors make no noise yet.
- [ ] `Light` layer: not built. Stealthy NPCs cannot avoid light, `Shadow` nodes are placed by mappers only, and darkness is not concealment.
- [ ] Scent entering a portal continues on the linked level. Each level paints its own map, but an NPC does not cross a portal to follow it.
- [ ] Debug overlay to view layers.

**6d. Temporal scent vectors**

- [ ] Survival/Track interaction later: trackers read older or fainter scent; Cover Tracks lowers intensity.

**6e. Wayfinding / topological hint nodes**

- [ ] Stairs/hole nodes link to the next Z-level. `linked` exists, but nothing follows it yet. Pursuit no longer stops at the stairs: GOAP finds stairs itself (6q chunk 2), so the nodes may not be needed.
- [x] Monsters in a village's upper storeys do not follow across levels, nor does anything chase a party up the stairs. Built on 14 December 2026, not played yet (6q chunk 2).

**6f. Personalities**


**6g. Verify**

- [ ] A purpose-built test map. See proposal 1 in `ai-testing.md`, which covers this and the corridor, side room and closet.
- [ ] Measure the stress test on an open map too, where the calm open floor skip can show.
- [ ] More steering speedups, listed in `ai-testing.md` under the stress test. Steering is still about 0.45 ms of GOAP's 0.77 at 30 idle mobs.

**6h. Encounters**

- [ ] The locked door scenario reaches the target in about 33 of 40 runs. The suspected causes are in `ai-testing.md`.
- [ ] A kobold alone is slow on glass: Hardness and Multiple Attack Penalty leave it about 1 damage in 13 seconds, so it usually runs out of patience.
- [ ] Choosing a detour over glass is only tested on `CFGOAPFlowFieldBuilder`. The arena has lava either side of its one clear row, so a live test has no room.
- [ ] A field is built in one go. 20 tiles is a few hundred at most, but a much larger `FieldReach` would want spreading over ticks.
- [ ] Group memory lives on the spawner, so deleting the spawner mid-fight stops the group sharing a target.
- [ ] `CFEncounterSpawner` shows to everyone, players included. It left `MarkerBase` as a stand-in, because a `Marker` stays hidden until `showmarkers`, even for an aghost. It should show to aghosts and DMs only.
- [ ] `Shoot` is not weighed against Multiple Attack Penalty, and an encounter's `TakeFlank` has not been tried on an archer.

**6i. Our own structure (6 November 2026)**


**6j. Tactics (6 November 2026)**

- [ ] Balance: a creature with discipline waits out Multiple Attack Penalty, so it hits much harder over a long fight. Worked out at 4 to 5 times for a +8 attack against AC 18. Check this in play, and drop `discipline` if it is too much.
- [ ] Choosing spells. See `goap-weights.md`.

**6j2. The kobold trapper (6 November 2026)**

`CFMobKoboldTrapper`, `KoboldAmbush`, `CFConstructedTrap`. Tests: `CFKoboldTrapperTest`. How it works is in `goap.md`.

- [ ] A ghost cannot call its warriors back. Only attack orders exist: pointing at itself or the floor does nothing.
- [ ] The trapper does not pick its crossbow back up if a fight ends with the hammer out.
- [ ] Its Stealth and disable DCs and its level are ours. Disabling one gives hazard XP, which the rules would not give for a creature's ability.
- [ ] Fleeing goes by the safety map, so it can run over the trapper's own side of the room and past the warriors. It does not head for its traps.

**6k. Furniture, and a run on the maze map (6 November 2026)**

- [ ] A mob cannot follow a trail through a door. A closed door takes no scent, and `FollowScent` does not use `Navigate`, so it never opens one. It also flips between `HuntTarget` and `Investigate` as scent comes and goes.
- [ ] `Investigate` never Seeks, so a hidden creature beside the mob is not looked for without a node.
- [ ] A routed creature that can still see its enemy never hides, because the flee map ignores line of sight.
- [ ] Swings at obstacles ignore `discipline`, so the pool stays empty and it stays at -10.

**6m. Fire (6 November 2026)**

- [x] Stock cold, suffocation, pressure and every other stock damage land on CF HP since 3 December 2026: `CFStockHeatSystem` became `CFStockDamageSystem` (`CFStockDamageTest`). Stock healing items heal CF HP at the same 5 to 1, and CF healing writes the bar again from the Hit Points. Not played yet.
    - Our choices: untyped for stock types with no CF match. A creature at 0 Hit Points takes no suffocation or blood loss. The damage a stock weapon or a stock mob's bite deals now counts too, at 5 to 1, where it only moved the bar before.
    - Left out: stock armor and species damage modifiers are skipped, since the damage is taken before them. The dying do not stop breathing, so a dying creature in a vacuum is not hurt by it.
- [ ] A creature rolls even with an enemy beside it. Check in play whether a smart one should finish the fight or get clear first.
- [ ] Players roll for free, as in stock. PF2e has no fixed cost here, so it has no action cost for now.
- [ ] A creature that falls in lava still relies on its steering to get out. The steps it would run there were not tested on real lava.

**6n. Tribes (16 November 2026)**

A kobold tribe that eats, drinks, farms, stores food, shares it, talks, and asks strangers for food before fighting, with a local language model that may pick its goals. How it works, and the full list of what is left, is in `society.md`. Tests: `CFGOAPSocietyTest`, `CFSocietyPromptTest`.

- [x] The language model tried for real, 16 November 2026: llama.cpp with Llama 3.2 3B on the GPU, through `runllm.sh`. The grammar now parses (a newline in a character class broke every request) and keeps each goal to its own kind of target. Not tried: the model in a live round with a player.
- [x] Goals that need no language model, 16 November 2026: bread from wheat (mortar, water, fire, knife, as `PrepareFood` stages), seeds clipped from a grown plant when none are about (`PlantSeed` with stock clippers), and `TidyNest` (rubbish thrown out of the nest, puddles wiped, coins and potions stored). The encounter's `supplies` lay the tools down with the tribe. Stores are counted into `CFGOAPTribe.Stock`, so nobody opens a crate to know what it holds, and wheat nobody can grind is no longer food, which ends the carry-in-and-out loop. Tests: `CFGOAPSocietyTest`, `CFCookingTest`. Not done: pests and weeds, cleaning a puddle with a mop rather than by hand.
- [x] The fire is fed and lit, 16 November 2026: `KeepNest` (the old `TidyNest`) feeds a CF fireplace that is out or nearly through its fuel, one plank at a time from the ground or a store, and lights it as it does. Every piece of fuel a fireplace burns now leaves ash beside it, and the tribe stokes the fire for ash when a plot is poor, so `FeedSoil` has fertilizer. Tests: `ADeadFireIsFedAndLit`, `AshFromTheFireFeedsPoorSoil`. Not done: building a fire where there is none, and any fertilizer but ash.
- [ ] Tribute is only food dropped from a hand: not thrown, and not handed over.
- [x] Hunting, 16 November 2026: an animal (speaks no language, nobody's character, can be butchered) is never greeted. A tribe that wants food marks it hostile and the fighting goals kill it; a fed one lets it be for a minute. The carcass is loose food when the tribe has a survival knife: `PickUpFood` butchers it and takes a piece, the rest is stocked. Butcherable commoners now die at 0 Hit Points. Every kobold wears a `CFKoboldBackpack` (the `CFKobold` inventory template adds pocket, belt and back) and stashes in it what no store has room for. Tests: `AHungryTribeHuntsAPigAndEatsIt`, `AFedTribeLeavesTheAnimalsAlone`. Not done: stalking or choosing prey, telling tribemates where the kill lies.
- [x] Fixed 16 November 2026, from play: a tribe sat hungry beside a full crate, because a loaf with no knife about or raw meat with no fire did not count as food after the bread chain came in. Anything edible as it is counts again. A hungry member that knows of no food also goes and looks in a chest nobody has checked for 90 seconds, in case a player filled it, and what it finds is what the tribe knows. Tests: `AHungryMemberTakesFoodOutOfTheCrate`, `AHungryMemberLooksInAChestItThinksIsEmpty`.
- [ ] Sleeping in beds.
- [ ] Jobs, work orders, cooking and growth (18 December 2026, design `docs/superpowers/specs/2026-12-18-kobold-roles-design.md`, five stages).
    - [ ] Stage 1, jobs: built (`CFTribeJobsTest`, `CFGOAPTribeJobTest`), the four tribe test classes pass (50 of 50, twice, 18 December 2026), not played yet. The leader gives each member a job (Farmer, Cook, Gatherer, Builder, Guard) aloud within earshot, each brain has only its job's goals, the leader does what nobody holds but the patrol, guards patrol, only gatherers hunt, and only guards and the leader go for a far hostile. See "Jobs" in `society.md`. Left out: parley is unchanged (the whole tribe stands off), an idle member does not help another job, and the leader does not walk to a member out of earshot. A cook goes to the crate for anything not ready, even what the tribe has no station for (stock raw meat wants a knife first), and only after that walk waits `InspectEvery` before looking again: counting stock by the station each piece needs would stop the walk. A leader holding Guard keeps a builder from being moved onto an empty food job.
    - [ ] Stages 2 to 5, built the same day, one after another (the user's choice), not played yet. Tests: `CFGOAPSocietyTest`, `CFGOAPTribeJobTest`, `CFCookerTest`; with the stage 1 classes, the monster and locale tests, 107 of 107 pass. See "Plots", "Work orders", "The cook's dishes" and "Growth" in `society.md`.
        - Stage 2: seedbeds (`CFSoil`) and CF seeds in place of stock soil; clippers and ash fertilizer gone.
        - Stage 3: work orders through the leader, spoken at each hand-off: a farmer with nowhere to sow asks for farmland, a gatherer fetches or digs dirt, a builder builds a seedbed from two planks and a dirt block. The fire burns logs only, fed by the cook only while something cooks, and low logs send a gatherer to pick some up or fell a tree with the hatchet. The seedbed recipe now takes a dirt block, for players too.
        - Stage 4: the cook plans the dish the stores hold fewest of, loads pot, pan or pie plate (water first for soup), sets it on the fire, takes it off when done and serves it onto plates and bowls or cuts a pie. Pizza (dough and tomato) is a new recipe, and stock meat counts as meat to every recipe.
        - Stage 5: ten meals a cook made in the community chest hatch a `CFKoboldNewborn` (a pack and no gear, worth no XP: `CFWorthNoXp`), up to 12 living, once a minute at most; the leader gives it a job at once.
        - Left out: the cook moves a cooker by setting it on or off the fire, since a pot takes both hands; a burnt dish is not cleaned out; the cook does not gather plates back; builders build only seedbeds; plants need sunlight, so a cave camp runs dry.
- [x] `CFGOAPFact` had no bit left. On 18 December 2026 an audit freed 18 bits (16 goal-only facts became `CFGOAPPurpose` and one `Done` bit; `Prone`, `Frightened` and `SoilPoor` were dead), and 3 went to the pack. 13 are free: see "The fact bits" in `goap.md`.
- [ ] Packs for every brain, built on 18 December 2026 (`CFGOAPPackSystem`, `CFGOAPPlannerTest`), not built, tested or played yet: any brain takes a healing item or a weapon out of its pack (1 action) before walking to one, puts spare coins, potions and treasure away out of a fight, and stows something to free a hand before picking up. A farmer or gatherer fills its pack while more food lies about and empties it at a store. See "The pack" in `goap.md` and "Packs" in `society.md`.
- [x] Other `_CF` prototype files still used `SolutionContainerManager`. All 80 blocks (every ported food, the mugs, goblets and bottles, the paper, the plushies, the mop, the pumpkin and ash) were converted on 20 November 2026, so bread has its nutriment again. `CFCookerTest.NoCFPrototypeUsesTheObsoleteSolutionForm` keeps it so. The port scripts would bring the form back: `produce.py` converts it, `finish.py` only for the well and the bucket.

**6o. Our own driver, steering loop and combat loops (26 November 2026)**

GOAP left stock NPC code in two steps the same day. Step 1: brains no longer run as the one operator of a stock HTN plan; `CFGOAPDriverSystem` wakes, sleeps and ticks them, and removes the HTN a body brought. Step 2: `CFGOAPSteeringSystem` runs its own context steering loop and writes the mover input, with stock's blend and Separation ported so nothing moved differently, `CFGOAPCombatSystem` swings and shoots for the Close, Strike and Shoot steps, companions fetch on GOAP steering, the two marked edits in `NPCSteeringSystem` are gone, and a brain's awake state is `CFGOAPComponent.Awake` rather than `ActiveNPCComponent`. See "Running a brain" and "The steering loop" in `goap.md`. The two live tests in `CFGOAPSleepTest` check a woken brain fights again, and the whole CF suite passed after each step.

Measured with `CFGOAPStressTest`, the old build (both steps undone) against the new, back to back on the Windows machine, after a first attempt where the machine state changed between runs and a second where the old build read the new Resources and never thought. GOAP AI ms per tick, old to new: idle 30 mobs 0.33 to 0.38, fight 30 1.17 to 0.99, idle 60 0.48 to 0.46, fight 60 3.23 to 2.74, idle 100 1.11 to 0.96, fight 100 7.74 to 7.42. Stock HTN, unchanged, moved 6 to 22 percent between the same two runs, so the idle changes are noise and the fights are about 15 percent cheaper. In a fight of 30, steering went from 0.40 to 0.32 ms and combat from 0.16 to 0.10, with the driver unchanged at 0.55. Hero damage was the same or higher. Tables in the session's scratchpad were not kept; rerun the test for new numbers.

- [x] Step 2: our own steering loop, so GOAP leaves `NPCSteeringSystem`, `ActiveNPCComponent` and the combat marker components too. Done the same day, measured above.
- [ ] Still from stock: `NpcFactionMember` on the bodies, which stock HTN mobs read to pick their targets, and the stock melee loop for a stock mob a Command order drives. Both are stock mobs' business, and only `Content.Server/NPC/Systems/NPCUtilitySystem.cs` and `NPCSystem.IsNpc` still carry CF edits.

**6p. Bridges and corridors (26 November 2026)**

A creature on a one-tile bridge between lava shook in place and never crossed, and one in a corridor strayed. Fixed in the safety circle, the speed lead, the straight-line check and the change from arrows to a straight line: see "Bridges and corridors" in `goap.md`. On the arena the bridge is now crossed at full speed with no sideways reversal and no more than 0.10 tiles off the middle, where it reversed 298 times in 10 seconds and never arrived.

- [ ] The feelers and the safety circle do not see empty tiles. A creature pushed toward the edge of such a bridge has nothing turning it back.
- [ ] Not checked: a creature on arrows clipping a dangerous tile at a corner, now that the circle has no speed lead there and the fan ignores dangerous tiles there.
- [ ] `ItBreaksGlassAndClimbsThroughTheFrame` failed 2 runs in 15 after this, both in a process where `TripKnocksProneAndACriticalFailureDropsTheTripper` also failed, and passed 8 of 8 alone. `CFHazardTest.SteppingOnItSetsItOff` failed once in a full run and passed 4 of 4 alone. Neither failure message was caught.

**6q. GOAP layers, companion fixes and stairs (14 December 2026)**

Design `docs/superpowers/specs/2026-12-14-goap-layers-design.md`, plan `docs/superpowers/plans/2026-12-14-goap-layers.md`: seven chunks, built on the existing GOAP, each tried in game before the next.

- [ ] Chunk 1, companion fixes, built (`CFCompanionBehaviourTest`), not played yet. A companion held by a friend's Treat Wounds no longer struggles free. An order has a 20 tile leash from the master. A target that keeps running for 6 seconds is given up and left alone for 15. Stances on the companion's right-click menu: Defensive, Aggressive, Guard. See Companions in `goap.md`.
- [ ] Chunk 2, stairs, built (`CFGOAPLevelTest`), not played yet. Brains cross levels by stairs, and follow a target they saw take one. Companions also take ladders up and holes down after their master, and appear beside them in smoke after 10 seconds with no way. See Levels in `goap.md`.
    - Left out: monsters do not use ladders or holes; a companion going down a ladder takes the fall; corner stairs are not ways.
- [ ] Chunk 3, built (`CFGOAPDirectiveTest`, `CFGOAPCurveTest`, `CFGOAPIntelligenceTest`), not played yet. Directives (a tree of tactical phases over the combat goals, on a blackboard built each think), response-curve considerations on target scores, and intelligence tiers by the Intelligence modifier: a dim creature charges through fire but not lava, and only one of average wit or better picks out casters. No creature uses them yet: the owlbear, the leader and the cleric will. Fire is now a danger every other GOAP creature steers round. See Directives, Considerations and Intelligence in `goap.md`.
- [ ] Chunk 4, turn chaining, built (`CFGOAPTurnPlannerTest`, `CFGOAPTurnTest`), not played yet. `turnChaining: true` on tactics: the creature waits for a full pool, then spends it in one planned burst (Strikes with MAP in order, a Feint before them, the shield up after). No creature uses it yet. Also from chunk 3's review: a burning creature beside a fire rolls again, a fire only closes its own tile, a dim creature's noise is held 4 seconds per foe, tactics keep their own `insight`, and Grab an Edge takes hold of a burning tile. See Turns in `goap.md`.
- [ ] Chunk 5, built (`CFGOAPSpellTest`, `CFClericCompanionTest`), not played yet. A creature with no player casts its spell actions as part of a turn, worth what their effects do: healing by how hurt a friend is, stabilizing the dying, damage, bonuses in a fight. A caster heals friends between fights too (`AidAlly`). A caster companion has a Save spells switch under Stance. The cleric companion (`CFCompanionCleric`, spawned, bound to the nearest player) is a Cleric build that takes every level its master has. Divine Font now gives the Heal or Harm action itself, so a Cleric who did not also pick Heal can use the font. See Spells and Companions in `goap.md`.
    - Left out: aimed areas, conditions and persistent damage are not weighed, nor elemental immunities, friendly fire or moving behind cover before casting. There is no way to hire the cleric in play.
- [ ] Chunk 6, the owlbear, built (`CFOwlbearTest`, `CFGOAPTurnTest.AGrabReplansTheRest`, `CFMonsterAttackTest.GnawIsForTheGrabbed`), not played yet. `CFMobOwlbear` on the legacy Bestiary numbers (no remaster one exists): it mauls the nearest foe in turns of talon, Grab and gnaw, screeches with two foes at its side, charges through fire, smashes doors and follows up stairs. A turn now plans its rest again when a Grab takes an action, and can use an action of the creature's own (`turnAbilities`). `CFSaveOrEffect` takes a printed `dc` and a `success` list. See Turns and The owlbear in `goap.md`.
    - Left out: Screeching Advance (a Stride is free here), and immunity to the screech per creature (the owlbear waits a minute instead). A gnaw a player picks with nothing held is a plain beak.
- [ ] Chunk 7, the goblin ambush leader, built (`CFGoblinLeaderTest`, `CFGOAPTurnTest`, `CFGOAPTurnPlannerTest`, `CFGOAPIntelligenceTest.TheLeaderAvoidsFire`), not played yet. `CFMobGoblinAmbushLeader`, the Goblin Commando made elite, leads the `GoblinAmbush` encounter in phases: it lays two traps while the foe is far, then shoots in turns from range, Stepping out of reach and Striding to cover as part of the burst, draws its dogslicer when the arrows run out, picks out casters, and withdraws when outnumbered two to one or below 30%. Turns gained `Shoot`, `Step` and `Stride` parts (`turnStep`, `turnCover`), and the decision log writes each burst. See Turns and The goblin ambush leader in `goap.md`.
    - Our changes from the book: Intelligence +1, a dogslicer in place of the horsechopper, viper venom on its arrows and blade.
    - Left out: Goblin Scuttle, the horsechopper's reach and trip, a goblin dog to ride.

**Debug code to remove**

- [ ] The decision log, once the AI has settled. `goap.md` lists the steps.

### Known bugs

- Fixed on 12 December 2026: deleting a planet while stock's dungeon job was still generating threw a `NullReferenceException` in `CFSharedZLevelsSystem.OnTileChanged`; it and the roof system's handler now ignore a grid or map being deleted (`CFZLevelTileChangeTest`).
- Fixed on 15 November 2026: a Debug server stopped at round start in `AtmosphereSystem.ShuntTileVolume`. The Dragon Run map held 63 floor tiles saved with the sky's unchanging air, from flooring over open sky in the editor, and a wall stood on one. See "Air is not worked out while a map is paused" in `ss14rules.md`. Tests: `CFMapAirTest`. Starlight was checked for a fix and has none: its atmos is older and has no `ShuntTileVolume`.

- The YAML linter (`dotnet run --project Content.YAMLLinter -c Tools`) reports 190 errors, seen on 17 November 2026 and not looked into. Most are guidebook entries that do not exist, stock ones and those named in `_CF/Guidebook/newplayer.yml`. Seen again on 15 December 2026 with the new guidebook: 260 errors, all stock `GuideHelp` naming deleted guides (in 111 stock entity files, and four `_CF` entities that inherit them: Robotics, ShuttleCraft) and `CFMobShadow`'s null `damageType`. None names a CF guide. In play the help button skips them. `_CF/Entities/Effects/scent.yml` sets `icon` and `iconOn` on `Action`, which has no such fields. `CFMapAirTest.RoundMap` names an unknown prototype kind.

- Fixed on 15 December 2026: every effect action aimed at a creature had been refused for a friend since `CFEffectActionSystem.OnTarget` began asking `CFEffectSystem.CanTarget`, whose filter is enemies only when an action has no `CFTargeting`, and which turns every dead creature away. Nudge the Scales, Drain and Sip from the Chalice, Restore the Mind, Searing Restoration, Root to Life, Artist's Attendance and Transpose Etching now have a `CFTargeting` with `Allies` or `All`, and an action with `needsDeadEnemy` (Absorb Strength) skips the filter. Tests: `CFWave4Test.AHelpfulActionCanBeAimedAtAFriend`, `EffectActionsWork`, `CFAncestryFeatActionTest.AbsorbStrengthNeedsADeadEnemy`.

- `CFEffectPipelineTest.WillSaveAppliesConditionByDegree` (shows as `Skipped`) fails on every run, seen on 26 November 2026: a critical failure against Fear is frightened 3, which is the remaster rule built on 24 November 2026, so the test is stale. `CFNecromancerTest.MasteryHurtsEnemiesAndInvertHarmHealsAllies` failed once in a full run that day and passed alone twice.

- Fixed on 11 December 2026: the `CFSkyCastleTest` tests failed because the map file held a second grid and a saved `ThrownItem`. The round map is now the three-level castle in `Maps/_CF/Islands/SkyCastle/`; the thrown bowl's state was taken out of the file by hand, the tests find the island by its `BecomesStation`, and they expect three berths. The test of each airship's gangway tile went with the old dock positions. Levels 1 and 2 were saved with no `MapAtmosphere` and got the island's by hand: saving again keeps it, but a level added later in the editor needs its own. Not played yet: the stairs and the upper floor in a real client.

- `CFBarbarianTest.ADragonsRageDamageIsItsOwnType` fails about 1 run in 8 when its class runs together, and passed 3 of 3 alone, seen on 17 December 2026: the hardest of 8 hits on the foe that burns is 54 where 100 or more is expected. It fails the same way on the commit before the folders were reorganized (`e539c1ed702`), so the moves did not cause it. Not looked into.

- `CFOutdoorsTest.RainWatersExposedCrops` failed every time on 18 December 2026, alone too (twice), where before it was only unreliable: after 31 seconds of rain the crop's solution holds no water. Nothing it touches (weather, farming, the plants) was changed that day. Not looked into.

- `CFZLevelTest.OnlyTheClimbingGrabberSkipsTheRoll` failed 1 run in 4 alone on 14 December 2026 ("The grab is made before the climb"): 40 Grapple tries between two equal heroes did not land one. Not looked into.

- `CFZLevelTest.AHardClimbIsAnAthleticsCheckWithFreeHands` and `CriticalFailureOnTheWayDownLetsGo` fail about 1 run in 20, seen on 12 December 2026: each sets Strength to -60 against DC 90 and expects a critical failure, and a natural 20 lifts it to a plain failure. Dice, not the ladder. Not fixed.

- `CFExemplarTest.RingingChallengeHurtsAround` fails about 1 run in 2 alone, seen on 26 November 2026: it expects the foes beside the Exemplar to take damage, and every one of them can make its save. Dice, not a bug in the transcendence. Not fixed.

- `CFCriticalSpecializationTest.ACriticalStrikeAppliesIt` fails about 1 run in 20: with +40 against AC 12 it expects every Strike to be a critical hit, and a natural 1 makes it a plain success. Seen on 24 November 2026 in a run of 463, and it passed 6 times alone. Not fixed.

- `CFMonsterGhostRoleTest.DeadMonsterLeavesTheMenu` failed once in a run of 555 on 24 November 2026 and passed 3 times with its class alone. The message was not caught. Not looked into.

- `CFSummonerTest.RangedCombatantShootsFromAfar` fails now and then: it makes one ranged Strike and expects damage, and a single roll can miss. Seen once in a run of 423 on 24 November 2026, and it passed 7 times alone. Not fixed.

- `CFGOAPSocietyTest.AHungryTribeHuntsAPigAndEatsIt` is unreliable. Measured on 17 November 2026, alone: it failed 1 run in 5 on commit `25f19f9ea9` and 6 in 12 with the familiar work on top, which touches nothing a tribe or a pig uses, so the difference may be chance. Caught on 26 November 2026, after the steering loop, in 7 of 15 runs (the same rate): the pig is reached and killed, and the failing assert is the one after it, "So the carcass is loose food" (`TryFindLooseFood` does not return the pig), so it is the tribe's knowledge of the kill, not the walk. Not looked into further.

- `ConstructionPrototypeTest.ConstructionComponentValid` (stock) fails: every `CFCraneBarrel*` entity names the node `CFWoodenBarrel`, which the `CFCraneBarrel` graph does not have. Seen on 19 November 2026 while adding the stair ramps, which pass it. Not looked into.

- `MaterialArbitrageTest.NoMaterialArbitrage` (stock) fails inside `ConstructionGraphPrototype.Path`, which means a construction graph has a node it cannot reach. Found on 11 November 2026 and not looked into. It is not from butchering: the harvest change touches no construction.

- `CFGOAPObstacleTest.PatienceDependsOnThePersonality` fails about half the time, measured on 9 November 2026 on the commit before the HUD (7 of 15) and with the HUD (8 of 16). After 7 seconds the default mob should be working on the locked door, but its `Obstacle` is another entity created later in the test, or null. What that entity is has not been looked at. The decision log is printed when the test fails. It is the same setup as the locked door notes in `ai-testing.md`, which may or may not be the same cause.
- `CFGOAPEncounterTest.ItChoosesToFlankThenRunsThenHides` is unreliable, alone as well as in a full run: 1 failure in 2 runs alone on 24 November 2026. The message, caught that day: the plan starts with `Close` where the test expects `TakeFlank`. It runs no game ticks, so the cause is in the planner's choice between the two, not in movement. Not looked into further.
- `RainWatersExposedCrops` is unreliable, not just in a full run. On 6 November 2026 it showed as `Skipped` in two full runs, then failed once and passed once on its own. The failure message was not captured, so the cause is unknown. It only touches weather and plants, not the AI.
- `CFProneTest.NpcWithNoRoomKeepsTryingToStand` fails now and then. The same error also hit `NpcStandsOnceItHasAnAction`: an NPC's stand-up attempt adds a `StatusEffectContainerComponent` to a mob that is already being deleted, and the assert surfaces in the next test's setup. Left alone on purpose. It only affects stock NPCs now. GOAP NPCs are the only ones planned to crawl away, and that is not built.

### Later

- Sky ships with FTL travel that dock on breathable planets below, for exploring. Built: the airship navigator jumps to random and player-made adventures on planets (`adventures.md`). Still to come: sky asteroids, and building a site on an existing map that is not a planet.
- Alchemical bombs and elixirs ported from CP14 alchemy, built on `CFAreaEffect` + `CFCheck`.
- Hazards and traps (area + check + degree effects). Prototype done: `CFHazard` and the Beginner Box spike trap (`CFSpikeTrap`, `CFSpikeTrapMonster`). Still to do: complex hazards with routines, resetting traps, and area traps (`CFAreaEffect` on the hazard).
- Persistent damage and resistances/weaknesses everywhere damage is dealt.
- AI avoids known traps through the `Threat` layer (6c).
- Animal companions taking player commands as an action (Command an Animal). Pointing already steers them.
- Mobs that cast spells, chosen by score. `goap-weights.md` has the plan.

### Working notes

- Every step ends with a full build (`dotnet build -c Tools`, errors only) and targeted integration tests.
- Since 24 November 2026 an action used in a fight with no stock input may have a key of its own (`CFKeyFunctions`). Everything else goes in the verb menu or on the wheel. Stock keys are not rebound.
- AI systems never cheat with omniscience: tracking uses sight, the influence maps, LKP and nodes only.
- Before subscribing a component and event pair, check `ss14rules.md`: `ProjectileComponent` + `BeforeProjectileHitEvent` already belongs to `CFStrikeSystem`.
- Imported CP14 code keeps its logic but takes CF names, namespaces and `_CF` folders. Credit CP14 in a header comment where a file is mostly theirs.
